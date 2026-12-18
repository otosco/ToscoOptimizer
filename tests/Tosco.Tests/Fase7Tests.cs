using System.Diagnostics;
using Tosco.Core;
using Tosco.Core.Booster;
using Tosco.Core.Diagnostics;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Tests;

/// <summary>Catálogo ampliado (análises 3 e 4), caches AMD/Intel/FontCache, timer de sessão e lembrete de uptime.</summary>
[Collection("Loc")]
public class Fase7Tests
{
    private static string BuiltinJson => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json"));
    private static List<TweakDefinition> Catalogo => TweakCatalog.ParseAndValidate(BuiltinJson);

    private static readonly string[] Marginais =
    {
        "sys_disable_audio_ducking", "input_disable_mousekeys_hotkey", "net_nic_disable_rsc", "debloat_browsers_no_background",
        "debloat_disable_spooler", "gpu_disable_d3cold", "kernel_hpet_clock_padrao", "kernel_ahci_link_power_active",
        "kernel_fast_shutdown_timeouts", "gpu_tdr_delay_estendido"
    };

    private static readonly string[] Placebos =
    {
        "gpu_nvidia_telemetry_tasks_optout", "gpu_intel_dedicated_segment_size", "sys_windows_update_no_auto_reboot",
        "debloat_disable_contentdelivery_extras", "debloat_disable_feedback_prompts", "debloat_disable_appcompat_inventory",
        "debloat_disable_diagtrack_autologgers", "kernel_ntfs_memory_usage_high", "cpu_cooling_policy_active",
        "net_nic_enable_msi_mode", "gpu_d3d_max_prerendered_frames_legado", "sys_mmcss_games_latency_sensitive"
    };

    // ---------- catálogo ----------
    [Fact]
    public void Catalogo_TemOsNovosAjustes_ComClassificacaoHonesta_ENenhumGanhoComprovadoNovo()
    {
        var cat = Catalogo;
        Assert.Equal(154, cat.Count); // 114 + 5 settings do driver NVIDIA + 35 de privacidade/interface (v1.4.0, todos placebo para desempenho)
        Assert.Equal(3, cat.Count(t => t.Classificacao == "ganho_comprovado"));
        Assert.Equal(62, cat.Count(t => t.Classificacao == "marginal"));
        Assert.Equal(86, cat.Count(t => t.Classificacao == "placebo"));
        Assert.Equal(3, cat.Count(t => t.Classificacao == "risco_seguranca"));
        foreach (var id in Marginais) Assert.Equal("marginal", cat.Single(t => t.Id == id).Classificacao);
        foreach (var id in Placebos)
        {
            var t = cat.Single(x => x.Id == id);
            Assert.Equal("placebo", t.Classificacao);
            Assert.StartsWith("Placebo para desempenho", t.GanhoReal);
        }
        foreach (var t in cat.Where(x => Marginais.Concat(Placebos).Contains(x.Id)))
        {
            Assert.True(t.AnticheatSafe);
            Assert.False(AntiCheatGuard.TouchesSensitive(t), t.Id);
            Assert.NotEmpty(t.Aplicar); Assert.NotEmpty(t.Reverter);
        }
    }

    [Fact]
    public void Catalogo_NaoTemItensExcluidos_DownloadsMitigacoesAuditoriaNemBloqueioDoUpdate()
    {
        var acoes = Catalogo.SelectMany(t => t.Aplicar.Select(a => (t, a))).ToList();
        Assert.DoesNotContain(acoes, x => (x.a.Caminho ?? "").Contains("Audit", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(acoes, x => x.a.Tipo == "service" && x.a.Inicio == "disabled" && x.a.Nome is "wuauserv" or "UsoSvc" or "WaaSMedicSvc");
        Assert.DoesNotContain(acoes, x => (x.a.Caminho ?? "").Contains("SmartScreen", StringComparison.OrdinalIgnoreCase)
                                          && x.t.Classificacao != "risco_seguranca");
        Assert.DoesNotContain(acoes, x => (x.a.Caminho ?? "").Contains("kernel", StringComparison.OrdinalIgnoreCase)
                                          && (x.a.Nome ?? "").Contains("MitigationOptions", StringComparison.OrdinalIgnoreCase));
        // nenhum texto promete baixar ou executar binário
        Assert.DoesNotContain(Catalogo, t => t.OQueFaz.Contains("curl", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Placebos_Novos_FicamForaDosPerfisProntos_EOsDeContrapartidaSoManuais()
    {
        var cat = Catalogo;
        using var h = new TestHive();
        var svc = new ToscoService(cat, new HardwareProfile { WindowsBuild = 26100 }, h.Reg, h.Runner, h.NewBackup());
        foreach (var p in svc.Perfis.PerfisProntos().Where(x => !x.ReverterTudo))
        {
            foreach (var id in Placebos) Assert.DoesNotContain(id, p.Aplicar);
            foreach (var id in new[] { "debloat_disable_spooler", "kernel_fast_shutdown_timeouts", "gpu_disable_d3cold" })
                Assert.DoesNotContain(id, p.Aplicar);
        }
        var eq = svc.Perfis.PerfisProntos().Single(x => x.Chave == "equilibrado").Aplicar;
        Assert.DoesNotContain("debloat_browsers_no_background", eq);
    }

    [Fact]
    public void PrioritySeparation_TextosDecodificamOsBits()
    {
        var cat = Catalogo;
        var comp = cat.Single(t => t.Id == "cpu_prio_sep_competitivo");
        Assert.Equal("placebo", comp.Classificacao);
        Assert.Equal("38", comp.Aplicar[0].Valor); // 0x26
        Assert.Contains("variável", comp.OQueFaz);
        Assert.DoesNotContain("fixo", comp.OQueFaz, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Fixo", comp.Titulo);
        Assert.Contains("Variável", comp.Titulo);
        Assert.Equal("40", cat.Single(t => t.Id == "cpu_prio_sep_foreground").Aplicar[0].Valor); // 0x28 = curto/fixo/1:1
        // en/es acompanham a correção
        foreach (var l in new[] { "en", "es" })
        {
            var arq = CatalogI18n.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "i18n", $"tweaks.{l}.json")));
            var x = arq.Tweaks["cpu_prio_sep_competitivo"];
            Assert.DoesNotContain("fixed-size", x.OQueFaz ?? "", StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("tamaño fijo", x.OQueFaz ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---------- caches AMD / Intel / FontCache ----------
    private sealed class FakeServicos : IServicoWindows
    {
        public Dictionary<string, EstadoServico> Estados = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> NaoPara = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Chamadas = new();
        public EstadoServico Estado(string nome) => Estados.TryGetValue(nome, out var e) ? e : EstadoServico.Inexistente;
        public bool Parar(string nome, TimeSpan limite)
        {
            Chamadas.Add("stop:" + nome);
            if (NaoPara.Contains(nome)) return false;
            Estados[nome] = EstadoServico.Parado;
            return true;
        }
        public void Iniciar(string nome, TimeSpan limite) { Chamadas.Add("start:" + nome); Estados[nome] = EstadoServico.Rodando; }
    }

    [Fact]
    public void Cache_AlvosPadrao_TemAmdIntelEFontCache_ComMarcacaoCorreta()
    {
        var alvos = CacheCleaner.AlvosPadrao();
        foreach (var id in new[] { "amd_dxcache", "amd_dxccache", "amd_glcache", "amd_vkcache", "intel_shadercache", "intel_shadercache_lowlow" })
        {
            var a = alvos.Single(x => x.Id == id);
            Assert.True(a.MarcadoPadrao, id);
            Assert.Null(a.Servicos);
        }
        Assert.EndsWith(Path.Combine("AMD", "DxCache"), alvos.Single(x => x.Id == "amd_dxcache").Caminho);
        Assert.EndsWith(Path.Combine("AMD", "GLCache"), alvos.Single(x => x.Id == "amd_glcache").Caminho);
        Assert.EndsWith(Path.Combine("Intel", "ShaderCache"), alvos.Single(x => x.Id == "intel_shadercache").Caminho);
        var font = alvos.Single(x => x.Id == "fontcache");
        Assert.False(font.MarcadoPadrao);
        Assert.Contains("FontCache", font.Servicos!);
        Assert.EndsWith("FontCache", font.Caminho);
        Assert.Equal(alvos.Count, alvos.Select(a => a.Id).Distinct().Count());
        Assert.All(alvos, a => Assert.True(CacheCleaner.CaminhoSeguro(a.Caminho), a.Caminho));
    }

    [Fact]
    public void Cache_ComServico_ParaApagaEReiniciaSoOQueEstavaRodando()
    {
        using var h = new TestHive();
        var dir = Path.Combine(h.Dir, "fc");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "a.dat"), new byte[1024]);
        var sv = new FakeServicos();
        sv.Estados["FontCache"] = EstadoServico.Rodando;
        sv.Estados["FontCache3.0.0.0"] = EstadoServico.Parado; // já parado: não reinicia
        var cc = new CacheCleaner(new[] { new CacheAlvo("fc", "Fonts", dir, "", false, new[] { "FontCache", "FontCache3.0.0.0", "Inexistente" }) }, sv);
        var r = cc.Limpar(new[] { "fc" });
        Assert.Equal(1, r.ArquivosRemovidos);
        Assert.False(File.Exists(Path.Combine(dir, "a.dat")));
        Assert.Equal(new[] { "stop:FontCache", "start:FontCache" }, sv.Chamadas);
    }

    [Fact]
    public void Cache_ServicoQueNaoPara_PulaOItemENadaEApagado()
    {
        using var h = new TestHive();
        var dir = Path.Combine(h.Dir, "fc2");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "a.dat"), new byte[1024]);
        var sv = new FakeServicos();
        sv.Estados["FontCache"] = EstadoServico.Rodando;
        sv.NaoPara.Add("FontCache");
        var cc = new CacheCleaner(new[] { new CacheAlvo("fc", "Fonts", dir, "", false, new[] { "FontCache" }) }, sv);
        var r = cc.Limpar(new[] { "fc" });
        Assert.Equal(0, r.ArquivosRemovidos);
        Assert.True(File.Exists(Path.Combine(dir, "a.dat")));
        Assert.Single(r.Falhas);
        Assert.DoesNotContain("start:FontCache", sv.Chamadas); // nunca foi parado por nós
    }

    // ---------- timer de sessão ----------
    private sealed class FakeTimer : ITimerResolution
    {
        public int Pedidos, Liberacoes;
        public bool Recusa;
        public uint? Solicitar(uint alvo)
        {
            if (Recusa) return null;
            Pedidos++; Alvo = alvo;
            return alvo;
        }
        public uint Alvo;
        public void Liberar() => Liberacoes++;
    }

    private sealed class Procs : IProcessSource
    {
        public List<(string Nome, int Pid, long Ram)> Lista = new();
        public IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar() => Lista.Select(p => (p.Nome, p.Pid, p.Ram)).ToList();
        public void Encerrar(int pid) => Lista.RemoveAll(p => p.Pid == pid);
    }

    private sealed class Ctl : IProcessControl
    {
        public EstadoProcesso? Ler(int pid) => new(ProcessPriorityClass.Normal, 0xFF);
        public void Definir(int pid, ProcessPriorityClass? prioridade, ulong? afinidade) { }
    }

    private sealed class Topo : ITopologyProvider { public Topologia? Detectar() => null; }

    private sealed class Mem : IMemoryTools
    {
        public MemoriaInfo? Ler() => new(16000, 6000, 100, 200, 4700);
        public (bool, string) LimparStandby() => (true, "ok");
    }

    [Fact]
    public void Timer_SoDuranteOJogo_DevolvidoAoFecharEAoEncerrarASessao()
    {
        var t = new FakeTimer(); var p = new Procs();
        var b = new GameBoosterService(p, new Ctl(), new Topo(), new Mem(), null, t);
        var st = b.IniciarSessao(true, 0, resolucaoTimer: true);
        Assert.True(st.TimerPedido);
        Assert.False(st.TimerAtivo);   // ainda não há jogo
        Assert.Equal(0, t.Pedidos);

        p.Lista.Add(("cs2", 10, 0));
        st = b.Tick();
        Assert.True(st.TimerAtivo);
        Assert.Equal(1, t.Pedidos);
        Assert.Equal(GameBoosterService.TimerAlvo100ns, t.Alvo);
        Assert.Equal(0.5, st.TimerAtualMs);
        b.Tick();
        Assert.Equal(1, t.Pedidos);    // não repete o pedido

        p.Lista.Clear();               // jogo fechou
        st = b.Tick();
        Assert.False(st.TimerAtivo);
        Assert.Equal(1, t.Liberacoes);

        p.Lista.Add(("cs2", 11, 0));   // outro jogo na mesma sessão
        b.Tick();
        Assert.Equal(2, t.Pedidos);
        b.EncerrarSessao();            // fim da sessão com jogo aberto
        Assert.Equal(2, t.Liberacoes);
    }

    [Fact]
    public void Timer_DesligadoPorPadrao_ENaoInsisteSeOWindowsRecusar()
    {
        var t = new FakeTimer(); var p = new Procs();
        p.Lista.Add(("cs2", 10, 0));
        var b = new GameBoosterService(p, new Ctl(), new Topo(), new Mem(), null, t);
        b.IniciarSessao(true, 0);                 // toggle desligado
        Assert.Equal(0, t.Pedidos);
        b.EncerrarSessao();

        var t2 = new FakeTimer { Recusa = true };
        var b2 = new GameBoosterService(p, new Ctl(), new Topo(), new Mem(), null, t2);
        var st = b2.IniciarSessao(true, 0, resolucaoTimer: true);
        Assert.False(st.TimerAtivo);
        b2.Tick(); b2.Tick();
        Assert.Equal(0, t2.Pedidos);
        Assert.Equal(0, t2.Liberacoes);           // nada a devolver
        b2.Dispose();
    }

    [Fact]
    public void Timer_DisposeDevolveOPedido()
    {
        var t = new FakeTimer(); var p = new Procs();
        p.Lista.Add(("cs2", 10, 0));
        var b = new GameBoosterService(p, new Ctl(), new Topo(), new Mem(), null, t);
        b.IniciarSessao(true, 0, resolucaoTimer: true);
        Assert.Equal(1, t.Pedidos);
        b.Dispose();
        Assert.Equal(1, t.Liberacoes);
    }

    // ---------- uptime ----------
    [Theory]
    [InlineData(0.5, false)]
    [InlineData(7.0, false)]
    [InlineData(7.1, true)]
    [InlineData(30, true)]
    public void Uptime_AvisaSoAcimaDeSeteDias(double dias, bool longo)
    {
        var u = UptimeService.Avaliar(TimeSpan.FromDays(dias));
        Assert.Equal(longo, u.Longo);
        Assert.False(string.IsNullOrWhiteSpace(u.Mensagem));
        if (longo) Assert.Contains("Reiniciar", u.Mensagem);
    }

    [Fact]
    public void Dashboard_UptimeLongoGeraAchadoDeAtencao_ECurtoNao()
    {
        var hw = new HardwareProfile { WindowsBuild = 26100 };
        var longo = new DiagnosticItem("uptime", "Tempo ligado", "9,3 dias", "atencao", "Reinicie.");
        var curto = new DiagnosticItem("uptime", "Tempo ligado", "1 dia", "ok", "Tudo certo.");
        var a = DashboardAnalyzer.Analisar(hw, new[] { longo });
        var f = a.Single(x => x.Id == "uptime");
        Assert.Equal("atencao", f.Nivel);
        Assert.Contains("9,3", f.Titulo);
        Assert.DoesNotContain(DashboardAnalyzer.Analisar(hw, new[] { curto }), x => x.Id == "uptime");
    }

    [Fact]
    public void Traducoes_NovosTextosDoCore_EnEs_ExistemParaOUptimeETimerECache()
    {
        foreach (var l in new[] { "en", "es" })
        {
            var tab = Loc.Tabela(l);
            foreach (var k in new[] { "Tempo ligado (uptime)", "Timer devolvido ao padrão do Windows.", "AMD DxCache (shaders DirectX)" })
                Assert.True(tab.ContainsKey(k) && !string.IsNullOrWhiteSpace(tab[k]), $"{l}: {k}");
        }
    }
}
