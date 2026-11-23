# 31 – The web search tool

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/the-web-search-tool
- **Típus:** kódos lecke (kb. 7 perc), az első szerveroldali eszköz, a 4. fejezet utolsó leckéje.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/31-the-web-search-tool.cs`](code/31-the-web-search-tool.cs)
- **A hívási réteg (bővítve):** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs), pillanatkép: [`code/31-ClaudeChat.cs`](code/31-ClaudeChat.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

A Claude-nak van **beépített webes keresője**. A szövegszerkesztővel (30. lecke) szemben itt **a megvalósítás sem a miénk**: a keresést az Anthropic szervere futtatja, és a találatokat is ő adja a modellnek. Nekünk csak a sémát kell megadnunk:

```python
web_search_schema = {"type": "web_search_20250305", "name": "web_search", "max_uses": 5}
```

- **`max_uses`:** legfeljebb ennyi keresést indíthat a modell egy kérésen belül. A modell a találatok alapján új keresést is indíthat, ez a felső korlát.
- **`allowed_domains`:** csak a megadott domainekről jöhet találat. A kurzus példája: edzéstanácsnál csak a `nih.gov` (PubMed), hogy tudományos forrás legyen, ne blogbejegyzés.
- **Előfeltétel:** a szervezetnek engedélyeznie kell a webes keresést a konzolon (https://platform.claude.com/settings/capabilities).

A válasz blokkjai és a megjelenítésük:

| Blokk | Tartalom | Megjelenítés a felületen |
|---|---|---|
| `text` | a modell szövege | normál szövegként |
| `server_tool_use` | a pontos keresőkifejezés | (mit keresett a modell) |
| `web_search_tool_result` | a találatok listája (`web_search_result`: cím, URL, oldal kora) | forráslista a válasz fölött |
| `citations` a `text` blokkon | az idézett szövegrész, a forrás címe és URL-je | a szövegben, hivatkozásként |

Mire jó? Friss eseményekre, a tanítóadatokban nem szereplő szakinformációra, tények ellenőrzésére és hiteles forrás keresésére.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `{"type": "web_search_20250305", "name": "web_search", "max_uses": 5}` | `new ToolUnion(new WebSearchTool20250305 { MaxUses = 5 })` | A típus és a név magától beállítódik. A `ToolUnion`-ba csomagolást a dokumentáció kifejezetten ajánlja |
| `"allowed_domains": ["nih.gov"]` | `AllowedDomains = ["nih.gov"]` | Van `BlockedDomains` és `UserLocation` is |
| `web_search_20250305` | Ugyanez | Az újabb `web_search_20260209` (dinamikus szűrés: a modell kóddal szűri a találatokat) csak az Opus/Sonnet/Fable modelleken érhető el, a Haiku 5.5-ön nem |
| A blokkok kiírása a notebookban | `TryPickServerToolUse`, `TryPickWebSearchToolResult`, `TextBlock.Citations` → `TryPickCitationsWebSearchResultLocation` | A C#-ban minden blokk uniótípus |
| `messages.append(response.content)` | A `ClaudeChat.ToParams` kiegészítve a `server_tool_use` és a `web_search_tool_result` blokkal | Eddig ismeretlen blokknál kivételt dobott. C#-ban nincs `.ToParam()` |
| (nincs a leckében) | `pause_turn` kezelése a `RunConversationAsync` ciklusban | Lásd lent |

## A kód lényege

**A séma:** két változat, egy általános és egy `nih.gov`-ra szűkített.

```csharp
ToolUnion webSearch = new(new WebSearchTool20250305 { MaxUses = 5 });
ToolUnion nihSearch = new(new WebSearchTool20250305 { MaxUses = 5, AllowedDomains = ["nih.gov"] });
```

**A blokkok bejárása:** a válasz sorrendjében. A keresés és a találatai a szöveg előtt állnak, a hivatkozások a szövegblokkokon vannak.

```csharp
if (block.TryPickServerToolUse(out _))
    query = block.Json.GetProperty("input").GetProperty("query").GetString();
else if (block.TryPickWebSearchToolResult(out WebSearchToolResultBlock? result))
{
    if (result.Content.TryPickWebSearchResultBlocks(out IReadOnlyList<WebSearchResultBlock>? hits)) …  // Title, Url, PageAge
    else if (result.Content.TryPickError(out WebSearchToolResultError? error)) …                        // ErrorCode
}
else if (block.TryPickText(out TextBlock? text))
    foreach (TextCitation citation in text.Citations ?? [])
        if (citation.TryPickCitationsWebSearchResultLocation(out var location)) …                      // Url, Title, CitedText
```

A hivatkozást a szövegrész után `[n]` jelöli. Az `n` a forrás sorszáma (URL szerint egyszer számozva), a végén pedig ott a forráslista az idézett szöveggel. Ez a lecke „hivatkozás a szövegben, forráslista külön” megjelenítése konzolra fordítva.

**Visszaküldés a következő körben (`ClaudeChat.ToParams`).** A szerveroldali blokkokat a válasz nyers JSON-jából építem újra, változtatás nélkül:

```csharp
else if (block.TryPickServerToolUse(out _))
    blocks.Add(ServerToolUseBlockParam.FromRawUnchecked(Raw(block)));
else if (block.TryPickWebSearchToolResult(out _))
    blocks.Add(WebSearchToolResultBlockParam.FromRawUnchecked(Raw(block)));
```

Ennek oka, hogy a találatokban titkosított tartalom (`encrypted_content`), a hivatkozásokban titkosított index (`encrypted_index`) van. Ezeket a modell csak akkor tudja a következő körben használni, ha betű szerint visszakapja őket. A hivatkozásos szövegblokk ugyanígy megy vissza, a `citations` mezővel együtt.

**`pause_turn`:** a szerver a saját eszközciklusát (keresés → olvasás → újabb keresés) egy korlátnál megszakíthatja. Ilyenkor a `StopReason` értéke `pause_turn`. Nincs eszköz, amit le kellene futtatnunk: az előzményt változatlanul újra kell küldeni, és a szerver ott folytatja. „Folytasd” üzenetet nem szabad hozzáfűzni. A `RunConversationAsync` mostantól ezt is kezeli:

```csharp
if (response.StopReason != StopReason.ToolUse && response.StopReason != StopReason.PauseTurn)
    return response;
…
if (response.StopReason == StopReason.ToolUse)
    AddUserMessage(messages, await RunToolsAsync(response, runTool, onToolResult));
```

A futásban nem jött elő (legfeljebb 2 keresés volt egy kérésben), de egy kutatós feladatnál előfordulhat.

**A három kérdés:**

1. Friss információ („Mi a .NET legfrissebb stabil kiadása…?”), majd egy követő kérdés ugyanabban a beszélgetésben. Ez a visszaküldést teszteli.
2. A kurzus példája: térdartrózis elleni gyakorlatok, csak `nih.gov`-ról.
3. Keresés nélkül is megválaszolható kérdés (C# `record` és `class`): eldönti-e a modell, hogy nem kell keresnie?

## Kimenet

Rövidítve (a teljes válaszok a futtatáskor láthatók):

```text
> Mi a .NET legfrissebb stabil kiadása, mikor jelent meg, és mi a három legfontosabb újdonsága? Röviden.
   válasz: StopReason "end_turn", 20976 input / 1122 output token, 2 keresés
   blokkok: thinking, server_tool_use, server_tool_use, web_search_tool_result, web_search_tool_result, thinking, text, text(1 hiv.), text, …
   keresés: „.NET 11 general availability release”
   keresés: „.NET latest stable release new features”
   találatok (9):
     - .NET 11 - Release · dotnet/core · Discussion #10711 · GitHub (github.com)
     - What's new in .NET 11 (learn.microsoft.com, 11 days ago)
     - Windows 11 (en.wikipedia.org)
     - Android 11 (en.wikipedia.org)
     …
   találatok (9):
     - Announcing .NET 11 - .NET Blog (devblogs.microsoft.com, 13 days ago)
     …

A legfrissebb stabil kiadás a **.NET 11**, amely 2026. november 10-én jelent meg. Ez egy STS (Standard Term Support) kiadás, …
1. **C# 15:** … union típusokat és zárt hierarchiákat[1] vezet be …
3. **ASP.NET Core:** … aszinkron validáció, az OpenAPI 3.2 támogatása, … Blazor és a SignalR …[2]

Források:
   [1] .NET 11 Is Here: What Stands Out in Microsoft's Latest Release - AVIBE – https://www.avibeweb.com/blog/dot-net-11-whats-new/
   [2] Announcing .NET 11 - .NET Blog – https://devblogs.microsoft.com/dotnet/announcing-dotnet-11/

> És meddig kap támogatást ez a verzió?
   válasz: StopReason "end_turn", 19005 input / 582 output token, 0 keresés
   blokkok: thinking, text, text(1 hiv.), text, text(1 hiv.), …

A .NET 11 támogatása 2028. november 14-ig tart. …[1]
Egy másik forrás szerint a támogatás 2028. november 9-ig[2] tart, de a hivatalos dokumentáció a 14-es dátumot adja meg …

Források:
   [1] .NET and .NET Core official support policy – https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
   [2] .NET 11 — What's New: Features, Performance & Migration – https://redcoretechnologies.com/pages/dotnet-11.html
   [3] .NET release dates and end of support (all versions) – https://dotnetbrief.com/dotnet-versions/

> Milyen gyakorlatok a leghatékonyabbak térdartrózis okozta fájdalom csökkentésére? Röviden, pontokba szedve.
   válasz: StopReason "end_turn", 13602 input / 1626 output token, 1 keresés
   keresés: „knee osteoarthritis exercises pain reduction evidence”
   találatok (10): pmc.ncbi.nlm.nih.gov, pubmed.ncbi.nlm.nih.gov, www.ncbi.nlm.nih.gov, clinicaltrials.gov …

- **Aerob mozgás (séta, kerékpár, úszás):** … a legjobb választás a fájdalom, a funkció és a járás javítására[1] …
- **Combizom-erősítés:** … a leghatékonyabb a fájdalom és a reggeli merevség csökkentésére[2] …
…
Források: [1]–[6] PMC és PubMed cikkek (hálózati metaanalízis, randomizált vizsgálat, Cochrane-áttekintések)

> Mi a különbség a C# record és class között? Két mondatban.
   válasz: StopReason "end_turn", 2846 input / 379 output token, 0 keresés
   blokkok: thinking, text

Összesen: 56429 input / 3709 output token, 3 keresés
Költség: tokenek 0,75 cent + keresések 3,00 cent (10 USD / 1000 keresés)
```

## Az eredmény értelmezése

- **A modell maga dönti el, mikor keres.** A friss témára azonnal keresett, a C#-os kérdésre egyszer sem. A szerveroldali eszköz ugyanúgy a modell döntése, mint a saját eszközeink.
- **Párhuzamos keresés.** Az első kérdésnél egy válaszon belül két keresést indított (egy pontosat és egy általánosabbat), utána jött a két találati blokk. Ez a 28. lecke párhuzamos eszközhívásának szerveroldali megfelelője, csak itt a szerver futtatja őket.
- **A találatok között zaj is van** („Windows 11”, „Android 11” a „.NET 11” keresésre). A modell ezeket nem használta fel, a hivatkozások a Microsoft blogjára és a támogatási szabályzatra mutatnak. Az újabb, dinamikus szűrésű változat pont ezt a szűrést végezné el kóddal, még mielőtt a találatok a kontextusba kerülnek.
- **A követő kérdés keresés nélkül, az előző kör találataiból hivatkozott** (0 keresés, de 3 hivatkozás, mind az első kör találati listájából). Ez igazolja, hogy a nyers JSON-ból visszaküldött titkosított tartalom működik.
- **A modell jelezte a források ellentmondását.** Az egyik oldal szerint a támogatás 2028. november 9-ig tart, a hivatalos szabályzat szerint november 14-ig. A modell a hivatalosat választotta, és ezt meg is indokolta. A hivatkozásoknak pont ez az értelme: a felhasználó ellenőrizheti, honnan jön az állítás.
- **A domainkorlátozás működött.** Minden találat a `nih.gov` alá esett (`pmc.ncbi.nlm.nih.gov`, `pubmed.ncbi.nlm.nih.gov`), a `clinicaltrials.gov` kivételével. Az a NIH (National Library of Medicine) oldala, de nem a `nih.gov` aldomainje. A hivatkozott hat forrás mind PMC- vagy PubMed-cikk volt. A „page_age” mezőből látszik, hogy több cikk 10–18 éves: a domainkorlátozás a forrás hitelességét adja meg, a frissességét nem.
- **Nem minden állításhoz van hivatkozás.** Az első válaszban a „2028. november 14.” dátum hivatkozás nélkül szerepel (a találatokban benne volt). A hivatkozás a modell döntése, nem garancia arra, hogy minden mondat mögött forrás áll.
- **A keresés drága, főleg a kontextus miatt.**
  - Egy keresés 1 cent, ez a Haiku 5.5 mellett a költség nagy része (3 cent a 0,75 cent tokenköltség mellett).
  - A találatok szövege input tokenként a kontextusba kerül: az első kérdés 21 ezer input token volt.
  - A követő kérdés keresés nélkül is 19 ezer tokenbe került, mert a teljes előzményt a találatokkal együtt újra elküldtük.
  - Már az eszköz megléte is kb. 2800 input token. A C#-os kérdés, keresés nélkül, ennyibe került. A szövegszerkesztőnél ez kb. 1300 volt.

## Amit magammal viszek

- **Három szint:**
  - saját eszköz: a séma és a megvalósítás is a miénk (22–29. lecke);
  - beépített kliensoldali eszköz: a séma beépített, a megvalósítás a miénk (30. lecke, szövegszerkesztő);
  - szerveroldali eszköz: semmit nem kell megvalósítanunk, és `tool_result`-ot sem küldünk (31. lecke, webes keresés).
- **A szerveroldali blokkokat is vissza kell küldeni, változatlanul.** A titkosított mezők miatt a nyers JSON a legbiztosabb forrás.
- **`pause_turn`:** a ciklusnak ismernie kell. Újraküldés, extra üzenet nélkül.
- **Hiteles forrás = `allowed_domains`.** Az aldomainekre is vonatkozik, de a régi cikkeket nem szűri ki.
- **A költséget a kereséshez kell igazítani:** a `max_uses` és a beszélgetés hossza (a találatok minden körben újra mennek) a két fő tényező.

## Buktatók

- **Az eszközváltozat modellfüggő.** A `web_search_20260209` a Haiku 5.5-ön nem érhető el, ezért a kurzus 20250305-ös változatát használtam. Nagyobb modellen az újabb változat a jobb választás.
- **A `ToParams` eddig kivételt dobott az ismeretlen blokkra.** Ez szándékos volt (csendben elhagyni rosszabb), és itt be is vált: az új blokktípusoknál kiderült, hogy bővíteni kell. A `FromRawUnchecked` a nyers JSON-ból építi fel a kérésoldali blokkot, így a titkosított mezők is átmennek.
- **A forráslistában forrásonként csak az első idézet látszik.** Ugyanarra az URL-re több hivatkozás is mutathat, más-más idézett szöveggel. Egy valódi felületen hivatkozásonként kellene megjeleníteni.
- **API-kulcs a Bash-ban:** a Git Bash folyamat nem látta a `setx`-szel beállított felhasználói változót, ezért PowerShellből futtattam (`[Environment]::GetEnvironmentVariable('ANTHROPIC_API_KEY','User')`).
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[Kvíz: Quiz on tool use with Claude](https://academy.claude.com/courses/building-with-the-claude-api/quiz-on-tool-use-with-claude). Utána az 5. fejezet: [32. lecke: Introducing Retrieval Augmented Generation](https://academy.claude.com/courses/building-with-the-claude-api/introducing-retrieval-augmented-generation).
