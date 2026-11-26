using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// A szerver promptjai (55. lecke). A Python <c>@mcp.prompt(name=..., description=...)</c> megfelelője:
/// <see cref="McpServerPromptAttribute"/> + <see cref="DescriptionAttribute"/>. A prompt kész üzenetlistát ad,
/// amit a kliens egyenesen Claude-nak küldhet.
/// </summary>
/// <remarks>
/// A promptok szövege angol: a modell olvassa őket, és a <c>format</c> szó szerint a kurzusé, hogy összevethető legyen.
/// </remarks>
[McpServerPromptType]
public sealed class DocumentPrompts(DocumentStore store)
{
    /// <remarks>
    /// A paraméter neve szándékosan snake_case: a prompt argumentumának neve a C# paraméter neve, és a kliens
    /// név szerint küldi (a kurzus CLI-je <c>doc_id</c>-t). Egy <c>docId</c> nevű paraméterre a <c>doc_id</c>
    /// argumentum nem kötődne, és a kliens csak egy általános InternalError-t kapna.
    /// </remarks>
#pragma warning disable IDE1006 // Elnevezési szabály: a név a prompt argumentuma a protokollban
    [McpServerPrompt(Name = "format")]
    [Description("Rewrites the contents of the document in Markdown format.")]
    public IEnumerable<PromptMessage> FormatDocument([Description("Id of the document to format")] string doc_id)
#pragma warning restore IDE1006
    {
        EnsureExists(doc_id);
        string prompt = $"""

            Your goal is to reformat a document to be written with markdown syntax.

            The id of the document you need to reformat is:

            {doc_id}

            Add in headers, bullet points, tables, etc as necessary. Feel free to add in extra formatting.
            Use the 'edit_document' tool to edit the document. After the document has been edited, respond with the final version of the doc. Don't explain your changes.

            """;
        return [UserMessage(prompt)];
    }

    private static PromptMessage UserMessage(string text) => new() { Role = Role.User, Content = new TextContentBlock { Text = text } };

    // A kurzus kódja nem ellenőrzi; nálunk az ismeretlen dokumentum azonnal hiba, nem egy Claude-kör, ami az eszköznél bukik el.
    private void EnsureExists(string documentId)
    {
        if (!store.Ids.Contains(documentId))
            throw new McpProtocolException($"Doc with id {documentId} not found", McpErrorCode.InvalidParams);
    }
}
