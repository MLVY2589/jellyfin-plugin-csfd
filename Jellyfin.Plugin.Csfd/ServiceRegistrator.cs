using Jellyfin.Plugin.Csfd.Api;
using Jellyfin.Plugin.Csfd.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Csfd;

/// <summary>
/// Registrace služeb pluginu.
/// </summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<CsfdClient>();
        serviceCollection.AddHostedService<WebInjectionService>();
    }
}
