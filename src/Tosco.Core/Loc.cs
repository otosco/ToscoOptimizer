using System.Globalization;
using System.Text.Json;

namespace Tosco.Core;

/// <summary>
/// Localização das mensagens do Core que chegam à UI/CLI. A chave é o próprio texto em pt-BR (fonte da verdade);
/// as tabelas en/es ficam em recursos embutidos (i18n/core.en.json, i18n/core.es.json). Sem tradução, devolve pt-BR.
/// Placeholders usam {0}, {1}... (string.Format) com a cultura do idioma ativo.
/// </summary>
public static class Loc
{
    public const string PtBr = "pt-BR";
    private static volatile string _lang = PtBr;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tabelas = new();

    /// <summary>Idioma ativo: "pt-BR" (padrão), "en" ou "es".</summary>
    public static string Lang { get => _lang; set => _lang = Normalizar(value); }

    /// <summary>pt* -> pt-BR, es* -> es, vazio -> pt-BR, demais -> en.</summary>
    public static string Normalizar(string? idioma)
    {
        if (string.IsNullOrWhiteSpace(idioma)) return PtBr;
        var l = idioma.Trim();
        if (l.StartsWith("pt", StringComparison.OrdinalIgnoreCase)) return PtBr;
        if (l.StartsWith("es", StringComparison.OrdinalIgnoreCase)) return "es";
        return "en";
    }

    /// <summary>Idioma do Windows (UI) mapeado para um dos três suportados.</summary>
    public static string Detectar() => Normalizar(CultureInfo.CurrentUICulture.Name);

    public static CultureInfo Cultura => Lang switch { "es" => new CultureInfo("es-ES"), "en" => new CultureInfo("en-US"), _ => new CultureInfo("pt-BR") };

    /// <summary>Traduz o texto pt-BR (chave) para o idioma ativo e aplica string.Format com os argumentos.</summary>
    public static string T(string pt, params object?[] args)
    {
        var tpl = Traduzir(pt, Lang);
        return args.Length == 0 ? tpl : string.Format(Cultura, tpl, args);
    }

    /// <summary>Marca um literal pt-BR como chave traduzível (identidade); a tradução ocorre depois, na leitura, com <see cref="T"/>.</summary>
    public static string K(string pt) => pt;

    /// <summary>Traduz um texto pt-BR sem formatar (útil para textos já prontos em pt-BR).</summary>
    public static string Traduzir(string pt, string lang)
    {
        if (lang == PtBr) return pt;
        return Tabela(lang).TryGetValue(pt, out var v) && !string.IsNullOrEmpty(v) ? v : pt;
    }

    /// <summary>Executa com o idioma temporariamente fixado em pt-BR (lógica que compara textos de diagnóstico).</summary>
    public static TResult EmPt<TResult>(Func<TResult> f)
    {
        var antigo = _lang;
        _lang = PtBr;
        try { return f(); } finally { _lang = antigo; }
    }

    /// <summary>Tabela pt-BR -> idioma (vazia para pt-BR). Exposta para os testes de paridade.</summary>
    public static IReadOnlyDictionary<string, string> Tabela(string lang)
    {
        lang = Normalizar(lang);
        if (lang == PtBr) return new Dictionary<string, string>();
        lock (Gate)
        {
            if (Tabelas.TryGetValue(lang, out var t)) return t;
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            using var s = typeof(Loc).Assembly.GetManifestResourceStream($"i18n/core.{lang}.json");
            if (s != null)
            {
                var lido = JsonSerializer.Deserialize<Dictionary<string, string>>(s);
                if (lido != null) foreach (var kv in lido) d[kv.Key] = kv.Value;
            }
            Tabelas[lang] = d;
            return d;
        }
    }
}
