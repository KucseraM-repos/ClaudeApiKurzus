#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző (MCP: Advanced topics, 6. lecke): a DocumentMcpServer roots-eszközei (list_roots, read_dir, file_info)
// Claude nélkül, mindkét protokollon. Egy ideiglenes mappában: Movies (gyökér, benne biking.mp4) és Documents (nem gyökér).
// Három kliens: gyökerekkel (a kurzus kliense), gyökerek nélkül (nincs roots-kezelő), és egy, amely ugyanazt a
// kezelőt adja, de a gyökérlistát menet közben bővíti (a szerver minden hívásnál újra lekéri).
// Futtatás: dotnet run 06-rootscheck.cs -- <DocumentMcpServer.csproj>
Console.OutputEncoding = System.Text.Encoding.UTF8;
string serverProject = args[0];

string sandbox = Path.Combine(Path.GetTempPath(), "rootscheck-" + Guid.NewGuid().ToString("N")[..8]);
string movies = Path.Combine(sandbox, "Movies");
string documents = Path.Combine(sandbox, "Documents");
Directory.CreateDirectory(Path.Combine(movies, "Summer"));
Directory.CreateDirectory(documents);
File.WriteAllText(Path.Combine(movies, "biking.mp4"), "nem igazi videó");
File.WriteAllText(Path.Combine(documents, "secret.txt"), "titok");
Console.WriteLine($"Ideiglenes mappa: {sandbox}  (gyökér: Movies)");

(string Tool, Dictionary<string, object?> Args)[] calls =
[
    ("list_roots", []),
    ("read_dir", new() { ["path"] = movies }),
    ("file_info", new() { ["path"] = Path.Combine(movies, "biking.mp4") }),
    ("read_dir", new() { ["path"] = documents }),
    ("file_info", new() { ["path"] = Path.Combine(movies, "..", "Documents", "secret.txt") }),
    ("read_dir", new() { ["path"] = @"\\example-server\share" }),
];

try
{
    foreach (string? version in new string?[] { null, "2025-11-25" })
    {
        Console.WriteLine();
        Console.WriteLine($"===== Kért protokollverzió: {version ?? "alapértelmezett (a legújabb)"}");

        List<Root> roots = [new() { Uri = new Uri(movies).AbsoluteUri, Name = "Movies" }];
        await RunAsync("1) gyökerekkel (a kurzus kliense)", version, roots, calls);
        await RunAsync("2) roots-kezelő nélkül", version, null, calls[..2]);

        // 3) A kezelő ugyanazt a listát adja vissza, amit közben bővítünk: a szerver minden hívásnál újra kérdez.
        List<Root> growing = [new() { Uri = new Uri(movies).AbsoluteUri, Name = "Movies" }];
        await RunAsync("3) gyökérlista menet közben bővítve", version, growing,
            [calls[3]], before: () => growing.Add(new() { Uri = new Uri(documents).AbsoluteUri, Name = "Documents" }));
    }
}
finally
{
    Directory.Delete(sandbox, recursive: true);
}

async Task RunAsync(string title, string? protocolVersion, List<Root>? roots,
    (string Tool, Dictionary<string, object?> Args)[] toolCalls, Action? before = null)
{
    Console.WriteLine($"--- {title}");
    McpClientOptions options = new() { ProtocolVersion = protocolVersion };
    int requests = 0;
    if (roots is not null)
    {
        options.Handlers.RootsHandler = (_, _) =>
        {
            requests++;
            return ValueTask.FromResult(new ListRootsResult { Roots = [.. roots] });
        };
    }

    await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
    {
        Name = "rootscheck",
        Command = "dotnet",
        Arguments = ["run", "--no-build", "--project", serverProject],
    }), options);
    Console.WriteLine($"   egyeztetett protokoll: {client.NegotiatedProtocolVersion}");

    if (before is not null)
    {
        Console.WriteLine("   [kliens] a gyökérlista bővül: + Documents");
        before();
    }

    foreach ((string tool, Dictionary<string, object?> toolArgs) in toolCalls)
    {
        string shown = toolArgs.TryGetValue("path", out object? p) ? $"({Shorten(p!.ToString()!)})" : "()";
        try
        {
            CallToolResult result = await client.CallToolAsync(tool, toolArgs);
            string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
            Console.WriteLine($"   {tool}{shown} → isError={result.IsError ?? false}: {Shorten(text)}");
        }
        catch (McpException ex)
        {
            Console.WriteLine($"   {tool}{shown} → kivétel: {ex.Message}");
        }
    }
    Console.WriteLine($"   [kliens] roots/list kérések száma: {requests}");
}

string Shorten(string text) => text.Replace(sandbox, "<tmp>").Replace(sandbox.Replace(@"\", @"\\"), "<tmp>");
