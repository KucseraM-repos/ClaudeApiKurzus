# 10 – StreamableHTTP in depth

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/streamablehttp-in-depth
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc).
- **Ellenőrző szkript:** [`code/10-rawhttpcheck.cs`](code/10-rawhttpcheck.cs) (`dotnet run 10-rawhttpcheck.cs -- <DocumentMcpServer.csproj>`). A 9. leckében elkészült HTTP-módú szerverrel **nyers HTTP-kérésekkel** beszélget, MCP SDK nélkül, és minden üzenetnél kiírja, melyik HTTP-folyamon jött. Kimenete: [`code/10-rawhttpcheck-output.txt`](code/10-rawhttpcheck-output.txt).
- **Alkalmazáskód:** nem változott.
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A streamable HTTP az MCP válasza egy alapproblémára:** egyes funkciók (sampling, értesítések, napló) a szerver által indított üzenetekre épülnek, a HTTP viszont a kliens kéréseire van kitalálva. A megoldás a **Server-Sent Events (SSE)**: hosszan nyitva tartott HTTP-válasz, amelyen a szerver bármikor küldhet üzenetet.

**A kapcsolat felépítése:**

1. A kliens Initialize Requestet küld.
2. A szerver Initialize Resulttal válaszol, és egy **`mcp-session-id`** fejlécet tesz bele.
3. A kliens az Initialized Notificationt már a munkamenet-azonosítóval küldi.

A munkamenet-azonosító egyedileg azonosítja a klienst, és **minden további kérésben szerepelnie kell.**

**Az SSE-megkerülés:** a kézfogás után a kliens egy **GET** kéréssel SSE-kapcsolatot nyit. Ez egy hosszú életű HTTP-válasz, amelyen a szerver bármikor üzenhet: kérést, értesítést, bármit.

**Eszközhíváskor két SSE-kapcsolat van:**

- **a fő SSE-kapcsolat** (a GET-é): a szerver saját kéréseié, a végtelenségig nyitva marad;
- **az eszközhívás saját SSE-kapcsolata** (a POST válasza): minden eszközhívásnál új, és az eszköz eredményével lezárul.

**Az üzenetek útja a kurzus szerint:** a haladásértesítések a fő SSE-kapcsolaton, a naplóüzenetek és az eszköz eredménye az eszközhívás kapcsolatán jönnek.

**A két beállítás** (`stateless_http`, `json_response`) `True` értéke ezt a megkerülést rontja el. Néha szükség lehet rájuk, de ilyenkor a szerver felől induló kommunikációra épülő funkciók korlátozottak.

**Összegzés:** a streamable HTTP azért bonyolultabb a többi transzportnál, mert meg kell kerülnie a HTTP korlátait. A hibakereséshez és az optimalizáláshoz érteni kell a kétkapcsolatos modellt. A kézfogás után minden kéréshez kell a munkamenet-azonosító.

**A kurzus figyelmeztetése:** a 2026-07-28-as revízió megszüntette a kézfogást és a munkamenet-azonosítót.

## Python → C#

A leckében nincs kód. A kísérlet a lecke mechanizmusát a vezetéken mutatja meg, **SDK nélkül**: `HttpClient`-tel küldött POST, GET és DELETE kérések, az SSE-folyamok kézi feldolgozása (`data:` sorok, üres sor = esemény vége), és minden üzenetnél egy időbélyeg és a folyam neve.

- **A) `Stateful` szerver, 2025-11-25:** kézfogás → GET-folyam megnyitása (a háttérben olvasva) → naplószint → `add` haladásjelzéssel → `list_roots`, ahol a szerver `roots/list` kérésére egy külön POST-tal válaszolunk → kérés munkamenet-azonosító nélkül és ismeretlen azonosítóval → DELETE, majd kérés a törölt azonosítóval.
- **B) `Stateless` szerver, 2025-11-25:** kézfogás, GET, `add`.
- **C) `Stateless` szerver, 2026-07-28:** egyetlen önálló `tools/call`, a hiányzó fejléceket a szerver hibaüzenetei alapján lépésenként pótolva.

Minden POST `Accept: application/json, text/event-stream` és `mcp-protocol-version` fejléccel megy, a kézfogás után `mcp-session-id`-vel is.

## Kimenet

(rövidítve; a 8. lépés és a C) rész egy későbbi futásból való, ezért az időbélyegek ott nem folytatólagosak; a teljes, egyetlen futás a kimeneti fájlban)

```text
===== A) Stateful szerver, 2025-11-25
     219 ms  POST initialize                ← HTTP 200 OK, text/event-stream, mcp-session-id: 1W7jegZX_oxp…
     239 ms  POST initialize-folyam         ← {"result":{"protocolVersion":"2025-11-25","capabilities":{"logging":{},…
     244 ms  POST initialized               ← HTTP 202 Accepted, törzs nélkül, mcp-session-id: 1W7jegZX_oxp…
     247 ms  GET                            ← HTTP 200 OK, text/event-stream, mcp-session-id: 1W7jegZX_oxp…
   ── 5. tools/call add (progressToken-nel): hol jön a haladás, a napló és az eredmény?
     253 ms  POST add                       ← HTTP 200 OK, text/event-stream, mcp-session-id: 1W7jegZX_oxp…
     279 ms  POST add-folyam                ← {"method":"notifications/message",…"data":"Preparing to add..."}
     282 ms  POST add-folyam                ← {"method":"notifications/progress","params":{"progressToken":"p1","progress":20,"total":100}}
    2285 ms  POST add-folyam                ← {"method":"notifications/message",…"data":"OK, adding..."}
    2285 ms  POST add-folyam                ← {"method":"notifications/progress","params":{"progressToken":"p1","progress":80,"total":100}}
    2310 ms  POST add-folyam                ← {"result":{"content":[{"type":"text","text":"8"}]},"id":3,"jsonrpc":"2.0"}
    2310 ms  POST add-folyam                ■ a folyam lezárult
   ── 6. tools/call list_roots: a szerver roots/list kérésére külön POST-tal válaszolunk
    2631 ms  POST list_roots-folyam         ← {"method":"roots/list","params":{},"id":1,"jsonrpc":"2.0"}
    2633 ms  POST                           → {"jsonrpc":"2.0","id":1,"result":{"roots":[{"uri":"file:///<temp>/","name":"Temp"}]}}
    2634 ms  POST roots-válasz              ← HTTP 202 Accepted, törzs nélkül
    2643 ms  POST list_roots-folyam         ← {"result":{"content":[{"type":"text","text":"[\"<temp>\\\\\"]"}]},"id":4,…}
   ── 7. kérés munkamenet-azonosító nélkül, illetve ismeretlennel
    2650 ms  POST azonosító nélkül          ← HTTP 400 BadRequest: "A new session can only be created by an initialize request. Include a valid Mcp-Session-Id header…"
    2652 ms  POST ismeretlen azonosítóval   ← HTTP 404 NotFound: {"error":{"code":-32001,"message":"Session not found"}}
   ── 8. DELETE
    2644 ms  GET-folyam                     ■ a folyam lezárult
    2646 ms  DELETE                         ← HTTP 200 OK, törzs nélkül
    2646 ms  POST a törölt munkamenettel    ← HTTP 404 NotFound: {"error":{"code":-32001,"message":"Session not found"}}

===== B) Stateless szerver, 2025-11-25
     195 ms  POST initialize                ← HTTP 200 OK, text/event-stream            (nincs mcp-session-id)
     228 ms  GET                            ← HTTP 405 MethodNotAllowed
     253 ms  POST add-folyam                ← {"method":"notifications/progress",…"progress":20,…}
    2258 ms  POST add-folyam                ← {"method":"notifications/progress",…"progress":80,…}
    2275 ms  POST add-folyam                ← {"result":{"content":[{"type":"text","text":"8"}]},…}

===== C) Stateless szerver, 2026-07-28: egyetlen önálló kérés (a hiányzó fejlécek lépésenként)
    2294 ms  POST add                       ← HTTP 400: {"error":{"code":-32020,"message":"Missing required Mcp-Method header."}}
   ── + Mcp-Method: tools/call
    2296 ms  POST add                       ← HTTP 400: {"error":{"code":-32020,"message":"Missing required Mcp-Name header."}}
   ── + Mcp-Name: add
    2299 ms  POST add                       ← HTTP 200 OK, text/event-stream
    2299 ms  POST add-folyam                ← {"method":"notifications/progress",…"progress":20,…}
    4304 ms  POST add-folyam                ← {"method":"notifications/progress",…"progress":80,…}
    4304 ms  POST add-folyam                ← {"result":{"content":[{"type":"text","text":"8"}],"resultType":"complete",…}
```

## Az eredmény értelmezése

- **A munkamenet mechanizmusa pontosan a lecke szerint működik.** Az `mcp-session-id`-t az `initialize` válaszának fejléce adja, és utána minden kérés és válasz hordozza. Az `initialized` értesítésre `202 Accepted` jön törzs nélkül, mert értesítésre nincs válasz. Azonosító nélkül `400` (új munkamenetet csak `initialize` nyithat), ismeretlen vagy törölt azonosítóval `404 Session not found`. A `DELETE` lezárja a munkamenetet, és vele a GET-folyamot is.
- **Minden válasz SSE-folyam, még a `ping` és a `setLevel` is:** a szerver `text/event-stream`-mel válaszol, egy eseménnyel, aztán lezárja. Ezt a Python `json_response=True` cserélné sima `application/json`-ra, és akkor nem férne el a folyamban egyetlen értesítés sem a válasz előtt.
- **A C# SDK másképp osztja el az üzeneteket, mint ahogy a kurzus leírja.** A kurzus szerint a haladás a fő (GET) folyamon jön. Itt **minden, ami egy kéréshez tartozik, annak a kérésnek a POST-folyamán jött:** a napló, a haladás, sőt a szerver `roots/list` kérése is. A GET-folyamon ebben a forgatókönyvben egyetlen üzenet sem érkezett, csak a DELETE-kor lezárult. A GET-folyam az olyan üzeneteké, amelyek nem tartoznak egyetlen kéréshez sem (pl. egy „megváltozott az eszközlista” értesítés), ilyet viszont ez a szerver nem küld. Hogy a kurzus leírása a Python SDK viselkedése, vagy a videó egyszerűsítése, nem ellenőriztem.
- **A szerver kérésére adott válasz külön POST:** a `roots/list` kérés a `list_roots` POST-folyamán jött, a választ egy új POST vitte vissza (`202 Accepted`), és az eredeti folyam ezután hozta az eszköz eredményét. Ehhez kell a munkamenet: a szervernek tudnia kell, melyik függő kéréshez tartozik a válasz, ezért a két POST-nak ugyanahhoz a szerverpéldányhoz kell érkeznie.
- **Állapotmentesen nincs GET-folyam** (`405 Method Not Allowed`) és nincs munkamenet-azonosító. A haladás viszont a POST-folyamon továbbra is megjön. Ezért működött a 9. leckében a haladás minden módban.
- **Az új protokoll HTTP-n két új fejlécet követel meg:** `Mcp-Method` (pl. `tools/call`) és `Mcp-Name` (pl. `add`). Így egy terheléselosztó vagy átjáró a JSON-törzs feldolgozása nélkül is tudja, milyen kérés jön, és melyik eszközt hívja. Az állapot (protokollverzió, kliens, képességek) a törzs `_meta`-jában utazik, munkamenet nélkül.

## Amit magammal viszek

- **A streamable HTTP két ötlete:** a POST válasza lehet SSE-folyam, amelyen a szerver a válasz előtt értesítéseket és saját kéréseket is küldhet; és egy külön GET-folyam az olyan üzeneteknek, amelyek nem tartoznak egyetlen kéréshez sem.
- **A munkamenet-azonosító a ragasztó:** nélküle a szerver nem tudja összekötni a saját kérésére érkező választ (egy másik POST-ban) a függő eszközhívással. Ezért kell munkamenetes telepítésnél „ragadós” terheléselosztás.
- **Az új protokoll a munkamenetet a kérésbe költözteti** (`_meta`, `Mcp-Method`, `Mcp-Name`), és a szerver kéréseit MRTR-rel váltja ki, így bármelyik szerverpéldány kiszolgálhat bármit.
- **A kurzus leírása és egy konkrét SDK viselkedése eltérhet:** melyik üzenet melyik folyamon megy, az implementációs döntés. Hibakereséshez a forgalmat kell megnézni, nem a diagramot.
- **Interjúra:** „Hogyan küld a szerver üzenetet a kliensnek HTTP-n?” Úgy, hogy a kérés válaszát nyitva tartja (SSE), és abba írja a kérés közbeni üzeneteket. A kéréshez nem kötött üzenetekre a kliens egy külön, hosszan nyitva tartott GET-et nyit. A kliens válasza a szerver kérésére egy új POST, amelyet a munkamenet-azonosító köt össze az eredetivel.

## Buktatók

- **A háttérben olvasott GET-folyam vége** eleinte nem látszott, mert csak a kérésekhez tartozó folyamoknál írtam ki a lezárást. A lezárás kiírása most a közös SSE-olvasóban van.
- **Az SSE-esemény** több `data:` sorból is állhat, és az üres sor zárja le. A JSON-t csak az üres sornál szabad feldolgozni.

## Következő lépés

[11. lecke: State and the StreamableHTTP transport](https://academy.claude.com/courses/model-context-protocol-advanced-topics/state-and-the-streamablehttp-transport)
