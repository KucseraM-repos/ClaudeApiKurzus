# 48 – MCP clients

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/mcp-clients
- **Típus:** elméleti, kód nélkül (kb. 2 perc). A kliens és a szerver a 49–56. leckében készül el.
- **Állapot:** ✅ 2026-11-26

## Miről szól

Az **MCP kliens** a híd a saját szerverünk és az MCP szerverek között. Rajta keresztül érjük el egy MCP szerver összes eszközét: az üzenetküldést és a protokoll részleteit a kliens intézi.

**Transzportfüggetlen.** A kliens és a szerver többféle csatornán beszélhet egymással:

- **a leggyakoribb:** mindkettő ugyanazon a gépen fut, és a **standard bemeneten/kimeneten (stdio)** kommunikálnak;
- **de lehet:** HTTP, WebSocket vagy más hálózati protokoll is.

**Üzenettípusok.** Kapcsolódás után a kliens és a szerver az MCP specifikációban rögzített üzeneteket váltja. A két legfontosabb:

- **ListToolsRequest / ListToolsResult:** a kliens megkérdezi, milyen eszközei vannak a szervernek, és megkapja a listát;
- **CallToolRequest / CallToolResult:** a kliens megkéri a szervert, hogy futtasson egy eszközt adott paraméterekkel, és megkapja az eredményt.

**A teljes folyamat** (a felhasználó kérdése: „Milyen repóim vannak?”):

1. A felhasználó elküldi a kérdést a szerverünknek.
2. A szerverünknek Claude előtt kell az eszközlista: az MCP kliens `ListToolsRequest`-et küld az MCP szervernek, és `ListToolsResult`-ot kap.
3. A szerverünk elküldi Claude-nak a kérdést és az eszközöket.
4. Claude úgy dönt, hogy eszközt hív, és eszközkérést (tool use) küld vissza.
5. A szerverünk megkéri az MCP klienst, hogy futtassa az eszközt. A kliens `CallToolRequest`-et küld, az MCP szerver pedig meghívja a GitHub API-t.
6. A GitHub válasza `CallToolResult`-ként jön vissza az MCP szerveren és a kliensen át a szerverünkhöz.
7. A szerverünk az eredményt tool resultként elküldi Claude-nak.
8. Claude megfogalmazza a választ, a szerverünk továbbadja a felhasználónak.

Sok lépés, de mindegyik szereplőnek világos a feladata. A kliens elrejti a szerverrel való kommunikáció bonyolultságát, így az alkalmazás logikájára lehet figyelni.

## Hogyan illeszkedik a mi kódunkhoz

A folyamat 3–8. lépése pontosan a 4. fejezet eszközciklusa (`ClaudeChat.RunConversationAsync`). Csak két ponton kell MCP-re cserélni:

| A 4. fejezetben | MCP-vel |
|---|---|
| A sémák a kódban vannak (`DateTimeTools.GetCurrentDateTimeSchema` …) | A sémák a `ListToolsResult`-ból jönnek, és Claude eszközlistájává alakítjuk őket |
| `RunTool(toolUse)`: egy `switch` a saját C# metódusainkra | `RunTool(toolUse)`: `CallToolRequest` az MCP szervernek, a `CallToolResult` szövege lesz a tool result |

A ciklus maga, a `tool_use` → `tool_result` párosítás, a hibák `is_error`-ként való visszaküldése és a `pause_turn` kezelése változatlan marad. Claude nem tudja, és nem is kell tudnia, hogy az eszköz MCP szerveren fut.

## Hogyan néznek ki az üzenetek

A lecke csak a neveket mutatja. A specifikáció szerint az MCP üzenetei **JSON-RPC 2.0** formátumúak. stdio-n soronként egy JSON-üzenet megy. Egy eszközlista-kérés és válasz vázlatosan:

```json
{"jsonrpc": "2.0", "id": 1, "method": "tools/list"}

{"jsonrpc": "2.0", "id": 1, "result": {"tools": [
  {"name": "get_repos", "description": "List the user's repositories", "inputSchema": {"type": "object", "properties": {}}}
]}}
```

Egy eszközhívás és az eredménye:

```json
{"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": "get_repos", "arguments": {}}}

{"jsonrpc": "2.0", "id": 2, "result": {"content": [{"type": "text", "text": "repo-a, repo-b"}], "isError": false}}
```

Ami ebből a mi kódunk szempontjából fontos:

- **A `name` / `description` / `inputSchema` szinte egy az egyben Claude eszközsémája** (`name` / `description` / `input_schema`). Csak a mezőnév írásmódja más (camelCase vs. snake_case).
- **A `CallToolResult` `content` listája és `isError` mezője** a Claude-os `tool_result` blokk `content`-jének és `is_error`-jának felel meg.
- **Az üzenetváltás előtt kézfogás van** (`initialize`): a kliens és a szerver egyeztetik a protokollverziót és azt, ki mit tud. Ezt az SDK intézi.
- **A specifikáció két szabványos transzportot rögzít:** stdio és HTTP (Streamable HTTP). A lecke által említett WebSocket saját (custom) transzportként lehetséges.

## Amit magammal viszek

- **Az MCP kliens két dolgot csinál nekünk:** lekéri az eszközlistát (`tools/list`), és meghívja az eszközt (`tools/call`).
- **Az eszközciklus nem változik,** csak a sémák forrása és a `RunTool` belseje.
- **stdio a legegyszerűbb:** a kliens elindítja a szervert gyerekfolyamatként, és a bemenetén/kimenetén beszélget vele. Hálózat, port és hitelesítés nem kell.
- **Az MCP-séma és a Claude-séma közel azonos,** így az átalakítás pár sor.

## Következő lépés

[49. lecke: Project setup](https://academy.claude.com/courses/building-with-the-claude-api/project-setup). Itt dől el, milyen .NET-projektekben és melyik C# MCP SDK-val készül a szerver és a kliens.
