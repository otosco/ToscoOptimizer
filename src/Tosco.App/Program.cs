namespace Tosco.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Cli.EhComandoCli(args)) return Cli.Executar(args);

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
