# 04 – Notifications walkthrough

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/notifications-walkthrough
- **Típus:** interaktív bemutató (kb. 15 perc). Négy lépésben végigvezet egy mintaprojekten (`server.py`, `client.py`), lépésenként kiemelt kóddal.
- **Alkalmazás:** [`DocumentMcpServer/`](../../../DocumentMcpServer) és [`DocumentMcpClient/`](../../../DocumentMcpClient)
- **A kód:** [`DocumentMcpServer/DemoTools.cs`](../../../DocumentMcpServer/DemoTools.cs) (új `add` eszköz); [`DocumentMcpClient/Program.cs`](../../../DocumentMcpClient/Program.cs) (új `--add` kapcsoló, a közvetlen hívások egy helyen)
- **Pillanatképek:** [`code/04-DemoTools.cs`](code/04-DemoTools.cs), [`code/04-Program.cs`](code/04-Program.cs)
- **Kimenet:** [`code/04-cli-output.txt`](code/04-cli-output.txt)
- **Állapot:** ✅ 2026-12-21

## Miről szól

A 3. lecke napló- és haladásértesítései egy kész mintaprojekten, négy lépésben:

1. **Az eszközfüggvény megkapja a `Context` argumentumot.** Automatikusan, utolsó argumentumként. Ennek a metódusaival lehet naplózni és haladást jelezni.
2. **Napló és haladás a `Context`-tel.** Az eszköz futása közben az `info()`, `warning()`, `debug()` és `error()` metódusok különböző szintű naplóüzeneteket küldenek, a `report_progress()` pedig becsli, mennyi munka van még hátra.
3. **Callbackek a kliensen.** A kliens napló- és haladáscallbacket ad meg, ezek automatikusan meghívódnak, amikor a szerver értesítést küld. A feladatuk, hogy az adatokat megmutassák a felhasználónak.
4. **A callbackek átadása.** A naplócallback a `ClientSession`-nek, a haladáscallback a `call_tool()`-nak megy.

**A mintaprojekt:** a szerver egy `add(a, b)` eszköz. Kiírja, hogy „Preparing to add...”, jelez 20%-ot, vár 2 másodpercet, kiírja, hogy „OK, adding...”, jelez 80%-ot, és visszaadja az összeget. A kliens a naplóból csak az üzenet szövegét írja ki (`params.data`), a haladást `Progress: 20/100 (20.0%)` formában. Meghívja az `add` eszközt `a=1, b=3` értékkel, az eredményt viszont nem írja ki.

## Python → C#

| Lépés | Python (kurzus) | Nálam (.NET) |
|---|---|---|
| 1. A `Context` | `ctx: Context` utolsó argumentum | `McpServer server` és `IProgress<ProgressNotificationValue> progress` paraméter, bárhol a paraméterlistában (3. lecke) |
| 2. Napló | `await ctx.info(...)`, `warning`, `debug`, `error` | `ILogger` az `AsClientLoggerProvider()`-ből: `LogInformation`, `LogWarning`, `LogDebug`, `LogError` |
| 2. Haladás | `await ctx.report_progress(20, 100)` | `progress.Report(new() { Progress = 20, Total = 100 })` |
| 3. Callbackek | `logging_callback`, `print_progress_callback` | `McpDocumentClient.OnLog` és a `SyncProgress` a `Program.cs`-ben (3. lecke) |
| 4. Átadás | `ClientSession(..., logging_callback=...)`, `call_tool(..., progress_callback=...)` | `McpClientOptions.Handlers.NotificationHandlers` a kapcsolódáskor, `CallToolAsync(..., progress)` hívásonként (3. lecke) |
| A kliens futtatása | `client.py`: `call_tool("add", {"a": 1, "b": 3})` | `dotnet run --project DocumentMcpClient -- --add 1 3` |

**Mi volt új a 3. leckéhez képest:** a négy lépés kódja a 3. leckében már elkészült. Ehhez a leckéhez csak a kurzus `add` eszköze és a hozzá tartozó kapcsoló került be. A 2. lépés szintjeiből eddig az `error` hiányzott; ezt az `add` túlcsordulás-ellenőrzése mutatja be.

## A kód lényege

**Szerver ([`DemoTools.cs`](../../../DocumentMcpServer/DemoTools.cs)):** a kurzus `add` eszköze ugyanazokkal az üzenetekkel, a 20% → 2 mp várakozás → 80% sorrenddel. Egy kiegészítés: az összeadás `checked`. Túlcsordulásnál `error` szintű naplóbejegyzés megy a kliensnek („Overflow: 2147483647 + 1 does not fit in a 32-bit integer.”), és az eszköz rendes eszközhibát ad (`McpException`). A visszatérési típus `int`, az SDK szöveges tartalomként küldi (`"4"`).

**Kliens ([`Program.cs`](../../../DocumentMcpClient/Program.cs)):** a közvetlen eszközhívások (`--summarize`, `--summarize-document`, `--research`, és most az `--add`) egyetlen `switch` kifejezésbe kerültek, amely listamintákkal az eszköz nevét és argumentumait adja vissza. Az `--add` a két számot `int`-ként küldi; ha valamelyik nem egész szám, a kliens használati útmutatót ír ki. A kurzus kliensétől eltérően az eredményt is kiírja.

## Kimenet

```text
===== 1) --add 1 3   (a kurzus client.py-jának bemenete, alapértelmezett protokoll)
[protokoll: 2026-07-28, napló: nem érhető el a 2026-07-28 protokollon (nincs logging/setLevel)]
   [haladás] 20/100 (20%)
   [haladás] 80/100 (80%)
[add eredménye, isError=False]
4

===== 2.1) 2025-11-25; --add 1 3   (a sorrend futásonként)
   [napló] info add: Preparing to add...
   [haladás] 20/100 (20%)
   [haladás] 80/100 (80%)
   [napló] info add: OK, adding...
(a 2.2 és a 2.3 ugyanez)

===== 3) 2025-11-25; --add 2147483647 1   (túlcsordulás: error szintű napló és eszközhiba)
[protokoll: 2025-11-25, napló: kérve (Info)]
   [napló] info add: Preparing to add...
   [haladás] 20/100 (20%)
   [haladás] 80/100 (80%)
   [napló] info add: OK, adding...
   [napló] error add: Overflow: 2147483647 + 1 does not fit in a 32-bit integer.
[add eredménye, isError=True]
An error occurred invoking 'add': The sum of 2147483647 and 1 does not fit in a 32-bit integer.
kilépési kód: 1
```

Egy korábbi futásban (a szóköz-javítás előtt, a fájlban nincs benne) a sorrend az első lépésnél is felcserélődött:

```text
   [haladás] 20/100 (20%)
   [napló] info add: Preparing to add...
   [haladás] 80/100 (80%)
   [napló] info add: OK, adding...
```

## Az eredmény értelmezése

- **Az új protokollon csak a haladás látszik** (a 3. lecke óta tudjuk, miért). Az eredmény ugyanaz: `4`.
- **A régi protokollon a napló is megjön, de a sorrendje nem garantált.** A kód mindig előbb naplóz, és csak utána jelez haladást, mégis a 80% rendszeresen az „OK, adding...” előtt érkezik, egy futásban pedig a 20% is a „Preparing to add...” előtt. A valószínű ok (az SDK forrását nem néztem meg): C#-ban az `ILogger.Log` és az `IProgress.Report` is szinkron, `void` metódus, ezért az aszinkron küldést csak elindíthatják, meg nem várhatják. A két értesítéstípus így versenyez egymással. A Python-kódban mindkét hívás `await`-tel várja meg a küldést, ezért ott ez a verseny várhatóan nem lép fel (Pythonban nem próbáltam ki).
- **A haladás nem éri el a 100%-ot,** mert a kurzus eszköze 80%-nál abbahagyja a jelzést, és utána rögtön az eredmény jön. A kliensnek nem szabad arra várnia, hogy a haladás 100% legyen; a kérés végét a válasz jelzi.
- **Az `error` szintű napló a hibás eszközeredmény előtt érkezett,** így a felhasználó a konzolon látja a részletet, a hívó pedig rendes eszközhibát kap.

## Amit magammal viszek

- **Az értesítések sorrendje C#-ban nem garantált.** Ha a felhasználói felületen számít, a kliensnek kell rendeznie (pl. a haladás értéke szerint), vagy a szerveren minden üzenetet egyetlen csatornán kell küldeni. A haladás `Message` mezője erre jó: az állapotüzenet a haladással együtt utazik, így biztosan sorban marad.
- **A haladás becslés, nem szerződés.** Nem biztos, hogy eléri a 100%-ot; a kérés végét a válasz jelzi.
- **A naplószintek a .NET-es `LogLevel`-ekre képződnek le** (`Information` → `info`, `Error` → `error`), és a kliens kért szintje szűr (a `debug` csak akkor jön, ha a kliens kérte, 3. lecke).

## Buktatók

- **Üzenet nélküli haladásnál szóköz maradt a sor végén** (`[haladás] 20/100 (20%) `), mert a kiírás feltétel nélkül fűzte hozzá az üres `Message`-et. Javítva: az üzenet csak akkor kerül a sorba, ha van.

## Következő lépés

[5. lecke: Roots](https://academy.claude.com/courses/model-context-protocol-advanced-topics/roots)
