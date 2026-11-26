# 51 – The server inspector

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/the-server-inspector
- **Típus:** gyakorlati lecke, kód nélkül (kb. 4 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../DocumentMcpServer), változtatás nélkül (az 50. lecke állapota).
- **Eszköz:** MCP Inspector 2.16.0 (`@modelcontextprotocol/inspector`, npm), helyben, a localhoston.
- **Képernyőképek:** [`code/51-inspector-read.jpg`](code/51-inspector-read.jpg), [`code/51-inspector-edit-error.jpg`](code/51-inspector-edit-error.jpg)
- **Állapot:** ✅ 2026-11-26

## Miről szól

Egy MCP szervert nem kell Claude-hoz vagy egy teljes alkalmazáshoz kötni ahhoz, hogy kipróbáljuk. Erre való az **MCP Inspector**, egy böngészős felület, amely MCP kliensként csatlakozik a szerverhez.

**Indítás:**

```bash
mcp dev mcp_server.py                                      # uv-vel (a Python SDK parancsa)
npx @modelcontextprotocol/inspector mcp run mcp_server.py  # pip-pel, uv nélkül
```

A fejlesztői szerver a 6277-es porton indul, és kiír egy helyi URL-t. A lecke képei és videója az inspector 1-es verzióját mutatják, de az `mcp dev` ma már a 2-est indítja, amelyhez Node.js 22.19 vagy újabb kell. A 2-es verzióban:

- a „Connect” gomb helyett a szerver kártyáján lévő kapcsolót kell bekapcsolni;
- a Tools fül gomb nélkül listázza az eszközöket („List Tools” nincs);
- a „Run Tool” neve „Execute Tool”.

**A tesztelés menete:** Tools fül → eszköz kiválasztása → paraméterek kitöltése → futtatás → az eredmény megjelenik. A műveletek láncolhatók: egy szerkesztés után azonnal újra lehet futtatni az olvasást, és látszik, hogy a változás megtörtént.

**A fejlesztési ciklus:** módosítom a szervert → az inspectorban kipróbálom az eszközt → ellenőrzöm az eredményt → a hibát elszigetelten keresem. Nem kell hozzá teljes alkalmazás.

## Python → C#

| Python | C# / .NET | Megjegyzés |
|---|---|---|
| `mcp dev mcp_server.py` | – | Az `mcp` parancs a Python SDK része, .NET-ben nincs megfelelője |
| `npx @modelcontextprotocol/inspector mcp run mcp_server.py` | `npx @modelcontextprotocol/inspector@2.16.0 dotnet run --no-build --project <DocumentMcpServer.csproj>` | Az inspector a szerver indító parancsát kapja, a nyelv mindegy neki. A `--no-build` miatt a buildkimenet nem kerül a stdout-ra, ami elrontaná a stdio-protokollt (49. lecke) |

## A futtatás

```powershell
dotnet build DocumentMcpServer/DocumentMcpServer.csproj
$env:MCP_AUTO_OPEN_ENABLED = 'false'   # ne nyisson saját böngészőt, a böngészőpanelen nyitottam meg
npx -y @modelcontextprotocol/inspector@2.16.0 dotnet run --no-build --project <...>\DocumentMcpServer\DocumentMcpServer.csproj
```

Az inspector a `http://127.0.0.1:6274` címen indult, egy véletlen tokennel az URL-ben (`MCP_INSPECTOR_API_TOKEN`). Csak ezzel a tokennel lehet megnyitni, így a helyi gépen futó más weboldalak nem tudják vezérelni.

## Kimenet (a felületen)

| Lépés | Eszköz és argumentumok | Eredmény |
|---|---|---|
| Csatlakozás | a „dotnet” kártya kapcsolója | `Connected`, protokoll: `MCP 2025-11-25`, a fejlécben a szerver neve: `DocumentMCP` |
| Tools fül | – | `Tools (2)`: `edit_document`, `read_doc_contents` |
| 1. | `read_doc_contents`, `docId = deposition.md` | `This deposition covers the testimony of Angela Smith, P.E.` (75 ms) |
| 2. | `edit_document`, `deposition.md`, `Angela Smith` → `Jane Doe` | `Replaced 1 occurrence(s) in deposition.md.` (73 ms) |
| 3. | ugyanez még egyszer | **Tool Error:** `An error occurred invoking 'edit_document': The text to replace was not found in doc deposition.md. It must match exactly, including whitespace.` |
| 4. | `read_doc_contents`, `deposition.md` | `This deposition covers the testimony of Jane Doe, P.E.` (73 ms) |

![Az olvasás a szerkesztés után, mellette a Protocol panel](code/51-inspector-read.jpg)

![A második, azonos szerkesztés hibája](code/51-inspector-edit-error.jpg)

## Az eredmény értelmezése

- **Az inspectornak mindegy, milyen nyelven írták a szervert.** Egy parancsot kap, elindítja, és stdio-n beszél vele. A C# szerver ugyanúgy működött, mint a lecke Python-szervere.
- **A felület a sémából épül.** A mezők neve `docId`, `oldStr`, `newStr` (a camelCase nevek az 50. leckéből), alattuk a `[Description]` szövege, a csillag a kötelező paramétert jelöli. Ez ugyanaz a séma, amit Claude is megkap.
- **Az annotációk látszanak.** Az olvasó eszköz `READ-ONLY`, a szerkesztő `DESTRUCTIVE` címkét kapott. Ez az 50. leckében beállított `ReadOnly = true` és `Destructive = true` eredménye.
- **A láncolás bizonyítja, hogy az állapot megmarad.** A 4. lépés már a módosított szöveget adta, ahogy a lecke leírja.
- **Az eszközhiba nem protokollhiba.** A Results panel piros „Tool Error” dobozban mutatta a 3. lépést, és a History is `ERROR`-nak jelölte. A Protocol panelen viszont ugyanaz a `tools/call` hívás `OK`, mert a JSON-RPC kérés sikerült: a hiba a válasz `isError` mezőjében jön. Ezért kapja meg Claude is olvasható üzenetként, és nem szakad meg a beszélgetés.
- **Csak a Tools fül jelent meg.** Resources és Prompts fül nincs, mert a szervernek még nincsenek erőforrásai (53. lecke) és promptjai (55. lecke). Az inspector a szerver képességei alapján mutatja a füleket.
- **A Logs panel üres maradt.** A szerver stderr-re és csak Error szinten naplóz (49. lecke), MCP-naplóüzenetet (`notifications/message`) nem küld.

## Amit magammal viszek

- **MCP szervert az inspectorral kell először kipróbálni, nem Claude-dal.** Gyors, ingyenes, és pontosan azt mutatja, amit egy kliens látna: a sémát, az annotációkat és a hibákat.
- **Az 50. leckében írt ellenőrző szkript ugyanezt tudja, csak automatizálva.** Az inspector a felfedezésre jó, a szkript az ismételhető ellenőrzésre (például a szerver módosítása után).
- **Az eszközhibát az eredmény jelzi, nem a protokoll.** Hibakeresésnél mindkét szintet érdemes nézni.

## Buktatók

- **Az inspector magától megnyitná a rendszer böngészőjét.** Az `MCP_AUTO_OPEN_ENABLED=false` kikapcsolja, a kiírt URL-t pedig kézzel kell megnyitni a tokennel együtt.
- **Az npm-csomag verzióját rögzítettem (`@2.16.0`).** Verzió nélkül az `npx` mindig a legújabbat töltené le, és a felület megváltozhat. Ugyanezt jelzi a lecke 1-es és 2-es verzióról szóló figyelmeztetése is.
- **A szervert előbb le kell fordítani.** A `--no-build` miatt az inspector a legutóbbi buildet indítja, egy kódmódosítás tehát csak `dotnet build` után látszik. Az inspectorban ilyenkor a kapcsolót ki-be kell kapcsolni, hogy a szerver újrainduljon.
- **A szerverfolyamat az inspectorral együtt áll le.** A futás után nem maradt `dotnet` vagy `node` folyamat.

## Következő lépés

[52. lecke: Implementing a client](https://academy.claude.com/courses/building-with-the-claude-api/implementing-a-client)
