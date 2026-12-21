#:property PublishAot=false
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

// Ellenőrző (MCP: Advanced topics, 8. lecke: The STDIO transport): a DocumentMcpServer-rel kézzel írt JSON-sorokkal
// beszélgetünk, MCP SDK nélkül – mintha a terminálba gépelnénk. A szerver gyerekfolyamat, a kliens a stdin-jére ír,
// a szerver a stdout-jára válaszol, a naplója a stderr-re megy.
// Forgatókönyvek:
//   A) 2025-11-25: a háromlépéses kézfogás, eszközlista, add haladással, és a négy irány (a szerver roots/list kérésére
//      kézzel válaszolunk), végül egy nem JSON sor;
//   B) kézfogás nélkül azonnal tools/call;
//   C) 2026-07-28: kézfogás nélkül, server/discover, majd tools/call a kérésenkénti _meta-val.
// Futtatás: dotnet run 08-stdiocheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = Encoding.UTF8;
string serverProject = args[0];
string tempUri = new Uri(Path.GetTempPath()).AbsoluteUri;

await ScenarioAsync("A) 2025-11-25: kézfogás, majd a négy irány", async s =>
{
    s.Note("1. kézfogás: initialize kérés → eredmény → initialized értesítés");
    await s.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{"roots":{}},"clientInfo":{"name":"kezi-kliens","version":"1.0"}}}""");
    await s.ReceiveAsync();
    await s.SendAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");

    s.Note("2. eszközlista (csak a nevek)");
    await s.SendAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
    JsonNode tools = await s.ReceiveAsync(print: false);
    s.Note("   eszközök: " + string.Join(", ", tools["result"]!["tools"]!.AsArray().Select(t => (string?)t!["name"])));

    s.Note("3. kliens → szerver kérés, szerver → kliens értesítések és eredmény (add, progressToken-nel)");
    await s.SendAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"progressToken":"p1"}}}""");
    await s.ReceiveUntilResponseAsync(3);

    s.Note("4. szerver → kliens kérés (roots/list) a list_roots közben; a kliens kézzel válaszol a stdin-en");
    await s.SendAsync("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_roots","arguments":{}}}""");
    JsonNode serverRequest = await s.ReceiveAsync();
    string serverRequestId = serverRequest["id"]!.ToJsonString();
    await s.SendAsync($$$"""{"jsonrpc":"2.0","id":{{{serverRequestId}}},"result":{"roots":[{"uri":"{{{tempUri}}}","name":"Temp"}]}}""");
    await s.ReceiveUntilResponseAsync(4);

    s.Note("5. nem JSON sor a stdin-en");
    await s.SendAsync("ez nem JSON");
    try
    {
        await s.ReceiveAsync(timeout: TimeSpan.FromSeconds(3));
    }
    catch (TimeoutException ex)
    {
        s.Note($"   {ex.Message} (a JSON-RPC 2.0 erre -32700 Parse error választ írna elő)");
    }
    s.Note("   …és utána is él-e a kapcsolat?");
    await s.SendAsync("""{"jsonrpc":"2.0","id":5,"method":"ping"}""");
    await s.ReceiveUntilResponseAsync(5);
});

await ScenarioAsync("B) kézfogás nélkül azonnal tools/call (protokollverzió nélkül)", async s =>
{
    await s.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3}}}""");
    await s.ReceiveAsync(timeout: TimeSpan.FromSeconds(5));
});

await ScenarioAsync("C) 2026-07-28: kézfogás nélkül, a környezet minden kérés _meta-jában", async s =>
{
    await s.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"server/discover","params":{}}""");
    await s.ReceiveAsync();
    s.Note("ugyanez a protokollverzióval a _meta-ban");
    await s.SendAsync("""{"jsonrpc":"2.0","id":3,"method":"server/discover","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28"}}}""");
    await s.ReceiveAsync();
    s.Note("és a kliens képességeivel is");
    await s.SendAsync("""{"jsonrpc":"2.0","id":4,"method":"server/discover","params":{"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{}}}}""");
    await s.ReceiveAsync();
    await s.SendAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"kezi-kliens","version":"1.0"},"io.modelcontextprotocol/clientCapabilities":{}}}}""");
    await s.ReceiveUntilResponseAsync(2);
});

async Task ScenarioAsync(string title, Func<Session, Task> body)
{
    Console.WriteLine($"===== {title}");
    using Process server = Process.Start(new ProcessStartInfo("dotnet", ["run", "--no-build", "--project", serverProject])
    {
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        StandardInputEncoding = new UTF8Encoding(false),
        StandardOutputEncoding = Encoding.UTF8,
    })!;
    List<string> stderr = [];
    server.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (stderr) stderr.Add(e.Data); };
    server.BeginErrorReadLine();

    try
    {
        await body(new Session(server));
    }
    catch (TimeoutException ex)
    {
        Console.WriteLine($"   !! {ex.Message}");
    }

    // A stdin lezárása = a kliens kilépett: a stdio-szerver erre leáll.
    server.StandardInput.Close();
    bool exited = server.WaitForExit(10_000);
    Console.WriteLine($"   ── stdin lezárva → a szerver {(exited ? $"kilépett (kód: {server.ExitCode})" : "10 mp alatt sem lépett ki")}");
    lock (stderr)
    {
        Console.WriteLine($"   ── a szerver stderr-je: {stderr.Count} sor" + (stderr.Count > 0 ? $", az első: {Short(stderr[0])}" : ""));
    }
    Console.WriteLine();
}

static string Short(string text, int max = 230) => text.Length <= max ? text : text[..max] + "…";

sealed class Session(Process server)
{
    public void Note(string text) => Console.WriteLine($"   ── {text}");

    public async Task SendAsync(string line)
    {
        Console.WriteLine($"   → {Short(line)}");
        await server.StandardInput.WriteLineAsync(line);
        await server.StandardInput.FlushAsync();
    }

    /// <summary>A következő stdout-sor. Ha a szerver nem válaszol időben, <see cref="TimeoutException"/>.</summary>
    public async Task<JsonNode> ReceiveAsync(bool print = true, TimeSpan? timeout = null)
    {
        using CancellationTokenSource cts = new(timeout ?? TimeSpan.FromSeconds(30));
        string? line;
        try
        {
            line = await server.StandardOutput.ReadLineAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"nincs válasz {(timeout ?? TimeSpan.FromSeconds(30)).TotalSeconds:0} mp alatt");
        }
        if (line is null)
            throw new TimeoutException("a szerver lezárta a stdout-ot");
        if (print)
            Console.WriteLine($"   ← {Short(line)}");
        try
        {
            return JsonNode.Parse(line)!;
        }
        catch (System.Text.Json.JsonException)
        {
            Console.WriteLine("     (ez nem JSON: a stdout-ra a protokollon kívül került valami)");
            return new JsonObject();
        }
    }

    /// <summary>Sorokat olvas (értesítések, a szerver kérései), amíg a megadott azonosítójú válasz meg nem jön.</summary>
    public async Task ReceiveUntilResponseAsync(int id)
    {
        while (true)
        {
            JsonNode message = await ReceiveAsync();
            if (message["method"] is null && message["id"]?.ToJsonString() == id.ToString())
                return;
        }
    }

    private static string Short(string text, int max = 230) => text.Length <= max ? text : text[..max] + "…";
}
