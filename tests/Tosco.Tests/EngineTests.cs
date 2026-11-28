using Tosco.Core.Backup;
using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Tests;

public class EngineTests
{
    [Fact]
    public void Verify_ReflitoEstadoReal_NaoArquivoLocal()
    {
        using var h = new TestHive();
        var t = h.Tweak("v1", new[] { h.Reg_("a", "dword", 5), h.Reg_("b", "string", "x") });
        var e = h.NewEngine();
        Assert.Equal(TweakState.Inativo, e.Verify(t).Estado);

        h.Reg.Write("HKCU", h.Path, "a", "dword", "5");
        Assert.Equal(TweakState.Parcial, e.Verify(t).Estado);

        h.Reg.Write("HKCU", h.Path, "b", "string", "x");
        Assert.Equal(TweakState.Ativo, e.Verify(t).Estado);

        // alguém altera por fora: o Tosco enxerga imediatamente
        h.Reg.Write("HKCU", h.Path, "a", "dword", "0");
        Assert.Equal(TweakState.Parcial, e.Verify(t).Estado);
    }

    [Fact]
    public void Apply_CapturaOriginalUmaVez_ERevertRestaura()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "a", "dword", "1");               // existia
        var t = h.Tweak("t1", new[] { h.Reg_("a", "dword", 9), h.Reg_("novo", "string", "z") });
        var e = h.NewEngine();

        var r = e.Apply(t);
        Assert.True(r.Ok, string.Join(";", r.Erros));
        Assert.Equal("9", h.Reg.Read("HKCU", h.Path, "a")!.Data);
        Assert.Equal("z", h.Reg.Read("HKCU", h.Path, "novo")!.Data);
        Assert.Equal(TweakState.Ativo, e.Verify(t).Estado);

        // reaplicar com outro valor não pode sobrescrever o backup de fábrica
        var t2 = h.Tweak("t2", new[] { h.Reg_("a", "dword", 77) });
        e.Apply(t2);
        var entry = e.Backup.Get(ActionExecutor.Key(h.Reg_("a", "dword", 0)))!;
        Assert.Equal("1", entry.ValorOriginal);
        Assert.Equal(new[] { "t1", "t2" }, entry.Tweaks.OrderBy(x => x));

        var rev = e.Revert(t);
        Assert.True(rev.Ok);
        Assert.Equal("1", h.Reg.Read("HKCU", h.Path, "a")!.Data);
        Assert.Null(h.Reg.Read("HKCU", h.Path, "novo")); // não existia -> removido
    }

    [Fact]
    public void Backup_MarcaNotExisted_EPersisteEmJson()
    {
        using var h = new TestHive();
        var t = h.Tweak("t", new[] { h.Reg_("inexistente", "dword", 3) });
        var e = h.NewEngine();
        e.Apply(t);

        Assert.True(File.Exists(h.BackupPath));
        var texto = File.ReadAllText(h.BackupPath);
        Assert.Contains("__NOT_EXISTED__", texto);

        // novo BackupStore (novo processo) lê o mesmo arquivo
        var recarregado = h.NewBackup();
        Assert.Equal(1, recarregado.Count);
        Assert.True(recarregado.All()[0].NaoExistia);
        Assert.False(File.Exists(h.BackupPath + ".tmp"), "gravação atômica não deve deixar .tmp");
    }

    [Fact]
    public void Apply_FalhaParcial_FazRollbackAutomatico()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "a", "dword", "1");
        h.Runner.FailBcdSet = true;
        var t = h.Tweak("rb", new[]
        {
            h.Reg_("a", "dword", 50),
            new TweakAction { Tipo = "bcdedit", Configuracao = "disabledynamictick", Valor = "yes" }
        });
        var e = h.NewEngine();
        var r = e.Apply(t);

        Assert.False(r.Ok);
        Assert.Equal(0, r.Alteracoes);
        Assert.Equal("1", h.Reg.Read("HKCU", h.Path, "a")!.Data); // voltou ao original
    }

    [Fact]
    public void RestoreFactory_RestauraTudoELimpaBackup()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "a", "dword", "1");
        h.Reg.Write("HKCU", h.Path, "s", "string", "orig");
        var e = h.NewEngine();
        e.Apply(h.Tweak("x", new[] { h.Reg_("a", "dword", 2), h.Reg_("n", "dword", 3) }));
        e.Apply(h.Tweak("y", new[] { h.Reg_("s", "string", "mod") }));

        var r = e.RestoreFactory();
        Assert.True(r.Ok, string.Join(";", r.Erros));
        Assert.Equal("1", h.Reg.Read("HKCU", h.Path, "a")!.Data);
        Assert.Equal("orig", h.Reg.Read("HKCU", h.Path, "s")!.Data);
        Assert.Null(h.Reg.Read("HKCU", h.Path, "n"));
        Assert.Equal(0, e.Backup.Count);
    }

    [Fact]
    public void Revert_SemBackup_UsaPadraoDeclarado()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "a", "dword", "9");
        var t = h.Tweak("fb", new[] { h.Reg_("a", "dword", 9) }, new[] { h.Reg_("a", "dword", 4) });
        var e = h.NewEngine();
        var r = e.Revert(t);
        Assert.True(r.Ok);
        Assert.Equal("4", h.Reg.Read("HKCU", h.Path, "a")!.Data);
    }

    [Fact]
    public void Verify_Ausente_Funciona()
    {
        using var h = new TestHive();
        var t = h.Tweak("aus", new[] { h.Reg_("a", "dword", 1) }, verificar: new[] { h.Reg_("a", "dword", null, ausente: true) });
        var e = h.NewEngine();
        Assert.Equal(TweakState.Ativo, e.Verify(t).Estado);
        h.Reg.Write("HKCU", h.Path, "a", "dword", "1");
        Assert.Equal(TweakState.Inativo, e.Verify(t).Estado);
    }

    [Theory]
    [InlineData("dword", "4294967295")]
    [InlineData("dword", "0")]
    [InlineData("qword", "1234567890123")]
    [InlineData("string", "Olá Mundo")]
    [InlineData("expand_string", "%SystemRoot%\\x")]
    [InlineData("multi_string", "a\nb\nc")]
    [InlineData("binary", "DEADBEEF")]
    public void RegistryAccessor_RoundTrip_TodosOsTipos(string kind, string data)
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "v", kind, data);
        var lido = h.Reg.Read("HKCU", h.Path, "v")!;
        Assert.Equal(kind, lido.Kind);
        Assert.Equal(data, lido.Data);
        Assert.True(ActionValue.Equal(lido, kind, data));
    }

    [Fact]
    public void Bcdedit_AplicaVerificaERevertePeloRunner()
    {
        using var h = new TestHive();
        var t = h.Tweak("bcd", new[] { new TweakAction { Tipo = "bcdedit", Configuracao = "disabledynamictick", Valor = "yes" } },
            new[] { new TweakAction { Tipo = "bcdedit", Configuracao = "disabledynamictick", Ausente = true } });
        var e = h.NewEngine();
        Assert.Equal(TweakState.Inativo, e.Verify(t).Estado);
        Assert.True(e.Apply(t).Ok);
        Assert.Equal("Yes", h.Runner.Bcd["disabledynamictick"], ignoreCase: true);
        Assert.Equal(TweakState.Ativo, e.Verify(t).Estado);
        Assert.True(e.Revert(t).Ok);
        Assert.False(h.Runner.Bcd.ContainsKey("disabledynamictick")); // não existia -> /deletevalue
    }

    [Fact]
    public void Powercfg_LeValorACIndependenteDeIdioma_EReverte()
    {
        using var h = new TestHive();
        const string sub = "54533251-82be-4824-96c1-47b60b740d00", cfg = "893dee8e-2bef-41e0-89c6-b55d0929964c";
        h.Runner.Power[$"{sub}|{cfg}"] = 5;
        var t = h.Tweak("pc", new[] { new TweakAction { Tipo = "powercfg", Subgrupo = sub, Configuracao = cfg, Valor = "100" } });
        var e = h.NewEngine();
        Assert.Equal(TweakState.Inativo, e.Verify(t).Estado);
        Assert.True(e.Apply(t).Ok);
        Assert.Equal(100u, h.Runner.Power[$"{sub}|{cfg}"]);
        Assert.Equal(TweakState.Ativo, e.Verify(t).Estado);
        Assert.True(e.Revert(t).Ok);
        Assert.Equal(5u, h.Runner.Power[$"{sub}|{cfg}"]);
    }

    [Fact]
    public void Service_Inexistente_EhNaoAplicavel_ENaoCriaChave()
    {
        using var h = new TestHive();
        var t = h.Tweak("svc", new[] { new TweakAction { Tipo = "service", Nome = "ToscoServicoQueNaoExiste", Inicio = "disabled" } });
        var e = h.NewEngine();
        Assert.Equal(TweakState.NaoAplicavel, e.Verify(t).Estado);
        var r = e.Apply(t);
        Assert.False(r.Ok);
        Assert.False(h.Reg.KeyExists("HKLM", @"SYSTEM\CurrentControlSet\Services\ToscoServicoQueNaoExiste"));
    }

    [Fact]
    public void Service_Existente_ExpandePara_StartDoRegistro()
    {
        using var h = new TestHive();
        var exec = new ActionExecutor(h.Reg, h.Runner);
        var exp = exec.Expand(new TweakAction { Tipo = "service", Nome = "Dnscache", Inicio = "disabled" });
        var c = Assert.Single(exp);
        Assert.Equal("Start", c.Nome);
        Assert.Equal("4", c.Valor);
    }

    [Fact]
    public void BackupCorrompido_NaoEhSobrescritoSilenciosamente()
    {
        using var h = new TestHive();
        Directory.CreateDirectory(Path.GetDirectoryName(h.BackupPath)!);
        File.WriteAllText(h.BackupPath, "{ corrompido");
        Assert.Throws<InvalidDataException>(() => h.NewBackup());
        Assert.Equal("{ corrompido", File.ReadAllText(h.BackupPath));
    }
}
