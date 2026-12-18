using System.Text.Json;
using System.Text.Json.Serialization;
using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Core.Profiles;

/// <summary>Perfil = lista de tweaks a aplicar e/ou reverter. Formato do arquivo usado por <c>ToscoOptmZDebloatW11.exe --apply</c>.</summary>
public sealed class PerfilDefinicao
{
    [JsonPropertyName("chave")] public string Chave { get; set; } = "";
    [JsonPropertyName("nome")] public string Nome { get; set; } = "";
    [JsonPropertyName("descricao")] public string Descricao { get; set; } = "";
    /// <summary>Quando true (padrão), tweaks que mexem em HVCI/VBS/TPM/DEP/CFG/testsigning ou marcados anticheat_safe=false são recusados.</summary>
    [JsonPropertyName("modo_seguro_anticheat")] public bool ModoSeguroAntiCheat { get; set; } = true;
    [JsonPropertyName("aplicar")] public List<string> Aplicar { get; set; } = new();
    [JsonPropertyName("reverter")] public List<string> Reverter { get; set; } = new();
    /// <summary>true: restaura o backup de fábrica e reverte qualquer tweak ainda ativo.</summary>
    [JsonPropertyName("reverter_tudo")] public bool ReverterTudo { get; set; }
    /// <summary>Versão do Tosco que exportou o perfil (informativo; vazio em perfis escritos à mão).</summary>
    [JsonPropertyName("tosco_versao")] public string? ToscoVersao { get; set; }
}

/// <summary>Resultado da leitura de um perfil exportado: o que pode ser marcado nesta máquina e o que será ignorado.</summary>
public sealed class PerfilImportado
{
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public List<string> Validos { get; } = new();
    public List<string> Desconhecidos { get; } = new();
    public List<string> Incompativeis { get; } = new();
}

public sealed class PerfilResultado
{
    public string Perfil { get; set; } = "";
    public int Aplicados { get; set; }
    public int Revertidos { get; set; }
    public int Ignorados { get; set; }
    public bool RequerReinicio { get; set; }
    public List<string> Detalhes { get; } = new();
    public List<string> Erros { get; } = new();
    public bool Ok => Erros.Count == 0;
}

public sealed class ProfileService
{
    public const string CompetitivoMaximo = "competitivo_maximo";
    public const string Equilibrado = "equilibrado";
    public const string PadraoWindows = "padrao_windows";
    public const string SoGanho = "so_ganho";

    // "Só o que tem ganho": ajustes cujo benefício só aparece com sintoma ou em hardware específico, ou que podem piorar em alguns PCs.
    // Ficam fora do perfil (continuam disponíveis um a um no catálogo).
    private static readonly HashSet<string> SoGanhoCondicionais = new(StringComparer.OrdinalIgnoreCase)
    {
        "gpu_disable_mpo", "gpu_enable_hags", "gpu_enable_msi_mode", "gpu_interrupt_priority_high", "gpu_tdr_delay_estendido",
        "kernel_disable_paging_executive", "kernel_hpet_clock_padrao", "kernel_ahci_link_power_active"
    };

    // Elevam consumo/calor de forma permanente: não entram no perfil quando o PC é notebook.
    private static readonly HashSet<string> SoGanhoEnergia = new(StringComparer.OrdinalIgnoreCase)
    {
        "cpu_min_processor_state_100", "cpu_disable_core_parking", "cpu_epp_performance", "cpu_disable_throttle_states", "cpu_powercfg_disk_idle_never"
    };

    // Variantes mutuamente exclusivas de Win32PrioritySeparation: o perfil Competitivo usa só a "competitiva".
    private static readonly HashSet<string> ExclusoesComuns = new(StringComparer.OrdinalIgnoreCase)
    {
        "cpu_prio_sep_padrao", "cpu_prio_sep_foreground"
    };

    // Ajustes com contrapartida funcional (perdem busca, NAT, isolamento de serviços ou nomes 8.3): nunca entram em perfil pronto,
    // só quando o usuário os liga um a um.
    private static readonly HashSet<string> SomenteManual = new(StringComparer.OrdinalIgnoreCase)
    {
        "debloat_disable_wsearch", "net_disable_teredo_policy", "debloat_svchost_no_split", "kernel_ntfs_disable_8dot3_creation",
        "debloat_disable_spooler", "kernel_fast_shutdown_timeouts", "gpu_disable_d3cold",
        // Driver NVIDIA: energia em desempenho máximo (calor/consumo constantes) e cache de shader sem limite (disco) ficam fora dos perfis.
        "nvidia_drs_power_max_performance", "nvidia_drs_shader_cache_unlimited"
    };

    // O perfil Equilibrado fica no conservador: sem mudanças visuais, de inicialização ou de agendador.
    private static readonly HashSet<string> ExclusoesEquilibrado = new(StringComparer.OrdinalIgnoreCase)
    {
        "cpu_prio_sep_competitivo", "gpu_disable_transparency", "gpu_disable_window_animations",
        "debloat_classic_context_menu", "kernel_disable_fast_startup", "debloat_browsers_no_background",
        // Mudam o comportamento global do driver (tearing, limite de fila, refresh): só no Competitivo, nunca no perfil do dia a dia.
        "nvidia_drs_vsync_off", "nvidia_drs_prerender_limit_1", "nvidia_drs_refresh_rate_max"
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    };

    private readonly ToscoService _svc;

    public ProfileService(ToscoService svc) => _svc = svc;

    /// <summary>Perfis prontos, já resolvidos para o catálogo e o hardware desta máquina.</summary>
    public List<PerfilDefinicao> PerfisProntos()
    {
        // Perfis de desempenho não aplicam placebos (sem ganho em jogo) nem ajustes que só valem por escolha manual.
        var compat = _svc.Catalogo.Where(t => !t.Personalizado && TweakFilter.MatchesHardware(t, _svc.Hardware)
                                              && t.Classificacao != ClassificacaoGanho.Placebo && !SomenteManual.Contains(t.Id)).ToList();

        var competitivo = compat
            .Where(t => t.AnticheatSafe == true && !AntiCheatGuard.TouchesSensitive(t) && !ExclusoesComuns.Contains(t.Id))
            .Select(t => t.Id).ToList();

        var equilibrado = compat
            .Where(t => t.AnticheatSafe == true && !AntiCheatGuard.TouchesSensitive(t) && t.Risco == Risco.Seguro
                        && !ExclusoesComuns.Contains(t.Id) && !ExclusoesEquilibrado.Contains(t.Id))
            .Select(t => t.Id).ToList();

        // Só ganho: ganho_comprovado + marginal, risco seguro/moderado, anti-cheat safe. Nunca placebo nem risco_seguranca.
        var soGanho = compat
            .Where(t => t.Classificacao is ClassificacaoGanho.GanhoComprovado or ClassificacaoGanho.Marginal
                        && t.AnticheatSafe == true && !AntiCheatGuard.TouchesSensitive(t)
                        && t.Risco is Risco.Seguro or Risco.Moderado
                        && !ExclusoesComuns.Contains(t.Id) && !ExclusoesEquilibrado.Contains(t.Id)
                        && !SoGanhoCondicionais.Contains(t.Id)
                        && !(_svc.Hardware.Notebook && SoGanhoEnergia.Contains(t.Id)))
            .Select(t => t.Id).ToList();

        return new List<PerfilDefinicao>
        {
            new()
            {
                Chave = CompetitivoMaximo, Nome = Loc.T("Competitivo Máximo"),
                Descricao = Loc.T("Todos os tweaks compatíveis com este hardware e SEGUROS para anti-cheat (inclui moderados e avançados). Nunca altera HVCI, VBS, Spectre/Meltdown, TPM, DEP, CFG nem testsigning: esses continuam manuais. Ganhos reais costumam ser pequenos; meça antes e depois."),
                ModoSeguroAntiCheat = true, Aplicar = competitivo
            },
            new()
            {
                Chave = Equilibrado, Nome = Loc.T("Equilibrado (Anti-Cheat Safe)"),
                Descricao = Loc.T("Somente tweaks de risco 'seguro' e compatíveis com anti-cheat; sem mudanças visuais, de agendador de CPU ou de inicialização. Boa escolha para o dia a dia e jogos com Vanguard/FACEIT."),
                ModoSeguroAntiCheat = true, Aplicar = equilibrado
            },
            new()
            {
                Chave = SoGanho, Nome = Loc.T("Só o que tem ganho"),
                Descricao = Loc.T("Aplica apenas ajustes classificados como ganho comprovado ou marginal, de risco seguro/moderado e compatíveis com anti-cheat. Sem placebo, sem redução de segurança e sem ajustes que só valem com sintoma. Passa pela mesma pré-checagem e é reversível (backup automático). Ganhos reais costumam ser pequenos; meça antes e depois."),
                ModoSeguroAntiCheat = true, Aplicar = soGanho
            },
            new()
            {
                Chave = PadraoWindows, Nome = Loc.T("Padrão Windows (Reverter Tudo)"),
                Descricao = Loc.T("Restaura o backup de fábrica criado antes da primeira alteração e reverte qualquer tweak do catálogo que ainda esteja ativo."),
                ModoSeguroAntiCheat = true, ReverterTudo = true,
                Reverter = _svc.Catalogo.Select(t => t.Id).ToList()
            }
        };
    }

    public PerfilDefinicao? ProntoPorChave(string chave) =>
        PerfisProntos().FirstOrDefault(p => p.Chave.Equals(chave, StringComparison.OrdinalIgnoreCase));

    /// <summary>Carrega um arquivo de perfil JSON ou, se não existir arquivo, um perfil pronto pelo nome/chave.</summary>
    public PerfilDefinicao Carregar(string arquivoOuChave)
    {
        if (File.Exists(arquivoOuChave))
        {
            PerfilDefinicao? p;
            try { p = JsonSerializer.Deserialize<PerfilDefinicao>(File.ReadAllText(arquivoOuChave), Json); }
            catch (JsonException ex) { throw new InvalidDataException(Loc.T("Perfil JSON inválido: {0}", ex.Message)); }
            if (p is null) throw new InvalidDataException(Loc.T("Perfil vazio: {0}", arquivoOuChave));
            if (string.IsNullOrWhiteSpace(p.Nome)) p.Nome = Path.GetFileNameWithoutExtension(arquivoOuChave);
            if (p.Aplicar.Count == 0 && p.Reverter.Count == 0 && !p.ReverterTudo)
                throw new InvalidDataException(Loc.T("O perfil não define 'aplicar', 'reverter' nem 'reverter_tudo'."));
            return p;
        }
        return ProntoPorChave(arquivoOuChave)
               ?? throw new FileNotFoundException(Loc.T("Arquivo ou perfil pronto não encontrado: {0}. Perfis prontos: {1}, {2}, {3}, {4}.", arquivoOuChave, CompetitivoMaximo, Equilibrado, SoGanho, PadraoWindows));
    }

    public static string Serializar(PerfilDefinicao p) => JsonSerializer.Serialize(p, Json);

    /// <summary>Gera o JSON de um perfil com os ajustes escolhidos (só ids existentes; sempre com Modo Seguro Anti-Cheat ligado).</summary>
    public string Exportar(IEnumerable<string> ids, string? nome, string? versao)
    {
        var validos = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => _svc.Buscar(i)?.Id).Where(i => i != null)
            .Select(i => i!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var p = new PerfilDefinicao
        {
            Chave = "personalizado",
            Nome = string.IsNullOrWhiteSpace(nome) ? Loc.T("Meu perfil Tosco") : nome.Trim(),
            Descricao = Loc.T("Perfil exportado do Tosco. Importe em outro PC para marcar os mesmos ajustes."),
            ModoSeguroAntiCheat = true, Aplicar = validos, ToscoVersao = versao
        };
        return Serializar(p);
    }

    /// <summary>Lê um perfil exportado (arquivo JSON) e separa o que vale neste PC. Não aplica nada.</summary>
    public PerfilImportado Importar(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 1_000_000) throw new InvalidDataException(Loc.T("Perfil JSON inválido: {0}", "vazio ou grande demais"));
        PerfilDefinicao? p;
        try { p = JsonSerializer.Deserialize<PerfilDefinicao>(json, Json); }
        catch (JsonException ex) { throw new InvalidDataException(Loc.T("Perfil JSON inválido: {0}", ex.Message)); }
        if (p is null || (p.Aplicar.Count == 0 && p.Reverter.Count == 0))
            throw new InvalidDataException(Loc.T("O perfil não define 'aplicar', 'reverter' nem 'reverter_tudo'."));
        var r = new PerfilImportado { Nome = p.Nome ?? "", Descricao = p.Descricao ?? "" };
        foreach (var id in p.Aplicar.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var t = _svc.Buscar(id);
            if (t is null) r.Desconhecidos.Add(id);
            else if (!TweakFilter.MatchesHardware(t, _svc.Hardware)) r.Incompativeis.Add(t.Id);
            else r.Validos.Add(t.Id);
        }
        return r;
    }

    /// <summary>Ids citados no perfil que não existem no catálogo (para validação antes de aplicar).</summary>
    public List<string> IdsDesconhecidos(PerfilDefinicao p) =>
        p.Aplicar.Concat(p.Reverter).Where(id => _svc.Buscar(id) is null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public PerfilResultado Aplicar(PerfilDefinicao p)
    {
        var r = new PerfilResultado { Perfil = p.Nome };

        foreach (var id in IdsDesconhecidos(p)) r.Erros.Add(Loc.T("Tweak desconhecido no perfil: {0}", id));
        if (r.Erros.Count > 0) return r;

        if (p.ReverterTudo)
        {
            var f = _svc.RestaurarFabricaTipado();
            r.Detalhes.AddRange(f.Detalhes);
            r.Erros.AddRange(f.Erros);
            r.Revertidos += f.Alteracoes;
        }

        foreach (var id in p.Reverter.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var t = _svc.Buscar(id)!;
            if (!TweakFilter.MatchesHardware(t, _svc.Hardware) || _svc.Estado(t) is TweakState.Inativo or TweakState.NaoAplicavel)
            { r.Ignorados++; continue; }
            var res = _svc.ReverterTipado(t);
            if (res.Ok) { r.Revertidos++; r.RequerReinicio |= t.RequerReinicio; r.Detalhes.Add(Loc.T("Revertido: {0}", CatalogI18n.Titulo(t))); }
            else r.Erros.AddRange(res.Erros.Select(e => $"{t.Id}: {e}"));
        }

        foreach (var id in p.Aplicar.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var t = _svc.Buscar(id)!;
            if (_svc.Estado(t) == TweakState.Ativo) { r.Ignorados++; r.Detalhes.Add(Loc.T("Já ativo: {0}", CatalogI18n.Titulo(t))); continue; }
            var (res, bloqueio) = _svc.AplicarTipado(id, p.ModoSeguroAntiCheat);
            if (bloqueio != null) { r.Erros.Add(bloqueio); continue; }
            if (res.Ok) { r.Aplicados++; r.RequerReinicio |= t.RequerReinicio; r.Detalhes.Add(Loc.T("Aplicado: {0}", CatalogI18n.Titulo(t))); }
            else r.Erros.AddRange(res.Erros.Select(e => $"{t.Id}: {e}"));
        }
        return r;
    }

    /// <summary>Equivale ao perfil Loc.T("Padrão Windows (Reverter Tudo)"): usado por <c>ToscoOptmZDebloatW11.exe --revert-all</c>.</summary>
    public PerfilResultado ReverterTudo() => Aplicar(ProntoPorChave(PadraoWindows)!);
}
