# 60 – Adding MCP servers to Claude Code

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/enhancements-with-mcp-servers
- **Típus:** gyakorlati lecke (kb. 7 perc).
- **Kipróbálva:** a saját [`DocumentMcpServer`](../../DocumentMcpServer)-ünk (7. fejezet) a terminálos Claude Code-ban (2.1.332).
- **Tesztszkript:** [`code/60-claude-mcp-run.ps1`](code/60-claude-mcp-run.ps1). Print módban, tiszta környezetben, Haiku 5.5-tel futtatja a három esetet, és a `stream-json` kimenetből kiírja az eszközhívásokat.
- **Állapot:** ✅ 2026-11-26

## Miről szól

A Claude Code-ba MCP kliens van beépítve, így MCP szerverek csatlakoztatásával bővíthető, amit Claude tud. Egy szerver háromféle dolgot adhat:

- **eszközt (tool):** műveletek végzésére;
- **promptot:** sablonokat;
- **erőforrást (resource):** adatok elérésére.

**Egy szerver regisztrálása:**

```bash
claude mcp add [server-name] [command-to-start-server]
claude mcp add documents uv run main.py
```

Regisztráció után a Claude Code induláskor automatikusan csatlakozik a szerverhez.

**A példa:** egy `document_path_to_markdown` eszköz, amely PDF- és Word-dokumentumokat olvas. A „Convert the tests/fixtures/mcp_docs.docx file to markdown” kérésre Claude magától ezt az eszközt használja.

**Népszerű MCP szerverek:**

- **sentry-mcp:** a Sentryben naplózott hibák felderítése és javítása;
- **playwright-mcp:** böngészőautomatizálás teszteléshez és hibakereséshez;
- **figma-context-mcp:** Figma-tervek Claude számára;
- **mcp-atlassian:** Confluence és Jira;
- **firecrawl-mcp-server:** webes adatgyűjtés;
- **slack-mcp:** üzenetküldés és válasz Slack-szálakra.

**Az igazi erő a kombinálásban van.** Például a Sentry adja a hibát, a Jira a ticket követelményeit, a Slack értesíti a csapatot, és mindehhez jönnek a belső eszközök saját szerverei. Így Claude a már használt eszközökkel együtt dolgozik.

## Nálunk

**A regisztráció.** A szerver a 7. fejezetben megírt C# MCP szerverünk, a lecke `uv run main.py`-ja helyett `dotnet run`-nal indul:

```powershell
claude mcp add documents -- dotnet run --no-build --project %USERPROFILE%\source\CV\claude-academy\ClaudeApiKurzus\DocumentMcpServer\DocumentMcpServer.csproj
```

```text
Added stdio MCP server documents with command: dotnet run --no-build --project …\DocumentMcpServer.csproj to local config
File modified: %USERPROFILE%\.claude.json [project: C:/Users/<felhasználó>/source/CV/claude-academy/ClaudeApiKurzus]
```

A `--` választja el a Claude Code saját kapcsolóit a szerver parancsától, különben a `--no-build`-ot és a `--project`-et a `claude` a magáénak hinné. A `--no-build` miatt a szervert előbb le kell fordítani.

**Az ellenőrzés (`claude mcp list` és `claude mcp get documents`, rövidítve):**

```text
claude.ai Claude Docs: https://api.anthropic.com/v1/pages/mcp - √ Connected
claude.ai Microsoft Learn: https://learn.microsoft.com/api/mcp - √ Connected
plugin:engineering:slack: https://mcp.slack.com/mcp (HTTP) - ! Needs authentication
...
documents: dotnet run --no-build --project …\DocumentMcpServer.csproj - √ Connected

documents:
  Scope: Local config (private to you in this project)
  Status: √ Connected
  Type: stdio
```

## Kimenet (a tesztszkript)

**1. Sima kérdés, a szerver megnevezése nélkül:**

```text
> What does the report.pdf document say? Answer in one sentence.
   [init: documents=connected; eszközök: mcp__documents__edit_document, mcp__documents__read_doc_contents; parancsok: mcp__documents__format]
   [tool_use: Glob {"pattern":"**/report.pdf",...}]
   [tool_result: No files found]
   [tool_use: Glob {"pattern":"**/report*","path":"%USERPROFILE%\\source\\CV\\claude-academy"}]
   [tool_result HIBA: Claude requested permissions to read from %USERPROFILE%\source\CV\claude-academy, but you haven't granted it yet.]
   [tool_use: Glob {"pattern":"**/report.md",...}]
   [tool_result: ClaudeApiKurzus\bin\Debug\net10.0\report.md ClaudeApiKurzus\report.md]

I couldn't find a `report.pdf` anywhere in the project folder (`ClaudeApiKurzus`), so I can't say what it contains. The project does have a `report.md` (at `ClaudeApiKurzus/report.md`), which is probably the file you mean; ...
   [eredmény: success, 4 kör, 5 s, listaár: 0.0049 USD]
```

**1b. Ugyanez, a szervert megnevezve:**

```text
> Using the documents MCP server, what does the report.pdf document say? Answer in one sentence.
   [tool_use: ToolSearch {"query":"select:mcp__documents__read_doc_contents"}]
   [tool_use: mcp__documents__read_doc_contents {"docId":"report.pdf"}]
   [tool_result: The report details the state of a 20m condenser tower.]

According to the documents MCP server, report.pdf says that the report details the state of a 20 m condenser tower.
   [eredmény: success, 3 kör, 3 s, listaár: 0.0041 USD]
```

**2. Erőforrás-említés (`@szerver:uri`):**

```text
> @documents:docs://documents/plan.md Summarize this document in one sentence.
   [tool_use: ToolSearch {"query":"select:mcp__documents__read_doc_contents"}]
   [tool_use: mcp__documents__read_doc_contents {"docId":"docs://documents/plan.md"}]
   [tool_result HIBA: An error occurred invoking 'read_doc_contents': Doc with id docs://documents/plan.md not found]
   [tool_use: mcp__documents__read_doc_contents {"docId":"plan.md"}]
   [tool_result: The plan outlines the steps for the project's implementation.]

The document is a plan that outlines the steps for the project's implementation.
   [eredmény: success, 4 kör, 5 s, listaár: 0.0046 USD]
```

**2b. A közvetlen erőforrás (`docs://documents`) említése:**

```text
> @documents:docs://documents Which document ids are in this list? Answer with the ids only.
   [tool_use: ToolSearch {"query":"select:ReadMcpResourceTool"}]
   [tool_use: ReadMcpResourceTool {"server":"documents","uri":"docs://documents"}]
   [tool_result: {"contents":[{"uri":"docs://documents","mimeType":"application/json","text":"[\"deposition.md\",\"financials.docx\",\"outlook.pdf\",\"plan.md\",\"report.pdf\",\"spec.txt\"]"}]}]

deposition.md, financials.docx, outlook.pdf, plan.md, report.pdf, spec.txt
   [eredmény: success, 3 kör, 3 s, listaár: 0.0042 USD]
```

**3. A szerver promptja slash-parancsként:**

```text
> /mcp__documents__format spec.txt
   [tool_use: ToolSearch {"query":"select:mcp__documents__read_document,mcp__documents__edit_document"}]
   [tool_use: ToolSearch {"query":"select:mcp__documents__read_doc_contents"}]
   [tool_use: mcp__documents__read_doc_contents {"docId":"spec.txt"}]
   [tool_result: These specifications define the technical requirements for the equipment.]
   [tool_use: mcp__documents__edit_document {"docId":"spec.txt","oldStr":"These specifications define …","newStr":"# Specifications\n\nThese specifications define …"}]
   [tool_result: Replaced 1 occurrence(s) in spec.txt.]

# Specifications

These specifications define the technical requirements for the equipment.
   [eredmény: success, 5 kör, 6 s, listaár: 0.0050 USD]
```

## Az eredmény értelmezése

- **A Claude Code ugyanazt a szervert használja, mint a saját C# kliensünk.** Kódváltoztatás nélkül megkapta mindkét eszközt (`mcp__documents__…`) és a `format` promptot is, slash-parancsként (`/mcp__documents__format`). Ez a 47. lecke ígérete: egy MCP szerver bármelyik kliensből használható.
- **Az eszközneveket a Claude Code előtaggal látja el** (`mcp__<szerver>__<eszköz>`). Így két szerver azonos nevű eszközei nem ütköznek. Az engedélyezésnél (`--allowedTools`) is ezt a nevet kell használni.
- **A szerver megnevezése nélkül Claude a fájlrendszerben kereste a `report.pdf`-et** (1. eset). Két oka van:
  - **A Claude Code az MCP-eszközöket nem adja át előre a modellnek.** Csak a nevük ismert, a sémájukat a `ToolSearch` tölti be, amikor kell. A 2. és a 3. esetben látszik is a `ToolSearch` hívás.
  - **Egy „report.pdf” kérdés a Claude Code-ban elsősorban fájlra utal.** A mi dokumentumaink a szerver memóriájában vannak, nem fájlok.
  - A lecke példájában ez nem jön elő, mert ott az eszköz pont fájlútvonalat vár. Elég volt megnevezni a szervert (1b), és az első kísérletre a jó eszközt hívta.
  - Tanulság: az eszköz leírása (description) itt még fontosabb, mint a saját kliensünkben. A „Read the contents of a document” nem mondja meg, hogy nem fájlrendszerbeli dokumentumról van szó.
- **Az `@documents:docs://…` említés print módban egyik esetben sem lett automatikus csatolmány.** Claude szövegként kapta, és maga olvasta be:
  - **a közvetlen erőforrást (2b)** a Claude Code beépített `ReadMcpResourceTool` eszközével, a szerver `resources/read` válaszát szó szerint megkapva, MIME-típussal együtt;
  - **a sablonos erőforrás példányát (2)** nem erőforrásként, hanem a `read_doc_contents` eszközzel. Előbb a teljes URI-val (hiba), aztán a hibaüzenetből javítva a puszta azonosítóval.
  - Az eredmény mindkétszer jó lett, de egy plusz körrel, nem az 54. leckében megismert úton (a tartalom közvetlenül a promptban, eszközhívás nélkül).
  - A dokumentáció szerint a hivatkozott erőforrást a Claude Code automatikusan lekéri és csatolja, és az `@` gépelésekor a kiegészítés is felkínálja. Print módban ezt nem láttam. Hogy interaktív módban másképp működik-e, és a sablonos URI-t is felismeri-e, azt nem próbáltam ki.
- **A prompt slash-parancsként pontosan úgy működött, mint a saját CLI-nkben** (56. lecke): `/mcp__documents__format spec.txt`. Interaktív módban a dokumentáció szerint `/documents:format (MCP)` néven jelenik meg a `/` menüben, az `mcp__…` alak is futtatja. Az argumentum (`doc_id`) átment, Claude elolvasta, átírta és visszaadta a dokumentumot. A nevet egyszer elrontotta (`read_document`), a `ToolSearch` második hívása javította.
- **A szerver állapota futásonként újraindul.** Minden `claude -p` hívás saját szerverfolyamatot indít, így a 3. eset szerkesztése a következő futásnál már nem látszana. Ez a memóriabeli `DocumentStore` természete (50. lecke).
- **Az öt futás összesen kb. 0,023 USD lett volna listaáron** Haiku 5.5-tel. Pro bejelentkezéssel ez a keretből fogy.

## Amit magammal viszek

- **`claude mcp add <név> -- <parancs>`**, és a szerver minden új Claude Code munkamenetben ott van. A `--` a parancs argumentumai miatt kell.
- **A hatókör (scope) számít.** Az alapértelmezett `local` csak nekem szól, ebben a projektben (`~\.claude.json`). A `project` hatókör egy `.mcp.json` fájlba írja a szervert, amely a repóba kerül, és a csapat is megkapja. A `user` hatókör minden projektemre érvényes.
- **Egy MCP szerver leírásait úgy kell megírni, hogy egy általános ágens is értse:** mi ez, és mikor kell használni. A saját kliensünkben a rendszerprompt adta a kontextust, a Claude Code-ban csak a leírás van.
- **A `claude mcp list` az összes forrást mutatja:** a helyi szervereket, a claude.ai-fiókhoz kötött connectorokat és a pluginok szervereit is. Ez jó áttekintés arról, mit lát Claude.

## Buktatók

- **A `--` nélkül a `dotnet run` kapcsolóit a `claude` értelmezné.**
- **A szerver `--no-build`-del indul,** tehát egy szervermódosítás után előbb `dotnet build` kell, különben a régi bináris fut.
- **Print módban az MCP-eszközökhöz engedély kell:** `--allowedTools mcp__documents__read_doc_contents,mcp__documents__edit_document`. Interaktív módban a Claude Code első használatkor megkérdezi.
- **A tesztszkript kimenetében a magyar ékezetek elromlottak,** amikor a `*>` átirányítás a Windows PowerShell 5.1 alapértelmezett kódolásával írta a fájlt (az első futás). A futtatás nem sérült, csak a kiírás. A jegyzetbe a szöveget javítva másoltam át.
- **A szerver regisztrációja megmaradt** a `~\.claude.json`-ban (local scope). Eltávolítás: `claude mcp remove documents -s local`.

## Következő lépés

9. fejezet: [61. lecke: Agents and workflows](https://academy.claude.com/courses/building-with-the-claude-api/agents-and-workflows)
