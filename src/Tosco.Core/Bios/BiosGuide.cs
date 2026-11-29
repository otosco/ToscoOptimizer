using System.Globalization;
using System.Text.Json.Serialization;

namespace Tosco.Core.Bios;

/// <summary>Módulo de memória (sem serial): velocidades que o Windows enxerga via SMBIOS.</summary>
public sealed record ModuloMemoria(int SpeedMhz, int ConfiguradoMhz, int SmbiosTipo);

public sealed record BiosInfo(string Fabricante, string Versao, DateTime? Data);
public sealed record PlacaInfo(string Fabricante, string Modelo);
public sealed record TpmInfo(bool Presente, bool? Ativo, string Versao);
public sealed record GpuInfoBios(string Nome, int? VramMb, int? Bar1Mb);

/// <summary>Fonte de dados SOMENTE LEITURA sobre o firmware (WMI/registro/nvidia-smi). Fakes nos testes.</summary>
public interface IBiosSource
{
    BiosInfo? LerBios();
    PlacaInfo? LerPlaca();
    IReadOnlyList<ModuloMemoria> LerMemoria();
    /// <summary>"uefi" | "legacy" | null (desconhecido)</summary>
    string? LerModoBoot();
    bool? LerSecureBoot();
    TpmInfo? LerTpm();
    bool? LerVirtualizacaoFirmware();
    bool? LerHypervisorPresente();
    string? LerCpu();
    IReadOnlyList<GpuInfoBios> LerGpus();
}

public static class BiosStatus
{
    public const string Ativo = "ativo";
    public const string Desativado = "desativado";
    public const string Indeterminado = "indeterminado";
    public const string Info = "info";
}

public sealed class BiosGuideItem
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; init; } = "";
    [JsonPropertyName("status")] public string Status { get; init; } = BiosStatus.Info;
    [JsonPropertyName("valor")] public string Valor { get; init; } = "";
    [JsonPropertyName("resumo")] public string Resumo { get; init; } = "";
    [JsonPropertyName("significado")] public string Significado { get; init; } = "";
    [JsonPropertyName("onde")] public string Onde { get; init; } = "";
    [JsonPropertyName("ganho")] public string Ganho { get; init; } = "";
    [JsonPropertyName("risco")] public string Risco { get; init; } = "";
}

public sealed class BiosGuideReport
{
    [JsonPropertyName("somente_leitura")] public bool SomenteLeitura => true;
    [JsonPropertyName("itens")] public List<BiosGuideItem> Itens { get; init; } = new();
}

/// <summary>Analisa o que o Windows consegue ver do firmware. Nunca escreve na BIOS/UEFI.</summary>
public static class BiosGuide
{
    public static BiosGuideReport Analisar(IBiosSource src, DateTime? agora = null)
    {
        var r = new BiosGuideReport();
        r.Itens.Add(Xmp(Seguro(() => src.LerMemoria()) ?? Array.Empty<ModuloMemoria>()));
        r.Itens.Add(Rebar(Seguro(() => src.LerGpus()) ?? Array.Empty<GpuInfoBios>()));
        r.Itens.Add(Bios(Seguro(src.LerBios), agora ?? DateTime.Now));
        r.Itens.Add(Placa(Seguro(src.LerPlaca)));
        r.Itens.Add(Boot(Seguro(src.LerModoBoot)));
        r.Itens.Add(SecureBoot(Seguro(src.LerSecureBoot)));
        r.Itens.Add(Tpm(Seguro(src.LerTpm)));
        r.Itens.Add(Virtualizacao(Seguro(src.LerVirtualizacaoFirmware), Seguro(src.LerHypervisorPresente)));
        r.Itens.Add(Cpu(Seguro(src.LerCpu)));
        r.Itens.Add(Gpu(Seguro(() => src.LerGpus()) ?? Array.Empty<GpuInfoBios>()));
        return r;
    }

    private static T? Seguro<T>(Func<T?> f) { try { return f(); } catch { return default; } }

    private static int TetoJedec(int tipo) => tipo switch { 24 => 1866, 26 => 3200, 34 => 5600, _ => 0 };

    internal static string StatusXmp(IReadOnlyList<ModuloMemoria> mods, out int nominal, out int configurado)
    {
        nominal = mods.Count == 0 ? 0 : mods.Max(m => m.SpeedMhz);
        configurado = mods.Count == 0 ? 0 : mods.Max(m => m.ConfiguradoMhz);
        if (nominal <= 0 || configurado <= 0) return BiosStatus.Indeterminado;
        if (configurado * 1.05 < nominal) return BiosStatus.Desativado;
        var teto = TetoJedec(mods.Max(m => m.SmbiosTipo));
        if (teto > 0 && configurado > teto) return BiosStatus.Ativo;
        return BiosStatus.Indeterminado;
    }

    private static BiosGuideItem Xmp(IReadOnlyList<ModuloMemoria> mods)
    {
        var st = StatusXmp(mods, out var nom, out var cfg);
        var valor = nom > 0 && cfg > 0 ? Loc.T("{0} MHz configurado / {1} MHz nominal (SPD)", cfg, nom) : Loc.T("sem dados");
        var resumo = st switch
        {
            BiosStatus.Ativo => Loc.T("Provavelmente ATIVO: a RAM roda acima do máximo padrão JEDEC."),
            BiosStatus.Desativado => Loc.T("Provavelmente DESATIVADO: a RAM roda abaixo da velocidade que o módulo declara."),
            _ => Loc.T("Não foi possível determinar: o Windows não distingue um perfil JEDEC de um XMP/EXPO ativo neste caso.")
        };
        return new BiosGuideItem
        {
            Id = "xmp", Titulo = Loc.T("XMP / EXPO / DOCP (perfil de memória)"), Status = st, Valor = valor, Resumo = resumo,
            Significado = Loc.T("Sem o perfil, a BIOS sobe a RAM na velocidade segura de fábrica (JEDEC), bem abaixo da anunciada na caixa."),
            Onde = Loc.T("Costuma ficar em Ai Tweaker/Extreme Tweaker (ASUS), OC/Settings (MSI), Tweaker (Gigabyte) ou OC Tweaker (ASRock): escolha o perfil XMP, DOCP ou EXPO."),
            Ganho = Loc.T("Ganho real e comprovado, principalmente em 1% lows e em CPUs AMD Ryzen; é a mudança de BIOS com melhor custo-benefício."),
            Risco = Loc.T("Baixo: o perfil é certificado pelo fabricante do kit, mas a combinação RAM/placa pode exigir atualização de BIOS ou não dar boot (a placa volta ao padrão sozinha).")
        };
    }

    private static BiosGuideItem Rebar(IReadOnlyList<GpuInfoBios> gpus)
    {
        var nv = gpus.FirstOrDefault(g => g.Bar1Mb.HasValue && g.VramMb.HasValue && g.VramMb > 0);
        string st = BiosStatus.Indeterminado, resumo, valor = Loc.T("sem dados");
        if (nv != null)
        {
            var bar = nv.Bar1Mb!.Value; var vram = nv.VramMb!.Value;
            valor = Loc.T("BAR1 {0} MB / VRAM {1} MB", bar, vram);
            if (bar >= vram * 0.9) { st = BiosStatus.Ativo; resumo = Loc.T("Provavelmente ATIVO: a janela BAR1 da GPU NVIDIA cobre a VRAM inteira."); }
            else if (bar <= 512) { st = BiosStatus.Desativado; resumo = Loc.T("Provavelmente DESATIVADO: a janela BAR1 está no tamanho clássico de 256 MB (a GPU ou o driver também podem não suportar)."); }
            else resumo = Loc.T("Não foi possível determinar: a janela BAR1 tem um tamanho intermediário.");
        }
        else resumo = Loc.T("Não detectável pelo Windows neste equipamento: confira na BIOS (Above 4G Decoding e Resizable BAR) e em Informações do Sistema do Painel NVIDIA ou no AMD Software.");
        return new BiosGuideItem
        {
            Id = "rebar", Titulo = Loc.T("Resizable BAR / Above 4G Decoding"), Status = st, Valor = valor, Resumo = resumo,
            Significado = Loc.T("Deixa a CPU acessar toda a VRAM da GPU de uma vez, em vez de blocos de 256 MB."),
            Onde = Loc.T("Em Advanced > PCI Subsystem Settings (ou Boot/PCIe): ative Above 4G Decoding e depois Re-Size BAR Support; no AMD aparece também como Smart Access Memory."),
            Ganho = Loc.T("Varia por jogo: de nenhum até alguns por cento de FPS; raramente piora. Requer GPU, driver e BIOS compatíveis."),
            Risco = Loc.T("Baixo, mas exige boot em UEFI com CSM desligado; em placas antigas, atualize a BIOS antes.")
        };
    }

    private static BiosGuideItem Bios(BiosInfo? b, DateTime agora)
    {
        var valor = b is null ? Loc.T("sem dados") : $"{b.Fabricante} {b.Versao}" + (b.Data is { } d ? " (" + d.ToString("d", Loc.Cultura) + ")" : "");
        string st = BiosStatus.Info, resumo;
        if (b?.Data is { } dt && (agora - dt).TotalDays > 730)
        { st = BiosStatus.Indeterminado; resumo = Loc.T("A BIOS tem mais de 2 anos: veja no site do fabricante da placa se há atualização relevante."); }
        else resumo = b is null ? Loc.T("Não foi possível ler a BIOS.") : Loc.T("Versão e data lidas do firmware (serial não é lido).");
        return new BiosGuideItem
        {
            Id = "bios", Titulo = Loc.T("Versão da BIOS"), Status = st, Valor = valor, Resumo = resumo,
            Significado = Loc.T("Atualizações trazem microcódigo, compatibilidade de memória e correções de estabilidade."),
            Onde = Loc.T("Pelo utilitário do próprio fabricante na BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash) ou Flashback pelo pendrive."),
            Ganho = Loc.T("Só vale a pena para corrigir problema conhecido ou habilitar suporte (memória, CPU nova, Resizable BAR); não aumenta FPS por si."),
            Risco = Loc.T("Médio a alto: falta de energia durante a gravação pode inutilizar a placa. Use no-break ou energia estável e anote seus valores antes.")
        };
    }

    private static BiosGuideItem Placa(PlacaInfo? p) => new()
    {
        Id = "placa", Titulo = Loc.T("Placa-mãe"), Status = BiosStatus.Info,
        Valor = p is null ? Loc.T("sem dados") : $"{p.Fabricante} {p.Modelo}".Trim(),
        Resumo = Loc.T("Fabricante e modelo lidos do SMBIOS (sem número de série)."),
        Significado = Loc.T("O fabricante define os nomes e os menus da BIOS, por isso os nomes das opções variam."),
        Onde = Loc.T("Aperte Del ou F2 ao ligar o PC; o modo avançado costuma abrir com F7."),
        Ganho = Loc.T("Informativo: não há ganho em si."),
        Risco = Loc.T("Nenhum.")
    };

    private static BiosGuideItem Boot(string? modo)
    {
        var st = modo switch { "uefi" => BiosStatus.Ativo, "legacy" => BiosStatus.Desativado, _ => BiosStatus.Indeterminado };
        return new BiosGuideItem
        {
            Id = "boot", Titulo = Loc.T("Modo de boot (UEFI x Legacy)"), Status = st,
            Valor = modo switch { "uefi" => "UEFI", "legacy" => "Legacy/CSM", _ => Loc.T("sem dados") },
            Resumo = modo switch
            {
                "uefi" => Loc.T("Windows iniciado em UEFI: correto para Windows 11, Secure Boot e Resizable BAR."),
                "legacy" => Loc.T("Windows iniciado em Legacy/CSM: Secure Boot e Resizable BAR não funcionam assim."),
                _ => Loc.T("Não foi possível determinar o modo de boot.")
            },
            Significado = Loc.T("UEFI é o firmware moderno; Legacy (CSM) emula a BIOS antiga e usa disco MBR."),
            Onde = Loc.T("Em Boot: CSM / Launch CSM e Boot Mode."),
            Ganho = Loc.T("Não muda FPS, mas é pré-requisito de Secure Boot, TPM do Windows 11 e Resizable BAR."),
            Risco = Loc.T("Alto se mexer sem converter o disco (MBR para GPT): o Windows pode deixar de iniciar.")
        };
    }

    private static BiosGuideItem SecureBoot(bool? sb) => new()
    {
        Id = "secureboot", Titulo = Loc.T("Secure Boot (informativo)"),
        Status = sb switch { true => BiosStatus.Ativo, false => BiosStatus.Desativado, _ => BiosStatus.Indeterminado },
        Valor = sb switch { true => Loc.T("ligado"), false => Loc.T("desligado"), _ => Loc.T("sem dados") },
        Resumo = sb switch
        {
            true => Loc.T("Secure Boot ligado."),
            false => Loc.T("Secure Boot desligado ou indisponível: o Vanguard (Valorant) no Windows 11 exige ligado."),
            _ => Loc.T("Não foi possível ler o Secure Boot.")
        },
        Significado = Loc.T("Só permite iniciar sistemas com assinatura confiável."),
        Onde = Loc.T("Em Boot ou Security > Secure Boot; exige UEFI com CSM desligado."),
        Ganho = Loc.T("Nenhum em FPS. Serve para segurança e para anti-cheats como o Vanguard."),
        Risco = Loc.T("Baixo ao ligar; desligar pode impedir de jogar títulos com anti-cheat.")
    };

    private static BiosGuideItem Tpm(TpmInfo? t) => new()
    {
        Id = "tpm", Titulo = Loc.T("TPM (informativo)"),
        Status = t is null ? BiosStatus.Indeterminado : t.Presente && t.Ativo != false ? BiosStatus.Ativo : BiosStatus.Desativado,
        Valor = t is null ? Loc.T("sem dados") : t.Presente ? "TPM " + t.Versao : Loc.T("ausente"),
        Resumo = t is null ? Loc.T("Não foi possível ler o TPM (pode exigir administrador).")
            : t.Presente ? Loc.T("TPM presente.") : Loc.T("TPM ausente ou desligado: no Windows 11 e no Vanguard ligue Intel PTT ou AMD fTPM."),
        Significado = Loc.T("Chip (ou firmware) que guarda chaves de segurança; o Windows 11 exige a versão 2.0."),
        Onde = Loc.T("Em Security/Advanced: Intel PTT, AMD fTPM ou Security Device Support."),
        Ganho = Loc.T("Nenhum em FPS. Alguns anti-cheats exigem."),
        Risco = Loc.T("Baixo ao ligar; limpar o TPM apaga chaves (BitLocker): nunca limpe sem a chave de recuperação.")
    };

    private static BiosGuideItem Virtualizacao(bool? fw, bool? hv)
    {
        var st = hv == true || fw == true ? BiosStatus.Ativo : fw == false ? BiosStatus.Desativado : BiosStatus.Indeterminado;
        return new BiosGuideItem
        {
            Id = "virtualizacao", Titulo = Loc.T("Virtualização (VT-x / AMD-V)"), Status = st,
            Valor = st switch { BiosStatus.Ativo => Loc.T("ligada"), BiosStatus.Desativado => Loc.T("desligada"), _ => Loc.T("sem dados") },
            Resumo = hv == true ? Loc.T("Um hipervisor está em execução, então a virtualização está ligada.")
                : fw == true ? Loc.T("Virtualização habilitada no firmware.")
                : fw == false ? Loc.T("Virtualização desabilitada no firmware (ou a CPU não suporta).")
                : Loc.T("Não foi possível ler a virtualização."),
            Significado = Loc.T("Necessária para WSL, Hyper-V, emuladores Android e o isolamento de núcleo do Windows."),
            Onde = Loc.T("Em Advanced > CPU Configuration: Intel Virtualization Technology ou SVM Mode (AMD)."),
            Ganho = Loc.T("Nenhum em FPS; só habilita recursos."),
            Risco = Loc.T("Baixo. Com isolamento de núcleo (VBS) ativo no Windows alguns jogos perdem poucos por cento de FPS.")
        };
    }

    private static BiosGuideItem Cpu(string? cpu) => new()
    {
        Id = "cpu", Titulo = Loc.T("Processador"), Status = BiosStatus.Info, Valor = string.IsNullOrWhiteSpace(cpu) ? Loc.T("sem dados") : cpu!.Trim(),
        Resumo = Loc.T("Modelo lido do Windows."),
        Significado = Loc.T("Define quais opções existem (PBO e Curve Optimizer no AMD, Turbo e limites de potência no Intel)."),
        Onde = Loc.T("Em Advanced > CPU Configuration e em AI Tweaker/OC."),
        Ganho = Loc.T("Informativo."),
        Risco = Loc.T("Nenhum.")
    };

    private static BiosGuideItem Gpu(IReadOnlyList<GpuInfoBios> gpus) => new()
    {
        Id = "gpu", Titulo = Loc.T("Placa de vídeo"), Status = BiosStatus.Info,
        Valor = gpus.Count == 0 ? Loc.T("sem dados") : string.Join(" + ", gpus.Select(g => g.Nome + (g.VramMb is { } v ? $" ({v} MB)" : ""))),
        Resumo = Loc.T("Modelos lidos do Windows; a VRAM só é lida em GPUs NVIDIA."),
        Significado = Loc.T("Relevante para Resizable BAR e para a saída de vídeo principal."),
        Onde = Loc.T("Em Advanced > PCI Subsystem e em Initial Display Output."),
        Ganho = Loc.T("Informativo."),
        Risco = Loc.T("Nenhum.")
    };
}
