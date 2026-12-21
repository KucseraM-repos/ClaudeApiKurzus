#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 9. lecke: The StreamableHTTP transport): a DocumentMcpServer HTTP-n, mindhárom
// munkamenet-módban (Stateless = az SDK 2.4.0 alapértelmezése és a Python stateless_http=True rokona; Stateful;
// StatefulForInitializeClients), mindkét protokollon. A lecke szerint HTTP-n éppen ezek a funkciók kerülnek veszélybe:
//   napló (notifications/message), haladás (notifications/progress), és a szerver kérései: roots/list, sampling.
// Claude nélkül: a sampling-kérésre kamu válasz megy.
// Futtatás: dotnet run 09-httpcheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = System.Text.Encoding.UTF8;
string serverProject = args[0];
string rootUri = new Uri(Path.GetTempPath()).AbsoluteUri;
int port = 5791;

Console.WriteLine($"{"munkamenet-mód",-29} {"protokoll",-11} {"munkamenet-id",-14} {"napló",-6} {"haladás",-8} {"roots",-28} sampling");
foreach (string mode in new[] { "Stateless", "Stateful", "StatefulForInitializeClients" })
{
    string url = $"http://127.0.0.1:{port++}";
    using Process server = Process.Start(new ProcessStartInfo("dotnet",
        ["run", "--no-build", "--project", serverProject, "--", "--http", url, "--session-mode", mode])
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    })!;
    _ = server.StandardOutput.ReadToEndAsync();
    _ = server.StandardError.ReadToEndAsync();
    try
    {
        await WaitForPortAsync(new Uri(url));
        // null: a kliens nem kér konkrét verziót, az SDK a legújabbal próbálkozik, és ha kell, visszalép.
        foreach (string? version in new[] { "2025-11-25", "2026-07-28", null })
        {
            string result;
            try
            {
                result = await RunAsync(url, version);
            }
            catch (Exception ex) when (ex is McpException or HttpRequestException)
            {
                result = $"KAPCSOLÓDÁSI HIBA: {Short(ex.Message, 150)}";
            }
            Console.WriteLine($"{mode,-29} {version ?? "auto",-11} {result}");
        }
    }
    finally
    {
        server.Kill(entireProcessTree: true);   // a dotnet run a szervert gyerekfolyamatként indítja
    }
}

async Task<string> RunAsync(string url, string? version)
{
    int logs = 0, progress = 0;
    string? setLevelError = null;
    McpClientOptions options = new() { ProtocolVersion = version };
    options.Handlers.RootsHandler = (_, _) => ValueTask.FromResult(new ListRootsResult { Roots = [new Root { Uri = rootUri, Name = "Temp" }] });
    options.Handlers.SamplingHandler = (_, _, _) => ValueTask.FromResult(new CreateMessageResult
    {
        Role = Role.Assistant,
        Model = "kamu-modell",
        Content = [new TextContentBlock { Text = "KAMU ÖSSZEFOGLALÓ" }],
        StopReason = "endTurn",
    });
    options.Handlers.NotificationHandlers = [new(NotificationMethods.LoggingMessageNotification, (_, _) => { Interlocked.Increment(ref logs); return ValueTask.CompletedTask; })];

    HttpClientTransport transport = new(new HttpClientTransportOptions { Endpoint = new Uri(url), TransportMode = HttpTransportMode.StreamableHttp });
    await using McpClient client = await McpClient.CreateAsync(transport, options);

    try
    {
        await client.SetLoggingLevelAsync(LoggingLevel.Info);
    }
    catch (Exception ex) when (ex is McpException or HttpRequestException)
    {
        // A naplószint nem kérhető (az új protokollon nincs logging/setLevel). HTTP-n ez nem McpException, hanem
        // HTTP 404 + JSON-RPC -32601 hibatörzs, HttpRequestException-ként.
        logs = -1;
        setLevelError = ex.GetType().Name + (ex is HttpRequestException http ? $" (HTTP {(int?)http.StatusCode})" : "");
    }

    await CallAsync(client, "add", new() { ["a"] = 5, ["b"] = 3 }, new SyncProgress(() => Interlocked.Increment(ref progress)));
    await Task.Delay(200);   // a késve érkező értesítések is beszámítsanak
    string roots = await CallAsync(client, "list_roots", []);
    string sampling = await CallAsync(client, "summarize", new() { ["textToSummarize"] = "Az MCP egy nyílt szabvány." });

    string session = client.SessionId is { } id ? id[..Math.Min(8, id.Length)] + "…" : "nincs";
    if (version is null)
        session += $" [{client.NegotiatedProtocolVersion}]";
    return $"{session,-14} {(logs < 0 ? "–" : logs.ToString()),-6} {progress,-8} {roots,-28} {sampling}"
        + (setLevelError is null ? "" : $"\n{"",-42}(logging/setLevel: {setLevelError})");
}

// Egy eszközhívás eredménye röviden: OK + szöveg, vagy a hiba. Ha a szerver kérése nem jut el a klienshez, a hívás
// elakadhat, ezért 20 mp-es időkorlát.
static async Task<string> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments, IProgress<ProgressNotificationValue>? progress = null)
{
    using CancellationTokenSource cts = new(TimeSpan.FromSeconds(20));
    try
    {
        CallToolResult result = await client.CallToolAsync(tool, arguments, progress, cancellationToken: cts.Token);
        string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
        if (result.IsError == true)
            return "HIBA: " + Short(text.Replace($"An error occurred invoking '{tool}': ", ""));
        return "OK" + (tool == "list_roots" ? $" ({JsonSerializer.Deserialize<string[]>(text)!.Length} gyökér)" : $": {Short(text)}");
    }
    catch (OperationCanceledException)
    {
        return "IDŐTÚLLÉPÉS (20 mp)";
    }
    catch (Exception ex) when (ex is McpException or HttpRequestException)
    {
        return $"KIVÉTEL: {Short(ex.Message)}";
    }
}

static string Short(string text, int max = 90) => text.Length <= max ? text : text[..max] + "…";

static async Task WaitForPortAsync(Uri url)
{
    for (int i = 0; i < 120; i++)
    {
        try
        {
            using TcpClient tcp = new();
            await tcp.ConnectAsync(url.Host, url.Port);
            return;
        }
        catch (SocketException)
        {
            await Task.Delay(250);
        }
    }
    throw new TimeoutException($"A szerver 30 mp alatt sem indult el: {url}");
}

sealed class SyncProgress(Action onReport) : IProgress<ProgressNotificationValue>
{
    public void Report(ProgressNotificationValue value) => onReport();
}
