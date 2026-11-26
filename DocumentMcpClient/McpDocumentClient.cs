using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DocumentMcpClient;

/// <summary>
/// A kurzus <c>mcp_client.py</c>-jának megfelelője: egy MCP szerverhez kapcsolódó kliens. A szervert gyerekfolyamatként
/// indítja (stdio transzport), a kapcsolódáskor a protokoll kézfogását (initialize) az SDK intézi.
/// </summary>
/// <param name="name">A kliens neve a naplókban és a szerver felé.</param>
/// <param name="command">A szervert indító parancs (pl. <c>dotnet</c>).</param>
/// <param name="arguments">A parancs argumentumai (pl. <c>run --no-build --project …</c>).</param>
public sealed class McpDocumentClient(string name, string command, IList<string> arguments) : IAsyncDisposable
{
    private McpClient? _client;

    /// <summary>A szerver neve és verziója, ahogy a kézfogáskor bemutatkozott.</summary>
    public Implementation? ServerInfo => Session.ServerInfo;

    private McpClient Session => _client
        ?? throw new InvalidOperationException("A kliens nincs csatlakoztatva; előbb a ConnectAsync-et kell hívni.");

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        StdioClientTransport transport = new(new StdioClientTransportOptions
        {
            Name = name,
            Command = command,
            Arguments = arguments,
        });
        _client = await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    }

    /// <summary>A szerver eszközei.</summary>
    public Task<IList<McpClientTool>> ListToolsAsync(CancellationToken cancellationToken = default)
    {
        // TODO (52. lecke): a szerver eszközlistájának lekérése
        return Task.FromResult<IList<McpClientTool>>([]);
    }

    /// <summary>Egy eszköz meghívása a szerveren; <c>null</c>, ha még nincs megvalósítva.</summary>
    public Task<CallToolResult?> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> toolInput, CancellationToken cancellationToken = default)
    {
        // TODO (52. lecke): egy eszköz meghívása, az eredmény visszaadása
        return Task.FromResult<CallToolResult?>(null);
    }

    /// <summary>A szerver promptjai.</summary>
    public Task<IList<McpClientPrompt>> ListPromptsAsync(CancellationToken cancellationToken = default)
    {
        // TODO (56. lecke): a szerver promptjainak lekérése
        return Task.FromResult<IList<McpClientPrompt>>([]);
    }

    /// <summary>Egy prompt üzenetei a megadott argumentumokkal.</summary>
    public Task<IList<PromptMessage>> GetPromptAsync(string promptName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken = default)
    {
        // TODO (56. lecke): egy prompt lekérése a szervertől
        return Task.FromResult<IList<PromptMessage>>([]);
    }

    /// <summary>Egy erőforrás tartalma szövegként; üres, ha még nincs megvalósítva.</summary>
    public Task<string> ReadResourceAsync(string uri, CancellationToken cancellationToken = default)
    {
        // TODO (54. lecke): erőforrás olvasása és a tartalom feldolgozása
        return Task.FromResult(string.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        // A kliens lezárása a szerver-gyerekfolyamatot is leállítja.
        if (_client is not null)
            await _client.DisposeAsync();
        _client = null;
    }
}
