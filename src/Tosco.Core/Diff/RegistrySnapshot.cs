using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Core.Diff;

public enum DiffKind { Adicionado, Removido, Alterado }

public sealed record RegistryChange(DiffKind Tipo, string Local, string Nome, string? Antes, string? Depois);

public sealed record SnapshotRoot(string Hive, string Caminho);

/// <summary>Snapshot de valores de Registro em raízes escolhidas (recursivo) e diff entre dois snapshots.</summary>
public sealed class RegistrySnapshot
{
    public DateTime CapturadoEm { get; init; } = DateTime.UtcNow;
    public Dictionary<string, string> Valores { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Chaves que não puderam ser lidas (permissão negada / protegidas pelo sistema) e foram puladas.</summary>
    public int IgnoradasPorPermissao { get; private set; }

    private const string Sep = "\u0001";

    public static RegistrySnapshot Capture(RegistryAccessor reg, IEnumerable<SnapshotRoot> roots, int profundidadeMax = 6,
                                           Func<string, bool>? ignorarCaminho = null)
    {
        var snap = new RegistrySnapshot();
        foreach (var r in roots.Distinct()) snap.Walk(reg, r.Hive.ToUpperInvariant(), r.Caminho, profundidadeMax, ignorarCaminho);
        return snap;
    }

    /// <summary>Raízes (chave pai dos valores) referenciadas pelo catálogo: o que o Tosco pode alterar.</summary>
    public static List<SnapshotRoot> RootsFromCatalog(IEnumerable<TweakDefinition> tweaks, ActionExecutor exec)
    {
        return tweaks.SelectMany(t => t.Aplicar.Concat(t.Reverter).Concat(t.Verificar))
            .SelectMany(exec.Expand)
            .Where(a => a.Tipo == "registry")
            .Select(a => new SnapshotRoot(a.Hive!, a.Caminho!))
            .Distinct().ToList();
    }

    private static bool SemAcesso(Exception ex) => ex is System.Security.SecurityException or UnauthorizedAccessException or IOException;

    /// <summary>Percorre a chave (somente leitura). Qualquer falha de acesso pula a chave/valor sem abortar a captura.</summary>
    private void Walk(RegistryAccessor reg, string hive, string path, int depth, Func<string, bool>? ignorar = null)
    {
        if (ignorar != null && ignorar(path)) return;
        bool pulou = false;
        IReadOnlyList<string> nomes = Array.Empty<string>();
        try { nomes = reg.ValueNames(hive, path); }
        catch (Exception ex) when (SemAcesso(ex)) { pulou = true; }
        foreach (var name in nomes)
        {
            try
            {
                var v = reg.Read(hive, path, name);
                if (v is null) continue;
                Valores[$"{hive}\\{path}{Sep}{name}"] = $"{v.Kind}:{v.Data}";
            }
            catch (Exception ex) when (SemAcesso(ex)) { pulou = true; }
        }
        if (pulou) IgnoradasPorPermissao++;
        if (depth <= 0) return;
        IReadOnlyList<string> subs;
        try { subs = reg.SubKeyNames(hive, path); }
        catch (Exception ex) when (SemAcesso(ex)) { if (!pulou) IgnoradasPorPermissao++; return; }
        foreach (var sub in subs)
            Walk(reg, hive, path + "\\" + sub, depth - 1, ignorar);
    }

    public static List<RegistryChange> Diff(RegistrySnapshot antes, RegistrySnapshot depois)
    {
        var changes = new List<RegistryChange>();
        foreach (var (k, vOld) in antes.Valores)
        {
            var (local, nome) = Split(k);
            if (!depois.Valores.TryGetValue(k, out var vNew)) changes.Add(new(DiffKind.Removido, local, nome, vOld, null));
            else if (!string.Equals(vOld, vNew, StringComparison.Ordinal)) changes.Add(new(DiffKind.Alterado, local, nome, vOld, vNew));
        }
        foreach (var (k, vNew) in depois.Valores)
            if (!antes.Valores.ContainsKey(k))
            {
                var (local, nome) = Split(k);
                changes.Add(new(DiffKind.Adicionado, local, nome, null, vNew));
            }
        return changes.OrderBy(c => c.Local, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Nome, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static (string, string) Split(string key)
    {
        var i = key.IndexOf(Sep, StringComparison.Ordinal);
        return (key[..i], key[(i + 1)..]);
    }
}
