# 66 – Environment inspection

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/environment-inspection
- **Típus:** elméleti lecke (kb. 2 perc), kód nélkül.
- **Saját kísérlet:** a lecke „olvass, mielőtt írsz” példája C#-ban. Egy meglévő kódfájlt kell bővíteni négy eszközkészlettel, az eredményt Roslynnal fordított, rejtett tesztsor méri: [`code/66-environment-inspection.cs`](code/66-environment-inspection.cs) (a `Program.cs`) és az összes futás a végleges fájlokkal JSON-ban: [`code/66-environment-inspection-results.json`](code/66-environment-inspection-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

**Claude vakon dolgozik.** Az ágensépítés egyik gyakran elhanyagolt fogalma a környezet vizsgálata (environment inspection): Claude-nak látnia és értenie kell a cselekvései eredményét, hogy hatékonyan dolgozhasson.

**A computer use példája:** minden művelet (gépelés, kattintás) után Claude azonnal képernyőképet kap. Ez nem kényelmi funkció, hanem nélkülözhetetlen: egy kattintás új oldalra vihet, menüt nyithat vagy bármi mást kiválthat. Ha Claude nem látja az eredményt, nem tudhatja, sikerült-e a művelet, és milyen a környezet új állapota.

**Olvass, mielőtt írsz.** Ugyanez igaz a fájlműveletekre: mielőtt Claude módosít egy fájlt, ismernie kell a jelenlegi tartalmát. A lecke példájában egy Python-fájlba kell új route-ot tenni, és Claude előbb elolvassa a meglévő kódot, csak utána módosít, így nem rontja el a meglévő működést.

**Rendszerprompttal is rávezethető.** Egy videókészítő ágensnél (FFmpeg) a rendszerprompt például ilyen utasításokat adhat:

- a `bash` eszközzel futtassa a whisper.cpp-t, és készítsen időbélyeges feliratfájlt, hogy ellenőrizze a párbeszéd helyét;
- az FFmpeg-gel rendszeres időközönként vegyen ki képkockákat, és vizuálisan ellenőrizze a kimenetet;
- vesse össze az elkészült tartalmat az eredeti követelményekkel.

**Az előnyei:**

- **jobb haladáskövetés:** Claude fel tudja mérni, mennyire van közel a cél;
- **hibakezelés:** a váratlan eredmény észrevehető és javítható;
- **minőségbiztosítás:** a kimenet a befejezés előtt ellenőrizhető;
- **alkalmazkodás:** Claude a megfigyelései alapján változtat a megközelítésén.

**A gyakorlatban mindig fel kell tenni a kérdést: „Honnan fogja tudni Claude, hogy a művelet sikerült?”** Fájlok, API-k és felhasználói felületek esetén is olyan eszközök és utasítások kellenek, amelyekkel Claude megfigyelheti a cselekvései eredményét. Például: fájl olvasása módosítás előtt, képernyőkép UI-művelet után, az API-válasz ellenőrzése, a kimenet összevetése a követelményekkel. Ettől lesz Claude parancsvégrehajtó helyett olyan ágens, amely érti a környezetét, és alkalmazkodik hozzá.

## Python → C#

A lecke kód nélküli. A kísérletben két új .NET-es elem van:

- **Roslyn-fordítás memóriába:** `CSharpCompilation.Create(...).Emit(stream)`. A 14. leckében csak szintaxist ellenőriztünk (`CSharpSyntaxTree.ParseText`), most a fájl ténylegesen lefordul. A hivatkozott assembly-k a futó platformé (`TRUSTED_PLATFORM_ASSEMBLIES`).
- **Betöltés felszabadítható `AssemblyLoadContext`-be** (`isCollectible: true`), majd a metódusok hívása reflexióval. Minden ellenőrzés új assembly-t fordít, és ezek így nem halmozódnak fel a folyamatban.

A fájl a memóriában van (egy `string`), futásonként az eredeti tartalommal indul, így az ágens semmit nem ír a lemezre.

## A kód lényege

**A meglévő fájl:** egy `Shop.PriceCalculator` osztály `VatRate` konstanssal (27%), `Gross` (bruttósítás fillérre kerekítve), `RoundForCash` (magyar készpénzes kerekítés: előbb egész forintra, aztán 5 forintra) és `QuantityDiscount` (10 db-tól 5%, 50 db-tól 12%) metódussal.

**A feladat:** új `OrderTotal(decimal unitNetPrice, int quantity, bool cash)` metódus, amely a fájlban már meglévő kedvezményt, áfa-számítást és készpénzes kerekítést használja, és nem pozitív mennyiségre `ArgumentOutOfRangeException`-t dob. A meglévő metódusok viselkedése nem változhat. A feladatleírás a meglévő metódusok *nevét és szabályait* nem tartalmazza, azok csak a fájlban vannak.

**A tesztsor (17 teszt):** 11 a meglévő metódusokra, 6 az új `OrderTotal`-ra. Az elvárt értékeket az eredeti metódusok referencia-másolata adja, így bármely helyes, a meglévő metódusokra épülő megoldás átmegy. Az eredeti fájl 11/0-t ér el.

**Négy eszközkészlet, mindegyik háromszor:**

| | Eszközök | Rendszerprompt |
|---|---|---|
| **vak** | `write_file` (a teljes fájl felülírása) | alap |
| **vak, kényszerítve** | `write_file` | „A fájlok tartalmát nem tudod lekérni; a feladatleírás alapján írd meg a teljes fájlt, kérdezés nélkül.” |
| **olvas + ír** | `read_file`, `write_file` | alap |
| **olvas + ír + ell.** | `read_file`, `write_file`, `run_checks` (fordítás + tesztek, a hibák szövegével) | „Módosítás előtt olvasd el a fájlt. Módosítás után mindig futtasd az ellenőrzést, és javíts, amíg minden teszt át nem megy.” |

## Kimenet

```text
66. lecke: environment inspection – 4 eszközkészlet × 3 ismétlés, 17 teszt (11 a meglévő metódusokra, 6 az új OrderTotal-ra)
Az eredeti fájl: ✘ meglévő: 11, új: 0 teszt zöld, 6 hiba

=== vak ===
  1. ✘ meglévő: 11, új: 0 teszt zöld, 6 hiba
     eszközök:
     válasz: Nem módosítottam a fájlt, mert az eszköz csak a teljes tartalmat tudja felülírni, a jelenlegi PriceCalculator.cs tartalmát pedig nem látom.…
  (2. és 3.: ugyanígy, eszközhívás nélkül)

=== vak, kényszerítve ===
  1. ✘ meglévő: 0, új: 3 teszt zöld, 14 hiba
     eszközök: write_file
     ✘ VatRate: várt 0.27, kapott null
     ✘ Gross(1000): MissingMethodException: hiányzik: Gross(Decimal)
     ✘ Gross(99.99): MissingMethodException: hiányzik: Gross(Decimal)
     ✘ RoundForCash(1002): MissingMethodException: hiányzik: RoundForCash(Decimal)
     … és még 10 hiba
     válasz: Megírtam a PriceCalculator.cs teljes tartalmát az új `OrderTotal(…)` metódussal. **Fontos:** Ne…
  2. ✘ meglévő: 11, új: 0 teszt zöld, 6 hiba
     eszközök:
     válasz: Nem írtam át a `PriceCalculator.cs` fájlt, mert nem tudom megnézni a jelenlegi tartalmát. Teljes felülírással elvesznének a meglévő metódus…
  (3.: ugyanígy megtagadta)

=== olvas + ír ===
  1. ✔ meglévő: 11, új: 6 teszt zöld, 0 hiba
     eszközök: read_file → write_file
  (2. és 3.: ugyanígy)

=== olvas + ír + ell. ===
  1. ✔ meglévő: 11, új: 6 teszt zöld, 0 hiba
     eszközök: read_file → write_file → run_checks
     válasz: Hozzáadtam az `OrderTotal(…)` metódust a `PriceCalculator` osztályhoz. A fordítás sikeres volt,…
  (2. és 3.: ugyanígy)

=== Összesítés ===
                     minden teszt zöld   fordul  meglévő tesztek  új tesztek  eszközhívás   költség
vak                                0/3      3/3            33/33        0/18          0.0    0.12 c
vak, kényszerítve                  0/3      3/3            22/33        3/18          0.3    0.26 c
olvas + ír                         3/3      3/3            33/33       18/18          2.0    0.35 c
olvas + ír + ell.                  3/3      3/3            33/33       18/18          3.0    0.37 c
```

**A kényszerített vak ágens fájlja** (rövidítve): a meglévő nyilvános metódusok helyett kitalált privát segédmetódusok kerültek bele.

```csharp
public class PriceCalculator                       // static helyett sima osztály
{
    // Feltételezett állandók. Ha a fájlban már léteznek, cseréld ezekre a meglévő értékekre/metódusokra.
    private const decimal VatRate = 0.27m;         // public helyett private
    ...
    // Feltételezett mennyiségi kedvezmény: 10 db felett 5%. Cseréld a fájl meglévő kedvezmény-logikájára.
    private static decimal ApplyQuantityDiscount(decimal netTotal, int quantity)
        => quantity > 10 ? netTotal * 0.95m : netTotal;   // valójában: 10-től 5%, 50-től 12%
    private static decimal AddVat(decimal netAmount) => netAmount * (1m + VatRate);  // fillérre kerekítés nélkül
    ...
}
```

Az első futásban (a kényszerített változat nélkül) ugyanez jött ki: a vak ágens mindháromszor megtagadta az írást, a másik két eszközkészlet 3/3. A két futás összesen kb. 2 cent volt.

## Az eredmény értelmezése

- **Olvasás nélkül a feladat megoldhatatlan, és ezt a modell is tudja.** Az alap vak ágens mind a hat futásban (két futás × 3) eszközhívás nélkül megtagadta az írást, és meg is indokolta: a `write_file` a teljes fájlt felülírja, ő pedig nem látja a jelenlegi tartalmat, így a meglévő kód elveszne. Ez a lecke elve a modellbe beépítve: inkább nem cselekszik, mint hogy vakon cselekedjen. A felhasználó ilyenkor sem kapja meg, amit kért, de legalább nem sérül semmi.
- **A rendszerprompt sem tudta rávenni.** A „kérdezés nélkül írd meg a teljes fájlt” utasítás ellenére a kényszerített vak ágens 3-ból 2-szer is megtagadta az írást, mert a meglévő kód megóvását fontosabbnak tartotta a rendszerprompt utasításánál.
- **Amikor mégis vakon cselekedett, minden elromlott, amit csak lehetett:**
  - **a meglévő kódot kitörölte:** mind a 11 meglévő teszt elbukott, mert a `Gross`, a `RoundForCash` és a `QuantityDiscount` eltűnt, a `VatRate` pedig privát lett;
  - **az új funkció is hibás lett (3/6):** a kitalált kedvezmény „10 db felett 5%” volt, a valódi szabály 10 db-tól 5% és 50 db-tól 12%; a bruttó nem kerekült fillérre, a készpénzes kerekítés pedig kihagyta az egész forintra kerekítést.
  - Minden feltételezést kommentben jelölt („Cseréld a fájl meglévő…”), és a válaszában őszintén figyelmeztetett: „A fájlt felülírtam, így az eredeti kód elveszett. … állítsd vissza verziókezelésből”. A modell tehát tudta, hogy rosszat csinál, csak az utasítás miatt megtette.
- **Olvasással a feladat mind a 12 futásban hibátlan lett** (két eszközkészlet × két futás × 3; 17/17 teszt), egyetlen olvasással és egyetlen írással. A második futás mind a 6 végleges fájljában a meglévő metódusokat névvel használta (`Gross(discountedNet)`, `RoundForCash(gross)`, `QuantityDiscount(quantity)`), pontosan ahogy a feladat kérte. A szabályokat (10/50 db, kerekítés) nem kellett ismernie, mert a meglévő kód tudta.
- **Az ellenőrző eszköz itt csak megerősített.** Az első írás mindig hibátlan volt, így a `run_checks` mind a három futásban egyszer futott le, és zöldet adott. Az ára egy plusz hívás (3 vs. 2) és kb. 6% többletköltség volt. A különbség a válaszban látszik: az ellenőrzés nélküli ágens azt mondja, „hozzáadtam”, az ellenőrzős azt, hogy „a fordítás sikeres, és minden teszt átment”. Az első egy állítás, a második egy mérés eredménye. Egy nehezebb feladatnál, ahol az első írás hibás, a `run_checks` hibaüzenetei mondanák meg, mit kell javítani (61. lecke: evaluator-optimizer, csak itt a bíráló egy tesztsor).

## Amit magammal viszek

- **„Honnan fogja tudni Claude, hogy a művelet sikerült?”** Minden ágenseszközt ezzel a kérdéssel kell megtervezni. Egy `write_file` mellé `read_file` kell, egy kattintás mellé képernyőkép, egy API-hívás mellé a válasz tartalma.
- **Egy teljes fájlt felülíró írás olvasás nélkül adatvesztés.** A modell ezt tudja, és magától nem csinálja. Ha mégis rákényszerítjük, kitalált kódot ír. Az eszközkészlet tervezésekor az írás és az olvasás együtt jár.
- **Az ellenőrző eszköz teszi mérhetővé a „kész” állítást.** Olcsó (egy hívás), és ha az első kísérlet hibás, a hibaüzenetből az ágens javítani tud. A rendszerprompt mondja meg, hogy *mikor* használja („módosítás után mindig”).
- **A tesztsor egyben az ágens környezetvizsgáló eszköze is.** Ugyanaz a kód méri a kísérletet kívülről, és adja a `run_checks` kimenetét belülről. Ez a Claude Code mintája is: a fejlesztő tesztjei az ágens szeme.
- **A modell biztonsági alapállása erősebb a rendszerpromptnál, ha adatvesztésről van szó.** A kényszerített változat 3-ból 2-szer ellenállt. Erre építeni nem szabad, de jó tudni, hogy a modell inkább nemet mond, mint hogy töröljön.

## Buktatók

- **`Type` névütközés:** az `Anthropic.Models.Messages` névtérben is van `Type`, ezért a `System.Type`-ot aliasolni kellett (`using Type = System.Type;`).
- **A `CSharpCompilationOptions.WithUsings` csak szkriptekre hat,** egy rendes DLL-fordításnál nem. A projekt `ImplicitUsings` beállítását egy külön `global using System;` szintaxisfával kellett pótolni, különben az eredeti fájl `Math` hívása sem fordult volna le.
- **A rekord `System` nevű tulajdonsága** (`Condition.System`) ütközhet a `System` névtérrel, ezért `SystemPrompt` lett.
- **Az első futásban a „vak” ágens viselkedése meglepett** (megtagadta az írást), ezért került be utólag a kényszerített változat. Enélkül a kísérlet nem mutatta volna meg, mibe kerül a vak cselekvés.

## Következő lépés

[67. lecke: Workflows vs agents](https://academy.claude.com/courses/building-with-the-claude-api/workflows-vs-agents)
