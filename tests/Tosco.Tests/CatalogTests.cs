using Tosco.Core.Models;

namespace Tosco.Tests;

public class CatalogTests
{
    private static string BuiltinJson => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json"));

    [Fact]
    public void CatalogoEmbutido_ParseiaEValida()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        Assert.True(list.Count >= 55, "Fase 2 exige 55+ tweaks, encontrou " + list.Count);
        Assert.Equal(list.Count, list.Select(t => t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void TodoTweak_TemCamposDeTransparenciaObrigatorios()
    {
        foreach (var t in TweakCatalog.ParseAndValidate(BuiltinJson))
        {
            Assert.False(string.IsNullOrWhiteSpace(t.OQueFaz), t.Id + " o_que_faz");
            Assert.False(string.IsNullOrWhiteSpace(t.OQueNaoFaz), t.Id + " o_que_nao_faz");
            Assert.False(string.IsNullOrWhiteSpace(t.GanhoReal), t.Id + " ganho_real");
            Assert.False(string.IsNullOrWhiteSpace(t.QuandoUsar), t.Id + " quando_usar");
            Assert.False(string.IsNullOrWhiteSpace(t.Metricas.FpsMedio), t.Id + " fps_medio");
            Assert.False(string.IsNullOrWhiteSpace(t.Metricas.Fps1Low), t.Id + " fps_1_low");
            Assert.False(string.IsNullOrWhiteSpace(t.Metricas.InputLag), t.Id + " input_lag");
            Assert.False(string.IsNullOrWhiteSpace(t.Metricas.RedePing), t.Id + " rede_ping");
            Assert.NotNull(t.AnticheatSafe);
            Assert.NotEmpty(t.Aplicar);
            Assert.NotEmpty(t.Reverter);
        }
    }

    [Fact]
    public void TweaksSensiveis_NuncaSaoAnticheatSafe()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        var sensiveis = list.Where(AntiCheatGuard.TouchesSensitive).ToList();
        Assert.Contains(sensiveis, t => t.Id == "sec_disable_hvci");
        Assert.Contains(sensiveis, t => t.Id == "sec_disable_vbs");
        Assert.All(sensiveis, t => Assert.False(t.AnticheatSafe));
    }

    [Fact]
    public void JsonMalformado_LancaCatalogValidationException()
    {
        Assert.Throws<CatalogValidationException>(() => TweakCatalog.Parse("{ nao eh json"));
        Assert.Throws<CatalogValidationException>(() => TweakCatalog.Parse("   "));
    }

    [Fact]
    public void CamposAusentes_SaoReportados()
    {
        const string json = """
        { "tweaks": [ { "id": "x", "categoria": "c", "titulo": "t", "risco": "seguro", "hardware": ["all"],
          "aplicar": [ { "tipo": "registry", "hive": "HKCU", "caminho": "a", "nome": "n", "valor_tipo": "dword", "valor": 1 } ],
          "reverter": [ { "tipo": "registry", "hive": "HKCU", "caminho": "a", "nome": "n", "ausente": true } ] } ] }
        """;
        var ex = Assert.Throws<CatalogValidationException>(() => TweakCatalog.ParseAndValidate(json));
        var texto = string.Join("\n", ex.Erros);
        Assert.Contains("o_que_faz", texto);
        Assert.Contains("o_que_nao_faz", texto);
        Assert.Contains("ganho_real", texto);
        Assert.Contains("quando_usar", texto);
        Assert.Contains("anticheat_safe", texto);
    }

    [Fact]
    public void AcaoInvalida_EhRejeitada()
    {
        var t = new TweakDefinition
        {
            Id = "bad", Categoria = "c", Titulo = "t", Risco = "perigo", AnticheatSafe = true, Hardware = new() { "all" },
            ImpactoBadge = "i", OQueFaz = "a", OQueNaoFaz = "b", GanhoReal = "c", QuandoUsar = "d",
            Metricas = new() { FpsMedio = "a", Fps1Low = "b", InputLag = "c", RedePing = "d" },
            Aplicar = new() { new TweakAction { Tipo = "magia" }, new TweakAction { Tipo = "registry", Hive = "HKXX", Caminho = "a", Nome = "n", ValorTipo = "dword", Valor = "abc" } },
            Reverter = new() { new TweakAction { Tipo = "bcdedit" } }
        };
        var erros = TweakCatalog.Validate(new[] { t });
        Assert.Contains(erros, e => e.Contains("risco inválido"));
        Assert.Contains(erros, e => e.Contains("tipo inválido 'magia'"));
        Assert.Contains(erros, e => e.Contains("hive"));
        Assert.Contains(erros, e => e.Contains("não numérico"));
        Assert.Contains(erros, e => e.Contains("configuracao"));
    }

    [Fact]
    public void IdDuplicado_EhRejeitado()
    {
        using var h = new TestHive();
        var a = h.Tweak("dup", new[] { h.Reg_("a", "dword", 1) });
        var b = h.Tweak("dup", new[] { h.Reg_("b", "dword", 1) });
        Assert.Contains(TweakCatalog.Validate(new[] { a, b }), e => e.Contains("duplicado"));
    }

    [Fact]
    public void ValorNumericoEmJson_ViraString()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        var mpo = list.Single(t => t.Id == "gpu_disable_mpo");
        Assert.Equal("5", mpo.Aplicar[0].Valor);
        var thr = list.Single(t => t.Id == "net_disable_network_throttling");
        Assert.Equal("4294967295", thr.Aplicar[0].Valor);
    }

    [Fact]
    public void CustomTweaks_SaoMescladosEDuplicadosRecusados()
    {
        using var h = new TestHive();
        var custom = Path.Combine(h.Dir, "custom_tweaks.json");
        var def = h.Tweak("meu_custom", new[] { h.Reg_("a", "dword", 1) });
        File.WriteAllText(custom, TweakCatalog.Serialize(new[] { def }));
        var merged = TweakCatalog.LoadMerged(BuiltinJson, custom);
        Assert.True(merged.Single(t => t.Id == "meu_custom").Personalizado);

        var dup = h.Tweak("gpu_disable_mpo", new[] { h.Reg_("a", "dword", 1) });
        File.WriteAllText(custom, TweakCatalog.Serialize(new[] { dup }));
        Assert.Throws<CatalogValidationException>(() => TweakCatalog.LoadMerged(BuiltinJson, custom));
    }

    [Fact]
    public void CustomTweaks_ArquivoInexistente_EhIgnorado()
    {
        var merged = TweakCatalog.LoadMerged(BuiltinJson, Path.Combine(Path.GetTempPath(), "nao_existe_" + Guid.NewGuid() + ".json"));
        Assert.NotEmpty(merged);
    }

    // Seis categorias de desempenho (Fase 2) + privacidade e interface (v1.4.0).
    private static readonly string[] CategoriasFase2 = { "cpu", "gpu", "network", "input", "debloat", "kernel", "privacidade", "interface" };

    [Fact]
    public void Fase2_CatalogoCobreAsSeisCategoriasComPeloMenosUmTweakCada()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        Assert.All(list, t => Assert.Contains(t.Categoria, CategoriasFase2));
        foreach (var c in CategoriasFase2)
            Assert.Contains(list, t => t.Categoria == c);
    }

    [Fact]
    public void Fase2_TextosDeTransparenciaNaoSaoGenericos()
    {
        foreach (var t in TweakCatalog.ParseAndValidate(BuiltinJson))
        {
            Assert.True(t.OQueFaz.Trim().Length >= 40, t.Id + " o_que_faz curto demais");
            Assert.True(t.OQueNaoFaz.Trim().Length >= 30, t.Id + " o_que_nao_faz curto demais");
            Assert.True(t.GanhoReal.Trim().Length >= 30, t.Id + " ganho_real curto demais");
            Assert.True(t.QuandoUsar.Trim().Length >= 20, t.Id + " quando_usar curto demais");
            Assert.NotEqual(t.OQueFaz.Trim(), t.OQueNaoFaz.Trim());
            Assert.False(string.IsNullOrWhiteSpace(t.Metricas.RamCpu), t.Id + " ram_cpu");
        }
    }

    [Fact]
    public void Fase2_TodasAsAcoesDeAplicarEReverterSaoValidas_ECadaTweakEhReversivel()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        Assert.Empty(TweakCatalog.Validate(list));
        foreach (var t in list)
        {
            Assert.All(t.Aplicar, a => Assert.False(a.Ausente, t.Id + ": aplicar n\u00e3o pode ser 'ausente'"));
            // cada alvo de aplicar precisa de um padr\u00e3o declarado equivalente (mesmo tipo e mesmo alvo) em reverter
            foreach (var a in t.Aplicar)
                Assert.Contains(t.Reverter, r => r.Tipo == a.Tipo
                    && string.Equals(r.Nome, a.Nome, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.Caminho, a.Caminho, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.PalavraChave, a.PalavraChave, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.Configuracao, a.Configuracao, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.Subgrupo, a.Subgrupo, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Fase2_ItensObrigatoriosDoSpecEstaoPresentes()
    {
        var list = TweakCatalog.ParseAndValidate(BuiltinJson);
        var all = list.SelectMany(t => t.Aplicar.Select(a => (t, a))).ToList();
        bool Has(Func<TweakAction, bool> f) => all.Any(x => f(x.a));
        Assert.True(Has(a => a.Nome == "Win32PrioritySeparation" && a.Valor == "38"));   // 0x26
        Assert.True(Has(a => a.Nome == "Win32PrioritySeparation" && a.Valor == "40"));   // 0x28
        Assert.True(Has(a => a.Nome == "PowerThrottlingOff"));
        Assert.True(Has(a => a.Nome == "MSISupported" && a.Tipo == "device_property"));
        Assert.True(Has(a => a.Nome == "DevicePriority" && a.Valor == "3"));
        Assert.True(Has(a => a.Nome == "EnableTransparency"));
        Assert.True(Has(a => a.PalavraChave == "*FlowControl"));
        Assert.True(Has(a => a.Nome == "TCPNoDelay" && a.Tipo == "tcp_interface"));
        Assert.True(Has(a => a.Nome == "DODownloadMode"));
        Assert.True(Has(a => a.Nome == "DisableSelectiveSuspend"));
        Assert.True(Has(a => a.Nome == "EnhancedPowerManagementEnabled"));
        Assert.True(Has(a => a.Nome == "MouseDataQueueSize" && a.Valor == "20"));
        Assert.True(Has(a => a.Nome == "KeyboardDataQueueSize" && a.Valor == "20"));
        Assert.True(Has(a => a.Nome == "GlobalTimerResolutionRequests"));
        Assert.True(Has(a => a.Tipo == "schtask" && a.Nome!.EndsWith("UsbCeip")));
        Assert.True(Has(a => a.Nome == "DisableSearchBoxSuggestions"));
        Assert.True(Has(a => a.Configuracao == "tscsyncpolicy" && a.Valor == "Enhanced"));
        var spectre = list.Single(t => t.Id == "kernel_disable_spectre_meltdown");
        Assert.False(spectre.AnticheatSafe);
        Assert.True(AntiCheatGuard.TouchesSensitive(spectre));
        Assert.False(list.Single(t => t.Id == "sec_disable_hvci").AnticheatSafe);
        foreach (var svc in new[] { "DiagTrack", "dmwappushservice", "WerSvc", "MapsBroker", "RetailDemo", "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "NvTelemetryContainer" })
            Assert.True(Has(a => a.Tipo == "service" && a.Nome == svc), svc);
    }

    private sealed class SchtaskRunner : Tosco.Core.Engine.ICommandRunner
    {
        public Dictionary<string, bool> Enabled = new(StringComparer.OrdinalIgnoreCase);
        public Tosco.Core.Engine.CommandResult Run(string exe, string args)
        {
            if (exe != "schtasks") return new(1, "", "n\u00e3o suportado");
            var q = args.IndexOf('"'); var q2 = args.LastIndexOf('"');
            var nome = args.Substring(q + 1, q2 - q - 1);
            if (!Enabled.ContainsKey(nome)) return new(1, "", "n\u00e3o existe");
            if (args.StartsWith("/Query") && args.Contains("/XML"))
                return new(0, $"<Task><Settings><Enabled>{(Enabled[nome] ? "true" : "false")}</Enabled></Settings></Task>", "");
            if (args.StartsWith("/Query")) return new(0, "", "");
            if (args.StartsWith("/Change")) { Enabled[nome] = args.EndsWith("/ENABLE"); return new(0, "", ""); }
            return new(1, "", "");
        }
    }

    [Fact]
    public void Schtask_AplicaVerificaERevertePeloBackup_ETarefaInexistenteEhNaoAplicavel()
    {
        using var h = new TestHive();
        var runner = new SchtaskRunner();
        runner.Enabled["\\T\\Existe"] = true;
        var eng = new Tosco.Core.Engine.TweakEngine(h.Reg, runner, h.NewBackup());
        var t = h.Tweak("tarefa", new[] { new TweakAction { Tipo = "schtask", Nome = "\\T\\Existe", Valor = "disabled" } },
            new[] { new TweakAction { Tipo = "schtask", Nome = "\\T\\Existe", Valor = "enabled" } });
        Assert.Equal(TweakState.Inativo, eng.Verify(t).Estado);
        Assert.True(eng.Apply(t).Ok);
        Assert.False(runner.Enabled["\\T\\Existe"]);
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado);
        Assert.True(eng.Revert(t).Ok);
        Assert.True(runner.Enabled["\\T\\Existe"]);

        var ausente = h.Tweak("tarefa2", new[] { new TweakAction { Tipo = "schtask", Nome = "\\T\\Nao", Valor = "disabled" } },
            new[] { new TweakAction { Tipo = "schtask", Nome = "\\T\\Nao", Valor = "enabled" } });
        Assert.Equal(TweakState.NaoAplicavel, eng.Verify(ausente).Estado);
        Assert.False(eng.Apply(ausente).Ok);
    }

    [Fact]
    public void Registro_ValorPadrao_CriaEPoda_ChaveVaziaAoRemover()
    {
        using var h = new TestHive();
        var padrao = new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path + "\\A\\B", Nome = "(default)", ValorTipo = "string", Valor = "" };
        var eng = h.NewEngine();
        var t = h.Tweak("padrao", new[] { padrao }, new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path + "\\A\\B", Nome = "(default)", Ausente = true } });
        Assert.Empty(TweakCatalog.Validate(new[] { t }));
        Assert.True(eng.Apply(t).Ok);
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado);
        Assert.True(eng.Revert(t).Ok);
        Assert.False(h.Reg.KeyExists("HKCU", h.Path + "\\A\\B"));
    }
}
