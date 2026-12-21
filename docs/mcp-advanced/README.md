# Model Context Protocol: Advanced topics – .NET-ben

- **Kurzus:** https://academy.claude.com/courses/model-context-protocol-advanced-topics
- **Terjedelem:** 11 lecke, 1 kvíz, kb. 1,5 óra, teljesítési jelvény
- **Előfeltétel:** MCP szerver és kliens alapjai (a Building with the Claude API 7. fejezete, [jegyzetek](../README.md#7-model-context-protocol)), aszinkron programozás
- **Kezdés:** 2026-12-21

## A .NET-es megközelítés

A kurzus a Python MCP SDK 1-es verzióján fut. Én a Building with the Claude API 7. fejezetében megírt C#-os szervert és klienst fejlesztem tovább ([`DocumentMcpServer/`](../../DocumentMcpServer), [`DocumentMcpClient/`](../../DocumentMcpClient)), a hivatalos `ModelContextProtocol` 2.4.0-s csomaggal. Ez a kurzus ezért ugyanabban a repóban van, mint az előző, a jegyzetei ebben a mappában.

| | Python-kurzus | Én (.NET) |
|---|---|---|
| SDK | `mcp` 1.x (Python) | `ModelContextProtocol` 2.4.0 (hivatalos C# SDK) |
| Protokollverzió | a 2026-07-28 előtti (initialize-kézfogás, munkamenet-azonosító) | az SDK alapból a **2026-07-28**-asat egyezteti, kérésre a 2025-11-25-öset |
| Claude-hívás a kliensben | `anthropic` Python SDK | `Anthropic` 13.9.0, a `ClaudeChat` rétegen át (a ClaudeApiKurzus projektből linkelve) |

## A specifikáció változása (fontos)

A kurzus elején a figyelmeztetés: a kurzus az MCP-t a **2026-07-28-as** specifikáció-módosítás előtti állapotában tanítja. Az a módosítás elavulttá tette a **samplinget**, a **naplózást** és a **roots**-ot, és megszüntette az initialize-kézfogást és a munkamenet-azonosítókat, amelyeket a transzportos leckék leírnak.

A C# SDK 2.4.0 ezt már tudja: a sampling típusai `[Obsolete]` jelölést kaptak (MCP9005, SEP-2577), és az alapértelmezett protokoll a 2026-07-28-as. A két MCP-projekt csproj-ja ezért tudatosan elnyomja az MCP9005 figyelmeztetést. Minden leckénél leírom, mi változott az új protokollon. Az első ilyen: az új protokollon a sampling nem a szerver által indított kérés, hanem a `tools/call`-on belüli oda-vissza út (MRTR, *multi round-trip request*), lásd [01](lessons/01-sampling.md). A második: az új protokollon nincs `logging/setLevel`, a kérésenkénti naplószintet pedig az SDK 2.4.0 kliense nem engedi átadni, így ott napló nem kérhető; a CLI-ben a régi protokoll az `MCP_PROTOCOL_VERSION=2025-11-25` környezeti változóval kérhető, lásd [03](lessons/03-log-and-progress-notifications.md). A harmadik: a roots mindkét protokollon ugyanúgy működik (a szerver kérdez, a kliens kezelője válaszol), lásd [06](lessons/06-roots-walkthrough.md). Hogy ez a vezetéken hogyan néz ki (az új protokollon nincs szerver által indított kérés, csak `"resultType": "input_required"` eredmény és a kliens újrapróbálkozása), azt a [07](lessons/07-json-message-types.md) mutatja meg a lehallgatott forgalommal.

## Tanmenet

Állapot: ✅ kész, ⏳ folyamatban, üres: még nem kezdtem el. A címek a kurzus eredeti angol címei.

| # | Lecke | Állapot | Jegyzet |
|---|---|---|---|
| 1 | Sampling | ✅ | [01](lessons/01-sampling.md) |
| 2 | Sampling walkthrough | ✅ | [02](lessons/02-sampling-walkthrough.md) |
| 3 | Log and progress notifications | ✅ | [03](lessons/03-log-and-progress-notifications.md) |
| 4 | Notifications walkthrough | ✅ | [04](lessons/04-notifications-walkthrough.md) |
| 5 | Roots | ✅ | [05](lessons/05-roots.md) |
| 6 | Roots walkthrough | ✅ | [06](lessons/06-roots-walkthrough.md) |
| 7 | JSON message types | ✅ | [07](lessons/07-json-message-types.md) |
| 8 | The STDIO transport | ✅ | [08](lessons/08-the-stdio-transport.md) |
| 9 | The StreamableHTTP transport | ✅ | [09](lessons/09-the-streamablehttp-transport.md) |
| 10 | StreamableHTTP in depth | ✅ | [10](lessons/10-streamablehttp-in-depth.md) |
| 11 | State and the StreamableHTTP transport | | |
| – | Kvíz: Assessment on MCP concepts | | |
