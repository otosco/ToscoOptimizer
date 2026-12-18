using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tosco.Tests;

/// <summary>v1.4.1: identidade (slogan nas 3 línguas), tela Sobre e consistência de versão entre projeto, manifesto e READMEs.</summary>
[Collection("Loc")]
public class Fase9Tests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Tosco.sln"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    private static Dictionary<string, string> Locale(string lang) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "wwwroot", "i18n", lang + ".json")))!;

    [Fact]
    public void Slogan_ExisteNasTresLinguas_ComNomeEMedicao()
    {
        foreach (var l in new[] { "pt-BR", "en", "es" })
        {
            var d = Locale(l);
            Assert.Contains("Tosco", d["brand.slogan"]);
            Assert.True(d["brand.slogan"].Length > 40, l);
            Assert.False(string.IsNullOrWhiteSpace(d["brand.tagline"]));
        }
        Assert.Contains("medição", Locale("pt-BR")["brand.slogan"]);
        Assert.Contains("measurement", Locale("en")["brand.slogan"]);
        Assert.Contains("medición", Locale("es")["brand.slogan"]);
    }

    [Fact]
    public void NomeDeExibicao_EAssembly_SaoOToscoOptmZDebloatW11()
    {
        foreach (var l in new[] { "pt-BR", "en", "es" })
            Assert.Contains("Tosco OptmZDebloatW11", Locale(l)["app.title"]);
        Assert.Contains("<AssemblyName>ToscoOptmZDebloatW11</AssemblyName>", File.ReadAllText(Path.Combine(Root(), "src", "Tosco.App", "Tosco.App.csproj")));
    }

    [Fact]
    public void TelaSobre_TemTodasAsChavesNasTresLinguas()
    {
        var esperadas = new[] { "view.sobre.title", "view.sobre.desc", "about.version", "about.purpose.title", "about.uses.title", "about.local.text",
            "about.insp.title", "about.insp.win11debloat", "about.insp.winutil", "about.insp.atlas", "about.license.text", "about.btn.github", "about.risk.text" };
        foreach (var l in new[] { "pt-BR", "en", "es" })
        {
            var d = Locale(l);
            foreach (var k in esperadas) Assert.True(d.ContainsKey(k) && !string.IsNullOrWhiteSpace(d[k]), $"{l}:{k}");
            Assert.Contains("{v}", d["about.version"]);
        }
    }

    [Fact]
    public void Icone_EhIcoValidoComTamanhosEsperados()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Root(), "src", "Tosco.App", "Assets", "tosco.ico"));
        Assert.Equal(0, BitConverter.ToUInt16(bytes, 0));
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));
        var n = BitConverter.ToUInt16(bytes, 4);
        var tamanhos = Enumerable.Range(0, n).Select(i => bytes[6 + 16 * i] == 0 ? 256 : (int)bytes[6 + 16 * i]).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { 16, 24, 32, 48, 64, 128, 256 }, tamanhos);
        Assert.True(File.Exists(Path.Combine(Root(), "docs", "assets", "logo.svg")));
        Assert.True(File.Exists(Path.Combine(Root(), "docs", "assets", "logo.png")));
    }

    [Fact]
    public void Versao_ConsistenteEntreProjetoManifestoEReadmes()
    {
        var root = Root();
        var csproj = File.ReadAllText(Path.Combine(root, "src", "Tosco.App", "Tosco.App.csproj"));
        var ver = Regex.Match(csproj, "<Version>([\\d.]+)</Version>").Groups[1].Value;
        Assert.NotEmpty(ver);
        Assert.Contains($"<Version>{ver}</Version>", File.ReadAllText(Path.Combine(root, "src", "Tosco.Core", "Tosco.Core.csproj")));
        Assert.Contains($"version=\"{ver}.0\"", File.ReadAllText(Path.Combine(root, "src", "Tosco.App", "app.manifest")));
        foreach (var r in new[] { "README.md", "README.en.md", "README.es.md" })
        {
            var txt = File.ReadAllText(Path.Combine(root, r));
            Assert.Contains($"v{ver}", txt);
            Assert.Contains("docs/assets/logo.png", txt);
            Assert.Contains("Tosco —", txt);
        }
    }
}
