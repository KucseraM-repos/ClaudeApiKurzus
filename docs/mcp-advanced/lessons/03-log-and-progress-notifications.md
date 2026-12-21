# 03 – Log and progress notifications

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/log-and-progress-notifications
- **Típus:** videó + szöveg kóddal (kb. 7 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../../DocumentMcpServer) és [`DocumentMcpClient/`](../../../DocumentMcpClient)
- **A kód:** a szerver új eszköze: [`DocumentMcpServer/ResearchTools.cs`](../../../DocumentMcpServer/ResearchTools.cs); a kliens: [`McpDocumentClient.cs`](../../../DocumentMcpClient/McpDocumentClient.cs) (naplókezelő, naplószint, protokollverzió, haladás hívásonként), [`SyncProgress.cs`](../../../DocumentMcpClient/SyncProgress.cs), [`Program.cs`](../../../DocumentMcpClient/Program.cs) (kiírás, `--research` kapcsoló), valamint [`ToolManager.cs`](../../../DocumentMcpClient/ToolManager.cs) és [`CliChat.cs`](../../../DocumentMcpClient/CliChat.cs) (a haladásjelző továbbadása)
- **Pillanatképek:** [`code/03-ResearchTools.cs`](code/03-ResearchTools.cs), [`code/03-McpDocumentClient.cs`](code/03-McpDocumentClient.cs), [`code/03-Program.cs`](code/03-Program.cs)
- **Ellenőrző szkript:** [`code/03-notificationscheck.cs`](code/03-notificationscheck.cs), Claude nélkül, mindkét protokollon, naplószint nélkül és `debug` szinttel. Kimenete: [`code/03-notificationscheck-output.txt`](code/03-notificationscheck-output.txt).
- **Kimenet:** [`code/03-cli-output.txt`](code/03-cli-output.txt)
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A napló- és haladásértesítések egyszerűen megvalósíthatók, de sokat javítanak a felhasználói élményen.** Ha Claude egy hosszan futó eszközt hív (kutatás, adatfeldolgozás), a felhasználó a végéig semmit sem lát, és nem tudja, dolgozik-e még az eszköz, vagy elakadt. Az értesítésekkel valós időben látja, mi történik: haladásjelzőt, állapotüzeneteket, részletes naplót.

**A szerveren** a Python SDK eszközfüggvényei automatikusan kapnak egy `Context` argumentumot. A két fontos metódusa:

- `context.info(...)`: naplóüzenet a kliensnek;
- `context.report_progress(20, 100)`: haladás, az aktuális és a teljes értékkel.

A példa egy `research` eszköz: „About to do research...”, 20%, kutatás, „Writing report...”, 70%, jelentés.

**A kliensen** callback-függvények kezelik az értesítéseket. A szerver csak küldi őket, a kliens dönti el, hogyan mutatja meg:

- a **naplócallback** a munkamenet létrehozásakor adható meg (`ClientSession(..., logging_callback=...)`);
- a **haladáscallback** hívásonként (`call_tool(..., progress_callback=...)`).

**Megjelenítés alkalmazástípusonként:** parancssorban egyszerű kiírás; webalkalmazásban WebSocket, server-sent events vagy lekérdezés (polling); asztali alkalmazásban haladásjelző és állapotsor. Az értesítések kezelése opcionális: figyelmen kívül hagyhatók, szűrhetők, vagy bárhogyan megjeleníthetők.

**A kurzus figyelmeztetése:** a 2026-07-28-as specifikáció elavulttá tette a **naplózást**. A haladásértesítést nem.

## Python → C#

| Python (kurzus) | C# (`ModelContextProtocol` 2.4.0) |
|---|---|
| `context: Context` paraméter | `McpServer server` és `IProgress<ProgressNotificationValue> progress` paraméter; mindkettőt az SDK tölti ki, a sémában nem jelennek meg |
| `await context.info("...")` | `ILogger logger = server.AsClientLoggerProvider().CreateLogger("research")`, majd `logger.LogInformation("...")`. Egy szabványos `ILogger`: a bejegyzés `notifications/message` értesítésként megy, a szintet az SDK alakítja át (`Information` → `info`). |
| `await context.report_progress(20, 100)` | `progress.Report(new ProgressNotificationValue { Progress = 20, Total = 100, Message = "..." })`. Az üzenet opcionális. Ha a kliens nem kért haladásjelzőt, a hívás nem küld semmit. |
| `logging_callback(params: LoggingMessageNotificationParams)` | `McpClientOptions.Handlers.NotificationHandlers`: kezelő a `NotificationMethods.LoggingMessageNotification` metódusra; a paramétert `LoggingMessageNotificationParams`-ra kell deszerializálni |
| `progress_callback(progress, total, message)` | `IProgress<ProgressNotificationValue>` a `CallToolAsync(name, args, progress)` hívásban |
| – (a Python-kliens nem állít naplószintet) | `client.SetLoggingLevelAsync(LoggingLevel.Info)`. **Kötelező**, lásd lent. |

## A kód lényege

**Szerver ([`ResearchTools.cs`](../../../DocumentMcpServer/ResearchTools.cs)):** a kurzus `research` eszköze ugyanazokkal az üzenetekkel és lépésekkel. A „kutatás” a memóriában tartott dokumentumok kulcsszavas átnézése, dokumentumonként 300 ms szándékos késleltetéssel, hogy legyen mit jelezni:

- a haladás 20 és 60 között dokumentumonként lép, az üzenetben a dokumentum nevével;
- dokumentumonként egy `debug` szintű naplóbejegyzés („Checked report.pdf: match”), amely csak akkor jut el a klienshez, ha az a szintet `debug`-ra állította;
- ha nincs találat, `warning` szintű bejegyzés;
- a jelentést kód állítja össze, LLM nélkül, hogy a lecke a jelzésekről szóljon.

**Kliens ([`McpDocumentClient.cs`](../../../DocumentMcpClient/McpDocumentClient.cs)):** három új beállítás `init` tulajdonságként (a konstruktor már így is hosszú):

- `OnLog`: a naplókezelő. Ha meg van adva, a kapcsolódás után a kliens `info` szintre kéri a naplót. A `LoggingStatus` megmondja, sikerült-e;
- `LogLevel`: a kért legalacsonyabb szint;
- `ProtocolVersion`: a kért protokollverzió. A CLI-ben ezt az `MCP_PROTOCOL_VERSION` környezeti változó állítja.

A `CallToolAsync` opcionális `progress` paramétert kapott, ezt a `ToolManager` és a `CliChat` továbbadja, így a chatben Claude eszközhívásainál is látszik a haladás.

**A kiírás ([`Program.cs`](../../../DocumentMcpClient/Program.cs)):** `[napló] info research: ...` és `[haladás] 20/100 (20%) Researching` sorok. A haladásjelző saját, szinkron `IProgress` ([`SyncProgress.cs`](../../../DocumentMcpClient/SyncProgress.cs)), mert a beépített `Progress<T>` a jelentést a szálkészletre tenné, és a sorok összekeveredhetnének az eredménnyel. Az új `--research <téma>` kapcsoló a kurzus kliensének megfelelője: chat nélkül hívja az eszközt.

```powershell
dotnet run --project DocumentMcpClient -- --research "condenser tower"
$env:MCP_PROTOCOL_VERSION = "2025-11-25"; dotnet run --project DocumentMcpClient -- --research "condenser tower"
```

## Kimenet

### Ellenőrzés Claude nélkül (`03-notificationscheck.cs`, rövidítve)

```text
--- protokoll: 2026-07-28, naplószint: nincs beállítva, haladásjelző: kérve
    1402 ms [haladás] 20/100 (20%) Researching
    1707 ms [haladás] 26,7/100 (26,7%) Checked deposition.md
    […]
    3847 ms [haladás] 100/100 (100%) Done
    3866 ms [eredmény] Research report on "condenser tower": 1 matching document(s). ⏎ - report.pdf: […]
--- protokoll: 2026-07-28, naplószint: Debug, haladásjelző: kérve
   [SetLoggingLevelAsync] McpProtocolException: Request failed (remote): The method 'logging/setLevel' is not available on protocol version '2026-07-28'. Use the per-request '_meta/io.modelcontextprotocol/logLevel' field instead.
   → helyette kérésenként: _meta["io.modelcontextprotocol/logLevel"] = "debug"
    (csak haladássorok, napló nincs)
--- protokoll: 2025-11-25, naplószint: nincs beállítva, haladásjelző: kérve
    (csak haladássorok, napló nincs)
--- protokoll: 2025-11-25, naplószint: Debug, haladásjelző: kérve
    1117 ms [napló] Info research: About to do research...
    1118 ms [haladás] 20/100 (20%) Researching
    1439 ms [napló] Debug research: Checked deposition.md: no match
    1440 ms [haladás] 26,7/100 (26,7%) Checked deposition.md
    […]
    2661 ms [napló] Debug research: Checked report.pdf: match
    […]
    2966 ms [napló] Info research: Writing report...
    2966 ms [haladás] 70/100 (70%) Writing report
    3580 ms [haladás] 100/100 (100%) Done
--- protokoll: 2026-07-28, naplószint: nincs beállítva, haladásjelző: nincs
    3598 ms [eredmény] Research report on "condenser tower": […]
```

### A CLI (rövidítve, a teljes: [`code/03-cli-output.txt`](code/03-cli-output.txt))

```text
===== 1) --research "condenser tower"   (alapértelmezett protokoll)
[protokoll: 2026-07-28, napló: nem érhető el a 2026-07-28 protokollon (nincs logging/setLevel)]
   [haladás] 20/100 (20%) Researching
   [haladás] 26,7/100 (27%) Checked deposition.md
   […]
   [haladás] 100/100 (100%) Done
[research eredménye, isError=False]
Research report on "condenser tower": 1 matching document(s).
- report.pdf: The report details the state of a 20m condenser tower.

===== 2) $env:MCP_PROTOCOL_VERSION = "2025-11-25"; --research "condenser tower"
[protokoll: 2025-11-25, napló: kérve (Info)]
   [napló] info research: About to do research...
   [haladás] 20/100 (20%) Researching
   […]
   [napló] info research: Writing report...
   [haladás] 70/100 (70%) Writing report
   [haladás] 100/100 (100%) Done

===== 3) chat Claude-dal, 2025-11-25
> Nézz utána a research eszközzel, mit tudunk a condenser towerről, és foglald össze két mondatban.
   [1. kör: "tool_use", eszközhívás: 1]
   [napló] info research: About to do research...
   [haladás] 20/100 (20%) Researching
   […]
   [haladás] 100/100 (100%) Done
   [eszköz: research → ["Research report on \"condenser tower\": 1 matching document(s).\n- report.pdf: […]"]]
   [2. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → ["The report details the state of a 20m condenser tower."]]
   [3. kör: "end_turn", eszközhívás: nincs]

A condenser towerről a rendelkezésre álló kutatás (report.pdf) alapján csak annyit tudunk, hogy egy 20 méter magas condenser toronyra vonatkozó állapotjelentésről szól. […]

> Tokenek: 3707 input, 313 output (benne 0 sampling-kérés)
```

## Az eredmény értelmezése

**A haladásértesítés mindkét protokollon ugyanúgy működik,** naplószinttől függetlenül. A kliensnek csak haladásjelzőt kell adnia a hívásban (az SDK ebből `progressToken`-t tesz a kérésbe). Ha nem ad, a szerver `Report` hívásai nem küldenek semmit (az utolsó ellenőrző futás).

**A naplózásnál három meglepetés volt:**

1. **A C# szerver naplószint nélkül egyetlen üzenetet sem küld,** egyik protokollon sem. A kurzus Python-kliense nem állít szintet, a Python-szerver mégis küld; a C# `AsClientLoggerProvider` naplózója viszont csak akkor engedélyezett, ha a kliens szintet kért. A specifikáció mindkettőt megengedi („ha a kliens nem állított szintet, a szerver a saját beállítása szerint dönthet”). A C# kliensnek ezért mindig kérnie kell a szintet.
2. **Az új protokollon nincs `logging/setLevel`.** A szerver hibával válaszol, és azt írja, hogy a szintet kérésenként, a `_meta` `io.modelcontextprotocol/logLevel` mezőjében kell küldeni. Ha a kérésben nincs ilyen mező, a szerver a specifikáció szerint nem küldhet naplót.
3. **Az SDK 2.4.0 kliense ezt a mezőt nem engedi átadni.** A `RequestOptions.Meta`-ba tett `logLevel` nem ér el a szerverig, egy saját, nem fenntartott kulcs viszont igen. Ezt egy ideiglenes szerveroldali diagnosztikával néztem meg: a szerverhez érkező `_meta` tartalmazta a saját próbakulcsot és az SDK mezőit (protokollverzió, kliensinformáció, képességek), a naplószintet nem. A kliens a fenntartott `io.modelcontextprotocol/*` kulcsokat a saját értékeivel írja felül, és a naplószintre nincs nyilvános beállítása. **Az SDK 2.4.0-val tehát a 2026-07-28-as protokollon nem lehet naplót kérni.** Mivel a naplózás ebben a revízióban elavult, ez inkább következetes, mint hiba, de érdemes tudni róla.

**A gyakorlatban:** a CLI kiírja, hogy a napló elérhető-e (`napló: kérve (Info)` vagy `nem érhető el…`). A naplózás bemutatásához a régi protokollt kell kérni (`MCP_PROTOCOL_VERSION=2025-11-25`).

**A chatben az értesítések csak a felhasználónak szólnak.** Claude a `research` eszköz eredményét kapja meg, a napló- és haladássorokat nem; azok a kliens konzolján jelennek meg, amíg Claude az eszközre vár. Ez megfelel a lecke céljának: a felhasználó látja, hogy az eszköz dolgozik.

## Amit magammal viszek

- **Hosszú műveletnél a haladásjelzés olcsó és sokat ér.** A C#-ban egy `IProgress<T>` paraméter, a kliensen egy `IProgress<T>` a hívásban. A haladás az új specifikációban is megmarad.
- **A C# naplózás szabványos `ILogger`.** A szerverkód ugyanúgy naplóz, mint bármely .NET-alkalmazás, az `AsClientLoggerProvider` csak egy újabb kimenet. Ez interjún jó példa arra, hogy az SDK a .NET megszokott absztrakcióira épít.
- **A naplószintet a kliens kéri, és ez protokollfüggő.** Régi protokollon egyszer, a `logging/setLevel` kéréssel; az újon kérésenként a `_meta`-ban, amit a 2.4.0-s C# kliens még nem támogat.
- **`Progress<T>` helyett szinkron `IProgress<T>` konzolra írásnál,** különben a sorrend nem garantált.
- **Az értesítések a felhasználónak szólnak, nem a modellnek.** Ha a modellnek is tudnia kell valamiről, annak az eszköz eredményében a helye.

## Buktatók

- **`float`, nem `double`:** a `ProgressNotificationValue.Progress` és `Total` típusa `float`, a `20 + 40.0 * ...` nem fordul (CS0266). Javítás: `40f`.
- **Az első ellenőrző futásban egyáltalán nem jött napló.** Az ok a fenti három pont; a kiderítéséhez ideiglenes diagnosztika kellett a szerverben (az eszköz `McpServer` példánya, a `LoggingLevel` értéke és a beérkező `_meta` fájlba írva). A diagnosztikát utána kivettem.
- **Rövidített kimenetből maradt fájl:** a `Tee-Object | Select-Object -First N` a csővezeték leállításával a fájlt is csonkán hagyja. A kimeneti fájlt külön, teljes futással kellett újra legenerálni.

## Következő lépés

[4. lecke: Notifications walkthrough](https://academy.claude.com/courses/model-context-protocol-advanced-topics/notifications-walkthrough)
