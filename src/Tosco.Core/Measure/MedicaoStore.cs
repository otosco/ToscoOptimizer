using System.Text;
using System.Text.Json;

namespace Tosco.Core.Measure;

/// <summary>Arquivo JSON local (%APPDATA%\ToscoOptimizer\medicoes.json) com as medições salvas. Só números e dados genéricos do ambiente.</summary>
public sealed class MedicaoStore
{
    public const int MaximoEntradas = 100;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly object _lock = new();
    public string FilePath { get; }

    public MedicaoStore(string? caminho = null)
    {
        FilePath = caminho ?? PathPadrao;
    }

    public static string PathPadrao => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "medicoes.json");

    /// <summary>Medições da mais recente para a mais antiga. Arquivo ausente ou corrompido vira lista vazia (o corrompido é preservado como .bak).</summary>
    public List<Medicao> Listar()
    {
        lock (_lock) return Ler().OrderByDescending(m => m.DataUtc).ToList();
    }

    public Medicao? Obter(string id)
    {
        lock (_lock) return Ler().FirstOrDefault(m => m.Id == id);
    }

    public void Adicionar(Medicao m)
    {
        lock (_lock)
        {
            var lista = Ler();
            lista.RemoveAll(x => x.Id == m.Id);
            lista.Add(m);
            if (lista.Count > MaximoEntradas)
                lista = lista.OrderByDescending(x => x.DataUtc).Take(MaximoEntradas).ToList();
            Gravar(lista);
        }
    }

    public bool Remover(string id)
    {
        lock (_lock)
        {
            var lista = Ler();
            int n = lista.RemoveAll(x => x.Id == id);
            if (n > 0) Gravar(lista);
            return n > 0;
        }
    }

    private List<Medicao> Ler()
    {
        if (!File.Exists(FilePath)) return new List<Medicao>();
        try
        {
            var lista = JsonSerializer.Deserialize<List<Medicao>>(File.ReadAllText(FilePath, Encoding.UTF8), Json);
            return lista ?? new List<Medicao>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Copy(FilePath, FilePath + ".bak", true); } catch { /* sem backup: segue com a lista vazia */ }
            return new List<Medicao>();
        }
    }

    private void Gravar(List<Medicao> lista)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(lista, Json), new UTF8Encoding(false));
        File.Move(tmp, FilePath, true);
    }
}

/// <summary>Executa o teste, monta a <see cref="Medicao"/> (rótulo, data, ambiente genérico) e a salva.</summary>
public sealed class MedicaoService
{
    private readonly IBenchEnv _env;
    private readonly Func<DateTime> _agora;
    private readonly Func<int?>? _tweaksAtivos;
    public MedicaoStore Store { get; }

    public MedicaoService(MedicaoStore store, IBenchEnv? env = null, Func<DateTime>? agora = null, Func<int?>? tweaksAtivos = null)
    {
        Store = store;
        _env = env ?? new RealBenchEnv();
        _agora = agora ?? (() => DateTime.UtcNow);
        _tweaksAtivos = tweaksAtivos;
    }

    /// <summary>Texto livre curto sem caracteres de controle ("antes"/"depois" ficam como códigos).</summary>
    public static string NormalizarRotulo(string? rotulo)
    {
        var s = new string((rotulo ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (s.Length > 40) s = s[..40].TrimEnd();
        if (s.Length == 0) s = "teste";
        return s;
    }

    public Medicao Medir(string? rotulo, BenchOptions? opt = null, bool salvar = true, Action<string>? progresso = null)
    {
        var r = LatencyBench.Executar(_env, opt, progresso);
        int? ativos = null;
        try { ativos = _tweaksAtivos?.Invoke(); } catch { /* contagem é opcional */ }
        var m = new Medicao
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Rotulo = NormalizarRotulo(rotulo),
            DataUtc = _agora(),
            Versao = typeof(MedicaoService).Assembly.GetName().Version?.ToString(3) ?? "",
            WindowsBuild = Environment.OSVersion.Version.Build,
            NucleosLogicos = Environment.ProcessorCount,
            TweaksAtivos = ativos,
            TimerAtualMs = r.Timer?.AtualMs ?? 0,
            TimerMelhorMs = r.Timer?.MelhorMs ?? 0,
            DuracaoSeg = Math.Round(r.DuracaoSeg, 1),
            Metricas = r.Metricas
        };
        if (salvar) Store.Adicionar(m);
        return m;
    }
}
