namespace Tosco.Core.Measure;

/// <summary>Resumo estatístico de uma série de amostras (todas na mesma unidade).</summary>
public sealed record ResumoEstatistico(int N, double Media, double Mediana, double P95, double P99, double Min, double Max, double Desvio);

/// <summary>Estatística pura (sem relógio, sem Windows): média, percentis e erro de medida por blocos. Totalmente testável.</summary>
public static class Estatisticas
{
    /// <summary>Valor crítico t de Student (95% bilateral) para 4 graus de liberdade (5 blocos).</summary>
    public const double T95Blocos5 = 2.776;

    public static ResumoEstatistico Resumir(IReadOnlyList<double> amostras)
    {
        if (amostras.Count == 0) return new(0, 0, 0, 0, 0, 0, 0, 0);
        var s = amostras.OrderBy(x => x).ToArray();
        double media = s.Average();
        double desvio = s.Length > 1 ? Math.Sqrt(s.Sum(x => (x - media) * (x - media)) / (s.Length - 1)) : 0;
        return new(s.Length, media, Percentil(s, 50), Percentil(s, 95), Percentil(s, 99), s[0], s[^1], desvio);
    }

    /// <summary>Percentil por interpolação linear (mesmo método padrão do NumPy). <paramref name="ordenado"/> deve estar em ordem crescente.</summary>
    public static double Percentil(IReadOnlyList<double> ordenado, double p)
    {
        if (ordenado.Count == 0) return 0;
        if (ordenado.Count == 1) return ordenado[0];
        p = Math.Clamp(p, 0, 100);
        double pos = (ordenado.Count - 1) * p / 100.0;
        int baixo = (int)Math.Floor(pos);
        int alto = Math.Min(baixo + 1, ordenado.Count - 1);
        return ordenado[baixo] + (ordenado[alto] - ordenado[baixo]) * (pos - baixo);
    }

    public static double Media(IReadOnlyList<double> v) => v.Count == 0 ? 0 : v.Average();

    public static double Mediana(IReadOnlyList<double> v) => Percentil(v.OrderBy(x => x).ToArray(), 50);

    public static double Desvio(IReadOnlyList<double> v)
    {
        if (v.Count < 2) return 0;
        double m = v.Average();
        return Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Count - 1));
    }

    /// <summary>
    /// Erro-padrão de uma métrica qualquer (média, p95, máximo...) pelo método dos blocos: a série (na ordem de coleta) é dividida em
    /// <paramref name="blocos"/> trechos contíguos, a métrica é calculada em cada um e o erro é desvio/raiz(blocos).
    /// Captura também a deriva ao longo do teste. Devolve null quando há poucas amostras para estimar (menos de 4 por bloco).
    /// </summary>
    public static double? ErroPorBlocos(IReadOnlyList<double> amostras, Func<IReadOnlyList<double>, double> metrica, int blocos = 5)
    {
        if (blocos < 2 || amostras.Count < blocos * 4) return null;
        int tam = amostras.Count / blocos;
        var valores = new List<double>(blocos);
        for (int b = 0; b < blocos; b++)
        {
            var parte = amostras.Skip(b * tam).Take(tam).ToArray();
            valores.Add(metrica(parte));
        }
        return Desvio(valores) / Math.Sqrt(blocos);
    }

    /// <summary>Média do último terço menos a do primeiro, em % da do primeiro (positivo = ficou maior/mais lento ao longo do tempo).</summary>
    public static double DerivaPercentual(IReadOnlyList<double> serie)
    {
        if (serie.Count < 6) return 0;
        int terco = serie.Count / 3;
        double ini = serie.Take(terco).Average();
        double fim = serie.Skip(serie.Count - terco).Average();
        return ini == 0 ? 0 : (fim - ini) / Math.Abs(ini) * 100.0;
    }
}
