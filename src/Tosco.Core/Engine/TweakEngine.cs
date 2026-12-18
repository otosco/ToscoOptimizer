using Tosco.Core.Backup;
using Tosco.Core.Models;
using Tosco.Core.Nvidia;

namespace Tosco.Core.Engine;

public sealed record ConditionResult(string Descricao, string Esperado, string Atual, bool Confere);

/// <summary>Uma alteração prevista pelo dry-run (valor atual -> valor alvo).</summary>
public sealed record PreviewItem(string Descricao, string Atual, string Alvo, bool Muda, string? Erro);

public sealed record VerifyResult(TweakState Estado, IReadOnlyList<ConditionResult> Condicoes);

public sealed class OperationResult
{
    public bool Ok => Erros.Count == 0 && Alteracoes >= 0;
    public int Alteracoes { get; set; }
    public List<string> Detalhes { get; } = new();
    public List<string> Erros { get; } = new();
}

/// <summary>
/// Motor declarativo: verifica estado real (Verify-on-Load), aplica com backup atômico prévio e reverte.
/// </summary>
public sealed class TweakEngine
{
    private readonly ActionExecutor _exec;
    private readonly BackupStore _backup;
    private readonly INvApiDrs _nv;

    public TweakEngine(RegistryAccessor reg, ICommandRunner runner, BackupStore backup, INvApiDrs? nv = null)
    {
        _nv = nv ?? new NvApiIndisponivel();
        _exec = new ActionExecutor(reg, runner, _nv);
        _backup = backup;
    }

    public BackupStore Backup => _backup;

    // ---------- Verificação do estado real ----------
    public VerifyResult Verify(TweakDefinition t)
    {
        var fonte = t.Verificar.Count > 0 ? t.Verificar : t.Aplicar;
        var condicoes = new List<ConditionResult>();
        foreach (var a in fonte)
        {
            foreach (var c in _exec.Expand(a))
            {
                ActionValue? atual;
                try { atual = _exec.ReadEffective(c); }
                catch (Exception ex) { condicoes.Add(new(ActionExecutor.Describe(c), "?", Loc.T("erro: {0}", ex.Message), false)); continue; }

                var (kind, data) = ActionExecutor.Target(c);
                bool ok = c.Ausente ? atual is null : ActionValue.Equal(atual, kind, data);
                condicoes.Add(new(ActionExecutor.Describe(c),
                    c.Ausente ? Loc.T("ausente") : data,
                    atual?.Data ?? Loc.T("ausente"), ok));
            }
        }
        if (condicoes.Count == 0) return new VerifyResult(TweakState.NaoAplicavel, condicoes);
        int certas = condicoes.Count(x => x.Confere);
        var estado = certas == condicoes.Count ? TweakState.Ativo : certas == 0 ? TweakState.Inativo : TweakState.Parcial;
        return new VerifyResult(estado, condicoes);
    }

    // ---------- Pré-visualização (dry-run): lê, compara e NÃO escreve nada ----------
    /// <summary>
    /// Lista exatamente o que mudaria ao aplicar (alvo = valor do ajuste) ou reverter (alvo = valor original do backup,
    /// ou o padrão declarado quando não há backup). Somente leitura.
    /// </summary>
    public List<PreviewItem> Preview(TweakDefinition t, bool aplicar)
    {
        var itens = new List<PreviewItem>();
        var fallback = t.Reverter.SelectMany(_exec.Expand).GroupBy(c => ActionExecutor.Key(c), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var c in t.Aplicar.SelectMany(_exec.Expand))
        {
            var desc = ActionExecutor.Describe(c);
            ActionValue? atual;
            try { atual = _exec.Read(c); }
            catch (Exception ex) { itens.Add(new PreviewItem(desc, "?", "?", false, ex.Message)); continue; }
            var txtAtual = atual?.Data ?? Loc.T("ausente");

            string alvo; bool muda;
            if (aplicar)
            {
                var (kind, data) = ActionExecutor.Target(c);
                alvo = data;
                muda = !ActionValue.Equal(atual, kind, data);
            }
            else if (_backup.Get(ActionExecutor.Key(c)) is { } entry)
            {
                alvo = entry.NaoExistia ? Loc.T("ausente") : entry.ValorOriginal;
                muda = entry.NaoExistia ? atual is not null : !ActionValue.Equal(atual, entry.ValorTipo, entry.ValorOriginal);
            }
            else if (fallback.TryGetValue(ActionExecutor.Key(c), out var fb))
            {
                if (fb.Ausente) { alvo = Loc.T("ausente"); muda = atual is not null; }
                else { var (k, d) = ActionExecutor.Target(fb); alvo = d; muda = !ActionValue.Equal(atual, k, d); }
            }
            else { alvo = txtAtual; muda = false; }
            itens.Add(new PreviewItem(desc, txtAtual, alvo, muda, null));
        }
        return itens;
    }

    // ---------- Aplicar ----------
    public OperationResult Apply(TweakDefinition t)
    {
        var res = new OperationResult();
        var concretas = t.Aplicar.SelectMany(_exec.Expand).ToList();
        if (concretas.Count == 0)
        {
            res.Erros.Add(Loc.T("'{0}' não é aplicável neste sistema (nenhum alvo encontrado).", t.Id));
            return res;
        }

        // 1) Captura do valor original (apenas na primeira vez) e persistência atômica ANTES de qualquer escrita.
        var entradas = new List<BackupEntry>();
        foreach (var c in concretas)
        {
            ActionValue? atual;
            try { atual = _exec.Read(c); }
            catch (Exception ex) { res.Erros.Add(Loc.T("Falha ao ler valor original de {0}: {1}", ActionExecutor.Describe(c), ex.Message)); return res; }
            entradas.Add(new BackupEntry
            {
                Chave = ActionExecutor.Key(c),
                Descricao = ActionExecutor.Describe(c),
                Acao = c,
                ValorOriginal = atual?.Data ?? RegistryAccessor.NaoExistia,
                ValorTipo = atual?.Kind ?? ActionExecutor.Target(c).kind,
                CapturadoEm = DateTime.UtcNow,
                Tweaks = new List<string> { t.Id }
            });
        }
        try { _backup.CaptureIfAbsent(entradas); }
        catch (Exception ex) { res.Erros.Add(Loc.T("Não foi possível gravar o backup; nada foi alterado: {0}", ex.Message)); return res; }

        // 2) Escrita com rollback automático em caso de falha parcial.
        var feitas = new List<TweakAction>();
        foreach (var c in concretas)
        {
            try
            {
                var (kind, data) = ActionExecutor.Target(c);
                _exec.Write(c, kind, data);
                feitas.Add(c);
                res.Alteracoes++;
                res.Detalhes.Add(Loc.T("Aplicado: {0} = {1}", ActionExecutor.Describe(c), data));
            }
            catch (Exception ex)
            {
                res.Erros.Add(Loc.T("Falha em {0}: {1}", ActionExecutor.Describe(c), ex.Message));
                foreach (var f in feitas) TryRestore(f, res);
                res.Alteracoes = 0;
                res.Detalhes.Add(Loc.T("Rollback automático executado."));
                return res;
            }
        }
        return res;
    }

    // ---------- Reverter ----------
    public OperationResult Revert(TweakDefinition t)
    {
        var res = new OperationResult();
        var concretas = t.Aplicar.SelectMany(_exec.Expand).ToList();
        var fallback = t.Reverter.SelectMany(_exec.Expand).ToDictionary(c => ActionExecutor.Key(c), c => c, StringComparer.OrdinalIgnoreCase);

        foreach (var c in concretas)
        {
            var key = ActionExecutor.Key(c);
            try
            {
                var entry = _backup.Get(key);
                if (entry != null)
                {
                    RestoreEntry(entry);
                    res.Detalhes.Add(Loc.T("Restaurado do backup: {0} -> {1}", entry.Descricao, entry.NaoExistia ? Loc.T("(inexistente)") : entry.ValorOriginal));
                }
                else if (fallback.TryGetValue(key, out var fb))
                {
                    if (fb.Ausente) _exec.Delete(fb);
                    else { var (k, d) = ActionExecutor.Target(fb); _exec.Write(fb, k, d); }
                    res.Detalhes.Add(Loc.T("Sem backup; aplicado padrão declarado: {0}", ActionExecutor.Describe(fb)));
                }
                else
                {
                    res.Detalhes.Add(Loc.T("Sem backup nem padrão declarado para {0}; mantido.", ActionExecutor.Describe(c)));
                    continue;
                }
                res.Alteracoes++;
            }
            catch (Exception ex)
            {
                res.Erros.Add(Loc.T("Falha ao reverter {0}: {1}", ActionExecutor.Describe(c), ex.Message));
            }
        }
        return res;
    }

    // ---------- Restaurar Padrão de Fábrica ----------
    public OperationResult RestoreFactory()
    {
        var res = new OperationResult();
        foreach (var e in _backup.All().Reverse())
        {
            // GPU/driver NVIDIA ausente: não há o que restaurar nem como; descarta a entrada para não travar o backup para sempre.
            if (e.Acao.Tipo == "nvapi_drs" && _nv.Disponibilidade != NvApiDisponibilidade.Disponivel)
            {
                res.Detalhes.Add(Loc.T("Ignorado (driver NVIDIA indisponível): {0}", e.Descricao));
                continue;
            }
            try
            {
                RestoreEntry(e);
                res.Alteracoes++;
                res.Detalhes.Add(Loc.T("Restaurado: {0}", e.Descricao));
            }
            catch (Exception ex)
            {
                res.Erros.Add(Loc.T("Falha ao restaurar {0}: {1}", e.Descricao, ex.Message));
            }
        }
        // Só limpa o backup se tudo foi restaurado; do contrário preserva para nova tentativa.
        if (res.Erros.Count == 0) _backup.Clear();
        return res;
    }

    private void RestoreEntry(BackupEntry e)
    {
        if (e.NaoExistia) _exec.Delete(e.Acao);
        else _exec.Write(e.Acao, e.ValorTipo, e.ValorOriginal);
    }

    private void TryRestore(TweakAction c, OperationResult res)
    {
        try
        {
            var e = _backup.Get(ActionExecutor.Key(c));
            if (e != null) RestoreEntry(e);
        }
        catch (Exception ex) { res.Erros.Add(Loc.T("Rollback falhou em {0}: {1}", ActionExecutor.Describe(c), ex.Message)); }
    }
}
