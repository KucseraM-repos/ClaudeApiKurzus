using DocumentMcpServer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

// 49. lecke: a kurzus mcp_server.py-jának megfelelője – stdio MCP szerver a memóriában tartott dokumentumokkal.
// A kliens gyerekfolyamatként indítja, és a standard bemenetén/kimenetén beszélget vele.

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// A stdout a protokoll csatornája: ha oda napló kerülne, a kliens hibás JSON-RPC üzenetet kapna.
// Ezért minden napló a stderr-re megy, és csak a hibák (a Python FastMCP log_level="ERROR" megfelelője).
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Error);

builder.Services.AddSingleton<DocumentStore>();
builder.Services
    .AddMcpServer(options => options.ServerInfo = new Implementation { Name = "DocumentMCP", Version = "0.1.0" })
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithResourcesFromAssembly()
    .WithPromptsFromAssembly();

await builder.Build().RunAsync();
