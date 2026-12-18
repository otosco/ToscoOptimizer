using System.Globalization;
using System.Net;
using System.Text;
using Tosco.Core.Diagnostics;
using Tosco.Core.Measure;

namespace Tosco.Core.Report;

public sealed record ExportacaoResultado(bool Ok, string Erro, string Pasta, List<string> Arquivos);

/// <summary>Conteúdo de um relatório exportável. A medição e a comparação são opcionais.</summary>
public sealed class DadosRelatorio
{
    public RelatorioDiagnostico Diagnostico { get; init; } = null!;
    public Comparacao? Comparacao { get; init; }
    public Medicao? Antes { get; init; }
    public Medicao? Depois { get; init; }
    public string Versao { get; init; } = "";
}

/// <summary>
/// Gera o relatório em HTML (autocontido: CSS embutido, sem scripts nem recursos externos) e em Markdown, no idioma ativo (<see cref="Loc"/>).
/// Todo texto dinâmico passa pelo <see cref="Anonimizador"/>: nada de usuário, máquina, serial ou caminhos.
/// </summary>
public static class RelatorioExporter
{
    private sealed record Bloco(string Tipo, int Nivel = 0, string Texto = "", List<string>? Itens = null, List<string>? Cabecalho = null, List<List<string>>? Linhas = null, List<string>? Classes = null);

    public static string NomeArquivo(DateTime utc, string extensao) => $"Tosco_relatorio_{utc:yyyyMMdd_HHmmss}.{extensao}";

    public static string Html(DadosRelatorio d, IEnumerable<(string Valor, string Substituto)>? segredos = null)
    {
        var blocos = Montar(d, segredos?.ToList() ?? Anonimizador.SegredosDoAmbiente().ToList());
        var sb = new StringBuilder();
        string E(string s) => WebUtility.HtmlEncode(s);
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine($"<html lang=\"{E(Loc.Lang)}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine($"<title>{E(Loc.T("Tosco OptmZDebloatW11 - Relatório de diagnóstico"))}</title>");
        sb.AppendLine("<style>" + Css + "</style></head><body><main>");
        foreach (var b in blocos)
        {
            switch (b.Tipo)
            {
                case "h": sb.AppendLine($"<h{b.Nivel}>{E(b.Texto)}</h{b.Nivel}>"); break;
                case "p": sb.AppendLine($"<p>{E(b.Texto)}</p>"); break;
                case "nota": sb.AppendLine($"<p class=\"nota\">{E(b.Texto)}</p>"); break;
                case "ul":
                    sb.AppendLine("<ul>");
                    foreach (var i in b.Itens!) sb.AppendLine($"<li>{E(i)}</li>");
                    sb.AppendLine("</ul>");
                    break;
                case "tabela":
                    sb.AppendLine("<table><thead><tr>" + string.Concat(b.Cabecalho!.Select(c => $"<th>{E(c)}</th>")) + "</tr></thead><tbody>");
                    for (int r = 0; r < b.Linhas!.Count; r++)
                    {
                        var cls = b.Classes != null && r < b.Classes.Count ? b.Classes[r] : "";
                        sb.AppendLine($"<tr class=\"{E(cls)}\">" + string.Concat(b.Linhas[r].Select(c => $"<td>{E(c)}</td>")) + "</tr>");
                    }
                    sb.AppendLine("</tbody></table>");
                    break;
            }
        }
        sb.AppendLine("</main></body></html>");
        return sb.ToString();
    }

    public static string Markdown(DadosRelatorio d, IEnumerable<(string Valor, string Substituto)>? segredos = null)
    {
        var blocos = Montar(d, segredos?.ToList() ?? Anonimizador.SegredosDoAmbiente().ToList());
        var sb = new StringBuilder();
        static string Cel(string s) => s.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        foreach (var b in blocos)
        {
            switch (b.Tipo)
            {
                case "h": sb.AppendLine(new string('#', b.Nivel) + " " + b.Texto).AppendLine(); break;
                case "p": sb.AppendLine(b.Texto).AppendLine(); break;
                case "nota": sb.AppendLine("> " + b.Texto).AppendLine(); break;
                case "ul":
                    foreach (var i in b.Itens!) sb.AppendLine("- " + i);
                    sb.AppendLine();
                    break;
                case "tabela":
                    sb.AppendLine("| " + string.Join(" | ", b.Cabecalho!.Select(Cel)) + " |");
                    sb.AppendLine("|" + string.Concat(b.Cabecalho!.Select(_ => " --- |")));
                    foreach (var l in b.Linhas!) sb.AppendLine("| " + string.Join(" | ", l.Select(Cel)) + " |");
                    sb.AppendLine();
                    break;
            }
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ montagem

    private static List<Bloco> Montar(DadosRelatorio d, List<(string Valor, string Substituto)> seg)
    {
        string L(string? s) => Anonimizador.Limpar(s, seg);
        var cult = Loc.Cultura;
        string N(double v, string fmt = "0.###") => v.ToString(fmt, cult);
        var b = new List<Bloco>();
        var dx = d.Diagnostico;

        b.Add(new("h", 1, Loc.T("Tosco OptmZDebloatW11 - Relatório de diagnóstico")));
        b.Add(new("p", Texto: Loc.T("Gerado em {0} (UTC) pelo Tosco OptmZDebloatW11 {1}.", dx.DataUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), L(d.Versao))));
        b.Add(new("nota", Texto: Loc.T("Este relatório não contém nome de usuário, nome do computador, serial nem caminhos de arquivos. Ele mede a latência do sistema, não o FPS: para FPS e frametime use CapFrameX ou PresentMon.")));

        var amb = dx.Ambiente;
        b.Add(new("h", 2, Loc.T("Ambiente")));
        var envItens = new List<string>
        {
            Loc.T("Windows: {0} (build {1})", L(amb.WindowsNome), amb.WindowsBuild),
            Loc.T("CPU: {0} ({1} núcleos)", L(amb.Cpu), amb.Nucleos),
            Loc.T("RAM: {0} GB", N(amb.RamGb, "0.#"))
        };
        if (amb.Gpus.Count > 0) envItens.Add(Loc.T("GPU: {0}", string.Join("; ", amb.Gpus.Select(L))));
        b.Add(new("ul", Itens: envItens));

        b.Add(new("h", 2, Loc.T("Diagnóstico do sistema")));
        var r = dx.Resumo;
        b.Add(new("p", Texto: Loc.T("{0} ok, {1} atenção, {2} problema(s). Pontos de atenção: {3}.", r.Ok, r.Atencao, r.Problema, r.PontosDeAtencao)));
        b.Add(new("tabela", Cabecalho: new() { Loc.T("Item"), Loc.T("Estado"), Loc.T("Valor") },
            Linhas: dx.Achados.Select(a => new List<string> { a.Titulo, RotuloNivel(a.Nivel), L(a.Valor) }).ToList(),
            Classes: dx.Achados.Select(a => a.Nivel).ToList()));
        foreach (var a in dx.Achados)
        {
            b.Add(new("h", 3, $"{a.Titulo} - {RotuloNivel(a.Nivel)}"));
            b.Add(new("p", Texto: L(a.Valor)));
            b.Add(new("p", Texto: a.Explicacao));
            if (a.Detalhes.Count > 0) b.Add(new("ul", Itens: a.Detalhes.Select(L).ToList()));
            if (a.Acoes.Count > 0)
                b.Add(new("ul", Itens: a.Acoes.Select(x => $"[{RotuloVeredito(x.Veredito)}] " + (x.Titulo is null ? "" : x.Titulo + ": ") + x.Texto).ToList()));
        }
        if (dx.NaoMedidos.Count > 0) b.Add(new("p", Texto: Loc.T("Não foi possível medir: {0}.", string.Join(", ", dx.NaoMedidos))));

        if (d.Comparacao is { } c)
        {
            b.Add(new("h", 2, Loc.T("Medição antes e depois")));
            b.Add(new("p", Texto: Loc.T("Antes: {0} ({1}). Depois: {2} ({3}).", RotuloMedicao(c.RotuloAntes, L), c.DataAntes.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC",
                RotuloMedicao(c.RotuloDepois, L), c.DataDepois.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC")));
            b.Add(new("tabela", Cabecalho: new() { Loc.T("Métrica"), Loc.T("Antes"), Loc.T("Depois"), Loc.T("Variação"), Loc.T("Margem de erro"), Loc.T("Resultado") },
                Linhas: c.Itens.Select(i => new List<string>
                {
                    i.Nome + " (" + i.Unidade + ")", N(i.Antes), N(i.Depois),
                    (i.Delta >= 0 ? "+" : "") + N(i.Delta) + (i.DeltaPct is double p ? $" ({(p >= 0 ? "+" : "")}{N(p, "0.#")}%)" : ""),
                    "±" + N(i.Margem), RotuloResultado(i.Veredito)
                }).ToList(),
                Classes: c.Itens.Select(i => i.Veredito).ToList()));
            b.Add(new("p", Texto: c.Conclusao));
            b.Add(new("ul", Itens: c.Avisos));
            foreach (var m in new[] { d.Antes, d.Depois })
                if (m is not null)
                    foreach (var nota in ComparadorMedicoes.Notas(m)) b.Add(new("nota", Texto: $"{RotuloMedicao(m.Rotulo, L)}: {nota}"));
        }
        else if (d.Antes is not null || d.Depois is not null)
        {
            b.Add(new("h", 2, Loc.T("Medição de latência")));
            foreach (var m in new[] { d.Antes, d.Depois })
            {
                if (m is null) continue;
                b.Add(new("p", Texto: $"{RotuloMedicao(m.Rotulo, L)} - {m.DataUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC"));
                b.Add(new("tabela", Cabecalho: new() { Loc.T("Métrica"), Loc.T("Valor") },
                    Linhas: m.Metricas.Select(x => new List<string> { NomeMetrica(x.Id) + " (" + (Metricas.Meta(x.Id)?.Unidade ?? "") + ")", N(x.Valor) }).ToList()));
            }
        }

        b.Add(new("nota", Texto: Loc.T("Dica: repita a medição 3 vezes e compare. Variações dentro da margem de erro são ruído, não ganho. Este teste não mede FPS nem frametime.")));
        return b;
    }

    private static string NomeMetrica(string id) => Metricas.Meta(id) is { } m ? Loc.Traduzir(m.NomePt, Loc.Lang) : id;

    private static string RotuloMedicao(string rotulo, Func<string?, string> limpar) => rotulo switch
    {
        "antes" => Loc.T("Antes"),
        "depois" => Loc.T("Depois"),
        _ => limpar(rotulo)
    };

    private static string RotuloNivel(string nivel) => nivel switch
    {
        SistemaDiagnostico.Problema => Loc.T("Problema"),
        SistemaDiagnostico.Atencao => Loc.T("Atenção"),
        _ => Loc.T("OK")
    };

    private static string RotuloVeredito(string v) => v switch
    {
        "aplicar" => Loc.T("pode ajudar"),
        "ja_aplicado" => Loc.T("já aplicado"),
        "nao_ajuda" => Loc.T("não vai ajudar"),
        "so_com_sintomas" => Loc.T("só com sintomas"),
        "manual_risco" => Loc.T("decisão manual"),
        _ => Loc.T("dica")
    };

    private static string RotuloResultado(string v) => v switch
    {
        ComparadorMedicoes.Melhorou => Loc.T("melhorou"),
        ComparadorMedicoes.Piorou => Loc.T("piorou"),
        ComparadorMedicoes.DentroDaMargem => Loc.T("dentro da margem de erro"),
        _ => Loc.T("informativo")
    };

    private const string Css =
        "body{font:15px/1.5 -apple-system,Segoe UI,Roboto,Arial,sans-serif;margin:0;background:#f5f6f8;color:#1b1f27}" +
        "main{max-width:980px;margin:0 auto;padding:28px 22px 60px;background:#fff}" +
        "h1{font-size:26px;margin:0 0 6px}h2{margin:30px 0 8px;border-bottom:2px solid #e3e6ec;padding-bottom:4px}h3{margin:20px 0 4px;font-size:16px}" +
        "p,li{max-width:80ch}.nota{color:#4a5160;background:#eef1f6;border-left:4px solid #9aa5b8;padding:8px 12px;border-radius:4px}" +
        "table{border-collapse:collapse;width:100%;margin:10px 0 16px;font-size:14px}th,td{border:1px solid #dfe3ea;padding:6px 9px;text-align:left;vertical-align:top}" +
        "th{background:#f0f2f6}tr.ok td:nth-child(2),tr.melhorou td:last-child{color:#117a3d;font-weight:600}" +
        "tr.atencao td:nth-child(2){color:#a86400;font-weight:600}tr.problema td:nth-child(2),tr.piorou td:last-child{color:#b3261e;font-weight:600}" +
        "tr.dentro_da_margem td:last-child,tr.informativo td:last-child{color:#5b6372}" +
        "@media print{body{background:#fff}main{max-width:none;padding:0}}";
}
