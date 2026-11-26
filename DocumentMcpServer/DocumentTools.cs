using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DocumentMcpServer;

/// <summary>
/// A szerver eszközei (50. lecke). A Python <c>@mcp.tool</c> dekorátor + Pydantic <c>Field</c> megfelelője:
/// <see cref="McpServerToolAttribute"/> + <see cref="DescriptionAttribute"/>, a JSON-sémát az SDK a metódus
/// szignatúrájából generálja. Az üzleti logika a <see cref="DocumentStore"/>-ban van, itt csak a protokoll-adapter.
/// </summary>
/// <remarks>
/// A leírások angolok: a modell olvassa őket, és a kurzus szövegével így közvetlenül összevethetők.
/// A hibákat <see cref="McpException"/>-ként adjuk tovább, mert csak ennek az üzenete jut el a klienshez;
/// más kivételnél az SDK általános hibaüzenetet küld, hogy belső részletek ne szivárogjanak ki.
/// </remarks>
[McpServerToolType]
public sealed class DocumentTools(DocumentStore store)
{
    [McpServerTool(Name = "read_doc_contents", ReadOnly = true)]
    [Description("Read the contents of a document and return it as a string.")]
    public string ReadDocument([Description("Id of the document to read")] string docId)
    {
        try
        {
            return store.Read(docId);
        }
        catch (KeyNotFoundException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    [McpServerTool(Name = "edit_document", Destructive = true)]
    [Description("Edit a document by replacing a string in the documents content with a new string.")]
    public string EditDocument(
        [Description("Id of the document that will be edited")] string docId,
        [Description("The text to replace. Must match exactly, including whitespace.")] string oldStr,
        [Description("The new text to insert in place of the old text.")] string newStr)
    {
        try
        {
            int count = store.Edit(docId, oldStr, newStr);
            return $"Replaced {count} occurrence(s) in {docId}.";
        }
        catch (Exception ex) when (ex is KeyNotFoundException or ArgumentException)
        {
            throw new McpException(ex.Message);
        }
    }
}
