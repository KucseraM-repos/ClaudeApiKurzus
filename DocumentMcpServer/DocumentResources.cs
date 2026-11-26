using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// A szerver erőforrásai (53. lecke). A Python <c>@mcp.resource(uri, mime_type=...)</c> megfelelője:
/// <see cref="McpServerResourceAttribute"/> az URI-val és a MIME-típussal. Az erőforrás adatot ad (mint egy HTTP GET),
/// az eszköz műveletet végez.
/// </summary>
/// <remarks>
/// Két eltérés a Python SDK-tól:
/// <list type="bullet">
/// <item>A C# SDK nem szerializálja JSON-ná a listát: egy <c>IEnumerable&lt;string&gt;</c> visszatérési értékből
/// elemenként külön szöveges tartalom lenne. A kurzus kliense (54. lecke) egy JSON-tömböt vár, ezért a lista
/// erőforrás maga szerializál.</item>
/// <item>Az erőforrás hibája protokollhiba (JSON-RPC error), nem <c>isError</c> eredmény, mint az eszközöknél.
/// Ismeretlen erőforrásra az SDK az <see cref="McpErrorCode.InvalidParams"/> kódot ajánlja.</item>
/// </list>
/// </remarks>
[McpServerResourceType]
public sealed class DocumentResources(DocumentStore store)
{
    /// <summary>Közvetlen (statikus URI-jú) erőforrás: az összes dokumentum azonosítója JSON-tömbként.</summary>
    [McpServerResource(UriTemplate = "docs://documents", Name = "list_docs", MimeType = "application/json")]
    [Description("The ids of all documents, as a JSON array of strings.")]
    public string ListDocuments() => JsonSerializer.Serialize(store.Ids);

    /// <summary>
    /// Sablonos erőforrás: egy dokumentum tartalma. Az URI <c>{doc_id}</c> részét az SDK köti a paraméterhez.
    /// </summary>
    /// <remarks>
    /// A paraméter neve szándékosan snake_case: az SDK az URI-sablon változóját név szerint köti, és egy <c>docId</c>
    /// nevű paraméter kötetlen maradna (a kliens csak egy általános InternalError-t kapna). A sablon a kurzusé marad,
    /// mert a kliensek ezt látják a <c>resources/templates/list</c> válaszában.
    /// </remarks>
#pragma warning disable IDE1006 // Elnevezési szabály: a név az URI-sablon változója
    [McpServerResource(UriTemplate = "docs://documents/{doc_id}", Name = "fetch_doc", MimeType = "text/plain")]
    [Description("The contents of a single document.")]
    public string FetchDocument(string doc_id)
#pragma warning restore IDE1006
    {
        try
        {
            return store.Read(doc_id);
        }
        catch (KeyNotFoundException ex)
        {
            throw new McpProtocolException(ex.Message, McpErrorCode.InvalidParams);
        }
    }
}
