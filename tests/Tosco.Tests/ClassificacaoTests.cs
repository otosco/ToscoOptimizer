using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Tests;

/// <summary>Classificação honesta do ganho (campo obrigatório e coerente), catálogo ampliado e pré-checagens.</summary>
public class ClassificacaoTests
{
    private static string BuiltinJson => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json"));
    private static List<TweakDefinition> Catalogo => TweakCatalog.ParseAndValidate(BuiltinJson);

    private static TweakDefinition Base(string cls = "marginal", string fps = "0%", string badge = "Baixo", string risco = "seguro", string just = "Justificativa de teste com mais de vinte caracteres.")
    {
        using var h = new TestHive();
        var t = h.Tweak("c1", new[] { h.Reg_("a", "dword", 1) });
        t.Classificacao = cls; t.JustificativaClassificacao = just; t.Metricas.FpsMedio = fps; t.ImpactoBadge = badge; t.Risco = risco;
        return t;
    }

    // ---------- catálogo ----------

    [Fact]
    public void Catalogo_TodoTweakTemClassificacaoValidaEJustificativa()
    {
        foreach (var t in Catalogo)
        {
            Assert.Contains(t.Classificacao, ClassificacaoGanho.Validas);
            Assert.True(t.JustificativaClassificacao.Trim().Length >= 20, t.Id + " justificativa curta");
        }
    }

    [Fact]
    public void Catalogo_PlaceboEMarginalNuncaPrometemGanhoGrande()
    {
        foreach (var t in Catalogo.Where(x => x.Classificacao is "placebo" or "marginal"))
        {
            var teto = ClassificacaoGanho.TetoFpsPercentual(t.Classificacao)!.Value;
            var declarado = TweakCatalog.MaiorPercentual(t.Metricas.FpsMedio);
            if (declarado is double d) Assert.True(d <= teto, $"{t.Id} ({t.Classificacao}) declara {d}% em fps_medio");
            Assert.DoesNotMatch(@"^\s*alto", t.ImpactoBadge.ToLowerInvariant());
        }
    }

    [Fact]
    public void Catalogo_RiscoSegurancaEhAvancadoENuncaAnticheatSafe()
    {
        var riscos = Catalogo.Where(t => t.Classificacao == "risco_seguranca").ToList();
        Assert.Contains(riscos, t => t.Id == "sec_disable_hvci");
        Assert.Contains(riscos, t => t.Id == "sec_disable_vbs");
        Assert.Contains(riscos, t => t.Id == "kernel_disable_spectre_meltdown");
        Assert.All(riscos, t => { Assert.Equal("avancado", t.Risco); Assert.False(t.AnticheatSafe); });
    }

    [Fact]
    public void Catalogo_GanhoComprovadoEhRaroETemJustificativaDetalhada()
    {
        var comprovados = Catalogo.Where(t => t.Classificacao == "ganho_comprovado").ToList();
        Assert.NotEmpty(comprovados);
        Assert.True(comprovados.Count <= Catalogo.Count / 10, "ganho_comprovado deve ser raro");
        Assert.All(comprovados, t => Assert.True(t.JustificativaClassificacao.Length >= 60, t.Id));
    }

    private static readonly string[] NovosDoRelatorio =
    {
        "net_nic_disable_vendor_power_saving", "cpu_disable_throttle_states", "kernel_ntfs_disable_8dot3_creation", "debloat_svchost_no_split",
        "debloat_disable_wsearch", "net_disable_teredo_policy", "debloat_disable_wer_policy", "debloat_disable_activity_feed",
        "debloat_disable_consumer_features", "debloat_disable_location_policy", "debloat_disable_diag_data_tasks", "debloat_disable_perftrack",
        "debloat_ui_effects_extra", "debloat_disable_dynamic_lighting", "cpu_epp_performance", "input_powercfg_usb_selective_suspend_off",
        "input_powercfg_usb3_link_power_off", "cpu_powercfg_disk_idle_never", "debloat_disable_recall", "debloat_disable_click_to_do",
        "debloat_disable_taskbar_chat", "debloat_disable_remote_assistance", "debloat_explorer_show_extensions"
    };

    [Fact]
    public void NovosTweaks_EstaoNoCatalogo_SemDuplicatas_ENenhumGanhoComprovado()
    {
        var cat = Catalogo;
        Assert.Equal(cat.Count, cat.Select(t => t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var id in NovosDoRelatorio)
        {
            var t = cat.SingleOrDefault(x => x.Id == id);
            Assert.NotNull(t);
            Assert.True(t!.AnticheatSafe, id + " deve ser anticheat_safe");
            Assert.False(AntiCheatGuard.TouchesSensitive(t), id);
            Assert.NotEqual("ganho_comprovado", t.Classificacao);
            Assert.NotEqual("risco_seguranca", t.Classificacao);
        }
        Assert.True(cat.Count >= 69 + NovosDoRelatorio.Length);
    }

    [Fact]
    public void Catalogo_NaoContemItensRejeitados()
    {
        var todos = Catalogo.SelectMany(t => t.Aplicar.Select(a => (t, a))).ToList();
        // sem exclusões/desligamento do Defender, sem prioridade Tempo real, sem FTH (Vanguard avisa), sem mitigações extras
        Assert.DoesNotContain(todos, x => (x.a.Caminho ?? "").Contains("Windows Defender", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, x => (x.a.Nome ?? "").Contains("DisableRealtimeMonitoring", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, x => (x.a.Caminho ?? "").EndsWith(@"Microsoft\FTH", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, x => (x.a.Nome ?? "").Contains("CpuPriorityClass", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, x => x.a.Tipo == "service" && x.a.Inicio == "disabled" && x.a.Nome is "wuauserv" or "WaaSMedicSvc" or "wscsvc" or "MMCSS" or "WinDefend" or "BITS");
    }

    [Fact]
    public void Placebos_NovosSoEntramComoDebloatOuPrivacidade_ComTextoHonesto()
    {
        foreach (var t in Catalogo.Where(x => NovosDoRelatorio.Contains(x.Id) && x.Classificacao == "placebo"))
        {
            Assert.Equal("debloat", t.Categoria);
            Assert.Contains("Placebo", t.GanhoReal);
        }
    }

    [Fact]
    public void PerfisProntos_NaoAplicamPlaceboNemAjustesSomenteManuais()
    {
        var cat = Catalogo;
        using var h = new TestHive();
        var svc = new ToscoService(cat, new HardwareProfile { WindowsBuild = 26100 }, h.Reg, h.Runner, h.NewBackup());
        foreach (var p in svc.Perfis.PerfisProntos().Where(x => !x.ReverterTudo))
        {
            Assert.NotEmpty(p.Aplicar);
            foreach (var id in p.Aplicar)
                Assert.NotEqual("placebo", cat.Single(x => x.Id == id).Classificacao);
            foreach (var id in new[] { "debloat_disable_wsearch", "net_disable_teredo_policy", "debloat_svchost_no_split", "kernel_ntfs_disable_8dot3_creation", "debloat_disable_spooler", "kernel_fast_shutdown_timeouts", "gpu_disable_d3cold" })
                Assert.DoesNotContain(id, p.Aplicar);
        }
    }

    // ---------- validador ----------

    [Fact]
    public void Validador_ExigeClassificacaoEJustificativa()
    {
        var sem = Base(cls: "");
        Assert.Contains(TweakCatalog.Validate(new[] { sem }), e => e.Contains("'classificacao'"));
        var invalida = Base(cls: "genial");
        Assert.Contains(TweakCatalog.Validate(new[] { invalida }), e => e.Contains("classificacao inválida"));
        var semJust = Base(just: "curta");
        Assert.Contains(TweakCatalog.Validate(new[] { semJust }), e => e.Contains("justificativa_classificacao"));
    }

    [Fact]
    public void Validador_RejeitaClassificacaoIncoerenteComGanhoDeclarado()
    {
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "placebo", fps: "+5% a +10%") }), e => e.Contains("incoerente"));
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "marginal", fps: "0% a +12%") }), e => e.Contains("incoerente"));
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "marginal", badge: "Alto em latência") }), e => e.Contains("impacto_badge"));
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "placebo", badge: "Médio em FPS") }), e => e.Contains("impacto_badge"));
        Assert.Empty(TweakCatalog.Validate(new[] { Base(cls: "marginal", fps: "0% a +3%") }));
        Assert.Empty(TweakCatalog.Validate(new[] { Base(cls: "placebo", fps: "0% a +0,5%") }));
    }

    [Fact]
    public void Validador_GanhoComprovadoExigeJustificativaDetalhada_ERiscoSegurancaExigeAvancado()
    {
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "ganho_comprovado") }), e => e.Contains("60 caracteres"));
        Assert.Contains(TweakCatalog.Validate(new[] { Base(cls: "risco_seguranca", risco: "seguro") }), e => e.Contains("avancado"));
        Assert.Empty(TweakCatalog.Validate(new[] { Base(cls: "risco_seguranca", risco: "avancado") }));
    }

    [Theory]
    [InlineData("0% a +3%", 3.0)]
    [InlineData("-2% a +0,5%", 2.0)]
    [InlineData("Nenhum", null)]
    [InlineData("+1% a +10% (varia)", 10.0)]
    public void MaiorPercentual_LeNumerosComVirgulaEIntervalos(string txt, double? esperado)
        => Assert.Equal(esperado, TweakCatalog.MaiorPercentual(txt));

    [Fact]
    public void CustomSemClassificacao_CarregaComoMarginalConservador()
    {
        using var h = new TestHive();
        var custom = Path.Combine(h.Dir, "custom_tweaks.json");
        var def = h.Tweak("legado", new[] { h.Reg_("a", "dword", 1) });
        def.Classificacao = ""; def.JustificativaClassificacao = "";
        File.WriteAllText(custom, TweakCatalog.Serialize(new[] { def }));
        var merged = TweakCatalog.LoadMerged(BuiltinJson, custom);
        var t = merged.Single(x => x.Id == "legado");
        Assert.True(t.Personalizado);
        Assert.Equal("marginal", t.Classificacao);
        Assert.False(string.IsNullOrWhiteSpace(t.JustificativaClassificacao));
    }

    // ---------- engine: novo tweak powercfg reverte ao valor original ----------

    [Fact]
    public void TweakNovoPowercfg_CapturaOriginalEReverteExato()
    {
        using var h = new TestHive();
        var t = Catalogo.Single(x => x.Id == "cpu_epp_performance");
        var a = t.Aplicar[0];
        h.Runner.Power[$"{a.Subgrupo}|{a.Configuracao}"] = 33; // valor personalizado do usuário (não o padrão 50)
        var e = h.NewEngine();
        Assert.True(e.Apply(t).Ok);
        Assert.Equal(0u, h.Runner.Power[$"{a.Subgrupo}|{a.Configuracao}"]);
        Assert.True(e.Revert(t).Ok);
        Assert.Equal(33u, h.Runner.Power[$"{a.Subgrupo}|{a.Configuracao}"]);
    }

    // ---------- pré-checagens ----------

    private static HardwareProfile Hw(bool notebook) => new() { Notebook = notebook, WindowsBuild = 26100 };

    [Fact]
    public void PreCheck_NotebookEAjusteDeEnergia_Avisa()
    {
        var t = Catalogo.Single(x => x.Id == "cpu_epp_performance");
        Assert.Contains(PreChecks.Avisos(t, Hw(true), new List<string>()), a => a.Contains("Notebook"));
        Assert.DoesNotContain(PreChecks.Avisos(t, Hw(false), new List<string>()), a => a.Contains("Notebook"));
        var semEnergia = Catalogo.Single(x => x.Id == "debloat_explorer_show_extensions");
        Assert.Empty(PreChecks.Avisos(semEnergia, Hw(true), new List<string>()));
    }

    [Fact]
    public void PreCheck_AntiCheatDetectado_AvisaApenasAjustesNaoSeguros_ERiscoSegurancaSempreAvisa()
    {
        var anticheats = new List<string> { "Vanguard (VALORANT)" };
        var hvci = Catalogo.Single(x => x.Id == "sec_disable_hvci");
        var avisos = PreChecks.Avisos(hvci, Hw(false), anticheats);
        Assert.Contains(avisos, a => a.Contains("Vanguard"));
        Assert.Contains(avisos, a => a.Contains("proteção de segurança"));

        var seguro = Catalogo.Single(x => x.Id == "debloat_disable_recall");
        Assert.Empty(PreChecks.Avisos(seguro, Hw(false), anticheats));
        Assert.DoesNotContain(PreChecks.Avisos(hvci, Hw(false), new List<string>()), a => a.Contains("Anti-cheat"));
    }

    [Fact]
    public void AntiCheatDetector_ListaSemRepeticaoEIgnoraFalhasDeLeitura()
    {
        var achados = AntiCheatDetector.Detectar(s => s is "vgc" or "vgk" or "BEService");
        Assert.Equal(new[] { "Vanguard (VALORANT)", "BattlEye" }, achados);
        Assert.Empty(AntiCheatDetector.Detectar(_ => throw new InvalidOperationException("sem acesso")));
        Assert.Empty(AntiCheatDetector.Detectar(_ => false));
    }

    // ---------- SPA ----------

    [Fact]
    public void Spa_MostraSeloEFiltraPorClassificacao_SemInnerHtml()
    {
        string W(string n) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", n));
        var js = W("app.js");
        foreach (var s in new[] { "classificacao", "justificativa_classificacao", "classFilter", "ganho_comprovado", "marginal", "placebo", "risco_seguranca", "avisos", "anticheats_detectados" })
            Assert.Contains(s, js);
        Assert.DoesNotContain("innerHTML", js);
        var css = W("styles.css");
        foreach (var c in new[] { ".b-cls", ".b-cls-ganho_comprovado", ".b-cls-placebo", ".b-cls-risco_seguranca" })
            Assert.Contains(c, css);
    }
}
