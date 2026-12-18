namespace Tosco.Core.Measure;

public sealed record ComparacaoItem(
    string Id, string Nome, string Descricao, string Unidade, bool MenorMelhor,
    double Antes, double Depois, double Delta, double? DeltaPct, double Margem, string Veredito);

public sealed record Comparacao(
    string AntesId, string DepoisId, string RotuloAntes, string RotuloDepois, DateTime DataAntes, DateTime DataDepois,
    List<ComparacaoItem> Itens, int Melhorou, int Piorou, int DentroDaMargem, string Conclusao, List<string> Avisos);

/// <summary>
/// Compara duas medições com honestidade estatística: uma variação só conta como melhora/piora quando passa da margem de erro
/// (IC 95% pelo erro por blocos das duas medições, com piso de 2% do valor). Abaixo disso o veredito é "dentro da margem de erro".
/// Métricas informativas (deriva) e métricas com poucas amostras nunca recebem veredito de melhora/piora.
/// </summary>
public static class ComparadorMedicoes
{
    public const string Melhorou = "melhorou";
    public const string Piorou = "piorou";
    public const string DentroDaMargem = "dentro_da_margem";
    public const string Informativo = "informativo";
    /// <summary>Piso da margem: variações menores que 2% do valor nunca são significativas, mesmo com amostras muito regulares.</summary>
    public const double PisoRelativo = 0.02;

    public static double Margem(MetricaValor a, MetricaValor d)
    {
        double ea = a.Erro ?? 0, ed = d.Erro ?? 0;
        double ic = Estatisticas.T95Blocos5 * Math.Sqrt(ea * ea + ed * ed);
        double piso = PisoRelativo * Math.Max(Math.Abs(a.Valor), Math.Abs(d.Valor));
        return Math.Max(ic, piso);
    }

    public static Comparacao Comparar(Medicao antes, Medicao depois)
    {
        var itens = new List<ComparacaoItem>();
        foreach (var meta in Metricas.Todas)
        {
            var a = antes.Metrica(meta.Id);
            var d = depois.Metrica(meta.Id);
            if (a is null || d is null) continue;
            double delta = d.Valor - a.Valor;
            double? pct = a.Valor != 0 ? delta / Math.Abs(a.Valor) * 100.0 : null;
            double margem = Margem(a, d);
            string veredito;
            if (!meta.Comparavel || a.Erro is null || d.Erro is null) veredito = Informativo;
            else if (Math.Abs(delta) <= margem) veredito = DentroDaMargem;
            else veredito = (delta < 0) == meta.MenorMelhor ? Melhorou : Piorou;
            itens.Add(new ComparacaoItem(meta.Id, Loc.Traduzir(meta.NomePt, Loc.Lang), Loc.Traduzir(meta.DescricaoPt, Loc.Lang), meta.Unidade, meta.MenorMelhor,
                a.Valor, d.Valor, delta, pct, margem, veredito));
        }

        int mel = itens.Count(i => i.Veredito == Melhorou);
        int pio = itens.Count(i => i.Veredito == Piorou);
        int dentro = itens.Count(i => i.Veredito == DentroDaMargem);

        string conclusao;
        if (mel > 0 && pio == 0) conclusao = Loc.T("Houve melhora fora da margem de erro em {0} métrica(s) e nenhuma piora. Repita o teste 3 vezes para confirmar que não foi acaso.", mel);
        else if (pio > 0 && mel == 0) conclusao = Loc.T("Houve piora fora da margem de erro em {0} métrica(s) e nenhuma melhora. Repita o teste 3 vezes (feche outros programas) antes de concluir; se persistir, reverta o ajuste.", pio);
        else if (mel > 0 && pio > 0) conclusao = Loc.T("Resultado misto: {0} métrica(s) melhoraram e {1} pioraram fora da margem de erro. Repita o teste 3 vezes antes de concluir.", mel, pio);
        else conclusao = Loc.T("Todas as variações ficaram dentro da margem de erro: não há evidência de mudança real na latência do sistema. Isso é um resultado válido (nem todo ajuste muda isso). Repita o teste 3 vezes para ter certeza.");

        var avisos = new List<string>();
        if (antes.TweaksAtivos is int ta && depois.TweaksAtivos is int td)
        {
            if (ta == td) avisos.Add(Loc.T("O número de ajustes ativos é o mesmo nas duas medições ({0}): se nada foi aplicado entre elas, qualquer diferença é só ruído.", ta));
            else avisos.Add(Loc.T("Ajustes ativos mudaram de {0} para {1} entre as medições.", ta, td));
        }
        if (antes.WindowsBuild != depois.WindowsBuild) avisos.Add(Loc.T("As duas medições foram feitas em builds diferentes do Windows ({0} e {1}): a comparação perde valor.", antes.WindowsBuild, depois.WindowsBuild));
        if (depois.DataUtc < antes.DataUtc) avisos.Add(Loc.T("A medição 'depois' é mais antiga que a 'antes'. Confira a ordem."));
        avisos.Add(Loc.T("Este teste mede latência do sistema (agendador, chamadas de sistema, CPU, memória). Ele NÃO mede FPS nem frametime de jogo: para isso use CapFrameX ou PresentMon."));

        return new Comparacao(antes.Id, depois.Id, antes.Rotulo, depois.Rotulo, antes.DataUtc, depois.DataUtc, itens, mel, pio, dentro, conclusao, avisos);
    }

    /// <summary>Observações sobre uma medição isolada (timer padrão, indício de throttling).</summary>
    public static List<string> Notas(Medicao m)
    {
        var notas = new List<string>();
        var sleep = m.Metrica(Metricas.SleepMediana);
        if (sleep is not null && sleep.Valor >= 10)
            notas.Add(Loc.T("O timer estava no padrão do Windows (cerca de 15,6 ms): Sleep(1) durou perto disso. É normal em repouso; jogos costumam pedir 1 ms ou menos por conta própria."));
        var cpu = m.Metrica(Metricas.CpuDeriva);
        var mem = m.Metrica(Metricas.MemDeriva);
        if ((cpu is not null && cpu.Valor >= 10) || (mem is not null && mem.Valor >= 10))
            notas.Add(Loc.T("A CPU ou a memória ficaram mais lentas ao longo do teste (acima de 10%): possível limite térmico ou de energia, ou outro programa competindo."));
        if (m.Metricas.Any(x => x.Erro is null && Metricas.Meta(x.Id)?.Comparavel == true))
            notas.Add(Loc.T("Algumas métricas tiveram poucas amostras para estimar a margem de erro."));
        return notas;
    }
}
