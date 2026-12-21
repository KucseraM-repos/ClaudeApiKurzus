# 07 – JSON message types

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/json-message-types
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc). Ezzel indul a „Transports and communication” blokk.
- **Ellenőrző szkript:** [`code/07-messagescheck.cs`](code/07-messagescheck.cs) (`dotnet run 07-messagescheck.cs -- <DocumentMcpServer.csproj>`): lehallgatja a kliens és a szerver közötti valódi JSON-RPC forgalmat, mindkét protokollon, Claude nélkül. Kimenete: [`code/07-messagescheck-output.txt`](code/07-messagescheck-output.txt).
- **Alkalmazáskód:** nem változott.
- **Állapot:** ✅ 2026-12-21

## Miről szól

**Az MCP-ben minden kommunikáció JSON-üzenet.** Minden üzenettípusnak saját célja van: eszközhívás, erőforrások listázása, értesítés egy eseményről. Példa: amikor Claude egy eszközt akar hívni, a kliens „Call Tool Request”-et küld, a szerver lefuttatja az eszközt, és „Call Tool Result”-tal válaszol.

**A specifikáció** a GitHubon, külön repóban van (`modelcontextprotocol/modelcontextprotocol`), függetlenül a Python- vagy TypeScript-SDK-tól, és ez a mérvadó forrás. Az üzenettípusokat TypeScriptben írták le, de nem azért, mert TypeScript-kódként futnak: a TypeScript egyszerűen jól leírja az adatszerkezeteket.

**Két fő kategória:**

- **Kérés–eredmény párok:** mindig párban járnak, a kérésre eredmény jön. Például Call Tool, List Prompts, Read Resource, Initialize.
- **Értesítések:** egyirányúak, nem kell rájuk válaszolni. Például Progress, Logging Message, Tool List Changed, Resource Updated.

**Ki küldi:** a specifikáció az üzeneteket a küldő szerint is rendezi. Kliensüzenetek: a kliens kérései a szerver felé (pl. eszközhívás) és a kliens értesítései. Szerverüzenetek: a szerver kérései a kliens felé és a szerver értesítései.

**Miért fontos:** az MCP kétirányú protokoll, a szerver is kezdeményezhet. Ez a transzport kiválasztásakor számít, mert egyes transzportok (pl. a streamable HTTP) korlátozzák, milyen üzenet merre mehet.

**A kurzus figyelmeztetése:** a lecke a 2026-07-28-as revízió előtti állapotot írja le. Abban a revízióban **a szerver már nem indít saját kérést.**

## Python → C#

A leckében nincs kód. A kísérlet: a valódi forgalom lehallgatása, hogy a lecke fogalmai (kérés, eredmény, értesítés, irány) a vezetéken is látszódjanak, és kiderüljön, mit jelent a gyakorlatban, hogy a szerver nem indít saját kérést.

**Hogyan hallgatom le:** a stdio transzportban soronként egy JSON-üzenet megy a szerver stdin-jén és stdout-ján. A szkript maga indítja a szervert (`Process`), és a stdin- és stdout-streamjét egy átlátszó `TapStream`-be csomagolja. Ez minden átmenő sort kiment, mielőtt továbbadja. A becsomagolt streameket az SDK `StreamClientTransport`-ja kapja (a `StdioClientTransport` helyett, amely maga indítaná a folyamatot, és nem engedne hozzáférni a streamekhez).

**A forgatókönyv** mindkét protokollon azonos: kapcsolódás → naplószint kérése → `add(5, 3)` haladásjelzéssel (a kurzus képének példája) → `list_roots` (a szerver kéri a gyökereket) → `summarize` (a szerver sampling-kérése, kamu válasszal). Minden üzenetnél kiírja az irányt (→ kliens a szervernek, ← szerver a kliensnek) és a fajtát. A fajtát a JSON-RPC szerkezetéből olvassa ki: `method` + `id` = kérés, `method` `id` nélkül = értesítés, `id` + `result`/`error` = eredmény vagy hiba.

## Kimenet

```text
===== Kért protokollverzió: 2025-11-25
     1. → kérés                        id=1    initialize
     2. ← eredmény                     id=1    (válasz a #1 kérésre)
     3. → értesítés                            notifications/initialized
     4. → kérés                        id=2    logging/setLevel
     5. ← eredmény                     id=2    (válasz a #2 kérésre)
   ── add(5, 3) haladásjelzéssel
     6. → kérés                        id=3    tools/call add
     7. ← értesítés                            notifications/message
     8. ← értesítés                            notifications/progress
     9. ← értesítés                            notifications/message
    10. ← értesítés                            notifications/progress
    11. ← eredmény                     id=3    (válasz a #3 kérésre)
   ── list_roots
    12. → kérés                        id=4    tools/call list_roots
    13. ← kérés                        id=1    roots/list
    14. → eredmény                     id=1    (válasz a #1 kérésre)
    15. ← eredmény                     id=4    (válasz a #4 kérésre)
   ── summarize (sampling)
    16. → kérés                        id=5    tools/call summarize
    17. ← kérés                        id=2    sampling/createMessage
    18. → eredmény                     id=2    (válasz a #2 kérésre)
    19. ← eredmény                     id=5    (válasz a #5 kérésre)

===== Kért protokollverzió: alapértelmezett (a legújabb)
     1. → kérés                        id=1    server/discover
     2. ← eredmény                     id=1    (válasz a #1 kérésre)
     3. → kérés                        id=2    logging/setLevel
     4. ← hiba                         id=2    (válasz a #2 kérésre)
   ── add(5, 3) haladásjelzéssel
     5. → kérés                        id=3    tools/call add
     6. ← értesítés                            notifications/progress
     7. ← értesítés                            notifications/progress
     8. ← eredmény                     id=3    (válasz a #3 kérésre)
   ── list_roots
     9. → kérés                        id=4    tools/call list_roots
    10. ← eredmény: input kell (MRTR)  id=4    (válasz a #4 kérésre) kért input: roots/list
    11. → kérés                        id=5    tools/call list_roots
    12. ← eredmény                     id=5    (válasz a #5 kérésre)
   ── summarize (sampling)
    13. → kérés                        id=6    tools/call summarize
    14. ← eredmény: input kell (MRTR)  id=6    (válasz a #6 kérésre) kért input: sampling/createMessage
    15. → kérés                        id=7    tools/call summarize
    16. ← eredmény                     id=7    (válasz a #7 kérésre)
```

**Az `add` a vezetéken, régi protokoll** (a kurzus képének párja):

```json
{ "method": "tools/call",
  "params": { "name": "add", "arguments": { "a": 5, "b": 3 },
              "_meta": { "progressToken": "42cb70f3402640c09258b13541529b33" } },
  "id": 3, "jsonrpc": "2.0" }

{ "result": { "content": [ { "type": "text", "text": "8" } ] },
  "id": 3, "jsonrpc": "2.0" }
```

**Ugyanez az új protokollon:** a kérés `_meta`-jában minden alkalommal ott a protokollverzió, a kliens neve és képességei (`io.modelcontextprotocol/protocolVersion`, `…/clientInfo`, `…/clientCapabilities`), az eredményben pedig `"resultType": "complete"` és a szerver adatai (`…/serverInfo`).

**A szerver „kérése” az új protokollon** (a `_meta` nélkül):

```json
{ "result": { "inputRequests": { "input_1": { "method": "roots/list", "params": {} } },
              "requestState": "ef2ee0aaecdc41beb0b37170e21316f4",
              "resultType": "input_required" },
  "id": 4, "jsonrpc": "2.0" }

{ "method": "tools/call",
  "params": { "name": "list_roots", "arguments": {},
              "inputResponses": { "input_1": { "roots": [ { "uri": "file:///<temp>/", "name": "Temp" } ] } },
              "requestState": "ef2ee0aaecdc41beb0b37170e21316f4" },
  "id": 5, "jsonrpc": "2.0" }
```

## Az eredmény értelmezése

- **A régi protokollon pontosan a lecke képe látszik.** Kérés–eredmény párok (`initialize`, `logging/setLevel`, `tools/call`), egyirányú értesítések (`notifications/initialized` a klienstől, `notifications/message` és `notifications/progress` a szervertől), és **a szerver saját kérései** (`roots/list`, `sampling/createMessage`), amelyekre a kliens válaszol. Az összesítés: a kliens 5 kérést, 2 eredményt és 1 értesítést küldött, a szerver 2 kérést, 5 eredményt és 4 értesítést.
- **Az azonosítók irányonként külön számozódnak:** a kliens kérései az `id=1…5`, a szerveréi az `id=1…2`. A szerver `roots/list` kérésének `id=1`-e nem ütközik a kliens `initialize`-ának `id=1`-ével, mert a válasz iránya dönti el, melyikhez tartozik.
- **A szerver saját kérése egy folyamatban lévő kérés *belsejében* jön:** a 13–14. üzenet a 12. `tools/call` és a 15. eredmény között. A szervernek a kérés közben kell tudnia üzenni a kliensnek. Stdio-n ez magától értetődik (két független csatorna), HTTP-n viszont nem, ezért fontos ez a következő leckékben.
- **Az új protokollon a szerver nem indít saját kérést.** Nincs `initialize` (helyette `server/discover`), nincs `notifications/initialized`, és nincs ← kérés: minden kérés a klienstől jön (7 kérés, 0 a szervertől). Ha a szervernek gyökér vagy sampling kell, a `tools/call` eredményében jelzi: `"resultType": "input_required"`, a kért inputokkal (`inputRequests`) és egy állapotazonosítóval (`requestState`). A kliens ezután **ugyanazt a `tools/call`-t új azonosítóval újraküldi**, a válaszokkal (`inputResponses`) és ugyanazzal a `requestState`-tel. Ez az MRTR (*multi round-trip request*). A 6. leckében ezt az SDK típusaiból csak következtettem; itt a forgalomban is látszik.
- **Kapcsolat helyett minden kérés hordozza a környezetét.** Az új protokollon a protokollverzió, a kliens adatai és képességei minden kérés `_meta`-jában ott vannak, mert nincs munkamenet, amely megjegyezné őket. Ezért lehet a szerver állapotmentes.
- **Az értesítések az új protokollon is megvannak** (`notifications/progress`), de napló nincs, mert a `logging/setLevel` hibát ad (3. lecke). Ez itt a vezetéken is látszik: ← hiba az `id=2`-re.
- **A C# SDK elhagyja az alapértelmezett mezőket:** a kurzus képén az eredményben `"isError": false` is van, itt nincs, mert az SDK a `false`-t nem írja ki. A specifikáció szerint ez ugyanazt jelenti.

**Amit nem ellenőriztem:** hogy az MRTR újraküldésekor a szerver az eszközt elölről futtatja-e, vagy a felfüggesztett hívást folytatja. Ez a `requestState`-ből nem derül ki, és számít, ha az eszköz az input kérése előtt mellékhatással járó dolgot csinál.

## Amit magammal viszek

- **JSON-RPC 2.0 három üzenetfajtája:** kérés (`method` + `id`), eredmény vagy hiba (`id` + `result`/`error`), értesítés (`method`, `id` nélkül, nem jár rá válasz). Bármelyik üzenetről a szerkezete alapján megmondható, mi az.
- **A régi MCP kétirányú:** a szerver is küldhet kérést, akár egy folyamatban lévő kérés közben. Ez a transzportválasztás egyik fő szempontja.
- **Az új MCP egyirányú kérésekkel működik:** a szerver csak válaszolhat, a „kérését” az eredményében jelzi, a kliens pedig újrapróbál. Ettől lesz a protokoll állapotmentes és HTTP-barát.
- **Hibakereséshez a forgalom lehallgatása a legjobb eszköz:** egy átlátszó stream-csomagoló a stdio-ban percek alatt megírható, és megmutatja, mi megy valójában a vezetéken, nem azt, amit a dokumentáció állít.
- **Interjúra:** a sampling és a roots esete jó példa arra, hogyan alakít át egy protokoll szerver által kezdeményezett hívást kliens által vezérelt, újrapróbálható kérés–válasz párrá: az állapot a kérésben utazik (`requestState`), nem a kapcsolatban.

## Buktatók

- **`Span<T>` nem élheti túl az `await`-et** (CS4007): a `ReadAsync` felülírásában a `Span`-t csak az `await` után szabad létrehozni a `Memory`-ból.
- **A `StdioClientTransport` nem ad hozzáférést a streamekhez,** ezért a szerver folyamatát kézzel kell indítani, és `StreamClientTransport`-ot használni. A szerver stderr-jét közben olvasni kell, különben a puffer megtelhet, és a szerver megáll.

## Következő lépés

[8. lecke: The STDIO transport](https://academy.claude.com/courses/model-context-protocol-advanced-topics/the-stdio-transport)
