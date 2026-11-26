# 52 – Implementing a client

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/implementing-a-client
- **Típus:** kódos lecke (kb. 10 perc).
- **Alkalmazás:** [`DocumentMcpClient/`](../../DocumentMcpClient) (.NET 10, `ModelContextProtocol` 2.4.0, Anthropic 13.9.0), a szerver: [`DocumentMcpServer/`](../../DocumentMcpServer)
- **A változás:** [`DocumentMcpClient/McpDocumentClient.cs`](../../DocumentMcpClient/McpDocumentClient.cs) (`ListToolsAsync`, `CallToolAsync`), plusz a `--list-tools` teszt a [`Program.cs`](../../DocumentMcpClient/Program.cs)-ben és egy JSON-kódolási javítás a [`ToolManager.cs`](../../DocumentMcpClient/ToolManager.cs)-ben
- **Pillanatképek:** [`code/52-McpDocumentClient.cs`](code/52-McpDocumentClient.cs), [`code/52-ToolManager.cs`](code/52-ToolManager.cs), [`code/52-Program.cs`](code/52-Program.cs)
- **Állapot:** ✅ 2026-11-26

## Miről szól

A szerver kész, jön a kliens oldal. Valódi projektben általában vagy klienst, vagy szervert írunk, nem mindkettőt. A kurzus csak azért építi meg mindkettőt, hogy látsszon, hogyan működnek együtt.

**A kliens két részből áll:**

- **MCP Client:** a saját osztályunk, amely a session használatát egyszerűsíti, és elintézi az erőforrások lezárását;
- **Client Session:** a tényleges kapcsolat a szerverrel, a Python SDK része.

**Az alkalmazásnak két dologra van szüksége a szervertől:** az eszközlistára, hogy elküldje Claude-nak, és az eszközök végrehajtására, amikor Claude kéri. Ez a két metódus:

```python
async def list_tools(self) -> list[types.Tool]:
    result = await self.session().list_tools()
    return result.tools

async def call_tool(self, tool_name: str, tool_input: dict) -> types.CallToolResult | None:
    return await self.session().call_tool(tool_name, tool_input)
```

**Teszt:** az `mcp_client.py` alján egy kis tesztkód elindítja a szervert, és kiírja a `list_tools()` eredményét. Utána a teljes folyamat: a kód lekéri az eszközöket → elküldi Claude-nak a kérdéssel → Claude a `read_doc_contents`-t választja → a kliens végrehajtja → az eredmény visszamegy Claude-hoz → Claude válaszol. A példakérdés: „What is the contents of the report.pdf document?”

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `ClientSession` | `McpClient` | A kapcsolat, a kézfogással együtt (`McpClient.CreateAsync`, 49. lecke) |
| `MCPClient` + `AsyncExitStack` | `McpDocumentClient : IAsyncDisposable` | A lezárás `await using`-gal vagy `DisposeAsync`-kel; ez a szerver gyerekfolyamatát is leállítja |
| `(await session.list_tools()).tools` | `await Session.ListToolsAsync()` | Közvetlenül a listát adja (`IList<McpClientTool>`), és lapoz, ha a szerver több oldalban küldi |
| `session.call_tool(name, input)` | `Session.CallToolAsync(name, input)` | Az argumentum `IReadOnlyDictionary<string, object?>`; Claude `JsonElement` értékei változtatás nélkül átadhatók |
| `types.Tool` | `McpClientTool.ProtocolTool` (`ModelContextProtocol.Protocol.Tool`) | Az `McpClientTool` egyben `AIFunction` is (Microsoft.Extensions.AI); mi csak a protokoll-leírást használjuk |
| A fájl alján lévő teszt (`if __name__ == "__main__"`) | `dotnet run --project DocumentMcpClient -- --list-tools` | API-kulcs nélkül fut, mert Claude-ot nem hívja |

## A kód lényege

```csharp
/// <summary>A szerver eszközei (<c>tools/list</c>).</summary>
public async Task<IList<McpClientTool>> ListToolsAsync(CancellationToken cancellationToken = default) =>
    await Session.ListToolsAsync(cancellationToken: cancellationToken);

/// <summary>Egy eszköz meghívása a szerveren (<c>tools/call</c>).</summary>
public async Task<CallToolResult?> CallToolAsync(string toolName, IReadOnlyDictionary<string, object?> toolInput, CancellationToken cancellationToken = default) =>
    await Session.CallToolAsync(toolName, toolInput, cancellationToken: cancellationToken);
```

A többi a 49. leckében már elkészült, és most kezdett el működni:

- a `ToolManager` az MCP eszközleírásból Claude eszközsémát készít;
- az eszközkérést ahhoz a klienshez irányítja, amelyik ismeri az eszközt;
- az `IsError` eredményből kivételt csinál, így az `is_error = true` tool_resultként jut vissza Claude-hoz;
- a `ClaudeChat.RunConversationAsync` futtatja az eszközciklust.

## Kimenet

**A kliens teszt (`--list-tools`), rövidítve:**

```text
{"name":"read_doc_contents","description":"Read the contents of a document and return it as a string.","inputSchema":{"type":"object","properties":{"docId":{...}},"required":["docId"]},"annotations":{"readOnlyHint":true,...}}
{"name":"edit_document","description":"Edit a document by replacing a string in the documents content with a new string.","inputSchema":{...,"required":["docId","oldStr","newStr"]},"annotations":{"destructiveHint":true,...}}
```

**A teljes folyamat Claude-dal (claude-haiku-5-5):**

```text
Modell: claude-haiku-5-5. MCP szerverek: DocumentMCP 0.1.0. Eszközök: 2.
> What is the contents of the report.pdf document?
   [1. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → ["The report details the state of a 20m condenser tower."]]
   [2. kör: "end_turn", eszközhívás: nincs]

The report describes the state of a 20m condenser tower.

> In report.pdf, change 20m to 25m, then show me the new text.
   [1. kör: "tool_use", eszközhívás: 1]
   [eszköz: edit_document → ["Replaced 1 occurrence(s) in report.pdf."]]
   [2. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → ["The report details the state of a 25m condenser tower."]]
   [3. kör: "end_turn", eszközhívás: nincs]

The report now reads: "The report details the state of a 25m condenser tower."

> What does notes.md say?
   [1. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → HIBA: Hiba: ["An error occurred invoking 'read_doc_contents': Doc with id notes.md not found"]]
   [2. kör: "end_turn", eszközhívás: nincs]

I couldn't find notes.md. The document reader returned "Doc with id notes.md not found." Can you check the document ID or name? If it has a different ID, I can try again with that.

> Which documents are available?
   [1. kör: "end_turn", eszközhívás: nincs]

I can't list the available documents. My tools only let me read or edit a document when I already know its ID, and I have no way to browse or search for them. If you give me the name of a document, I can open it.
```

**Tokenek:** az első három kérdés 8254 input és 371 output, kb. $0,0010. A második futás (a hibás eset újra, plusz a dokumentumlista) 2768 input és 275 output, kb. $0,0004.

## Az eredmény értelmezése

- **A 49. lecke óta először használ Claude eszközt ebben a projektben.** Az „Eszközök: 2” sor és az első kérdés `tool_use` köre mutatja, hogy a teljes lánc működik: MCP szerver → kliens → `ToolManager` → Claude → vissza.
- **A szerkesztés kérésre két eszközhívás lett, két egymás utáni körben:** előbb `edit_document`, aztán `read_doc_contents`. Claude nem a saját fejéből írta meg az új szöveget, hanem a szervertől olvasta vissza. A második kört az tette lehetővé, hogy a szerkesztő eszköz visszajelzést ad („Replaced 1 occurrence(s)”), nem csak csendben lefut.
- **A hibás dokumentumnál a szerver üzenete szó szerint eljutott Claude-hoz,** aki ebből jó választ adott: nincs ilyen dokumentum, adj másik azonosítót. Ez az 50. leckében bevezetett `McpException` haszna.
- **A dokumentumlistát Claude nem tudja lekérni,** és ezt pontosan meg is mondta, nem találgatott fájlneveket. Ezt a hiányt pótolja az 53. lecke: az erőforrások (resources) között lesz az összes dokumentumazonosító.
- **A „HIBA: Hiba:” kettőzés csak a kijelzésé.** A `ClaudeChat` a kivétel üzenete elé „Hiba: ” előtagot tesz (így megy Claude-nak), a konzolos callback pedig még egy „HIBA: ” címkét. Claude-ot a magyar előtag nem zavarta.

## Amit magammal viszek

- **A kliens oldala vékony.** A két metódus egy-egy SDK-hívás. A munka a sémák átalakításában és az eszközciklusban van, és az nem MCP-függő: ugyanaz, mint a korábbi tool use leckék saját eszközeinél.
- **Az MCP szerver eszközei Claude-nak ugyanolyanok, mint a saját eszközeink.** Az MCP csak azt változtatja meg, honnan jön a séma és ki hajtja végre a hívást.
- **Egy eszköz visszajelzése irányítja a modell következő lépését.** A „Replaced 1 occurrence(s)” és a pontos hibaüzenet miatt döntött jól Claude.

## Buktatók

- **A `System.Text.Json` alapból HTML-biztosan kódol,** ezért az első futásban az aposztróf `'`-ként jutott el Claude-hoz (`An error occurred invoking 'read_doc_contents'`). Claude így is megértette, de a modellnek olvasható szöveg kell. A `ToolManager` most `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`-et használ. Ez itt biztonságos, mert az eredmény nem kerül HTML-be.
- **A `--list-tools` tesztet az API-kulcs ellenőrzése elé tettem,** hogy Claude nélkül, kulcs nélkül is fusson, ahogy a kurzus tesztje.
- **A `FindClientWithToolAsync` minden eszközhívásnál újra lekéri a szerverek eszközlistáját,** ahogy a kurzus kódja is. Egy szervernél ez nem számít. Sok szervernél vagy gyakori hívásnál érdemes lenne gyorsítótárazni, és a `notifications/tools/list_changed` értesítésre frissíteni.

## Következő lépés

[53. lecke: Defining resources](https://academy.claude.com/courses/building-with-the-claude-api/defining-resources)
