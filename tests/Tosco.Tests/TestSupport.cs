using System.Globalization;
using Microsoft.Win32;
using Tosco.Core.Backup;
using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Tests;

/// <summary>Runner falso em memória para bcdedit e powercfg.</summary>
public sealed class FakeRunner : ICommandRunner
{
    public Dictionary<string, string> Bcd = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, uint> Power = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Calls = new();
    public bool FailBcdSet;

    public CommandResult Run(string exe, string args)
    {
        Calls.Add(exe + " " + args);
        if (exe == "bcdedit")
        {
            if (args.StartsWith("/enum"))
                return new(0, "Windows Boot Loader\r\n-------------------\r\nidentifier              {current}\r\n" +
                    string.Concat(Bcd.Select(kv => $"{kv.Key,-24}{kv.Value}\r\n")), "");
            if (args.StartsWith("/set "))
            {
                if (FailBcdSet) return new(1, "", "acesso negado");
                var p = args[5..].Split(' ', 2);
                Bcd[p[0]] = p[1];
                return new(0, "", "");
            }
            if (args.StartsWith("/deletevalue "))
            {
                var ok = Bcd.Remove(args[13..].Trim());
                return new(ok ? 0 : 1, "", "");
            }
        }
        if (exe == "powercfg")
        {
            if (args.StartsWith("/query"))
            {
                var p = args.Split(' ');
                var key = p[^2] + "|" + p[^1];
                if (!Power.TryGetValue(key, out var v)) return new(1, "", "não existe");
                // saída localizada: AC e DC no fim (idioma-independente)
                return new(0, $"GUID de Configuração: {p[^1]}\r\n  Índice de Configuração de CA Atual: 0x{v:x8}\r\n  Índice de Configuração de CC Atual: 0x{v:x8}\r\n", "");
            }
            if (args.StartsWith("/setacvalueindex"))
            {
                var p = args.Split(' ');
                Power[p[^3] + "|" + p[^2]] = uint.Parse(p[^1], CultureInfo.InvariantCulture);
                return new(0, "", "");
            }
            if (args.StartsWith("/setactive")) return new(0, "", "");
            if (args.StartsWith("/getactivescheme")) return new(0, "GUID do Esquema de Energia: 381b4222-f694-41f0-9685-ff5bb260df2e  (Equilibrado)", "");
        }
        return new(1, "", "comando não suportado no fake");
    }
}

/// <summary>Hive de testes isolado em HKCU\Software\ToscoOptimizerTest_{guid}; removido no Dispose.</summary>
public sealed class TestHive : IDisposable
{
    // Cada instância usa uma chave de topo própria (sem pai compartilhado): testes paralelos não competem
    // por criação/remoção de uma chave-raiz comum (causa da falha intermitente anterior).
    public const string Prefix = @"Software\ToscoOptimizerTest_";
    public string Path { get; } = Prefix + Guid.NewGuid().ToString("N");
    public string Dir { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ToscoTests_" + Guid.NewGuid().ToString("N"));
    public RegistryAccessor Reg { get; } = new();
    public FakeRunner Runner { get; } = new();

    public TestHive() => Directory.CreateDirectory(Dir);

    public string BackupPath => System.IO.Path.Combine(Dir, "backups", "factory_backup.json");
    public BackupStore NewBackup() => new(BackupPath);
    public TweakEngine NewEngine(BackupStore? b = null) => new(Reg, Runner, b ?? NewBackup());

    public TweakAction Reg_(string nome, string tipo, object? valor, bool ausente = false, string? sub = null) => new()
    {
        Tipo = "registry", Hive = "HKCU", Caminho = sub is null ? Path : Path + "\\" + sub, Nome = nome,
        ValorTipo = tipo, Valor = valor is null ? null : Convert.ToString(valor, CultureInfo.InvariantCulture), Ausente = ausente
    };

    public TweakDefinition Tweak(string id, IEnumerable<TweakAction> aplicar, IEnumerable<TweakAction>? reverter = null,
                                 IEnumerable<TweakAction>? verificar = null, bool anticheat = true) => new()
    {
        Id = id, Categoria = "teste", Titulo = id, Risco = "seguro", AnticheatSafe = anticheat, Hardware = new() { "all" },
        Classificacao = "marginal", JustificativaClassificacao = "Tweak sintético de teste (sem ganho real).",
        ImpactoBadge = "x", OQueFaz = "faz", OQueNaoFaz = "nao faz", GanhoReal = "ganho", QuandoUsar = "quando",
        Metricas = new() { FpsMedio = "a", Fps1Low = "b", InputLag = "c", RedePing = "d" },
        Aplicar = aplicar.ToList(),
        Reverter = (reverter ?? new[] { Reg_("dummy", "dword", 0) }).ToList(),
        Verificar = (verificar ?? Array.Empty<TweakAction>()).ToList()
    };

    public void Dispose()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(Path, false); } catch { }
        try { Directory.Delete(Dir, true); } catch { }
    }
}
