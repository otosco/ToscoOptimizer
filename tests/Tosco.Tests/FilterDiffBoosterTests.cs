using Tosco.Core.Booster;
using Tosco.Core.Diff;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Tests;

public class FilterDiffBoosterTests
{
    private static TweakDefinition T(string id, bool safe, params string[] hw) => new()
    {
        Id = id, Categoria = "c", Titulo = id, Risco = "seguro", AnticheatSafe = safe, Hardware = hw.ToList(),
        Aplicar = new() { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = "x", Nome = "n", ValorTipo = "dword", Valor = "1" } }
    };

    private static HardwareProfile Perfil() => new()
    {
        CpuFabricante = "GenuineIntel", CpuNome = "Intel Core i7-12700K",
        Gpus = { "NVIDIA GeForce RTX 3070" }, Redes = { "Realtek PCIe GbE Family Controller" },
        RamGb = 32, WindowsBuild = 22631,
        Discos = { new DiscoInfo { Modelo = "Samsung 980", Tipo = "nvme" } }
    };

    [Fact]
    public void Hardware_TagsDetectadasCorretamente()
    {
        var tags = Perfil().BuildTags();
        Assert.Contains("all", tags);
        Assert.Contains("cpu_intel", tags);
        Assert.Contains("gpu_nvidia", tags);
        Assert.Contains("nic_realtek", tags);
        Assert.Contains("nic_ethernet", tags);
        Assert.Contains("nvme", tags);
        Assert.Contains("sem_hdd", tags);
        Assert.Contains("win11", tags);
        Assert.Contains("desktop", tags);
        Assert.Contains("ram_acima_16gb", tags);
        Assert.DoesNotContain("gpu_amd", tags);
    }

    [Fact]
    public void FiltroHardware_AllIncluiTudo_TagsEspecificasFiltram()
    {
        var p = Perfil();
        Assert.True(TweakFilter.MatchesHardware(T("a", true, "all"), p));
        Assert.True(TweakFilter.MatchesHardware(T("b", true, "gpu_nvidia"), p));
        Assert.False(TweakFilter.MatchesHardware(T("c", true, "gpu_amd"), p));
        Assert.True(TweakFilter.MatchesHardware(T("d", true, "gpu_amd", "cpu_intel"), p));
        Assert.False(TweakFilter.MatchesHardware(T("e", true, "all", "!desktop"), p));
        Assert.False(TweakFilter.MatchesHardware(T("f", true, "hdd"), p));
    }

    [Fact]
    public void FiltroHardware_RespeitaBuildMinimo()
    {
        var p = Perfil();
        var t = T("g", true, "all"); t.BuildMinimo = 26100;
        Assert.False(TweakFilter.MatchesHardware(t, p));
        t.BuildMinimo = 19041;
        Assert.True(TweakFilter.MatchesHardware(t, p));
    }

    [Fact]
    public void ModoSeguroAntiCheat_BloqueiaInseguros()
    {
        var seguro = T("s", true, "all");
        var inseguro = T("i", false, "all");
        var hvci = T("h", true, "all");
        hvci.Aplicar[0] = new TweakAction { Tipo = "registry", Hive = "HKLM", Caminho = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", Nome = "Enabled", ValorTipo = "dword", Valor = "0" };

        var ligado = TweakFilter.Filter(new[] { seguro, inseguro, hvci }, Perfil(), true);
        Assert.Equal(new[] { "s" }, ligado.Select(t => t.Id));

        var desligado = TweakFilter.Filter(new[] { seguro, inseguro, hvci }, Perfil(), false);
        Assert.Equal(3, desligado.Count);
    }

    [Theory]
    [InlineData("testsigning", true)]
    [InlineData("nointegritychecks", true)]
    [InlineData("disabledynamictick", false)]
    public void AntiCheatGuard_BcdeditSensivel(string cfg, bool sensivel)
        => Assert.Equal(sensivel, AntiCheatGuard.IsSensitive(new TweakAction { Tipo = "bcdedit", Configuracao = cfg, Valor = "yes" }));

    [Theory]
    [InlineData(@"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", true)]
    [InlineData(@"SYSTEM\CurrentControlSet\Control\Session Manager\kernel", "MitigationOptions", true)]
    [InlineData(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", false)]
    [InlineData(@"Control Panel\Mouse", "MouseSpeed", false)]
    public void AntiCheatGuard_RegistroSensivel(string caminho, string nome, bool sensivel)
        => Assert.Equal(sensivel, AntiCheatGuard.IsSensitive(new TweakAction { Tipo = "registry", Hive = "HKLM", Caminho = caminho, Nome = nome }));

    [Fact]
    public void Diff_DetectaAdicionadoRemovidoEAlterado()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "mantido", "dword", "1");
        h.Reg.Write("HKCU", h.Path, "muda", "string", "a");
        h.Reg.Write("HKCU", h.Path, "some", "dword", "7");
        h.Reg.Write("HKCU", h.Path + "\\sub", "profundo", "dword", "1");
        var roots = new[] { new SnapshotRoot("HKCU", h.Path) };
        var antes = RegistrySnapshot.Capture(h.Reg, roots);

        h.Reg.Write("HKCU", h.Path, "muda", "string", "b");
        h.Reg.DeleteValue("HKCU", h.Path, "some");
        h.Reg.Write("HKCU", h.Path, "novo", "dword", "2");
        h.Reg.Write("HKCU", h.Path + "\\sub", "profundo", "dword", "9");
        var depois = RegistrySnapshot.Capture(h.Reg, roots);

        var diff = RegistrySnapshot.Diff(antes, depois);
        Assert.Equal(4, diff.Count);
        Assert.Contains(diff, d => d.Tipo == DiffKind.Alterado && d.Nome == "muda" && d.Antes == "string:a" && d.Depois == "string:b");
        Assert.Contains(diff, d => d.Tipo == DiffKind.Removido && d.Nome == "some");
        Assert.Contains(diff, d => d.Tipo == DiffKind.Adicionado && d.Nome == "novo");
        Assert.Contains(diff, d => d.Tipo == DiffKind.Alterado && d.Nome == "profundo");
        Assert.DoesNotContain(diff, d => d.Nome == "mantido");
    }

    [Fact]
    public void Diff_SemMudancas_RetornaVazio()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "a", "dword", "1");
        var roots = new[] { new SnapshotRoot("HKCU", h.Path) };
        Assert.Empty(RegistrySnapshot.Diff(RegistrySnapshot.Capture(h.Reg, roots), RegistrySnapshot.Capture(h.Reg, roots)));
    }

    private sealed class FakeProcs : IProcessSource
    {
        public List<(string Nome, int Pid, long Ram)> Lista = new();
        public List<int> Mortos = new();
        public IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar() => Lista.Select(x => (x.Nome, x.Pid, x.Ram)).ToList();
        public void Encerrar(int pid) { Mortos.Add(pid); }
    }

    [Fact]
    public void Booster_ListaApenasConhecidos_EAgrupa()
    {
        var src = new FakeProcs();
        src.Lista.Add(("OneDrive", 10, 100 * 1048576L));
        src.Lista.Add(("chrome", 11, 200 * 1048576L));
        src.Lista.Add(("chrome", 12, 300 * 1048576L));
        src.Lista.Add(("lsass", 13, 1));
        src.Lista.Add(("jogo", 14, 1));
        var plano = new GameBoosterService(src).Planejar();
        Assert.Equal(2, plano.Count);
        Assert.Equal("chrome", plano[0].Processo);
        Assert.Equal(2, plano[0].Instancias);
        Assert.Equal(500, plano[0].RamMb);
    }

    [Fact]
    public void Booster_NuncaEncerraProtegidosNemDesconhecidos()
    {
        var src = new FakeProcs();
        src.Lista.Add(("OneDrive", 10, 50 * 1048576L));
        src.Lista.Add(("explorer", 11, 1));
        src.Lista.Add(("vgc", 12, 1));
        src.Lista.Add(("Tosco", 13, 1));
        src.Lista.Add(("jogo", 14, 1));
        var r = new GameBoosterService(src).Executar(new[] { "OneDrive", "explorer", "vgc", "Tosco", "jogo" });
        Assert.Equal(new[] { 10 }, src.Mortos);
        Assert.Equal(1, r.Encerrados);
        Assert.Equal(50, r.RamLiberadaMb);
        Assert.Equal(4, r.Ignorados.Count);
    }

    [Fact]
    public void Booster_RegistraFalhas()
    {
        var src = new ThrowingProcs();
        var r = new GameBoosterService(src).Executar(new[] { "OneDrive" });
        Assert.Equal(0, r.Encerrados);
        Assert.Single(r.Falhas);
    }

    private sealed class ThrowingProcs : IProcessSource
    {
        public IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar() => new List<(string, int, long)> { ("OneDrive", 1, 1) };
        public void Encerrar(int pid) => throw new InvalidOperationException("acesso negado");
    }

    [Fact]
    public void ToscoService_BloqueiaAplicarInseguroNoModoSeguro_ENuncaToca()
    {
        using var h = new TestHive();
        var inseguro = h.Tweak("inseg", new[] { h.Reg_("a", "dword", 1) }, anticheat: false);
        var svc = new ToscoService(new[] { inseguro }, Perfil(), h.Reg, h.Runner, h.NewBackup());

        var r = svc.Aplicar("inseg", true);
        Assert.False((bool)r.GetType().GetProperty("ok")!.GetValue(r)!);
        Assert.Null(h.Reg.Read("HKCU", h.Path, "a"));

        var r2 = svc.Aplicar("inseg", false);
        Assert.True((bool)r2.GetType().GetProperty("ok")!.GetValue(r2)!);
        Assert.Equal("1", h.Reg.Read("HKCU", h.Path, "a")!.Data);
    }
}
