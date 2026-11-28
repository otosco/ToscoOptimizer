using System.Text.RegularExpressions;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.Core.Engine;

/// <summary>Anti-cheats de kernel conhecidos, detectados pela existência do serviço/driver no Registro.</summary>
public static class AntiCheatDetector
{
    private static readonly (string servico, string nome)[] Conhecidos =
    {
        ("vgc", "Vanguard (VALORANT)"), ("vgk", "Vanguard (VALORANT)"),
        ("FACEIT", "FACEIT"),
        ("EasyAntiCheat", "Easy Anti-Cheat"), ("EasyAntiCheat_EOS", "Easy Anti-Cheat"),
        ("BEService", "BattlEye"), ("BEDaisy", "BattlEye")
    };

    /// <summary>Nomes (sem repetição) dos anti-cheats cujo serviço existe neste Windows. Somente leitura.</summary>
    public static List<string> Detectar(Func<string, bool> servicoExiste)
    {
        var achados = new List<string>();
        foreach (var (servico, nome) in Conhecidos)
        {
            bool existe;
            try { existe = servicoExiste(servico); } catch { existe = false; }
            if (existe && !achados.Contains(nome)) achados.Add(nome);
        }
        return achados;
    }

    public static List<string> Detectar(RegistryAccessor reg)
        => Detectar(s => reg.KeyExists("HKLM", @"SYSTEM\CurrentControlSet\Services\" + s));
}

/// <summary>
/// Pré-checagem antes de aplicar: devolve avisos em português que a interface mostra na confirmação.
/// Só informa; nunca bloqueia (o bloqueio do Modo Seguro Anti-Cheat continua no <see cref="TweakFilter"/>).
/// </summary>
public static class PreChecks
{
    private static readonly Regex NomeDeEnergia = new(
        @"power|suspend|pnpcapabilities|eee|green|hiberboot|coalescing|park|idle|aspm",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True se o ajuste aumenta consumo de energia/calor (útil para avisar quem usa notebook na bateria).</summary>
    public static bool AfetaEnergia(TweakDefinition t)
        => t.Aplicar.Any(a => a.Tipo == "powercfg"
            || (a.Tipo == "nvapi_drs" && Nvidia.NvDrsSettings.TentaParseId(a.Nome, out var nvId) && Nvidia.NvDrsSettings.AfetaEnergia(nvId))
            || NomeDeEnergia.IsMatch(a.Nome ?? "") || NomeDeEnergia.IsMatch(a.PalavraChave ?? "") || NomeDeEnergia.IsMatch(a.Configuracao ?? ""));

    public static List<string> Avisos(TweakDefinition t, HardwareProfile hw, IReadOnlyList<string> antiCheatsDetectados)
    {
        var avisos = new List<string>();

        bool sensivel = t.AnticheatSafe != true || AntiCheatGuard.TouchesSensitive(t);
        if (antiCheatsDetectados.Count > 0 && sensivel)
            avisos.Add(Loc.T("Anti-cheat detectado neste PC ({0}). Este ajuste não é marcado como seguro para anti-cheats de kernel: ", string.Join(", ", antiCheatsDetectados)) +
                       Loc.T("o jogo pode se recusar a iniciar até você reverter o ajuste."));

        if (hw.Notebook && AfetaEnergia(t))
            avisos.Add(Loc.T("Notebook detectado. Este ajuste tende a aumentar consumo de energia, calor ou ruído de ventoinha; na bateria a autonomia cai."));

        if (t.Classificacao == ClassificacaoGanho.RiscoSeguranca)
            avisos.Add(Loc.T("Este ajuste reduz uma proteção de segurança do Windows em troca de um ganho que pode ser pequeno. Aplique só se entende o risco."));

        return avisos;
    }
}
