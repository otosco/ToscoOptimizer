namespace Tosco.Core.Diagnostics;

/// <param name="Servicos">Serviços do Windows que seguram arquivos deste cache: são parados antes da limpeza e reiniciados depois (só os que estavam rodando). Se algum não parar, o alvo é pulado.</param>
public sealed record CacheAlvo(string Id, string Nome, string Caminho, string Aviso, bool MarcadoPadrao = true, IReadOnlyList<string>? Servicos = null);

public sealed record CacheMedida(string Id, string Nome, string Caminho, bool Existe, double Mb, int Arquivos, string Aviso, bool MarcadoPadrao = true);

public sealed record LimpezaCacheResult(double LiberadoMb, int ArquivosRemovidos, int ArquivosEmUso, IReadOnlyList<CacheMedida> Detalhes, IReadOnlyList<string> Falhas);

public enum EstadoServico { Inexistente, Parado, Rodando, Transitorio }

/// <summary>Controle mínimo de serviços do Windows (abstração para testes).</summary>
public interface IServicoWindows
{
    EstadoServico Estado(string nome);
    /// <summary>Pede a parada e espera até o tempo limite. Retorna true se o serviço terminou parado.</summary>
    bool Parar(string nome, TimeSpan limite);
    void Iniciar(string nome, TimeSpan limite);
}

public sealed class SistemaServicoWindows : IServicoWindows
{
    public EstadoServico Estado(string nome)
    {
        try
        {
            using var sc = new System.ServiceProcess.ServiceController(nome);
            return sc.Status switch
            {
                System.ServiceProcess.ServiceControllerStatus.Stopped => EstadoServico.Parado,
                System.ServiceProcess.ServiceControllerStatus.Running => EstadoServico.Rodando,
                _ => EstadoServico.Transitorio
            };
        }
        catch { return EstadoServico.Inexistente; }
    }

    public bool Parar(string nome, TimeSpan limite)
    {
        try
        {
            using var sc = new System.ServiceProcess.ServiceController(nome);
            if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Stopped) return true;
            sc.Stop();
            sc.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Stopped, limite);
            return sc.Status == System.ServiceProcess.ServiceControllerStatus.Stopped;
        }
        catch { return false; }
    }

    public void Iniciar(string nome, TimeSpan limite)
    {
        try
        {
            using var sc = new System.ServiceProcess.ServiceController(nome);
            if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Running) return;
            sc.Start();
            sc.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Running, limite);
        }
        catch { /* o Windows reinicia o serviço sob demanda */ }
    }
}

/// <summary>
/// Limpeza de caches temporários com cálculo real de espaço liberado. Só apaga conteúdo de pastas de cache conhecidas
/// (nunca a pasta em si), ignora arquivos em uso e não segue links simbólicos/junctions.
/// </summary>
public sealed class CacheCleaner
{
    private readonly IReadOnlyList<CacheAlvo> _alvos;
    private readonly bool _validarCaminhos;
    private readonly IServicoWindows _servicos;
    private static readonly TimeSpan LimiteServico = TimeSpan.FromSeconds(10);

    public CacheCleaner(IEnumerable<CacheAlvo>? alvos = null, IServicoWindows? servicos = null)
    {
        _validarCaminhos = alvos is null; // alvos injetados (testes) já são pastas temporárias controladas
        _alvos = (alvos ?? AlvosPadrao()).ToList();
        _servicos = servicos ?? new SistemaServicoWindows();
    }

    public static IReadOnlyList<CacheAlvo> AlvosPadrao()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var lowRoot = Path.Combine(perfil, "AppData", "LocalLow");
        var lowLevel = Path.Combine(lowRoot, "NVIDIA");
        return new List<CacheAlvo>
        {
            new("temp_usuario", Loc.K("Arquivos temporários do usuário (%TEMP%)"), Path.GetTempPath().TrimEnd('\\'),
                Loc.K("Arquivos em uso por programas abertos são ignorados. Programas podem recriar seus temporários quando precisarem.")),
            new("temp_windows", Loc.K("Arquivos temporários do Windows (%WINDIR%\\Temp)"), Path.Combine(windows, "Temp"),
                Loc.K("Requer administrador (o Tosco já executa como admin). Arquivos em uso ou protegidos são ignorados.")),
            new("dx_shader_cache", Loc.K("DirectX Shader Cache (D3DSCache)"), Path.Combine(local, "D3DSCache"),
                Loc.K("Os shaders são recompilados no próximo launch dos jogos: o primeiro carregamento pode ter stutter uma única vez.")),
            new("nvidia_dxcache", Loc.K("NVIDIA DXCache (Local)"), Path.Combine(local, "NVIDIA", "DXCache"),
                Loc.K("Recriado automaticamente pelo driver; o primeiro launch dos jogos pode ser mais lento enquanto os shaders são recompilados.")),
            new("nvidia_glcache", Loc.K("NVIDIA GLCache (Local)"), Path.Combine(local, "NVIDIA", "GLCache"),
                Loc.K("Cache OpenGL/Vulkan recriado automaticamente pelo driver; o primeiro launch pode ser mais lento.")),
            new("nvidia_perdriver_dxcache", Loc.K("NVIDIA PerDriverVersion DXCache (LocalLow)"), Path.Combine(lowLevel, "PerDriverVersion", "DXCache"),
                Loc.K("Cache de shaders DirectX por versão de driver; recriado automaticamente (primeiro launch mais lento).")),
            new("nvidia_lowlow_dxcache", Loc.K("NVIDIA DXCache (LocalLow)"), Path.Combine(lowLevel, "DXCache"),
                Loc.K("Cache de shaders DirectX; recriado automaticamente (primeiro launch mais lento).")),
            new("nvidia_lowlow_glcache", Loc.K("NVIDIA GLCache (LocalLow)"), Path.Combine(lowLevel, "GLCache"),
                Loc.K("Cache de shaders OpenGL; recriado automaticamente (primeiro launch mais lento).")),
            new("nvidia_computecache", Loc.K("NVIDIA ComputeCache (CUDA/OpenCL)"), Path.Combine(roaming, "NVIDIA", "ComputeCache"),
                Loc.K("Cache de kernels de computação (CUDA/OpenCL); recompilado sob demanda, apps que usam GPU podem demorar mais na primeira execução.")),
            new("amd_dxcache", Loc.K("AMD DxCache (shaders DirectX)"), Path.Combine(local, "AMD", "DxCache"),
                Loc.K("Cache de shaders DirectX 11 da AMD; recriado pelo driver. O primeiro launch dos jogos pode ter stutter único enquanto os shaders são recompilados.")),
            new("amd_dxccache", Loc.K("AMD DxcCache (shaders DirectX 12)"), Path.Combine(local, "AMD", "DxcCache"),
                Loc.K("Cache de shaders DirectX 12 da AMD; recriado pelo driver (primeiro launch mais lento).")),
            new("amd_glcache", Loc.K("AMD GLCache (shaders OpenGL)"), Path.Combine(local, "AMD", "GLCache"),
                Loc.K("Cache de shaders OpenGL da AMD; recriado automaticamente (primeiro launch mais lento).")),
            new("amd_vkcache", Loc.K("AMD VkCache (shaders Vulkan)"), Path.Combine(local, "AMD", "VkCache"),
                Loc.K("Cache de shaders Vulkan da AMD; recriado automaticamente (primeiro launch mais lento).")),
            new("intel_shadercache", Loc.K("Intel ShaderCache (Local)"), Path.Combine(local, "Intel", "ShaderCache"),
                Loc.K("Cache de shaders da GPU Intel; recriado pelo driver. O primeiro launch dos jogos pode ser mais lento.")),
            new("intel_shadercache_lowlow", Loc.K("Intel ShaderCache (LocalLow)"), Path.Combine(lowRoot, "Intel", "ShaderCache"),
                Loc.K("Cache de shaders da GPU Intel (LocalLow); recriado pelo driver (primeiro launch mais lento).")),
            new("fontcache", Loc.K("Cache de fontes do Windows (FontCache) — opcional"), Path.Combine(windows, "ServiceProfiles", "LocalService", "AppData", "Local", "FontCache"),
                Loc.K("OPCIONAL, desmarcado por padrão. Só ajuda se as fontes aparecem erradas ou corrompidas; não dá ganho de FPS. O Tosco para o serviço FontCache, apaga o cache e reinicia o serviço; se ele não parar, o item é pulado. O Windows reconstrói o cache e a primeira abertura de apps com muitas fontes pode ser mais lenta."),
                MarcadoPadrao: false, Servicos: new[] { "FontCache", "FontCache3.0.0.0" }),
            new("prefetch", Loc.K("Prefetch do Windows (%WINDIR%\\Prefetch) — opcional"), Path.Combine(windows, "Prefetch"),
                Loc.K("OPCIONAL, desmarcado por padrão. O Prefetch acelera o carregamento dos programas; limpar normalmente PIORA o primeiro carregamento dos apps e NÃO dá ganho de FPS. O Windows o reconstrói com o uso."),
                MarcadoPadrao: false),
        };
    }

    public IReadOnlyList<CacheAlvo> Alvos => _alvos;

    public List<CacheMedida> Medir(IEnumerable<string>? ids = null)
    {
        var sel = Selecionar(ids);
        return sel.Select(a =>
        {
            var (bytes, n) = Percorrer(a.Caminho, apagar: false, out _, out _);
            return new CacheMedida(a.Id, Loc.T(a.Nome), a.Caminho, Directory.Exists(a.Caminho), Mb(bytes), n, Loc.T(a.Aviso), a.MarcadoPadrao);
        }).ToList();
    }

    public LimpezaCacheResult Limpar(IEnumerable<string>? ids = null)
    {
        var detalhes = new List<CacheMedida>();
        var falhas = new List<string>();
        long total = 0; int removidos = 0, emUso = 0;
        foreach (var a in Selecionar(ids, soPadrao: true))
        {
            if (_validarCaminhos && !CaminhoSeguro(a.Caminho))
            {
                falhas.Add(Loc.T("{0}: caminho recusado por segurança ({1})", Loc.T(a.Nome), a.Caminho));
                continue;
            }
            var parados = new List<string>();
            if (a.Servicos is { Count: > 0 } && !PararServicos(a.Servicos, parados))
            {
                ReiniciarServicos(parados);
                falhas.Add(Loc.T("{0}: o serviço do Windows que usa este cache não parou; item ignorado, nada foi apagado.", Loc.T(a.Nome)));
                detalhes.Add(new CacheMedida(a.Id, Loc.T(a.Nome), a.Caminho, Directory.Exists(a.Caminho), 0, 0, Loc.T(a.Aviso), a.MarcadoPadrao));
                continue;
            }
            long bytes; int n, uso; List<string> erros;
            try { (bytes, n) = Percorrer(a.Caminho, apagar: true, out uso, out erros); }
            finally { ReiniciarServicos(parados); }
            total += bytes; removidos += n; emUso += uso;
            falhas.AddRange(erros.Take(3).Select(e => $"{Loc.T(a.Nome)}: {e}"));
            detalhes.Add(new CacheMedida(a.Id, Loc.T(a.Nome), a.Caminho, Directory.Exists(a.Caminho), Mb(bytes), n, Loc.T(a.Aviso), a.MarcadoPadrao));
        }
        return new LimpezaCacheResult(Mb(total), removidos, emUso, detalhes, falhas);
    }

    /// <summary>Para os serviços que estiverem rodando (registrando em <paramref name="parados"/> os que foram parados). False se algum não parar.</summary>
    private bool PararServicos(IReadOnlyList<string> nomes, List<string> parados)
    {
        foreach (var nome in nomes)
        {
            var estado = _servicos.Estado(nome);
            if (estado == EstadoServico.Inexistente || estado == EstadoServico.Parado) continue;
            if (!_servicos.Parar(nome, LimiteServico)) return false;
            parados.Add(nome);
        }
        return true;
    }

    private void ReiniciarServicos(List<string> parados)
    {
        for (int i = parados.Count - 1; i >= 0; i--) _servicos.Iniciar(parados[i], LimiteServico);
        parados.Clear();
    }

    private List<CacheAlvo> Selecionar(IEnumerable<string>? ids, bool soPadrao = false)
    {
        if (ids is null) return soPadrao ? _alvos.Where(a => a.MarcadoPadrao).ToList() : _alvos.ToList();
        var set = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        return _alvos.Where(a => set.Contains(a.Id)).ToList();
    }

    private static double Mb(long bytes) => Math.Round(bytes / 1048576.0, 2);

    /// <summary>Recusa raízes de unidade, perfil do usuário, Windows e Program Files: só pastas de cache específicas.</summary>
    public static bool CaminhoSeguro(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) return false;
        string full;
        try { full = Path.GetFullPath(caminho).TrimEnd('\\'); } catch { return false; }
        if (full.Length < 12) return false;
        var proibidos = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        return !proibidos.Any(p => !string.IsNullOrEmpty(p) && string.Equals(p.TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase));
    }

    private static (long bytes, int arquivos) Percorrer(string raiz, bool apagar, out int emUso, out List<string> erros)
    {
        emUso = 0;
        erros = new List<string>();
        long bytes = 0; int n = 0;
        if (!Directory.Exists(raiz)) return (0, 0);
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        IEnumerable<string> arquivos;
        try { arquivos = Directory.EnumerateFiles(raiz, "*", opts).ToList(); }
        catch (Exception ex) { erros.Add(ex.Message); return (0, 0); }

        foreach (var f in arquivos)
        {
            try
            {
                var info = new FileInfo(f);
                long len = info.Length;
                if (apagar)
                {
                    if (info.IsReadOnly) info.IsReadOnly = false;
                    info.Delete();
                }
                bytes += len; n++;
            }
            catch (IOException) { emUso++; }
            catch (UnauthorizedAccessException) { emUso++; }
            catch (Exception ex) { erros.Add(ex.Message); }
        }

        if (apagar)
        {
            // Remove subpastas vazias (de baixo para cima), preservando a pasta raiz.
            try
            {
                foreach (var d in Directory.EnumerateDirectories(raiz, "*", opts).OrderByDescending(x => x.Length))
                {
                    try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { /* em uso */ }
                }
            }
            catch { /* ignorado */ }
        }
        return (bytes, n);
    }
}
