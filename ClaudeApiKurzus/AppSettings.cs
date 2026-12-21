using Anthropic;
using Microsoft.Extensions.Configuration;

namespace ClaudeApiKurzus;

/// <summary>
/// Az alkalmazás beállításai (34. leckétől). Sorrend, a későbbi felülírja a korábbit:
/// <list type="number">
/// <item><c>appsettings.json</c>: verziókövetett, titok nélkül;</item>
/// <item><c>appsettings.Local.json</c>: helyi titkok (API-kulcsok), a .gitignore kizárja;</item>
/// <item>környezeti változók, pl. <c>VoyageAI__ApiKey</c> vagy <c>Anthropic__ApiKey</c>.</item>
/// </list>
/// </summary>
/// <remarks>
/// A fájl a <c>DocumentMcpClient</c> projektbe is linkelve van, a két alkalmazás ugyanazt az
/// <c>appsettings.Local.json</c>-t használja (a ClaudeApiKurzus projekt mappájából).
/// </remarks>
public static class AppSettings
{
    public static IConfiguration Load() => new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: false)
        .AddJsonFile("appsettings.Local.json", optional: true)
        .AddEnvironmentVariables()
        .Build();

    /// <summary>
    /// Az Anthropic API-kulcs (2026-12-21 óta): az <c>Anthropic:ApiKey</c> beállítás, ha üres, a régi
    /// <c>ANTHROPIC_API_KEY</c> környezeti változó. <see langword="null"/>, ha egyik sincs megadva.
    /// </summary>
    public static string? AnthropicApiKey(IConfiguration configuration) =>
        configuration["Anthropic:ApiKey"] is { Length: > 0 } configured ? configured
        : Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is { Length: > 0 } fromEnvironment ? fromEnvironment
        : null;

    /// <summary>Anthropic-kliens a beállításokban megadott kulccsal (<see cref="AnthropicApiKey"/>).</summary>
    /// <exception cref="InvalidOperationException">Ha nincs megadva kulcs.</exception>
    public static AnthropicClient CreateAnthropicClient(IConfiguration configuration) => new()
    {
        ApiKey = AnthropicApiKey(configuration) ?? throw new InvalidOperationException(
            "Nincs Anthropic API-kulcs. Másold be a ClaudeApiKurzus/appsettings.Local.json fájl Anthropic:ApiKey mezőjébe."),
    };
}
