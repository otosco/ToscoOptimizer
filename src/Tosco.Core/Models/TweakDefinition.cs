using System.Text.Json.Serialization;

namespace Tosco.Core.Models;

/// <summary>Métricas de ganho esperado, uma por eixo de desempenho (texto honesto, sem promessas irreais).</summary>
public sealed class TweakMetricas
{
    [JsonPropertyName("fps_medio")] public string FpsMedio { get; set; } = "";
    [JsonPropertyName("fps_1_low")] public string Fps1Low { get; set; } = "";
    [JsonPropertyName("input_lag")] public string InputLag { get; set; } = "";
    [JsonPropertyName("rede_ping")] public string RedePing { get; set; } = "";
    [JsonPropertyName("ram_cpu")] public string RamCpu { get; set; } = "";
}

/// <summary>
/// Ação declarativa. Tipos suportados: registry, service, bcdedit, powercfg, nic_property, nvapi_drs (setting DRS do driver NVIDIA).
/// Também usada em "verificar" (condição esperada) e "reverter" (valor padrão de fallback).
/// </summary>
public sealed class TweakAction
{
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "";

    // registry
    [JsonPropertyName("hive")] public string? Hive { get; set; }
    [JsonPropertyName("caminho")] public string? Caminho { get; set; }
    [JsonPropertyName("nome")] public string? Nome { get; set; }
    [JsonPropertyName("valor_tipo")] public string? ValorTipo { get; set; }

    // service: nome = nome do serviço, inicio = auto | manual | disabled
    [JsonPropertyName("inicio")] public string? Inicio { get; set; }

    // bcdedit: configuracao ; nic_property: palavra_chave ; powercfg: subgrupo + configuracao
    [JsonPropertyName("configuracao")] public string? Configuracao { get; set; }
    [JsonPropertyName("subgrupo")] public string? Subgrupo { get; set; }
    [JsonPropertyName("palavra_chave")] public string? PalavraChave { get; set; }

    /// <summary>Valor alvo (string; números são aceitos em JSON e convertidos).</summary>
    [JsonPropertyName("valor")] [JsonConverter(typeof(FlexibleStringConverter))] public string? Valor { get; set; }

    /// <summary>Em "verificar"/"reverter": true significa que o valor deve estar ausente / ser removido.</summary>
    [JsonPropertyName("ausente")] public bool Ausente { get; set; }
}

public sealed class TweakDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("categoria")] public string Categoria { get; set; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    /// <summary>seguro | moderado | avancado</summary>
    [JsonPropertyName("risco")] public string Risco { get; set; } = "";
    [JsonPropertyName("anticheat_safe")] public bool? AnticheatSafe { get; set; }
    /// <summary>ganho_comprovado | marginal | placebo | risco_seguranca (obrigatório).</summary>
    [JsonPropertyName("classificacao")] public string Classificacao { get; set; } = "";
    [JsonPropertyName("justificativa_classificacao")] public string JustificativaClassificacao { get; set; } = "";
    [JsonPropertyName("hardware")] public List<string> Hardware { get; set; } = new();
    [JsonPropertyName("build_minimo")] public int? BuildMinimo { get; set; }
    [JsonPropertyName("requer_reinicio")] public bool RequerReinicio { get; set; }
    /// <summary>true: a mudança só aparece após reiniciar o Explorer ou sair e entrar na conta (logoff); não exige reinício do PC.</summary>
    [JsonPropertyName("requer_logoff")] public bool RequerLogoff { get; set; }
    [JsonPropertyName("impacto_badge")] public string ImpactoBadge { get; set; } = "";
    [JsonPropertyName("metricas")] public TweakMetricas Metricas { get; set; } = new();
    [JsonPropertyName("o_que_faz")] public string OQueFaz { get; set; } = "";
    [JsonPropertyName("o_que_nao_faz")] public string OQueNaoFaz { get; set; } = "";
    [JsonPropertyName("ganho_real")] public string GanhoReal { get; set; } = "";
    [JsonPropertyName("quando_usar")] public string QuandoUsar { get; set; } = "";
    [JsonPropertyName("verificar")] public List<TweakAction> Verificar { get; set; } = new();
    [JsonPropertyName("aplicar")] public List<TweakAction> Aplicar { get; set; } = new();
    [JsonPropertyName("reverter")] public List<TweakAction> Reverter { get; set; } = new();

    /// <summary>Preenchido pelo carregador: true se veio de custom_tweaks.json.</summary>
    [JsonPropertyName("personalizado")] public bool Personalizado { get; set; }
}

public sealed class TweakCatalogFile
{
    [JsonPropertyName("tweaks")] public List<TweakDefinition> Tweaks { get; set; } = new();
}
