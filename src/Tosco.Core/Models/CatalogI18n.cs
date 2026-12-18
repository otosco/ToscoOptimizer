using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tosco.Core.Models;

/// <summary>Campos de texto de um tweak traduzíveis (o motor - ações, ids, valores - nunca muda).</summary>
public sealed class TweakTexto
{
    [JsonPropertyName("titulo")] public string? Titulo { get; set; }
    [JsonPropertyName("justificativa_classificacao")] public string? JustificativaClassificacao { get; set; }
    [JsonPropertyName("impacto_badge")] public string? ImpactoBadge { get; set; }
    [JsonPropertyName("o_que_faz")] public string? OQueFaz { get; set; }
    [JsonPropertyName("o_que_nao_faz")] public string? OQueNaoFaz { get; set; }
    [JsonPropertyName("ganho_real")] public string? GanhoReal { get; set; }
    [JsonPropertyName("quando_usar")] public string? QuandoUsar { get; set; }
    [JsonPropertyName("metricas")] public TweakMetricas? Metricas { get; set; }
}

public sealed class TweakTraducaoArquivo
{
    [JsonPropertyName("tweaks")] public Dictionary<string, TweakTexto> Tweaks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Sobreposição de textos do catálogo por idioma. tweaks.json permanece em pt-BR; Data/i18n/tweaks.{en,es}.json
/// trazem os textos por id e são mesclados em tempo de execução, com fallback campo a campo para pt-BR.
/// </summary>
public static class CatalogI18n
{
    private static readonly Dictionary<string, Dictionary<string, TweakTexto>> Overlays = new();
    private static readonly object Gate = new();

    public static void Registrar(string idioma, string json)
    {
        var arq = Parse(json);
        lock (Gate) Overlays[Loc.Normalizar(idioma)] = arq.Tweaks;
    }

    public static TweakTraducaoArquivo Parse(string json) =>
        JsonSerializer.Deserialize<TweakTraducaoArquivo>(json) ?? new TweakTraducaoArquivo();

    private static string Pick(string? novo, string orig) => string.IsNullOrWhiteSpace(novo) ? orig : novo;

    /// <summary>Cópia do tweak com os textos no idioma ativo (ou o próprio tweak em pt-BR / sem tradução).</summary>
    public static TweakDefinition Localizar(TweakDefinition t)
    {
        if (Loc.Lang == Loc.PtBr) return t;
        Dictionary<string, TweakTexto>? ov;
        lock (Gate) Overlays.TryGetValue(Loc.Lang, out ov);
        if (ov is null || !ov.TryGetValue(t.Id, out var x)) return t;
        var m = x.Metricas;
        return new TweakDefinition
        {
            Id = t.Id, Categoria = t.Categoria, Risco = t.Risco, AnticheatSafe = t.AnticheatSafe, Classificacao = t.Classificacao,
            Hardware = t.Hardware, BuildMinimo = t.BuildMinimo, RequerReinicio = t.RequerReinicio, RequerLogoff = t.RequerLogoff,
            Verificar = t.Verificar, Aplicar = t.Aplicar, Reverter = t.Reverter, Personalizado = t.Personalizado,
            Titulo = Pick(x.Titulo, t.Titulo),
            JustificativaClassificacao = Pick(x.JustificativaClassificacao, t.JustificativaClassificacao),
            ImpactoBadge = Pick(x.ImpactoBadge, t.ImpactoBadge),
            OQueFaz = Pick(x.OQueFaz, t.OQueFaz), OQueNaoFaz = Pick(x.OQueNaoFaz, t.OQueNaoFaz),
            GanhoReal = Pick(x.GanhoReal, t.GanhoReal), QuandoUsar = Pick(x.QuandoUsar, t.QuandoUsar),
            Metricas = new TweakMetricas
            {
                FpsMedio = Pick(m?.FpsMedio, t.Metricas.FpsMedio), Fps1Low = Pick(m?.Fps1Low, t.Metricas.Fps1Low),
                InputLag = Pick(m?.InputLag, t.Metricas.InputLag), RedePing = Pick(m?.RedePing, t.Metricas.RedePing),
                RamCpu = Pick(m?.RamCpu, t.Metricas.RamCpu)
            }
        };
    }

    public static string Titulo(TweakDefinition t) => Localizar(t).Titulo;
}
