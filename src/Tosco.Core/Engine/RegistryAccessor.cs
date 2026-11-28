using System.Globalization;
using Microsoft.Win32;

namespace Tosco.Core.Engine;

/// <summary>Valor lido/gravado de forma uniforme: Kind (dword, qword, string, expand_string, multi_string, binary) + Data serializado.</summary>
public sealed record ActionValue(string Kind, string Data)
{
    public static bool Equal(ActionValue? atual, string kind, string data)
    {
        if (atual is null) return false;
        if (kind is "dword" or "qword")
        {
            return TryNum(atual.Data, out var a) && TryNum(data, out var b) && a == b;
        }
        if (kind == "binary") return string.Equals(atual.Data.Replace("-", ""), data.Replace("-", ""), StringComparison.OrdinalIgnoreCase);
        return string.Equals(atual.Data, data, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryNum(string s, out decimal v)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (ulong.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u)) { v = u; return true; }
            v = 0; return false;
        }
        return decimal.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
    }
}

/// <summary>Acesso ao Registro (64-bit view). Permite hives reais; testes usam HKCU\Software\ToscoOptimizerTest.</summary>
public class RegistryAccessor
{
    public const string NaoExistia = "__NOT_EXISTED__";

    private static RegistryKey Base(string hive) => hive.ToUpperInvariant() switch
    {
        "HKLM" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        "HKCU" => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
        _ => throw new ArgumentException(Loc.T("Hive não suportada: {0}", hive))
    };

    /// <summary>Nome especial "(default)" referencia o valor padrao (sem nome) da chave.</summary>
    private static string N(string name) => name == "(default)" ? "" : name;

    private static void PruneEmpty(RegistryKey root, string path, int levels)
    {
        for (int i = 0; i < levels; i++)
        {
            bool empty;
            using (var k = root.OpenSubKey(path, false))
                empty = k is not null && k.SubKeyCount == 0 && k.ValueCount == 0;
            if (!empty) break;
            root.DeleteSubKey(path, false);
            var idx = path.LastIndexOf('\\');
            if (idx < 0) break;
            path = path[..idx];
        }
    }

    public virtual ActionValue? Read(string hive, string path, string name)
    {
        name = N(name);
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, false);
        if (key is null) return null;
        var v = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v is null) return null;
        var kind = key.GetValueKind(name);
        return kind switch
        {
            RegistryValueKind.DWord => new ActionValue("dword", unchecked((uint)(int)v).ToString(CultureInfo.InvariantCulture)),
            RegistryValueKind.QWord => new ActionValue("qword", unchecked((ulong)(long)v).ToString(CultureInfo.InvariantCulture)),
            RegistryValueKind.ExpandString => new ActionValue("expand_string", (string)v),
            RegistryValueKind.MultiString => new ActionValue("multi_string", string.Join("\n", (string[])v)),
            RegistryValueKind.Binary => new ActionValue("binary", Convert.ToHexString((byte[])v)),
            _ => new ActionValue("string", Convert.ToString(v, CultureInfo.InvariantCulture) ?? "")
        };
    }

    public virtual void Write(string hive, string path, string name, string kind, string data)
    {
        name = N(name);
        using var root = Base(hive);
        using var key = root.CreateSubKey(path, true) ?? throw new IOException(Loc.T("Não foi possível abrir/criar {0}\\{1}", hive, path));
        switch (kind)
        {
            case "dword":
                key.SetValue(name, unchecked((int)ParseU(data)), RegistryValueKind.DWord); break;
            case "qword":
                key.SetValue(name, unchecked((long)ParseU(data)), RegistryValueKind.QWord); break;
            case "expand_string":
                key.SetValue(name, data, RegistryValueKind.ExpandString); break;
            case "multi_string":
                key.SetValue(name, data.Split('\n'), RegistryValueKind.MultiString); break;
            case "binary":
                key.SetValue(name, Convert.FromHexString(data.Replace("-", "")), RegistryValueKind.Binary); break;
            default:
                key.SetValue(name, data, RegistryValueKind.String); break;
        }
    }

    public virtual bool DeleteValue(string hive, string path, string name)
    {
        bool isDefault = name == "(default)";
        name = N(name);
        using var root = Base(hive);
        using (var key = root.OpenSubKey(path, true))
        {
            if (key is null || key.GetValue(name, null) is null) return false;
            key.DeleteValue(name, false);
        }
        if (isDefault) PruneEmpty(root, path, 2); // remove chaves vazias criadas so para o valor padrao
        return true;
    }

    public virtual bool KeyExists(string hive, string path)
    {
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, false);
        return key is not null;
    }

    public virtual IReadOnlyList<string> SubKeyNames(string hive, string path)
    {
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, false);
        return key?.GetSubKeyNames() ?? Array.Empty<string>();
    }

    public virtual IReadOnlyList<string> ValueNames(string hive, string path)
    {
        using var root = Base(hive);
        using var key = root.OpenSubKey(path, false);
        return key?.GetValueNames() ?? Array.Empty<string>();
    }

    private static ulong ParseU(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return ulong.Parse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return unchecked((ulong)l);
        return ulong.Parse(s, CultureInfo.InvariantCulture);
    }
}
