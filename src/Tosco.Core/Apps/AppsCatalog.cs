using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tosco.Core.Apps;

/// <summary>
/// Grupos de segurança de remoção. "protegido" nunca é removível pelo Tosco (loja, runtimes, shell, identidade Xbox, segurança).
/// </summary>
public static class AppGrupo
{
    public const string Seguro = "seguro";
    public const string Opcional = "opcional";
    public const string NaoRecomendado = "nao_recomendado";
    public const string Protegido = "protegido";
    public static readonly string[] Validos = { Seguro, Opcional, NaoRecomendado, Protegido };
}

/// <summary>Texto por idioma (pt-BR obrigatório, en e es).</summary>
public sealed class TextoLocalizado : Dictionary<string, string>
{
    public TextoLocalizado() : base(StringComparer.OrdinalIgnoreCase) { }

    public string Obter(string lang)
    {
        lang = Loc.Normalizar(lang);
        if (TryGetValue(lang, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
        return TryGetValue(Loc.PtBr, out var pt) ? pt : "";
    }
}

public sealed class AppDefinicao
{
    /// <summary>Nome do pacote Appx (ex.: Microsoft.BingNews). Sufixo "*" casa por prefixo.</summary>
    [JsonPropertyName("pacote")] public string Pacote { get; set; } = "";
    [JsonPropertyName("grupo")] public string Grupo { get; set; } = "";
    /// <summary>Nome exibido: texto único (marca) ou objeto por idioma.</summary>
    [JsonPropertyName("nome")] public JsonElement Nome { get; set; }
    /// <summary>Chave em "textos" com a descrição por idioma.</summary>
    [JsonPropertyName("desc")] public string Desc { get; set; } = "";

    public bool Casa(string nomePacote) =>
        Pacote.EndsWith('*')
            ? nomePacote.StartsWith(Pacote[..^1], StringComparison.OrdinalIgnoreCase)
            : nomePacote.Equals(Pacote, StringComparison.OrdinalIgnoreCase);
}

public sealed class AppsCatalogoArquivo
{
    [JsonPropertyName("textos")] public Dictionary<string, TextoLocalizado> Textos { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonPropertyName("apps")] public List<AppDefinicao> Apps { get; set; } = new();
}

/// <summary>Catálogo declarativo de aplicativos conhecidos (Data/apps.json). Só o que está aqui pode aparecer como removível.</summary>
public sealed class AppsCatalogo
{
    private static readonly JsonSerializerOptions Json = new() { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private readonly AppsCatalogoArquivo _arq;

    public IReadOnlyList<AppDefinicao> Apps => _arq.Apps;

    private AppsCatalogo(AppsCatalogoArquivo arq) => _arq = arq;

    public static AppsCatalogo Parse(string json)
    {
        var arq = JsonSerializer.Deserialize<AppsCatalogoArquivo>(json, Json) ?? new AppsCatalogoArquivo();
        var erros = Validar(arq);
        if (erros.Count > 0) throw new InvalidDataException("apps.json inválido:\n- " + string.Join("\n- ", erros));
        return new AppsCatalogo(arq);
    }

    public static List<string> Validar(AppsCatalogoArquivo arq)
    {
        var erros = new List<string>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in arq.Apps)
        {
            if (string.IsNullOrWhiteSpace(a.Pacote)) { erros.Add("app sem 'pacote'"); continue; }
            if (!vistos.Add(a.Pacote)) erros.Add($"{a.Pacote}: duplicado");
            if (!AppGrupo.Validos.Contains(a.Grupo)) erros.Add($"{a.Pacote}: grupo inválido '{a.Grupo}'");
            if (a.Nome.ValueKind == JsonValueKind.Undefined || a.Nome.ValueKind == JsonValueKind.Null) erros.Add($"{a.Pacote}: 'nome' ausente");
            else if (a.Nome.ValueKind == JsonValueKind.Object)
                foreach (var l in new[] { "pt-BR", "en", "es" })
                    if (!a.Nome.TryGetProperty(l, out var v) || string.IsNullOrWhiteSpace(v.GetString())) erros.Add($"{a.Pacote}: nome sem '{l}'");
            if (!arq.Textos.TryGetValue(a.Desc ?? "", out var tx)) erros.Add($"{a.Pacote}: 'desc' desconhecida '{a.Desc}'");
            else foreach (var l in new[] { "pt-BR", "en", "es" })
                if (!tx.TryGetValue(l, out var s) || string.IsNullOrWhiteSpace(s)) erros.Add($"{a.Pacote}: texto '{a.Desc}' sem '{l}'");
            // Curingas só fazem sentido para protegidos (famílias de runtimes/shell); nunca para algo removível.
            if (a.Pacote.EndsWith('*') && a.Grupo != AppGrupo.Protegido) erros.Add($"{a.Pacote}: curinga só é permitido no grupo protegido");
        }
        return erros;
    }

    /// <summary>Definição que casa com o nome do pacote; protegido sempre vence.</summary>
    public AppDefinicao? Buscar(string nomePacote)
    {
        AppDefinicao? achado = null;
        foreach (var d in _arq.Apps)
        {
            if (!d.Casa(nomePacote)) continue;
            if (d.Grupo == AppGrupo.Protegido) return d;
            achado ??= d;
        }
        return achado;
    }

    public string Nome(AppDefinicao d, string lang)
    {
        if (d.Nome.ValueKind == JsonValueKind.String) return d.Nome.GetString() ?? d.Pacote;
        if (d.Nome.ValueKind != JsonValueKind.Object) return d.Pacote;
        lang = Loc.Normalizar(lang);
        if (d.Nome.TryGetProperty(lang, out var v) && v.GetString() is { Length: > 0 } s) return s;
        return d.Nome.TryGetProperty("pt-BR", out var pt) ? pt.GetString() ?? d.Pacote : d.Pacote;
    }

    public string Descricao(AppDefinicao d, string lang) =>
        _arq.Textos.TryGetValue(d.Desc, out var t) ? t.Obter(lang) : "";
}
