using System.Text.Json;
using Tosco.Core;
using Tosco.Core.Backup;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;
using Tosco.Core.Nvidia;

namespace Tosco.Tests;

/// <summary>NvAPI falsa em memória: nenhum teste chama o driver real.</summary>
public sealed class FakeNvApi : INvApiDrs
{
    public NvApiDisponibilidade Disp = NvApiDisponibilidade.Disponivel;
    /// <summary>Overrides do usuário no Base Profile.</summary>
    public Dictionary<uint, uint> Overrides = new();
    /// <summary>Valores predefinidos pelo driver (sem override).</summary>
    public Dictionary<uint, uint> Padroes = new();
    /// <summary>Ids que o "driver" reconhece; gravar outro id falha.</summary>
    public HashSet<uint> Conhecidos = NvDrsSettings.Conhecidos.Select(s => s.Id).ToHashSet();
    public uint? FalharAoGravar;
    public List<string> Chamadas = new();

    public NvApiDisponibilidade Disponibilidade => Disp;
    public string? MotivoIndisponivel => Disp == NvApiDisponibilidade.Disponivel ? null : "indisponível (fake)";

    public NvDrsEstado Ler(uint id)
    {
        Chamadas.Add($"ler {id:X8}");
        if (Disp != NvApiDisponibilidade.Disponivel) throw new NvApiException("indisponível");
        if (Overrides.TryGetValue(id, out var o)) return new NvDrsEstado(true, false, o);
        if (Padroes.TryGetValue(id, out var p)) return new NvDrsEstado(true, true, p);
        return new NvDrsEstado(false, true, 0);
    }

    public void Gravar(uint id, uint valor)
    {
        Chamadas.Add($"gravar {id:X8}={valor}");
        if (Disp != NvApiDisponibilidade.Disponivel) throw new NvApiException("indisponível");
        if (!Conhecidos.Contains(id)) throw new NvApiException("setting desconhecido", -160);
        if (FalharAoGravar == id) throw new NvApiException("falha simulada", -1);
        Overrides[id] = valor;
    }

    public void RestaurarPadrao(uint id)
    {
        Chamadas.Add($"restaurar {id:X8}");
        if (Disp != NvApiDisponibilidade.Disponivel) throw new NvApiException("indisponível");
        Overrides.Remove(id);
    }

    public int Gravacoes => Chamadas.Count(c => c.StartsWith("gravar"));
}

public class NvidiaDrsTests
{
    private const uint Pstate = NvDrsSettings.PreferredPstate;
    private const uint Vsync = NvDrsSettings.VsyncMode;

    private static string BaseDir => AppContext.BaseDirectory;
    private static List<TweakDefinition> Catalogo() =>
        TweakCatalog.ParseAndValidate(File.ReadAllText(Path.Combine(BaseDir, "Data", "tweaks.json")));

    private static TweakAction Acao(string nome, string? valor, bool ausente = false) => new()
    {
        Tipo = "nvapi_drs", Nome = nome, ValorTipo = "dword", Valor = valor, Ausente = ausente
    };

    private static TweakDefinition Tweak(TestHive h, string id, params (uint id, uint valor)[] itens)
    {
        var t = h.Tweak(id, itens.Select(i => Acao(NvDrsSettings.Chave(i.id), i.valor.ToString())),
            itens.Select(i => Acao(NvDrsSettings.Chave(i.id), null, ausente: true)));
        t.Hardware = new() { "gpu_nvidia" };
        return t;
    }

    private static TweakEngine Engine(TestHive h, FakeNvApi nv, BackupStore? b = null) => new(h.Reg, h.Runner, b ?? h.NewBackup(), nv);

    // ---------------------------------------------------------------- apply / revert / backup
    [Fact]
    public void Apply_SemOverridePrevio_GravaESalvaBackupComoInexistente_ERevertRemoveOOverride()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        nv.Padroes[Pstate] = 5; // padrão do driver, sem override
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t1", (Pstate, 1));

        Assert.Equal(TweakState.Inativo, eng.Verify(t).Estado);
        var r = eng.Apply(t);
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Equal(1u, nv.Overrides[Pstate]);
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado);

        // backup em disco, capturado como "não existia" (sem override)
        var e = new BackupStore(h.BackupPath).Get("nvapi_drs|0x1057eb71");
        Assert.NotNull(e);
        Assert.True(e!.NaoExistia);
        Assert.Contains("nv_t1", e.Tweaks);

        var rv = eng.Revert(t);
        Assert.True(rv.Ok, string.Join("; ", rv.Erros));
        Assert.False(nv.Overrides.ContainsKey(Pstate));
        Assert.Contains($"restaurar {Pstate:X8}", nv.Chamadas);
        Assert.Equal(TweakState.Inativo, eng.Verify(t).Estado);
    }

    [Fact]
    public void Apply_ComOverridePrevio_GuardaValorOriginal_ERevertRegrava()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        nv.Overrides[Pstate] = 3;
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t2", (Pstate, 1));

        Assert.True(eng.Apply(t).Ok);
        Assert.Equal(1u, nv.Overrides[Pstate]);
        var e = eng.Backup.Get("nvapi_drs|0x1057eb71")!;
        Assert.False(e.NaoExistia);
        Assert.Equal("3", e.ValorOriginal);

        Assert.True(eng.Revert(t).Ok);
        Assert.Equal(3u, nv.Overrides[Pstate]);
    }

    [Fact]
    public void Backup_ECapturadoUmaVez_SegundoApplyNaoSobrescreveOOriginal()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        nv.Overrides[Pstate] = 3;
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t3", (Pstate, 1));
        Assert.True(eng.Apply(t).Ok);
        Assert.True(eng.Apply(t).Ok); // reaplicar: valor atual já é 1, mas o original (3) permanece
        Assert.Equal("3", eng.Backup.Get("nvapi_drs|0x1057eb71")!.ValorOriginal);
    }

    [Fact]
    public void Apply_BackupVemAntesDaEscrita_EFalhaFazRollbackDosSettingsJaGravados()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi { FalharAoGravar = Vsync };
        nv.Overrides[Pstate] = 3;
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t4", (Pstate, 1), (Vsync, NvDrsSettings.VsyncForceOff));

        var r = eng.Apply(t);
        Assert.False(r.Ok);
        Assert.Equal(0, r.Alteracoes);
        // o primeiro setting foi gravado e depois devolvido ao original (3); o segundo nunca existiu
        Assert.Equal(3u, nv.Overrides[Pstate]);
        Assert.False(nv.Overrides.ContainsKey(Vsync));
        // o backup foi persistido antes de qualquer escrita
        var disco = new BackupStore(h.BackupPath);
        Assert.NotNull(disco.Get("nvapi_drs|0x1057eb71"));
        Assert.NotNull(disco.Get("nvapi_drs|0x00a879cf"));
        var primeiraGravacao = nv.Chamadas.FindIndex(c => c.StartsWith("gravar"));
        Assert.True(primeiraGravacao > 0);
    }

    [Fact]
    public void RestoreFactory_RestauraSettingsNvidiaDoBackup()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        nv.Overrides[Pstate] = 3;
        var eng = Engine(h, nv);
        Assert.True(eng.Apply(Tweak(h, "nv_t5", (Pstate, 1), (Vsync, NvDrsSettings.VsyncForceOff))).Ok);
        var f = eng.RestoreFactory();
        Assert.True(f.Ok, string.Join("; ", f.Erros));
        Assert.Equal(3u, nv.Overrides[Pstate]);
        Assert.False(nv.Overrides.ContainsKey(Vsync));
        Assert.Equal(0, eng.Backup.Count);
    }

    [Fact]
    public void RestoreFactory_SemNvApi_DescartaEntradasNvidiaSemErro()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        var eng = Engine(h, nv);
        Assert.True(eng.Apply(Tweak(h, "nv_t6", (Pstate, 1))).Ok);
        nv.Disp = NvApiDisponibilidade.SemBiblioteca; // GPU/driver removidos depois
        var f = eng.RestoreFactory();
        Assert.True(f.Ok, string.Join("; ", f.Erros));
        Assert.Equal(0, eng.Backup.Count);
    }

    // ---------------------------------------------------------------- já aplicado
    [Fact]
    public void Verify_PadraoDoDriverIgualAoAlvo_MostraJaAplicado_SemEscrever()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        nv.Padroes[NvDrsSettings.PrerenderLimit] = 1; // o driver já vale 1, sem override
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t7", (NvDrsSettings.PrerenderLimit, 1));
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado);
        Assert.Equal(0, nv.Gravacoes);
    }

    [Fact]
    public void Verify_OverrideDoUsuarioIgualAoAlvo_EhAtivo_EOutroValorEhInativo()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t8", (Pstate, 1));
        nv.Overrides[Pstate] = 1;
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado);
        nv.Overrides[Pstate] = 0;
        Assert.Equal(TweakState.Inativo, eng.Verify(t).Estado);
    }

    // ---------------------------------------------------------------- sem GPU / sem DLL / id desconhecido
    [Theory]
    [InlineData(NvApiDisponibilidade.SemBiblioteca)]
    [InlineData(NvApiDisponibilidade.SemGpu)]
    [InlineData(NvApiDisponibilidade.Erro)]
    public void SemNvApi_VerifyNaoAplicavel_ApplyRecusaSemEscreverNada(NvApiDisponibilidade disp)
    {
        using var h = new TestHive();
        var nv = new FakeNvApi { Disp = disp };
        var eng = Engine(h, nv);
        var t = Tweak(h, "nv_t9", (Pstate, 1));
        Assert.Equal(TweakState.NaoAplicavel, eng.Verify(t).Estado);
        var r = eng.Apply(t);
        Assert.False(r.Ok);
        Assert.Equal(0, nv.Gravacoes);
        Assert.False(File.Exists(h.BackupPath));
    }

    [Fact]
    public void SemInterface_UsaImplementacaoNula_EngineNaoQuebra()
    {
        using var h = new TestHive();
        var eng = h.NewEngine(); // sem NvAPI informada
        var t = Tweak(h, "nv_t10", (Pstate, 1));
        Assert.Equal(TweakState.NaoAplicavel, eng.Verify(t).Estado);
        Assert.False(eng.Apply(t).Ok);
    }

    [Fact]
    public void IdDesconhecido_NaoEhTocado_NemMesmoComNvApiDisponivel()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        var eng = Engine(h, nv);
        var t = h.Tweak("nv_t11", new[] { Acao("0xDEADBEEF", "1") }, new[] { Acao("0xDEADBEEF", null, true) });
        Assert.Equal(TweakState.NaoAplicavel, eng.Verify(t).Estado);
        var r = eng.Apply(t);
        Assert.False(r.Ok);
        Assert.Equal(0, nv.Gravacoes);
    }

    [Fact]
    public void Driver_RejeitaIdQueNaoReconhece_ComErro_ESemAlterarEstado()
    {
        // Id está na lista do Tosco, mas o driver (fake) não o reconhece: a gravação falha e o rollback deixa tudo como estava.
        using var h = new TestHive();
        var nv = new FakeNvApi { Conhecidos = new HashSet<uint>() };
        var eng = Engine(h, nv);
        var r = eng.Apply(Tweak(h, "nv_t12", (Pstate, 1)));
        Assert.False(r.Ok);
        Assert.Empty(nv.Overrides);
    }

    [Fact]
    public void Catalogo_RejeitaSettingEValorDesconhecidos()
    {
        using var h = new TestHive();
        var ruim = Tweak(h, "nv_ruim", (Pstate, 1));
        ruim.Aplicar[0].Nome = "0xDEADBEEF";
        Assert.Contains(TweakCatalog.Validate(new[] { ruim }), e => e.Contains("desconhecido"));
        var valor = Tweak(h, "nv_valor", (Pstate, 1));
        valor.Aplicar[0].Valor = "4";
        Assert.Contains(TweakCatalog.Validate(new[] { valor }), e => e.Contains("não permitido"));
    }

    // ---------------------------------------------------------------- ToscoService / UI
    private static ToscoService Servico(TestHive h, FakeNvApi nv, HardwareProfile hw, IReadOnlyList<TweakDefinition>? cat = null)
        => new(cat ?? Catalogo(), hw, h.Reg, h.Runner, h.NewBackup(), nv: nv);

    private static HardwareProfile HwNvidia() => new()
    {
        WindowsBuild = 26100, Gpus = { "NVIDIA GeForce RTX 3070" }, NvidiaGpu = "NVIDIA GeForce RTX 3070", NvidiaDriver = "551.23"
    };

    [Fact]
    public void Servico_ExibeGpuEDriver_QuandoDisponivel()
    {
        using var h = new TestHive();
        var info = Servico(h, new FakeNvApi(), HwNvidia()).EstadoNvidia();
        Assert.True(info.Disponivel);
        Assert.Null(info.Motivo);
        Assert.Equal("NVIDIA GeForce RTX 3070", info.Gpu);
        Assert.Equal("551.23", info.Driver);
    }

    [Fact]
    public void Servico_SemGpuNvidia_SecaoDesativadaComMotivo_SemErro()
    {
        using var h = new TestHive();
        var hw = new HardwareProfile { WindowsBuild = 26100, Gpus = { "AMD Radeon RX 6700 XT" } };
        var svc = Servico(h, new FakeNvApi(), hw);
        var info = svc.EstadoNvidia();
        Assert.False(info.Disponivel);
        Assert.False(string.IsNullOrWhiteSpace(info.Motivo));
        var estado = svc.GetState(true); // não pode lançar
        Assert.NotNull(estado);
        Assert.DoesNotContain(Catalogo().Where(t => t.Id.StartsWith("nvidia_drs_")), t => TweakFilter.MatchesHardware(t, hw));
    }

    [Fact]
    public void Servico_GpuNvidiaMasSemDll_DesativaComMotivo_EAplicarRecusaComMensagem()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi { Disp = NvApiDisponibilidade.SemBiblioteca };
        var svc = Servico(h, nv, HwNvidia());
        var info = svc.EstadoNvidia();
        Assert.False(info.Disponivel);
        Assert.Contains("fake", info.Motivo);
        var r = svc.AplicarTipado("nvidia_drs_vsync_off", true);
        Assert.NotNull(r.Bloqueio);
        Assert.Equal(0, nv.Gravacoes);
    }

    [Fact]
    public void Servico_EndToEnd_AplicaEReverteSettingDoCatalogo()
    {
        using var h = new TestHive();
        var nv = new FakeNvApi();
        var svc = Servico(h, nv, HwNvidia());
        var (r, bloqueio) = svc.AplicarTipado("nvidia_drs_vsync_off", true);
        Assert.Null(bloqueio);
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Equal(NvDrsSettings.VsyncForceOff, nv.Overrides[Vsync]);
        var t = svc.Buscar("nvidia_drs_vsync_off")!;
        Assert.Equal(TweakState.Ativo, svc.Estado(t));
        Assert.True(svc.ReverterTipado(t).Ok);
        Assert.False(nv.Overrides.ContainsKey(Vsync));
    }

    // ---------------------------------------------------------------- catálogo e perfis
    [Fact]
    public void Catalogo_TweaksNvidia_UsamSoSettingsConhecidos_ClassificacaoHonesta_AnticheatSafe()
    {
        var nvTweaks = Catalogo().Where(t => t.Id.StartsWith("nvidia_drs_")).ToList();
        Assert.Equal(5, nvTweaks.Count);
        var ids = new HashSet<uint>();
        foreach (var t in nvTweaks)
        {
            Assert.Contains("gpu_nvidia", t.Hardware);
            Assert.True(t.AnticheatSafe);
            Assert.Equal("marginal", t.Classificacao); // ganho é de consistência/latência, não de FPS médio
            Assert.All(t.Aplicar.Concat(t.Verificar), a => Assert.Equal("nvapi_drs", a.Tipo));
            Assert.All(t.Reverter, a => { Assert.Equal("nvapi_drs", a.Tipo); Assert.True(a.Ausente); });
            foreach (var a in t.Aplicar)
            {
                Assert.True(NvDrsSettings.TentaParseId(a.Nome, out var id));
                var def = NvDrsSettings.Buscar(id);
                Assert.NotNull(def);
                Assert.Contains(uint.Parse(a.Valor!), def!.ValoresAplicaveis);
                ids.Add(id);
            }
            Assert.False(string.IsNullOrWhiteSpace(t.OQueFaz) || string.IsNullOrWhiteSpace(t.OQueNaoFaz) || string.IsNullOrWhiteSpace(t.QuandoUsar));
        }
        Assert.Equal(NvDrsSettings.Conhecidos.Select(s => s.Id).ToHashSet(), ids);
    }

    [Fact]
    public void IdsEValoresPublicos_Confirmados()
    {
        Assert.Equal(0x1057EB71u, NvDrsSettings.PreferredPstate);
        Assert.Equal(0x00A879CFu, NvDrsSettings.VsyncMode);
        Assert.Equal(138504007u, NvDrsSettings.VsyncForceOff); // 0x08416747
        Assert.Equal(0x007BA09Eu, NvDrsSettings.PrerenderLimit);
        Assert.Equal(0x0064B541u, NvDrsSettings.RefreshRateOverride);
        Assert.Equal(0x00AC8497u, NvDrsSettings.ShaderCacheSize);
        Assert.Equal(uint.MaxValue, NvDrsSettings.ShaderCacheUnlimited);
        Assert.Equal("0x1057eb71", NvDrsSettings.Chave(0x1057EB71));
        Assert.True(NvDrsSettings.TentaParseId("0x1057EB71", out var a) && a == 0x1057EB71);
        Assert.True(NvDrsSettings.TentaParseId("274197361", out var b) && b == 0x1057EB71);
        Assert.False(NvDrsSettings.TentaParseId("zzz", out _));
        Assert.False(NvDrsSettings.TentaParseId(null, out _));
    }

    [Fact]
    public void Perfis_Competitivo_SoTemOsDeBaixoRisco_EquilibradoNenhum()
    {
        using var h = new TestHive();
        var svc = Servico(h, new FakeNvApi(), HwNvidia());
        var perfis = svc.Perfis.PerfisProntos();
        var comp = perfis.Single(p => p.Chave == "competitivo_maximo").Aplicar;
        var equi = perfis.Single(p => p.Chave == "equilibrado").Aplicar;
        foreach (var id in new[] { "nvidia_drs_vsync_off", "nvidia_drs_prerender_limit_1", "nvidia_drs_refresh_rate_max" })
        {
            Assert.Contains(id, comp);
            Assert.DoesNotContain(id, equi);
        }
        foreach (var id in new[] { "nvidia_drs_power_max_performance", "nvidia_drs_shader_cache_unlimited" })
        {
            Assert.DoesNotContain(id, comp);
            Assert.DoesNotContain(id, equi);
        }
    }

    [Fact]
    public void Perfis_SemGpuNvidia_NaoIncluemTweaksNvidia()
    {
        using var h = new TestHive();
        var svc = Servico(h, new FakeNvApi(), new HardwareProfile { WindowsBuild = 26100, Gpus = { "AMD Radeon RX 6700 XT" } });
        foreach (var p in svc.Perfis.PerfisProntos().Where(p => !p.ReverterTudo))
            Assert.DoesNotContain(p.Aplicar, id => id.StartsWith("nvidia_drs_"));
    }

    [Fact]
    public void PreChecks_EnergiaMaxima_AvisaNotebook()
    {
        var t = Catalogo().Single(x => x.Id == "nvidia_drs_power_max_performance");
        Assert.True(PreChecks.AfetaEnergia(t));
        var avisos = PreChecks.Avisos(t, new HardwareProfile { Notebook = true, Gpus = { "NVIDIA GeForce RTX 3070" } }, Array.Empty<string>());
        Assert.NotEmpty(avisos);
        Assert.False(PreChecks.AfetaEnergia(Catalogo().Single(x => x.Id == "nvidia_drs_vsync_off")));
    }

    // ---------------------------------------------------------------- hardware
    [Theory]
    [InlineData("31.0.15.5123", "551.23")]
    [InlineData("32.0.15.6094", "560.94")]
    [InlineData("32.0.16.2140", "621.40")]
    [InlineData("30.0.14.9729", "497.29")]
    [InlineData("", "")]
    [InlineData("abc", "")]
    [InlineData("1.2.3", "")]
    public void VersaoDriverNvidia_ConverteDoFormatoWmi(string wmi, string esperado)
        => Assert.Equal(esperado, HardwareDetector.VersaoDriverNvidia(wmi));

    [Fact]
    public void HardwareProfile_ExpoeGpuEDriverNvidia_NoJson()
    {
        var json = JsonSerializer.Serialize(HwNvidia());
        Assert.Contains("\"nvidia_gpu\":\"NVIDIA GeForce RTX 3070\"", json);
        Assert.Contains("\"nvidia_driver\":\"551.23\"", json);
    }
}
