using System.Security;
using System.Text;
using Tosco.Core.Diagnostics;
using Tosco.Core.Diff;
using Tosco.Core.Engine;
using Xunit;

namespace Tosco.Tests;

/// <summary>Registro falso: lança SecurityException/UnauthorizedAccessException em chaves "protegidas".</summary>
internal sealed class RegistroProtegido : RegistryAccessor
{
    public override IReadOnlyList<string> SubKeyNames(string hive, string path) => path switch
    {
        "Raiz" => new[] { "Livre", "SAM", "Negada", "Io" },
        _ => Array.Empty<string>()
    };

    public override IReadOnlyList<string> ValueNames(string hive, string path) => path switch
    {
        "Raiz\\SAM" => throw new SecurityException("Requested registry access is not allowed."),
        "Raiz\\Negada" => throw new UnauthorizedAccessException(),
        "Raiz\\Io" => throw new IOException("chave em uso"),
        "Raiz\\Livre" => new[] { "Valor" },
        _ => Array.Empty<string>()
    };

    public override ActionValue? Read(string hive, string path, string name) =>
        path == "Raiz\\Livre" ? new ActionValue("dword", "1") : null;
}

public class Fase6Tests
{
    // ---------- Snapshot ----------
    [Fact]
    public void Snapshot_PulaChavesProtegidasSemAbortar_EContaIgnoradas()
    {
        var snap = RegistrySnapshot.Capture(new RegistroProtegido(), new[] { new SnapshotRoot("HKLM", "Raiz") });
        Assert.Equal(3, snap.IgnoradasPorPermissao);
        Assert.Single(snap.Valores);
        Assert.Contains(snap.Valores, kv => kv.Key.Contains("Livre") && kv.Value == "dword:1");
    }

    [Fact]
    public void SnapshotService_CapturaECompara_PontaAPonta_ComHiveDeTeste()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "A", "dword", "1");
        var svc = new SnapshotDiffService(h.Reg, h.Runner, new[] { new SnapshotRoot("HKCU", h.Path) });
        var antes = svc.Capturar();
        Assert.Equal(0, antes.ChavesIgnoradas);
        h.Reg.Write("HKCU", h.Path, "A", "dword", "2");
        h.Reg.Write("HKCU", h.Path, "B", "dword", "5");
        var analise = svc.Comparar(antes);
        Assert.True(analise.TotalBruto >= 2);
    }

    [Fact]
    public void SnapshotService_ComRegistroProtegido_NaoLancaExcecao()
    {
        var svc = new SnapshotDiffService(new RegistroProtegido(), new FakeRunner(), new[] { new SnapshotRoot("HKLM", "Raiz") });
        var snap = svc.Capturar();
        Assert.Equal(3, snap.ChavesIgnoradas);
        var analise = svc.Comparar(snap);
        Assert.NotNull(analise);
    }

    // ---------- Cache ----------
    [Fact]
    public void Cache_ArquivoEmUsoEPuladoENaoDerrubaALimpeza()
    {
        using var h = new TestHive();
        var dir = Path.Combine(h.Dir, "cache");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "a.bin"), new byte[2048]);
        File.WriteAllBytes(Path.Combine(dir, "b.bin"), new byte[2048]);
        var travado = Path.Combine(dir, "travado.bin");
        File.WriteAllBytes(travado, new byte[1024]);
        var cc = new CacheCleaner(new[] { new CacheAlvo("t", "Teste", dir, "aviso") });
        LimpezaCacheResult r;
        using (new FileStream(travado, FileMode.Open, FileAccess.Read, FileShare.None))
            r = cc.Limpar(new[] { "t" });
        Assert.Equal(2, r.ArquivosRemovidos);
        Assert.Equal(1, r.ArquivosEmUso);
        Assert.True(File.Exists(travado));
        Assert.False(File.Exists(Path.Combine(dir, "a.bin")));
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public void Cache_LimparSemIds_IgnoraAlvosDesmarcadosPorPadrao()
    {
        using var h = new TestHive();
        var d1 = Path.Combine(h.Dir, "c1");
        var d2 = Path.Combine(h.Dir, "c2");
        Directory.CreateDirectory(d1);
        Directory.CreateDirectory(d2);
        File.WriteAllText(Path.Combine(d1, "x"), "x");
        File.WriteAllText(Path.Combine(d2, "y"), "y");
        var cc = new CacheCleaner(new[] { new CacheAlvo("a", "A", d1, ""), new CacheAlvo("b", "B", d2, "", MarcadoPadrao: false) });
        cc.Limpar();
        Assert.False(File.Exists(Path.Combine(d1, "x")));
        Assert.True(File.Exists(Path.Combine(d2, "y")));
    }

    [Fact]
    public void Cache_AlvosPadrao_ContemListaEsperada_PrefetchDesmarcado_SemLogsDeEventos()
    {
        var alvos = CacheCleaner.AlvosPadrao();
        Assert.Equal(alvos.Count, alvos.Select(a => a.Id).Distinct().Count());
        foreach (var id in new[] { "temp_usuario", "temp_windows", "prefetch", "nvidia_perdriver_dxcache", "nvidia_lowlow_dxcache",
                                    "nvidia_lowlow_glcache", "nvidia_computecache", "nvidia_dxcache", "nvidia_glcache", "dx_shader_cache" })
            Assert.Contains(alvos, a => a.Id == id);
        var prefetch = alvos.Single(a => a.Id == "prefetch");
        Assert.False(prefetch.MarcadoPadrao);
        Assert.Contains("FPS", prefetch.Aviso);
        Assert.DoesNotContain(alvos, a => a.Caminho.Contains("winevt", StringComparison.OrdinalIgnoreCase));
        Assert.All(alvos, a => Assert.True(CacheCleaner.CaminhoSeguro(a.Caminho), a.Caminho));
    }

    // ---------- Ponto de restauração ----------
    private sealed class RunnerCaptura : ICommandRunner
    {
        public string Exe = "", Args = "";
        public CommandResult Resposta = new(0, "TOSCO_OK", "");
        public CommandResult Run(string exe, string args) { Exe = exe; Args = args; return Resposta; }
    }

    [Fact]
    public void RestorePoint_UsaEncodedCommandSemAspas_ERoundTripDoScript()
    {
        var r = new RunnerCaptura();
        var res = RestorePoint.Criar(r);
        Assert.True(res.Ok);
        Assert.Equal("powershell", r.Exe);
        Assert.DoesNotContain("\"", r.Args);
        var b64 = r.Args[(r.Args.IndexOf("-EncodedCommand ", StringComparison.Ordinal) + "-EncodedCommand ".Length)..];
        Assert.Equal(RestorePoint.Script, Encoding.Unicode.GetString(Convert.FromBase64String(b64)));
        Assert.Contains("Enable-ComputerRestore", RestorePoint.Script);
        Assert.Contains("SystemRestorePointCreationFrequency", RestorePoint.Script);
    }

    [Theory]
    [InlineData(0, "TOSCO_OK", "", true, "sucesso")]
    [InlineData(0, "TOSCO_SEM_NOVO_PONTO", "", false, "24 horas")]
    [InlineData(1, "TOSCO_ERRO: ... 1440 minutos", "", false, "24 horas")]
    [InlineData(1, "TOSCO_ERRO: Proteção desativada", "", false, "Proteção do Sistema")]
    [InlineData(1, "TOSCO_ERRO: falha qualquer", "", false, "falha qualquer")]
    [InlineData(-1, "", "timeout", false, "Tempo esgotado")]
    public void RestorePoint_InterpretaResultados(int code, string so, string se, bool ok, string trecho)
    {
        var r = RestorePoint.Interpretar(new CommandResult(code, so, se));
        Assert.Equal(ok, r.Ok);
        Assert.Contains(trecho, r.Mensagem);
    }
}
