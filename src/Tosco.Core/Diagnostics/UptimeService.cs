namespace Tosco.Core.Diagnostics;

/// <summary>Tempo desde a última inicialização do Windows e aviso de reinício quando passa de <see cref="LimiteDias"/> dias.</summary>
public sealed record UptimeInfo(double Dias, bool Longo, string Mensagem);

public static class UptimeService
{
    /// <summary>A partir de quantos dias ligado o Tosco sugere reiniciar.</summary>
    public const int LimiteDias = 7;

    public static UptimeInfo Avaliar(TimeSpan uptime)
    {
        var dias = Math.Max(0, uptime.TotalDays);
        bool longo = dias > LimiteDias;
        var msg = longo
            ? Loc.T("O PC está ligado há {0:0} dias sem reiniciar. Reiniciar é uma das causas reais de melhora percebida: libera memória acumulada, esvazia a Standby List e fecha processos antigos. Dica: com a Inicialização Rápida, 'Desligar' não reinicia o Windows por completo; use 'Reiniciar'.", Math.Floor(dias))
            : Loc.T("Tempo ligado dentro do esperado. Reiniciar de vez em quando continua sendo uma das melhorias reais e gratuitas, principalmente depois de muitos dias ligado.");
        return new UptimeInfo(Math.Round(dias, 1), longo, msg);
    }

    /// <summary>Uptime atual (contador de tempo desde o boot do Windows).</summary>
    public static UptimeInfo Atual() => Avaliar(TimeSpan.FromMilliseconds(Environment.TickCount64));
}
