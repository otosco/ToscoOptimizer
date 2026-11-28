using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Core.Engine;

/// <summary>Filtro por hardware, versão do Windows e Modo Seguro Anti-Cheat.</summary>
public static class TweakFilter
{
    /// <summary>
    /// Regras de hardware: "all" casa sempre; senão ao menos uma tag do tweak deve estar no perfil.
    /// Tags iniciadas com "!" excluem (ex.: "!notebook").
    /// </summary>
    public static bool MatchesHardware(TweakDefinition t, HardwareProfile profile)
    {
        var tags = new HashSet<string>(profile.BuildTags(), StringComparer.OrdinalIgnoreCase);
        var exclusoes = t.Hardware.Where(h => h.StartsWith('!')).Select(h => h[1..]).ToList();
        if (exclusoes.Any(tags.Contains)) return false;
        var inclusoes = t.Hardware.Where(h => !h.StartsWith('!')).ToList();
        if (inclusoes.Count == 0 || inclusoes.Any(h => h.Equals("all", StringComparison.OrdinalIgnoreCase))) return MatchesBuild(t, profile);
        return inclusoes.Any(tags.Contains) && MatchesBuild(t, profile);
    }

    private static bool MatchesBuild(TweakDefinition t, HardwareProfile profile)
        => t.BuildMinimo is not int min || profile.WindowsBuild == 0 || profile.WindowsBuild >= min;

    /// <summary>
    /// Em Modo Seguro Anti-Cheat, tweaks com anticheat_safe=false (ou que tocam HVCI/VBS/TPM/DEP/CFG/testsigning)
    /// são bloqueados e ocultados.
    /// </summary>
    public static bool IsAllowedInAntiCheatMode(TweakDefinition t, bool modoSeguroAntiCheat)
        => !modoSeguroAntiCheat || (t.AnticheatSafe == true && !AntiCheatGuard.TouchesSensitive(t));

    public static List<TweakDefinition> Filter(IEnumerable<TweakDefinition> tweaks, HardwareProfile profile, bool modoSeguroAntiCheat)
        => tweaks.Where(t => MatchesHardware(t, profile) && IsAllowedInAntiCheatMode(t, modoSeguroAntiCheat)).ToList();
}
