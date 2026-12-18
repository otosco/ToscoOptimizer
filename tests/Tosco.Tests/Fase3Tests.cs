using System.Diagnostics;
using Tosco.Core.Booster;
using Tosco.Core.Diagnostics;
using Tosco.Core.Diff;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;
using Tosco.Core.Profiles;

namespace Tosco.Tests;

public class Fase3Tests
{
    private static HardwareProfile Perfil() => new()
    {
        CpuFabricante = "GenuineIntel", CpuNome = "Intel Core i7-12700K", Gpus = { "NVIDIA GeForce RTX 3070" },
        Redes = { "Realtek PCIe GbE Family Controller" }, RamGb = 32, WindowsBuild = 22631,
        Discos = { new DiscoInfo { Modelo = "Samsung 980", Tipo = "nvme" } }
    };

    // ---------- Extrator / Detector de Placebos ----------
    private static SnapshotDiffService NovoSvc(TestHive h) =>
        new(h.Reg, h.Runner, new[] { new SnapshotRoot("HKCU", h.Path) }, 4);

    [Fact]
    public void Snapshot_ClassificaValidoPlaceboERuido_EExportaSoValidos()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "Existente", "dword", "5");
        h.Runner.Bcd["nx"] = "OptIn";
        var svc = NovoSvc(h);
        var antes = svc.Capturar();

        h.Reg.Write("HKCU", h.Path, "Existente", "dword", "9");              // alterado, válido
        h.Reg.Write("HKCU", h.Path, "NovoTweak", "dword", "1");              // adicionado, válido
        h.Reg.Write("HKCU", h.Path, "AlwaysUnloadDLL", "dword", "1");        // placebo
        h.Reg.Write("HKCU", h.Path + "\\Memory Management", "IoPageLockLimit", "dword", "4096"); // placebo
        h.Reg.Write("HKCU", h.Path, "IRQ8Priority", "dword", "1");           // placebo
        h.Reg.Write("HKCU", h.Path, "LastWriteTimeStamp", "qword", "133000000000000000"); // ruído (timestamp)
        h.Reg.Write("HKCU", h.Path + "\\RecentDocs", "0", "string", "arquivo.txt");        // ruído (MRU)
        h.Runner.Bcd["useplatformclock"] = "Yes";                            // placebo (bcdedit)
        h.Runner.Bcd["tscsyncpolicy"] = "Enhanced";                          // válido (bcdedit)

        var a = svc.Comparar(antes);

        Assert.Contains(a.Validas, c => c.Nome == "Existente" && c.Tipo == DiffKind.Alterado && c.Antes == "5" && c.Depois == "9");
        Assert.Contains(a.Validas, c => c.Nome == "NovoTweak" && c.Tipo == DiffKind.Adicionado);
        Assert.Contains(a.Validas, c => c.Origem == "bcdedit" && c.Nome == "tscsyncpolicy");
        var placebos = a.Placebos.Select(p => p.Nome).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("AlwaysUnloadDLL", placebos);
        Assert.Contains("IoPageLockLimit", placebos);
        Assert.Contains("IRQ8Priority", placebos);
        Assert.Contains("useplatformclock", placebos);
        Assert.All(a.Placebos, p => Assert.Contains("Possível Placebo / Obsoleto", p.Motivo));
        Assert.DoesNotContain(a.Validas, c => c.Nome is "LastWriteTimeStamp" or "0");
        Assert.True(a.RuidoDescartado >= 1);

        var arquivo = Path.Combine(h.Dir, "custom_tweaks.json");
        var r = SnapshotDiffService.Exportar(a, arquivo);
        Assert.Equal(3, r.Adicionados);
        var custom = TweakCatalog.ParseAndValidate(File.ReadAllText(arquivo)); // valida todos os campos obrigatórios
        Assert.Equal(3, custom.Count);
        Assert.DoesNotContain(custom, t => t.Id.Contains("alwaysunloaddll"));
        Assert.All(custom, t => { Assert.True(t.Personalizado); Assert.Equal(false, t.AnticheatSafe); });

        // Reexportar não duplica.
        var r2 = SnapshotDiffService.Exportar(a, arquivo);
        Assert.Equal(0, r2.Adicionados);
        Assert.Equal(3, TweakCatalog.ParseAndValidate(File.ReadAllText(arquivo)).Count);
    }

    [Fact]
    public void Snapshot_TweakExportadoAplicaEReverteDeVerdade()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "Alvo", "dword", "5");
        var svc = NovoSvc(h);
        var antes = svc.Capturar();
        h.Reg.Write("HKCU", h.Path, "Alvo", "dword", "9");
        h.Reg.Write("HKCU", h.Path, "Criado", "string", "x");
        var a = svc.Comparar(antes);
        // volta ao estado inicial para testar o toggle
        h.Reg.Write("HKCU", h.Path, "Alvo", "dword", "5");
        h.Reg.DeleteValue("HKCU", h.Path, "Criado");

        var tAlvo = SnapshotDiffService.ParaTweak(a.Validas.Single(c => c.Nome == "Alvo"));
        var tCriado = SnapshotDiffService.ParaTweak(a.Validas.Single(c => c.Nome == "Criado"));
        Assert.Empty(TweakCatalog.Validate(new[] { tAlvo, tCriado }));

        var eng = h.NewEngine();
        Assert.True(eng.Apply(tAlvo).Ok);
        Assert.True(eng.Apply(tCriado).Ok);
        Assert.Equal("9", h.Reg.Read("HKCU", h.Path, "Alvo")!.Data);
        Assert.Equal("x", h.Reg.Read("HKCU", h.Path, "Criado")!.Data);
        Assert.Equal(TweakState.Ativo, eng.Verify(tAlvo).Estado);

        Assert.True(eng.Revert(tAlvo).Ok);
        Assert.True(eng.Revert(tCriado).Ok);
        Assert.Equal("5", h.Reg.Read("HKCU", h.Path, "Alvo")!.Data);
        Assert.Null(h.Reg.Read("HKCU", h.Path, "Criado"));
    }

    [Fact]
    public void Snapshot_RemocoesSaoInformativasENaoExportadas()
    {
        using var h = new TestHive();
        h.Reg.Write("HKCU", h.Path, "Sumiu", "dword", "1");
        var svc = NovoSvc(h);
        var antes = svc.Capturar();
        h.Reg.DeleteValue("HKCU", h.Path, "Sumiu");
        var a = svc.Comparar(antes);
        Assert.Single(a.Informativas);
        Assert.Empty(a.Validas);
        var r = SnapshotDiffService.Exportar(a, Path.Combine(h.Dir, "c.json"));
        Assert.Equal(0, r.Adicionados);
    }

    [Fact]
    public void Snapshot_RaizesPadraoCobremAsArvoresDaSpec()
    {
        var r = SnapshotDiffService.RaizesPadrao.Select(x => $"{x.Hive}\\{x.Caminho}").ToList();
        Assert.Contains(@"HKLM\SYSTEM\CurrentControlSet", r);
        Assert.Contains(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia", r);
        Assert.Contains(@"HKLM\SOFTWARE\Policies", r);
        Assert.Contains(@"HKCU\Control Panel", r);
        Assert.Contains(@"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion", r);
        foreach (var n in new[] { "useplatformclock", "AlwaysUnloadDLL", "IRQ8Priority", "IoPageLockLimit" })
            Assert.True(SnapshotDiffService.PlacebosConhecidos.ContainsKey(n), n);
    }

    [Theory]
    [InlineData(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs", true)]
    [InlineData(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU", true)]
    [InlineData(@"SYSTEM\CurrentControlSet\Enum\PCI\VEN_10DE", true)]
    [InlineData(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", false)]
    [InlineData(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", false)]
    [InlineData(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", false)]
    public void Snapshot_FiltroDeCaminhoNaoDescartaTweaksReais(string caminho, bool ruido) =>
        Assert.Equal(ruido, SnapshotDiffService.EhCaminhoRuido(caminho));

    // ---------- Game Booster em tempo real ----------
    private sealed class FakeSource : IProcessSource
    {
        public List<(string Nome, int Pid, long Ram)> Procs = new();
        public IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar() => Procs.Select(p => (p.Nome, p.Pid, p.Ram)).ToList();
        public void Encerrar(int pid) => Procs.RemoveAll(p => p.Pid == pid);
    }

    private sealed class FakeControl : IProcessControl
    {
        public Dictionary<int, EstadoProcesso> Estados = new();
        public HashSet<int> Negados = new();
        public EstadoProcesso? Ler(int pid) => Estados.TryGetValue(pid, out var e) ? e : null;
        public void Definir(int pid, ProcessPriorityClass? prioridade, ulong? afinidade)
        {
            if (Negados.Contains(pid)) throw new UnauthorizedAccessException("acesso negado");
            var atual = Estados[pid];
            Estados[pid] = new EstadoProcesso(prioridade ?? atual.Prioridade, afinidade ?? atual.Afinidade);
        }
    }

    private sealed class FakeTopo : ITopologyProvider
    {
        public Topologia? Detectar() => new(0x00FF, 0xFF00, "fake");
    }

    private sealed class FakeMem : IMemoryTools
    {
        public int Limpezas;
        public MemoriaInfo? Ler() => new(16000, 6000, Limpezas > 0 ? 100 : 5000, 200, 4700);
        public (bool, string) LimparStandby() { Limpezas++; return (true, "ok"); }
    }

    private static (GameBoosterService b, FakeSource s, FakeControl c, FakeMem m) NovoBooster(string? path = null)
    {
        var s = new FakeSource();
        var c = new FakeControl();
        var m = new FakeMem();
        return (new GameBoosterService(s, c, new FakeTopo(), m, path), s, c, m);
    }

    [Fact]
    public void Sessao_AplicaHighAfinidadeIsolaFundoLimpaStandbyEReverteAoFechar()
    {
        var (b, s, c, m) = NovoBooster();
        s.Procs.Add(("cs2", 100, 0));
        s.Procs.Add(("chrome", 200, 0));
        s.Procs.Add(("Discord", 201, 0));   // Recomendado=false: não isola
        s.Procs.Add(("explorer", 202, 0));  // protegido
        c.Estados[100] = new(ProcessPriorityClass.Normal, 0xFFFF);
        c.Estados[200] = new(ProcessPriorityClass.Normal, 0xFFFF);
        c.Estados[201] = new(ProcessPriorityClass.Normal, 0xFFFF);
        c.Estados[202] = new(ProcessPriorityClass.Normal, 0xFFFF);

        var st = b.IniciarSessao(tocarProcessoDoJogo: true, intervaloMs: 0);
        Assert.True(st.Ativa);
        Assert.Equal(ProcessPriorityClass.High, c.Estados[100].Prioridade);
        Assert.Equal(0x00FFUL, c.Estados[100].Afinidade);
        Assert.Equal(0xFF00UL, c.Estados[200].Afinidade);
        Assert.Equal(0xFFFFUL, c.Estados[201].Afinidade);
        Assert.Equal(0xFFFFUL, c.Estados[202].Afinidade);
        Assert.Equal(1, m.Limpezas);
        Assert.Single(st.Jogos);
        Assert.Equal(1, st.AppsIsoladosNoFundo);

        // jogo fecha -> apps de fundo voltam ao original
        s.Procs.RemoveAll(p => p.Pid == 100);
        st = b.Tick();
        Assert.Empty(st.Jogos);
        Assert.Equal(0xFFFFUL, c.Estados[200].Afinidade);
        Assert.Equal(0, st.AppsIsoladosNoFundo);
        Assert.Equal(1, m.Limpezas); // não limpa de novo sem jogo novo
    }

    [Fact]
    public void Sessao_EncerrarRestauraJogoEFundo_ModoSeguroNaoToscaNoJogo()
    {
        var (b, s, c, _) = NovoBooster();
        s.Procs.Add(("r5apex", 10, 0));
        s.Procs.Add(("msedge", 11, 0));
        c.Estados[10] = new(ProcessPriorityClass.Normal, 0xFFFF);
        c.Estados[11] = new(ProcessPriorityClass.Normal, 0xFFFF);

        b.IniciarSessao(tocarProcessoDoJogo: true, intervaloMs: 0);
        Assert.Equal(ProcessPriorityClass.High, c.Estados[10].Prioridade);
        b.EncerrarSessao();
        Assert.Equal(ProcessPriorityClass.Normal, c.Estados[10].Prioridade);
        Assert.Equal(0xFFFFUL, c.Estados[10].Afinidade);
        Assert.Equal(0xFFFFUL, c.Estados[11].Afinidade);
        Assert.False(b.Status().Ativa);

        var (b2, s2, c2, _) = NovoBooster();
        s2.Procs.Add(("cs2", 20, 0));
        c2.Estados[20] = new(ProcessPriorityClass.Normal, 0xFFFF);
        var st = b2.IniciarSessao(tocarProcessoDoJogo: false, intervaloMs: 0);
        Assert.Equal(ProcessPriorityClass.Normal, c2.Estados[20].Prioridade);
        Assert.Equal(0xFFFFUL, c2.Estados[20].Afinidade);
        Assert.False(st.Jogos.Single().PrioridadeAplicada);
    }

    [Fact]
    public void Sessao_AcessoNegadoNoJogoEhRelatadoSemQuebrar()
    {
        var (b, s, c, _) = NovoBooster();
        s.Procs.Add(("VALORANT-Win64-Shipping", 30, 0));
        c.Estados[30] = new(ProcessPriorityClass.Normal, 0xFFFF);
        c.Negados.Add(30);
        var st = b.IniciarSessao(true, 0);
        Assert.False(st.Jogos.Single().PrioridadeAplicada);
        Assert.Contains(st.Eventos, e => e.Contains("não foi possível ajustar"));
    }

    [Fact]
    public void Sessao_ListaEditavelPersisteEProtegeProcessosCriticos()
    {
        var path = Path.Combine(Path.GetTempPath(), "tosco_games_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var (b, _, _, _) = NovoBooster(path);
            Assert.Contains("cs2.exe", b.Jogos);
            Assert.True(b.AdicionarJogo("Meu Jogo"));
            Assert.False(b.AdicionarJogo("meu jogo.EXE"));
            Assert.True(b.RemoverJogo("cs2"));
            Assert.Throws<ArgumentException>(() => b.AdicionarJogo("explorer.exe"));
            Assert.Throws<ArgumentException>(() => b.AdicionarJogo("   "));

            var (b2, _, _, _) = NovoBooster(path);
            Assert.Contains("Meu Jogo.exe", b2.Jogos);
            Assert.DoesNotContain("cs2.exe", b2.Jogos);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void Topologia_DetectaPCoresEHibridosECcdsAmd()
    {
        // Intel híbrida: 4 threads P (classe 1) + 4 E (classe 0)
        var intel = Enumerable.Range(0, 8).Select(i => new CpuSetInfo(i, i / 2, 0, i < 4 ? 1 : 0)).ToList();
        var t = TopologyAnalyzer.Analisar(intel)!;
        Assert.Equal(0x0FUL, t.MascaraPreferida);
        Assert.Equal(0xF0UL, t.MascaraSecundaria);

        // AMD 2 CCDs: L3 0 e L3 1
        var amd = Enumerable.Range(0, 8).Select(i => new CpuSetInfo(i, i / 2, i < 4 ? 0 : 1, 0)).ToList();
        var t2 = TopologyAnalyzer.Analisar(amd)!;
        Assert.Equal(0x0FUL, t2.MascaraPreferida);
        Assert.Equal(0xF0UL, t2.MascaraSecundaria);

        // Homogênea: sem divisão
        var homog = Enumerable.Range(0, 8).Select(i => new CpuSetInfo(i, i / 2, 0, 0)).ToList();
        Assert.Null(TopologyAnalyzer.Analisar(homog));
    }

    // ---------- Diagnóstico & Limpeza ----------
    [Fact]
    public void Diagnostico_InterpretaListaDeMemoriaEStandby()
    {
        var buf = new byte[176];
        void Set(int i, ulong v) => BitConverter.GetBytes(v).CopyTo(buf, i * 8);
        Set(0, 1000); Set(1, 2000);          // zero + free = 3000 páginas
        Set(2, 256);                          // modificada
        Set(5, 25600); Set(6, 25600);         // standby: 51200 páginas = 200 MB
        var m = SystemMemoryTools.Interpretar(buf, 1024);
        Assert.Equal(200, m.StandbyMb);
        Assert.Equal(12, m.LivreMb);
        Assert.Equal(1, m.ModificadaMb);
        Assert.Equal(811, m.AtivaMb);
    }

    [Fact]
    public void Diagnostico_LimparStandbyMedeAntesEDepois()
    {
        using var h = new TestHive();
        var d = new DiagnosticsService(h.Reg, h.Runner, new FakeMem());
        var r = d.LimparStandby();
        Assert.True(r.Ok);
        Assert.Equal(4900, r.LiberadoMb);
    }

    [Fact]
    public void Cache_MedeELimpaCalculandoEspacoLiberado()
    {
        using var h = new TestHive();
        var a = Path.Combine(h.Dir, "cacheA");
        var b = Path.Combine(h.Dir, "cacheB");
        Directory.CreateDirectory(Path.Combine(a, "sub"));
        Directory.CreateDirectory(b);
        File.WriteAllBytes(Path.Combine(a, "x.bin"), new byte[1024 * 1024]);
        File.WriteAllBytes(Path.Combine(a, "sub", "y.bin"), new byte[1024 * 1024]);
        File.WriteAllBytes(Path.Combine(b, "z.bin"), new byte[512 * 1024]);
        var emUso = Path.Combine(b, "preso.bin");
        var cleaner = new CacheCleaner(new[]
        {
            new CacheAlvo("a", "A", a, "aviso"), new CacheAlvo("b", "B", b, "aviso"), new CacheAlvo("nao_existe", "N", Path.Combine(h.Dir, "nada"), "")
        });

        var medidas = cleaner.Medir();
        Assert.Equal(2.0, medidas.Single(x => x.Id == "a").Mb);
        Assert.False(medidas.Single(x => x.Id == "nao_existe").Existe);
        Assert.True(File.Exists(Path.Combine(a, "x.bin"))); // medir não apaga

        using (new FileStream(emUso, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) // arquivo em uso
        {
            var r = cleaner.Limpar(new[] { "a", "b" });
            Assert.Equal(2.5, r.LiberadoMb);
            Assert.Equal(3, r.ArquivosRemovidos);
            Assert.Equal(1, r.ArquivosEmUso);
        }
        Assert.True(Directory.Exists(a));  // pasta raiz preservada
        Assert.Empty(Directory.GetFileSystemEntries(a));
    }

    [Fact]
    public void Cache_AlvosPadraoCobremTempDxShaderENvidiaEBloqueiaCaminhosPerigosos()
    {
        var ids = CacheCleaner.AlvosPadrao().Select(x => x.Id).ToList();
        Assert.Contains("temp_usuario", ids);
        Assert.Contains("dx_shader_cache", ids);
        Assert.Contains("nvidia_dxcache", ids);
        Assert.False(CacheCleaner.CaminhoSeguro(@"C:\"));
        Assert.False(CacheCleaner.CaminhoSeguro(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(CacheCleaner.CaminhoSeguro(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        Assert.True(CacheCleaner.CaminhoSeguro(Path.GetTempPath().TrimEnd('\\')));
    }

    private sealed class FakeProbe : ILatencyProbe
    {
        public Func<string, bool, int, double?> F = (_, _, _) => 10;
        public double? Sondar(string host, bool tcp, int timeoutMs) => F(host, tcp, timeoutMs);
    }

    [Fact]
    public void Latencia_CalculaMediaJitterEPerda()
    {
        var st = LatencyService.Calcular(new double?[] { 10, 20, null, 10 });
        Assert.Equal(1, st.Perdidos);
        Assert.Equal(13.3, st.Media);
        Assert.Equal(10, st.Min);
        Assert.Equal(20, st.Max);
        Assert.Equal(10, st.Jitter);       // |20-10| e |10-20| -> média 10
        Assert.Equal(25, st.PerdaPercentual);
        Assert.Null(LatencyService.Calcular(new double?[] { null, null }).Media);
    }

    [Fact]
    public void Latencia_FazFallbackParaTcpQuandoIcmpBloqueado()
    {
        var probe = new FakeProbe { F = (host, tcp, _) => host == "icmp.bloqueado" && !tcp ? null : 30 };
        var svc = new LatencyService(probe);
        var r = svc.Testar(5, new[] { new ServidorTeste("A", "icmp.bloqueado"), new ServidorTeste("B", "normal") });
        Assert.Equal("TCP 443", r.Single(x => x.Host == "icmp.bloqueado").Metodo);
        Assert.Equal("ICMP", r.Single(x => x.Host == "normal").Metodo);
        Assert.All(r, x => Assert.Equal(30, x.MediaMs));
        Assert.True(LatencyService.ServidoresBr.Count >= 4);
    }

    // ---------- Perfis & CLI ----------
    [Fact]
    public void Perfis_ProntosResolvemParaCatalogoRealSemConflitosNemItensInseguros()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "tweaks.json"));
        var catalogo = TweakCatalog.ParseAndValidate(json);
        using var h = new TestHive();
        var svc = new ToscoService(catalogo, Perfil(), h.Reg, h.Runner, h.NewBackup());
        var perfis = svc.Perfis.PerfisProntos();

        Assert.Equal(new[] { "competitivo_maximo", "equilibrado", "so_ganho", "padrao_windows" }, perfis.Select(p => p.Chave).ToArray());
        Assert.Equal("Competitivo Máximo", perfis[0].Nome);
        Assert.Equal("Equilibrado (Anti-Cheat Safe)", perfis[1].Nome);
        Assert.Equal("Só o que tem ganho", perfis[2].Nome);
        Assert.Equal("Padrão Windows (Reverter Tudo)", perfis[3].Nome);

        var comp = perfis[0].Aplicar;
        var equi = perfis[1].Aplicar;
        Assert.NotEmpty(equi);
        Assert.True(comp.Count > equi.Count);
        Assert.All(equi, id => Assert.Contains(id, comp.Concat(new[] { "cpu_prio_sep_competitivo" })));
        foreach (var id in comp.Concat(equi))
        {
            var t = catalogo.Single(x => x.Id == id);
            Assert.True(t.AnticheatSafe);
            Assert.False(AntiCheatGuard.TouchesSensitive(t));
            Assert.True(TweakFilter.MatchesHardware(t, Perfil()));
        }
        Assert.DoesNotContain("sec_disable_hvci", comp);
        Assert.DoesNotContain("kernel_disable_spectre_meltdown", comp);
        Assert.DoesNotContain("cpu_prio_sep_padrao", comp);
        Assert.DoesNotContain("cpu_prio_sep_foreground", comp);
        Assert.All(equi, id => Assert.Equal("seguro", catalogo.Single(x => x.Id == id).Risco));
        Assert.True(perfis[3].ReverterTudo);
        Assert.Equal(catalogo.Count, perfis[3].Reverter.Count);
        Assert.Empty(svc.Perfis.IdsDesconhecidos(perfis[0]));
    }

    [Fact]
    public void Perfis_AplicaEReverteDeVerdadeEPulaJaAtivos()
    {
        using var h = new TestHive();
        var t1 = h.Tweak("t1", new[] { h.Reg_("A", "dword", 1) }, new[] { h.Reg_("A", "dword", 0) }, new[] { h.Reg_("A", "dword", 1) });
        var t2 = h.Tweak("t2", new[] { h.Reg_("B", "dword", 1) }, new[] { h.Reg_("B", "dword", 0) }, new[] { h.Reg_("B", "dword", 1) });
        var perigoso = h.Tweak("sec", new[] { h.Reg_("C", "dword", 1) }, new[] { h.Reg_("C", "dword", 0) }, anticheat: false);
        var svc = new ToscoService(new[] { t1, t2, perigoso }, Perfil(), h.Reg, h.Runner, h.NewBackup());

        var perfil = new PerfilDefinicao { Nome = "teste", Aplicar = { "t1", "t2", "sec" }, ModoSeguroAntiCheat = true };
        var r = svc.Perfis.Aplicar(perfil);
        Assert.Equal(2, r.Aplicados);
        Assert.Single(r.Erros);                  // 'sec' bloqueado pelo Modo Seguro
        Assert.Contains("Modo Seguro", r.Erros[0]);
        Assert.Null(h.Reg.Read("HKCU", h.Path, "C"));
        Assert.Equal("1", h.Reg.Read("HKCU", h.Path, "A")!.Data);

        var r2 = svc.Perfis.Aplicar(perfil);
        Assert.Equal(0, r2.Aplicados);           // já ativos
        Assert.Equal(2, r2.Ignorados);

        var rev = svc.Perfis.ReverterTudo();
        Assert.True(rev.Ok, string.Join(";", rev.Erros));
        Assert.Equal("0", h.Reg.Read("HKCU", h.Path, "A")?.Data ?? "0");
        Assert.NotEqual("1", h.Reg.Read("HKCU", h.Path, "B")?.Data);
    }

    [Fact]
    public void Perfis_CarregaArquivoJsonEValidaEntradas()
    {
        using var h = new TestHive();
        var t1 = h.Tweak("t1", new[] { h.Reg_("A", "dword", 1) }, new[] { h.Reg_("A", "dword", 0) });
        var svc = new ToscoService(new[] { t1 }, Perfil(), h.Reg, h.Runner, h.NewBackup());
        var arq = Path.Combine(h.Dir, "perfil.json");
        File.WriteAllText(arq, "{\"nome\":\"x\",\"aplicar\":[\"t1\",\"fantasma\"]}");
        var p = svc.Perfis.Carregar(arq);
        Assert.True(p.ModoSeguroAntiCheat);
        Assert.Equal(new[] { "fantasma" }, svc.Perfis.IdsDesconhecidos(p).ToArray());
        Assert.False(svc.Perfis.Aplicar(p).Ok);

        File.WriteAllText(arq, "{ invalido");
        Assert.Throws<InvalidDataException>(() => svc.Perfis.Carregar(arq));
        File.WriteAllText(arq, "{\"nome\":\"vazio\"}");
        Assert.Throws<InvalidDataException>(() => svc.Perfis.Carregar(arq));
        Assert.Throws<FileNotFoundException>(() => svc.Perfis.Carregar("nao_existe_" + Guid.NewGuid()));
        Assert.Equal("equilibrado", svc.Perfis.Carregar("equilibrado").Chave);

        var rt = PerfilService_Roundtrip(svc.Perfis.ProntoPorChave("padrao_windows")!);
        Assert.True(rt.ReverterTudo);
    }

    private static PerfilDefinicao PerfilService_Roundtrip(PerfilDefinicao p) =>
        System.Text.Json.JsonSerializer.Deserialize<PerfilDefinicao>(ProfileService.Serializar(p))!;
}

