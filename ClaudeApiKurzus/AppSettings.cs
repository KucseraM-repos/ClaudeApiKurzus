using Microsoft.Extensions.Configuration;

namespace ClaudeApiKurzus;

/// <summary>
/// Az alkalmazás beállításai (34. leckétől). Sorrend, a későbbi felülírja a korábbit:
/// <list type="number">
/// <item><c>appsettings.json</c>: verziókövetett, titok nélkül;</item>
/// <item><c>appsettings.Local.json</c>: helyi titkok (API-kulcsok), a .gitignore kizárja;</item>
/// <item>környezeti változók, pl. <c>VoyageAI__ApiKey</c>.</item>
/// </list>
/// </summary>
public static class AppSettings
{
    public static IConfiguration Load() => new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: false)
        .AddJsonFile("appsettings.Local.json", optional: true)
        .AddEnvironmentVariables()
        .Build();
}
