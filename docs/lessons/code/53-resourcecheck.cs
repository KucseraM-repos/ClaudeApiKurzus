#:package ModelContextProtocol@2.4.0
#:property PublishAot=false
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Ellenőrző: a DocumentMcpServer erőforrásai közvetlenül az MCP protokollon, Claude nélkül (53. lecke).
Console.OutputEncoding = System.Text.Encoding.UTF8;
JsonSerializerOptions compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

await using McpClient client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
{
    Name = "check",
    Command = "dotnet",
    Arguments = ["run", "--no-build", "--project", args[0]],
}));

Console.WriteLine($"Szerver: {client.ServerInfo?.Name} {client.ServerInfo?.Version}");
Console.WriteLine($"Képességek: {JsonSerializer.Serialize(client.ServerCapabilities, compact)}");

Console.WriteLine("--- resources/list");
foreach (McpClientResource resource in await client.ListResourcesAsync())
    Console.WriteLine(JsonSerializer.Serialize(resource.ProtocolResource, compact));

Console.WriteLine("--- resources/templates/list");
foreach (McpClientResourceTemplate template in await client.ListResourceTemplatesAsync())
    Console.WriteLine(JsonSerializer.Serialize(template.ProtocolResourceTemplate, compact));

Console.WriteLine("--- resources/read");
foreach (string uri in new[] { "docs://documents", "docs://documents/report.pdf", "docs://documents/missing.pdf", "docs://other" })
{
    try
    {
        ReadResourceResult result = await client.ReadResourceAsync(uri);
        Console.WriteLine($"{uri} → {JsonSerializer.Serialize(result.Contents, compact)}");
    }
    catch (McpProtocolException ex)
    {
        Console.WriteLine($"{uri} → McpProtocolException ({(int)ex.ErrorCode} {ex.ErrorCode}): {ex.Message}");
    }
}
