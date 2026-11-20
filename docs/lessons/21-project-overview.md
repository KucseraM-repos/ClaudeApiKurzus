# 21 – Project overview

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/project-overview
- **Típus:** elméleti (kb. 2 perc), a 4. fejezet mintaprojektjének bemutatása.
- **Próba a korlátokra:** [`code/21-limitations-probe.cs`](code/21-limitations-probe.cs) (.NET 10 fájlalapú alkalmazás, `dotnet run 21-limitations-probe.cs`)
- **Állapot:** ✅ 2026-11-20

## Miről szól

A fejezetben egy **emlékeztető-beállító** asszisztenst építünk. A cél: ha azt mondom, hogy „Állíts be emlékeztetőt a fogorvosi időpontomra, jövő csütörtök után egy héttel lesz”, akkor a modell válasza „Rendben, emlékeztetni foglak” legyen, és az emlékeztető tényleg létre is jöjjön.

Ez egyszerűnek hangzik, de a lecke szerint három korlátba ütközik:

1. **Korlátozott időérzék:** a modell (a lecke szerint) ismeri a mai dátumot, de a pontos időt nem.
2. **Dátumszámolás:** az időtartam hozzáadása nem mindig megy jól, főleg sok nappal előre.
3. **Nincs emlékeztető-képesség:** a modellnek nincs saját mechanizmusa emlékeztető beállítására.

Mindhárom hiányt egy-egy eszköz pótolja:

| Eszköz | Mit pótol |
|---|---|
| Aktuális dátum és idő lekérése | az időérzéket |
| Időtartam hozzáadása egy dátumhoz | a megbízható dátumszámolást |
| Emlékeztető beállítása | a hiányzó képességet |

Az eszközök egyenként készülnek, a legegyszerűbbel kezdve. A fejezet végére a modell a három eszköz kombinálásával kezeli az olyan kéréseket, mint az „emlékeztess egy hét múlva”.

A lecke alapelve: **ha a modellnek korlátja van, eszközzel bővítjük a képességét, nem prompttal próbáljuk kerülgetni.**

## Próba: tényleg megvannak-e a korlátok?

Három kérdést tettem fel a Haiku 5.5-nek eszközök és system prompt nélkül:

```
> Milyen nap van ma, és pontosan hány óra?
Sajnos nincs hozzáférésem a valós idejű órához vagy naptárhoz, ezért nem tudom
megmondani, milyen nap van ma, és hány óra van pontosan. [...]

> Milyen dátum lesz 2026. november 20. után 137 nappal? Csak a dátumot írd le.
2027. április 6.

> Állíts be egy emlékeztetőt a fogorvosi időpontomra. Jövő csütörtök után egy héttel lesz.
Sajnos nem tudok emlékeztetőt beállítani, mert nincs hozzáférésem a naptáradhoz vagy
az eszközödhöz. [...] A „jövő csütörtök után egy hét” pontos dátumához tudnom kell,
hogy melyik napon vagy most. [...]
```

A helyes válasz a 2. kérdésre (C#-ban számolva): 2027. 04. 06. A teljes próba kb. 130 input és 1000 output token, kb. 0,05 cent.

| Állítás a leckében | Amit a próba mutatott |
|---|---|
| A modell ismeri a dátumot, csak az időt nem | **A dátumot sem tudja.** Az API-n át a modell csak a tanítási időszakát ismeri. A claude.ai és a Claude Code a mai dátumot a system promptba teszi, ezért tűnik úgy, hogy tudja. Saját alkalmazásban ezt nekünk kell megadni, akár system promptban, akár eszközzel |
| A dátumszámolás nem mindig megy jól | Most jól számolt (gondolkodással, 254 output token). Egy minta nem bizonyítja, hogy mindig jó, és a gondolkodás tokenjei minden számolásnál fizetősek. A `DateOnly.AddDays` determinisztikus és ingyenes |
| Nincs emlékeztető-képesség | Igaz, és a modell ezt őszintén megmondja. Nem állítja, hogy beállította, és jól látja, hogy a relatív dátumhoz a mai nap kell |

## A C#-os terv

A lecke még nem ad kódot, a függvények a 22. leckében jönnek. Amit .NET-ben eleve másképp vagy alaposabban csinálnék:

- **Idő forrása: `TimeProvider`.** A .NET 8 óta ez az idő absztrakciója. Ha az eszköz `TimeProvider`-t kap (DI-ból), a tesztben `FakeTimeProvider`-rel (`Microsoft.Extensions.TimeProvider.Testing`) fix idő adható, és a modell válasza is reprodukálható.
- **Időzóna: `Europe/Budapest`.** Az aktuális idő `DateTimeOffset`-ként, eltolással együtt menjen a modellnek (ISO 8601), a hét napjával együtt. A „jövő csütörtök” értelmezéséhez a modellnek tudnia kell, ma milyen nap van.
- **Időtartam hozzáadása faliórában, nem abszolút időben.** A „jövő hét ugyanekkor” a helyi idő szerint értendő. A `DateTimeOffset.AddDays(7)` megtartja az eltolást, ezért a nyári időszámítás váltásán (2027. március 28.) átlépve egy órát téved: 10:00 helyett 11:00 lesz helyi időben. Helyesen: a helyi `DateTime`-hoz adjuk hozzá, majd a `TimeZoneInfo` alapján újra meghatározzuk az eltolást. Hónapnál a `AddMonths` hónap végére igazít (január 31. + 1 hónap = február 28.), ezt a szabályt az eszköz leírásában is érdemes kimondani.
- **Emlékeztető: memóriabeli tároló.** A kurzus célja a tool use, nem a perzisztencia. Egy `List<Reminder>` és egy konzolkiírás elég, a valódi ütemezés (pl. Quartz, Hangfire) itt túlzás lenne.
- **Elhelyezés:** a `ClaudeApiKurzus` projektben, egy új `Tools/` mappában, a `Claude/ClaudeChat.cs` mellett. Az evaluátor (`Evaluation/`) marad, a `Program.cs` a 4. fejezet leckéit futtatja. A végleges szerkezetet a 22. lecke függvényeihez igazítom.

## Amit magammal viszek

- **A kurzusállítást is érdemes kipróbálni.** A „Claude ismeri a mai dátumot” a chat-felületre igaz, az API-ra nem. Egy háromkérdéses próba fillérekbe került, és pontosította a képet.
- **A determinisztikus feladat kódba való.** Ugyanaz a tanulság, mint a 14. és a 17. leckében (kódos ellenőrzés, kalóriaösszegek): ami kiszámolható, azt ne a modell becsülje.
- **A modell jól jelzi, mi hiányzik neki.** A harmadik válaszban magától kimondta, hogy a mai dátum kell. Pontosan erre lesz az első eszköz.
- **.NET 10 fájlalapú alkalmazás gyors kísérletekhez.** Egyetlen `.cs` fájl `#:package` direktívával, projekt nélkül. A `Program.cs`-t így nem kellett egy mellékes próba miatt átírni.

## Buktatók

- **A fájlalapú alkalmazás alapból AOT-módban fut.** A `dotnet run fajl.cs` alapértelmezése `PublishAot=true`, ami kikapcsolja a reflexiós `System.Text.Json`-t. Az Anthropic SDK erre épít, ezért az első futás `InvalidOperationException`-nel állt le („Reflection-based serialization has been disabled”). Megoldás: `#:property PublishAot=false` a fájl elején.
- **Smart App Control:** a fájlalapú alkalmazást elsőre nem tiltotta le.

## Következő lépés

[22. lecke: Tool functions](https://academy.claude.com/courses/building-with-the-claude-api/tool-functions).
