# 09 – The StreamableHTTP transport

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/the-streamablehttp-transport
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc).
- **A kód:** [`DocumentMcpServer/Program.cs`](../../../DocumentMcpServer/Program.cs): új HTTP-mód (`--http <url> [--session-mode …]`), az új `ModelContextProtocol.AspNetCore` 2.4.0 csomaggal. Alapból továbbra is stdio.
- **Pillanatkép:** [`code/09-ServerProgram.cs`](code/09-ServerProgram.cs)
- **Ellenőrző szkript:** [`code/09-httpcheck.cs`](code/09-httpcheck.cs) (`dotnet run 09-httpcheck.cs -- <DocumentMcpServer.csproj>`). A szervert HTTP-n, mindhárom munkamenet-módban elindítja, és mindegyikben három kliensváltozattal kipróbálja a lecke négy érintett funkcióját. Claude nélkül. Kimenete: [`code/09-httpcheck-output.txt`](code/09-httpcheck-output.txt).
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A streamable HTTP transzporttal a kliens egy távoli szerverhez kapcsolódhat HTTP-n.** A stdio-val szemben a kliensnek és a szervernek nem kell egy gépen lennie, így bárki által elérhető, nyilvános MCP szerverek is készülhetnek.

**A csapda:** egyes beállítások jelentősen korlátozhatják a szerver képességeit. Ha valami helyben, stdio-n tökéletesen működik, de HTTP-re telepítve elromlik, valószínűleg ezek az okai:

- `stateless_http`: az állapot (munkamenet) kezelése;
- `json_response`: a válasz formátuma.

Alapból mindkettő `false`, de egyes telepítési helyzetek `true`-ra kényszeríthetik őket. Ilyenkor kieshet a haladásjelzés, a naplózás és a szerver által kezdeményezett kérések.

**Miért:** a sima HTTP-ben

- a kliens könnyen küld kérést a szervernek (a szervernek ismert URL-je van);
- a szerver könnyen válaszol;
- **a szerver viszont nem tud könnyen kérést indítani a kliens felé**, mert a kliensnek nincs ismert URL-je;
- és így a kliens válasza a szerver kérésére is problémás.

**Az érintett üzenettípusok:** a szerver kérései (Create Message, azaz sampling, és List Roots) és az értesítések (Progress, Logging, Initialized, Cancelled). Pontosan ezek romlanak el a korlátozó beállításokkal: eltűnik a haladásjelző, leáll a napló, és a sampling-kérések hibát adnak.

**A megoldás:** a streamable HTTP-nek van egy ügyes megkerülő megoldása (a 10. lecke témája), de ára van. A `stateless_http=True` vagy `json_response=True` azt jelenti, hogy a transzport a HTTP korlátain *belül* marad, ahelyett hogy megkerülné őket. Ha egy alkalmazás erősen épít a szerver kéréseire vagy a valós idejű értesítésekre, ezt a transzport kiválasztásakor és a szerver tervezésekor figyelembe kell venni.

**A kurzus figyelmeztetése:** a 2026-07-28-as revízió óta minden kérés önálló: nincs kézfogás és nincs munkamenet-azonosító.

## Python → C#

| Python (FastMCP) | C# SDK 2.4.0 |
|---|---|
| `mcp.run(transport="streamable-http")` | `services.AddMcpServer().WithHttpTransport(…)` + `app.MapMcp()` (ASP.NET Core, `ModelContextProtocol.AspNetCore` csomag) |
| `stateless_http=False` (alapértelmezés) | `SessionMode = HttpServerSessionMode.Stateful` |
| `stateless_http=True` | `SessionMode = HttpServerSessionMode.Stateless`, **ez az alapértelmezés** a 2026-07-28-as revízió óta |
| – | `SessionMode = HttpServerSessionMode.StatefulForInitializeClients`: a régi (kézfogásos) klienseknek munkamenet, az újaknak állapotmentes kiszolgálás, ugyanazon a végponton |
| `json_response=True` | nincs ilyen beállítás |

**Fontos különbség:** a C# SDK-ban a „korlátozó” állapotmentes mód az alapértelmezés, a Pythonban fordítva. Aki a kurzus alapján várja, hogy HTTP-n minden működjön, a C# szerver alapbeállításával pont a lecke hibáit kapja.

**A szerver HTTP-módja** ([`Program.cs`](../../../DocumentMcpServer/Program.cs)): ha az első argumentum `--http <url>`, `WebApplication` indul a megadott címen, a munkamenet-mód a `--session-mode` kapcsolóval választható. A közös részek (eszközök, erőforrások, promptok, `DocumentStore`, naplózás a stderr-re) két helyi függvénybe kerültek, így a stdio- és a HTTP-mód ugyanazt a szervert adja.

## Kimenet

```text
munkamenet-mód                protokoll   munkamenet-id  napló  haladás  roots                        sampling
Stateless                     2025-11-25  nincs          0      2        HIBA: The client did not provide any roots, … HIBA: Sampling failed: the client does not support sampling.
Stateless                     2026-07-28  nincs          –      2        HIBA: The client did not provide any roots, … HIBA: Sampling failed: …
                                          (logging/setLevel: HttpRequestException (HTTP 404))
Stateless                     auto        nincs [2026-07-28] –      2        HIBA: …                                  HIBA: …
Stateful                      2025-11-25  PZEOUYG-…      2      2        OK (1 gyökér)                OK: KAMU ÖSSZEFOGLALÓ
Stateful                      2026-07-28  KAPCSOLÓDÁSI HIBA: The server does not support the requested protocol version '2026-07-28'. …
Stateful                      auto        WRVlAeym… [2025-11-25] 2      2        OK (1 gyökér)                OK: KAMU ÖSSZEFOGLALÓ
StatefulForInitializeClients  2025-11-25  XHwKFqoP…      2      2        OK (1 gyökér)                OK: KAMU ÖSSZEFOGLALÓ
StatefulForInitializeClients  2026-07-28  nincs          –      2        HIBA: …                                  HIBA: …
StatefulForInitializeClients  auto        nincs [2026-07-28] –      2        HIBA: …                                  HIBA: …
```

(A „napló” oszlop a kapott naplóüzenetek száma, a „–” azt jelenti, hogy naplószint nem kérhető; a „haladás” a kapott haladásértesítések száma az `add` hívásnál, amely kettőt küld. Az „auto” sorban a kliens nem kért konkrét verziót; a szögletes zárójelben az egyeztetett verzió.)

## Az eredmény értelmezése

**A lecke állítása a C# SDK-ra is igaz:** állapotmentes módban kiesik a napló és a szerver két kérése (roots, sampling). Teljes funkcionalitás csak munkamenetes módban és a régi protokollon van.

- **A haladás mindenhol működik** (2/2). A haladásértesítés ugyanannak a POST-kérésnek a válaszfolyamán (SSE) jön vissza, amelyik a `tools/call`-t vitte, ezért nem kell hozzá munkamenet. A Pythonban ezt a `json_response=True` kapcsolná ki (sima JSON-válasz, folyam nélkül); a C# SDK-ban ilyen beállítás nincs.
- **A napló trükkösen esik ki:** `Stateless` módban a régi protokollon a `logging/setLevel` sikeresen lefut, de **egyetlen naplóüzenet sem jön**. A szintet egy külön kérés állítja be, és munkamenet nélkül a következő kérés már nem emlékszik rá. Hibaüzenet nincs, a napló egyszerűen nem jön. Munkamenetes módban 2 naplóüzenet érkezett, ahogy kell.
- **A szerver kérései csak munkamenettel mennek.** Állapotmentes módban az SDK a kliens roots- és sampling-képességét is letiltja, mert a válasz egy másik szerverpéldányhoz érkezhetne (terheléselosztás). A szerver eszközei ezt „a kliens nem adott gyökeret”, illetve „a kliens nem támogatja a samplinget” üzenetként látják, pedig a kliens támogatja.
- **Az új protokollon HTTP-n sincs MRTR a rootshoz és a samplinghez.** Stdio-n (7. lecke) a 2026-07-28-as protokollon a szerver az eredményben kérte a gyökereket, és a kliens újrapróbált. HTTP-n ugyanez a kód hibát ad. Az SDK dokumentációja szerint állapotmentes HTTP-n csak az elicitation (adatbekérés a felhasználótól) használhat MRTR-t. Hogy ez szándékos korlát vagy a 2.4.0 hiányossága, nem néztem meg.
- **`Stateful` módban a szerver el sem fogadja a 2026-07-28-at.** Az új revízió megszüntette a munkamenet-azonosítót, így munkamenetes szerver nem beszélheti. A verziót nem kérő („auto”) kliens erre visszalép 2025-11-25-re, és mindent megkap.
- **`StatefulForInitializeClients` módban az „auto” kliens a rosszabbat választja.** A szerver az új protokollt is beszéli (állapotmentesen), ezért az automatikus egyeztetés a 2026-07-28-at választja, és ezzel elveszíti a naplót, a rootsot és a samplinget. A legújabb verzió nem mindig a legtöbb funkció.
- **A hibák is másképp jönnek HTTP-n:** a hiányzó `logging/setLevel` stdio-n `McpProtocolException`, HTTP-n viszont **HTTP 404**, JSON-RPC `-32601` hibatörzzsel, és az SDK `HttpRequestException`-ként adja tovább.

## Amit magammal viszek

- **HTTP-n a szerver nem tudja megszólítani a klienst,** csak válaszolni tud. Amit egy kérés válaszfolyamán vissza lehet küldeni (haladás), az megy; ami külön csatornát vagy megjegyzett állapotot igényel (naplószint, a szerver kérései), az csak munkamenettel.
- **Az állapotmentesség ára a funkcionalitás, a nyeresége a skálázás:** munkamenet nélkül bármelyik szerverpéldány kiszolgálhat bármelyik kérést, nem kell „ragadós” terheléselosztás (session affinity).
- **A C# SDK alapértelmezése az állapotmentes mód,** a Pythoné a munkamenetes. Telepítés előtt tudatosan kell választani, és a funkciókat HTTP-n is ki kell próbálni, nem csak stdio-n.
- **A csendes hiba a legveszélyesebb:** az állapotmentes módban beállított naplószint hiba nélkül elveszik. Az ilyet csak egy célzott teszt mutatja meg (ez a szkript).
- **Interjúra:** a kérdés, hogy „miért nem működik HTTP-n, ami stdio-n igen”, egy mondatban: a HTTP kérés–válasz alapú, a szerver nem tud magától üzenni, és állapotmentes telepítésnél a szerver el is felejti, mit kért tőle a kliens.

## Buktatók

- **`UseUrls`** a `Microsoft.AspNetCore.Hosting` névtérben van; a minimal API-s `WebApplicationBuilder.WebHost`-on enélkül nem látszik.
- **A `dotnet run` a szervert gyerekfolyamatként indítja,** ezért a teszt végén `Kill(entireProcessTree: true)` kell, különben a szerver tovább fut, és foglalja a portot.
- **A nem támogatott protokollverzió kapcsolódáskor kivételt dob,** nem eszközhibát, és a hiányzó metódus HTTP-n `HttpRequestException`. A szkriptnek mindkettőt el kellett kapnia, különben az első ilyen sornál leállt.

## Következő lépés

[10. lecke: StreamableHTTP in depth](https://academy.claude.com/courses/model-context-protocol-advanced-topics/streamablehttp-in-depth)
