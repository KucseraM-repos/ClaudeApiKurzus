using DocumentMcpServer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;

// 49. lecke: a kurzus mcp_server.py-jának megfelelője – MCP szerver a memóriában tartott dokumentumokkal.
// Alapból stdio: a kliens gyerekfolyamatként indítja, és a standard bemenetén/kimenetén beszélget vele.
// MCP: Advanced topics, 9. lecke: --http <url> [--session-mode Stateless|Stateful|StatefulForInitializeClients]
// kapcsolóval Streamable HTTP szerver (ASP.NET Core), ugyanazokkal az eszközökkel, erőforrásokkal és promptokkal.

if (args is ["--http", string url, ..])
{
    HttpServerSessionMode sessionMode = args is [_, _, "--session-mode", string mode]
        ? Enum.Parse<HttpServerSessionMode>(mode, ignoreCase: true)
        : HttpServerSessionMode.Stateless;   // az SDK 2.4.0 alapértelmezése (2026-07-28, SEP-2567)

    WebApplicationBuilder web = WebApplication.CreateBuilder();
    web.WebHost.UseUrls(url);
    ConfigureLogging(web.Logging);
    // A Python stateless_http megfelelője a munkamenet-mód. json_response-beállítás a C# SDK-ban nincs.
    ConfigureServer(web.Services).WithHttpTransport(options => options.SessionMode = sessionMode);

    WebApplication app = web.Build();
    app.MapMcp();   // POST (és munkamenetes módban GET, DELETE) a gyökérútvonalon
    Console.Error.WriteLine($"DocumentMCP HTTP-n: {url}, munkamenet-mód: {sessionMode}");
    await app.RunAsync();
    return;
}

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
ConfigureLogging(builder.Logging);
ConfigureServer(builder.Services).WithStdioServerTransport();
await builder.Build().RunAsync();

// A stdout stdio-n a protokoll csatornája: ha oda napló kerülne, a kliens hibás JSON-RPC üzenetet kapna.
// Ezért minden napló a stderr-re megy, és csak a hibák (a Python FastMCP log_level="ERROR" megfelelője).
static void ConfigureLogging(ILoggingBuilder logging)
{
    logging.ClearProviders();
    logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    logging.SetMinimumLevel(LogLevel.Error);
}

static IMcpServerBuilder ConfigureServer(IServiceCollection services)
{
    services.AddSingleton<DocumentStore>();
    return services
        .AddMcpServer(options => options.ServerInfo = new Implementation { Name = "DocumentMCP", Version = "0.1.0" })
        .WithToolsFromAssembly()
        .WithResourcesFromAssembly()
        .WithPromptsFromAssembly();
}
