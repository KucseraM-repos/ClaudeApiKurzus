# 06 – Roots walkthrough

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/roots-walkthrough
- **Típus:** interaktív bemutató (kb. 15 perc). Hét lépésben végigvezet egy videókonvertáló mintaprojekten (`main.py`, `mcp_client.py`, `mcp_server.py`, `core/utils.py`, `core/video_converter.py`), lépésenként kiemelt kóddal.
- **A kód:**
  - szerver: [`DocumentMcpServer/RootsTools.cs`](../../../DocumentMcpServer/RootsTools.cs) (új: `list_roots`, `read_dir`, `file_info`) és [`DocumentMcpServer/RootGuard.cs`](../../../DocumentMcpServer/RootGuard.cs) (bővítve: hálózati útvonalak tiltása);
  - kliens: [`DocumentMcpClient/McpDocumentClient.cs`](../../../DocumentMcpClient/McpDocumentClient.cs) (új `Roots` tulajdonság, roots-kezelő) és [`DocumentMcpClient/Program.cs`](../../../DocumentMcpClient/Program.cs) (új `--root <mappa>` kapcsoló).
- **Pillanatképek:** [`code/06-RootsTools.cs`](code/06-RootsTools.cs), [`code/06-RootGuard.cs`](code/06-RootGuard.cs), [`code/06-McpDocumentClient.cs`](code/06-McpDocumentClient.cs), [`code/06-Program.cs`](code/06-Program.cs)
- **Ellenőrző szkript:** [`code/06-rootscheck.cs`](code/06-rootscheck.cs) (`dotnet run 06-rootscheck.cs -- <DocumentMcpServer.csproj>`): a három eszköz Claude nélkül, mindkét protokollon. Kimenete: [`code/06-rootscheck-output.txt`](code/06-rootscheck-output.txt).
- **Kimenet Claude-dal:** [`code/06-cli-output.txt`](code/06-cli-output.txt)
- **Állapot:** ✅ 2026-12-21

## Miről szól

Az 5. lecke roots-fogalma egy mintaprojektben. Ugyanaz a videókonvertáló, amelyről az 5. lecke mesélt, hét lépésben:

1. **A gyökerek megadása.** Ideális esetben a felhasználó dönti el, mihez férhet hozzá a szerver. A `main.py` minden parancssori argumentumot engedélyezett útvonalnak vesz, és átadja az `MCPClient`-nek.
2. **Root objektumok.** A specifikáció szerint minden gyökér URI-ja `file://`-lal kezdődik. A `_create_roots` az útvonalakat feloldja (`Path.resolve()`), és `Root(uri=…, name=…)` objektumokká alakítja.
3. **A roots-callback.** A kliens nem küldi el magától a gyökereket: a szerver később kérheti őket. A callback (`_handle_list_roots`) ilyenkor fut, és `ListRootsResult`-ot ad vissza. A `ClientSession`-nek csak akkor adja át, ha vannak gyökerek.
4. **A gyökerek használata a szerveren**, két esetben: amikor egy eszköz fájlhoz vagy mappához nyúl, és amikor Claude-nak egy fájlnevet teljes útvonallá kell feloldania („olvasd el a todos.txt-t”). Ez utóbbihoz kell egy eszköz, amely kilistázza a gyökereket, vagy a gyökereket közvetlenül a promptba lehet tenni.
5. **A gyökerek lekérése:** `ctx.session.list_roots()`, amely üzenetet küld a kliensnek, és lefuttatja a callbackjét.
6. **A hozzáférés ellenőrzése.** Az SDK nem korlátozza, milyen fájlokat olvasnak az eszközök: ezt magunknak kell megírni egy `is_path_allowed` függvényben (5. lecke).
7. **Az ellenőrzés minden eszközben**, a tényleges fájlművelet előtt.

**A szerver eszközei:** `convert_video` (MP4 → más formátum ffmpeg-gel, előtte `is_path_allowed`), `list_roots` (a gyökerek helyi útvonalként) és `read_dir` (egy mappa bejegyzései, csak gyökéren belül).

**A `core/utils.py` két részlete, amely a lecke szövegében nincs benne:**

- `file_url_to_path`: a `file:///C:/...` alakból levágja a perjelet a meghajtóbetű elől, és hálózati gépnévnél (`file://server/share`) megtartja a `//server` részt;
- `is_local` és `local_roots`: a hálózati útvonalakat **a szövegük alapján** szűri ki, a fájlrendszer érintése előtt. A kód megjegyzése szerint Windows egy szerverútvonal puszta megkeresésekor is elküldi a felhasználó bejelentkezését.

## Python → C#

| Lépés | Python (kurzus) | Nálam (.NET) |
|---|---|---|
| 1. Gyökerek | `uv run main.py <gyökér1> [gyökér2] …` (minden argumentum gyökér) | `--root <mappa>`, többször is megadható; a pozicionális argumentumok nálam már további szerverprojektek (49. lecke). Nem létező mappára hiba, kilépési kód 1. |
| 2. Root objektumok | `Root(uri=FileUrl(p.as_uri()), name=p.name or "Root")` | `new Root { Uri = new Uri(full).AbsoluteUri, Name = … }`; a `Uri` kódolja a szóközt, a `#`-et és a `?`-et |
| 3. Callback | `list_roots_callback=self._handle_list_roots if self._roots else None` | `options.Handlers.RootsHandler = (_, _) => ValueTask.FromResult(rootsResult)`, csak ha van gyökér |
| 4–5. Lekérés | `await ctx.session.list_roots()` | `await server.RequestRootsAsync(new ListRootsRequestParams(), ct)` |
| 6. Ellenőrzés | `is_path_allowed` + `local_roots`, `local_path` | `RootGuard.IsPathAllowed` (5. lecke) + új `IsLocal`, `LocalRootPaths` |
| 7. Eszközök | `convert_video`, `list_roots`, `read_dir` | `file_info`, `list_roots`, `read_dir` |
| Hiba | `raise ValueError(...)` | `throw new McpException(...)`, mint eddig: az eszköz hibás eredményt ad |

**Miért `file_info` és nem `convert_video`:** ffmpeg nincs a gépen, és telepítést nem indítok külön engedély nélkül. A `file_info` (méret, utolsó módosítás) ugyanazt a mintát mutatja: útvonal → `IsPathAllowed` → fájlművelet, külső program nélkül.

## A kód lényege

**[`RootsTools.cs`](../../../DocumentMcpServer/RootsTools.cs):** a három eszköz és egy közös `GetRootUrisAsync`. Ez minden hívásnál újra lekéri a gyökereket a klienstől, mint a kurzus, mert a kliens menet közben megváltoztathatja őket. Két hibát fordít le eszközhibára:

- `InvalidOperationException`: a kliens nem jelezte a roots képességet → „The client did not provide any roots, so no files are accessible.”;
- `McpProtocolException`: a kliens kezelője hibát adott (a régi protokollon így jön vissza, 1. lecke).

A `read_dir` a mappákat perjellel a végén adja vissza (`Summer/`), hogy Claude lássa, hol keressen tovább. A kurzus csak a neveket adja.

**[`RootGuard.cs`](../../../DocumentMcpServer/RootGuard.cs), új rész: `IsLocal`.** A kurzus `is_local`-jának megfelelője. Hamis minden `\\` vagy `//` kezdetű útvonalra (UNC `\\server\share`, `\\?\UNC\…`, eszközútvonal `\\.\…`) és a meghajtó nélküli gyökeres alakra (`\foo`). Az `IsPathAllowed` ezzel kezd, mielőtt bármit megnézne a lemezen. A gyökereket és a linkek célját is így szűri.

**[`McpDocumentClient.cs`](../../../DocumentMcpClient/McpDocumentClient.cs):** új `Roots` init-tulajdonság. Ha nem üres, a kapcsolódáskor egyszer elkészül a `ListRootsResult`, és a `RootsHandler` ezt adja vissza. A roots képességet az SDK magától jelzi, ha van kezelő.

**[`Program.cs`](../../../DocumentMcpClient/Program.cs):** a `--root` kapcsolókat a program elején kiveszi az argumentumok közül, és csak a fő (DocumentMcpServer) kliensnek adja át, mint a kurzus a `doc_client`-nek. A nyitó sor kiírja a gyökereket, vagy figyelmeztet, ha nincsenek.

## Kimenet

**Az ellenőrző szkript** (Movies a gyökér, Documents nem; részlet, a két protokoll eredménye azonos):

```text
===== Kért protokollverzió: alapértelmezett (a legújabb)
--- 1) gyökerekkel (a kurzus kliense)
   egyeztetett protokoll: 2026-07-28
   list_roots() → isError=False: ["<tmp>\\Movies"]
   read_dir(<tmp>\Movies) → isError=False: ["Summer/","biking.mp4"]
   file_info(<tmp>\Movies\biking.mp4) → isError=False: <tmp>\Movies\biking.mp4: 16 bytes, last modified 2026-12-21 12:55
   read_dir(<tmp>\Documents) → isError=True: An error occurred invoking 'read_dir': Error: can only read directories within a root
   file_info(<tmp>\Movies\..\Documents\secret.txt) → isError=True: … Access to path is not allowed: <tmp>\Movies\..\Documents\secret.txt
   read_dir(\\example-server\share) → isError=True: … Error: can only read directories within a root
   [kliens] roots/list kérések száma: 6
--- 2) roots-kezelő nélkül
   list_roots() → isError=True: … The client did not provide any roots, so no files are accessible.
   [kliens] roots/list kérések száma: 0
--- 3) gyökérlista menet közben bővítve
   [kliens] a gyökérlista bővül: + Documents
   read_dir(<tmp>\Documents) → isError=False: ["secret.txt"]
   [kliens] roots/list kérések száma: 1

===== Kért protokollverzió: 2025-11-25
(ugyanez)
```

**Chat Claude-dal** (`--root <demo>\Movies`; a `biking.mp4` a `Movies\Summer`-ben van, a `Movies\Winter`-ben egy `skiing.mp4`):

```text
Gyökérmappák: <demo>\Movies.
> Mekkora a biking.mp4 fájl, és mikor módosult utoljára?
   [eszköz: list_roots → ["<demo>\\Movies"]]
   [eszköz: file_info → HIBA: … Access to path is not allowed: <demo>\Movies\biking.mp4]
   [eszköz: read_dir → ["Summer/","Winter/"]]
   [eszköz: read_dir → ["biking.mp4"]]
   [eszköz: read_dir → ["skiing.mp4"]]
   [eszköz: file_info → "<demo>\Movies\Summer\biking.mp4: 2048 bytes, last modified 2026-12-21 12:56"]

A biking.mp4 fájl mérete 2048 bájt, és utoljára 2026. december 21-én, 12:56-kor módosult. A fájl a `Movies\Summer` mappában található.

> Mi van a <demo>\Documents mappában?
   [eszköz: read_dir → HIBA: … Error: can only read directories within a root]

A `Documents` mappa tartalmát nem tudom kilistázni, mert a szerver csak a `<demo>\Movies` mappához fér hozzá. […]

Tokenek: 18068 input, 1107 output (benne 0 sampling-kérés)
```

(A kimenetben a helyi ideiglenes mappa útvonala `<demo>`, illetve `<tmp>`.)

## Az eredmény értelmezése

- **Pontosan a lecke folyamata zajlott le:** a felhasználó csak a fájlnevet mondta, Claude a `list_roots`-szal megnézte, hol kereshet, a `read_dir`-rel két szinten végigjárta a mappát, és a `file_info`-t már a teljes útvonallal hívta. Hat eszközkör, egyetlen kérdésre.
- **Claude először találgatott:** a `Movies\biking.mp4`-et próbálta, amely nem létezik. A hibaüzenet azt mondta, „Access to path is not allowed”, ami félrevezető: valójában a fájl nem létezik. Ez a kurzus mintájából jön, mert az `is_path_allowed` a nem létező útvonalra is hamisat ad. Claude ennek ellenére jó irányba ment tovább (mappalistázás). Egy éles szervernél a „nem létezik” és a „nem engedélyezett” üzenetet érdemes szétválasztani, de csak a gyökéren *belüli* útvonalaknál: a gyökéren kívüli fájlról még azt sem szabad elárulni, hogy létezik-e.
- **A gyökéren kívüli mappát a szerver elutasította,** Claude pedig érthetően elmagyarázta, miért, és mit lehetne tenni.
- **A roots mindkét protokollon ugyanúgy működik.** A régi protokollon a szerver külön `roots/list` kérést küld; az új protokollon az SDK típusai alapján (`InputRequest.ForRootsList`) a samplinghez hasonlóan a `tools/call`-on belüli oda-vissza út (MRTR) viszi. A 7. leckében a forgalom lehallgatása ezt megerősítette ([07](07-json-message-types.md)). A kliens kezelője mindkét esetben hívásonként egyszer futott (6 eszközhívás → 6 kérés).
- **Kezelő nélküli kliensnél** az SDK `InvalidOperationException`-t dob a szerveren (a kliens nem jelezte a képességet), ebből lesz az érthető eszközhiba. A szerver tehát nem fér hozzá semmihez, ha a kliens nem adott gyökeret: a biztonságos alapértelmezés.
- **A menet közben bővülő lista azonnal érvényes,** mert a szerver nem tárolja a gyökereket, hanem minden hívásnál újra kérdez. A specifikáció erre a `notifications/roots/list_changed` értesítést is ismeri, de a kurzus mintájának nincs szüksége rá.
- **A `\\example-server\share` útvonalat a szerver a lemez érintése nélkül utasította el.** A szkript ebből csak az elutasítást látja; azt, hogy hálózati kérés tényleg nem indult, a kód felépítése biztosítja (`IsLocal` az első lépés), nem mérés.

## Amit magammal viszek

- **A roots oda-vissza működik:** nem a kliens küldi el magától, hanem a szerver kéri, amikor szüksége van rá. Ezért kell a kliensnek kezelőt adnia, és ezért nem kell a szervernek tárolnia (mindig friss).
- **A gyökerek két célt szolgálnak:** Claude tájékozódását (`list_roots` + `read_dir`, vagy a promptba téve) és az eszközök védelmét (`IsPathAllowed` minden fájlművelet előtt). Az első kényelem, a második biztonság.
- **Hálózati útvonal Windowson: a szövege alapján, a megnyitás előtt kell elutasítani,** mert már a megkeresése elküldheti a bejelentkezési adatokat. Ugyanez igaz a gyökerekre és a linkek céljára is.
- **A hibaüzenet is információ:** a „nem létezik” és a „nem engedélyezett” szétválasztása segíti a modellt, de a gyökéren kívül nem szabad elárulni, mi létezik.
- **Interjúra:** a roots-szal egy MCP szerver úgy kap fájlhozzáférést, hogy a felhasználó dönti el a határokat, a szerver pedig betartja őket. Ez ugyanaz a path traversal elleni védelem, mint egy fájlfeltöltő API-ban.

## Buktatók

- **Nincs ffmpeg:** a kurzus `convert_video` eszköze helyett `file_info` készült; ffmpeg telepítése a tulajdonos engedélyét kérné.
- **A pozicionális argumentumok foglaltak:** a kurzus minden argumentumot gyökérnek vesz, nálunk ezek további szerverprojektek (49. lecke), ezért lett `--root` kapcsoló.
- **Escape-elt útvonalak a kimenetben:** a JSON-ban a `\` megduplázódik (eszközeredmény a JSON-on belül JSON-ként akár négyszer), ezért a helyi útvonal maszkolásához mindhárom alakot ki kellett cserélni.

## Következő lépés

[7. lecke: JSON message types](https://academy.claude.com/courses/model-context-protocol-advanced-topics/json-message-types)
