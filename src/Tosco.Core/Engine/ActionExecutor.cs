using System.Globalization;
using System.Text.RegularExpressions;
using Tosco.Core.Models;

namespace Tosco.Core.Engine;

/// <summary>
/// Traduz ações declarativas em operações concretas (registry / bcdedit / powercfg) e executa leitura,
/// escrita e remoção. "service" vira o valor Start do serviço no Registro; "nic_property" vira uma
/// ação de Registro por adaptador de rede físico que possua a propriedade.
/// </summary>
public sealed class ActionExecutor
{
    public const string NicClassPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
    private static readonly string[] AdaptadoresVirtuais =
        { "virtual", "vpn", "tap-", "tap ", "wan miniport", "loopback", "bluetooth", "hyper-v", "vmware", "vbox", "tunnel", "wintun", "wireguard" };

    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;

    public ActionExecutor(RegistryAccessor reg, ICommandRunner runner)
    {
        _reg = reg;
        _runner = runner;
    }

    public const string TcpInterfacesPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
    public const string EnumPath = @"SYSTEM\CurrentControlSet\Enum";

    /// <summary>Adaptadores de rede fisicos (subchave da classe + NetCfgInstanceId), ignorando virtuais/VPN.</summary>
    private List<(string classPath, string guid)> PhysicalNics()
    {
        var list = new List<(string, string)>();
        foreach (var sub in _reg.SubKeyNames("HKLM", NicClassPath))
        {
            if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
            var path = NicClassPath + "\\" + sub;
            var guid = _reg.Read("HKLM", path, "NetCfgInstanceId")?.Data;
            if (string.IsNullOrWhiteSpace(guid)) continue;
            var desc = (_reg.Read("HKLM", path, "DriverDesc")?.Data ?? "").ToLowerInvariant();
            if (AdaptadoresVirtuais.Any(desc.Contains)) continue;
            list.Add((path, guid));
        }
        return list;
    }

    /// <summary>
    /// device_property: palavra_chave = "BARRAMENTO:Classe" (ex.: "PCI:Display", "USB:*"); caminho = subcaminho relativo
    /// dentro da chave de cada dispositivo (ex.: "Device Parameters\Interrupt Management\MessageSignaledInterruptProperties").
    /// </summary>
    private List<TweakAction> ExpandDeviceProperty(TweakAction a)
    {
        var result = new List<TweakAction>();
        var parts = (a.PalavraChave ?? "").Split(':', 2);
        var bus = parts[0];
        var classe = parts.Length > 1 ? parts[1] : "*";
        foreach (var dev in _reg.SubKeyNames("HKLM", EnumPath + "\\" + bus))
        {
            foreach (var inst in _reg.SubKeyNames("HKLM", EnumPath + "\\" + bus + "\\" + dev))
            {
                var basePath = EnumPath + "\\" + bus + "\\" + dev + "\\" + inst;
                if (classe != "*")
                {
                    var c = _reg.Read("HKLM", basePath, "Class")?.Data;
                    if (!string.Equals(c, classe, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (!_reg.KeyExists("HKLM", basePath + "\\Device Parameters")) continue;
                result.Add(new TweakAction
                {
                    Tipo = "registry", Hive = "HKLM", Caminho = basePath + "\\" + a.Caminho, Nome = a.Nome,
                    ValorTipo = a.ValorTipo ?? "dword", Valor = a.Valor, Ausente = a.Ausente
                });
            }
        }
        return result;
    }

    private static string TaskEnabledState(string xml)
        => Regex.IsMatch(xml, @"<Enabled>\s*false\s*</Enabled>", RegexOptions.IgnoreCase) ? "disabled" : "enabled";

    // ---------- Expansão ----------
    public List<TweakAction> Expand(TweakAction a)
    {
        switch (a.Tipo)
        {
            case "registry":
            case "bcdedit":
            case "powercfg":
                return new List<TweakAction> { a };

            case "service":
            {
                var path = @"SYSTEM\CurrentControlSet\Services\" + a.Nome;
                if (!_reg.KeyExists("HKLM", path)) return new List<TweakAction>(); // serviço inexistente neste Windows
                return new List<TweakAction>
                {
                    new()
                    {
                        Tipo = "registry", Hive = "HKLM", Caminho = path, Nome = "Start", ValorTipo = "dword",
                        Valor = a.Inicio switch { "auto" => "2", "manual" => "3", "disabled" => "4", _ => "3" },
                        Ausente = a.Ausente
                    }
                };
            }

            case "tcp_interface":
            {
                var result = new List<TweakAction>();
                foreach (var (_, guid) in PhysicalNics())
                {
                    var path = TcpInterfacesPath + "\\" + guid;
                    if (!_reg.KeyExists("HKLM", path)) continue;
                    result.Add(new TweakAction
                    {
                        Tipo = "registry", Hive = "HKLM", Caminho = path, Nome = a.Nome, ValorTipo = a.ValorTipo ?? "dword",
                        Valor = a.Valor, Ausente = a.Ausente
                    });
                }
                return result;
            }

            case "device_property":
                return ExpandDeviceProperty(a);

            case "schtask":
            {
                if (!_runner.Run("schtasks", $"/Query /TN \"{a.Nome}\"").Ok) return new List<TweakAction>(); // tarefa inexistente
                return new List<TweakAction> { a };
            }

            case "nic_property":
            {
                var result = new List<TweakAction>();
                foreach (var sub in _reg.SubKeyNames("HKLM", NicClassPath))
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                    var path = NicClassPath + "\\" + sub;
                    var names = _reg.ValueNames("HKLM", path);
                    if (!names.Contains("NetCfgInstanceId", StringComparer.OrdinalIgnoreCase)) continue;
                    if (!names.Contains(a.PalavraChave!, StringComparer.OrdinalIgnoreCase)) continue;
                    var desc = (_reg.Read("HKLM", path, "DriverDesc")?.Data ?? "").ToLowerInvariant();
                    if (AdaptadoresVirtuais.Any(desc.Contains)) continue;
                    result.Add(new TweakAction
                    {
                        Tipo = "registry", Hive = "HKLM", Caminho = path, Nome = a.PalavraChave, ValorTipo = a.ValorTipo ?? "string",
                        Valor = a.Valor, Ausente = a.Ausente
                    });
                }
                return result;
            }
            default:
                throw new NotSupportedException(Loc.T("Tipo de ação não suportado: {0}", a.Tipo));
        }
    }

    // ---------- Chave de backup ----------
    public static string Key(TweakAction c) => c.Tipo switch
    {
        "registry" => $"registry|{c.Hive!.ToUpperInvariant()}|{c.Caminho}|{c.Nome}".ToLowerInvariant(),
        "bcdedit" => $"bcdedit|{c.Configuracao}".ToLowerInvariant(),
        "powercfg" => $"powercfg|{c.Subgrupo}|{c.Configuracao}".ToLowerInvariant(),
        "schtask" => $"schtask|{c.Nome}".ToLowerInvariant(),
        _ => throw new NotSupportedException(c.Tipo)
    };

    public static string Describe(TweakAction c) => c.Tipo switch
    {
        "registry" => $"{c.Hive}\\{c.Caminho} :: {c.Nome}",
        "bcdedit" => $"bcdedit {c.Configuracao}",
        "powercfg" => $"powercfg {c.Subgrupo}/{c.Configuracao} (AC)",
        "schtask" => Loc.T("tarefa agendada {0}", c.Nome),
        _ => c.Tipo
    };

    /// <summary>Tipo e dado alvo de uma ação concreta (para escrita/comparação).</summary>
    public static (string kind, string data) Target(TweakAction c) => c.Tipo switch
    {
        "registry" => (c.ValorTipo ?? "string", c.Valor ?? ""),
        "bcdedit" => ("string", c.Valor ?? ""),
        "powercfg" => ("dword", c.Valor ?? "0"),
        "schtask" => ("string", c.Valor ?? "disabled"),
        _ => throw new NotSupportedException(c.Tipo)
    };

    // ---------- Leitura ----------
    public ActionValue? Read(TweakAction c)
    {
        switch (c.Tipo)
        {
            case "registry":
                return _reg.Read(c.Hive!, c.Caminho!, c.Nome!);

            case "bcdedit":
            {
                var r = _runner.Run("bcdedit", "/enum {current}");
                if (!r.Ok) return null;
                foreach (var line in r.StdOut.Split('\n'))
                {
                    var l = line.Trim();
                    var idx = l.IndexOfAny(new[] { ' ', '\t' });
                    if (idx <= 0) continue;
                    if (!l[..idx].Equals(c.Configuracao, StringComparison.OrdinalIgnoreCase)) continue;
                    return new ActionValue("string", l[idx..].Trim());
                }
                return null;
            }

            case "powercfg":
            {
                var r = _runner.Run("powercfg", $"/query SCHEME_CURRENT {c.Subgrupo} {c.Configuracao}");
                if (!r.Ok) return null;
                // Independente de idioma: as duas últimas linhas hex são "AC atual" e "DC atual".
                var hex = Regex.Matches(r.StdOut, @"0x[0-9A-Fa-f]{1,8}");
                if (hex.Count < 2) return null;
                var ac = hex[^2].Value;
                return new ActionValue("dword", Convert.ToUInt32(ac[2..], 16).ToString(CultureInfo.InvariantCulture));
            }
            case "schtask":
            {
                var r = _runner.Run("schtasks", $"/Query /TN \"{c.Nome}\" /XML");
                if (!r.Ok) return null;
                return new ActionValue("string", TaskEnabledState(r.StdOut));
            }
            default:
                throw new NotSupportedException(c.Tipo);
        }
    }

    // ---------- Escrita ----------
    public void Write(TweakAction c, string kind, string data)
    {
        switch (c.Tipo)
        {
            case "registry":
                _reg.Write(c.Hive!, c.Caminho!, c.Nome!, kind, data);
                break;
            case "bcdedit":
                Check(_runner.Run("bcdedit", $"/set {c.Configuracao} {data}"), "bcdedit /set " + c.Configuracao);
                break;
            case "powercfg":
                Check(_runner.Run("powercfg", $"/setacvalueindex SCHEME_CURRENT {c.Subgrupo} {c.Configuracao} {data}"), "powercfg /setacvalueindex");
                Check(_runner.Run("powercfg", "/setactive SCHEME_CURRENT"), "powercfg /setactive");
                break;
            case "schtask":
                Check(_runner.Run("schtasks", $"/Change /TN \"{c.Nome}\" /{(data.Equals("disabled", StringComparison.OrdinalIgnoreCase) ? "DISABLE" : "ENABLE")}"),
                      "schtasks /Change " + c.Nome);
                break;
            default:
                throw new NotSupportedException(c.Tipo);
        }
    }

    /// <summary>Remove o valor (restaurar estado "não existia"). powercfg não permite remover: ignorado.</summary>
    public void Delete(TweakAction c)
    {
        switch (c.Tipo)
        {
            case "registry":
                _reg.DeleteValue(c.Hive!, c.Caminho!, c.Nome!);
                break;
            case "bcdedit":
                // falha aqui é aceitável quando o valor já não existe
                _runner.Run("bcdedit", $"/deletevalue {c.Configuracao}");
                break;
            case "powercfg":
            case "schtask":
                break; // nao ha "remover": o estado original e reaplicado via Write
            default:
                throw new NotSupportedException(c.Tipo);
        }
    }

    private static void Check(CommandResult r, string what)
    {
        if (!r.Ok) throw new InvalidOperationException(Loc.T("{0} falhou (código {1}): {2}", what, r.ExitCode, (r.StdErr + r.StdOut).Trim()));
    }
}
