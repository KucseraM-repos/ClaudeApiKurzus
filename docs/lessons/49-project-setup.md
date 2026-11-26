# 49 – Project setup

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/project-setup
- **Típus:** projektbeállítás (kb. 5 perc). Erre a projektre épül a 7. fejezet többi leckéje.
- **Alkalmazás:** két új projekt a solutionben (.NET 10, `ModelContextProtocol` 2.4.0):
  - [`DocumentMcpServer/`](../../DocumentMcpServer): stdio MCP szerver, a dokumentumok a memóriában;
  - [`DocumentMcpClient/`](../../DocumentMcpClient): parancssoros chat, MCP kliens + Claude (`Anthropic` 13.9.0).
- **Kiinduló projekt:** a lecke `cli_project.zip`-je (Python), csak olvasásra töltöttem le, a repóba nem került.
- **Pillanatképek:** [`code/49-McpDocumentClient.cs`](code/49-McpDocumentClient.cs), [`code/49-DocumentStore.cs`](code/49-DocumentStore.cs) (a TODO-k a következő leckékhez)
- **Állapot:** ✅ 2026-11-26

## Miről szól

Egy parancssoros chatbot készül, amellyel a felhasználó dokumentumokkal dolgozhat. Két része van:

- **MCP kliens:** a felhasználóval való interakciót kezeli;
- **saját MCP szerver:** a dokumentumműveleteket kezeli. Két eszköze lesz: egy a dokumentum tartalmának olvasására és egy a szerkesztésére. A dokumentumok a memóriában vannak, adatbázis nem kell.

**Fontos megjegyzés az architektúráról:** valódi projektben általában vagy klienst, vagy szervert írunk, nem mindkettőt. MCP szervert akkor, ha a szolgáltatásunkat más fejlesztők számára tesszük elérhetővé; MCP klienst akkor, ha meglévő MCP szerverekhez kapcsolódunk. Itt csak tanulási céllal készül mindkettő, hogy lássuk, hogyan kommunikálnak.

**Beállítás:** a kiinduló projekt letöltése, az API-kulcs a `.env`-be, a függőségek telepítése (`uv` vagy `pip`), majd az indítás (`uv run main.py`).

**Az alapállapot ellenőrzése.** A lecke két kérdést javasol:

1. **„what's 1+1?”**, és nem elég, hogy jön válasz: ellenőrizni kell, hogy tényleg 2. A helyes válasz bizonyítja, hogy az API-kulcs, a függőségek és a chat-ciklus működik.
2. **„what do the documents say?”**, és bármi is a válasz, az nem jöhetett a dokumentum-eszközökből, mert azok még nincsenek kész. Ez a modell saját válasza.

**A szokás, amit a lecke tanítani akar:** minden új réteg (eszköz, adatforrás, MCP szerver) előtt kérdezzünk meg a futó rendszertől valamit, aminek tudjuk a válaszát. Csak egy ellenőrzött alapállapothoz képest lehet hibát keresni. Az ellenőrzés alapossága igazodjon ahhoz, mibe kerül a tévedés: itt egy hibás alap minden későbbi leckét elrontana, az ellenőrzés pedig két kérdés.

## A kiinduló projekt felépítése (Python)

| Fájl | Mit csinál | Mi van még hátra benne |
|---|---|---|
| `mcp_server.py` | `FastMCP("DocumentMCP")`, 6 dokumentum egy szótárban, stdio | TODO: 2 eszköz, 2 erőforrás, 2 prompt |
| `mcp_client.py` | `MCPClient`: kapcsolódás stdio-n (`StdioServerParameters`, `ClientSession.initialize()`) | TODO: `list_tools`, `call_tool`, `list_prompts`, `get_prompt`, `read_resource` |
| `core/tools.py` | `ToolManager`: MCP eszköz → Claude-séma, eszközkérés → a megfelelő kliens | – (kész) |
| `core/chat.py` | `Chat`: az eszközciklus (amíg `stop_reason == "tool_use"`) | – |
| `core/cli_chat.py` | `CliChat`: `@dokumentum` említések erőforrásként, `/parancs` promptként, a lekérdezés promptja | – |
| `core/cli.py` | `prompt_toolkit`-es felület automatikus kiegészítéssel (`@`, `/`) | – |
| `main.py` | indítás: a dokumentumszerver + a parancssorban megadott további szerverek | – |

## Python → C#

| Python | C# (nálam) | Miért |
|---|---|---|
| `mcp` csomag (`FastMCP`, `ClientSession`) | `ModelContextProtocol` 2.4.0 (a hivatalos C# SDK) | |
| `FastMCP("DocumentMCP", log_level="ERROR")` + `mcp.run(transport="stdio")` | `Host.CreateApplicationBuilder` + `AddMcpServer(...).WithStdioServerTransport().WithToolsFromAssembly()` | A .NET Generic Host: DI, naplózás, leállítás |
| `log_level="ERROR"` | Minden napló a **stderr**-re (`LogToStandardErrorThreshold`), minimum `Error` | stdio-nál a stdout a protokoll csatornája; egy oda írt napló hibás JSON-RPC üzenet lenne |
| `docs = {...}` a modulban | `DocumentStore` singleton a DI-ban | Az eszközök (50.) konstruktorinjekcióval kapják meg |
| `MCPClient` + `AsyncExitStack` | `McpDocumentClient : IAsyncDisposable`, `McpClient.CreateAsync(new StdioClientTransport(...))` | A lezárás a szerver-gyerekfolyamatot is leállítja |
| `command="uv", args=["run", "mcp_server.py"]` | `dotnet run --no-build --project <DocumentMcpServer.csproj>` | A `--no-build` miatt nem kerül buildkimenet a stdout-ra |
| – | A szerverprojekt útvonala `AssemblyMetadata`-ként a kliens assemblyjében; `ProjectReference ReferenceOutputAssembly="false"` | A kliens bármelyik mappából indítható, és a szerver vele együtt fordul |
| `core/claude.py` (`Claude.chat`) | A `ClaudeApiKurzus` `ClaudeChat`-je, **linkelve** (`<Compile Include="..\ClaudeApiKurzus\Claude\ClaudeChat.cs" Link=...>`) | Ugyanaz az eszközciklus, nem másolat. A `temperature` és a `budget_tokens` a mi API-verziónkon úgyis 400-as hibát adna |
| `core/chat.py` ciklusa | `ClaudeChat.RunConversationAsync` | A 27. lecke óta megvan, `pause_turn`-t is kezel |
| `core/tools.py` | `ToolManager` (statikus): `ToClaudeTool`, `ExecuteToolRequestAsync` | Az MCP `isError` → kivétel → `is_error = true` (a `ClaudeChat` így kezeli) |
| `core/cli_chat.py` | `CliChat` (a kurzus promptja szó szerint) | |
| `core/cli.py` (`prompt_toolkit`, kiegészítés) | Egyszerű `Console.ReadLine` ciklus | A kiegészítést nem portoltam; az `@` és a `/` gépelve így is működik majd |
| `.env` (`CLAUDE_MODEL`, `ANTHROPIC_API_KEY`) | Környezeti változók; a modell alapból `claude-haiku-5-5` | Az API-kulcs ugyanaz a felhasználói környezeti változó, mint eddig |

A kliens TODO-metódusai (eszközlista, eszközhívás, promptok, erőforrás) üres eredményt adnak, ahogy a kiinduló projektben. A hozzájuk tartozó leckék töltik ki őket.

## Kimenet

```text
Modell: claude-haiku-5-5. MCP szerverek: DocumentMCP 0.1.0. Eszközök: 0.
Írd be a kérdésed (kilépés: üres sor után Ctrl+Z / Ctrl+D, vagy „exit”).
> what's 1+1?
   [1. kör: "end_turn", eszközhívás: nincs]

1+1 = 2

> what do the documents say?
   [1. kör: "end_turn", eszközhívás: nincs]

I don't see any documents in this conversation. Please paste the text or upload the files, and I'll tell you what they say.

> Tokenek: 576 input, 159 output
Maradt szerverfolyamat: 0
```

(Az utolsó sort a PowerShell írta ki a futás után: nem maradt `DocumentMcpServer` folyamat.)

## Az eredmény értelmezése

- **Az alapállapot rendben van.** Az 1+1 válasza 2. Ez a teljes láncot igazolja: a kulcsot, a `ClaudeChat`-et a linkelt fájllal, a chat-ciklust, és hogy a kliens elindította a szervert és kezet fogott vele (a szerver `DocumentMCP 0.1.0` néven mutatkozott be).
- **A dokumentumos kérdésre a modell maga válaszolt.** A kör kiírása szerint eszközhívás nem volt, és nem is lehetett, mert 0 eszköz van. A modell nem talált ki tartalmat, hanem azt mondta, nem lát dokumentumot. Ezt a viselkedést kell majd összevetni az 50–52. lecke után, amikor ugyanerre a kérdésre már eszközzel kell válaszolnia.
- **A szerver életciklusa rendben van.** A kliens lezárásakor a szerver-gyerekfolyamat is leállt.

## Amit magammal viszek

- **stdio-s MCP szervernél a stdout szent:** minden napló a stderr-re. Ez a .NET Generic Hostnál nem alapértelmezés (a konzolos napló alapból a stdout-ra ír), ezért be kell állítani.
- **A kliens indítja a szervert:** egy parancs és argumentumok (`dotnet run --no-build --project …`). A `--no-build` fontos, mert különben a buildkimenet a protokoll csatornájára kerülne.
- **Az alapállapotot két ismert válaszú kérdéssel ellenőrzöm,** és megnézem, jött-e eszközhívás. Ez lesz a mérce a következő leckékben.
- **A hívási réteget nem másolom, hanem linkelem:** így a `ClaudeChat` javításai (pl. a gyorsítótár, a kódfuttatási blokkok) az MCP kliensben is élnek.

## Buktatók

- **BOM a pipe-olt bemenetben.** A PowerShell pipe-ja az első sor elé egy BOM (U+FEFF) karaktert tett, és ez a kérdéssel együtt Claude-hoz is elment volna. A kliens most levágja (`TrimStart((char)0xFEFF)`). Interaktív használatnál ez nem jön elő.
- **Névütközés:** az `Anthropic.Models.Messages.Tool` és a `ModelContextProtocol.Protocol.Tool` is `Tool`. A `ToolManager`-ben teljes névvel hivatkozom rájuk.
- **A `ServerInfo` az SDK-ban nullázható.** Ezt a fordító figyelmeztetése jelezte.
- **A kész megoldást (`cli_project_COMPLETE.zip`) nem töltöttem le,** hogy a következő leckéket a saját megoldásom alapján csináljam meg.

## Következő lépés

[50. lecke: Defining tools with MCP](https://academy.claude.com/courses/building-with-the-claude-api/defining-tools-with-mcp)
