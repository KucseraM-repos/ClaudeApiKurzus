#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 7. lecke: JSON message types): lehallgatja a kliens és a DocumentMcpServer közötti
// JSON-RPC forgalmat (stdio: soronként egy JSON-üzenet), és minden üzenetről kiírja az irányát és a fajtáját
// (kérés / eredmény / értesítés). Mindkét protokollon ugyanaz a forgatókönyv, Claude nélkül:
//   1) kapcsolódás, 2) naplószint kérése, 3) add(5, 3) haladásjelzéssel (értesítések a szervertől),
//   4) list_roots (a szerver kéri a gyökereket a klienstől), 5) summarize (a szerver sampling-kérése, kamu válasszal).
// A szervert maga indítja, a stdin/stdout-ját egy lehallgató streamen át adja a StreamClientTransport-nak.
// Futtatás: dotnet run 07-messagescheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = Encoding.UTF8;
string serverProject = args[0];
string rootDir = Path.GetTempPath();

foreach (string? version in new string?[] { "2025-11-25", null })
{
    Console.WriteLine($"===== Kért protokollverzió: {version ?? "alapértelmezett (a legújabb)"}");
    List<(char Direction, string Json)> log = [];

    using Process server = Process.Start(new ProcessStartInfo("dotnet", ["run", "--no-build", "--project", serverProject])
    {
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    })!;
    _ = server.StandardError.ReadToEndAsync();   // a szerver naplója a stderr-en; nem kell, csak ne teljen be

    // A kliens felől nézve: amit a szerver stdin-jére írunk, az kliens → szerver (C→S), amit a stdout-járól olvasunk, S→C.
    TapStream toServer = new(server.StandardInput.BaseStream, json => { lock (log) log.Add(('→', json)); });
    TapStream fromServer = new(server.StandardOutput.BaseStream, json => { lock (log) log.Add(('←', json)); });

    McpClientOptions options = new() { ProtocolVersion = version };
    options.Handlers.RootsHandler = (_, _) => ValueTask.FromResult(new ListRootsResult
    {
        Roots = [new Root { Uri = new Uri(rootDir).AbsoluteUri, Name = "Temp" }],
    });
    options.Handlers.SamplingHandler = (_, _, _) => ValueTask.FromResult(new CreateMessageResult
    {
        Role = Role.Assistant,
        Model = "kamu-modell",
        Content = [new TextContentBlock { Text = "KAMU ÖSSZEFOGLALÓ" }],
        StopReason = "endTurn",
    });

    await using (McpClient client = await McpClient.CreateAsync(new StreamClientTransport(toServer, fromServer), options))
    {
        Mark(log, $"kapcsolódva, protokoll: {client.NegotiatedProtocolVersion}");
        try
        {
            await client.SetLoggingLevelAsync(LoggingLevel.Info);
        }
        catch (McpProtocolException ex)
        {
            Mark(log, $"logging/setLevel hiba: {ex.Message}");
        }

        Mark(log, "add(5, 3) haladásjelzéssel");
        await client.CallToolAsync("add", new Dictionary<string, object?> { ["a"] = 5, ["b"] = 3 }, new SyncProgress());
        Mark(log, "list_roots");
        await client.CallToolAsync("list_roots", new Dictionary<string, object?>());
        Mark(log, "summarize (sampling)");
        await client.CallToolAsync("summarize", new Dictionary<string, object?> { ["textToSummarize"] = "Az MCP egy nyílt szabvány." });
        await Task.Delay(300);   // a késve érkező értesítések is bekerüljenek
    }

    Print(log);
    server.WaitForExit(5000);
    Console.WriteLine();
}

static void Mark(List<(char, string)> log, string text)
{
    lock (log) log.Add(('#', text));
}

static void Print(List<(char Direction, string Json)> log)
{
    Dictionary<string, int> counts = [];
    string? firstAddRequestId = null;
    string? addRequest = null, addResult = null;
    string? inputRequired = null, retry = null;   // az első MRTR-eredmény és a kliens újraküldött kérése
    int n = 0;
    foreach ((char direction, string json) in log)
    {
        if (direction == '#')
        {
            Console.WriteLine($"   ── {json}");
            continue;
        }
        JsonObject message = JsonNode.Parse(json)!.AsObject();
        string? method = (string?)message["method"];
        string id = message["id"]?.ToJsonString() ?? "";
        string kind = (method, id.Length > 0) switch
        {
            (not null, true) => "kérés",
            (not null, false) => "értesítés",
            _ when message["error"] is not null => "hiba",
            _ when message["result"]?["inputRequests"] is not null => "eredmény: input kell (MRTR)",
            _ => "eredmény",
        };
        string who = direction == '→' ? "kliens → szerver" : "szerver → kliens";
        counts[$"{who}: {kind}"] = counts.GetValueOrDefault($"{who}: {kind}") + 1;

        string label = method ?? $"(válasz a #{id} kérésre)";
        if (method == "tools/call")
            label += $" {(string?)message["params"]?["name"]}";
        if (message["result"]?["inputRequests"] is JsonObject inputs)
            label += $" kért input: {string.Join(", ", inputs.Select(p => (string?)p.Value?["method"]))}";
        Console.WriteLine($"   {++n,3}. {direction} {kind,-28} {(id.Length > 0 ? "id=" + id : ""),-7} {label}");

        if (method == "tools/call" && (string?)message["params"]?["name"] == "add" && firstAddRequestId is null)
        {
            firstAddRequestId = id;
            addRequest = json;
        }
        else if (method is null && id == firstAddRequestId && addResult is null)
        {
            addResult = json;
        }

        if (inputRequired is null && kind.StartsWith("eredmény: input", StringComparison.Ordinal))
            inputRequired = json;
        else if (inputRequired is not null && retry is null && method == "tools/call")
            retry = json;
    }

    Console.WriteLine("   Összesítés:");
    foreach ((string key, int count) in counts.OrderBy(c => c.Key))
        Console.WriteLine($"      {key}: {count}");

    JsonSerializerOptions pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    Console.WriteLine("   Az add kérés és eredmény, ahogy a vezetéken ment:");
    Console.WriteLine(Indent(JsonNode.Parse(addRequest!)!.ToJsonString(pretty)));
    Console.WriteLine(Indent(JsonNode.Parse(addResult!)!.ToJsonString(pretty)));

    if (inputRequired is not null && retry is not null)
    {
        // A _meta-ban minden kérésnél ott a protokollverzió, a kliens adatai és képességei: ezt itt elhagyjuk.
        Console.WriteLine("   Az első „input kell” eredmény és a kliens újraküldött kérése (a _meta nélkül):");
        foreach (string json in new[] { inputRequired, retry })
        {
            JsonNode node = JsonNode.Parse(json)!;
            node["params"]?.AsObject().Remove("_meta");
            node["result"]?.AsObject().Remove("_meta");
            Console.WriteLine(Indent(node.ToJsonString(pretty)));
        }
    }
}

static string Indent(string text) => string.Join('\n', text.Split('\n').Select(line => "      " + line));

/// <summary>A haladásértesítéseket elnyelő IProgress (a lényeg, hogy a kérés progressToken-t kapjon).</summary>
sealed class SyncProgress : IProgress<ProgressNotificationValue>
{
    public void Report(ProgressNotificationValue value) { }
}

/// <summary>
/// Átlátszó stream-csomagoló, amely a rajta átmenő bájtokat sorokra bontja, és minden teljes sort (egy JSON-RPC
/// üzenetet) átad a <paramref name="onLine"/>-nak. Írásra és olvasásra is működik.
/// </summary>
sealed class TapStream(Stream inner, Action<string> onLine) : Stream
{
    private readonly List<byte> _pending = [];

    public override bool CanRead => inner.CanRead;
    public override bool CanWrite => inner.CanWrite;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) => Tap(buffer.AsSpan(offset, inner.Read(buffer, offset, count)));
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await inner.ReadAsync(buffer, cancellationToken);
        return Tap(buffer.Span[..read]);
    }
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count)
    {
        Tap(buffer.AsSpan(offset, count));
        inner.Write(buffer, offset, count);
    }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Tap(buffer.Span);
        return inner.WriteAsync(buffer, cancellationToken);
    }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }

    private int Tap(ReadOnlySpan<byte> bytes)
    {
        lock (_pending)
        {
            foreach (byte b in bytes)
            {
                if (b == (byte)'\n')
                {
                    string line = Encoding.UTF8.GetString([.. _pending]).TrimEnd('\r');
                    _pending.Clear();
                    if (line.Length > 0)
                        onLine(line);
                }
                else
                {
                    _pending.Add(b);
                }
            }
        }
        return bytes.Length;
    }
}
