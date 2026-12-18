using System.Globalization;
using Tosco.Core.Models;

namespace Tosco.Core.Diagnostics;

/// <summary>Visão mínima de um tweak do catálogo para o diagnóstico (id, classificação honesta, estado real e compatibilidade).</summary>
public sealed record TweakRef(string Id, string Titulo, string Classificacao, string Risco, bool? AnticheatSafe, string Estado, bool Compativel, bool BloqueadoAntiCheat);

/// <summary>
/// Ação sugerida para um achado. Veredito: aplicar | ja_aplicado | nao_ajuda | so_com_sintomas | manual_risco | nenhuma.
/// Classificacao: ganho_comprovado | marginal | placebo | risco_seguranca (do catálogo). Secao: seção da SPA relacionada (ou null).
/// </summary>
public sealed record DiagAcao(string? TweakId, string? Titulo, string? Classificacao, string Veredito, string Texto, string? Secao);

/// <summary>Nivel: ok | atencao | problema.</summary>
public sealed record DiagAchado(string Id, string Titulo, string Valor, string Nivel, string Explicacao, IReadOnlyList<string> Detalhes, IReadOnlyList<DiagAcao> Acoes);

public sealed record ResumoDiagnostico(int Ok, int Atencao, int Problema, int PontosDeAtencao);

/// <summary>Dados genéricos do PC (sem nome de usuário/máquina/serial).</summary>
public sealed record AmbienteInfo(string WindowsNome, int WindowsBuild, string Cpu, int Nucleos, double RamGb, IReadOnlyList<string> Gpus);

public sealed record RelatorioDiagnostico(DateTime DataUtc, AmbienteInfo Ambiente, IReadOnlyList<DiagAchado> Achados, ResumoDiagnostico Resumo, IReadOnlyList<string> NaoMedidos);

/// <summary>
/// Regras do diagnóstico do sistema. Função pura: recebe os fatos já lidos e os status reais dos tweaks e devolve achados com ação sugerida
/// ligada ao catálogo. Nunca recomenda placebo como ganho e diz "já aplicado" ou "não vai ajudar" quando for o caso.
/// </summary>
public static class SistemaDiagnostico
{
    public const string Ok = "ok", Atencao = "atencao", Problema = "problema";
    public const int LimiteMesesDriver = 12;

    /// <summary>Ajustes do catálogo que o diagnóstico cita (o serviço só verifica o estado destes, não o do catálogo inteiro).</summary>
    public static readonly string[] IdsRelacionados =
    {
        "cpu_power_plan_tosco_competitive", "sys_game_mode_on", "sys_disable_gamedvr", "gpu_disable_mpo", "gpu_enable_hags",
        "input_disable_mouse_acceleration", "input_enable_global_timer_resolution", "sec_disable_vbs", "sec_disable_hvci",
        "kernel_disable_fast_startup", "debloat_reduce_startup_delay", "debloat_disable_wsearch", "debloat_disable_spooler",
        "debloat_disable_diagtrack_autologgers", "debloat_disable_wer_policy"
    };

    private enum Modo { Problema, Sintoma, JaOk }

    public static RelatorioDiagnostico Analisar(SystemFacts f, IReadOnlyList<TweakRef> tweaks, AmbienteInfo ambiente)
    {
        var porId = tweaks.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var achados = new List<DiagAchado>();
        var naoMedidos = new List<string>();

        void Add(string id, string titulo, string valor, string nivel, string explicacao, IEnumerable<string>? detalhes = null, params DiagAcao?[] acoes)
            => achados.Add(new DiagAchado(id, titulo, valor, nivel, explicacao, (detalhes ?? Array.Empty<string>()).ToList(), acoes.Where(a => a != null).Select(a => a!).ToList()));
        void Falta(string titulo) => naoMedidos.Add(titulo);
        DiagAcao? Tw(string id, Modo m) => AcaoTweak(porId, id, m);

        // ---- plano de energia ----
        var tPlano = Loc.T("Plano de energia");
        if (f.PlanoEnergia is null) Falta(tPlano);
        else
        {
            var p = f.PlanoEnergia;
            bool alto = p.Contains("8c5e7fda", StringComparison.OrdinalIgnoreCase) || p.Contains("e9a42b02", StringComparison.OrdinalIgnoreCase) || p.Contains("tosco", StringComparison.OrdinalIgnoreCase);
            var nivel = alto || f.Notebook ? Ok : Atencao;
            Add("plano_energia", tPlano, NomeDoPlano(p), nivel,
                alto ? Loc.T("Plano de alto desempenho: a CPU não reduz o clock por economia durante o jogo.")
                     : Loc.T("O plano atual deixa a CPU baixar o clock e demorar a subir. Em desktop o custo de mudar é só energia; em notebook aumenta calor e consumo."),
                null, Tw("cpu_power_plan_tosco_competitive", alto ? Modo.JaOk : nivel == Ok ? Modo.Sintoma : Modo.Problema));
        }

        // ---- Modo de Jogo ----
        var tGm = Loc.T("Modo de Jogo do Windows");
        if (f.GameModeLigado is null) Falta(tGm);
        else
        {
            bool on = f.GameModeLigado.Value;
            Add("game_mode", tGm, on ? Loc.T("Ativado") : Loc.T("Desativado"), on ? Ok : Atencao,
                on ? Loc.T("O Modo de Jogo reduz a interferência de tarefas em segundo plano durante jogos.")
                   : Loc.T("Está desativado. Ligar não custa nada e reduz a interferência de tarefas em segundo plano (ganho pequeno)."),
                null, Tw("sys_game_mode_on", on ? Modo.JaOk : Modo.Problema));
        }

        // ---- Game DVR ----
        var tDvr = Loc.T("Gravação em segundo plano (Game DVR)");
        if (f.GameDvrLigado is null) Falta(tDvr);
        else
        {
            bool on = f.GameDvrLigado.Value;
            Add("game_dvr", tDvr, on ? Loc.T("Ligada") : Loc.T("Desligada"), on ? Atencao : Ok,
                on ? Loc.T("A captura em segundo plano do Xbox Game Bar consome um pouco de GPU e disco. Desligar ajuda marginalmente; se você grava clipes com ela, mantenha.")
                   : Loc.T("Desligada: nada a fazer."),
                null, Tw("sys_disable_gamedvr", on ? Modo.Problema : Modo.JaOk));
        }

        // ---- MPO ----
        var tMpo = Loc.T("Multi-Plane Overlay (MPO)");
        if (f.MpoDesativado is null) Falta(tMpo);
        else
        {
            bool off = f.MpoDesativado.Value;
            Add("mpo", tMpo, off ? Loc.T("Desativado") : Loc.T("Padrão do Windows/driver"), Ok,
                Loc.T("Só vale desativar se você tem flicker, tela preta ao Alt+Tab ou engasgos em multi-monitor. Sem esses sintomas, deixe como está."),
                null, Tw("gpu_disable_mpo", off ? Modo.JaOk : Modo.Sintoma));
        }

        // ---- HAGS ----
        var tHags = Loc.T("Agendamento de GPU acelerado por hardware (HAGS)");
        if (!f.HagsLido) Falta(tHags);
        else
        {
            var v = f.HagsModo == 2 ? Loc.T("Ativado") : f.HagsModo == 1 ? Loc.T("Desativado") : Loc.T("Padrão do driver");
            Add("hags", tHags, v, Ok,
                Loc.T("O efeito varia por GPU e driver (ajuda em alguns jogos, piora em outros) e é exigido pelo Frame Generation em algumas GPUs. Teste no seu jogo; não é um ganho garantido."),
                null, Tw("gpu_enable_hags", f.HagsModo == 2 ? Modo.JaOk : Modo.Sintoma));
        }

        // ---- aceleração do mouse ----
        var tMouse = Loc.T("Aceleração do ponteiro do mouse");
        if (f.AceleracaoMouse is null) Falta(tMouse);
        else
        {
            bool on = f.AceleracaoMouse.Value;
            Add("mouse_accel", tMouse, on ? Loc.T("Ligada") : Loc.T("Desligada"), on ? Atencao : Ok,
                on ? Loc.T("A aceleração faz o cursor e a mira andarem distâncias diferentes conforme a velocidade da mão. Em jogos de mira, desligar é o ajuste de ganho mais direto.")
                   : Loc.T("Desligada: o movimento do mouse é 1:1."),
                null, Tw("input_disable_mouse_acceleration", on ? Modo.Problema : Modo.JaOk));
        }

        // ---- timer ----
        var tTimer = Loc.T("Resolução do timer do Windows");
        if (f.Timer is null) Falta(tTimer);
        else
        {
            var tm = f.Timer;
            Add("timer", tTimer, Loc.T("atual {0} ms (melhor possível {1} ms, padrão {2} ms)", Ms(tm.AtualMs), Ms(tm.MelhorMs), Ms(tm.PadraoMs)), Ok,
                Loc.T("Um valor perto de 15,6 ms em repouso é normal: jogos pedem 1 ms ou menos sozinhos enquanto rodam. Use o Teste rápido de latência para ver se mudar isso tem efeito no seu PC."),
                null, Tw("input_enable_global_timer_resolution", tm.AtualMs <= 1.0 ? Modo.JaOk : Modo.Sintoma),
                new DiagAcao(null, null, null, "nenhuma", Loc.T("Meça antes e depois no Teste rápido de latência."), "medicao"));
        }

        // ---- VBS / HVCI ----
        var tVbs = Loc.T("Segurança baseada em virtualização (VBS/HVCI)");
        if (f.VbsConfigurado is null && f.HvciConfigurado is null) Falta(tVbs);
        else
        {
            bool vbs = f.VbsConfigurado == true, hvci = f.HvciConfigurado == true;
            Add("vbs", tVbs, vbs || hvci ? Loc.T("Ativada") : Loc.T("Desativada/não configurada"), Ok,
                Loc.T("Protege o kernel e pode custar alguns % de FPS em CPUs antigas. É uma decisão de segurança contra desempenho, e o Modo Seguro Anti-Cheat não mexe nisso."),
                null, vbs ? Tw("sec_disable_vbs", Modo.Sintoma) : null, hvci ? Tw("sec_disable_hvci", Modo.Sintoma) : null);
        }

        // ---- uptime ----
        var tUp = Loc.T("Tempo ligado (uptime)");
        if (f.UptimeDias is null) Falta(tUp);
        else
        {
            double d = f.UptimeDias.Value;
            var nivel = d > 30 ? Problema : d > 7 ? Atencao : Ok;
            Add("uptime", tUp, Loc.T("{0:0.#} dias", d), nivel,
                nivel == Ok ? Loc.T("Tempo ligado dentro do esperado.")
                            : Loc.T("Reiniciar é uma das melhorias reais e gratuitas: libera memória acumulada e fecha processos antigos. Com a Inicialização Rápida, 'Desligar' não reinicia o Windows por completo; use 'Reiniciar'."),
                null,
                nivel == Ok ? null : new DiagAcao(null, null, null, "nenhuma", Loc.T("Reinicie o Windows pelo botão 'Reiniciar' (não 'Desligar')."), null),
                nivel == Ok ? null : Tw("kernel_disable_fast_startup", Modo.Problema));
        }

        // ---- RAM ----
        var tRam = Loc.T("Memória RAM");
        if (f.Memoria is null) Falta(tRam);
        else
        {
            var m = f.Memoria;
            double livreGb = m.LivreMb / 1024.0, totalGb = m.TotalMb / 1024.0;
            double commitPct = m.LimiteCommitMb > 0 ? m.CompromissadaMb / m.LimiteCommitMb * 100.0 : 0;
            var nivel = livreGb < 1 ? Problema : livreGb < 2 || commitPct > 90 ? Atencao : Ok;
            var exp = nivel == Ok ? Loc.T("Há folga de memória: o Windows não precisa paginar em disco.")
                : Loc.T("Pouca RAM livre ou comprometimento alto faz o Windows paginar em disco, o que derruba o 1% Low. Feche programas que não está usando antes de jogar.")
                  + (totalGb <= 8.5 ? " " + Loc.T("Com 8 GB ou menos isso é frequente: a solução real é mais RAM.") : "");
            Add("ram", tRam, Loc.T("{0:0.0} GB livres de {1:0.0} GB; memória comprometida em {2:0}% do limite", livreGb, totalGb, commitPct), nivel, exp, null,
                nivel == Ok ? null : new DiagAcao(null, null, null, "nenhuma", Loc.T("O Game Booster mostra o que dá para fechar antes de jogar."), "booster"));
        }

        // ---- processos ----
        var tProc = Loc.T("Processos em execução");
        if (f.ProcessosTotal is null) Falta(tProc);
        else
        {
            int n = f.ProcessosTotal.Value;
            var top = f.TopProcessos.Take(5).ToList();
            bool dominante = f.Memoria is { TotalMb: > 0 } mem && top.Count > 0 && top[0].MemMb > mem.TotalMb * 0.25;
            var nivel = n > 300 || dominante ? Atencao : Ok;
            Add("processos", tProc, Loc.T("{0} processos", n), nivel,
                Loc.T("Estes são os que mais usam memória agora (só o nome do programa é mostrado). Programas abertos que você não usa disputam RAM e CPU com o jogo."),
                top.Select(p => Loc.T("{0}: {1:0} MB ({2} processo(s))", p.Nome, p.MemMb, p.Instancias)),
                nivel == Ok ? null : new DiagAcao(null, null, null, "nenhuma", Loc.T("O Game Booster mostra o que dá para fechar antes de jogar."), "booster"));
        }

        // ---- inicialização ----
        var tIni = Loc.T("Programas de inicialização");
        if (f.ItensInicializacao is null) Falta(tIni);
        else
        {
            var itens = f.ItensInicializacao;
            var nivel = itens.Count > 30 ? Problema : itens.Count > 15 ? Atencao : Ok;
            var det = itens.Take(20).ToList();
            if (itens.Count > 20) det.Add(Loc.T("...e mais {0}", itens.Count - 20));
            Add("startup", tIni, Loc.T("{0} programa(s) iniciam com o Windows", itens.Count), nivel,
                Loc.T("Programas de inicialização aumentam o tempo de boot e ficam consumindo RAM e CPU em segundo plano; o efeito no FPS é pequeno. Desative os que você não precisa em Gerenciador de Tarefas > Aplicativos de inicialização."),
                det, nivel == Ok ? null : Tw("debloat_reduce_startup_delay", Modo.Problema));
        }

        // ---- serviços opcionais ----
        var tSvc = Loc.T("Serviços opcionais em execução");
        if (f.ServicosOpcionaisAtivos is null) Falta(tSvc);
        else
        {
            var ativos = f.ServicosOpcionaisAtivos;
            var acoes = new List<DiagAcao?>();
            foreach (var (svc, tid) in new[] { ("WSearch", "debloat_disable_wsearch"), ("Spooler", "debloat_disable_spooler"), ("DiagTrack", "debloat_disable_diagtrack_autologgers"), ("WerSvc", "debloat_disable_wer_policy") })
                if (ativos.Contains(svc, StringComparer.OrdinalIgnoreCase)) acoes.Add(Tw(tid, Modo.Sintoma));
            Add("servicos", tSvc, Loc.T("{0} serviço(s) opcional(is) ativo(s)", ativos.Count), Ok,
                Loc.T("Estar em execução não significa que o serviço esteja pesado: a maioria usa pouquíssimos recursos em repouso. Desativar só vale quando você mede ganho e não usa a função."),
                ativos.Select(NomeAmigavelServico), acoes.ToArray());
        }

        // ---- driver de vídeo ----
        var tGpu = Loc.T("Driver de vídeo");
        if (f.Gpus is null || f.Gpus.Count == 0) Falta(tGpu);
        else
        {
            var det = new List<string>();
            bool generico = false, velho = false;
            foreach (var g in f.Gpus)
            {
                if (g.Generico) { generico = true; det.Add(Loc.T("{0}: driver genérico do Windows", g.Nome)); continue; }
                if (g.DataDriver is DateTime dd)
                {
                    int meses = (int)Math.Floor((f.AgoraUtc - dd).TotalDays / 30.4);
                    if (meses > LimiteMesesDriver) velho = true;
                    det.Add(Loc.T("{0}: versão {1}, de {2} (cerca de {3} meses)", g.Nome, g.Versao, dd.ToString("yyyy-MM", CultureInfo.InvariantCulture), Math.Max(0, meses)));
                }
                else det.Add(Loc.T("{0}: versão {1} (data indisponível)", g.Nome, g.Versao));
            }
            var nivel = generico ? Problema : velho ? Atencao : Ok;
            Add("gpu_driver", tGpu, f.Gpus.Count == 1 ? f.Gpus[0].Nome : Loc.T("{0} GPUs", f.Gpus.Count), nivel,
                generico ? Loc.T("O Windows está usando o driver genérico de vídeo (Basic Display): sem aceleração de GPU. Instale o driver do fabricante.")
                : velho ? Loc.T("O driver tem mais de 12 meses. Atualizar nem sempre melhora o desempenho (às vezes piora): só vale se um jogo novo pede ou se há um bug conhecido. Baixe sempre do site do fabricante.")
                : Loc.T("Driver de vídeo com menos de 12 meses."),
                det);
        }

        // ---- disco do sistema ----
        var tDisco = Loc.T("Espaço livre no disco do sistema");
        if (f.DiscoSistema is null) Falta(tDisco);
        else
        {
            var dsk = f.DiscoSistema;
            double pct = dsk.TotalGb > 0 ? dsk.LivreGb / dsk.TotalGb * 100.0 : 0;
            var nivel = pct < 5 || dsk.LivreGb < 8 ? Problema : pct < 10 || dsk.LivreGb < 20 ? Atencao : Ok;
            Add("disco", tDisco, Loc.T("{0:0} GB livres de {1:0} GB ({2:0}%)", dsk.LivreGb, dsk.TotalGb, pct), nivel,
                nivel == Ok ? Loc.T("Espaço suficiente para o Windows (arquivo de paginação, atualizações e cache de shaders).")
                    : Loc.T("Pouco espaço livre prejudica o arquivo de paginação, as atualizações e o cache de shaders e, em SSD, reduz a velocidade. Libere espaço (veja Ferramentas / Limpeza)."),
                null, nivel == Ok ? null : new DiagAcao(null, null, null, "nenhuma", Loc.T("A seção Ferramentas / Limpeza mede e limpa caches seguros."), "diag"));
        }

        // ---- temperatura e clock (só se disponíveis sem driver) ----
        if (f.TemperaturaC is not null || f.ClockMaxMhz is > 0)
        {
            var partes = new List<string>();
            if (f.TemperaturaC is double tc) partes.Add(Loc.T("{0:0} °C", tc));
            if (f.ClockMaxMhz is > 0 && f.ClockAtualMhz is not null) partes.Add(Loc.T("clock {0:0} / {1:0} MHz", f.ClockAtualMhz, f.ClockMaxMhz));
            var nivel = f.TemperaturaC >= 90 ? Problema : f.TemperaturaC >= 80 ? Atencao : Ok;
            Add("termico", Loc.T("Temperatura e clock da CPU"), string.Join(" | ", partes), nivel,
                Loc.T("Lido sem driver extra; em repouso o clock atual costuma ficar bem abaixo do máximo, e isso é normal. Temperatura alta sob carga causa throttling: confira refrigeração e poeira."));
        }

        var ordenados = achados.OrderBy(a => Gravidade(a.Nivel)).ToList();
        int ok = ordenados.Count(a => a.Nivel == Ok), at = ordenados.Count(a => a.Nivel == Atencao), pr = ordenados.Count(a => a.Nivel == Problema);
        return new RelatorioDiagnostico(f.AgoraUtc, ambiente, ordenados, new ResumoDiagnostico(ok, at, pr, at + pr), naoMedidos);
    }

    private static int Gravidade(string nivel) => nivel switch { Problema => 0, Atencao => 1, _ => 2 };

    private static string Ms(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    internal static string NomeDoPlano(string saida)
    {
        int a = saida.LastIndexOf('(');
        int b = saida.LastIndexOf(')');
        if (a >= 0 && b > a) return saida[(a + 1)..b].Trim();
        return Loc.T("plano personalizado");
    }

    private static string NomeAmigavelServico(string s) => s.ToLowerInvariant() switch
    {
        "wsearch" => Loc.T("Windows Search (indexação)"),
        "sysmain" => Loc.T("SysMain (Superfetch)"),
        "spooler" => Loc.T("Fila de impressão"),
        "diagtrack" => Loc.T("Telemetria do Windows (DiagTrack)"),
        "wersvc" => Loc.T("Relatório de erros do Windows"),
        "mapsbroker" => Loc.T("Mapas baixados"),
        _ => s
    };

    private static string RotuloClasse(string c) => c switch
    {
        ClassificacaoGanho.GanhoComprovado => Loc.T("ganho comprovado"),
        ClassificacaoGanho.Marginal => Loc.T("marginal"),
        ClassificacaoGanho.Placebo => Loc.T("placebo"),
        ClassificacaoGanho.RiscoSeguranca => Loc.T("risco de segurança"),
        _ => c
    };

    /// <summary>
    /// Decide o veredito de um ajuste do catálogo para um achado. Ordem: hardware incompatível, já aplicado, risco/anti-cheat,
    /// placebo, "só com sintoma" e, por fim, "aplicar". Placebo nunca vira "aplicar".
    /// </summary>
    private static DiagAcao? AcaoTweak(IReadOnlyDictionary<string, TweakRef> porId, string id, Modo modo)
    {
        if (!porId.TryGetValue(id, out var t)) return null;
        string v, texto;
        if (!t.Compativel) { v = "nao_ajuda"; texto = Loc.T("Não se aplica a este hardware ou versão do Windows: não vai ajudar aqui."); }
        else if (t.Estado == "Ativo") { v = "ja_aplicado"; texto = Loc.T("Já está aplicado: nada a fazer."); }
        else if (modo == Modo.JaOk) { v = "ja_aplicado"; texto = Loc.T("O seu sistema já está nesse estado: nada a fazer."); }
        else if (t.Classificacao == ClassificacaoGanho.RiscoSeguranca || t.BloqueadoAntiCheat)
        { v = "manual_risco"; texto = Loc.T("Reduz uma proteção do sistema ou é bloqueado pelo Modo Seguro Anti-Cheat. Não é recomendado como ganho: decisão manual sua."); }
        else if (t.Classificacao == ClassificacaoGanho.Placebo)
        { v = "nao_ajuda"; texto = Loc.T("Classificado como placebo: não vai melhorar o desempenho em jogos. Não recomendamos aplicar como ganho."); }
        else if (modo == Modo.Sintoma)
        { v = "so_com_sintomas"; texto = Loc.T("Só vale se você tem o sintoma descrito; sem ele, não vai ajudar. Classificação: {0}.", RotuloClasse(t.Classificacao)); }
        else { v = "aplicar"; texto = Loc.T("Pode ajudar (classificação: {0}). Reversível, com backup automático.", RotuloClasse(t.Classificacao)); }
        return new DiagAcao(t.Id, t.Titulo, t.Classificacao, v, texto, null);
    }
}
