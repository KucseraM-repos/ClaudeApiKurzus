#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 1. lecke): a DocumentMcpServer summarize eszköze és a sampling oda-vissza útja,
// Claude nélkül. A sampling-kérést egy kamu kezelő szolgálja ki, amely kiírja, mit kapott a szervertől.
// Futtatás: dotnet run 01-samplingcheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = System.Text.Encoding.UTF8;
string serverProject = args[0];

// Mindkét protokollváltozaton: az új (2026-07-28) és az előző (2025-11-25), amelyet a kurzus tanít.
foreach (string? version in new string?[] { null, "2025-11-25" })
{
    Console.WriteLine($"===== Kért protokollverzió: {version ?? "alapértelmezett (a legújabb)"}");

    await RunAsync(serverProject, "1) jóváhagyott sampling", version, (request, _, _) =>
    {
        string text = string.Concat(request!.Messages.SelectMany(m => m.Content).OfType<TextContentBlock>().Select(b => b.Text));
        Console.WriteLine($"   [kliens] sampling-kérés: max_tokens={request.MaxTokens}, rendszerprompt: „{request.SystemPrompt}”, {request.Messages.Count} üzenet");
        Console.WriteLine($"   [kliens] az üzenet: {text.ReplaceLineEndings(" ⏎ ")}");
        return ValueTask.FromResult(new CreateMessageResult
        {
            Role = Role.Assistant,
            Model = "kamu-modell",
            Content = [new TextContentBlock { Text = "KAMU ÖSSZEFOGLALÓ" }],
            StopReason = "endTurn",
        });
    });

    await RunAsync(serverProject, "2) elutasított sampling", version,
        (_, _, _) => throw new McpException("User rejected sampling request"));

    await RunAsync(serverProject, "3) sampling-kezelő nélküli kliens", version, handler: null);
}

static async Task RunAsync(
    string serverProject,
    string title,
    string? protocolVersion,
    Func<CreateMessageRequestParams?, IProgress<ProgressNotificationValue>, CancellationToken, ValueTask<CreateMessageResult>>? handler)
{
    Console.WriteLine($"--- {title}");
    McpClientOptions options = new() { ProtocolVersion = protocolVersion };
    if (handler is not null)
        options.Handlers.SamplingHandler = handler;

    await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
    {
        Name = "samplingcheck",
        Command = "dotnet",
        Arguments = ["run", "--no-build", "--project", serverProject],
    }), options);

    Console.WriteLine($"   egyeztetett protokoll: {client.NegotiatedProtocolVersion}");
    try
    {
        CallToolResult result = await client.CallToolAsync("summarize",
            new Dictionary<string, object?> { ["textToSummarize"] = "Az MCP egy nyílt szabvány.\nA szerver eszközöket kínál." });
        string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
        Console.WriteLine($"   [eszköz eredménye] isError={result.IsError ?? false}: {text}");
    }
    catch (Exception ex) when (ex is McpException)
    {
        // A 2026-07-28-as protokollon a sampling-kezelő a CallToolAsync-en belül fut (MRTR), a kivétele itt jön ki.
        Console.WriteLine($"   [a CallToolAsync kivételt dobott] {ex.GetType().Name}: {ex.Message}");
    }
}
