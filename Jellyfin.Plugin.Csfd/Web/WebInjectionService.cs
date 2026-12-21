using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Csfd.Web;

/// <summary>
/// Objekt, který File Transformation předává do callbacku ({"contents": "..."}).
/// </summary>
public class PatchRequestPayload
{
    /// <summary>
    /// Gets or sets the current contents of the file.
    /// </summary>
    public string? Contents { get; set; }
}

/// <summary>
/// Callbacky volané pluginem File Transformation.
/// </summary>
public static class TransformationPatches
{
    /// <summary>
    /// Vkládaná značka. Verze v adrese zajistí, že po aktualizaci prohlížeč nepoužije starý skript.
    /// </summary>
    public static readonly string ScriptTag =
        $"<script defer src=\"../Csfd/ClientScript?v={typeof(TransformationPatches).Assembly.GetName().Version}\" data-csfd-plugin></script>";

    /// <summary>
    /// Vloží odkaz na klientský skript do index.html webového klienta.
    /// </summary>
    /// <param name="payload">Payload from File Transformation.</param>
    /// <returns>Patched index.html.</returns>
    public static string IndexHtml(PatchRequestPayload payload)
    {
        var html = payload.Contents ?? string.Empty;
        if (!(Plugin.Instance?.Configuration.ShowWebBadge ?? true) || html.Contains("data-csfd-plugin", StringComparison.Ordinal))
        {
            return html;
        }

        // Upravujeme jen skutečný HTML dokument. Nikdy nic nepřipisujeme na konec jiného souboru
        // (např. JS chunku "…-index-html.chunk.js"), to by rozbilo webového klienta.
        var start = html.AsSpan().TrimStart('\uFEFF').TrimStart();
        if (!start.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase)
            && !start.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var idx = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return idx < 0 ? html : html.Insert(idx, ScriptTag);
    }
}

/// <summary>
/// Při startu serveru se zaregistruje u pluginu File Transformation (pokud je nainstalován).
/// </summary>
public class WebInjectionService : IHostedService
{
    /// <summary>
    /// Klíč souboru pro File Transformation. Musí být přesně "index.html" jako u ostatních pluginů:
    /// File Transformation spustí na soubor jen jednu skupinu úprav a přesná shoda má přednost,
    /// takže s vlastním regulárním výrazem by se náš callback nikdy nezavolal.
    /// Klíč se zároveň vyhodnocuje jako regulární výraz a chytí i JS chunky "…-index-html.….chunk.js",
    /// ty musí odfiltrovat <see cref="TransformationPatches.IndexHtml"/>.
    /// </summary>
    public const string FileNamePattern = "index.html";

    private static readonly Guid TransformationId = Guid.Parse("c3a1f0d2-6e4b-4a8f-9d27-5b1e0c8f7a64");
    private readonly ILogger<WebInjectionService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebInjectionService"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    public WebInjectionService(ILogger<WebInjectionService> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var ftAssembly = AssemblyLoadContext.All
                .SelectMany(c => c.Assemblies)
                .FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) ?? false);
            var register = ftAssembly?.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface")?.GetMethod("RegisterTransformation");
            if (register is null)
            {
                _logger.LogInformation("ČSFD: plugin File Transformation není nainstalován – odznak ve webu se nezobrazí (odkaz a hodnocení v metadatech fungují).");
                return Task.CompletedTask;
            }

            var json = JsonSerializer.Serialize(new Dictionary<string, string?>
            {
                ["id"] = TransformationId.ToString(),
                ["fileNamePattern"] = FileNamePattern,
                ["callbackAssembly"] = typeof(TransformationPatches).Assembly.FullName,
                ["callbackClass"] = typeof(TransformationPatches).FullName,
                ["callbackMethod"] = nameof(TransformationPatches.IndexHtml)
            });

            // Parametr je Newtonsoft JObject z kontextu pluginu File Transformation. Abychom nemuseli
            // mít vlastní (a typově nekompatibilní) kopii Newtonsoftu, vytvoříme ho jeho vlastním Parse().
            var payloadType = register.GetParameters()[0].ParameterType;
            var parse = payloadType.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, new[] { typeof(string) })
                ?? throw new InvalidOperationException($"{payloadType} nemá metodu Parse(string).");
            var payload = parse.Invoke(null, new object[] { json });

            register.Invoke(null, new[] { payload });
            _logger.LogInformation("ČSFD: odznak hodnocení zaregistrován přes File Transformation.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ČSFD: registrace u File Transformation selhala.");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
