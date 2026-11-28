using System.Text.Json;
using System.Text.Json.Serialization;
using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Core.Backup;

public sealed class BackupEntry
{
    [JsonPropertyName("chave")] public string Chave { get; set; } = "";
    [JsonPropertyName("descricao")] public string Descricao { get; set; } = "";
    [JsonPropertyName("acao")] public TweakAction Acao { get; set; } = new();
    /// <summary>Valor original serializado, ou "__NOT_EXISTED__".</summary>
    [JsonPropertyName("valor_original")] public string ValorOriginal { get; set; } = RegistryAccessor.NaoExistia;
    [JsonPropertyName("valor_tipo")] public string ValorTipo { get; set; } = "string";
    [JsonPropertyName("capturado_em")] public DateTime CapturadoEm { get; set; }
    [JsonPropertyName("tweaks")] public List<string> Tweaks { get; set; } = new();

    [JsonIgnore] public bool NaoExistia => ValorOriginal == RegistryAccessor.NaoExistia;
}

public sealed class BackupFile
{
    [JsonPropertyName("versao")] public int Versao { get; set; } = 1;
    [JsonPropertyName("entradas")] public Dictionary<string, BackupEntry> Entradas { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Persistência do factory_backup.json. Cada chave é capturada UMA vez (primeira alteração) e nunca sobrescrita.
/// Gravação atômica: arquivo temporário + File.Replace/Move, nunca deixando JSON parcial.
/// </summary>
public sealed class BackupStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly object _lock = new();
    private BackupFile _data = new();

    public string FilePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "backups", "factory_backup.json");

    public BackupStore(string? path = null)
    {
        FilePath = path ?? DefaultPath;
        Load();
    }

    private void Load()
    {
        lock (_lock)
        {
            if (!File.Exists(FilePath)) { _data = new BackupFile(); return; }
            try
            {
                var text = File.ReadAllText(FilePath);
                var file = JsonSerializer.Deserialize<BackupFile>(text, Json);
                _data = file ?? new BackupFile();
                _data.Entradas = new Dictionary<string, BackupEntry>(_data.Entradas, StringComparer.OrdinalIgnoreCase);
            }
            catch (JsonException ex)
            {
                // Nunca sobrescrever silenciosamente um backup corrompido: preserva o arquivo e interrompe.
                throw new InvalidDataException(Loc.T("factory_backup.json corrompido ({0}): {1}. Arquivo preservado para análise.", FilePath, ex.Message), ex);
            }
        }
    }

    public IReadOnlyList<BackupEntry> All()
    {
        lock (_lock) return _data.Entradas.Values.OrderBy(e => e.CapturadoEm).ToList();
    }

    public int Count { get { lock (_lock) return _data.Entradas.Count; } }

    public BackupEntry? Get(string key)
    {
        lock (_lock) return _data.Entradas.TryGetValue(key, out var e) ? e : null;
    }

    /// <summary>Adiciona entradas ainda inexistentes (as existentes preservam o valor de fábrica) e grava atomicamente.</summary>
    public int CaptureIfAbsent(IEnumerable<BackupEntry> entries)
    {
        lock (_lock)
        {
            int added = 0;
            foreach (var e in entries)
            {
                if (_data.Entradas.TryGetValue(e.Chave, out var existing))
                {
                    foreach (var id in e.Tweaks.Where(id => !existing.Tweaks.Contains(id))) existing.Tweaks.Add(id);
                    continue;
                }
                _data.Entradas[e.Chave] = e;
                added++;
            }
            Save();
            return added;
        }
    }

    public void Clear()
    {
        lock (_lock) { _data = new BackupFile(); Save(); }
    }

    private void Save()
    {
        var dir = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        var tmp = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(_data, Json);
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var sw = new StreamWriter(fs, new System.Text.UTF8Encoding(false)))
        {
            sw.Write(json);
            sw.Flush();
            fs.Flush(true); // força flush em disco antes do replace
        }
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
        else File.Move(tmp, FilePath);
    }
}
