#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ideiglenes ellenőrző: a DocumentMcpServer eszközei közvetlenül az MCP protokollon, Claude nélkül.
Console.OutputEncoding = System.Text.Encoding.UTF8;
JsonSerializerOptions pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
{
    Name = "check",
    Command = "dotnet",
    Arguments = ["run", "--no-build", "--project", args[0]],
}));

Console.WriteLine($"Szerver: {client.ServerInfo?.Name} {client.ServerInfo?.Version}");
foreach (McpClientTool tool in await client.ListToolsAsync())
{
    Console.WriteLine($"--- {tool.Name}");
    Console.WriteLine(JsonSerializer.Serialize(tool.ProtocolTool, pretty));
}

async Task Call(string name, Dictionary<string, object?> arguments)
{
    CallToolResult result = await client.CallToolAsync(name, arguments);
    string text = string.Join(" | ", result.Content.OfType<TextContentBlock>().Select(b => b.Text));
    Console.WriteLine($"{name}({JsonSerializer.Serialize(arguments)}) → isError={result.IsError ?? false}: {text}");
}

Console.WriteLine();
await Call("read_doc_contents", new() { ["docId"] = "report.pdf" });
await Call("read_doc_contents", new() { ["docId"] = "missing.pdf" });
await Call("edit_document", new() { ["docId"] = "report.pdf", ["oldStr"] = "20m", ["newStr"] = "25m" });
await Call("read_doc_contents", new() { ["docId"] = "report.pdf" });
await Call("edit_document", new() { ["docId"] = "report.pdf", ["oldStr"] = "20m", ["newStr"] = "30m" });
await Call("edit_document", new() { ["docId"] = "report.pdf", ["oldStr"] = "", ["newStr"] = "x" });
await Call("read_doc_contents", new() { ["doc_id"] = "report.pdf" });
