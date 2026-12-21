#:sdk Microsoft.NET.Sdk.Web
#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 11. lecke: State and the StreamableHTTP transport): vízszintes skálázás.
// Két DocumentMcpServer-példány (A, B) HTTP-n, előttük egy kis saját terheléselosztó (reverse proxy, ASP.NET Core),
// előtte egy rendes SDK-kliens. A terheléselosztó két módban fut:
//   körbeforgó (round-robin): minden kérés a következő példányhoz megy;
//   ragadós (session affinity): a munkamenet-azonosítós kérések ahhoz a példányhoz mennek, amelyik a munkamenetet nyitotta.
// Négy forgatókönyv: Stateful + körbeforgó, Stateful + ragadós, Stateless + körbeforgó (2025-11-25 és 2026-07-28).
// Minden kérésnél kiírja, melyik példány kapta, és mi lett az eredménye. Claude nélkül (a samplingre kamu válasz).
// Futtatás: dotnet run 11-loadbalancercheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = Encoding.UTF8;
string serverProject = args[0];
string rootUri = new Uri(Path.GetTempPath()).AbsoluteUri;

await ScenarioAsync("1) Stateful szerverek, körbeforgó terheléselosztó", "Stateful", sticky: false, "2025-11-25", 5811);
await ScenarioAsync("2) Stateful szerverek, ragadós terheléselosztó (session affinity)", "Stateful", sticky: true, "2025-11-25", 5821);
await ScenarioAsync("3) Stateless szerverek, körbeforgó terheléselosztó, 2025-11-25", "Stateless", sticky: false, "2025-11-25", 5831);
await ScenarioAsync("4) Stateless szerverek, körbeforgó terheléselosztó, 2026-07-28", "Stateless", sticky: false, "2026-07-28", 5841);

async Task ScenarioAsync(string title, string mode, bool sticky, string protocol, int basePort)
{
    Console.WriteLine($"===== {title}");
    string[] backends = [$"http://127.0.0.1:{basePort + 1}", $"http://127.0.0.1:{basePort + 2}"];
    List<Process> servers = [.. backends.Select(url => Process.Start(new ProcessStartInfo("dotnet",
        ["run", "--no-build", "--project", serverProject, "--", "--http", url, "--session-mode", mode])
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    })!)];
    foreach (Process server in servers)
    {
        _ = server.StandardOutput.ReadToEndAsync();
        _ = server.StandardError.ReadToEndAsync();
    }

    LoadBalancer balancer = new(backends, sticky);
    WebApplication proxy = balancer.Build($"http://127.0.0.1:{basePort}");
    try
    {
        foreach (string url in backends)
            await WaitForPortAsync(new Uri(url).Port);
        await proxy.StartAsync();
        await RunClientAsync($"http://127.0.0.1:{basePort}", protocol);
        if (sticky)
        {
            // Egy második kliens: az új munkamenet a következő példányhoz kerül, és utána ott is marad.
            Console.WriteLine("   ── második kliens");
            await RunClientAsync($"http://127.0.0.1:{basePort}", protocol);
        }
        Console.WriteLine($"   ── kérések példányonként: A={balancer.Counts[0]}, B={balancer.Counts[1]}");
    }
    finally
    {
        await proxy.StopAsync();
        await proxy.DisposeAsync();
        foreach (Process server in servers)
            server.Kill(entireProcessTree: true);
    }
    Console.WriteLine();
}

async Task RunClientAsync(string url, string protocol)
{
    McpClientOptions options = new() { ProtocolVersion = protocol };
    options.Handlers.RootsHandler = (_, _) => ValueTask.FromResult(new ListRootsResult { Roots = [new Root { Uri = rootUri, Name = "Temp" }] });
    options.Handlers.SamplingHandler = (_, _, _) => ValueTask.FromResult(new CreateMessageResult
    {
        Role = Role.Assistant,
        Model = "kamu-modell",
        Content = [new TextContentBlock { Text = "KAMU ÖSSZEFOGLALÓ" }],
        StopReason = "endTurn",
    });

    McpClient client;
    try
    {
        client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(url),
            TransportMode = HttpTransportMode.StreamableHttp,
        }), options);
    }
    catch (Exception ex) when (ex is McpException or HttpRequestException)
    {
        Console.WriteLine($"   kliens: KAPCSOLÓDÁSI HIBA: {Short(ex.Message)}");
        return;
    }

    await using (client)
    {
        Console.WriteLine($"   kliens: kapcsolódva, protokoll {client.NegotiatedProtocolVersion}, munkamenet: {(client.SessionId is { } s ? s[..8] + "…" : "nincs")}");
        int progress = 0;
        await CallAsync(client, "add", new() { ["a"] = 5, ["b"] = 3 }, new SyncProgress(() => Interlocked.Increment(ref progress)));
        Console.WriteLine($"   kliens:   (haladásértesítés: {progress})");
        await CallAsync(client, "list_roots", []);
        await CallAsync(client, "summarize", new() { ["textToSummarize"] = "Az MCP egy nyílt szabvány." });
        await CallAsync(client, "add", new() { ["a"] = 1, ["b"] = 2 });
    }
}

static async Task CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments, IProgress<ProgressNotificationValue>? progress = null)
{
    using CancellationTokenSource cts = new(TimeSpan.FromSeconds(15));
    string outcome;
    try
    {
        CallToolResult result = await client.CallToolAsync(tool, arguments, progress, cancellationToken: cts.Token);
        string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
        outcome = (result.IsError == true ? "HIBA: " : "OK: ") + Short(text.Replace($"An error occurred invoking '{tool}': ", "").ReplaceLineEndings(" "));
    }
    catch (OperationCanceledException)
    {
        outcome = "IDŐTÚLLÉPÉS (15 mp)";
    }
    catch (Exception ex) when (ex is McpException or HttpRequestException)
    {
        outcome = "KIVÉTEL: " + Short(ex.Message);
    }
    Console.WriteLine($"   kliens: {tool} → {outcome}");
}

static string Short(string text, int max = 110) => text.Length <= max ? text : text[..max] + "…";

static async Task WaitForPortAsync(int port)
{
    for (int i = 0; i < 120; i++)
    {
        try
        {
            using TcpClient tcp = new();
            await tcp.ConnectAsync("127.0.0.1", port);
            return;
        }
        catch (SocketException)
        {
            await Task.Delay(250);
        }
    }
    throw new TimeoutException($"A szerver 30 mp alatt sem indult el (port {port}).");
}

sealed class SyncProgress(Action onReport) : IProgress<ProgressNotificationValue>
{
    public void Report(ProgressNotificationValue value) => onReport();
}

/// <summary>
/// Egyszerű HTTP reverse proxy két háttérpéldánnyal. Minden kérést továbbít (metódus, fejlécek, törzs), a választ
/// folyamként adja vissza (SSE-nél darabonként flush-ol), és kiírja, melyik példány kapta a kérést.
/// </summary>
sealed class LoadBalancer(string[] backends, bool sticky)
{
    private static readonly HashSet<string> HopByHop = new(StringComparer.OrdinalIgnoreCase)
        { "Host", "Connection", "Transfer-Encoding", "Keep-Alive", "Content-Length", "Content-Type" };

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Dictionary<string, int> _sessionToBackend = [];
    private int _next;

    public int[] Counts { get; } = new int[backends.Length];

    public WebApplication Build(string url)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.ClearProviders();
        WebApplication app = builder.Build();
        app.Run(ForwardAsync);
        return app;
    }

    private async Task ForwardAsync(HttpContext context)
    {
        string body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        string? session = context.Request.Headers["mcp-session-id"].FirstOrDefault();

        int index;
        lock (_sessionToBackend)
        {
            index = sticky && session is not null && _sessionToBackend.TryGetValue(session, out int pinned)
                ? pinned
                : _next++ % backends.Length;
            Counts[index]++;
        }

        HttpRequestMessage request = new(new HttpMethod(context.Request.Method), backends[index] + context.Request.Path);
        if (body.Length > 0)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        foreach ((string name, Microsoft.Extensions.Primitives.StringValues values) in context.Request.Headers)
        {
            if (!HopByHop.Contains(name))
                request.Headers.TryAddWithoutValidation(name, values.ToArray());
        }

        using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        if (response.Headers.TryGetValues("mcp-session-id", out IEnumerable<string>? ids))
        {
            lock (_sessionToBackend)
                _sessionToBackend.TryAdd(ids.Single(), index);
        }

        Console.WriteLine($"   LB:     {context.Request.Method,-6} {Describe(body),-26} → {"AB"[index]}  {(int)response.StatusCode}{(session is null ? "" : "  (munkamenet: " + session[..8] + "…)")}");

        context.Response.StatusCode = (int)response.StatusCode;
        foreach ((string name, IEnumerable<string> values) in response.Headers.Concat(response.Content.Headers))
        {
            if (!HopByHop.Contains(name) || name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                context.Response.Headers[name] = values.ToArray();
        }

        await using Stream upstream = await response.Content.ReadAsStreamAsync(context.RequestAborted);
        byte[] buffer = new byte[8192];
        try
        {
            int read;
            while ((read = await upstream.ReadAsync(buffer, context.RequestAborted)) > 0)
            {
                await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);   // az SSE-események ne ragadjanak a proxyban
            }
        }
        catch (OperationCanceledException)
        {
            // a kliens lezárta a kapcsolatot (pl. a GET-folyamot a végén)
        }
    }

    // A JSON-RPC metódus (és tools/call-nál az eszköz neve), vagy hogy ez válasz a szerver egy kérésére.
    private static string Describe(string body)
    {
        if (body.Length == 0)
            return "(törzs nélkül)";
        JsonNode? node = JsonNode.Parse(body);
        string? method = (string?)node?["method"];
        if (method is null)
            return $"(válasz a szerver #{node?["id"]?.ToJsonString()} kérésére)";
        return method == "tools/call" ? $"tools/call {(string?)node!["params"]?["name"]}" : method;
    }
}
