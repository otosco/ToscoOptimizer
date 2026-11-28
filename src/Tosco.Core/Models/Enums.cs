namespace Tosco.Core.Models;

public enum TweakState
{
    /// <summary>Todas as condições de verificação batem com o Windows real.</summary>
    Ativo,
    /// <summary>Nenhuma condição bate.</summary>
    Inativo,
    /// <summary>Algumas condições batem, outras não.</summary>
    Parcial,
    /// <summary>Não foi possível ler (ex.: placa de rede sem a propriedade).</summary>
    NaoAplicavel
}

public static class Risco
{
    public const string Seguro = "seguro";
    public const string Moderado = "moderado";
    public const string Avancado = "avancado";
    public static readonly string[] Validos = { Seguro, Moderado, Avancado };
}

/// <summary>
/// Classificação honesta do efeito do ajuste sobre o desempenho em jogos.
/// ganho_comprovado: efeito confirmado por documentação do fornecedor ou medição reproduzível, no cenário descrito.
/// marginal: melhora real porém pequena ou condicional (desempenho, latência, estabilidade).
/// placebo: sem melhora mensurável de desempenho em jogo; o benefício, se houver, é privacidade, limpeza ou conveniência.
/// risco_seguranca: reduz uma proteção do sistema em troca de um ganho eventual.
/// </summary>
public static class ClassificacaoGanho
{
    public const string GanhoComprovado = "ganho_comprovado";
    public const string Marginal = "marginal";
    public const string Placebo = "placebo";
    public const string RiscoSeguranca = "risco_seguranca";
    public static readonly string[] Validas = { GanhoComprovado, Marginal, Placebo, RiscoSeguranca };

    /// <summary>Maior ganho percentual de FPS médio que a classificação admite declarar em metricas.fps_medio.</summary>
    public static double? TetoFpsPercentual(string? c) => c switch
    {
        Placebo => 1.0,
        Marginal => 5.0,
        _ => null
    };
}
