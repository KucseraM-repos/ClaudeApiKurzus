# 50 – Defining tools with MCP

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/defining-tools-with-mcp
- **Típus:** kódos lecke (kb. 10 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../DocumentMcpServer) (.NET 10, `ModelContextProtocol` 2.4.0)
- **Az eszközök:** [`DocumentMcpServer/DocumentTools.cs`](../../DocumentMcpServer/DocumentTools.cs), a logika: [`DocumentMcpServer/DocumentStore.cs`](../../DocumentMcpServer/DocumentStore.cs)
- **Pillanatképek:** [`code/50-DocumentTools.cs`](code/50-DocumentTools.cs), [`code/50-DocumentStore.cs`](code/50-DocumentStore.cs)
- **Ellenőrző szkript:** [`code/50-mcpcheck.cs`](code/50-mcpcheck.cs), egy .NET 10-es fájlalapú alkalmazás (`dotnet run 50-mcpcheck.cs -- <szerver.csproj>`), amely Claude nélkül, közvetlenül az MCP protokollon hívja a szervert
- **Állapot:** ✅ 2026-11-26

## Miről szól

A hivatalos Python SDK-val az MCP szerver írása sokkal egyszerűbb: a JSON-sémákat nem kézzel írjuk, hanem az SDK generálja dekorátorokból és típusjelölésekből.

**A szerver** egy sor: `mcp = FastMCP("DocumentMCP", log_level="ERROR")`. A dokumentumok egy szótárban vannak (kulcs: azonosító, érték: tartalom). A lecke figyelmeztet: az 1-es Python SDK kell (`mcp[cli]<2`), mert a 2-esben a `FastMCP` neve `MCPServer` lett.

**A két eszköz:**

```python
@mcp.tool(name="read_doc_contents", description="Read the contents of a document and return it as a string.")
def read_document(doc_id: str = Field(description="Id of the document to read")):
    if doc_id not in docs:
        raise ValueError(f"Doc with id {doc_id} not found")
    return docs[doc_id]

@mcp.tool(name="edit_document", description="Edit a document by replacing a string in the documents content with a new string.")
def edit_document(
    doc_id: str = Field(description="Id of the document that will be edited"),
    old_str: str = Field(description="The text to replace. Must match exactly, including whitespace."),
    new_str: str = Field(description="The new text to insert in place of the old text."),
):
    if doc_id not in docs:
        raise ValueError(f"Doc with id {doc_id} not found")
    docs[doc_id] = docs[doc_id].replace(old_str, new_str)
```

A `@mcp.tool` dekorátor generálja a Claude-nak szükséges JSON-sémát, a Pydantic `Field` adja a paraméterek leírását. Nem létező dokumentumnál a `ValueError` üzenete eljut Claude-hoz, aki ebből javíthat.

**Az SDK előnyei:** automatikus JSON-séma a típusjelölésekből, olvasható és karbantartható kód, beépített paraméterellenőrzés (Pydantic), kevesebb sablonkód, típusbiztonság és IDE-támogatás.

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `@mcp.tool(name=..., description=...)` | `[McpServerTool(Name = "...")]` + `[Description("...")]` a metóduson | Az osztályon `[McpServerToolType]`, a regisztráció `WithToolsFromAssembly()` (49. lecke) |
| `Field(description=...)` | `[Description("...")]` a paraméteren | A séma a metódus szignatúrájából generálódik |
| `docs` modulszintű szótár | `DocumentStore` singleton, a `DocumentTools` konstruktorában injektálva | A logika a store-ban, az eszközosztály csak protokoll-adapter |
| – | `ReadOnly = true`, `Destructive = true` | MCP-annotációk (`readOnlyHint`, `destructiveHint`); a kliens dönthet például megerősítés kéréséről |
| `raise ValueError(...)` | `throw new McpException(...)` | Az SDK csak az `McpException` üzenetét adja tovább, más kivételnél általános hibaüzenet megy |
| `docs[doc_id].replace(old_str, new_str)` | `content.Replace(oldText, newText, StringComparison.Ordinal)`, plusz ellenőrzés: üres vagy nem található szöveg → hiba | A kurzus kódja ilyenkor csendben nem csinál semmit |
| A függvény `None`-t ad vissza | `"Replaced N occurrence(s) in <doc>."` | A modell lássa, hogy a szerkesztés megtörtént, és hányszor |
| – | `Lock` a store-ban | Az SDK párhuzamosan is kiszolgálhat kéréseket; a Python-változat egy szálon fut |

## A kód lényege

```csharp
[McpServerToolType]
public sealed class DocumentTools(DocumentStore store)
{
    [McpServerTool(Name = "read_doc_contents", ReadOnly = true)]
    [Description("Read the contents of a document and return it as a string.")]
    public string ReadDocument([Description("Id of the document to read")] string docId)
    {
        try { return store.Read(docId); }
        catch (KeyNotFoundException ex) { throw new McpException(ex.Message); }
    }

    [McpServerTool(Name = "edit_document", Destructive = true)]
    [Description("Edit a document by replacing a string in the documents content with a new string.")]
    public string EditDocument(
        [Description("Id of the document that will be edited")] string docId,
        [Description("The text to replace. Must match exactly, including whitespace.")] string oldStr,
        [Description("The new text to insert in place of the old text.")] string newStr) { ... }
}
```

## Kimenet (az ellenőrző szkript)

A szerver által generált séma (`tools/list`), rövidítve:

```json
{
  "name": "edit_document",
  "description": "Edit a document by replacing a string in the documents content with a new string.",
  "inputSchema": {
    "type": "object",
    "properties": {
      "docId":  { "description": "Id of the document that will be edited", "type": "string" },
      "oldStr": { "description": "The text to replace. Must match exactly, including whitespace.", "type": "string" },
      "newStr": { "description": "The new text to insert in place of the old text.", "type": "string" }
    },
    "required": ["docId", "oldStr", "newStr"]
  },
  "annotations": { "destructiveHint": true }
}
```

Eszközhívások (`tools/call`):

```text
read_doc_contents({"docId":"report.pdf"}) → isError=False: The report details the state of a 20m condenser tower.
read_doc_contents({"docId":"missing.pdf"}) → isError=True: An error occurred invoking 'read_doc_contents': Doc with id missing.pdf not found
edit_document({"docId":"report.pdf","oldStr":"20m","newStr":"25m"}) → isError=False: Replaced 1 occurrence(s) in report.pdf.
read_doc_contents({"docId":"report.pdf"}) → isError=False: The report details the state of a 25m condenser tower.
edit_document({"docId":"report.pdf","oldStr":"20m","newStr":"30m"}) → isError=True: An error occurred invoking 'edit_document': The text to replace was not found in doc report.pdf. It must match exactly, including whitespace.
edit_document({"docId":"report.pdf","oldStr":"","newStr":"x"}) → isError=True: An error occurred invoking 'edit_document': The text to replace must not be empty.
read_doc_contents({"doc_id":"report.pdf"}) → isError=True: An error occurred invoking 'read_doc_contents'.
```

## Az eredmény értelmezése

- **Az SDK a sémát a C# szignatúrából generálja,** a `[Description]` szövegeivel, és minden paraméter kötelező (`required`), mert nincs alapértéke. A Python-változat sémája ugyanezt adja, egy különbséggel: a paraméternevek.
- **A paraméternevek camelCase-ek** (`docId`, `oldStr`), a Pythonban snake_case-ek (`doc_id`, `old_str`). Az SDK a C# paraméternevet veszi át. Claude-nak ez mindegy, mert a sémából dolgozik. A kurzus kódjával viszont nem cserélhető fel egy az egyben, és az 55. leckében a promptoknál a `doc_id` argumentumnévre figyelni kell, mert ott a kliens küldi a nevet.
- **Az állapot megmarad a hívások között.** A csere után az olvasás már a „25m”-es szöveget adta, mert a `DocumentStore` singleton. A szerver újraindításakor elvész, ahogy a leckében.
- **A hibák `isError = true`-val jönnek, a lecke szerint érthető üzenettel.** Az SDK az `McpException` üzenete elé teszi: „An error occurred invoking '…':”. A második „20m → 30m” csere hibát ad, mert a szöveg már nincs a dokumentumban; a kurzus kódja itt csendben sikert jelentene.
- **Rossz argumentumnévre nincs használható hibaüzenet.** A `doc_id`-vel hívott olvasás (az utolsó sor) csak egy általános hibát kapott, részletek nélkül. Az SDK ilyenkor nem mondja meg, melyik paraméter hiányzik. Claude a sémából dolgozik, így ez ritkán jön elő, de egy kézzel írt kliensnél vagy névváltoztatásnál zavaró lehet.
- **Az annotációk a sémában vannak** (`readOnlyHint: true`, `destructiveHint: true`). Claude felé nem mennek át (a `ToolManager` csak a nevet, a leírást és a sémát adja tovább), de egy kliens felhasználhatja őket, például szerkesztés előtt megerősítést kérhet.

## Amit magammal viszek

- **C#-ban az eszköz egy metódus két attribútummal:** `[McpServerTool]` és `[Description]`. A séma a szignatúrából jön, a DI-ból jönnek a függőségek.
- **A modellnek szánt hibát `McpException`-nel kell dobni,** különben csak egy általános üzenet jut el hozzá.
- **A szerkesztő eszköz jelezze, ha nem talált semmit.** A csendes „siker” a modellt és a felhasználót is félrevezeti.
- **Egy szerver eszközeit Claude nélkül is lehet tesztelni,** közvetlenül az MCP protokollon. Ez olcsó és gyors, és pontosan azt látni, amit a kliens is látna.

## Buktatók

- **A fájlalapú .NET 10-es alkalmazás (`dotnet run x.cs`) alapból AOT-ra fordul,** ahol a reflexiós JSON-szerializálás ki van kapcsolva. Az ellenőrző szkript először `InvalidOperationException`-nel leállt. A `#:property PublishAot=false` sor megoldotta.
- **Az `ArgumentException` üzenete a paraméter nevét is tartalmazza** („(Parameter 'oldText')”). Ezért a store a hibát paraméternév nélkül dobja: a modellnek a C# belső neve nem segít.
- **Claude még nem látja az eszközöket,** mert a kliens `ListToolsAsync`-je a kurzus szerint az 52. leckében készül el. Ezért teszteltem a szervert közvetlenül.

## Következő lépés

[51. lecke: The server inspector](https://academy.claude.com/courses/building-with-the-claude-api/the-server-inspector)
