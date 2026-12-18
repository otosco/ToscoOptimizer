using System.Text.RegularExpressions;

namespace Tosco.Core.Report;

/// <summary>
/// Remove de qualquer texto do relatório o que identifica a pessoa ou a máquina: caminhos (C:\..., \\servidor\...), nome de usuário,
/// nome do computador e a pasta do perfil. É aplicado a TODO texto exportado, inclusive nomes de processos e de itens de inicialização.
/// </summary>
public static class Anonimizador
{
    private static readonly Regex CaminhoWindows = new(@"[A-Za-z]:\\[^\s""'<>|*?]*", RegexOptions.Compiled);
    private static readonly Regex CaminhoUnc = new(@"\\\\[^\s""'<>|*?\\]+(?:\\[^\s""'<>|*?]*)*", RegexOptions.Compiled);

    /// <summary>Pares (valor sensível, substituto): usuário, máquina e pasta do perfil do ambiente atual.</summary>
    public static IReadOnlyList<(string Valor, string Substituto)> SegredosDoAmbiente()
    {
        var l = new List<(string, string)>();
        // "Tosco" é o nome do produto: se coincidir com o usuário do Windows, trocá-lo estragaria os textos sem proteger nada
        // (o caminho do perfil já é removido por inteiro).
        void Add(string? v, string sub) { if (!string.IsNullOrWhiteSpace(v) && v.Trim().Length >= 3 && !v.Trim().Equals("Tosco", StringComparison.OrdinalIgnoreCase)) l.Add((v.Trim(), sub)); }
        try { Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "[perfil]"); } catch { /* sem perfil */ }
        try { Add(Environment.UserName, "[usuario]"); } catch { /* ignora */ }
        try { Add(Environment.MachineName, "[pc]"); } catch { /* ignora */ }
        try { Add(Environment.UserDomainName, "[dominio]"); } catch { /* ignora */ }
        return l;
    }

    public static string Limpar(string? texto, IEnumerable<(string Valor, string Substituto)>? segredos = null)
    {
        if (string.IsNullOrEmpty(texto)) return "";
        var s = CaminhoUnc.Replace(texto, "[caminho]");
        s = CaminhoWindows.Replace(s, "[caminho]");
        foreach (var (valor, sub) in (segredos ?? SegredosDoAmbiente()).OrderByDescending(x => x.Valor.Length))
        {
            if (valor.Length < 3) continue;
            s = Regex.Replace(s, Regex.Escape(valor), sub, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return s;
    }
}
