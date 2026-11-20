# 20 – Introducing tool use

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/introducing-tool-use
- **Típus:** elméleti, kód nélkül (kb. 2 perc). A 4. fejezet (Tool use with Claude) nyitóleckéje.
- **Állapot:** ✅ 2026-11-20

## Miről szól

A modell alapból csak azt tudja, ami a tanítóadatában volt. Aktuális adathoz (időjárás, árfolyam, adatbázis, belső rendszer) nem fér hozzá. Ha megkérdezik, milyen most az idő San Franciscóban, csak annyit tud mondani, hogy nincs friss időjárás-adata.

A **tool use** erre ad strukturált megoldást. A modell nem maga szerzi meg az adatot, hanem **kéri** tőlünk, és mi szerezzük meg. A folyamat négy lépés:

| # | Lépés | Ki csinálja |
|---|---|---|
| 1 | **Kezdő kérés:** a kérdés, és mellé a leírás, hogy milyen eszközökkel lehet külső adatot szerezni | az alkalmazásunk |
| 2 | **Eszközkérés:** a modell eldönti, hogy kell-e külső adat, és ha igen, megmondja, melyik eszközt hívná, milyen paraméterekkel | a modell |
| 3 | **Adatlekérés:** lefuttatjuk a saját kódunkat (API-hívás, adatbázis-lekérdezés), és megszerezzük az eredményt | az alkalmazásunk |
| 4 | **Végső válasz:** visszaküldjük az eredményt, és a modell a kérdésből és a friss adatból összeállítja a választ | a modell |

Az időjárásos példában: a kérdés mellé leírjuk, hogyan lehet időjárás-adatot kérni. A modell kéri San Francisco időjárását, a szerverünk meghívja az időjárás-API-t, visszaküldjük az eredményt, és a modell ebből válaszol.

A lecke szerint az előnyök:

- **valós idejű adat**, ami a tanításkor még nem létezett;
- **integráció külső rendszerekkel** (adatbázis, API, szolgáltatás);
- **dinamikus válasz** a legfrissebb adat alapján;
- **strukturált interakció:** a modell pontosan tudja, milyen adatot kérjen és hogyan.

## A fogalmak a C# SDK-ban

A 4. fejezet ezekre épül. A típusneveket a telepített `Anthropic` 13.9.0 csomagban ellenőriztem.

| Fogalom | Wire-formátum | C# (`Anthropic.Models.Messages`) |
|---|---|---|
| Eszköz definíciója | `tools: [{ name, description, input_schema }]` | `Tool` (`Name`, `Description`, `InputSchema`), a `MessageCreateParams.Tools` listában `ToolUnion`-ként |
| A modell eszközt kér | `stop_reason: "tool_use"` | `message.StopReason == StopReason.ToolUse` |
| Az eszközkérés blokkja | `{ type: "tool_use", id, name, input }` | `ToolUseBlock`; a `ContentBlock`-ból `TryPickToolUse(out ToolUseBlock? ...)` |
| Az eredmény visszaküldése | `{ type: "tool_result", tool_use_id, content, is_error }` | `ToolResultBlockParam` (`ToolUseID`, `Content`, `IsError`) egy user üzenetben |
| Melyik eszközt használja | `tool_choice` | `ToolChoiceAuto`, `ToolChoiceNone`, `ToolChoiceAny`, `ToolChoiceTool` (a kényszerített `Any` / `Tool` az Opus 5.5, a Sonnet 5.5 és a Fable 5.1/5.2 modelleken 400-at ad) |
| Egyszerre csak egy eszköz | `disable_parallel_tool_use` | `DisableParallelToolUse` |
| Automatikus ciklus | Python: `tool_runner` | `BetaToolRunner` (béta) |
| Microsoft.Extensions.AI | – | `ToolUnionAITool`: az SDK-ban van átjáró az `AITool` felé |

## Amit magammal viszek

- **A modell soha nem futtat semmit.** Csak kéri az eszközt, a végrehajtás a mi kódunkban történik. Ezért a jogosultság, a validálás és a naplózás is a mi felelősségünk: a modell által küldött paramétert ugyanúgy kell kezelni, mint egy felhasználói bemenetet.
- **Ez az, ami a MEAI alatt történik.** A címtisztítóban (`AddressAuditor2`) a `FunctionInvokingChatClient` ugyanezt a négy lépést futtatja automatikusan. A kurzusban most kézzel építem fel, hogy lássam, mi megy át a dróton, mint a natív SDK-nál általában.
- **Az eszköz eredménye adat, nem utasítás.** Ha egy API vagy egy dokumentum utasításnak látszó szöveget ad vissza, az a 18. leckében látott határolási kérdés, csak itt nagyobb a kockázat (prompt-injekció egy külső forrásból).
- **Ügynök = tool use + ciklus.** Ha a modell a válasz után újabb eszközt kérhet, és ez addig ismétlődik, amíg kész nincs, az már ügynök. Ezt a 26–27. lecke építi fel, a 9. fejezet pedig általánosítja.
- **A tool use költsége:** minden kör egy újabb API-hívás, és a teljes beszélgetés (az eszközdefiníciókkal és az eredményekkel együtt) újra inputként megy át. Hosszabb ciklusnál a prompt caching (6. fejezet) itt térül meg.

## Hogyan folytatódik a 4. fejezet C#-ban

| Lecke | Mit építünk | C#-os eszköz |
|---|---|---|
| 21. Project overview | A fejezet mintaprojektje | – |
| 22. Tool functions | Az eszközt megvalósító függvények | sima C# metódusok, `async` |
| 23. Tool schemas | Az eszközök JSON-sémája | `Tool` + `InputSchema` |
| 24. Handling message blocks | A válaszban vegyesen jön szöveg és eszközkérés | `ContentBlock.TryPickText` / `TryPickToolUse` |
| 25. Sending tool results | Az eredmény visszaküldése | `ToolResultBlockParam` |
| 26–27. Multi-turn conversations with tools | Ciklus, amíg a modell eszközt kér | `while (StopReason == StopReason.ToolUse)` |
| 28. Using multiple tools | Több eszköz, párhuzamos kérések | több `ToolResultBlockParam` egyetlen user üzenetben |
| 29. Fine grained tool calling | Az eszközparaméterek streamelése | streaming + `eager_input_streaming` |
| 30. The text edit tool | Az Anthropic által definiált szövegszerkesztő eszköz | a fájlkezelés a mi kódunk |
| 31. The web search tool | Szerveroldali webes keresés | `WebSearchTool...` (a Haiku 5.5-höz illő változatot ott ellenőrizni kell) |

A kézi ciklust építem fel előbb, mert a kurzus is így halad. A `BetaToolRunner` és a MEAI-s `IChatClient` változat a fejezet végén jöhet összehasonlításként.

## Következő lépés

[21. lecke: Project overview](https://academy.claude.com/courses/building-with-the-claude-api/project-overview).
