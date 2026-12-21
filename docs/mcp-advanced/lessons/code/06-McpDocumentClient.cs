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

    /// <summary>
    /// A kért protokollverzió (pl. <c>2025-11-25</c>); <see langword="null"/>: az SDK a legújabbat kéri (2026-07-28),
    /// és ha a szerver nem tudja, visszalép.
    /// </summary>
    public string? ProtocolVersion { get; init; }

    /// <summary>
    /// A szerver naplóüzeneteinek kezelője (MCP: Advanced topics, 3. lecke; a Python <c>logging_callback</c> megfelelője).
    /// Ha meg van adva, a kapcsolódás után a kliens <see cref="LogLevel"/> szintre kéri a naplót.
    /// </summary>
    public Action<LoggingMessageNotificationParams>? OnLog { get; init; }

    /// <summary>
    /// A felhasználó által engedélyezett mappák (MCP: Advanced topics, 6. lecke; a Python <c>MCPClient(roots=...)</c>).
    /// Ha nem üres, a kliens jelzi a roots képességet, és a szerver <c>roots/list</c> kérésére ezeket adja vissza
    /// <c>file://</c> URI-ként. Üres vagy <see langword="null"/>: nincs roots-kezelő, mint a kurzusban.
    /// </summary>
    public IReadOnlyList<string>? Roots { get; init; }

    /// <summary>A kért legalacsonyabb naplószint.</summary>
    public LoggingLevel LogLevel { get; init; } = LoggingLevel.Info;

    /// <summary>
    /// A naplózás állapota a kapcsolódás után, emberi nyelven: kérve (és milyen szinten), vagy miért nem érhető el.
    /// </summary>
    public string LoggingStatus { get; private set; } = "nincs kérve";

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
        // A Python ClientSession(read, write, sampling_callback=..., logging_callback=...) megfelelője: a kezelők az opciókba kerülnek.
        McpClientOptions options = new() { ProtocolVersion = ProtocolVersion };
        if (samplingHandler is not null)
            options.Handlers.SamplingHandler = samplingHandler.HandleAsync;
        if (Roots is { Count: > 0 } roots)
        {
            // A kurzus _create_roots + _handle_list_roots párja: a lista egyszer készül el, a kezelő csak visszaadja.
            ListRootsResult rootsResult = new() { Roots = [.. roots.Select(CreateRoot)] };
            options.Handlers.RootsHandler = (_, _) => ValueTask.FromResult(rootsResult);
        }
        if (OnLog is { } onLog)
        {
            options.Handlers.NotificationHandlers =
            [
                new(NotificationMethods.LoggingMessageNotification, (notification, _) =>
                {
                    if (notification.Params.Deserialize<LoggingMessageNotificationParams>(ModelContextProtocol.McpJsonUtilities.DefaultOptions) is { } log)
                        onLog(log);
                    return ValueTask.CompletedTask;
                }),
            ];
        }

        _client = await McpClient.CreateAsync(transport, options, cancellationToken: cancellationToken);

        if (OnLog is not null)
            await RequestLoggingAsync(cancellationToken);
    }

    // A C# szerver szint nélkül egyetlen naplóüzenetet sem küld, ezért a szintet kérni kell (a Python-kurzus ezt kihagyja).
    // A 2026-07-28-as protokollon a logging/setLevel nincs; a kérésenkénti _meta logLevel-t pedig az SDK 2.4.0 kliense
    // felülírja, így ott napló nem kérhető (lásd a 3. lecke jegyzetét). A naplózás ebben a revízióban elavult.
    private async Task RequestLoggingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Session.SetLoggingLevelAsync(LogLevel, cancellationToken: cancellationToken);
            LoggingStatus = $"kérve ({LogLevel})";
        }
        catch (ModelContextProtocol.McpProtocolException)
        {
            LoggingStatus = $"nem érhető el a {NegotiatedProtocolVersion} protokollon (nincs logging/setLevel)";
        }
    }

    /// <summary>
    /// Egy útvonalból Root: teljes útvonal <c>file://</c> URI-ként (a <see cref="Uri"/> a szóközt, a <c>#</c>-et és a
    /// <c>?</c>-et kódolja, mint a Python <c>as_uri()</c>), névként a mappa neve.
    /// </summary>
    private static Root CreateRoot(string path)
    {
        string full = Path.GetFullPath(path);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        return new Root { Uri = new Uri(full).AbsoluteUri, Name = name.Length > 0 ? name : "Root" };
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
    /// <param name="progress">
    /// Opcionális haladásjelző (3. lecke; a Python <c>progress_callback</c> megfelelője, mint ott, hívásonként). Ha meg
    /// van adva, az SDK <c>progressToken</c>-t tesz a kérésbe, és a szerver haladásértesítései ide érkeznek.
    /// </param>
    public async Task<CallToolResult?> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, object?> toolInput,
        IProgress<ModelContextProtocol.ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default) =>
        await Session.CallToolAsync(toolName, toolInput, progress, cancellationToken: cancellationToken);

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
