# 62 – Parallelization workflows

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/parallelization-workflows
- **Típus:** elméleti lecke (kb. 3 perc), kód nélkül.
- **Saját kísérlet:** a lecke anyagválasztó példája C#-ban, három megközelítés összevetésével: [`code/62-parallelization-workflows.cs`](code/62-parallelization-workflows.cs) (a `Program.cs`), [`code/62-Parallelization.cs`](code/62-Parallelization.cs) (az újrahasznosítható párhuzamos lépés, `Workflows/`) és az összes futás JSON-ban: [`code/62-parallelization-results.json`](code/62-parallelization-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

**A probléma: egy összetett, egyetlen prompt.** Egy anyagtervező alkalmazásba a felhasználó feltölti egy alkatrész képét, és ajánlást kap a legjobb anyagra. Az első ötlet: a képet elküldjük Claude-nak, és megkérdezzük, hogy fém, polimer, kerámia, kompozit, elasztomer vagy fa legyen-e.

- Ez működhet, de egyetlen kérésben sokat várunk Claude-tól. Anyagonkénti szempontok nélkül az eredmény kevésbé megbízható.
- Ha az összes anyag részletes szempontjait egyetlen hatalmas promptba tesszük, új gond jön: Claude-nak egyszerre kell sokféle szempontot mérlegelnie, ami zavart és gyengébb eredményt okozhat.

**A jobb megoldás: párhuzamosítás.** A feladatot több, egyidejű kérésre bontjuk, és mindegyik kérés egyetlen anyagtípusra koncentrál, saját szempontokkal:

1. Ugyanazt a képet egyszerre többször elküldjük Claude-nak.
2. Minden kérés egy anyag specializált szempontjait tartalmazza (fém, polimer, kerámia …).
3. Claude anyagonként, egymástól függetlenül értékeli az alkatrészt.
4. Az eredményeket összegyűjtjük, és egy **összegző (aggregáló) lépésnek** adjuk, amely összeveti őket, és meghozza a végső döntést.

**A minta szerkezete:**

- **Felbontás:** egy feladat több részfeladatra.
- **Párhuzamos futtatás:** a részfeladatok egyszerre futnak, így gyorsabb.
- **Összegzés:** a részeredményekből születik a végső döntés.
- **Az ágak nem kell, hogy egyformák legyenek:** mindegyiknek lehet saját promptja, eszközkészlete vagy értékelési szempontja.

**Az előnyei a lecke szerint:**

- **Fókuszált figyelem:** egyszerre egy szempont, alaposabb elemzés.
- **Könnyebb optimalizálás:** az egyes ágak promptjai külön tesztelhetők és javíthatók. Ha a fém-elemzés gyenge, csak azt kell átírni.
- **Skálázhatóság:** új anyag = egy új ág, a meglévő promptokhoz nem kell nyúlni.
- **Megbízhatóság:** kisebb terhelés a modellen, konzisztensebb eredmény.

**Mikor használjuk?** Ha egy összetett döntés független értékelésekre bontható: sok szempont, több opció összevetése, vagy különböző szakterületek. Minden ágnak önállóan kell tudnia futni, és külön részelemzést kell adnia a végső döntéshez.

## Python → C#

A lecke kód nélküli. A párhuzamosság C#-ban a `Task.WhenAll`: minden ág egy `Task`, és egyszerre indulnak. Ugyanezt csinálta a 3. fejezet evaluátora (`PromptEvaluator`) is, amely a teszteseteket egyszerre futtatta. A sebességkorlát (rate limit) miatt egy `SemaphoreSlim` szabja meg, hány ág futhat egyszerre. Pythonban ennek az `asyncio.gather` + `asyncio.Semaphore` felelne meg, vagy egy `ThreadPoolExecutor`.

A lecke képet küld. A kurzusban nincs letölthető alkatrészkép, ezért nálam szöveges alkatrészleírás megy. A minta szempontjából ez mindegy.

## A kód lényege

**A párhuzamos lépés (`Workflows/Parallelization.cs`)** ágazonosítók listáját és egy ágfuttató függvényt kap. Minden ág saját idejét is méri, így látszik, mennyit hoz a párhuzamosság:

```csharp
ParallelResult<string, Analysis> analyses =
    await Parallelization.RunAsync(materials, m => AnalyzeAsync(part, m));
// analyses.Branches: a bemeneti sorrendben; analyses.WallClock vs. analyses.SequentialTime
```

Az összegzés nincs benne, mert az többnyire egy újabb, feladatspecifikus modellhívás, és az a hívó dolga.

**A kísérlet:** hat alkatrész, mindegyikre egy általam várt anyagcsoport; a vágódeszkánál szándékosan nincs egyértelmű válasz. Három megközelítés, háromszor megismételve a konzisztencia miatt:

| | Megközelítés | Hívások alkatrészenként |
|---|---|---|
| **A** | Egyetlen egyszerű prompt, szempontok nélkül (a lecke „első ötlete”) | 1 |
| **B** | Egyetlen hosszú prompt mind a hat anyagcsoport szempontjaival | 1 |
| **C** | Hat párhuzamos, anyagcsoportonként specializált értékelés (1–10 pont, legjobb konkrét anyag, erősségek, gyengeségek), majd összegző hívás | 7 |

A döntések strukturált kimenettel jönnek, és az anyagcsoport `enum`, így a három megközelítés válaszai közvetlenül összevethetők.

## Kimenet

```text
=== 1. ismétlés ===
  Tömlőcsatlakozó    A: polimer ✔     B: polimer ✔     C: polimer ✔     |  3.3 s /  2.6 s /  8.2 s (C ágai: 6.0 s, egymás után 25.8 s lett volna)
                     C pontjai: fém 4, polimer 8, kerámia 2, kompozit 2, elasztomer 6, fa 1
  Hőelem-védőcső     A: kerámia ✔     B: kerámia ✔     C: kerámia ✔     |  2.2 s /  2.2 s /  7.5 s (C ágai: 5.4 s, egymás után 20.3 s lett volna)
                     C pontjai: fém 6, polimer 1, kerámia 9, kompozit 1, elasztomer 1, fa 1
  Motortartó betét   A: elasztomer ✔  B: elasztomer ✔  C: elasztomer ✔  |  2.2 s /  2.2 s /  8.0 s (C ágai: 5.7 s, egymás után 24.6 s lett volna)
                     C pontjai: fém 2, polimer 7, kerámia 2, kompozit 2, elasztomer 7, fa 1
  Versenyváz         A: kompozit ✔    B: kompozit ✔    C: kompozit ✔    |  2.1 s /  2.5 s /  9.9 s (C ágai: 7.0 s, egymás után 26.0 s lett volna)
                     C pontjai: fém 7, polimer 3, kerámia 2, kompozit 9, elasztomer 1, fa 2
  Váltó fogaskereke  A: fém ✔         B: fém ✔         C: fém ✔         |  2.1 s /  2.2 s /  6.2 s (C ágai: 3.8 s, egymás után 19.1 s lett volna)
                     C pontjai: fém 9, polimer 2, kerámia 2, kompozit 2, elasztomer 1, fa 1
  Vágódeszka         A: fa            B: fa            C: fa            |  1.9 s /  2.1 s /  5.9 s (C ágai: 3.7 s, egymás után 18.5 s lett volna)
                     C pontjai: fém 2, polimer 7, kerámia 2, kompozit 2, elasztomer 1, fa 9

(A 2. és a 3. ismétlés ugyanezeket a választásokat hozta.)

=== Összesítés ===
      találat  konzisztens  átlagidő  input tok.  output tok.    költség
A       15/15          6/6     2.2 s        8277         3264     0.25 c
B       15/15          6/6     2.3 s       38967         3924     0.59 c
C       15/15          6/6     7.8 s      154412        52523     4.17 c
C párhuzamos ágai átlagosan 5.5 s alatt futottak le; egymás után 22.9 s lett volna.
```

A teljes futás 18 alkatrészdöntés volt, 162 Haiku 5.5-hívással, összesen kb. 5 centért.

## Az eredmény értelmezése

- **Ezen a hat alkatrészen a párhuzamosítás semmit nem javított.** Mindhárom megközelítés 15/15-öt ért el, mindhárom ismétlésben ugyanazt választotta, és a vágódeszkára is egybehangzóan fát mondott. Ezek tankönyvi esetek: egy 1300 °C-os kemencealkatrész vagy egy rezgéscsillapító betét anyagát a Haiku 5.5 szempontlista nélkül is eltalálja. A lecke érve (fókusz, megbízhatóság) ott érvényesül, ahol az egyszerű prompt hibázik. Ilyen esetet ez a teszthalmaz nem tartalmazott.
- **Az ára viszont jól mérhető:** a C **kb. 17-szer drágább** volt az A-nál (4,17 vs. 0,25 cent), és **3,5-ször lassabb** (7,8 vs. 2,2 s). Hét hívás hét promptot jelent, és mind a hat ág külön gondolkodik (52 ezer output token, az A-nál 3 ezer). A B hosszú promptja csak az inputot növelte meg (kb. ötszörösére), a döntést nem változtatta meg.
- **A párhuzamosság maga jól működik:** a hat ág átlagosan 5,5 s alatt futott le, egymás után 22,9 s lett volna (kb. 4,2-szeres gyorsulás). Ez az ágak közti időnyereség, de a C így is lassabb, mint egyetlen hívás, mert a leglassabb ágra várunk, és utána jön még az összegző hívás.
- **Az ágak pontjai nincsenek közös skálán.** A motortartónál az 1. ismétlésben a polimer és az elasztomer is 7 pontot kapott. A „polimer” ág legjobb javaslata a HNBR volt, ami valójában elasztomer: az ág átnyúlt a szomszéd csoportba. Az összegző hívás jól döntött („a nagy rugalmas alakváltozás a lényeges”), de egy kódos `max(pont)` itt döntetlent adott volna. Minden ág a saját kis világában pontoz. A 2. és a 3. ismétlésben ugyanez 8 vs. 5 és 8 vs. 6 lett.
- **Ahol a C többet adott: a részletekben.** Minden ág konkrét anyagot nevez meg (99,7%-os Al₂O₃, 16MnCr5 cementált acél, HNBR/FKM, juhar), és erősségeket, gyengeségeket sorol. Ez egy anyagtervező alkalmazásban értékes kimenet akkor is, ha a fő döntés ugyanaz. A második legjobb opció is látszik a pontokból (fogaskeréknél semmi, vágódeszkánál polimer 7).

## Amit magammal viszek

- **Párhuzamosítás = felbontás + `Task.WhenAll` + összegzés.** Az ágak függetlenek, és lehetnek eltérők: más prompt, más eszközök, más modell.
- **Előbb mérni kell, és csak utána bontani.** Itt az egyszerű prompt is hibátlan volt, a párhuzamos változat pedig 17-szer drágább és lassabb. A minta akkor éri meg, ha az egyszerű prompt mérhetően hibázik (a 2. fejezet evaluátorával), vagy ha a részelemzések maguk is kellenek a kimenethez.
- **A párhuzamosság az ágak idejét rövidíti, nem az egész workflow-ét.** A teljes idő a leglassabb ág + az összegzés, ami mindig hosszabb egyetlen hívásnál.
- **Az összegzés legyen modell, ne `max(pont)`,** ha az ágak pontjai nincsenek közös skálán. Vagy az ágak kapjanak közös, abszolút pontozási útmutatót (mit jelent a 9 és mit a 3).
- **Az ágak határait ki kell mondani.** A „polimer” ág átvitte a HNBR-t az elasztomerek közül. Egy ág promptjának azt is meg kell mondania, mi *nem* tartozik hozzá.
- **A `SemaphoreSlim` korlát kell:** hat ág × hat alkatrész egyszerre már a sebességkorlátba ütközhet. Itt az alkatrészek egymás után mentek, az ágak egyszerre.

## Buktatók

- **A strukturált kimenetben az `enum` C#-ból az anonim típus `@enum` tulajdonságával adható meg** (`new { type = "string", @enum = materials }`). A `@` nélkül az `enum` kulcsszó miatt nem fordul le.
- **A pontos tesztesetekhez saját „elvárt” választ kellett adnom,** és ez az én mérnöki becslésem. Egy valódi kiértékeléshez szakértő által címkézett, nehezebb esetek kellenének.
- **A futás kb. 4 perc volt** (18 × kb. 12 s), ezért a háttérben futtattam, a kimenetet fájlba írva.

## Következő lépés

[63. lecke: Chaining workflows](https://academy.claude.com/courses/building-with-the-claude-api/chaining-workflows)
