# 08 – The STDIO transport

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/the-stdio-transport
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc).
- **Ellenőrző szkript:** [`code/08-stdiocheck.cs`](code/08-stdiocheck.cs) (`dotnet run 08-stdiocheck.cs -- <DocumentMcpServer.csproj>`). MCP SDK nélkül, kézzel írt JSON-sorokkal beszélget a szerverrel, mintha a terminálba gépelnénk. Kimenete: [`code/08-stdiocheck-output.txt`](code/08-stdiocheck-output.txt).
- **Alkalmazáskód:** nem változott.
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A transzport az a csatorna, amelyen a JSON-üzenetek ténylegesen utaznak.** Sokféle lehet: HTTP-kérés, WebSocket, a kurzus tréfája szerint akár képeslapra írt JSON is (éles használatra nem ajánlott).

**A stdio transzport** a fejlesztés közben leggyakoribb: a kliens gyerekfolyamatként indítja a szervert, és a szabványos bemeneten és kimeneten kommunikálnak.

- A kliens a szerver **stdin**-jére írja az üzeneteit.
- A szerver a **stdout**-jára válaszol.
- **Bármelyik fél bármikor küldhet üzenetet.**
- Csak akkor működik, ha a kliens és a szerver **ugyanazon a gépen** fut.

**Kipróbálás a terminálból:** a szerver a stdin-t figyeli és a stdout-ra ír, ezért külön kliens nélkül is tesztelhető: JSON-üzeneteket lehet a terminálba illeszteni, és rögtön látszik a válasz.

**A háromlépéses kézfogás:** minden kapcsolat így kezdődik:

1. **Initialize Request:** a kliens küldi elsőként.
2. **Initialize Result:** a szerver válaszol, a képességeivel.
3. **Initialized Notification:** a kliens nyugtázza, erre nem jön válasz.

Csak ezután jöhetnek más kérések, például eszközhívás vagy a promptok listázása.

**A négy kommunikációs irány**, amelyet bármely transzportnak meg kell oldania, és stdio-n így néz ki:

| Irány | Stdio-n |
|---|---|
| kliens → szerver kérés | a kliens a stdin-re ír |
| szerver → kliens válasz | a szerver a stdout-ra ír |
| szerver → kliens kérés | a szerver a stdout-ra ír |
| kliens → szerver válasz | a kliens a stdin-re ír |

**Miért fontos:** a stdio az „ideális” eset, ahol a kétirányú kommunikáció akadálytalan. HTTP-n majd lesznek korlátok: a szerver nem mindig tud kérést indítani a kliens felé. A stdio az alapvonal, amelyhez a többi transzportot mérni kell. Fejlesztéshez és teszteléshez tökéletes, de ha a kliens és a szerver külön gépen fut, más transzport kell, a maga kompromisszumaival.

**A kurzus figyelmeztetése:** a 2026-07-28-as revízió megszüntette a kézfogást.

## Python → C#

A kurzus `uv run server.py` után a terminálba illeszti a JSON-t. Nálunk ennek megfelelője: `dotnet run --project DocumentMcpServer`, és ugyanígy lehet sorokat illeszteni.

**A kísérlet** ezt automatizálja: a szkript elindítja a szervert gyerekfolyamatként, és **MCP SDK nélkül**, kézzel írt JSON-sorokat ír a stdin-jére, a stdout-járól pedig soronként olvassa a választ. Három forgatókönyv, mindegyik új szerverfolyamattal:

- **A) 2025-11-25:** a háromlépéses kézfogás, eszközlista, `add` haladásjelzéssel, és a négy irány: a `list_roots` közben a szerver `roots/list` kérést küld, mi pedig kézzel válaszolunk rá a stdin-en. Végül egy nem JSON sor, és utána egy `ping`.
- **B) kézfogás nélkül:** azonnal `tools/call`, protokollverzió nélkül.
- **C) 2026-07-28:** kézfogás nélkül `server/discover`, majd `tools/call`, a környezettel a kérés `_meta`-jában.

Minden forgatókönyv végén lezárja a stdin-t, és megnézi, kilép-e a szerver, és írt-e valamit a stderr-re.

## Kimenet

(rövidítve; a teljes sorok a kimeneti fájlban)

```text
===== A) 2025-11-25: kézfogás, majd a négy irány
   ── 1. kézfogás: initialize kérés → eredmény → initialized értesítés
   → {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{"roots":{}},"clientInfo":{"name":"kezi-kliens","version":"1.0"}}}
   ← {"result":{"protocolVersion":"2025-11-25","capabilities":{"logging":{},"prompts":{"listChanged":true},"resources":{"listChanged":true},"tools":{"listChanged":true}},"serverInfo":{"name":"DocumentMCP","version":"0.1.0"}},"id":1,…
   → {"jsonrpc":"2.0","method":"notifications/initialized"}
   ──    eszközök: add, read_doc_contents, edit_document, research, list_roots, read_dir, file_info, summarize, summarize_document
   ── 3. kliens → szerver kérés, szerver → kliens értesítések és eredmény (add, progressToken-nel)
   → {"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{"progressToken":"p1"}}}
   ← {"method":"notifications/progress","params":{"progressToken":"p1","progress":20,"total":100},"jsonrpc":"2.0"}
   ← {"method":"notifications/progress","params":{"progressToken":"p1","progress":80,"total":100},"jsonrpc":"2.0"}
   ← {"result":{"content":[{"type":"text","text":"8"}]},"id":3,"jsonrpc":"2.0"}
   ── 4. szerver → kliens kérés (roots/list) a list_roots közben; a kliens kézzel válaszol a stdin-en
   → {"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_roots","arguments":{}}}
   ← {"method":"roots/list","params":{},"id":1,"jsonrpc":"2.0"}
   → {"jsonrpc":"2.0","id":1,"result":{"roots":[{"uri":"file:///<temp>/","name":"Temp"}]}}
   ← {"result":{"content":[{"type":"text","text":"[\u0022<temp>\\\\\u0022]"}]},"id":4,"jsonrpc":"2.0"}
   ── 5. nem JSON sor a stdin-en
   → ez nem JSON
   ──    nincs válasz 3 mp alatt (a JSON-RPC 2.0 erre -32700 Parse error választ írna elő)
   → {"jsonrpc":"2.0","id":5,"method":"ping"}
   ← {"result":{},"id":5,"jsonrpc":"2.0"}
   ── stdin lezárva → a szerver kilépett (kód: 0)
   ── a szerver stderr-je: 0 sor

===== B) kézfogás nélkül azonnal tools/call (protokollverzió nélkül)
   → {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3}}}
   ← {"result":{"content":[{"type":"text","text":"8"}]},"id":1,"jsonrpc":"2.0"}

===== C) 2026-07-28: kézfogás nélkül, a környezet minden kérés _meta-jában
   → {"jsonrpc":"2.0","id":1,"method":"server/discover","params":{}}
   ← {"error":{"code":-32602,"message":"The 'server/discover' request requires per-request metadata declaring a supported protocol version."},…}
   → … "_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28"} …
   ← {"error":{"code":-32602,"message":"Requests using protocol version '2026-07-28' must include '_meta/io.modelcontextprotocol/clientCapabilities'."},…}
   → … "_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{}} …
   ← {"result":{"supportedVersions":["2026-07-28"],"capabilities":{"prompts":{"listChanged":true},"resources":{"listChanged":true},"tools":{"listChanged":true}},"ttlMs":0,"cacheScope":"private","resultType":"complete",…}
   → {"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"add","arguments":{"a":5,"b":3},"_meta":{…protocolVersion, clientInfo, clientCapabilities…}}}
   ← {"result":{"content":[{"type":"text","text":"8"}],"resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{…}}},"id":2,"jsonrpc":"2.0"}
```

**A terminálos próba** (kurzus: „illeszd a JSON-t a terminálba”), csővezetékkel:

```text
--- cmd: a sorok, majd 4 mp várakozás a pipe lezárása előtt
{"result":{"protocolVersion":"2025-11-25",…,"serverInfo":{"name":"DocumentMCP","version":"0.1.0"}},"id":1,"jsonrpc":"2.0"}
{"result":{"content":[{"type":"text","text":"8"}]},"id":2,"jsonrpc":"2.0"}
--- cmd: ugyanez várakozás nélkül
(semmi)
--- PowerShell 5.1: a sorok | dotnet run …  (Start-Sleep-pel a végén is)
(semmi)
```

## Az eredmény értelmezése

- **A négy irány stdio-n valóban két csatornán megy:** a kliens kérése és a szerver kérésére adott kliensválasz is a stdin-en, a szerver válasza és a szerver saját kérése is a stdout-on. A szerver `roots/list` kérésére egy kézzel beírt sorral válaszoltunk, és a szerver ebből fejezte be a `list_roots`-ot. Nincs semmi varázslat: a JSON-RPC azonosító köti össze a kérést és a választ.
- **A kézfogás a C# szerveren nem kötelező.** A kurzus szerint minden kapcsolat a kézfogással kezdődik, és csak utána jöhet más kérés. A C# SDK 2.4.0 szervere viszont a kézfogás nélküli, verzió nélküli `tools/call`-ra is válaszolt (B). Egy tesztelőnek ez kényelmes, de egy kliensnek nem szabad rá építenie: más szerver elutasíthatja.
- **Az új protokollon a szerver pontosan megmondja, mi hiányzik.** A `server/discover` először a protokollverziót, aztán a kliens képességeit kérte, és csak a harmadik próbálkozásra válaszolt. A válaszban `supportedVersions: ["2026-07-28"]` szerepel, pedig a szerver a régi kézfogással a 2025-11-25-öt is beszéli. A képességek között a `logging` már nincs ott, az `initialize` eredményében még ott volt: ez is az elavulást mutatja.
- **A nem JSON sorra a szerver nem válaszol semmit.** A JSON-RPC 2.0 erre `-32700 Parse error` választ ír elő; az SDK csendben eldobja a sort, de a kapcsolat él tovább (a `ping` működött). Kézi teszteléskor ez megtévesztő: egy elgépelt sornál semmi nem jelzi a hibát.
- **A stdin lezárása = a kliens kilépett.** A szerver erre mindhárom esetben 0-s kóddal kilépett. Ennek viszont ára van: **a még fel nem dolgozott kérésekre már nem válaszol.** A terminálos próbában a csővezeték a sorok után azonnal lezárta a bemenetet, és a szerver még az `initialize`-ra sem válaszolt. Ha a bemenet néhány másodpercig nyitva maradt, minden válasz megjött. Interaktív illesztésnél ez nem gond, mert a terminál nyitva tartja a stdin-t.
- **PowerShell 5.1-ben a csővezeték erre nem jó:** a natív programnak a teljes bemenetet egyszerre adja át, és azonnal lezárja, ezért a `Start-Sleep` sem segít. `cmd`-ből a várakozásos változat működik.
- **A szerver stderr-je üres volt:** a szerver alapszinten nem naplóz, és ha naplózna, a stderr-re írna, mert a stdout a protokoll csatornája (CLAUDE.md). Ha bármi más kerülne a stdout-ra, a kliens azt is protokollüzenetnek próbálná olvasni.

## Amit magammal viszek

- **A stdio a legegyszerűbb transzport:** két csatorna, mindkét fél bármikor írhat, a JSON-RPC azonosítók rendelik össze a kérést és a választ. Ezért teljes értékű kétirányú MCP, de csak egy gépen belül.
- **A stdout szent:** a stdio-szerver semmi mást nem írhat oda, csak protokollüzenetet. Minden napló a stderr-re megy.
- **A stdin lezárása leállítja a szervert,** és a folyamatban lévő kérések válasz nélkül maradnak. Egy kliensnek ezért a kilépés előtt meg kell várnia a függő válaszokat.
- **Kézi teszteléshez:** egy stdio-szervert terminálból, SDK nélkül is ki lehet próbálni, de a bemenetnek nyitva kell maradnia, és az elgépelt sorra nem jön hibaüzenet.
- **Interjúra:** az új protokollon nincs kézfogás és nincs munkamenet: a protokollverzió és a kliens képességei minden kérésben utaznak, a szerver pedig hibaüzenetben mondja meg, mi hiányzik. Ettől lesz a szerver állapotmentes, és ettől skálázható HTTP-n (a következő leckék témája).

## Buktatók

- **Nyers stringben `}}`:** a `$$"""…"""` interpolált nyers stringben a JSON végén álló `}}` az interpoláció lezárásának számít (CS9007); `$$$` és `{{{…}}}` kell.
- **A tesztszkript egy időtúllépésnél abbahagyta a forgatókönyvet:** a nem JSON sor utáni `ping` csak akkor futott le, amikor az időtúllépést külön elkaptam.

## Kipróbálás kézzel

Interaktívan: `dotnet run --project DocumentMcpServer`, majd a sorok egyenként beillesztve (a terminál nyitva tartja a stdin-t; ezt a módot a szkript szimulálja, kézzel nem próbáltam). Csővezetékkel, `cmd`-ből, egy sorokat tartalmazó `mcp-lines.txt` fájllal (ezt kipróbáltam):

```text
cmd /c "(type mcp-lines.txt & ping -n 5 127.0.0.1 >nul) | dotnet run --no-build --project DocumentMcpServer"
```

## Következő lépés

[9. lecke: The StreamableHTTP transport](https://academy.claude.com/courses/model-context-protocol-advanced-topics/the-streamablehttp-transport)
