using Tosco.Core.Backup;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.App;

/// <summary>Cria o ToscoService real (catálogo embutido + custom_tweaks.json, hardware detectado, Registro real).</summary>
internal static class ServiceFactory
{
    public static ToscoService Create()
    {
        var json = Bridge.ReadEmbedded("Data/tweaks.json");
        CatalogI18n.Registrar("en", Bridge.ReadEmbedded("Data/i18n/tweaks.en.json"));
        CatalogI18n.Registrar("es", Bridge.ReadEmbedded("Data/i18n/tweaks.es.json"));
        var catalogo = TweakCatalog.LoadMerged(json, ToscoService.CustomTweaksPath);
        var svc = new ToscoService(catalogo, HardwareDetector.Detect(), new RegistryAccessor(), new ProcessCommandRunner(), new BackupStore(), nv: new Tosco.Core.Nvidia.NvApiDrs());
        // Apps: PowerShell pode levar mais que os 30 s padrão ao remover pacotes grandes.
        svc.Apps = new Tosco.Core.Apps.AppsService(
            new Tosco.Core.Apps.PowerShellAppxSource(new ProcessCommandRunner(180_000)),
            Tosco.Core.Apps.AppsCatalogo.Parse(Bridge.ReadEmbedded("Data/apps.json")));
        return svc;
    }
}
