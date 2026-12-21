using System.Text.Json;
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
/// <param name="samplingHandler">
/// Opcionális sampling-kezelő (MCP: Advanced topics, 1. lecke). Ha meg van adva, a kliens a kézfogáskor jelzi
/// a sampling képességet, és a szerver <c>sampling/createMessage</c> kéréseit ez szolgálja ki.
/// </param>
public sealed class McpDocumentClient(string name, string command, IList<string> arguments, SamplingHandler? samplingHandler = null) : IAsyncDisposable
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
        // A Python ClientSession(read, write, sampling_callback=...) megfelelője: a kezelő az opciókba kerül.
        McpClientOptions options = new();
        if (samplingHandler is not null)
            options.Handlers.SamplingHandler = samplingHandler.HandleAsync;

        _client = await McpClient.CreateAsync(transport, options, cancellationToken: cancellationToken);
    }

    /// <summary>A kapcsolódáskor egyeztetett MCP-protokollverzió (pl. <c>2026-07-28</c>).</summary>
    public string? NegotiatedProtocolVersion => Session.NegotiatedProtocolVersion;

    /// <summary>A szerver eszközei (<c>tools/list</c>). Az SDK a lapozást is elintézi, minden oldalt lekér.</summary>
    public async Task<IList<McpClientTool>> ListToolsAsync(CancellationToken cancellationToken = default) =>
        await Session.ListToolsAsync(cancellationToken: cancellationToken);

    /// <summary>
    /// Egy eszköz meghívása a szerveren (<c>tools/call</c>). Az eszköz hibája nem kivétel: a szerver
    /// <c>IsError = true</c> eredményt küld, ezt a hívó dolgozza fel (<see cref="ToolManager"/>).
    /// </summary>
    public async Task<CallToolResult?> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> toolInput, CancellationToken cancellationToken = default) =>
        await Session.CallToolAsync(toolName, toolInput, cancellationToken: cancellationToken);

    /// <summary>A szerver promptjai (<c>prompts/list</c>), a nevükkel, leírásukkal és argumentumaikkal.</summary>
    public async Task<IList<McpClientPrompt>> ListPromptsAsync(CancellationToken cancellationToken = default) =>
        await Session.ListPromptsAsync(cancellationToken: cancellationToken);

    /// <summary>
    /// Egy prompt üzenetei a megadott argumentumokkal (<c>prompts/get</c>). Az argumentumokat a szerver név szerint
    /// köti a prompt paramétereihez, a kapott üzenetek egyenesen Claude-nak küldhetők.
    /// </summary>
    /// <exception cref="ModelContextProtocol.McpProtocolException">Ha a szerver hibát ad (pl. ismeretlen prompt vagy dokumentum).</exception>
    public async Task<IList<PromptMessage>> GetPromptAsync(string promptName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken = default)
    {
        GetPromptResult result = await Session.GetPromptAsync(promptName, arguments, cancellationToken: cancellationToken);
        return result.Messages;
    }

    /// <summary>
    /// Egy erőforrás olvasása (<c>resources/read</c>), a MIME-típus szerint feldolgozva: <c>application/json</c>
    /// esetén <typeparamref name="T"/>-re deszerializálva, egyébként a szöveg (ehhez <typeparamref name="T"/> = <c>string</c>).
    /// </summary>
    /// <remarks>
    /// A Python-változat <c>Any</c>-t ad vissza (JSON-nál Python-objektumot, különben szöveget); C#-ban a hívó
    /// mondja meg, milyen típust vár. A válasz tartalomlistájából, mint a kurzusban, csak az első elem számít.
    /// </remarks>
    /// <exception cref="ModelContextProtocol.McpProtocolException">Ha a szerver hibát ad (pl. ismeretlen dokumentum).</exception>
    /// <exception cref="NotSupportedException">Bináris (blob) tartalomnál, vagy ha a szöveges tartalmat nem <c>string</c>-ként kérték.</exception>
    public async Task<T?> ReadResourceAsync<T>(string uri, CancellationToken cancellationToken = default)
    {
        ReadResourceResult result = await Session.ReadResourceAsync(uri, cancellationToken: cancellationToken);
        ResourceContents resource = result.Contents.FirstOrDefault()
            ?? throw new InvalidOperationException($"Az erőforrás üres: {uri}");

        if (resource is not TextResourceContents textResource)
            throw new NotSupportedException($"Bináris erőforrás ({resource.MimeType}) nem támogatott: {uri}");

        if (textResource.MimeType == "application/json")
            return JsonSerializer.Deserialize<T>(textResource.Text);

        return textResource.Text is T text
            ? text
            : throw new NotSupportedException($"A(z) {uri} szöveges erőforrás ({textResource.MimeType}), csak string-ként olvasható.");
    }

    public async ValueTask DisposeAsync()
    {
        // A kliens lezárása a szerver-gyerekfolyamatot is leállítja.
        if (_client is not null)
            await _client.DisposeAsync();
        _client = null;
    }
}
