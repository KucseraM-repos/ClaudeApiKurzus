#:property PublishAot=false
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

// Ellenőrző (MCP: Advanced topics, 10. lecke: StreamableHTTP in depth): a DocumentMcpServer HTTP-módjával nyers
// HTTP-kérésekkel beszélgetünk, MCP SDK nélkül, hogy látszódjon a lecke mechanizmusa: az mcp-session-id fejléc, a GET-tel
// nyitott fő SSE-folyam, és az eszközhívások saját SSE-folyama. Minden üzenetnél kiírja, melyik folyamon jött.
//   A) Stateful szerver, 2025-11-25: kézfogás → GET-folyam → naplószint → add (haladás + napló) → list_roots (a szerver
//      kérésére egy külön POST-tal válaszolunk) → munkamenet nélküli és ismeretlen munkamenetű kérés → DELETE;
//   B) Stateless szerver: kézfogás, GET;
//   C) 2026-07-28: egyetlen önálló POST, munkamenet nélkül.
// Futtatás: dotnet run 10-rawhttpcheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = Encoding.UTF8;
string serverProject = args[0];
Stopwatch clock = Stopwatch.StartNew();
object consoleLock = new();
string tempUri = new Uri(Path.GetTempPath()).AbsoluteUri;

await WithServerAsync("Stateful", 5801, async url =>
{
    Console.WriteLine("===== A) Stateful szerver, 2025-11-25");
    using HttpClient http = new() { BaseAddress = new Uri(url), Timeout = Timeout.InfiniteTimeSpan };

    Note("1. initialize (munkamenet-azonosító nélkül)");
    HttpResponseMessage init = await PostAsync(http, null, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{"roots":{}},"clientInfo":{"name":"nyers-http","version":"1.0"}}}""");
    string session = init.Headers.GetValues("mcp-session-id").Single();
    await ReadBodyAsync(init, "POST initialize");

    Note("2. notifications/initialized, már a munkamenet-azonosítóval");
    await ReadBodyAsync(await PostAsync(http, session, """{"jsonrpc":"2.0","method":"notifications/initialized"}"""), "POST initialized");

    Note("3. GET: a fő SSE-folyam megnyitása (a háttérben olvassuk tovább)");
    HttpRequestMessage get = new(HttpMethod.Get, "");
    get.Headers.Accept.ParseAdd("text/event-stream");
    AddMcpHeaders(get, session);
    HttpResponseMessage getResponse = await http.SendAsync(get, HttpCompletionOption.ResponseHeadersRead);
    PrintHeaders(getResponse, "GET");
    using CancellationTokenSource stopGet = new();
    Task getReader = ReadSseAsync(getResponse, "GET-folyam", null, stopGet.Token);

    Note("4. logging/setLevel info");
    await ReadBodyAsync(await PostAsync(http, session, """{"jsonrpc":"2.0","id":2,"method":"logging/setLevel","params":{"level":"info"}}"""), "POST setLevel");

    Note("5. tools/call add (progressToken-nel): hol jön a haladás, a napló és az eredmény?");
    await ReadBodyAsync(await PostAsync(http, session, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"progressToken":"p1"}}}"""), "POST add");
    await Task.Delay(300);

    Note("6. tools/call list_roots: a szerver roots/list kérésére külön POST-tal válaszolunk");
    HttpResponseMessage rootsCall = await PostAsync(http, session, """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_roots","arguments":{}}}""");
    await ReadBodyAsync(rootsCall, "POST list_roots", async serverRequest =>
    {
        string id = serverRequest["id"]!.ToJsonString();
        Note($"   a szerver kérésére (id={id}) a válasz egy új POST-ban megy");
        await ReadBodyAsync(await PostAsync(http, session, $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"roots":[{"uri":"{{{tempUri}}}","name":"Temp"}]}}"""), "POST roots-válasz");
    });

    Note("7. kérés munkamenet-azonosító nélkül, illetve ismeretlennel");
    await ReadBodyAsync(await PostAsync(http, null, """{"jsonrpc":"2.0","id":5,"method":"ping"}"""), "POST azonosító nélkül");
    await ReadBodyAsync(await PostAsync(http, "nincs-ilyen-munkamenet", """{"jsonrpc":"2.0","id":6,"method":"ping"}"""), "POST ismeretlen azonosítóval");

    Note("8. DELETE: a munkamenet lezárása, utána ping a régi azonosítóval");
    HttpRequestMessage delete = new(HttpMethod.Delete, "");
    AddMcpHeaders(delete, session);
    PrintHeaders(await http.SendAsync(delete), "DELETE");
    await Task.WhenAny(getReader, Task.Delay(2000));
    await ReadBodyAsync(await PostAsync(http, session, """{"jsonrpc":"2.0","id":7,"method":"ping"}"""), "POST a törölt munkamenettel");
    stopGet.Cancel();
});

await WithServerAsync("Stateless", 5802, async url =>
{
    Console.WriteLine("===== B) Stateless szerver, 2025-11-25");
    using HttpClient http = new() { BaseAddress = new Uri(url) };
    await ReadBodyAsync(await PostAsync(http, null, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{"roots":{}},"clientInfo":{"name":"nyers-http","version":"1.0"}}}"""), "POST initialize");
    HttpRequestMessage get = new(HttpMethod.Get, "");
    get.Headers.Accept.ParseAdd("text/event-stream");
    PrintHeaders(await http.SendAsync(get), "GET");
    await ReadBodyAsync(await PostAsync(http, null, """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"progressToken":"p1"}}}"""), "POST add");

    Console.WriteLine("===== C) Stateless szerver, 2026-07-28: egyetlen önálló kérés (a hiányzó fejlécek lépésenként)");
    const string call = """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"progressToken":"p2","io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"nyers-http","version":"1.0"},"io.modelcontextprotocol/clientCapabilities":{}}}}""";
    await ReadBodyAsync(await PostAsync(http, null, call, protocolVersion: "2026-07-28"), "POST add");
    Note("+ Mcp-Method: tools/call");
    await ReadBodyAsync(await PostAsync(http, null, call, protocolVersion: "2026-07-28", extraHeaders: [("Mcp-Method", "tools/call")]), "POST add");
    Note("+ Mcp-Name: add");
    await ReadBodyAsync(await PostAsync(http, null, call, protocolVersion: "2026-07-28", extraHeaders: [("Mcp-Method", "tools/call"), ("Mcp-Name", "add")]), "POST add");
});

async Task WithServerAsync(string mode, int port, Func<string, Task> body)
{
    string url = $"http://127.0.0.1:{port}/";
    using Process server = Process.Start(new ProcessStartInfo("dotnet", ["run", "--no-build", "--project", serverProject, "--", "--http", url.TrimEnd('/'), "--session-mode", mode])
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    })!;
    _ = server.StandardOutput.ReadToEndAsync();
    _ = server.StandardError.ReadToEndAsync();
    try
    {
        await WaitForPortAsync(port);
        clock.Restart();
        await body(url);
    }
    finally
    {
        server.Kill(entireProcessTree: true);
    }
    Console.WriteLine();
}

async Task<HttpResponseMessage> PostAsync(HttpClient http, string? session, string json, string protocolVersion = "2025-11-25",
    (string Name, string Value)[]? extraHeaders = null)
{
    Print("POST", "→", Short(json));
    HttpRequestMessage request = new(HttpMethod.Post, "") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");
    AddMcpHeaders(request, session, protocolVersion);
    foreach ((string name, string value) in extraHeaders ?? [])
        request.Headers.Add(name, value);
    return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
}

static void AddMcpHeaders(HttpRequestMessage request, string? session, string protocolVersion = "2025-11-25")
{
    if (session is not null)
        request.Headers.Add("mcp-session-id", session);
    request.Headers.Add("mcp-protocol-version", protocolVersion);
}

// A válasz fejlécei, aztán a törzse: SSE-folyamnál eseményenként (amíg a szerver le nem zárja), egyébként egyben.
async Task ReadBodyAsync(HttpResponseMessage response, string label, Func<JsonNode, Task>? onServerRequest = null)
{
    PrintHeaders(response, label);
    if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
    {
        await ReadSseAsync(response, $"{label}-folyam", onServerRequest, CancellationToken.None);
    }
    else
    {
        string body = await response.Content.ReadAsStringAsync();
        if (body.Length > 0)
            Print(label, "←", Short(body));
    }
}

async Task ReadSseAsync(HttpResponseMessage response, string label, Func<JsonNode, Task>? onServerRequest, CancellationToken cancellationToken)
{
    try
    {
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync(cancellationToken));
        StringBuilder data = new();
        string? eventId = null;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.StartsWith("data:", StringComparison.Ordinal))
                data.Append(line[5..].TrimStart());
            else if (line.StartsWith("id:", StringComparison.Ordinal))
                eventId = line[3..].Trim();
            else if (line.Length == 0 && data.Length > 0)
            {
                string json = data.ToString();
                data.Clear();
                Print(label, "←", (eventId is null ? "" : $"[id: {Short(eventId, 12)}] ") + Short(json));
                eventId = null;
                JsonNode message = JsonNode.Parse(json)!;
                if (message["method"] is not null && message["id"] is not null && onServerRequest is not null)
                    await onServerRequest(message);
            }
        }
        Print(label, "■", "a folyam lezárult");
    }
    catch (OperationCanceledException)
    {
    }
    catch (IOException)
    {
        Print(label, "■", "a kapcsolat megszakadt");
    }
}

void PrintHeaders(HttpResponseMessage response, string label)
{
    string session = response.Headers.TryGetValues("mcp-session-id", out IEnumerable<string>? values) ? $", mcp-session-id: {Short(values.Single(), 12)}" : "";
    Print(label, "←", $"HTTP {(int)response.StatusCode} {response.StatusCode}, {response.Content.Headers.ContentType?.MediaType ?? "törzs nélkül"}{session}");
}

void Note(string text)
{
    lock (consoleLock) Console.WriteLine($"   ── {text}");
}

void Print(string channel, string arrow, string text)
{
    lock (consoleLock) Console.WriteLine($"   {clock.ElapsedMilliseconds,5} ms  {channel,-30} {arrow} {text}");
}

static string Short(string text, int max = 150) => text.Length <= max ? text : text[..max] + "…";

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
