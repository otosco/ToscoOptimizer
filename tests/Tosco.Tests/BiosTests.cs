using System.Text.Json;
using Tosco.Core;
using Tosco.Core.Bios;

namespace Tosco.Tests;

internal sealed class FakeBiosSource : IBiosSource
{
    public BiosInfo? Bios = new("American Megatrends", "F12", new DateTime(2023, 3, 15));
    public PlacaInfo? Placa = new("ASUSTeK", "PRIME B550");
    public List<ModuloMemoria> Mem = new();
    public string? Boot = "uefi";
    public bool? Sb = true;
    public TpmInfo? Tpm = new(true, true, "2.0");
    public bool? Virt = true;
    public bool? Hv = false;
    public string? Cpu = "AMD Ryzen 5 5600";
    public List<GpuInfoBios> Gpus = new();
    public bool Explode;

    private T Pega<T>(T v) => Explode ? throw new InvalidOperationException("wmi") : v;
    public BiosInfo? LerBios() => Pega(Bios);
    public PlacaInfo? LerPlaca() => Pega(Placa);
    public IReadOnlyList<ModuloMemoria> LerMemoria() => Pega(Mem);
    public string? LerModoBoot() => Pega(Boot);
    public bool? LerSecureBoot() => Pega(Sb);
    public TpmInfo? LerTpm() => Pega(Tpm);
    public bool? LerVirtualizacaoFirmware() => Pega(Virt);
    public bool? LerHypervisorPresente() => Pega(Hv);
    public string? LerCpu() => Pega(Cpu);
    public IReadOnlyList<GpuInfoBios> LerGpus() => Pega(Gpus);
}

[Collection("Loc")]
public class BiosTests
{
    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Tosco.sln"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    private static BiosGuideItem Item(BiosGuideReport r, string id) => r.Itens.Single(i => i.Id == id);

    // ------------------------------------------------------------ XMP
    [Theory]
    [InlineData(26, 3200, 2133, BiosStatus.Desativado)]
    [InlineData(26, 3600, 3600, BiosStatus.Ativo)]
    [InlineData(26, 2666, 2666, BiosStatus.Indeterminado)]   // pode ser só JEDEC
    [InlineData(34, 6000, 6000, BiosStatus.Ativo)]
    [InlineData(34, 6000, 4800, BiosStatus.Desativado)]
    [InlineData(34, 4800, 4800, BiosStatus.Indeterminado)]
    [InlineData(26, 3200, 0, BiosStatus.Indeterminado)]      // Windows antigo sem ConfiguredClockSpeed
    [InlineData(0, 3200, 3200, BiosStatus.Indeterminado)]    // tipo desconhecido
    public void Xmp_Status(int tipo, int speed, int cfg, string esperado)
    {
        var src = new FakeBiosSource { Mem = { new ModuloMemoria(speed, cfg, tipo) } };
        Assert.Equal(esperado, Item(BiosGuide.Analisar(src), "xmp").Status);
    }

    [Fact]
    public void Xmp_SemModulos_Indeterminado()
        => Assert.Equal(BiosStatus.Indeterminado, Item(BiosGuide.Analisar(new FakeBiosSource()), "xmp").Status);

    // ------------------------------------------------------------ ReBAR
    [Theory]
    [InlineData(8192, 8192, BiosStatus.Ativo)]
    [InlineData(8192, 256, BiosStatus.Desativado)]
    [InlineData(16384, 4096, BiosStatus.Indeterminado)]
    public void Rebar_PorBar1(int vram, int bar1, string esperado)
    {
        var src = new FakeBiosSource { Gpus = { new GpuInfoBios("NVIDIA GeForce RTX 3060", vram, bar1) } };
        Assert.Equal(esperado, Item(BiosGuide.Analisar(src), "rebar").Status);
    }

    [Fact]
    public void Rebar_SemNvidiaSmi_DizNaoDetectavel()
    {
        var src = new FakeBiosSource { Gpus = { new GpuInfoBios("AMD Radeon RX 6600", null, null) } };
        var it = Item(BiosGuide.Analisar(src), "rebar");
        Assert.Equal(BiosStatus.Indeterminado, it.Status);
        Assert.Contains("BIOS", it.Resumo);
    }

    [Fact]
    public void ParseNvidiaSmi_LeFbEBar1()
    {
        const string saida = "GPU 00000000:01:00.0\r\n    FB Memory Usage\r\n        Total                             : 8192 MiB\r\n        Reserved                          : 245 MiB\r\n        Used                              : 1000 MiB\r\n    BAR1 Memory Usage\r\n        Total                             : 256 MiB\r\n        Used                              : 5 MiB\r\n";
        Assert.Equal((8192, 256), WmiBiosSource.ParseNvidiaSmi(saida));
        Assert.Null(WmiBiosSource.ParseNvidiaSmi("lixo"));
    }

    // ------------------------------------------------------------ demais itens
    [Fact]
    public void Analisar_TemDezItens_SemSerial_ETextosPreenchidos()
    {
        var r = BiosGuide.Analisar(new FakeBiosSource { Mem = { new ModuloMemoria(3200, 3200, 26) } }, new DateTime(2024, 1, 1));
        Assert.Equal(new[] { "xmp", "rebar", "bios", "placa", "boot", "secureboot", "tpm", "virtualizacao", "cpu", "gpu" }, r.Itens.Select(i => i.Id).ToArray());
        foreach (var i in r.Itens)
        {
            Assert.False(string.IsNullOrWhiteSpace(i.Titulo));
            Assert.False(string.IsNullOrWhiteSpace(i.Resumo));
            Assert.False(string.IsNullOrWhiteSpace(i.Significado));
            Assert.False(string.IsNullOrWhiteSpace(i.Onde));
            Assert.False(string.IsNullOrWhiteSpace(i.Ganho));
            Assert.False(string.IsNullOrWhiteSpace(i.Risco));
        }
        Assert.True(r.SomenteLeitura);
    }

    [Fact]
    public void Bios_Antiga_Sinaliza_ENovaNao()
    {
        var antiga = Item(BiosGuide.Analisar(new FakeBiosSource(), new DateTime(2026, 1, 1)), "bios");
        Assert.Equal(BiosStatus.Indeterminado, antiga.Status);
        var nova = Item(BiosGuide.Analisar(new FakeBiosSource(), new DateTime(2023, 6, 1)), "bios");
        Assert.Equal(BiosStatus.Info, nova.Status);
        Assert.Contains("F12", nova.Valor);
    }

    [Fact]
    public void BootSecureBootTpmVirtualizacao_Mapeiam()
    {
        var legacy = BiosGuide.Analisar(new FakeBiosSource { Boot = "legacy", Sb = false, Tpm = new TpmInfo(false, null, ""), Virt = false });
        Assert.Equal(BiosStatus.Desativado, Item(legacy, "boot").Status);
        Assert.Equal(BiosStatus.Desativado, Item(legacy, "secureboot").Status);
        Assert.Equal(BiosStatus.Desativado, Item(legacy, "tpm").Status);
        Assert.Equal(BiosStatus.Desativado, Item(legacy, "virtualizacao").Status);
        var hv = BiosGuide.Analisar(new FakeBiosSource { Virt = false, Hv = true });
        Assert.Equal(BiosStatus.Ativo, Item(hv, "virtualizacao").Status);
    }

    [Fact]
    public void FonteQueFalha_NaoDerrubaAnalise()
    {
        var r = BiosGuide.Analisar(new FakeBiosSource { Explode = true });
        Assert.Equal(10, r.Itens.Count);
        Assert.Equal(BiosStatus.Indeterminado, Item(r, "xmp").Status);
        Assert.Equal(BiosStatus.Indeterminado, Item(r, "boot").Status);
    }

    [Fact]
    public void ParseCimData_LeDataDoWmi()
    {
        Assert.Equal(new DateTime(2023, 3, 15), WmiBiosSource.ParseCimData("20230315000000.000000+000"));
        Assert.Null(WmiBiosSource.ParseCimData(""));
        Assert.Null(WmiBiosSource.ParseCimData(null));
    }

    [Fact]
    public void Textos_TraduzidosEmEnEEs()
    {
        var antigo = Loc.Lang;
        try
        {
            var src = new FakeBiosSource { Mem = { new ModuloMemoria(3200, 2133, 26) } };
            Loc.Lang = "pt-BR"; var pt = Item(BiosGuide.Analisar(src), "xmp");
            Loc.Lang = "en"; var en = Item(BiosGuide.Analisar(src), "xmp");
            Loc.Lang = "es"; var es = Item(BiosGuide.Analisar(src), "xmp");
            Assert.Contains("DESATIVADO", pt.Resumo);
            Assert.Contains("DISABLED", en.Resumo);
            Assert.Contains("DESACTIVADO", es.Resumo);
            Assert.NotEqual(pt.Onde, en.Onde);
            Assert.NotEqual(pt.Onde, es.Onde);
        }
        finally { Loc.Lang = antigo; }
    }

    [Fact]
    public void Codigo_DoGuia_EhSomenteLeitura()
    {
        var dir = Path.Combine(RepoRoot(), "src", "Tosco.Core", "Bios");
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs"))
        {
            var txt = File.ReadAllText(f);
            foreach (var proibido in new[] { "SetValue(", "CreateSubKey", "InvokeMethod", "scewin", "SCEWIN", "WriteAllBytes", "DeviceIoControl", "SerialNumber", ".Put(" })
                Assert.False(txt.Contains(proibido), $"{Path.GetFileName(f)} contém '{proibido}'");
        }
    }

    // ------------------------------------------------------------ referência de BIOS (dados + PDFs)
    private static readonly string[] Langs = { "pt-BR", "en", "es" };
    private static readonly string[] Cls = { "ganho_comprovado", "marginal", "placebo", "risco" };
    private static readonly string[] Riscos = { "baixo", "medio", "alto" };
    private static readonly string[] Categorias = { "cpu", "memoria", "pcie", "energia", "armazenamento", "usb", "rede", "audio", "seguranca", "virtualizacao", "boot", "overclock", "termico", "igpu", "legado", "diversos" };

    private static JsonElement Dados(string lang) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "docs", "bios", $"bios_items.{lang}.json"))).RootElement;

    [Fact]
    public void Referencia_Itens_EstruturaValida_SemDuplicatas()
    {
        foreach (var l in Langs)
        {
            var d = Dados(l);
            var itens = d.GetProperty("itens").EnumerateArray().ToList();
            Assert.Equal(d.GetProperty("total").GetInt32(), itens.Count);
            Assert.True(itens.Count >= 200, $"{l}: poucos itens ({itens.Count})");
            var ids = new HashSet<string>();
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in itens)
            {
                var id = i.GetProperty("id").GetString()!;
                Assert.True(ids.Add(id), $"{l}: id duplicado {id}");
                Assert.True(nomes.Add(i.GetProperty("nome").GetString()!), $"{l}: nome duplicado {id}");
                Assert.Contains(i.GetProperty("categoria").GetString(), Categorias);
                Assert.Contains(i.GetProperty("classificacao").GetString(), Cls);
                Assert.Contains(i.GetProperty("risco").GetString(), Riscos);
                Assert.True(i.GetProperty("aliases").GetArrayLength() > 0, $"{l}:{id} sem aliases");
                foreach (var campo in new[] { "nome", "faz", "nao_faz", "efeito", "quando", "recomendado", "padrao" })
                    Assert.False(string.IsNullOrWhiteSpace(i.GetProperty(campo).GetString()), $"{l}:{id}: '{campo}' vazio");
                Assert.True(i.GetProperty("anticheat").ValueKind is JsonValueKind.True or JsonValueKind.False);
            }
            var cont = d.GetProperty("contagem");
            Assert.Equal(itens.Count, Cls.Sum(c => cont.GetProperty(c).GetInt32()));
        }
    }

    [Fact]
    public void Referencia_IdsEClassificacao_IguaisNosTresIdiomas()
    {
        string Chave(string l) => string.Join(";", Dados(l).GetProperty("itens").EnumerateArray()
            .Select(i => i.GetProperty("id").GetString() + ":" + i.GetProperty("classificacao").GetString() + ":" + i.GetProperty("risco").GetString()));
        Assert.Equal(Chave("pt-BR"), Chave("en"));
        Assert.Equal(Chave("pt-BR"), Chave("es"));
        Assert.NotEqual(Dados("pt-BR").GetProperty("itens")[0].GetProperty("faz").GetString(), Dados("en").GetProperty("itens")[0].GetProperty("faz").GetString());
    }

    [Fact]
    public void Referencia_Honesta_PoucosGanhosComprovados_MaioriaMarginalOuPlacebo()
    {
        var c = Dados("pt-BR").GetProperty("contagem");
        var total = Dados("pt-BR").GetProperty("total").GetInt32();
        Assert.True(c.GetProperty("ganho_comprovado").GetInt32() * 5 < total);
        Assert.True((c.GetProperty("marginal").GetInt32() + c.GetProperty("placebo").GetInt32()) * 2 > total);
        var ids = Dados("pt-BR").GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("id").GetString()).ToHashSet();
        foreach (var obrigatorio in new[] { "xmp_expo", "rebar", "above4g", "bios_update", "pbo", "curve_optimizer", "secure_boot", "amd_ftpm", "intel_ptt", "csm" })
            Assert.Contains(obrigatorio, ids);
    }

    [Fact]
    public void Referencia_Pdfs_ExistemSaoPdfs_EEstaoEmbutidos()
    {
        var csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tosco.App", "Tosco.App.csproj"));
        foreach (var l in Langs)
        {
            var pdf = Path.Combine(RepoRoot(), "docs", "bios", $"BIOS_Reference.{l}.pdf");
            Assert.True(File.Exists(pdf), pdf);
            var bytes = File.ReadAllBytes(pdf);
            Assert.True(bytes.Length is > 50_000 and < 4_000_000, $"{l}: tamanho {bytes.Length}");
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
            Assert.Contains($"LogicalName=\"bios/BIOS_Reference.{l}.pdf\"", csproj);
            Assert.Contains($"LogicalName=\"wwwroot/bios/bios_items.{l}.json\"", csproj);
        }
    }

    [Fact]
    public void Bridge_ExpoeComandosDoGuia()
    {
        var b = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Tosco.App", "Bridge.cs"));
        Assert.Contains("case \"biosGuia\"", b);
        Assert.Contains("case \"biosAbrirPdf\"", b);
    }
}
