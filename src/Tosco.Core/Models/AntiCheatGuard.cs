namespace Tosco.Core.Models;

/// <summary>
/// Detecta ajustes que mexem em componentes que anti-cheats de kernel (Vanguard, FACEIT, EAC)
/// exigem intactos: HVCI, VBS, TPM/Secure Boot, DEP, CFG e testsigning.
/// </summary>
public static class AntiCheatGuard
{
    // Marcadores longos: busca por substring. Curtos: só como segmento inteiro (evita falso positivo).
    private static readonly string[] Longos =
    {
        "hypervisorenforcedcodeintegrity", "deviceguard", "virtualizationbasedsecurity", "credentialguard",
        "hypervisorlaunchtype", "testsigning", "nointegritychecks", "loadoptions", "mitigationoptions",
        "controlflowguard", "secureboot", "hvci", "kernel-shadow-stacks", "featuresettingsoverride"
    };
    private static readonly string[] Curtos = { "nx", "cfg", "tpm", "vbs", "dep" };

    public static bool TouchesSensitive(TweakDefinition t)
        => t.Aplicar.Concat(t.Reverter).Concat(t.Verificar).Any(IsSensitive);

    public static bool IsSensitive(TweakAction a)
    {
        var alvo = a.Tipo switch
        {
            "registry" => ((a.Caminho ?? "") + "\\" + (a.Nome ?? "")).ToLowerInvariant(),
            "bcdedit" => (a.Configuracao ?? "").ToLowerInvariant(),
            _ => ""
        };
        if (alvo.Length == 0) return false;
        if (Longos.Any(alvo.Contains)) return true;
        var segmentos = alvo.Split('\\', '/', ' ', '.');
        return Curtos.Any(c => segmentos.Contains(c));
    }
}
