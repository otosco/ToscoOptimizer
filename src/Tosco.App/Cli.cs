using System.Runtime.InteropServices;
using Tosco.Core;
using Tosco.Core.Engine;
using Tosco.Core.Models;
using Tosco.Core.Profiles;

namespace Tosco.App;

/// <summary>Modo linha de comando: <c>Tosco.exe --apply &lt;arquivo.json|perfil&gt; [--silent]</c>, <c>--revert-all</c>, <c>--list-profiles</c>.</summary>
internal static class Cli
{
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);

    public static bool EhComandoCli(string[] args) =>
        args.Any(a => a is "--apply" or "--revert-all" or "--list-profiles" or "--help" or "-h");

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
        p(Loc.T("  Tosco.exe --apply <arquivo.json | competitivo_maximo | equilibrado | padrao_windows> [--silent] [--lang pt|en|es]"));
        p(Loc.T("  Tosco.exe --revert-all [--silent] [--lang pt|en|es]"));
        p(Loc.T("  Tosco.exe --list-profiles [--lang pt|en|es]"));
        p(Loc.T("Formato do arquivo: {\"nome\":\"...\",\"modo_seguro_anticheat\":true,\"aplicar\":[\"id\"],\"reverter\":[\"id\"],\"reverter_tudo\":false}"));
        p(Loc.T("Códigos de saída: 0 ok, 1 erros ao aplicar, 2 argumentos/perfil inválidos. Log em %APPDATA%/ToscoOptimizer/cli.log"));
    }
}
