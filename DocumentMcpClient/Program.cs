using System.Reflection;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using DocumentMcpClient;

// 49. lecke: a kurzus main.py + core/cli.py megfelelője – parancssoros chat, amely MCP szervereken át kap eszközöket.
// Indításkor elindítja a DocumentMcpServer-t (stdio), a további argumentumok további szerverprojektek útvonalai.

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

// A szerverprojekt útvonalát a csproj írja az assemblybe (AssemblyMetadata), így a kliens bármelyik mappából indítható.
string serverProject = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
    .Single(attribute => attribute.Key == "DocumentMcpServerProject").Value!;

// MCP: Advanced topics, 6. lecke: a felhasználó által engedélyezett mappák (roots). A kurzus main.py-ja minden
// argumentumot gyökérnek vesz; nálunk a pozicionális argumentumok további szerverek, ezért a gyökér kapcsoló:
// --root <mappa>, többször is megadható. Csak a fő (DocumentMcpServer) kliens kapja meg, mint a kurzusban a doc_client.
List<string> roots = [];
List<string> remainingArgs = [];
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--root")
    {
        if (i + 1 >= args.Length || !Directory.Exists(args[i + 1]))
        {
            Console.Error.WriteLine($"Hiba: a --root után létező mappa kell{(i + 1 < args.Length ? $" (nincs ilyen: {args[i + 1]})" : "")}.");
            return 1;
        }
        roots.Add(Path.GetFullPath(args[++i]));
    }
    else
    {
        remainingArgs.Add(args[i]);
    }
}
args = [.. remainingArgs];

// 52. lecke: a kurzus mcp_client.py-jának tesztje (a fájl alján) – a kliens önmagában, Claude nélkül.
if (args is ["--list-tools"])
{
    await using McpDocumentClient testClient = new("test_client", "dotnet", ["run", "--no-build", "--project", serverProject]);
    await testClient.ConnectAsync();
    foreach (ModelContextProtocol.Client.McpClientTool tool in await testClient.ListToolsAsync())
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(tool.ProtocolTool));
    return 0;
}

string model = Environment.GetEnvironmentVariable("CLAUDE_MODEL") is { Length: > 0 } configured ? configured : "claude-haiku-5-5";
// A kulcs az appsettings.Local.json Anthropic:ApiKey mezőjéből jön (a ClaudeApiKurzus projektével közös fájl),
// ha az üres, az ANTHROPIC_API_KEY környezeti változóból.
AnthropicClient anthropic;
try
{
    anthropic = ClaudeApiKurzus.AppSettings.CreateAnthropicClient(ClaudeApiKurzus.AppSettings.Load());
}
catch (InvalidOperationException ex)
{
    Console.Error.WriteLine($"Hiba: {ex.Message}");
    return 1;
}

ClaudeChat claude = new(anthropic, model);

// MCP: Advanced topics, 1. lecke: a szerverek sampling-kéréseit (sampling/createMessage) a kliens szolgálja ki
// a saját Claude-hozzáférésével, de csak a felhasználó jóváhagyásával.
SamplingHandler sampling = new(claude, model, ApproveSampling);

// MCP: Advanced topics, 3. lecke: napló- és haladásértesítések. A CLI egyszerűen kiírja őket (a kurzus is ezt ajánlja
// parancssoros alkalmazáshoz). A naplózás csak a régi protokollon kérhető, ezért a verzió környezeti változóval választható.
string? protocolVersion = Environment.GetEnvironmentVariable("MCP_PROTOCOL_VERSION") is { Length: > 0 } requested ? requested : null;
SyncProgress<ModelContextProtocol.ProgressNotificationValue> progress = new(value =>
{
    string percent = value.Total is > 0 ? $" ({value.Progress / value.Total * 100:0}%)" : "";
    string message = string.IsNullOrEmpty(value.Message) ? "" : $" {value.Message}";
    Console.WriteLine($"   [haladás] {value.Progress:0.#}/{value.Total?.ToString("0.#") ?? "?"}{percent}{message}");
});

List<McpDocumentClient> clients = [];
try
{
    // MCP: Advanced topics, 2–4. lecke: a walkthrough-ok client.py-ja – chat nélkül, közvetlenül hív egy eszközt.
    // A sampling-kérést a SamplingHandler szolgálja ki, a napló- és haladásértesítéseket a konzolra írjuk.
    (string Name, Dictionary<string, object?> Arguments)? directCall = args switch
    {
        ["--summarize", string text] => ("summarize", new() { ["textToSummarize"] = text }),
        ["--summarize-document", string docId] => ("summarize_document", new() { ["docId"] = docId }),
        ["--research", string topic] => ("research", new() { ["topic"] = topic }),
        ["--add", string a, string b] when int.TryParse(a, out int x) && int.TryParse(b, out int y) => ("add", new() { ["a"] = x, ["b"] = y }),
        ["--add", ..] => throw new ArgumentException("Használat: --add <egész szám> <egész szám>"),
        _ => null,
    };
    if (directCall is (string toolName, Dictionary<string, object?> toolArguments))
    {
        McpDocumentClient directClient = await ConnectAsync("direct_client", serverProject, roots);
        Console.WriteLine($"[protokoll: {directClient.NegotiatedProtocolVersion}, napló: {directClient.LoggingStatus}]");
        ModelContextProtocol.Protocol.CallToolResult? result = await directClient.CallToolAsync(toolName, toolArguments, progress);
        string text = string.Concat(result?.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(block => block.Text) ?? []);
        Console.WriteLine($"[{toolName} eredménye, isError={result?.IsError ?? false}]");
        Console.WriteLine(text);
        Console.WriteLine($"Tokenek: {claude.InputTokens} input, {claude.OutputTokens} output (benne {sampling.Served} sampling-kérés)");
        return result?.IsError == true ? 1 : 0;
    }

    McpDocumentClient documentClient = await ConnectAsync("doc_client", serverProject, roots);
    for (int i = 0; i < args.Length; i++)
        await ConnectAsync($"client_{i}_{Path.GetFileNameWithoutExtension(args[i])}", Path.GetFullPath(args[i]));

    CliChat chat = new(documentClient, clients, claude)
    {
        OnResponse = (turn, response) =>
        {
            int toolUses = response.Content.Count(block => block.TryPickToolUse(out _));
            Console.WriteLine($"   [{turn}. kör: {response.StopReason}, eszközhívás: {(toolUses == 0 ? "nincs" : toolUses.ToString())}]");
        },
        OnToolResult = (toolUse, content, isError) =>
            Console.WriteLine($"   [eszköz: {toolUse.Name} → {(isError ? "HIBA: " : "")}{content}]"),
        Progress = progress,
    };

    int toolCount = (await ToolManager.GetAllToolsAsync(clients)).Count;
    Console.WriteLine($"Modell: {model}. MCP szerverek: {string.Join(", ", clients.Select(c => $"{c.ServerInfo?.Name} {c.ServerInfo?.Version} (protokoll: {c.NegotiatedProtocolVersion}, napló: {c.LoggingStatus})"))}. Eszközök: {toolCount}.");
    Console.WriteLine(roots.Count == 0
        ? "Gyökérmappák: nincsenek (a fájleszközök nem érnek el semmit; megadás: --root <mappa>)."
        : $"Gyökérmappák: {string.Join(", ", roots)}.");
    Console.WriteLine("Írd be a kérdésed (kilépés: üres sor után Ctrl+Z / Ctrl+D, vagy „exit”).");

    while (true)
    {
        Console.Write("> ");
        // Átirányított bemenetnél (pl. PowerShell-pipe) az első sor elején BOM lehet.
        string? query = Console.ReadLine()?.TrimStart((char)0xFEFF);
        if (query is null || query.Trim() == "exit")
            break;
        if (query.Trim().Length == 0)
            continue;

        // Ha a bemenet át van irányítva (pl. teszteléskor), a kérdés nem látszik a konzolon, ezért visszaírjuk.
        if (Console.IsInputRedirected)
            Console.WriteLine(query);

        // A kurzus CLI-je @ gépelésekor automatikus kiegészítést kínál (prompt_toolkit); a Console.ReadLine ezt nem tudja,
        // ezért egy magában beírt „@” kilistázza az említhető dokumentumokat (a docs://documents erőforrásból).
        if (query.Trim() == "@")
        {
            Console.WriteLine($"   Dokumentumok: {string.Join(", ", (await chat.ListDocumentIdsAsync()).Select(id => "@" + id))}");
            continue;
        }

        // Ugyanígy „/” gépelésekor a kurzus CLI-je a promptokat kínálja parancsként; nálunk a magában beírt „/” listázza őket.
        if (query.Trim() == "/")
        {
            foreach (ModelContextProtocol.Client.McpClientPrompt prompt in await chat.ListPromptsAsync())
            {
                string arguments = string.Join(" ", prompt.ProtocolPrompt.Arguments?.Select(argument => $"<{argument.Name}>") ?? []);
                Console.WriteLine($"   /{prompt.Name} {arguments} – {prompt.Description}");
            }
            continue;
        }

        try
        {
            string answer = await chat.RunAsync(query);
            Console.WriteLine();
            Console.WriteLine(answer);
            Console.WriteLine();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine($"Hiba: {ex.Message}");
        }
    }

    Console.WriteLine($"Tokenek: {claude.InputTokens} input, {claude.OutputTokens} output (benne {sampling.Served} sampling-kérés)");
    return 0;
}
finally
{
    // A kliensek lezárása leállítja a szerver-gyerekfolyamatokat.
    foreach (McpDocumentClient client in clients)
        await client.DisposeAsync();
}

// A szerver indítása: dotnet run --no-build a projektre. A build a kliens buildjével együtt megtörténik
// (ProjectReference ReferenceOutputAssembly="false"), a --no-build miatt a stdout-ra nem kerül buildkimenet.
async Task<McpDocumentClient> ConnectAsync(string name, string projectPath, IReadOnlyList<string>? clientRoots = null)
{
    McpDocumentClient client = new(name, "dotnet", ["run", "--no-build", "--project", projectPath], sampling)
    {
        ProtocolVersion = protocolVersion,
        Roots = clientRoots,
        // A Python logging_callback megfelelője: a szint, a naplózó neve és az üzenet a konzolra.
        OnLog = log => Console.WriteLine($"   [napló] {log.Level.ToString().ToLowerInvariant()} {log.Logger}: {log.Data}"),
    };
    clients.Add(client);
    await client.ConnectAsync();
    return client;
}

// A sampling-kérés megmutatása és jóváhagyatása. A főciklus közben a chat.RunAsync-re vár, így a konzol szabad.
static bool ApproveSampling(ModelContextProtocol.Protocol.CreateMessageRequestParams request)
{
    string text = string.Concat(request.Messages
        .SelectMany(message => message.Content)
        .OfType<ModelContextProtocol.Protocol.TextContentBlock>()
        .Select(block => block.Text));
    string preview = text.Length > 160 ? text[..160].ReplaceLineEndings(" ") + "…" : text.ReplaceLineEndings(" ");

    Console.WriteLine($"   [sampling-kérés a szervertől: max_tokens={request.MaxTokens}, rendszerprompt: „{request.SystemPrompt}”]");
    Console.WriteLine($"   [üzenet ({text.Length} karakter): {preview}]");
    Console.Write("   Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n) ");
    string? answer = Console.ReadLine()?.Trim();
    if (Console.IsInputRedirected)
        Console.WriteLine(answer);
    return answer is "i" or "I" or "igen";
}
