using System.Text.RegularExpressions;
using Tosco.Core.Diagnostics;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Tests;

public class Fase4Tests
{
    private static string Wwwroot(string arquivo) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", arquivo));

    private static HardwareProfile Hw(Action<HardwareProfile>? ajuste = null)
    {
        var hw = new HardwareProfile { CpuNome = "AMD Ryzen 5 5600", CpuFabricante = "AuthenticAMD", RamGb = 16, RamTipo = "DDR4", RamModulos = 2, RamMhzNominal = 3200, RamMhzConfigurado = 3200, WindowsBuild = 22631 };
        ajuste?.Invoke(hw);
        return hw;
    }

    private static DiagnosticItem Diag(string id, string valor, string nivel = "info") => new(id, id, valor, nivel, "explicacao");

    // ---------- Dashboard ----------

    [Fact]
    public void Dashboard_RamAbaixoDoNominal_AlertaXmp()
    {
        var a = DashboardAnalyzer.Analisar(Hw(h => h.RamMhzConfigurado = 2133), Array.Empty<DiagnosticItem>());
        var xmp = Assert.Single(a, x => x.Id == "ram_xmp");
        Assert.Equal("atencao", xmp.Nivel);
        Assert.Contains("XMP", xmp.Titulo + xmp.Detalhe);
    }

    [Fact]
    public void Dashboard_RamNoPadraoJedecSemNominalMaior_AlertaPossivelXmp()
    {
        var a = DashboardAnalyzer.Analisar(Hw(h => { h.RamMhzNominal = 2666; h.RamMhzConfigurado = 2666; }), Array.Empty<DiagnosticItem>());
        Assert.Equal("atencao", Assert.Single(a, x => x.Id == "ram_xmp").Nivel);
    }

    [Fact]
    public void Dashboard_RamComXmpAtivo_NaoAlerta()
    {
        var a = DashboardAnalyzer.Analisar(Hw(), Array.Empty<DiagnosticItem>());
        Assert.Equal("ok", Assert.Single(a, x => x.Id == "ram_xmp").Nivel);
    }

    [Fact]
    public void Dashboard_CanalUnicoEPoucaRam_Alertam()
    {
        var a = DashboardAnalyzer.Analisar(Hw(h => { h.RamModulos = 1; h.RamGb = 8; }), Array.Empty<DiagnosticItem>());
        Assert.Contains(a, x => x.Id == "ram_canal");
        Assert.Contains(a, x => x.Id == "ram_pouca");
    }

    [Fact]
    public void Dashboard_VbsAtivoMpoPadraoEPlanoEquilibrado_GeramAchados()
    {
        var diag = new[]
        {
            Diag("vbs", "Ativada"),
            Diag("mpo", "Padrão do Windows/driver"),
            Diag("plano_energia", "GUID do Esquema de Energia: 381b4222-f694-41f0-9685-ff5bb260df2e  (Equilibrado)")
        };
        var a = DashboardAnalyzer.Analisar(Hw(), diag);
        Assert.Equal("atencao", Assert.Single(a, x => x.Id == "vbs").Nivel);
        Assert.Contains("sec_disable_vbs", Assert.Single(a, x => x.Id == "vbs").TweakIds);
        Assert.Contains(a, x => x.Id == "mpo");
        var plano = Assert.Single(a, x => x.Id == "plano_energia");
        Assert.Equal("atencao", plano.Nivel); // desktop
        Assert.Equal("cpu", plano.Categoria);
    }

    [Fact]
    public void Dashboard_PlanoEquilibradoEmNotebook_ViraInformativo()
    {
        var a = DashboardAnalyzer.Analisar(Hw(h => h.Notebook = true), new[] { Diag("plano_energia", "(Equilibrado) 381b4222") });
        Assert.Equal("info", Assert.Single(a, x => x.Id == "plano_energia").Nivel);
    }

    [Fact]
    public void Dashboard_ListaOrdenadaPorGravidade_ETodoAchadoTemGanhoHonesto()
    {
        var a = DashboardAnalyzer.Analisar(Hw(h => { h.RamMhzConfigurado = 2133; h.RamModulos = 1; }),
            new[] { Diag("mpo", "Padrão"), Diag("vbs", "Ativada") });
        var ordem = a.Select(x => x.Nivel == "atencao" ? 0 : x.Nivel == "info" ? 1 : 2).ToList();
        Assert.Equal(ordem.OrderBy(x => x), ordem);
        Assert.All(a, x => { Assert.False(string.IsNullOrWhiteSpace(x.Ganho)); Assert.False(string.IsNullOrWhiteSpace(x.Detalhe)); });
    }

    [Fact]
    public void Dashboard_SistemaSemGargalos_RetornaTudoCerto()
    {
        var a = DashboardAnalyzer.Analisar(Hw(), new[] { Diag("vbs", "Desativada/não configurada"), Diag("mpo", "Desativado", "info") });
        Assert.Contains(a, x => x.Id == "tudo_certo");
        Assert.DoesNotContain(a, x => x.Nivel == "atencao");
    }

    [Fact]
    public void Dashboard_AjustesSegurosPendentes_SaoListados()
    {
        var estados = new Dictionary<string, string> { ["sys_game_mode_on"] = "Inativo", ["sys_disable_gamedvr"] = "Ativo", ["input_disable_mouse_acceleration"] = "Parcial" };
        var a = DashboardAnalyzer.Analisar(Hw(), Array.Empty<DiagnosticItem>(), estados);
        var p = Assert.Single(a, x => x.Id == "pendentes");
        Assert.Equal(2, p.TweakIds.Count);
        Assert.DoesNotContain("sys_disable_gamedvr", p.TweakIds);
    }

    // ---------- Ponto de restauração ----------

    private sealed class PsRunner : ICommandRunner
    {
        public int Exit; public string Err = ""; public string? Args;
        public CommandResult Run(string exe, string args) { Args = exe + " " + args; return new(Exit, Exit == 0 ? "TOSCO_OK" : "", Err); }
    }

    private static ToscoService Svc(PsRunner r, TestHive h) =>
        new(Array.Empty<TweakDefinition>(), Hw(), h.Reg, r, h.NewBackup());

    [Fact]
    public void PontoRestauracao_Sucesso_ChamaCheckpointComputer()
    {
        using var h = new TestHive();
        var r = new PsRunner();
        var res = Svc(r, h).CriarPontoRestauracao();
        Assert.True((bool)res.GetType().GetProperty("ok")!.GetValue(res)!);
        Assert.Contains("-EncodedCommand", r.Args);
        var b64 = r.Args[(r.Args.IndexOf("-EncodedCommand ", StringComparison.Ordinal) + "-EncodedCommand ".Length)..];
        Assert.Contains("Checkpoint-Computer", System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(b64)));
        Assert.StartsWith("powershell", r.Args);
    }

    [Fact]
    public void PontoRestauracao_Falha_RetornaMensagemSemLancar()
    {
        using var h = new TestHive();
        var r = new PsRunner { Exit = 1, Err = "Proteção do sistema desativada" };
        var res = Svc(r, h).CriarPontoRestauracao();
        Assert.False((bool)res.GetType().GetProperty("ok")!.GetValue(res)!);
        Assert.Contains("Proteção", (string)res.GetType().GetProperty("mensagem")!.GetValue(res)!);
    }

    // ---------- SPA (wwwroot) ----------

    [Fact]
    public void Spa_IndexReferenciaAssetsEPossuiSecoesDoSpec()
    {
        var html = Wwwroot("index.html");
        Assert.Contains("styles.css", html);
        Assert.Contains("app.js", html);
        Assert.DoesNotContain("<script>", html); // CSP: scripts só de 'self'
        foreach (var rotulo in new[] { "TOSCO", "Criar Ponto de Restauração", "Modo Seguro Anti-Cheat", "Vanguard / FACEIT", "Dashboard", "CPU &amp; Energia",
                     "GPU &amp; Display", "Rede &amp; Ping", "Periféricos", "Debloat", "Kernel", "Game Booster", "Diagnóstico / Limpeza", "Extrator (Snapshot)", "Log de Auditoria" })
            Assert.Contains(rotulo, html);
        // todos os ids usados pelo JS por seletor existem no HTML
        var js = Wwwroot("app.js");
        foreach (Match m in Regex.Matches(js, @"\$\(""#([a-z\-]+)""\)"))
            Assert.True(html.Contains($"id=\"{m.Groups[1].Value}\""), "id ausente no HTML: " + m.Groups[1].Value);
    }

    [Fact]
    public void Spa_JsUsaTodosOsCamposDeTransparenciaEComandosExistentesNaPonte()
    {
        var js = Wwwroot("app.js");
        foreach (var campo in new[] { "o_que_faz", "o_que_nao_faz", "ganho_real", "quando_usar", "metricas", "fps_medio", "fps_1_low", "input_lag", "rede_ping", "impacto_badge", "anticheat_safe", "condicoes" })
            Assert.Contains(campo, js);
        foreach (var texto in new[] { "O que faz", "O que NÃO faz", "Potencial de ganho", "Quando usar", "Anti-Cheat Safe", "Conflito Anti-Cheat" })
            Assert.Contains(texto, Wwwroot("i18n/pt-BR.json")); // textos de UI agora vivem no locale pt-BR (fonte)
        Assert.DoesNotContain("innerHTML", js); // nunca injeta texto do Windows como HTML

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Tosco.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var bridge = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Tosco.App", "Bridge.cs"));
        foreach (Match m in Regex.Matches(js, @"call\(""([A-Za-z]+)"""))
            Assert.Contains($"case \"{m.Groups[1].Value}\"", bridge);
    }

    [Fact]
    public void Spa_CssDefineBadgesDeRiscoEToggle()
    {
        var css = Wwwroot("styles.css");
        foreach (var c in new[] { ".b-seguro", ".b-moderado", ".b-avancado", ".b-ac-ok", ".b-ac-bad", ".slider", ".drawer", ".toast", ".palette" })
            Assert.Contains(c, css);
    }
}
