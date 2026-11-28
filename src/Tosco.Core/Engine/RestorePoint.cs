using System.Text;

namespace Tosco.Core.Engine;

public sealed record RestorePointResult(bool Ok, string Mensagem);

/// <summary>
/// Criação do ponto de restauração do Windows. O script PowerShell é enviado via -EncodedCommand (UTF-16LE em Base64),
/// o que elimina qualquer problema de aspas/escape ao aninhar o script na linha de comando.
/// </summary>
public static class RestorePoint
{
    public const string TokenOk = "TOSCO_OK";
    public const string TokenSemMudanca = "TOSCO_SEM_NOVO_PONTO";
    public const string TokenErro = "TOSCO_ERRO:";

    public const string Script = @"
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
$drive = $env:SystemDrive + '\'
$chave = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
$nome = 'SystemRestorePointCreationFrequency'
$antigo = $null
try { $antigo = (Get-ItemProperty -Path $chave -Name $nome -ErrorAction Stop).$nome } catch { $antigo = $null }
try {
    Enable-ComputerRestore -Drive $drive
    Set-ItemProperty -Path $chave -Name $nome -Value 0 -Type DWord
    $antes = 0
    try { $u = Get-ComputerRestorePoint | Sort-Object SequenceNumber | Select-Object -Last 1; if ($u) { $antes = [int]$u.SequenceNumber } } catch { $antes = 0 }
    Checkpoint-Computer -Description 'Tosco - antes das otimizacoes' -RestorePointType MODIFY_SETTINGS
    $depois = 0
    try { $u = Get-ComputerRestorePoint | Sort-Object SequenceNumber | Select-Object -Last 1; if ($u) { $depois = [int]$u.SequenceNumber } } catch { $depois = 0 }
    if ($depois -gt $antes) { Write-Output 'TOSCO_OK' } else { Write-Output 'TOSCO_SEM_NOVO_PONTO' }
}
catch {
    Write-Output ('TOSCO_ERRO: ' + $_.Exception.Message)
    $global:codigo = 1
}
finally {
    try {
        if ($null -eq $antigo) { Remove-ItemProperty -Path $chave -Name $nome -ErrorAction SilentlyContinue }
        else { Set-ItemProperty -Path $chave -Name $nome -Value $antigo -Type DWord }
    } catch { }
}
if ($global:codigo) { exit $global:codigo }
";

    public static string Encode(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

    public static string Argumentos() => "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Encode(Script);

    public static RestorePointResult Criar(ICommandRunner runner)
    {
        var r = runner.Run("powershell", Argumentos());
        return Interpretar(r);
    }

    public static RestorePointResult Interpretar(CommandResult r)
    {
        var saida = (r.StdOut ?? "").Trim();
        var err = (r.StdErr ?? "").Trim();
        if (r.Ok && saida.Contains(TokenOk, StringComparison.Ordinal))
            return new(true, Loc.T("Ponto de restauração criado com sucesso."));
        if (r.Ok && saida.Contains(TokenSemMudanca, StringComparison.Ordinal))
            return new(false, Loc.T("O Windows não criou um novo ponto de restauração (limite de 1 ponto a cada 24 horas ou proteção do sistema indisponível). Já existe um ponto recente: você pode usá-lo para reverter."));
        if (r.ExitCode == -1 && err == "timeout")
            return new(false, Loc.T("Tempo esgotado ao criar o ponto de restauração. Tente novamente em alguns instantes."));

        var detalhe = saida;
        var i = detalhe.IndexOf(TokenErro, StringComparison.Ordinal);
        if (i >= 0) detalhe = detalhe[(i + TokenErro.Length)..].Trim();
        if (detalhe.Length == 0) detalhe = err;
        var baixo = detalhe.ToLowerInvariant();
        if (baixo.Contains("1440") || baixo.Contains("24 horas") || baixo.Contains("24 hours"))
            return new(false, Loc.T("O Windows só permite um ponto de restauração a cada 24 horas e já existe um recente. Tente novamente mais tarde."));
        if (baixo.Contains("desativad") || baixo.Contains("disabled") || baixo.Contains("shadow") || baixo.Contains("vss"))
            return new(false, Loc.T("A Proteção do Sistema está desativada ou indisponível na unidade do Windows e não pôde ser habilitada automaticamente. Ative em Propriedades do Sistema > Proteção do Sistema. Detalhe: ") + detalhe);
        return new(false, Loc.T("Falha ao criar o ponto de restauração: ") + (detalhe.Length > 0 ? detalhe : Loc.T("erro desconhecido (execute o Tosco como administrador).")));
    }
}
