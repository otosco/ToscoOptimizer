using System.Text.Json;
using Tosco.Core;
using Tosco.Core.Diagnostics;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Measure;
using Tosco.Core.Models;
using Tosco.Core.Profiles;
using Tosco.Core.Report;

namespace Tosco.Tests;

/// <summary>Relógio e sistema falsos e determinísticos para o teste de latência (sem hardware).</summary>
public sealed class FakeBenchEnv : IBenchEnv
{
    public double T;
    public double SleepBase = 1.5, SleepSpikeEvery = 10, SleepSpike = 6;
    public double NsPorSyscall = 500, CpuMs = 40, CpuCrescimentoMs = 0, MemMs = 10;
    private int _sleeps, _cpus;
    public TimerLido? Timer = new(15.625, 0.5, 15.625);
    public double AgoraMs() => T;
    public void Dormir(int ms) { _sleeps++; T += _sleeps % (int)SleepSpikeEvery == 0 ? SleepSpike : SleepBase; }
    public void Syscalls(int n) => T += n * NsPorSyscall / 1_000_000.0;
    public void CargaCpu() { T += CpuMs + CpuCrescimentoMs * _cpus++; }
    public long CopiaMemoria() { T += MemMs; return 33_554_432; }
    public TimerLido? LerTimer() => Timer;
}

public class EstatisticasTests
{
    [Fact]
    public void Percentil_InterpolacaoLinear_BateComNumPy()
    {
        var v = Enumerable.Range(1, 100).Select(x => (double)x).ToArray();
        Assert.Equal(50.5, Estatisticas.Percentil(v, 50), 9);
        Assert.Equal(95.05, Estatisticas.Percentil(v, 95), 9);
        Assert.Equal(99.01, Estatisticas.Percentil(v, 99), 9);
        Assert.Equal(1, Estatisticas.Percentil(v, 0));
        Assert.Equal(100, Estatisticas.Percentil(v, 100));
        Assert.Equal(7, Estatisticas.Percentil(new[] { 7.0 }, 99));
        Assert.Equal(0, Estatisticas.Percentil(Array.Empty<double>(), 50));
    }

    [Fact]
    public void Resumir_MediaDesvioMaxMin()
    {
        var r = Estatisticas.Resumir(new[] { 2.0, 4, 4, 4, 5, 5, 7, 9 });
        Assert.Equal(8, r.N);
        Assert.Equal(5, r.Media, 9);
        Assert.Equal(4.5, r.Mediana, 9);
        Assert.Equal(2, r.Min);
        Assert.Equal(9, r.Max);
        Assert.Equal(Math.Sqrt(32.0 / 7), r.Desvio, 9); // desvio amostral
        Assert.Equal(0, Estatisticas.Resumir(Array.Empty<double>()).N);
    }

    [Fact]
    public void ErroPorBlocos_NuloComPoucasAmostras_ZeroSeConstante_PositivoSeVaria()
    {
        Assert.Null(Estatisticas.ErroPorBlocos(new double[10], Estatisticas.Media));
        Assert.Equal(0, Estatisticas.ErroPorBlocos(Enumerable.Repeat(3.0, 100).ToArray(), Estatisticas.Media));
        var ruidosa = Enumerable.Range(0, 100).Select(i => (double)(i / 20 * 10)).ToArray(); // blocos com médias 0,10,20,30,40
        var e = Estatisticas.ErroPorBlocos(ruidosa, Estatisticas.Media);
        Assert.NotNull(e);
        Assert.Equal(Estatisticas.Desvio(new[] { 0.0, 10, 20, 30, 40 }) / Math.Sqrt(5), e!.Value, 9);
    }

    [Fact]
    public void Deriva_PositivaQuandoFicaMaisLento()
    {
        Assert.Equal(100, Estatisticas.DerivaPercentual(new double[] { 10, 10, 10, 20, 20, 20 }), 9);
        Assert.Equal(0, Estatisticas.DerivaPercentual(new double[] { 5, 5, 5, 5, 5, 5, 5, 5, 5 }), 9);
        Assert.Equal(0, Estatisticas.DerivaPercentual(new double[] { 1, 2 }));
    }
}

[Collection("Loc")]
public class LatencyBenchTests
{
    private static readonly BenchOptions Curto = new() { JitterMs = 600, JitterMaxAmostras = 400, SyscallMs = 100, CpuRepeticoes = 30, MemPassadas = 30 };

    [Fact]
    public void Executar_ComRelogioFalso_ProduzTodasAsMetricasComValoresEsperados()
    {
        var env = new FakeBenchEnv();
        var r = LatencyBench.Executar(env, Curto);
        double V(string id) => r.Metricas.Single(m => m.Id == id).Valor;

        Assert.Equal(Metricas.Todas.Select(m => m.Id).OrderBy(x => x), r.Metricas.Select(m => m.Id).OrderBy(x => x));
        Assert.Equal(1.5, V(Metricas.SleepMediana), 6);
        Assert.Equal(6 - 1.0, V(Metricas.JitterMax), 6);
        Assert.InRange(V(Metricas.JitterMedia), 0.5, 1.5);
        Assert.True(V(Metricas.JitterP99) >= V(Metricas.JitterP95) && V(Metricas.JitterP95) >= 0.5);
        Assert.Equal(500, V(Metricas.SyscallMedio), 3);
        Assert.Equal(40, V(Metricas.CpuTempo), 6);
        Assert.Equal(0, V(Metricas.CpuVariacao), 6);
        Assert.Equal(33_554_432 / 1_000_000.0 / 0.010, V(Metricas.MemTaxa), 3);
        Assert.Equal(15.625, r.Timer!.AtualMs);
        Assert.All(r.Metricas.Where(m => Metricas.Meta(m.Id)!.Comparavel), m => Assert.True(m.N >= 20));
    }

    [Fact]
    public void Executar_DetectaDerivaDeCpu_QuandoFicaMaisLenta()
    {
        var env = new FakeBenchEnv { CpuCrescimentoMs = 1.0 };
        var r = LatencyBench.Executar(env, Curto);
        Assert.True(r.Metricas.Single(m => m.Id == Metricas.CpuDeriva).Valor > 10);
        var med = new Medicao { Metricas = r.Metricas };
        Assert.Contains(ComparadorMedicoes.Notas(med), n => n.Contains("mais lentas"));
    }

    [Fact]
    public void Executar_TimerPadrao_GeraNotaDeTimer15ms()
    {
        var r = LatencyBench.Executar(new FakeBenchEnv { SleepBase = 15.6, SleepSpikeEvery = 1000 }, Curto);
        var med = new Medicao { Metricas = r.Metricas };
        Assert.Contains(ComparadorMedicoes.Notas(med), n => n.Contains("15,6"));
    }

    [Fact]
    public void MedicaoService_NormalizaRotulo_SalvaEMantemSemDadosPessoais()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ToscoTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new MedicaoStore(Path.Combine(dir, "medicoes.json"));
            var svc = new MedicaoService(store, new FakeBenchEnv(), () => new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc), () => 17);
            var m = svc.Medir("  antes\u0007  ", Curto);
            Assert.Equal("antes", m.Rotulo);
            Assert.Equal(17, m.TweaksAtivos);
            Assert.Equal(new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc), m.DataUtc);
            Assert.Equal("teste", MedicaoService.NormalizarRotulo("   "));
            Assert.Equal(40, MedicaoService.NormalizarRotulo(new string('x', 100)).Length);

            var salvo = Assert.Single(store.Listar());
            Assert.Equal(m.Id, salvo.Id);
            var json = File.ReadAllText(store.FilePath);
            foreach (var pessoal in new[] { Environment.MachineName, Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
                if (pessoal.Length > 3 && !pessoal.Equals("Tosco", StringComparison.OrdinalIgnoreCase))
                    Assert.DoesNotContain(pessoal, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(@":\", json);

            Assert.False(svc.Medir("x", Curto, salvar: false) is null);
            Assert.Single(store.Listar());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void MedicaoStore_Remove_LimitaEntradas_ETrataArquivoCorrompido()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ToscoTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var caminho = Path.Combine(dir, "medicoes.json");
            var store = new MedicaoStore(caminho);
            Assert.Empty(store.Listar());
            for (int i = 0; i < MedicaoStore.MaximoEntradas + 5; i++)
                store.Adicionar(new Medicao { Id = "id" + i, Rotulo = "x", DataUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i) });
            var todas = store.Listar();
            Assert.Equal(MedicaoStore.MaximoEntradas, todas.Count);
            Assert.Equal("id" + (MedicaoStore.MaximoEntradas + 4), todas[0].Id); // mais recente primeiro
            Assert.True(store.Remover("id50"));
            Assert.False(store.Remover("id50"));
            Assert.Null(store.Obter("id50"));

            File.WriteAllText(caminho, "{ isto não é json");
            Assert.Empty(store.Listar());
            Assert.True(File.Exists(caminho + ".bak"));
            store.Adicionar(new Medicao { Id = "novo", Rotulo = "y", DataUtc = DateTime.UtcNow });
            Assert.Single(store.Listar());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}

[Collection("Loc")]
public class ComparadorTests
{
    private static MetricaValor M(string id, double v, double? erro, int n = 100) => new() { Id = id, Valor = v, Erro = erro, N = n };
    private static Medicao Med(string rot, int? ativos, params MetricaValor[] ms) =>
        new() { Id = rot + ativos, Rotulo = rot, DataUtc = new DateTime(2026, 5, rot == "antes" ? 1 : 2, 0, 0, 0, DateTimeKind.Utc), WindowsBuild = 26100, TweaksAtivos = ativos, Metricas = ms.ToList() };

    private static ComparacaoItem Item(Comparacao c, string id) => c.Itens.Single(i => i.Id == id);

    [Fact]
    public void Margem_E_IC95PorBlocos_ComPisoDe2Porcento()
    {
        var a = M(Metricas.JitterMedia, 10, 1);
        var d = M(Metricas.JitterMedia, 10, 1);
        Assert.Equal(Estatisticas.T95Blocos5 * Math.Sqrt(2), ComparadorMedicoes.Margem(a, d), 9);
        // erros nulos: vale o piso de 2% do maior valor
        Assert.Equal(0.02 * 50, ComparadorMedicoes.Margem(M("x", 40, 0), M("x", 50, 0)), 9);
    }

    [Fact]
    public void VariacaoDentroDoRuido_EhRotuladaDentroDaMargem_NuncaComoGanho()
    {
        var antes = Med("antes", 10, M(Metricas.JitterMedia, 10.0, 2.0), M(Metricas.MemTaxa, 20000, 500));
        var depois = Med("depois", 10, M(Metricas.JitterMedia, 9.0, 2.0), M(Metricas.MemTaxa, 20300, 500)); // -10% e +1,5%, mas com erro grande
        var c = ComparadorMedicoes.Comparar(antes, depois);
        Assert.Equal("dentro_da_margem", Item(c, Metricas.JitterMedia).Veredito);
        Assert.Equal("dentro_da_margem", Item(c, Metricas.MemTaxa).Veredito);
        Assert.Equal(0, c.Melhorou);
        Assert.Equal(0, c.Piorou);
        Assert.Contains("dentro da margem de erro", c.Conclusao);
        Assert.Contains("3 vezes", c.Conclusao);
    }

    [Fact]
    public void MelhoraEPioraReais_RespeitamADirecaoDeCadaMetrica()
    {
        var antes = Med("antes", 10, M(Metricas.JitterMedia, 10.0, 0.1), M(Metricas.MemTaxa, 20000, 50), M(Metricas.SyscallMedio, 500, 1));
        var depois = Med("depois", 12, M(Metricas.JitterMedia, 5.0, 0.1), M(Metricas.MemTaxa, 15000, 50), M(Metricas.SyscallMedio, 500.5, 1));
        var c = ComparadorMedicoes.Comparar(antes, depois);
        var j = Item(c, Metricas.JitterMedia);
        Assert.Equal("melhorou", j.Veredito);            // menor é melhor
        Assert.Equal(-5.0, j.Delta, 9);
        Assert.Equal(-50.0, j.DeltaPct!.Value, 9);
        Assert.Equal("piorou", Item(c, Metricas.MemTaxa).Veredito); // menor taxa de memória é pior
        Assert.Equal("dentro_da_margem", Item(c, Metricas.SyscallMedio).Veredito);
        Assert.Equal(1, c.Melhorou);
        Assert.Equal(1, c.Piorou);
        Assert.Contains("misto", c.Conclusao, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(c.Avisos, a => a.Contains("10") && a.Contains("12")); // ajustes ativos mudaram
    }

    [Fact]
    public void MetricasInformativasEPoucasAmostras_NaoRecebemVeredito_EAvisosSaoHonestos()
    {
        var antes = Med("antes", 5, M(Metricas.CpuDeriva, 1, null), M(Metricas.JitterP99, 10, null, 10));
        var depois = Med("depois", 5, M(Metricas.CpuDeriva, 30, null), M(Metricas.JitterP99, 2, null, 10));
        var c = ComparadorMedicoes.Comparar(antes, depois);
        Assert.All(c.Itens, i => Assert.Equal("informativo", i.Veredito));
        Assert.Contains(c.Avisos, a => a.Contains("só ruído"));     // mesmo nº de ajustes ativos
        Assert.Contains(c.Avisos, a => a.Contains("NÃO mede FPS") && a.Contains("CapFrameX") && a.Contains("PresentMon"));
    }

    [Fact]
    public void Comparacao_EmIngles_TraduzNomesEConclusao()
    {
        var antigo = Loc.Lang;
        try
        {
            Loc.Lang = "en";
            var antes = Med("antes", 5, M(Metricas.JitterMedia, 10.0, 0.1));
            var depois = Med("depois", 6, M(Metricas.JitterMedia, 5.0, 0.1));
            var c = ComparadorMedicoes.Comparar(antes, depois);
            Assert.StartsWith("Scheduler jitter", c.Itens[0].Nome);
            Assert.Contains("margin of error", c.Conclusao);
            Assert.Contains(c.Avisos, a => a.Contains("does NOT measure"));
        }
        finally { Loc.Lang = antigo; }
    }
}

[Collection("Loc")]
public class SistemaDiagnosticoTests
{
    private static readonly AmbienteInfo Amb = new("Windows 11 Pro", 26100, "CPU Genérica", 8, 16, new[] { "GPU Genérica" });
    private static readonly DateTime Agora = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private static TweakRef R(string id, string cls, string estado = "Inativo", bool compat = true, bool bloqueado = false) =>
        new(id, "Titulo " + id, cls, "seguro", true, estado, compat, bloqueado);

    private static IReadOnlyList<TweakRef> Todos(Func<string, string>? classe = null, string estado = "Inativo", bool compat = true) =>
        SistemaDiagnostico.IdsRelacionados.Select(id => R(id, (classe ?? (_ => "marginal"))(id), estado, compat)).ToList();

    private static SystemFacts Bom() => new()
    {
        AgoraUtc = Agora, PlanoEnergia = "GUID: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c  (Alto desempenho)", GameModeLigado = true, GameDvrLigado = false,
        MpoDesativado = false, HagsLido = true, HagsModo = 2, AceleracaoMouse = false, Timer = new(0.5, 0.5, 15.625), UptimeDias = 1,
        Memoria = new(16384, 8000, 6000, 30000), ProcessosTotal = 150, TopProcessos = { new("game", 3000, 1) }, ItensInicializacao = new() { "A", "B" },
        ServicosOpcionaisAtivos = new(), Gpus = new() { new("GPU X", "1.0", Agora.AddMonths(-3), false) }, DiscoSistema = new(300, 500), VbsConfigurado = false, HvciConfigurado = false
    };

    private static DiagAchado A(RelatorioDiagnostico r, string id) => r.Achados.Single(a => a.Id == id);

    [Fact]
    public void IdsRelacionados_TodosExistemNoCatalogoReal()
    {
        var cat = TweakCatalog.ParseAndValidate(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json")));
        foreach (var id in SistemaDiagnostico.IdsRelacionados) Assert.Contains(cat, t => t.Id == id);
    }

    [Fact]
    public void PcSaudavel_NaoTemPontosDeAtencao_E_AcoesDizemJaAplicado()
    {
        var r = SistemaDiagnostico.Analisar(Bom(), Todos(), Amb);
        Assert.Equal(0, r.Resumo.PontosDeAtencao);
        Assert.Equal(r.Achados.Count, r.Resumo.Ok);
        Assert.Empty(r.NaoMedidos);
        Assert.Equal("ja_aplicado", A(r, "plano_energia").Acoes[0].Veredito);
        Assert.Equal("ja_aplicado", A(r, "mouse_accel").Acoes[0].Veredito);
    }

    [Fact]
    public void MouseComAceleracao_EhAtencao_ComAcaoDeGanhoComprovado()
    {
        var f = Bom(); f.AceleracaoMouse = true;
        var tw = Todos(id => id == "input_disable_mouse_acceleration" ? "ganho_comprovado" : "marginal");
        var r = SistemaDiagnostico.Analisar(f, tw, Amb);
        var a = A(r, "mouse_accel");
        Assert.Equal("atencao", a.Nivel);
        Assert.Equal("aplicar", a.Acoes[0].Veredito);
        Assert.Equal("input_disable_mouse_acceleration", a.Acoes[0].TweakId);
        Assert.Equal("ganho_comprovado", a.Acoes[0].Classificacao);
        Assert.Equal(1, r.Resumo.PontosDeAtencao);
    }

    [Fact]
    public void Placebo_NuncaVira_Aplicar_MesmoComTudoRuim()
    {
        var f = Bom();
        f.PlanoEnergia = "GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Equilibrado)"; f.GameModeLigado = false; f.GameDvrLigado = true; f.AceleracaoMouse = true;
        f.UptimeDias = 40; f.ItensInicializacao = Enumerable.Range(0, 40).Select(i => "App" + i).ToList();
        f.ServicosOpcionaisAtivos = new() { "WSearch", "Spooler", "DiagTrack", "WerSvc" }; f.HagsModo = null; f.Timer = new(15.6, 0.5, 15.6);
        var r = SistemaDiagnostico.Analisar(f, Todos(_ => "placebo"), Amb);
        var acoes = r.Achados.SelectMany(a => a.Acoes).Where(x => x.TweakId != null).ToList();
        Assert.NotEmpty(acoes);
        Assert.DoesNotContain(acoes, x => x.Veredito == "aplicar" || x.Veredito == "so_com_sintomas");
        Assert.Contains(acoes, x => x.Veredito == "nao_ajuda" && x.Texto.Contains("placebo"));
    }

    [Fact]
    public void TweakJaAtivo_DizJaAplicado_ETweakIncompativel_DizNaoAjudaNoSeuHardware()
    {
        var f = Bom(); f.GameModeLigado = false;
        var ativo = SistemaDiagnostico.Analisar(f, Todos(estado: "Ativo"), Amb);
        Assert.Equal("ja_aplicado", A(ativo, "game_mode").Acoes[0].Veredito);
        var incompat = SistemaDiagnostico.Analisar(f, Todos(compat: false), Amb);
        Assert.Equal("nao_ajuda", A(incompat, "game_mode").Acoes[0].Veredito);
        Assert.Contains("hardware", A(incompat, "game_mode").Acoes[0].Texto);
    }

    [Fact]
    public void RiscoDeSegurancaEBloqueioAntiCheat_ViramDecisaoManual()
    {
        var f = Bom(); f.VbsConfigurado = true; f.HvciConfigurado = true;
        var tw = Todos(id => id.StartsWith("sec_") ? "risco_seguranca" : "marginal").Select(t => t.Id.StartsWith("sec_") ? t with { BloqueadoAntiCheat = true, AnticheatSafe = false } : t).ToList();
        var r = SistemaDiagnostico.Analisar(f, tw, Amb);
        Assert.All(A(r, "vbs").Acoes, x => Assert.Equal("manual_risco", x.Veredito));
        Assert.Equal(2, A(r, "vbs").Acoes.Count);
        Assert.Equal("ok", A(r, "vbs").Nivel); // decisão de segurança não conta como ponto de atenção
    }

    [Fact]
    public void MpoEHags_SoComSintomas_SemElevarNivel()
    {
        var f = Bom(); f.HagsModo = null;
        var r = SistemaDiagnostico.Analisar(f, Todos(), Amb);
        Assert.Equal("so_com_sintomas", A(r, "mpo").Acoes[0].Veredito);
        Assert.Equal("so_com_sintomas", A(r, "hags").Acoes[0].Veredito);
        Assert.Equal("ok", A(r, "mpo").Nivel);
        Assert.Equal("ok", A(r, "hags").Nivel);
    }

    [Theory]
    [InlineData(2, "ok")]       // driver de 2 meses
    [InlineData(12, "ok")]
    [InlineData(14, "atencao")] // mais de 12 meses
    [InlineData(40, "atencao")]
    public void DriverDeVideo_AvisaAcimaDe12Meses_ComHonestidade(int meses, string nivel)
    {
        var f = Bom(); f.Gpus = new() { new("GPU X", "1.2.3", Agora.AddDays(-30.4 * meses - 2), false) };
        var a = A(SistemaDiagnostico.Analisar(f, Todos(), Amb), "gpu_driver");
        Assert.Equal(nivel, a.Nivel);
        if (nivel == "atencao") Assert.Contains("nem sempre", a.Explicacao);
    }

    [Fact]
    public void DriverGenericoDoWindows_EProblema()
    {
        var f = Bom(); f.Gpus = new() { new("Microsoft Basic Display Adapter", "10.0", Agora, true) };
        Assert.Equal("problema", A(SistemaDiagnostico.Analisar(f, Todos(), Amb), "gpu_driver").Nivel);
    }

    [Theory]
    [InlineData(300, 500, "ok")]
    [InlineData(40, 500, "atencao")]   // 8% livre
    [InlineData(15, 100, "atencao")]   // 15% livre mas <20 GB
    [InlineData(20, 500, "problema")]  // 4%
    [InlineData(5, 100, "problema")]   // <8 GB
    public void Disco_Limiares(double livre, double total, string nivel)
    {
        var f = Bom(); f.DiscoSistema = new(livre, total);
        Assert.Equal(nivel, A(SistemaDiagnostico.Analisar(f, Todos(), Amb), "disco").Nivel);
    }

    [Theory]
    [InlineData(8000, 6000, "ok")]
    [InlineData(1500, 6000, "atencao")]
    [InlineData(8000, 29000, "atencao")]  // commit > 90%
    [InlineData(800, 6000, "problema")]
    public void Ram_Limiares(double livreMb, double commitMb, string nivel)
    {
        var f = Bom(); f.Memoria = new(16384, livreMb, commitMb, 30000);
        Assert.Equal(nivel, A(SistemaDiagnostico.Analisar(f, Todos(), Amb), "ram").Nivel);
    }

    [Theory]
    [InlineData(1, "ok")]
    [InlineData(8, "atencao")]
    [InlineData(31, "problema")]
    public void Uptime_Limiares(double dias, string nivel)
    {
        var f = Bom(); f.UptimeDias = dias;
        Assert.Equal(nivel, A(SistemaDiagnostico.Analisar(f, Todos(), Amb), "uptime").Nivel);
    }

    [Fact]
    public void Inicializacao_ContaENomes_ELimitaALista()
    {
        var f = Bom(); f.ItensInicializacao = Enumerable.Range(1, 25).Select(i => "App" + i).ToList();
        var a = A(SistemaDiagnostico.Analisar(f, Todos(id => id == "debloat_reduce_startup_delay" ? "placebo" : "marginal"), Amb), "startup");
        Assert.Equal("atencao", a.Nivel);
        Assert.Contains("25", a.Valor);
        Assert.Equal(21, a.Detalhes.Count); // 20 nomes + "...e mais 5"
        Assert.Equal("nao_ajuda", a.Acoes.Single().Veredito);
    }

    [Fact]
    public void ProcessosETemperatura_ENaoMedidos()
    {
        var f = Bom();
        f.ProcessosTotal = 350; f.TopProcessos = Enumerable.Range(1, 8).Select(i => new ProcessoFato("p" + i, 500, 1)).ToList();
        f.TemperaturaC = 92; f.ClockAtualMhz = 1200; f.ClockMaxMhz = 4800;
        f.PlanoEnergia = null; f.Timer = null;
        var r = SistemaDiagnostico.Analisar(f, Todos(), Amb);
        Assert.Equal("atencao", A(r, "processos").Nivel);
        Assert.Equal(5, A(r, "processos").Detalhes.Count);
        Assert.Equal("problema", A(r, "termico").Nivel);
        Assert.Equal(2, r.NaoMedidos.Count);
        Assert.DoesNotContain(r.Achados, a => a.Id is "plano_energia" or "timer");
        Assert.Equal("problema", r.Achados[0].Nivel); // problemas primeiro
        Assert.Equal(r.Achados.Count(a => a.Nivel != "ok"), r.Resumo.PontosDeAtencao);
    }

    [Fact]
    public void SemTemperaturaNemClock_NaoCriaAchadoTermico()
    {
        var f = Bom(); f.TemperaturaC = null; f.ClockMaxMhz = null;
        Assert.DoesNotContain(SistemaDiagnostico.Analisar(f, Todos(), Amb).Achados, a => a.Id == "termico");
    }

    [Fact]
    public void Diagnostico_EmIngles_TraduzTitulosEAcoes()
    {
        var antigo = Loc.Lang;
        try
        {
            var f = Bom(); f.AceleracaoMouse = true;
            Loc.Lang = "pt-BR";
            var pt = SistemaDiagnostico.Analisar(f, Todos(), Amb);
            Loc.Lang = "en";
            var en = SistemaDiagnostico.Analisar(f, Todos(), Amb);
            Loc.Lang = "es";
            var es = SistemaDiagnostico.Analisar(f, Todos(), Amb);
            Assert.Equal("Aceleração do ponteiro do mouse", A(pt, "mouse_accel").Titulo);
            Assert.Equal("Mouse pointer acceleration", A(en, "mouse_accel").Titulo);
            Assert.Equal("Aceleración del puntero del mouse", A(es, "mouse_accel").Titulo);
            Assert.Contains("Reversible", A(en, "mouse_accel").Acoes[0].Texto);
        }
        finally { Loc.Lang = antigo; }
    }

    [Fact]
    public void ToscoService_DiagnosticoSistema_CruzaComOCatalogoReal_ComProbeFalso()
    {
        var cat = TweakCatalog.ParseAndValidate(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json")));
        using var h = new TestHive();
        var f = Bom(); f.AceleracaoMouse = true; f.GameDvrLigado = true;
        var svc = new ToscoService(cat, new HardwareProfile { WindowsBuild = 26100, WindowsNome = "Windows 11", CpuNome = "CPU", Gpus = { "NVIDIA GeForce RTX 3070" } },
            h.Reg, h.Runner, h.NewBackup(), probe: new FakeProbe(f));
        var r = svc.DiagnosticoSistema(modoSeguro: true);
        Assert.Equal("Windows 11", r.Ambiente.WindowsNome);
        var mouse = A(r, "mouse_accel");
        Assert.Equal("input_disable_mouse_acceleration", mouse.Acoes[0].TweakId);
        Assert.Equal("ganho_comprovado", mouse.Acoes[0].Classificacao);
        Assert.Contains(A(r, "game_dvr").Acoes, a => a.TweakId == "sys_disable_gamedvr" && a.Classificacao == "marginal");
        // nenhuma ação de tweak placebo é sugerida como "aplicar"
        var placebos = cat.Where(t => t.Classificacao == "placebo").Select(t => t.Id).ToHashSet();
        Assert.DoesNotContain(r.Achados.SelectMany(a => a.Acoes), a => a.TweakId != null && placebos.Contains(a.TweakId) && a.Veredito == "aplicar");
    }

    private sealed class FakeProbe : ISystemProbe
    {
        private readonly SystemFacts _f;
        public FakeProbe(SystemFacts f) => _f = f;
        public SystemFacts Coletar() => _f;
    }
}

[Collection("Loc")]
public class RelatorioExportTests
{
    private static readonly AmbienteInfo Amb = new("Windows 11 Pro", 26100, "CPU Genérica", 8, 16, new[] { "GPU Genérica" });
    private static readonly (string, string)[] Segredos = { ("joao.silva", "[usuario]"), ("DESKTOP-ABC123", "[pc]") };

    private static DadosRelatorio Dados(out Medicao antes, out Medicao depois)
    {
        var f = new SystemFacts
        {
            AgoraUtc = new DateTime(2026, 6, 1, 10, 30, 0, DateTimeKind.Utc), AceleracaoMouse = true, UptimeDias = 12,
            TopProcessos = { new("joao.silva_app <b>", 900, 2), new(@"C:\Users\joao.silva\AppData\x.exe", 500, 1) }, ProcessosTotal = 120,
            ItensInicializacao = new() { "OneDrive", @"C:\Users\joao.silva\run.exe", "DESKTOP-ABC123 Agent" }
        };
        var rel = SistemaDiagnostico.Analisar(f, new List<TweakRef> { new("input_disable_mouse_acceleration", "Desativar aceleração", "ganho_comprovado", "seguro", true, "Inativo", true, false) }, Amb);
        antes = new Medicao
        {
            Id = "a1", Rotulo = "antes", DataUtc = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc), WindowsBuild = 26100, TweaksAtivos = 3,
            Metricas = { new() { Id = Metricas.JitterMedia, Valor = 5.2, Erro = 0.1, N = 300 }, new() { Id = Metricas.MemTaxa, Valor = 20000, Erro = 100, N = 30 } }
        };
        depois = new Medicao
        {
            Id = "d1", Rotulo = "depois", DataUtc = new DateTime(2026, 6, 1, 10, 20, 0, DateTimeKind.Utc), WindowsBuild = 26100, TweaksAtivos = 6,
            Metricas = { new() { Id = Metricas.JitterMedia, Valor = 1.1, Erro = 0.1, N = 800 }, new() { Id = Metricas.MemTaxa, Valor = 20010, Erro = 100, N = 30 } }
        };
        return new DadosRelatorio { Diagnostico = rel, Antes = antes, Depois = depois, Comparacao = ComparadorMedicoes.Comparar(antes, depois), Versao = "1.3.0" };
    }

    [Fact]
    public void Html_EAutocontido_SemScriptNemRecursosExternos_ESemDadosPessoais()
    {
        var d = Dados(out _, out _);
        var html = RelatorioExporter.Html(d, Segredos);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<style>", html);
        // dados pessoais removidos
        Assert.DoesNotContain("joao.silva", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESKTOP-ABC123", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\Users", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", html);
        Assert.Contains("[caminho]", html);
        // marcação injetada via nome de processo é escapada
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&lt;b&gt;", html);
        // conteúdo honesto
        Assert.Contains("CapFrameX", html);
        Assert.Contains("PresentMon", html);
    }

    [Fact]
    public void Markdown_TemTabelasEMesmoSaneamento()
    {
        var md = RelatorioExporter.Markdown(Dados(out _, out _), Segredos);
        Assert.StartsWith("# Tosco OptmZDebloatW11 - Relatório de diagnóstico", md);
        Assert.Contains("| --- |", md);
        Assert.Contains("dentro da margem de erro", md); // MemTaxa +0,05%
        Assert.Contains("melhorou", md);                 // jitter 5,2 -> 1,1
        Assert.DoesNotContain("joao.silva", md, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESKTOP-ABC123", md, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", md);
    }

    [Theory]
    [InlineData("pt-BR", "Tosco OptmZDebloatW11 - Relatório de diagnóstico", "Ambiente", "melhorou")]
    [InlineData("en", "Tosco OptmZDebloatW11 - Diagnostic report", "Environment", "improved")]
    [InlineData("es", "Tosco OptmZDebloatW11 - Informe de diagnóstico", "Entorno", "mejoró")]
    public void Relatorio_NosTresIdiomas(string lang, string titulo, string secao, string melhorou)
    {
        var antigo = Loc.Lang;
        try
        {
            Loc.Lang = lang;
            var d = Dados(out _, out _);
            var md = RelatorioExporter.Markdown(d, Segredos);
            Assert.Contains(titulo, md);
            Assert.Contains("## " + secao, md);
            Assert.Contains(melhorou, md);
            Assert.Contains($"lang=\"{Loc.Lang}\"", RelatorioExporter.Html(d, Segredos));
        }
        finally { Loc.Lang = antigo; }
    }

    [Fact]
    public void Anonimizador_RemoveCaminhosUsuarioEMaquina_MasPreservaMarcaTosco()
    {
        var s = Anonimizador.Limpar(@"Abrir C:\Users\Maria\Desktop\x.exe e \\SRV01\share\a.txt por MARIA no PC-77", new[] { ("Maria", "[usuario]"), ("PC-77", "[pc]") });
        Assert.Equal("Abrir [caminho] e [caminho] por [usuario] no [pc]", s);
        Assert.Equal("", Anonimizador.Limpar(null));
        Assert.Equal("Tosco Competitive", Anonimizador.Limpar("Tosco Competitive", Anonimizador.SegredosDoAmbiente()));
        Assert.DoesNotContain(Anonimizador.SegredosDoAmbiente(), x => x.Valor.Equals("Tosco", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GravarRelatorio_CriaArquivosNaPastaEscolhida_ERecusaCaminhoRelativo()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ToscoTests_" + Guid.NewGuid().ToString("N"), "sub");
        try
        {
            var d = Dados(out _, out _);
            var ambos = ToscoService.GravarRelatorio(d, "ambos", dir);
            Assert.True(ambos.Ok, ambos.Erro);
            Assert.Equal(2, ambos.Arquivos.Count);
            Assert.All(ambos.Arquivos, a => Assert.True(File.Exists(a)));
            Assert.Contains(ambos.Arquivos, a => a.EndsWith(".html")) ;
            Assert.Contains(ambos.Arquivos, a => a.EndsWith(".md"));
            Assert.Single(ToscoService.GravarRelatorio(d, "html", dir).Arquivos);
            Assert.False(ToscoService.GravarRelatorio(d, "xml", dir).Ok);
            Assert.False(ToscoService.GravarRelatorio(d, "html", "pasta\\relativa").Ok);
            Assert.Equal("Tosco_relatorio_20260601_103000.html", Path.GetFileName(ambos.Arquivos.First(a => a.EndsWith(".html"))));
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(dir)!, true); } catch { } }
    }
}

public class SoGanhoPerfilTests
{
    private static List<TweakDefinition> Catalogo() =>
        TweakCatalog.ParseAndValidate(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json")));

    private static PerfilDefinicao Perfil(bool notebook)
    {
        var hw = new HardwareProfile { WindowsBuild = 26100, Notebook = notebook, CpuFabricante = "GenuineIntel", CpuNome = "Intel Core", Gpus = { "NVIDIA GeForce RTX 3070" } };
        using var h = new TestHive();
        var svc = new ToscoService(Catalogo(), hw, h.Reg, h.Runner, h.NewBackup());
        return svc.Perfis.PerfisProntos().Single(p => p.Chave == "so_ganho");
    }

    [Fact]
    public void SoGanho_TemApenasGanhoComprovadoEMarginalSeguros()
    {
        var cat = Catalogo();
        var p = Perfil(notebook: false);
        Assert.Equal("Só o que tem ganho", p.Nome);
        Assert.True(p.ModoSeguroAntiCheat);
        Assert.False(p.ReverterTudo);
        Assert.True(p.Aplicar.Count >= 10, "perfil não pode ficar vazio");
        Assert.Equal(p.Aplicar.Count, p.Aplicar.Distinct().Count());
        foreach (var id in p.Aplicar)
        {
            var t = cat.Single(x => x.Id == id);
            Assert.Contains(t.Classificacao, new[] { "ganho_comprovado", "marginal" });
            Assert.NotEqual("placebo", t.Classificacao);
            Assert.NotEqual("risco_seguranca", t.Classificacao);
            Assert.True(t.AnticheatSafe);
            Assert.False(AntiCheatGuard.TouchesSensitive(t), id);
            Assert.NotEqual("avancado", t.Risco);
            Assert.False(t.Personalizado);
        }
    }

    [Fact]
    public void SoGanho_IncluiOsGanhosDiretos_ExcluiCondicionaisEOsQueTemContrapartida()
    {
        var p = Perfil(notebook: false).Aplicar;
        foreach (var id in new[] { "input_disable_mouse_acceleration", "sys_game_mode_on", "sys_disable_gamedvr", "cpu_disable_power_throttling", "gpu_enable_windowed_optimizations" })
            Assert.Contains(id, p);
        foreach (var id in new[] { "gpu_disable_mpo", "gpu_enable_hags", "debloat_disable_wsearch", "debloat_disable_spooler", "kernel_disable_fast_startup",
                                   "sec_disable_vbs", "sec_disable_hvci", "kernel_disable_spectre_meltdown", "nvidia_drs_vsync_off", "debloat_disable_telemetry_policy" })
            Assert.DoesNotContain(id, p);
    }

    [Fact]
    public void SoGanho_NotebookNaoRecebeAjustesQueElevamEnergia_ESubconjuntoDoCompetitivo()
    {
        var desktop = Perfil(false).Aplicar;
        var note = Perfil(true).Aplicar;
        Assert.DoesNotContain("cpu_min_processor_state_100", note);
        Assert.DoesNotContain("cpu_disable_core_parking", note);
        Assert.True(note.Count <= desktop.Count);
        var hw = new HardwareProfile { WindowsBuild = 26100, CpuFabricante = "GenuineIntel", CpuNome = "Intel Core", Gpus = { "NVIDIA GeForce RTX 3070" } };
        using var h = new TestHive();
        var svc = new ToscoService(Catalogo(), hw, h.Reg, h.Runner, h.NewBackup());
        var comp = svc.Perfis.PerfisProntos().Single(x => x.Chave == "competitivo_maximo").Aplicar;
        Assert.All(desktop, id => Assert.Contains(id, comp));
    }
}
