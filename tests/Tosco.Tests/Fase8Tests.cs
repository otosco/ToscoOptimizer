using System.Text;
using System.Text.Json;
using Tosco.Core;
using Tosco.Core.Apps;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;
using Tosco.Core.Profiles;

namespace Tosco.Tests;

/// <summary>v1.4.0: remoção de apps (fonte falsa, nunca remove nada real), dry-run, perfil exportável e catálogo de privacidade/interface.</summary>
[Collection("Loc")]
public class Fase8Tests
{
    private static string BaseDir => AppContext.BaseDirectory;
    private static string AppsJson => File.ReadAllText(Path.Combine(BaseDir, "Data", "apps.json"));
    private static List<TweakDefinition> Catalogo => TweakCatalog.ParseAndValidate(File.ReadAllText(Path.Combine(BaseDir, "Data", "tweaks.json")));

    private sealed class FakeAppx : IAppxSource
    {
        public List<AppInstalado> Instalados = new();
        public List<string> Removidos = new(), Reinstalados = new();
        public bool FalharRemocao;
        public IReadOnlyList<AppInstalado> Listar() => Instalados.ToList();
        public AppOperacao Remover(string pacoteCompleto)
        {
            if (FalharRemocao) return new(false, "negado");
            Removidos.Add(pacoteCompleto);
            Instalados.RemoveAll(a => a.PacoteCompleto == pacoteCompleto);
            return new(true, "");
        }
        public AppOperacao Reinstalar(string local) { Reinstalados.Add(local); return new(true, ""); }
    }

    private static AppInstalado App(string nome, bool naoRemovivel = false, bool fw = false, string assinatura = "Store") =>
        new(nome, nome + "_1.0.0.0_x64__8wekyb3d8bbwe", nome + "_8wekyb3d8bbwe", @"C:\Fake\" + nome, naoRemovivel, fw, assinatura);

    private static (AppsService svc, FakeAppx fonte, string reg) NovoServico(params AppInstalado[] apps)
    {
        var fonte = new FakeAppx { Instalados = apps.ToList() };
        var reg = Path.Combine(Path.GetTempPath(), "ToscoApps_" + Guid.NewGuid().ToString("N"), "apps.json");
        return (new AppsService(fonte, AppsCatalogo.Parse(AppsJson), reg), fonte, reg);
    }

    private static TweakDefinition Copia(TweakDefinition t) => JsonSerializer.Deserialize<TweakDefinition>(JsonSerializer.Serialize(t))!;

    // ------------------------------------------------------------ catálogo de apps
    [Fact]
    public void CatalogoDeApps_Valido_ProtegidosEEssenciaisNaoSaoRemoviveis()
    {
        var cat = AppsCatalogo.Parse(AppsJson);
        Assert.True(cat.Apps.Count >= 60);
        foreach (var essencial in new[] { "Microsoft.WindowsStore", "Microsoft.XboxIdentityProvider", "Microsoft.VCLibs.140.00", "Microsoft.UI.Xaml.2.8",
                                          "Microsoft.SecHealthUI", "Microsoft.Windows.ShellExperienceHost", "MicrosoftWindows.Client.CBS", "Microsoft.DesktopAppInstaller" })
            Assert.Equal(AppGrupo.Protegido, cat.Buscar(essencial)?.Grupo);
        Assert.Equal(AppGrupo.Seguro, cat.Buscar("Microsoft.BingNews")!.Grupo);
        Assert.Equal(AppGrupo.NaoRecomendado, cat.Buscar("Microsoft.GamingApp")!.Grupo);
        Assert.Null(cat.Buscar("Contoso.AppDesconhecido"));
        // nomes e descrições existem nos três idiomas
        foreach (var d in cat.Apps)
            foreach (var l in new[] { "pt-BR", "en", "es" })
            {
                Assert.False(string.IsNullOrWhiteSpace(cat.Nome(d, l)), d.Pacote);
                Assert.False(string.IsNullOrWhiteSpace(cat.Descricao(d, l)), d.Pacote + " " + l);
            }
    }

    [Fact]
    public void CatalogoDeApps_RejeitaCuringaForaDeProtegidoEGrupoInvalido()
    {
        const string ruim = """{"textos":{"x":{"pt-BR":"a","en":"b","es":"c"}},"apps":[{"pacote":"Foo.*","grupo":"seguro","nome":"Foo","desc":"x"},{"pacote":"Bar","grupo":"qualquer","nome":"Bar","desc":"x"}]}""";
        var ex = Assert.Throws<InvalidDataException>(() => AppsCatalogo.Parse(ruim));
        Assert.Contains("curinga", ex.Message);
        Assert.Contains("grupo inválido", ex.Message);
    }

    // ------------------------------------------------------------ serviço de apps
    [Fact]
    public void Apps_Detectar_AgrupaEOcultaDesconhecidos_ProtegidosNaoSaoRemoviveis()
    {
        var (svc, _, _) = NovoServico(App("Microsoft.BingNews"), App("Microsoft.GamingApp"), App("Microsoft.WindowsStore"),
            App("Contoso.Desconhecido"), App("Microsoft.BingWeather", naoRemovivel: true));
        var r = svc.Detectar();
        Assert.Equal(new[] { "Microsoft.BingNews", "Microsoft.BingWeather", "Microsoft.GamingApp" }, r.Apps.Select(a => a.Pacote).ToArray());
        Assert.DoesNotContain(r.Apps, a => a.Pacote == "Contoso.Desconhecido");
        Assert.True(r.Apps.Single(a => a.Pacote == "Microsoft.BingNews").Removivel);
        Assert.False(r.Apps.Single(a => a.Pacote == "Microsoft.BingWeather").Removivel); // NonRemovable do Windows
        Assert.Contains(r.Protegidos, a => a.Pacote == "Microsoft.WindowsStore" && !a.Removivel);
    }

    [Fact]
    public void Apps_Remover_NuncaTocaProtegidoNemDesconhecidoNemNaoRemovivel_ERegistraOQueRemoveu()
    {
        var (svc, fonte, reg) = NovoServico(App("Microsoft.BingNews"), App("Microsoft.WindowsStore"), App("Contoso.Desconhecido"),
            App("Microsoft.People", fw: true), App("Microsoft.GetHelp", assinatura: "System"));
        var r = svc.Remover(new[] { "Microsoft.BingNews", "Microsoft.WindowsStore", "Contoso.Desconhecido", "Microsoft.People", "Microsoft.GetHelp", "Nao.Instalado" });
        Assert.True(r.Ok);
        Assert.Single(r.Removidos);
        Assert.Equal(5, r.Ignorados.Count);
        Assert.Equal(new[] { "Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe" }, fonte.Removidos);
        Assert.Equal(4, fonte.Instalados.Count);
        var registro = svc.Removidos();
        Assert.Single(registro);
        Assert.Equal("Microsoft.BingNews", registro[0].Pacote);
        Assert.True(File.Exists(reg));
    }

    [Fact]
    public void Apps_Previsualizar_NaoRemoveNada()
    {
        var (svc, fonte, reg) = NovoServico(App("Microsoft.BingNews"), App("Microsoft.WindowsStore"));
        var r = svc.Previsualizar(new[] { "Microsoft.BingNews", "Microsoft.WindowsStore" });
        Assert.Single(r.Removidos);
        Assert.Single(r.Ignorados);
        Assert.Empty(fonte.Removidos);
        Assert.False(File.Exists(reg));
    }

    [Fact]
    public void Apps_FalhaDeRemocao_VaiParaErros_ENaoRegistra()
    {
        var (svc, fonte, _) = NovoServico(App("Microsoft.BingNews"));
        fonte.FalharRemocao = true;
        var r = svc.Remover(new[] { "Microsoft.BingNews" });
        Assert.False(r.Ok);
        Assert.Empty(r.Removidos);
        Assert.Empty(svc.Removidos());
    }

    [Fact]
    public void Apps_Reinstalar_UsaOLocalRegistrado_ESoParaAppsRemovidosPeloTosco()
    {
        var (svc, fonte, _) = NovoServico(App("Microsoft.BingNews"));
        Assert.False(svc.Reinstalar("Microsoft.BingNews").Ok); // ainda não foi removido pelo Tosco
        svc.Remover(new[] { "Microsoft.BingNews" });
        Assert.Equal("Microsoft.BingNews_8wekyb3d8bbwe", svc.FamiliaRemovida("Microsoft.BingNews"));
        Assert.True(svc.Reinstalar("Microsoft.BingNews").Ok);
        Assert.Equal(new[] { @"C:\Fake\Microsoft.BingNews" }, fonte.Reinstalados);
        Assert.Empty(svc.Removidos());
        Assert.Null(svc.FamiliaRemovida("Microsoft.BingNews"));
    }

    [Fact]
    public void Apps_ErroAoListar_VaiParaOCampoErro_SemExcecao()
    {
        var svc = new AppsService(new ListaQueFalha(), AppsCatalogo.Parse(AppsJson), Path.Combine(Path.GetTempPath(), "ToscoApps_" + Guid.NewGuid().ToString("N"), "a.json"));
        Assert.NotNull(svc.Detectar().Erro);
        Assert.NotEmpty(svc.Remover(new[] { "Microsoft.BingNews" }).Erros);
    }

    private sealed class ListaQueFalha : IAppxSource
    {
        public IReadOnlyList<AppInstalado> Listar() => throw new InvalidOperationException("sem powershell");
        public AppOperacao Remover(string p) => new(false, "x");
        public AppOperacao Reinstalar(string l) => new(false, "x");
    }

    // ------------------------------------------------------------ PowerShell (runner falso: nenhum processo real)
    private sealed class PsRunner : ICommandRunner
    {
        public List<(string exe, string args)> Chamadas = new();
        public string Saida = "";
        public CommandResult Run(string exe, string args) { Chamadas.Add((exe, args)); return new(0, Saida, ""); }
        public string UltimoScript() => Encoding.Unicode.GetString(Convert.FromBase64String(Chamadas[^1].args.Split(' ')[^1]));
    }

    [Fact]
    public void PowerShell_ListaAceitaArrayEObjetoUnico_ComEncodedCommand()
    {
        var run = new PsRunner { Saida = """[{"n":"A.B","f":"A.B_1_x64__abc","fam":"A.B_abc","l":"C:\\x","nr":false,"fw":false,"s":"Store"},{"n":"C.D","f":"C.D_1_x64__abc","fam":"C.D_abc","l":null,"nr":true,"fw":false,"s":"System"}]""" };
        var lista = new PowerShellAppxSource(run).Listar();
        Assert.Equal(2, lista.Count);
        Assert.True(lista[1].NaoRemovivel);
        Assert.Null(lista[1].Local);
        Assert.StartsWith("-NoProfile -NonInteractive -EncodedCommand ", run.Chamadas[0].args);
        Assert.Contains("Get-AppxPackage", run.UltimoScript());
        Assert.Single(PowerShellAppxSource.ParseLista("""{"n":"X","f":"X_1_x64__a","fam":"X_a","l":null,"nr":false,"fw":false,"s":"Store"}"""));
        Assert.Empty(PowerShellAppxSource.ParseLista("  "));
    }

    [Fact]
    public void PowerShell_Remover_RecusaNomeComCaracteresPerigosos_ESoRemoveParaOUsuarioAtual()
    {
        var run = new PsRunner();
        var fonte = new PowerShellAppxSource(run);
        Assert.False(fonte.Remover("X'; Remove-Item C:\\ -Recurse; '").Ok);
        Assert.False(fonte.Remover("a b").Ok);
        Assert.Empty(run.Chamadas);
        Assert.True(fonte.Remover("Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe").Ok);
        var script = run.UltimoScript();
        Assert.Contains("Remove-AppxPackage -Package 'Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe'", script);
        Assert.DoesNotContain("-AllUsers", script);
    }

    [Fact]
    public void PowerShell_Reinstalar_RecusaCaminhoForaDeWindowsApps()
    {
        var run = new PsRunner();
        var op = new PowerShellAppxSource(run).Reinstalar(@"C:\Users\Alguem\Downloads\app");
        Assert.False(op.Ok);
        Assert.Empty(run.Chamadas);
    }

    // ------------------------------------------------------------ dry-run
    [Fact]
    public void Preview_ListaAMudancaSemEscreverNada_ERevertePeloBackup()
    {
        using var h = new TestHive();
        var cam = h.Path + "\\P";
        var t = h.Tweak("pv", new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = cam, Nome = "V", ValorTipo = "dword", Valor = "1" } },
            new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = cam, Nome = "V", Ausente = true } });
        var eng = h.NewEngine();

        var antes = eng.Preview(t, aplicar: true);
        Assert.Single(antes);
        Assert.True(antes[0].Muda);
        Assert.Equal("1", antes[0].Alvo);
        Assert.False(h.Reg.KeyExists("HKCU", cam)); // nada escrito
        Assert.Empty(eng.Backup.All());              // nem backup

        Assert.True(eng.Apply(t).Ok);
        Assert.False(eng.Preview(t, aplicar: true)[0].Muda); // já está no estado alvo
        var rev = eng.Preview(t, aplicar: false);
        Assert.True(rev[0].Muda);
        Assert.Equal("1", rev[0].Atual);
        Assert.Equal(Loc.T("ausente"), rev[0].Alvo);
        Assert.Equal(TweakState.Ativo, eng.Verify(t).Estado); // preview não reverteu
    }

    [Fact]
    public void Previsualizar_NoServico_RespeitaModoSeguroAntiCheat_ELeSemEscrever()
    {
        using var h = new TestHive();
        var seguro = h.Tweak("ok", new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path, Nome = "A", ValorTipo = "dword", Valor = "1" } },
            new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path, Nome = "A", Ausente = true } });
        var perigoso = Copia(seguro); perigoso.Id = "perigo"; perigoso.AnticheatSafe = false;
        var svc = new ToscoService(new[] { seguro, perigoso }, new HardwareProfile { WindowsBuild = 26100 }, h.Reg, h.Runner, h.NewBackup());
        var json = JsonSerializer.Serialize(svc.Previsualizar(new[] { "ok", "perigo", "inexistente" }, "aplicar", modoSeguro: true));
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        Assert.Equal(1, r.GetProperty("com_mudanca").GetInt32());
        Assert.Equal(2, r.GetProperty("bloqueados").GetInt32());
        Assert.False(h.Reg.KeyExists("HKCU", h.Path));
    }

    // ------------------------------------------------------------ perfil exportável
    [Fact]
    public void Perfil_ExportaEImporta_SeparandoValidosDesconhecidosEIncompativeis()
    {
        using var h = new TestHive();
        var a = h.Tweak("a", new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path, Nome = "A", ValorTipo = "dword", Valor = "1" } },
            new[] { new TweakAction { Tipo = "registry", Hive = "HKCU", Caminho = h.Path, Nome = "A", Ausente = true } });
        var novo = Copia(a); novo.Id = "so_win11"; novo.BuildMinimo = 99999;
        var svc = new ToscoService(new[] { a, novo }, new HardwareProfile { WindowsBuild = 19045 }, h.Reg, h.Runner, h.NewBackup());
        var json = svc.Perfis.Exportar(new[] { "a", "so_win11", "fantasma", "A" }, "Meu perfil", "1.4.0");
        var p = JsonSerializer.Deserialize<PerfilDefinicao>(json)!;
        Assert.Equal(new[] { "a", "so_win11" }, p.Aplicar);
        Assert.True(p.ModoSeguroAntiCheat);
        Assert.Equal("1.4.0", p.ToscoVersao);

        var imp = svc.Perfis.Importar(json.Replace("\"so_win11\"", "\"so_win11\", \"outro_pc_apenas\""));
        Assert.Equal(new[] { "a" }, imp.Validos);
        Assert.Equal(new[] { "outro_pc_apenas" }, imp.Desconhecidos);
        Assert.Equal(new[] { "so_win11" }, imp.Incompativeis);
        Assert.Equal("Meu perfil", imp.Nome);
        Assert.Throws<InvalidDataException>(() => svc.Perfis.Importar("{ nao eh json"));
        Assert.Throws<InvalidDataException>(() => svc.Perfis.Importar("{\"nome\":\"x\"}"));
    }

    // ------------------------------------------------------------ catálogo de privacidade/interface
    [Fact]
    public void Catalogo_NovasCategorias_TemClassificacaoHonesta_AntiCheatSafe_ESemAlegarFps()
    {
        var novos = Catalogo.Where(t => t.Categoria is "privacidade" or "interface").ToList();
        Assert.Equal(35, novos.Count);
        Assert.Contains(novos, t => t.Categoria == "privacidade");
        Assert.Contains(novos, t => t.Categoria == "interface");
        Assert.All(novos, t =>
        {
            Assert.Equal("placebo", t.Classificacao);              // nenhuma promessa de FPS
            Assert.StartsWith("Placebo para desempenho", t.GanhoReal);
            Assert.True(t.AnticheatSafe, t.Id);
            Assert.False(AntiCheatGuard.TouchesSensitive(t), t.Id);
            Assert.Equal("seguro", t.Risco);
            Assert.False(t.RequerReinicio);
            Assert.All(t.Aplicar, a => Assert.Contains(a.Hive, new[] { "HKCU", "HKLM" }));
        });
        // o que exige reiniciar o Explorador/logoff está marcado
        foreach (var id in new[] { "ui_taskbar_align_left", "ui_show_hidden_files", "ui_hide_gallery", "ui_taskbar_end_task", "ui_start_hide_recommendations" })
            Assert.True(novos.Single(t => t.Id == id).RequerLogoff, id);
        // OneDrive: só desativa a inicialização (nunca desinstala nem apaga)
        var one = novos.Single(t => t.Id == "ui_onedrive_startup");
        Assert.All(one.Aplicar, a => Assert.Contains("StartupApproved", a.Caminho));
    }

    [Fact]
    public void Catalogo_NovosAjustes_NaoEntramEmPerfisDeDesempenho_MasPadraoWindowsReverteTodos()
    {
        using var h = new TestHive();
        var svc = new ToscoService(Catalogo, new HardwareProfile { WindowsBuild = 26300 }, h.Reg, h.Runner, h.NewBackup());
        var prontos = svc.Perfis.PerfisProntos();
        foreach (var chave in new[] { ProfileService.CompetitivoMaximo, ProfileService.Equilibrado, ProfileService.SoGanho })
            Assert.DoesNotContain(prontos.Single(p => p.Chave == chave).Aplicar, id => id.StartsWith("priv_") || id.StartsWith("ui_"));
        var padrao = prontos.Single(p => p.Chave == ProfileService.PadraoWindows);
        Assert.Contains("priv_edge_ai", padrao.Reverter);
        Assert.Contains("ui_onedrive_startup", padrao.Reverter);
    }

    [Fact]
    public void Catalogo_NovosAjustes_NaoRepetemAlvosDeRegistroDeAjustesExistentes()
    {
        var novos = Catalogo.Where(t => t.Categoria is "privacidade" or "interface").ToList();
        var antigos = Catalogo.Where(t => t.Categoria is not ("privacidade" or "interface")).SelectMany(t => t.Aplicar).Where(a => a.Tipo == "registry")
            .Select(a => (a.Hive + "|" + a.Caminho + "|" + a.Nome).ToLowerInvariant()).ToHashSet();
        var repetidos = novos.SelectMany(t => t.Aplicar).Select(a => (a.Hive + "|" + a.Caminho + "|" + a.Nome).ToLowerInvariant()).Where(antigos.Contains).ToList();
        Assert.Empty(repetidos);
    }
}
