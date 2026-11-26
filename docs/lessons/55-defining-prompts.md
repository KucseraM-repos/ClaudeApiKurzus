# 55 – Defining prompts

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/defining-prompts
- **Típus:** kódos lecke (kb. 7 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../DocumentMcpServer) (.NET 10, `ModelContextProtocol` 2.4.0)
- **A prompt:** [`DocumentMcpServer/DocumentPrompts.cs`](../../DocumentMcpServer/DocumentPrompts.cs), a regisztráció: [`DocumentMcpServer/Program.cs`](../../DocumentMcpServer/Program.cs) (`WithPromptsFromAssembly()`)
- **Pillanatképek:** [`code/55-DocumentPrompts.cs`](code/55-DocumentPrompts.cs), [`code/55-Program.cs`](code/55-Program.cs)
- **Ellenőrző szkript:** [`code/55-promptcheck.cs`](code/55-promptcheck.cs) (`dotnet run 55-promptcheck.cs -- <szerver.csproj>`), Claude nélkül, közvetlenül az MCP protokollon
- **Állapot:** ✅ 2026-11-26

## Miről szól

Az MCP szerver **promptjai** előre megírt, kipróbált utasítássablonok. A kliens ezeket használhatja, ahelyett hogy a felhasználó maga írná meg a promptot.

**Miért jó ez?** Egy dokumentumot Markdown-formára átíratni egy egyszerű „convert report.pdf to markdown” kéréssel is lehet. Egy alaposan kipróbált prompt viszont, amely pontos utasításokat ad a formázásra, a szerkezetre és a kimenetre, egyenletesebb és jobb eredményt ad. A felhasználó magától is megoldaná a feladatot, de a szerver szerzőjének tudása a promptban van.

**A működés:** a prompt user és assistant üzenetek listája. Amikor a kliens lekéri, a szerver visszaadja az üzeneteket, és ezek egyenesen Claude-nak küldhetők.

```python
@mcp.prompt(name="format", description="Rewrites the contents of the document in Markdown format.")
def format_document(doc_id: str = Field(description="Id of the document to format")) -> list[base.Message]:
    prompt = f"""
Your goal is to reformat a document to be written with markdown syntax.
...
Use the 'edit_document' tool to edit the document. After the document has been edited, respond with the final version of the doc. Don't explain your changes.
"""
    return [base.UserMessage(prompt)]
```

**Tesztelés:** az inspector Prompts részében kiválasztod a promptot, megadod a paramétereket, és látod a generált üzeneteket. Így ellenőrizhető, hogy a változók jól behelyettesítődnek-e.

**Jó gyakorlatok:**

- a szerver fő céljához tartozó feladatokra írj promptot;
- részletes, konkrét utasításokat adj, ne homályos kéréseket;
- próbáld ki többféle bemenettel;
- adj világos leírást, hogy a felhasználó tudja, mit csinál a prompt;
- gondold át, hogyan működik együtt a szerver eszközeivel és erőforrásaival.

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `@mcp.prompt(name="format", description=...)` | `[McpServerPrompt(Name = "format")]` + `[Description(...)]` | Az osztályon `[McpServerPromptType]`, a regisztráció `WithPromptsFromAssembly()` |
| `doc_id: str = Field(description=...)` | `[Description(...)] string doc_id` | Az argumentum neve a C# paraméter neve; a kliens név szerint küldi (lásd Buktatók) |
| `list[base.Message]` | `IEnumerable<PromptMessage>` | Lehetne `string` (egy user üzenet lesz belőle) vagy `ChatMessage` is (Microsoft.Extensions.AI); a lista a Python-változat szerkezetét követi |
| `base.UserMessage(prompt)` | `new PromptMessage { Role = Role.User, Content = new TextContentBlock { Text = prompt } }` | Egy kis `UserMessage` segédmetódus mögött |
| A szöveg `f"""…"""` | Nyers sztring-literál (`$"""…"""`) üres első és utolsó sorral | Így a szöveg pontosan ugyanaz, mint a Pythonban, a kezdő és záró sortöréssel együtt |
| – | Ismeretlen dokumentum: `McpProtocolException(…, InvalidParams)` | A kurzus kódja nem ellenőrzi; nálunk azonnal hiba, nem egy Claude-kör, ami az eszköznél bukik el |

A starter TODO-listájában szerepelt egy összefoglaló prompt is, de a lecke csak a `format`-ot valósítja meg, ezért én is csak azt.

## A kód lényege

```csharp
[McpServerPromptType]
public sealed class DocumentPrompts(DocumentStore store)
{
    [McpServerPrompt(Name = "format")]
    [Description("Rewrites the contents of the document in Markdown format.")]
    public IEnumerable<PromptMessage> FormatDocument([Description("Id of the document to format")] string doc_id)
    {
        EnsureExists(doc_id);
        string prompt = $"""

            Your goal is to reformat a document to be written with markdown syntax.
            ...
            {doc_id}
            ...
            """;
        return [UserMessage(prompt)];
    }
}
```

## Kimenet (az ellenőrző szkript)

```text
Szerver: DocumentMCP 0.1.0
Képességek: prompts={"listChanged":true}
--- prompts/list
{"name":"format","description":"Rewrites the contents of the document in Markdown format.","arguments":[{"name":"doc_id","description":"Id of the document to format","required":true}],...}
--- prompts/get
format(doc_id=plan.md) → 1 üzenet
  [User] "\nYour goal is to reformat a document to be written with markdown syntax.\n\nThe id of the document you need to reformat is:\n\nplan.md\n\nAdd in headers, bullet points, tables, etc as necessary. Feel free to add in extra formatting.\nUse the 'edit_document' tool to edit the document. After the document has been edited, respond with the final version of the doc. Don't explain your changes.\n"
format(doc_id=missing.md) → McpProtocolException (-32602 InvalidParams): Request failed (remote): Doc with id missing.md not found
format(docId=plan.md) → McpProtocolException (-32603 InternalError): Request failed (remote): An error occurred.
```

**Az első futás, még `string docId` paraméterrel:**

```text
{"name":"format",...,"arguments":[{"name":"docId","description":"Id of the document to format","required":true}],...}
format(doc_id=plan.md) → McpProtocolException (-32603 InternalError): Request failed (remote): An error occurred.
format(docId=plan.md) → 1 üzenet
```

## Az eredmény értelmezése

- **A szerver most már mindhárom képességet hirdeti:** eszközöket (50. lecke), erőforrásokat (53. lecke) és promptokat. A kliens a `prompts/list`-ből tudja meg, milyen promptok vannak és milyen argumentumokat várnak.
- **A prompt leírása és argumentuma a `prompts/list`-ben van,** a `[Description]` szövegeivel és a `required: true` jelöléssel. Ebből építhet a kliens menüt vagy `/parancs` kiegészítést (56. lecke).
- **A `prompts/get` egy kész üzenetlistát ad,** itt egyetlen user üzenetet. A dokumentum azonosítója behelyettesítődött, a szöveg a kurzuséval egyezik, a kezdő és záró sortöréssel együtt.
- **A prompt nem olvassa be a dokumentumot,** csak az azonosítóját írja bele. A tartalmat Claude az eszközzel olvassa el, és az `edit_document`-tel írja át. A prompt tehát a szerver eszközeire épül, ahogy a jó gyakorlatok között szerepel.
- **A hiba itt is protokollhiba (JSON-RPC), mint az erőforrásnál:** a promptot a kliens kódja kéri le, nem a modell.

## Amit magammal viszek

- **A prompt a szerver szakértelme, csomagolva.** A felhasználónak csak a parancsot és a paramétert kell megadnia, a jól megírt utasítás a szerveren van.
- **A C# MCP SDK-ban három helyen három különböző módon számít a név:**
  - eszköznél a paraméternév kerül a sémába, és a modell a sémából dolgozik, így bármi lehet;
  - erőforrásnál az URI-sablon változójához kell igazodni;
  - promptnál az argumentum neve a kliensnek szól, aki név szerint küldi.
- **Egy prompt is validálhatja a bemenetét.** Ha a dokumentum nem létezik, jobb azonnal szólni, mint Claude-ot egy eleve sikertelen feladatra küldeni.

## Buktatók

- **A prompt argumentumának neve a C# paraméter neve.** Az első változatban `docId` volt, a kurzus kliense viszont `doc_id`-t küld (a `CliChat` is így van megírva). Erre az SDK egy általános „An error occurred” belső hibát adott, a valódi ok nélkül.
  - Ugyanaz a csapda, mint az 53. leckében az erőforrás-sablonnál.
  - A megoldás is ugyanaz: `doc_id` paraméter, megjegyzéssel és `#pragma warning disable IDE1006`-tal.
- **A behúzott nyers sztring-literál a záró `"""` behúzását vágja le.** A Python-szöveg üres sorral kezdődik és végződik, ezért a C# literálban is kell egy üres első és utolsó sor, különben a szöveg nem egyezne.

## Következő lépés

[56. lecke: Prompts in the client](https://academy.claude.com/courses/building-with-the-claude-api/prompts-in-the-client)
