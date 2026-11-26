#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző: a DocumentMcpServer promptjai közvetlenül az MCP protokollon, Claude nélkül (55. lecke).
Console.OutputEncoding = System.Text.Encoding.UTF8;
JsonSerializerOptions compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
{
    Name = "check",
    Command = "dotnet",
    Arguments = ["run", "--no-build", "--project", args[0]],
}));

Console.WriteLine($"Szerver: {client.ServerInfo?.Name} {client.ServerInfo?.Version}");
Console.WriteLine($"Képességek: prompts={JsonSerializer.Serialize(client.ServerCapabilities.Prompts, compact)}");

Console.WriteLine("--- prompts/list");
foreach (McpClientPrompt prompt in await client.ListPromptsAsync())
    Console.WriteLine(JsonSerializer.Serialize(prompt.ProtocolPrompt, compact));

Console.WriteLine("--- prompts/get");
foreach ((string argName, string docId) in new[] { ("doc_id", "plan.md"), ("doc_id", "missing.md"), ("docId", "plan.md") })
{
    try
    {
        GetPromptResult result = await client.GetPromptAsync("format", new Dictionary<string, object?> { [argName] = docId });
        Console.WriteLine($"format({argName}={docId}) → {result.Messages.Count} üzenet");
        foreach (PromptMessage message in result.Messages)
            Console.WriteLine($"  [{message.Role}] {JsonSerializer.Serialize((message.Content as TextContentBlock)?.Text, compact)}");
    }
    catch (McpProtocolException ex)
    {
        Console.WriteLine($"format({argName}={docId}) → McpProtocolException ({(int)ex.ErrorCode} {ex.ErrorCode}): {ex.Message}");
    }
}
