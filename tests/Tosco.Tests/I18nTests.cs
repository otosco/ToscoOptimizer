using System.Text.Json;
using System.Text.RegularExpressions;
using Tosco.Core;
using Tosco.Core.Models;

namespace Tosco.Tests;

[CollectionDefinition("Loc", DisableParallelization = true)]
public sealed class LocCollection { }

/// <summary>Paridade de idiomas (pt-BR, en, es): locales da SPA, tabelas do Core e catálogo de tweaks.</summary>
[Collection("Loc")]
public class I18nTests
{
    private static readonly string[] Outros = { "en", "es" };
    private static readonly Regex PlaceholderSpa = new(@"\{(\w+)\}", RegexOptions.Compiled);
    private static readonly Regex PlaceholderCore = new(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.Compiled);

    private static string BaseDir => AppContext.BaseDirectory;

    private static Dictionary<string, string> Locale(string lang) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(BaseDir, "wwwroot", "i18n", lang + ".json")))!;

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(BaseDir);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Tosco.sln"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    private static HashSet<string> Phs(Regex re, string s) => re.Matches(s).Select(m => m.Groups[1].Value).ToHashSet();

    // ------------------------------------------------------------ SPA
    [Fact]
    public void Locales_Spa_TemMesmasChavesQuePtBr()
    {
        var pt = Locale("pt-BR");
        Assert.NotEmpty(pt);
        foreach (var l in Outros)
        {
            var o = Locale(l);
            var faltando = pt.Keys.Except(o.Keys).ToList();
            var sobrando = o.Keys.Except(pt.Keys).ToList();
            Assert.True(faltando.Count == 0, $"{l}: chaves faltando: {string.Join(", ", faltando)}");
            Assert.True(sobrando.Count == 0, $"{l}: chaves sobrando: {string.Join(", ", sobrando)}");
            Assert.True(o.Values.All(v => !string.IsNullOrWhiteSpace(v)), $"{l}: valor vazio");
        }
    }

    [Fact]
    public void Locales_Spa_PlaceholdersCoincidem()
    {
        var pt = Locale("pt-BR");
        foreach (var l in Outros)
        {
            var o = Locale(l);
            foreach (var (k, v) in pt)
            {
                var esperado = Phs(PlaceholderSpa, v);
                var obtido = Phs(PlaceholderSpa, o[k]);
                Assert.True(esperado.SetEquals(obtido), $"{l}:{k}: placeholders {{{string.Join(",", obtido)}}} != pt-BR {{{string.Join(",", esperado)}}}");
            }
        }
    }

    private static HashSet<string> ChavesUsadasNaSpa(HashSet<string> namespaces)
    {
        var js = File.ReadAllText(Path.Combine(BaseDir, "wwwroot", "app.js"));
        var html = File.ReadAllText(Path.Combine(BaseDir, "wwwroot", "index.html"));
        var usadas = new HashSet<string>();
        // Qualquer literal "ns.chave" cujo primeiro segmento seja um namespace do pt-BR (cobre t("..."), mapas VIEWS/CLASSE etc.).
        foreach (Match m in Regex.Matches(js, "\"([a-z][A-Za-z0-9]*(?:\\.[A-Za-z0-9_]+)+)\""))
            if (namespaces.Contains(m.Groups[1].Value.Split('.')[0])) usadas.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(html, "data-i18n[a-z-]*=\"([^\"]+)\"")) usadas.Add(m.Groups[1].Value);
        return usadas;
    }

    [Fact]
    public void AppJs_ToHtml_TodaChaveUsadaExisteEmPtBr_ESemChavesOrfas()
    {
        var pt = Locale("pt-BR");
        var ns = pt.Keys.Select(k => k.Split('.')[0]).ToHashSet();
        var usadas = ChavesUsadasNaSpa(ns);
        Assert.True(usadas.Count > 100, "poucas chaves detectadas: a varredura do app.js falhou");
        var inexistentes = usadas.Where(k => !pt.ContainsKey(k)).ToList();
        Assert.True(inexistentes.Count == 0, "chaves usadas e inexistentes: " + string.Join(", ", inexistentes));
        var orfas = pt.Keys.Where(k => !usadas.Contains(k)).ToList();
        Assert.True(orfas.Count == 0, "chaves sem uso: " + string.Join(", ", orfas));
    }

    [Fact]
    public void AppJs_ChamadasTComLiteral_UsamChavesValidas()
    {
        var pt = Locale("pt-BR");
        var js = File.ReadAllText(Path.Combine(BaseDir, "wwwroot", "app.js"));
        var ruins = new List<string>();
        foreach (Match m in Regex.Matches(js, @"\bt\(\s*""([^""]+)"""))
            if (!pt.ContainsKey(m.Groups[1].Value)) ruins.Add(m.Groups[1].Value);
        Assert.True(ruins.Count == 0, "t() com chave inexistente: " + string.Join(", ", ruins));
    }

    // ------------------------------------------------------------ Core
    private static List<string> ChavesDoCore()
    {
        var src = Path.Combine(RepoRoot(), "src");
        var chaves = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = f.Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/") || rel.EndsWith("/Loc.cs")) continue;
            var txt = File.ReadAllText(f);
            foreach (Match m in Regex.Matches(txt, "Loc\\.(?:T|K)\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                chaves.Add(JsonSerializer.Deserialize<string>("\"" + m.Groups[1].Value + "\"")!);
        }
        return chaves.ToList();
    }

    [Fact]
    public void Core_TabelasEnEs_CobremExatamenteAsChavesDoCodigo()
    {
        var chaves = ChavesDoCore();
        Assert.True(chaves.Count > 100, "poucas chaves detectadas no Core");
        foreach (var l in Outros)
        {
            var tab = Loc.Tabela(l);
            var faltando = chaves.Where(k => !tab.ContainsKey(k)).ToList();
            var sobrando = tab.Keys.Where(k => !chaves.Contains(k)).ToList();
            Assert.True(faltando.Count == 0, $"core.{l}: faltando: {string.Join(" || ", faltando)}");
            Assert.True(sobrando.Count == 0, $"core.{l}: sobrando: {string.Join(" || ", sobrando)}");
            foreach (var k in chaves)
            {
                Assert.False(string.IsNullOrWhiteSpace(tab[k]), $"core.{l}: vazio: {k}");
                Assert.True(Phs(PlaceholderCore, k).SetEquals(Phs(PlaceholderCore, tab[k])), $"core.{l}: placeholders diferentes: {k}");
            }
        }
    }

    [Fact]
    public void Loc_TraduzFormataEFazFallbackParaPtBr()
    {
        var antigo = Loc.Lang;
        try
        {
            Loc.Lang = "pt-BR";
            Assert.Equal("Aplicado: X", Loc.T("Aplicado: {0}", "X"));
            Loc.Lang = "en";
            Assert.Equal("Applied: X", Loc.T("Aplicado: {0}", "X"));
            Loc.Lang = "es";
            Assert.Equal("Aplicado: X", Loc.T("Aplicado: {0}", "X"));
            Loc.Lang = "en";
            Assert.Equal("texto sem tradução 7", Loc.T("texto sem tradução {0}", 7)); // fallback: devolve o pt-BR
            Assert.Equal("en", Loc.Normalizar("fr-FR"));
            Assert.Equal("es", Loc.Normalizar("es-MX"));
            Assert.Equal("pt-BR", Loc.Normalizar("pt-PT"));
            Assert.Equal("pt-BR", Loc.Normalizar(""));
        }
        finally { Loc.Lang = antigo; }
    }

    // ------------------------------------------------------------ catálogo
    private static readonly string[] CamposTexto = { "titulo", "justificativa_classificacao", "impacto_badge", "o_que_faz", "o_que_nao_faz", "ganho_real", "quando_usar" };

    [Fact]
    public void Catalogo_TodoTweakTemTraducaoCompletaEnEs()
    {
        var catalogo = TweakCatalog.Parse(File.ReadAllText(Path.Combine(BaseDir, "Data", "tweaks.json")));
        foreach (var l in Outros)
        {
            var arq = CatalogI18n.Parse(File.ReadAllText(Path.Combine(BaseDir, "Data", "i18n", $"tweaks.{l}.json")));
            var ids = catalogo.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.True(ids.SetEquals(arq.Tweaks.Keys), $"{l}: ids divergem do catálogo: " +
                string.Join(", ", ids.Except(arq.Tweaks.Keys).Concat(arq.Tweaks.Keys.Except(ids))));
            foreach (var t in catalogo)
            {
                var x = arq.Tweaks[t.Id];
                var j = JsonSerializer.SerializeToElement(x);
                foreach (var c in CamposTexto)
                    Assert.True(j.TryGetProperty(c, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()), $"{l}:{t.Id}: campo '{c}' ausente");
                Assert.NotNull(x.Metricas);
                foreach (var (nome, valor) in new[] { ("fps_medio", x.Metricas!.FpsMedio), ("fps_1_low", x.Metricas.Fps1Low), ("input_lag", x.Metricas.InputLag), ("rede_ping", x.Metricas.RedePing), ("ram_cpu", x.Metricas.RamCpu) })
                    Assert.True(!string.IsNullOrWhiteSpace(valor), $"{l}:{t.Id}: metricas.{nome} ausente");
                // Honestidade preservada: onde o texto original declara "Placebo para desempenho", a traducao tambem diz placebo.
                if (t.GanhoReal.StartsWith("Placebo para desempenho", StringComparison.Ordinal))
                    Assert.Contains("placebo", x.GanhoReal, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Catalogo_Localizar_TrocaSoTextos_EMantemOMotor()
    {
        var json = File.ReadAllText(Path.Combine(BaseDir, "Data", "tweaks.json"));
        var catalogo = TweakCatalog.Parse(json);
        CatalogI18n.Registrar("en", File.ReadAllText(Path.Combine(BaseDir, "Data", "i18n", "tweaks.en.json")));
        CatalogI18n.Registrar("es", File.ReadAllText(Path.Combine(BaseDir, "Data", "i18n", "tweaks.es.json")));
        var antigo = Loc.Lang;
        try
        {
            var t = catalogo.First(x => x.Id == "gpu_disable_mpo");
            Loc.Lang = "pt-BR";
            Assert.Same(t, CatalogI18n.Localizar(t));
            Loc.Lang = "en";
            var en = CatalogI18n.Localizar(t);
            Assert.Equal("Disable MPO (Multi-Plane Overlay)", en.Titulo);
            Assert.Same(t.Aplicar, en.Aplicar);
            Assert.Same(t.Reverter, en.Reverter);
            Assert.Equal(t.Id, en.Id);
            Assert.Equal(t.Risco, en.Risco);
            Assert.Equal(t.Classificacao, en.Classificacao);
            Assert.Equal(t.RequerReinicio, en.RequerReinicio);
            Loc.Lang = "es";
            Assert.StartsWith("Desactivar MPO", CatalogI18n.Localizar(t).Titulo);
            // Tweak personalizado (sem tradução): fallback para pt-BR.
            var custom = new TweakDefinition { Id = "custom_x", Titulo = "Extraído: x", Metricas = new TweakMetricas() };
            Assert.Same(custom, CatalogI18n.Localizar(custom));
        }
        finally { Loc.Lang = antigo; }
    }

    [Fact]
    public void Catalogo_PerfisECategorias_TextosEmLocale()
    {
        // Perfis vêm do Core (Loc.T) e categorias/views da SPA: ambos precisam existir nos 3 idiomas.
        foreach (var k in new[] { "Competitivo Máximo", "Equilibrado (Anti-Cheat Safe)", "Padrão Windows (Reverter Tudo)",
                                  "Arquivos temporários do usuário (%TEMP%)", "NVIDIA ComputeCache (CUDA/OpenCL)" })
            foreach (var l in Outros)
                Assert.True(Loc.Tabela(l).ContainsKey(k), $"{l}: falta '{k}'");
        foreach (var l in new[] { "pt-BR", "en", "es" })
        {
            var d = Locale(l);
            foreach (var cat in new[] { "dashboard", "cpu", "gpu", "network", "input", "debloat", "kernel", "booster", "diag", "extrator", "bios" })
                Assert.True(d.ContainsKey($"view.{cat}.title") && d.ContainsKey($"view.{cat}.desc"), $"{l}: view.{cat}");
        }
    }
}
