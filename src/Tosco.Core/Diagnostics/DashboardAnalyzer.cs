using Tosco.Core.Hardware;

namespace Tosco.Core.Diagnostics;

/// <summary>
/// Achado do Dashboard. nivel: atencao | info | ok. ganho: texto honesto do potencial real.
/// categoria/tweak_ids: atalhos opcionais para a seção/toggles relacionados no catálogo.
/// </summary>
public sealed record Achado(string Id, string Titulo, string Nivel, string Detalhe, string Ganho, string? Categoria, IReadOnlyList<string> TweakIds);

/// <summary>
/// Análise honesta do hardware/estado atual: aponta onde está o maior ganho real e onde NÃO adianta mexer.
/// Função pura (recebe os dados já lidos), portanto totalmente testável sem tocar no Windows.
/// </summary>
public static class DashboardAnalyzer
{
    public static List<Achado> Analisar(HardwareProfile hw, IReadOnlyList<DiagnosticItem> diag, IReadOnlyDictionary<string, string>? estadoDosTweaks = null)
    {
        var r = new List<Achado>();
        DiagnosticItem? D(string id) => diag.FirstOrDefault(d => d.Id == id);
        string Estado(string id) => estadoDosTweaks != null && estadoDosTweaks.TryGetValue(id, out var e) ? e : "";

        // ---- RAM: XMP/EXPO e canais (maior ganho real em CPUs AMD e iGPUs) ----
        if (hw.RamMhzConfigurado > 0)
        {
            int limiteBase = hw.RamTipo switch { "DDR5" => 4800, "DDR4" => 2666, "DDR3" => 1600, _ => 0 };
            bool abaixoDoNominal = hw.RamMhzNominal > 0 && hw.RamMhzConfigurado * 100 < hw.RamMhzNominal * 95;
            bool noPadraoJedec = limiteBase > 0 && hw.RamMhzConfigurado <= limiteBase;
            if (abaixoDoNominal)
                r.Add(new("ram_xmp", Loc.T("RAM rodando a {0} MHz, abaixo do nominal ({1} MHz)", hw.RamMhzConfigurado, hw.RamMhzNominal), "atencao",
                    Loc.T("O módulo suporta mais velocidade do que a BIOS está usando. Habilite XMP/EXPO/DOCP na BIOS. O Tosco não altera BIOS."),
                    Loc.T("Alto (FPS médio e 1% Low, principalmente em CPUs AMD Ryzen e GPUs integradas)"), null, Array.Empty<string>()));
            else if (noPadraoJedec)
                r.Add(new("ram_xmp", Loc.T("RAM em {0} MHz ({1}): possível XMP/EXPO desligado", hw.RamMhzConfigurado, hw.RamTipo == "desconhecido" ? Loc.T("velocidade básica") : hw.RamTipo), "atencao",
                    Loc.T("Esse é o clock padrão JEDEC. Se o seu kit é anunciado com velocidade maior, o perfil XMP/EXPO/DOCP provavelmente está desligado na BIOS (confirme no CPU-Z ou na caixa do kit). O Tosco não altera BIOS."),
                    Loc.T("Alto se o kit for mais rápido que o padrão; nulo se o kit já for de velocidade básica"), null, Array.Empty<string>()));
            else
                r.Add(new("ram_xmp", Loc.T("RAM em {0} MHz: sem sinal de XMP/EXPO desligado", hw.RamMhzConfigurado), "ok",
                    Loc.T("A velocidade configurada está acima do padrão JEDEC ou igual ao nominal do módulo."), Loc.T("Nada a ganhar aqui"), null, Array.Empty<string>()));
        }
        if (hw.RamModulos == 1)
            r.Add(new("ram_canal", Loc.T("Apenas 1 módulo de RAM detectado (canal único)"), "atencao",
                Loc.T("Dois módulos iguais em dual-channel dobram a largura de banda de memória. Maior impacto em Ryzen e GPUs integradas. É um ajuste de hardware."),
                Loc.T("Médio a Alto em iGPU/AMD; baixo em Intel com GPU dedicada"), null, Array.Empty<string>()));
        if (hw.RamGb > 0 && hw.RamGb <= 8.5)
            r.Add(new("ram_pouca", Loc.T("Apenas {0:0.#} GB de RAM", hw.RamGb), "atencao",
                Loc.T("Com 8 GB ou menos, jogos modernos + Windows paginam em disco. O Debloat ajuda marginalmente; a solução real é mais RAM."),
                Loc.T("Alto em 1% Low se estiver paginando"), "debloat", Array.Empty<string>()));

        // ---- Segurança baseada em virtualização / MPO / energia ----
        var vbs = D("vbs");
        if (vbs != null && vbs.Valor.StartsWith(Loc.T("Ativada"), StringComparison.OrdinalIgnoreCase))
            r.Add(new("vbs", Loc.T("VBS (Segurança Baseada em Virtualização) está ATIVO"), "atencao",
                Loc.T("VBS/HVCI protege o kernel e pode custar alguns % de FPS em CPUs antigas. Em hardware recente a perda é pequena. É decisão de segurança contra desempenho; no Modo Seguro Anti-Cheat o Tosco não mexe nisso e Vanguard/FACEIT podem exigir o estado atual."),
                Loc.T("Baixo a Médio, só mensurável em CPUs mais antigas"), "kernel", new[] { "sec_disable_vbs" }));
        var hvci = D("hvci");
        if (hvci != null && hvci.Valor.StartsWith(Loc.T("Ativada"), StringComparison.OrdinalIgnoreCase))
            r.Add(new("hvci", Loc.T("Integridade de Memória (HVCI) está ATIVA"), "info",
                hvci.Explicacao, Loc.T("Baixo a Médio em CPUs antigas"), "kernel", new[] { "sec_disable_hvci" }));

        var mpo = D("mpo");
        if (mpo != null && !mpo.Valor.StartsWith(Loc.T("Desativado"), StringComparison.OrdinalIgnoreCase))
            r.Add(new("mpo", Loc.T("MPO (Multi-Plane Overlay) está no padrão do Windows/driver"), "info",
                Loc.T("Só vale desativar se você sofre flicker, tela preta ao Alt+Tab ou engasgos em multi-monitor. Se não tem esses sintomas, deixe como está."),
                Loc.T("Nulo sem sintomas; resolve instabilidade quando existe"), "gpu", new[] { "gpu_disable_mpo" }));

        var plano = D("plano_energia");
        if (plano != null && plano.Nivel != "ok")
        {
            var t = plano.Valor;
            bool equilibrado = t.Contains("381b4222", StringComparison.OrdinalIgnoreCase) || t.Contains("Equilibrad", StringComparison.OrdinalIgnoreCase) || t.Contains("Balanced", StringComparison.OrdinalIgnoreCase);
            r.Add(new("plano_energia", equilibrado ? Loc.T("Plano de energia em Equilibrado") : Loc.T("Plano de energia não é de alto desempenho"),
                hw.Notebook ? "info" : "atencao",
                Loc.T("O plano atual permite que a CPU reduza clock e demore a subir. ") + (hw.Notebook ? Loc.T("Em notebook isso aumenta temperatura e consumo; avalie com o carregador ligado.") : Loc.T("Em desktop o custo é só energia.")),
                Loc.T("Médio em 1% Low e consistência de frametime"), "cpu",
                new[] { "cpu_power_plan_tosco_competitive", "cpu_min_processor_state_100" }));
        }

        var gm = D("game_mode");
        if (gm != null && gm.Nivel == "atencao")
            r.Add(new("game_mode", Loc.T("Modo de Jogo do Windows está desativado"), "atencao", gm.Explicacao, Loc.T("Baixo, sem custo"), "gpu", new[] { "sys_game_mode_on" }));

        var uptime = D("uptime");
        if (uptime != null && uptime.Nivel == "atencao")
        {
            r.Add(new("uptime", Loc.T("PC ligado há {0} sem reiniciar", uptime.Valor), "atencao", uptime.Explicacao,
                Loc.T("Baixo a Médio em fluidez e 1% Low; efeito real e sem custo"), null, Array.Empty<string>()));
        }

        var ram = D("ram");
        if (ram != null && ram.Nivel == "atencao")
            r.Add(new("ram_livre", Loc.T("Pouca RAM livre agora"), "atencao", ram.Valor + ". " + ram.Explicacao, Loc.T("Alto em 1% Low enquanto durar"), "debloat", Array.Empty<string>()));

        // ---- Armazenamento / SO ----
        if (hw.Discos.Any(d => d.Tipo == "hdd") && hw.Discos.All(d => d.Tipo == "hdd"))
            r.Add(new("hdd", Loc.T("Só há HDD mecânico no sistema"), "atencao",
                Loc.T("Nenhum tweak substitui um SSD. Instale jogos e o Windows em SSD; é o maior ganho de tempo de carregamento e stutter de streaming de assets."),
                Loc.T("Alto em carregamento e stutter; zero em FPS"), null, Array.Empty<string>()));
        if (hw.WindowsBuild > 0 && hw.WindowsBuild < 19041)
            r.Add(new("build_antigo", Loc.T("Windows build {0} é antigo", hw.WindowsBuild), "info",
                Loc.T("Vários tweaks exigem builds mais novas e ficam ocultos. Atualizar o Windows pode ser mais relevante que qualquer ajuste."), Loc.T("Variável"), null, Array.Empty<string>()));

        // ---- Tweaks seguros ainda não aplicados ----
        var pendentes = new[] { "sys_game_mode_on", "cpu_disable_power_throttling", "input_disable_mouse_acceleration", "net_disable_network_throttling", "sys_disable_gamedvr" }
            .Where(id => estadoDosTweaks != null && Estado(id) is "Inativo" or "Parcial").ToList();
        if (pendentes.Count > 0)
            r.Add(new("pendentes", Loc.T("{0} ajuste(s) seguros e anti-cheat safe ainda não aplicados", pendentes.Count), "info",
                Loc.T("São ajustes de baixo risco, totalmente reversíveis, com ganho pequeno mas sem custo. Não esperem milagres: nenhum tweak de software substitui hardware."),
                Loc.T("Baixo"), null, pendentes));

        if (!r.Any(a => a.Nivel == "atencao"))
            r.Add(new("tudo_certo", Loc.T("Nenhum gargalo grave encontrado na análise automática"), "ok",
                Loc.T("O sistema já está em boa configuração. Ganhos adicionais serão pequenos; meça antes e depois de cada ajuste."), Loc.T("Baixo"), null, Array.Empty<string>()));

        return r.OrderBy(a => a.Nivel switch { "atencao" => 0, "info" => 1, _ => 2 }).ToList();
    }
}
