#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 3. lecke): a DocumentMcpServer research eszközének napló- és haladásértesítései,
// Claude nélkül, mindkét protokollon, a naplószint beállítása nélkül és debug szinttel.
// Futtatás: dotnet run 03-notificationscheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = System.Text.Encoding.UTF8;
string serverProject = args[0];

foreach (string? version in new string?[] { null, "2025-11-25" })
{
    foreach (LoggingLevel? level in new LoggingLevel?[] { null, LoggingLevel.Debug })
        await RunAsync(serverProject, version, level, withProgress: true);
}
// Haladásjelző nélkül: a szerver progress.Report hívásai ilyenkor nem küldenek semmit.
await RunAsync(serverProject, null, null, withProgress: false);

static async Task RunAsync(string serverProject, string? protocolVersion, LoggingLevel? level, bool withProgress)
{
    Stopwatch clock = Stopwatch.StartNew();
    string Elapsed() => $"{clock.ElapsedMilliseconds,5} ms";

    McpClientOptions options = new() { ProtocolVersion = protocolVersion };
    // A Python logging_callback megfelelője: értesítéskezelő a notifications/message metódusra, a kapcsolódáskor megadva.
    options.Handlers.NotificationHandlers =
    [
        new(NotificationMethods.LoggingMessageNotification, (notification, _) =>
        {
            LoggingMessageNotificationParams? log = notification.Params.Deserialize<LoggingMessageNotificationParams>(McpJsonUtilities.DefaultOptions);
            Console.WriteLine($"   {Elapsed()} [napló] {log?.Level} {log?.Logger}: {log?.Data}");
            return ValueTask.CompletedTask;
        }),
    ];

    await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
    {
        Name = "notificationscheck",
        Command = "dotnet",
        Arguments = ["run", "--no-build", "--project", serverProject],
    }), options);

    Console.WriteLine($"--- protokoll: {client.NegotiatedProtocolVersion}, naplószint: {level?.ToString() ?? "nincs beállítva"}, haladásjelző: {(withProgress ? "kérve" : "nincs")}");
    // A naplószint: a régi protokollon egyszer, a logging/setLevel kéréssel; a 2026-07-28-ason ez a metódus nincs,
    // helyette minden kérés _meta mezőjében kell küldeni (io.modelcontextprotocol/logLevel).
    // Megfigyelés (SDK 2.4.0): a kliens a fenntartott io.modelcontextprotocol/* kulcsokat a saját értékeivel írja felül,
    // ezért az itt megadott logLevel nem jut el a szerverig (egy saját, nem fenntartott kulcs átmegy), és napló sem jön.
    RequestOptions? requestOptions = null;
    if (level is { } minimum)
    {
        try
        {
            await client.SetLoggingLevelAsync(minimum);
        }
        catch (McpProtocolException ex)
        {
            Console.WriteLine($"   [SetLoggingLevelAsync] {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine($"   → helyette kérésenként: _meta[\"{MetaKeys.LogLevel}\"] = {JsonSerializer.Serialize(minimum, McpJsonUtilities.DefaultOptions)}");
            requestOptions = new RequestOptions
            {
                Meta = new System.Text.Json.Nodes.JsonObject { [MetaKeys.LogLevel] = JsonSerializer.SerializeToNode(minimum, McpJsonUtilities.DefaultOptions) },
            };
        }
    }

    // A Python progress_callback megfelelője: a hívásonként átadott IProgress. Szinkron, hogy a sorrend a beérkezésé legyen
    // (a Progress<T> a szálkészletre tenné a hívást, és a kiírások összekeveredhetnének).
    IProgress<ProgressNotificationValue>? progress = withProgress
        ? new SyncProgress(value => Console.WriteLine($"   {Elapsed()} [haladás] {value.Progress:0.#}/{value.Total} ({value.Progress / value.Total * 100:0.#}%) {value.Message}"))
        : null;

    CallToolResult result = await client.CallToolAsync("research", new Dictionary<string, object?> { ["topic"] = "condenser tower" }, progress, requestOptions);
    string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
    Console.WriteLine($"   {Elapsed()} [eredmény] {text.ReplaceLineEndings(" ⏎ ")}");
}

sealed class SyncProgress(Action<ProgressNotificationValue> report) : IProgress<ProgressNotificationValue>
{
    public void Report(ProgressNotificationValue value) => report(value);
}
