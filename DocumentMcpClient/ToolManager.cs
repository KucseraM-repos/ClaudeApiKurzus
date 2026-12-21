using System.Text.Json;
using Anthropic.Models.Messages;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DocumentMcpClient;

/// <summary>
/// A kurzus <c>core/tools.py</c>-jának megfelelője: az MCP szerverek eszközeit Claude eszközsémáivá alakítja,
/// és Claude eszközkéréseit a megfelelő MCP szerverhez irányítja.
/// </summary>
public static class ToolManager
{
    // Az alapértelmezett kódoló HTML-biztos, ezért az aposztrófot '-ként írná; a modellnek olvasható szöveg kell.
    private static readonly JsonSerializerOptions ResultJsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Az összes kliens összes eszköze Claude formátumában.</summary>
    public static async Task<List<ToolUnion>> GetAllToolsAsync(IEnumerable<McpDocumentClient> clients, CancellationToken cancellationToken = default)
    {
        List<ToolUnion> tools = [];
        foreach (McpDocumentClient client in clients)
        {
            foreach (McpClientTool tool in await client.ListToolsAsync(cancellationToken))
                tools.Add(ToClaudeTool(tool.ProtocolTool));
        }
        return tools;
    }

    /// <summary>
    /// Az MCP eszközleírás szinte egy az egyben Claude eszközsémája: <c>name</c>, <c>description</c>, és az MCP
    /// <c>inputSchema</c>-ja Claude-nál <c>input_schema</c> (48. lecke).
    /// </summary>
    public static Anthropic.Models.Messages.Tool ToClaudeTool(ModelContextProtocol.Protocol.Tool tool) => new()
    {
        Name = tool.Name,
        Description = tool.Description ?? string.Empty,
        InputSchema = InputSchema.FromRawUnchecked(tool.InputSchema.Deserialize<Dictionary<string, JsonElement>>()!),
    };

    /// <summary>
    /// Egy eszközkérés végrehajtása az első olyan kliensen, amelyik ismeri az eszközt. A <c>ClaudeChat</c>
    /// eszközciklusába illeszkedik: a kivétel <c>is_error = true</c> eredményként megy vissza Claude-nak.
    /// </summary>
    /// <returns>A szöveges tartalmak JSON-tömbként, mint a kurzusban (<c>json.dumps(content_list)</c>).</returns>
    public static async Task<string> ExecuteToolRequestAsync(
        IEnumerable<McpDocumentClient> clients,
        ToolUseBlock toolUse,
        IProgress<ModelContextProtocol.ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default)
    {
        McpDocumentClient client = await FindClientWithToolAsync(clients, toolUse.Name, cancellationToken)
            ?? throw new InvalidOperationException("Could not find that tool");

        Dictionary<string, object?> arguments = toolUse.Input.ToDictionary(pair => pair.Key, pair => (object?)pair.Value);
        CallToolResult? result = await client.CallToolAsync(toolUse.Name, arguments, progress, cancellationToken);

        List<string> texts = result?.Content.OfType<TextContentBlock>().Select(block => block.Text).ToList() ?? [];
        string json = JsonSerializer.Serialize(texts, ResultJsonOptions);
        return result?.IsError == true ? throw new InvalidOperationException(json) : json;
    }

    private static async Task<McpDocumentClient?> FindClientWithToolAsync(IEnumerable<McpDocumentClient> clients, string toolName, CancellationToken cancellationToken)
    {
        foreach (McpDocumentClient client in clients)
        {
            IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken);
            if (tools.Any(tool => tool.Name == toolName))
                return client;
        }
        return null;
    }
}
