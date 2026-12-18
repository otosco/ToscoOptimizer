using System.Runtime.InteropServices;
using Tosco.Core;
using Tosco.Core.Engine;
using Tosco.Core.Models;
using Tosco.Core.Profiles;

namespace Tosco.App;

/// <summary>Modo linha de comando: <c>ToscoOptmZDebloatW11.exe --apply &lt;arquivo.json|perfil&gt; [--silent]</c>, <c>--revert-all</c>, <c>--list-profiles</c>.</summary>
internal static class Cli
{
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);

    public static bool EhComandoCli(string[] args) =>
        args.Any(a => a is "--apply" or "--revert-all" or "--list-profiles" or "--diagnose" or "--measure" or "--help" or "-h");

    /// <summary>Idioma da CLI: --lang pt|en|es, senão o idioma de exibição do Windows.</summary>
    private static string IdiomaCli(string[] args)
    {
        int k = Array.IndexOf(args, "--lang");
        return k >= 0 && k + 1 < args.Length ? Loc.Normalizar(args[k + 1]) : Loc.Detectar();
    }

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "cli.log");

    /// <summary>Códigos de saída: 0 ok; 1 houve erros ao aplicar/reverter; 2 argumentos ou perfil inválidos.</summary>
    public static int Executar(string[] args, TextWriter? saida = null, ToscoService? servico = null)
    {
        Loc.Lang = IdiomaCli(args);
        bool silent = args.Contains("--silent");
        if (saida is null && !silent) { AttachConsole(-1); saida = Console.Out; }
        saida ??= TextWriter.Null;
        var log = new List<string>();
        void P(string s) { saida.WriteLine(s); log.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}"); }

        int codigo;
        try
        {
            if (args.Contains("--help") || args.Contains("-h")) { Ajuda(P); return 0; }

            var svc = servico ?? ServiceFactory.Create();
            var perfis = svc.Perfis;

            if (args.Contains("--list-profiles"))
            {
                foreach (var p in perfis.PerfisProntos())
                    P($"{p.Chave}: {p.Nome} - {p.Descricao} ({(p.ReverterTudo ? Loc.T("reverte tudo") : Loc.T("{0} tweaks", p.Aplicar.Count))})");
                return 0;
            }

            if (args.Contains("--diagnose")) { Diagnosticar(svc, P); return Finalizar(log, 0); }
            if (args.Contains("--measure")) { Medir(svc, args, P); return Finalizar(log, 0); }

            PerfilResultado r;
            if (args.Contains("--revert-all")) r = perfis.ReverterTudo();
            else
            {
                int i = Array.IndexOf(args, "--apply");
                if (i < 0 || i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                {
                    P(Loc.T("Erro: --apply exige um arquivo .json ou o nome de um perfil pronto."));
                    Ajuda(P);
                    codigo = 2;
                    return Finalizar(log, codigo);
                }
                var perfil = perfis.Carregar(args[i + 1]);
                var desconhecidos = perfis.IdsDesconhecidos(perfil);
                if (desconhecidos.Count > 0)
                {
                    P(Loc.T("Erro: ids inexistentes no catálogo: {0}", string.Join(", ", desconhecidos)));
                    return Finalizar(log, 2);
                }
                r = perfis.Aplicar(perfil);
            }

            P(Loc.T("Perfil: {0}", r.Perfil));
            foreach (var d in r.Detalhes) P("  " + d);
            foreach (var e in r.Erros) P(Loc.T("  ERRO: {0}", e));
            P(Loc.T("Aplicados: {0} | Revertidos: {1} | Ignorados: {2} | Erros: {3}", r.Aplicados, r.Revertidos, r.Ignorados, r.Erros.Count));
            if (r.RequerReinicio) P(Loc.T("Reinicie o Windows para concluir algumas alterações."));
            codigo = r.Ok ? 0 : 1;
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidDataException or CatalogValidationException or ArgumentException)
        {
            P(Loc.T("Erro: {0}", ex.Message));
            codigo = 2;
        }
        catch (Exception ex)
        {
            P(Loc.T("Erro inesperado: {0}", ex.Message));
            codigo = 1;
        }
        return Finalizar(log, codigo);
    }

    /// <summary>Diagnóstico somente leitura no console (nada é alterado).</summary>
    private static void Diagnosticar(ToscoService svc, Action<string> p)
    {
        var rel = svc.DiagnosticoSistema(true);
        p(Loc.T("Diagnóstico do sistema (somente leitura): {0} ok, {1} atenção, {2} problema(s).", rel.Resumo.Ok, rel.Resumo.Atencao, rel.Resumo.Problema));
        foreach (var a in rel.Achados)
        {
            p($"[{a.Nivel}] {a.Titulo}: {a.Valor}");
            foreach (var d in a.Detalhes) p("    - " + d);
            foreach (var ac in a.Acoes) p($"    > {ac.Veredito}: {(ac.Titulo is null ? "" : ac.Titulo + " - ")}{ac.Texto}");
        }
        if (rel.NaoMedidos.Count > 0) p(Loc.T("Não foi possível medir: {0}.", string.Join(", ", rel.NaoMedidos)));
    }

    /// <summary>Teste rápido de latência (somente leitura) no console. --label texto; --no-save não grava em medicoes.json.</summary>
    private static void Medir(ToscoService svc, string[] args, Action<string> p)
    {
        int k = Array.IndexOf(args, "--label");
        var rotulo = k >= 0 && k + 1 < args.Length ? args[k + 1] : "cli";
        p(Loc.T("Medindo a latência do sistema (cerca de 10 segundos). Não altera nada; não use o PC durante o teste."));
        var det = svc.MedirLatencia(rotulo, salvar: !args.Contains("--no-save"));
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var i in det.Itens)
            p($"{i.Nome}: {i.Valor.ToString("0.###", inv)} {i.Unidade}" + (i.Erro is double e ? $" (± {e.ToString("0.###", inv)}, n={i.N})" : $" (n={i.N})"));
        p(Loc.T("Timer atual: {0} ms (melhor possível {1} ms). Duração do teste: {2} s.",
            det.Medicao.TimerAtualMs.ToString("0.000", inv), det.Medicao.TimerMelhorMs.ToString("0.000", inv), det.Medicao.DuracaoSeg.ToString("0.0", inv)));
        foreach (var n in det.Notas) p(n);
        p(Loc.T("Este teste mede latência do sistema, não FPS: para FPS use CapFrameX ou PresentMon."));
    }

    private static int Finalizar(List<string> log, int codigo)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllLines(LogPath, log);
        }
        catch { /* log é opcional */ }
        return codigo;
    }

    private static void Ajuda(Action<string> p)
    {
        p(Loc.T("Uso:"));
        p(Loc.T("  ToscoOptmZDebloatW11.exe --apply <arquivo.json | competitivo_maximo | equilibrado | so_ganho | padrao_windows> [--silent] [--lang pt|en|es]"));
        p(Loc.T("  ToscoOptmZDebloatW11.exe --revert-all [--silent] [--lang pt|en|es]"));
        p(Loc.T("  ToscoOptmZDebloatW11.exe --list-profiles [--lang pt|en|es]"));
        p(Loc.T("  ToscoOptmZDebloatW11.exe --diagnose [--lang pt|en|es]   (diagnóstico somente leitura)"));
        p(Loc.T("  ToscoOptmZDebloatW11.exe --measure [--label texto] [--no-save] [--lang pt|en|es]   (teste rápido de latência, somente leitura)"));
        p(Loc.T("Formato do arquivo: {\"nome\":\"...\",\"modo_seguro_anticheat\":true,\"aplicar\":[\"id\"],\"reverter\":[\"id\"],\"reverter_tudo\":false}"));
        p(Loc.T("Códigos de saída: 0 ok, 1 erros ao aplicar, 2 argumentos/perfil inválidos. Log em %APPDATA%/ToscoOptimizer/cli.log"));
    }
}
