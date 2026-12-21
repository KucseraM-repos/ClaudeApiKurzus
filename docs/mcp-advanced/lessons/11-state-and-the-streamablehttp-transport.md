# 11 – State and the StreamableHTTP transport

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/state-and-the-streamablehttp-transport
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc). A kurzus utolsó leckéje.
- **Ellenőrző szkript:** [`code/11-loadbalancercheck.cs`](code/11-loadbalancercheck.cs) (`dotnet run 11-loadbalancercheck.cs -- <DocumentMcpServer.csproj>`). Két szerverpéldány egy saját terheléselosztó mögött, előtte egy rendes SDK-kliens. Fájlalapú ASP.NET Core alkalmazás (`#:sdk Microsoft.NET.Sdk.Web`), Claude nélkül. Kimenete: [`code/11-loadbalancercheck-output.txt`](code/11-loadbalancercheck-output.txt).
- **Alkalmazáskód:** nem változott.
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A `stateless_http` és a `json_response` alapvetően meghatározza, hogyan viselkedik a szerver.** Különösen akkor kell érteni őket, ha a szervert skálázni vagy élesben üzemeltetni akarjuk.

**Mikor kell állapotmentes HTTP:** egy népszerű szerverhez eleinte néhány kliens kapcsolódik egyetlen példányhoz. Ha ezrek jönnek, egy példány nem bírja. A szokásos megoldás a **vízszintes skálázás**: több példány egy terheléselosztó mögött.

**A gond:** egy MCP kliensnek két külön kapcsolata van: egy GET SSE-kapcsolat a szerver kéréseinek fogadására, és a POST-kérések az eszközhívásokhoz. A terheléselosztó ezeket különböző példányokhoz küldheti. Ha egy eszköznek Claude kell (sampling), a POST-ot kiszolgáló példánynak egyeztetnie kellene a GET-et kiszolgálóval. Ez bonyolult koordinációs probléma a szerverek között.

**A `stateless_http=True` megoldja ezt, de komoly áron:**

- a kliensek nem kapnak munkamenet-azonosítót, a szerver nem tudja követni őket;
- nincs szerver → kliens kérés, a GET SSE-út megszűnik;
- nincs sampling, a szerver nem hívhat Claude-ot vagy más modellt;
- régebbi SDK-kon nincs haladásjelzés (a Python SDK 1.29-től van, hacsak a `json_response=True` is be nincs kapcsolva);
- nincs feliratkozás, a szerver nem értesítheti a klienst az erőforrások változásáról.

**Egy előnye van:** nem kell kliens-inicializálás, a kliens kézfogás nélkül is küldhet kérést.

**A `json_response=True`** egyszerűbb: kikapcsolja a POST-válaszok folyamát. Az eszköz futása közben nem jön több SSE-üzenet, csak a végeredmény, sima JSON-ként: nincs közbenső haladás és nincs napló.

**Mikor melyik:**

- **állapotmentes HTTP**, ha terheléselosztós vízszintes skálázás kell, nincs szükség a szerver felől induló kommunikációra és samplingre, és kevés kapcsolati többletterhet akarunk;
- **JSON-válasz**, ha nem kell folyam, egyszerűbb HTTP-válaszok kellenek, vagy sima JSON-t váró rendszerhez kell illeszkedni.

**Fejlesztés kontra élesítés:** ha helyben stdio-n fejlesztünk, de HTTP-n fogunk telepíteni, azon a transzporton kell tesztelni, amelyiket élesben használunk. A munkamenetes és az állapotmentes mód viselkedése nagyon eltérhet, és jobb ezt fejlesztés közben észrevenni.

**Két biztonsági figyelmeztetés:**

- egy HTTP-szerver eszközeit alapból bárki hívhatja, aki eléri: hitelesítés kell, mielőtt privát adatot olvasó vagy módosító eszközt telepítünk;
- a Python SDK egyes régebbi verziói engedték, hogy weboldalak vagy más gépek elérjenek egy a gépünkön futó szervert. HTTP-s tesztelés előtt frissíteni kell (`mcp[cli]>=1.30,<2`).

## Python → C#

A leckében nincs kód. A kísérlet a lecke fő állítását próbálja ki: **mi történik a munkamenettel egy terheléselosztó mögött.**

**Felépítés:** két `DocumentMcpServer`-példány (A, B) a 9. leckében készült HTTP-módban. Előttük egy kis saját reverse proxy (ASP.NET Core, `app.Run(ForwardAsync)`), amely minden kérést továbbít (metódus, fejlécek, törzs), a választ folyamként adja vissza (SSE-nél darabonként flush-olva), és kiírja, melyik példány kapta a kérést. A proxy két módban fut:

- **körbeforgó (round-robin):** minden kérés a következő példányhoz megy;
- **ragadós (session affinity):** a munkamenet-azonosítós kérések ahhoz a példányhoz mennek, amelyik a munkamenetet nyitotta (a proxy a válasz `mcp-session-id` fejlécéből jegyzi meg).

Elöl egy rendes SDK-kliens (`HttpClientTransport`), amely `add`-ot (haladással), `list_roots`-ot, `summarize`-t és még egy `add`-ot hív.

## Kimenet

(rövidítve)

```text
===== 1) Stateful szerverek, körbeforgó terheléselosztó
   LB:     POST   initialize                 → A  200
   LB:     POST   notifications/initialized  → A  202  (munkamenet: w5ld9NSe…)
   LB:     POST   tools/call add             → B  404  (munkamenet: w5ld9NSe…)
   LB:     GET    (törzs nélkül)             → B  404  (munkamenet: w5ld9NSe…)
   kliens: add → KIVÉTEL: Response status code does not indicate success: 404 (Not Found). … "code":-32001 …
   kliens: list_roots → IDŐTÚLLÉPÉS (15 mp)
   kliens: summarize → IDŐTÚLLÉPÉS (15 mp)
   kliens: add → IDŐTÚLLÉPÉS (15 mp)

===== 2) Stateful szerverek, ragadós terheléselosztó (session affinity)
   LB:     POST   initialize                 → A  200
   LB:     POST   tools/call add             → A  200  (munkamenet: -3-X8Ed1…)
   LB:     GET    (törzs nélkül)             → A  200  (munkamenet: -3-X8Ed1…)
   kliens: add → OK: 8                  (haladásértesítés: 2)
   LB:     POST   tools/call list_roots      → A  200
   LB:     POST   (válasz a szerver #1 kérésére) → A  202
   kliens: list_roots → OK: ["<temp>\\"]
   LB:     POST   tools/call summarize       → A  200
   LB:     POST   (válasz a szerver #2 kérésére) → A  202
   kliens: summarize → OK: KAMU ÖSSZEFOGLALÓ
   ── második kliens
   LB:     POST   initialize                 → B  200
   … (minden további kérése B-hez megy, minden OK)
   ── kérések példányonként: A=10, B=10

===== 3) Stateless szerverek, körbeforgó terheléselosztó, 2025-11-25
   LB:     POST   initialize                 → A  200
   LB:     GET    (törzs nélkül)             → B  405
   LB:     POST   tools/call add             → B  200       kliens: add → OK: 8 (haladásértesítés: 2)
   LB:     POST   tools/call list_roots      → A  200       kliens: list_roots → HIBA: The client did not provide any roots, …
   LB:     POST   tools/call summarize       → B  200       kliens: summarize → HIBA: Sampling failed: the client does not support sampling.
   LB:     POST   tools/call add             → A  200       kliens: add → OK: 3

===== 4) Stateless szerverek, körbeforgó terheléselosztó, 2026-07-28
   LB:     POST   server/discover            → A  200
   (ugyanaz, mint a 3): add OK, haladás 2; list_roots és summarize HIBA; a kérések A és B között váltakoznak)
```

## Az eredmény értelmezése

- **Munkamenetes szerver + körbeforgó elosztó = azonnali hiba.** A munkamenetet A nyitotta, a következő kérés B-hez került, és B nem ismeri: `404 Session not found`. Ez pontosan a lecke problémája, csak még élesebben: nem a sampling-koordináció romlik el, hanem már a második kérés. **A kliens ráadásul nem áll talpra:** az első 404 után minden további hívás 15 másodperc után időtúllépéssel ért véget, hibaüzenet nélkül. Egy éles kliensnek ezt észre kell vennie, és új munkamenetet kell nyitnia.
- **Ragadós elosztóval a munkamenetes szerver hibátlan:** minden kérés, a GET-folyam és a szerver kéréseire adott válaszok (a külön POST-ok, 10. lecke) is ugyanahhoz a példányhoz mentek, így a roots és a sampling is működött. A második kliens munkamenete B-re került, és ott maradt (A=10, B=10). **A skálázás így is működik, de munkamenetenként, nem kérésenként:** egy hosszú munkamenet egy példányhoz kötődik, és ha az a példány leáll, a munkamenet elvész.
- **Állapotmentes szerverrel a kérések szabadon szétoszlanak** (A, B, A, B), és ami nem kíván munkamenetet, működik: az eszköz eredménye és a haladás (a POST saját folyamán). A roots és a sampling viszont kiesik, ahogy a lecke mondja. A GET `405`-öt ad: nincs fő SSE-út.
- **Az új protokoll ugyanezt adja, kézfogás nélkül:** egyetlen `server/discover`, utána önálló kérések. A lecke állapotmentes módjának „egyetlen előnye”, hogy nem kell inicializálás, a 2026-07-28-as revízióban alapértelmezett lett.
- **A C# SDK-ban** a `json_response`-nak nincs megfelelője (9. lecke), és az állapotmentes mód az alapértelmezés. Ezért a C# HTTP-szerver alapból skálázható, de alapból nem tud samplinget.

**Hitelesítés:** a [szerver HTTP-módja](../../../DocumentMcpServer/Program.cs) csak tesztelésre készült. Nincs benne hitelesítés, és a szkriptek csak a `127.0.0.1` címre kötik. Éles telepítéshez az ASP.NET Core hitelesítése kellene (pl. `app.MapMcp().RequireAuthorization()`); ezt nem próbáltam ki.

## Amit magammal viszek

- **A munkamenet és a skálázás ellentétben áll:** munkamenettel minden kérésnek ugyanahhoz a példányhoz kell mennie (ragadós elosztás), munkamenet nélkül bármelyik kiszolgálhat bármit, de akkor nincs szerver → kliens kommunikáció.
- **A ragadós elosztás működik, de törékeny:** a munkamenet egy példányhoz kötődik, a példány kiesésével elvész, és a terhelés munkamenetenként, nem kérésenként oszlik el.
- **Ha a tervezett funkciókhoz kell sampling vagy roots, azt a telepítési architektúrával együtt kell eldönteni,** nem utólag. Az állapotmentes alapértelmezés (C# SDK, új protokoll) ezeket csendben kikapcsolja.
- **Azon a transzporton kell tesztelni, amelyiken élesben fut,** és ha terheléselosztó lesz előtte, azzal együtt. Ez a szkript egy 150 soros proxyval percek alatt megmutatta, ami élesben órák hibakeresése lenne.
- **Interjúra:** „Hogyan skáláznál egy MCP szervert?” Állapotmentes HTTP-vel, terheléselosztó mögött, ha nincs szükség a szerver felől induló kérésekre. Ha van, ragadós munkamenettel, vagy az új protokollal, ahol a sampling és a roots kérésenként, MRTR-rel utazik, és a munkamenet a kérésbe költözik.

## Buktatók

- **A proxyban flush-olni kell:** az SSE-eseményeket darabonként kell továbbadni (`FlushAsync` minden olvasás után), különben a proxy pufferel, és a haladás a végén, egyszerre érkezik.
- **A hop-by-hop fejléceket** (`Host`, `Connection`, `Transfer-Encoding`, `Content-Length`) nem szabad továbbadni, a `Content-Type`-ot viszont a válaszban vissza kell tenni, mert az SDK-kliens ebből tudja, hogy SSE-folyamot kap.
- **A kliens a 404 után időtúllépésig vár:** a szkriptben ezért van hívásonként 15 másodperces korlát, különben az első forgatókönyv végtelenül állna.

## Következő lépés

[Kvíz: Assessment on MCP concepts](https://academy.claude.com/courses/model-context-protocol-advanced-topics/assessment-on-mcp-concepts). Ezt neked kell kitöltened; a [hubban](../README.md#a-kurzus-összefoglalója) van egy összefoglaló a felkészüléshez.
