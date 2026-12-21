using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// A roots-mintaprojekt eszközei (MCP: Advanced topics, 6. lecke: Roots walkthrough). A szerver a gyökereket minden
/// hívásnál a klienstől kéri le (<c>roots/list</c>), és minden fájlt érintő művelet előtt a <see cref="RootGuard"/>-dal
/// ellenőrzi az útvonalat. Az SDK ezt nem teszi meg helyettünk.
/// </summary>
/// <remarks>
/// A kurzus <c>convert_video</c> eszköze ffmpeg-et hív; ffmpeg nincs a gépen, ezért a fájlt érintő példa itt a
/// <c>file_info</c>: ugyanaz a minta (útvonal → <c>IsPathAllowed</c> → művelet), külső program nélkül.
/// </remarks>
[McpServerToolType]
public static class RootsTools
{
    [McpServerTool(Name = "list_roots", ReadOnly = true)]
    [Description("List all directories that are accessible to this server. These are the root directories where files can be read from.")]
    public static async Task<IReadOnlyList<string>> ListRootsAsync(McpServer server, CancellationToken cancellationToken) =>
        RootGuard.LocalRootPaths(await GetRootUrisAsync(server, cancellationToken));

    [McpServerTool(Name = "read_dir", ReadOnly = true)]
    [Description("Read directory contents. Path must be within one of the client's roots. Subdirectories end with a slash.")]
    public static async Task<IReadOnlyList<string>> ReadDirAsync(
        McpServer server,
        [Description("Full path to a directory to read")] string path,
        CancellationToken cancellationToken)
    {
        if (!RootGuard.IsPathAllowed(path, await GetRootUrisAsync(server, cancellationToken)))
            throw new McpException("Error: can only read directories within a root");
        if (!Directory.Exists(path))
            throw new McpException($"Not a directory: {path}");

        // A bejegyzések neve; mappáknál perjellel, hogy Claude tudja, hol keressen tovább.
        DirectoryInfo directory = new(path);
        return [.. directory.EnumerateDirectories().Select(d => d.Name + "/").Order(),
                .. directory.EnumerateFiles().Select(f => f.Name).Order()];
    }

    [McpServerTool(Name = "file_info", ReadOnly = true)]
    [Description("Get the size and last modification time of a file. Path must be within one of the client's roots.")]
    public static async Task<string> FileInfoAsync(
        McpServer server,
        [Description("Full path to the file")] string path,
        CancellationToken cancellationToken)
    {
        if (!RootGuard.IsPathAllowed(path, await GetRootUrisAsync(server, cancellationToken)))
            throw new McpException($"Access to path is not allowed: {path}");

        FileInfo file = new(path);
        if (!file.Exists)
            throw new McpException($"Not a file: {path}");
        return $"{file.FullName}: {file.Length} bytes, last modified {file.LastWriteTime:yyyy-MM-dd HH:mm}";
    }

    /// <summary>
    /// A kliens gyökerei <c>file://</c> URI-ként (a Python <c>await ctx.session.list_roots()</c>). Minden hívásnál
    /// újra lekérjük, mert a kliens menet közben megváltoztathatja őket.
    /// </summary>
    private static async Task<IReadOnlyList<string>> GetRootUrisAsync(McpServer server, CancellationToken cancellationToken)
    {
        try
        {
            ListRootsResult result = await server.RequestRootsAsync(new ListRootsRequestParams(), cancellationToken);
            return [.. result.Roots.Select(root => root.Uri)];
        }
        catch (InvalidOperationException)
        {
            // A kliens nem jelezte a roots képességet: nincs gyökér, tehát semmihez nincs hozzáférés.
            throw new McpException("The client did not provide any roots, so no files are accessible.");
        }
        catch (McpProtocolException ex)
        {
            throw new McpException($"Listing roots failed: {ex.Message}");
        }
    }
}
