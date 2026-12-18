using System.Text;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Tosco.App;

/// <summary>Host minimalista: uma janela WebView2 servindo a SPA embutida via https://tosco.local/.</summary>
public sealed class MainForm : Form
{
    private const string Host = "https://tosco.local/";
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Bridge _bridge = new();

    public MainForm()
    {
        Text = "Tosco OptmZDebloatW11";
        Width = 1280;
        Height = 820;
        MinimumSize = new Size(980, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 15, 20);
        try
        {
            var ico = Bridge.TryReadEmbeddedBytes("Assets/tosco.ico");
            if (ico is not null) Icon = new Icon(new MemoryStream(ico));
        }
        catch { /* sem ícone embutido: usa o padrão */ }
        Controls.Add(_web);
        _bridge.EscolherPasta = () =>
        {
            string? escolhida = null;
            Invoke(() =>
            {
                using var d = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = Bridge.TextoSeletorPasta(), ShowNewFolderButton = true };
                if (d.ShowDialog(this) == DialogResult.OK) escolhida = d.SelectedPath;
            });
            return escolhida;
        };
        _bridge.SalvarArquivo = (nome, titulo) =>
        {
            string? caminho = null;
            Invoke(() =>
            {
                using var d = new SaveFileDialog { FileName = nome, Title = titulo, Filter = "JSON (*.json)|*.json", DefaultExt = "json", OverwritePrompt = true };
                if (d.ShowDialog(this) == DialogResult.OK) caminho = d.FileName;
            });
            return caminho;
        };
        _bridge.AbrirArquivoJson = titulo =>
        {
            string? caminho = null;
            Invoke(() =>
            {
                using var d = new OpenFileDialog { Title = titulo, Filter = "JSON (*.json)|*.json", CheckFileExists = true };
                if (d.ShowDialog(this) == DialogResult.OK) caminho = d.FileName;
            });
            return caminho;
        };
        _bridge.AbrirUrlLoja = uri => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true });
        Load += async (_, _) => await InitAsync();
        // Zero consumo em segundo plano: fechar a janela encerra o processo por completo.
        FormClosed += (_, _) =>
        {
            try { _bridge.EncerrarSessao(); } catch { /* ignorar */ }
            try { _web.Dispose(); } catch { /* ignorar */ }
            Environment.Exit(0);
        };
    }

    private async Task InitAsync()
    {
        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ToscoOptimizer", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);

            var core = _web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.AddWebResourceRequestedFilter(Host + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnResourceRequested;
            core.WebMessageReceived += OnWebMessage;
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith(Host, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; // SPA não navega para fora
            };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            // O título da janela acompanha o idioma da SPA (document.title).
            core.DocumentTitleChanged += (_, _) => { var tt = core.DocumentTitle; if (!string.IsNullOrWhiteSpace(tt)) Text = tt; };
            core.Navigate(Host + "index.html");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Não foi possível iniciar o WebView2 Runtime (necessário no Windows 10/11).\n\n" + ex.Message +
                "\n\nInstale em: https://developer.microsoft.com/microsoft-edge/webview2/",
                "Tosco OptmZDebloatW11", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    private void OnResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        var path = uri.AbsolutePath.TrimStart('/');
        if (path.Length == 0) path = "index.html";
        var bytes = path.Contains("..") ? null : Bridge.TryReadEmbeddedBytes("wwwroot/" + path);
        var env = _web.CoreWebView2.Environment;
        if (bytes is null)
        {
            e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
            return;
        }
        var mime = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            _ => "application/octet-stream"
        };
        e.Response = env.CreateWebResourceResponse(new MemoryStream(bytes), 200, "OK",
            $"Content-Type: {mime}\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'");
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var json = e.WebMessageAsJson;
        // Fora da thread de UI para a interface não congelar durante operações lentas (WMI, bcdedit, powercfg).
        Task.Run(() =>
        {
            var resposta = _bridge.Handle(UnwrapString(json));
            BeginInvoke(() => _web.CoreWebView2.PostWebMessageAsString(resposta));
        });
    }

    /// <summary>A SPA envia JSON.stringify(...); WebMessageAsJson devolve essa string entre aspas.</summary>
    private static string UnwrapString(string webMessageJson)
    {
        if (webMessageJson.Length > 0 && webMessageJson[0] == '"')
            return System.Text.Json.JsonSerializer.Deserialize<string>(webMessageJson) ?? "";
        return webMessageJson;
    }
}
