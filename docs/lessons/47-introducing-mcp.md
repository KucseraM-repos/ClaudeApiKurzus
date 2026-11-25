# 47 – Introducing MCP

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/introducing-mcp
- **Típus:** elméleti, kód nélkül (kb. 2 perc). A 7. fejezet (Model Context Protocol) nyitóleckéje.
- **Állapot:** ✅ 2026-11-25

## Miről szól

A **Model Context Protocol (MCP)** egy kommunikációs réteg, amely kontextust és eszközöket ad Claude-nak úgy, hogy nem kell rengeteg unalmas integrációs kódot írnunk. Az eszközdefiníciók és a végrehajtás terhét a saját szerverünkről speciális **MCP szerverekre** helyezi át.

**Az architektúra:** a saját szerverünkben egy **MCP kliens** fut, amely egy vagy több MCP szerverhez kapcsolódik. Egy MCP szerver **eszközöket (tools), promptokat és erőforrásokat (resources)** kínál, és egy külső szolgáltatás felé ad felületet.

**A példa: GitHub-csevegő.** A felhasználó azt kérdezi: „Milyen nyitott pull requestek vannak az összes repómban?” Ehhez Claude-nak GitHub-eszközök kellenek.

- **MCP nélkül** minden eszközt nekünk kell megírni: sémát és függvényt is (`get_repos`, `get_pull_requests`, `search_issues`, `create_file` …). A GitHubnak hatalmas a funkcionalitása (repók, pull requestek, issue-k, projektek), így egy teljes GitHub-csevegőhöz rengeteg eszköz kellene. Mindet meg kell írni, tesztelni és karbantartani.
- **MCP-vel** az eszközöket egy GitHub MCP szerver tartalmazza és futtatja. A szerver a GitHub funkcióinak csomagolója (wrapper): előre elkészített eszközöket ad, amelyeket nekünk nem kell implementálni.

Az MCP szerverek külső szolgáltatások adataihoz vagy funkcióihoz adnak hozzáférést. Az összetett integrációkat újrahasznosítható komponensekbe csomagolják, amelyekhez bármely alkalmazás csatlakozhat.

**Gyakori kérdések:**

- **Ki írja az MCP szervereket?** Bárki. Gyakran maga a szolgáltató készíti el a hivatalos változatot; például az AWS kiadhat egy hivatalos MCP szervert a szolgáltatásaihoz.
- **Miben más, mint az API közvetlen hívása?** Az MCP szerverben az eszközsémák és a függvények már készen vannak. Ha közvetlenül az API-t hívjuk, az eszközdefiníciókat nekünk kell megírni.
- **Nem ugyanaz, mint az eszközhasználat (tool use)?** Ez gyakori félreértés. A kettő kiegészíti egymást, de más fogalom. Claude ugyanúgy eszközhasználattal hívja az eszközt; az MCP arról szól, **ki** írja és tartja karban az eszközt. MCP-nél valaki más már megírta a függvényeket és a sémákat, és becsomagolta őket egy MCP szerverbe.

## A mi helyzetünk

- **A 4. fejezetben pont az „MCP nélküli” utat jártuk.** A három eszközünk (aktuális idő, dátumszámítás, emlékeztető) 248 sor C# (`Tools/DateTimeTools.cs`, `Tools/ReminderTools.cs`). Ennek kb. a harmada a három séma, a többi a függvények, a hibakezelés és a dokumentáció; a paraméterek kiolvasása és a hívás elosztása (`RunTool`) még ezen felül van, a `Program.cs`-ben. A lecke érve itt kézzel fogható: egy GitHub-szintű integráció ennek a sokszorosa lenne.
- **Ez a munkamenet maga is MCP kliens.** A Claude Code, amellyel a kurzust csinálom, MCP szervereken keresztül éri el a beépített böngészőt, a terminált és más eszközöket. Nem kellett megírni őket, csak csatlakozni hozzájuk. A 8. fejezet (60. lecke) erről szól: MCP szerver hozzáadása a Claude Code-hoz.
- **A különbség a 4. fejezethez képest:** ott az eszköz a saját folyamatunkban futott (`RunTool` → C# metódus). MCP-nél az eszköz egy másik folyamatban vagy gépen fut, és a kliens a protokollon át kéri le a sémát és hívja meg az eszközt. Claude felé semmi nem változik: ugyanúgy `tool_use` és `tool_result` blokkokat lát.

## Amit magammal viszek

- **MCP = ki írja és futtatja az eszközt,** nem új módja annak, hogy Claude eszközt hív. A tool use alatta ugyanaz marad.
- **Három fogalom:** MCP kliens (a mi alkalmazásunkban), MCP szerver (egy külső szolgáltatás csomagolója) és amit a szerver kínál: eszközök, promptok, erőforrások.
- **Akkor éri meg,** ha egy szolgáltatáshoz már van (lehetőleg hivatalos) MCP szerver, vagy ha egy integrációt több alkalmazás is használna.

## Hogyan folytatódik a 7. fejezet C#-ban

- **A kurzus Pythonban egy saját MCP szervert és klienst épít** (48–56.: kliensek, projektbeállítás, eszközök, a szerver-inspektor, erőforrások, promptok).
- **Ehhez .NET-ben a hivatalos C# MCP SDK (`ModelContextProtocol` NuGet-csomag) jöhet szóba.** A pontos verziót és API-t a 49. leckénél (Project setup) kell megnézni.
- **A README szerint az MCP szerver és kliens külön projektek lesznek,** nem a `ClaudeApiKurzus` console app része. Az eddigi `ClaudeChat` eszközciklusa a kliensoldalon újrahasznosítható: a `RunTool` helyett az MCP kliens hívja az eszközt.

## Következő lépés

[48. lecke: MCP clients](https://academy.claude.com/courses/building-with-the-claude-api/mcp-clients)
