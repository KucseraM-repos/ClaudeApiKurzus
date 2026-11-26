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
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
{
    Console.Error.WriteLine("Hiba: az ANTHROPIC_API_KEY környezeti változó üres.");
    return 1;
}

List<McpDocumentClient> clients = [];
try
{
    McpDocumentClient documentClient = await ConnectAsync("doc_client", serverProject);
    for (int i = 0; i < args.Length; i++)
        await ConnectAsync($"client_{i}_{Path.GetFileNameWithoutExtension(args[i])}", Path.GetFullPath(args[i]));

    ClaudeChat claude = new(new AnthropicClient(), model);
    CliChat chat = new(documentClient, clients, claude)
    {
        OnResponse = (turn, response) =>
        {
            int toolUses = response.Content.Count(block => block.TryPickToolUse(out _));
            Console.WriteLine($"   [{turn}. kör: {response.StopReason}, eszközhívás: {(toolUses == 0 ? "nincs" : toolUses.ToString())}]");
        },
        OnToolResult = (toolUse, content, isError) =>
            Console.WriteLine($"   [eszköz: {toolUse.Name} → {(isError ? "HIBA: " : "")}{content}]"),
    };

    int toolCount = (await ToolManager.GetAllToolsAsync(clients)).Count;
    Console.WriteLine($"Modell: {model}. MCP szerverek: {string.Join(", ", clients.Select(c => $"{c.ServerInfo?.Name} {c.ServerInfo?.Version}"))}. Eszközök: {toolCount}.");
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

    Console.WriteLine($"Tokenek: {claude.InputTokens} input, {claude.OutputTokens} output");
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
async Task<McpDocumentClient> ConnectAsync(string name, string projectPath)
{
    McpDocumentClient client = new(name, "dotnet", ["run", "--no-build", "--project", projectPath]);
    clients.Add(client);
    await client.ConnectAsync();
    return client;
}
