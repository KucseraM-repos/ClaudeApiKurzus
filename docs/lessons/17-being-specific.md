# 17 – Being specific

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/being-specific
- **Típus:** technika-lecke (kb. 5 perc), a 15. lecke evaluátorával mérve.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/17-being-specific.cs`](code/17-being-specific.cs)
- **Eredmény:** [`code/17-eval-results-v2.json`](code/17-eval-results-v2.json), [`code/17-eval-results-v3.json`](code/17-eval-results-v3.json), [`code/17-eval-results-v4.json`](code/17-eval-results-v4.json)
- **HTML-riport:** [`code/17-report-v3.html`](code/17-report-v3.html), [`code/17-report-v4.html`](code/17-report-v4.html)
- **Állapot:** ✅ 2026-11-19, v2 4,7 → v3 7,3 (v4: 7,0)

## Miről szól

Ha nem mondjuk meg pontosan, mit várunk, a modell sokféle irányba elmehet. Egy „rövid történet” lehet 200 vagy 2000 szavas, egy vagy öt szereplővel. A konkrét prompt szűkíti a lehetőségeket, ettől a kimenet **egyenletesebb** és **jobb** lesz.

Kétféle konkrétság van, és a profi promptokban gyakran együtt szerepelnek:

| | Minőségi irányelvek | Folyamatlépések |
|---|---|---|
| Mit mond meg | Milyen legyen a kimenet: hossz, szerkezet, kötelező elemek, hangnem | Milyen lépésekben dolgozzon a modell a válasz előtt |
| Példa | „Legfeljebb 1000 szó, legyen benne egy mellékszereplő” | „Gyűjts három tehetséget, válaszd ki a legérdekesebbet, vázold a kulcsjelenetet” |
| Mikor | **Szinte mindig**, ez a biztonsági háló | Összetett feladatnál: hibakeresés, döntés, több szempont mérlegelése |

A kurzus az étrendhez hat irányelvet ad: pontos napi kalória; fehérje, zsír és szénhidrát; az étkezések időpontja; csak a megkötéseknek megfelelő ételek; adagok grammban; pénztárcabarát, ha szóba kerül. Ettől 3,92-ről 7,86-ra nőtt a pontszám. Folyamatlépéseket a kurzus az étrendhez nem ad, azokat egy értékesítési elemzés példáján mutatja be.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Egy új verzió: v2 + irányelvek | v2 újramérve, v3 = v2 + irányelvek, v4 = v3 + folyamatlépések | A v2 előző pontszámát nem vettem készpénznek. A v4 a második technikát is kipróbálja |
| A lépésekre nincs étrendes példa | Négy lépés: energiaigény → makrók → étkezések → összeadás és igazítás | A 16. leckében megmaradt hibát célozza: a napi kalória nem egyezett az étkezések összegével |
| Teljes prompt minden verzióban | Közös `BasePrompt` + verziónként hozzáadott blokk | Látszik, hogy verzióról verzióra pontosan mi változott |

## A kód lényege

```csharp
// 3. promptverzió: a v2 + minőségi irányelvek (a kurzus hat irányelve).
string prompt = $"""
    {BasePrompt(inputs)}

    Irányelvek:
    1. Add meg a pontos napi kalóriamennyiséget.
    2. Add meg a fehérje, a zsír és a szénhidrát mennyiségét.
    3. Add meg, mikor kell elfogyasztani az egyes étkezéseket.
    4. Csak olyan ételeket használj, amelyek megfelelnek a megkötéseknek.
    5. Minden adagot grammban adj meg.
    6. Ha a költségkeret szóba kerül, maradj pénztárcabarát.
    """;
```

A v4 ugyanez, és utána még:

```
Lépések:
1. Becsüld meg a sportoló napi energiaigényét a magassága, testsúlya és célja alapján, és ebből határozd meg a napi kalóriacélt.
2. Oszd fel a kalóriacélt fehérjére, zsírra és szénhidrátra a célnak megfelelően.
3. Állítsd össze az étkezéseket időpontokkal és grammra pontos adagokkal.
4. Add össze az étkezések kalóriáját és makrotápanyagait. Ha az összeg eltér a céltól, igazítsd az adagokat, amíg egyezik.
```

## Kimenet (rövidítve)

```
=== v2-egyertelmu ===
 5 pont, 3807 karakter,  5044 output token – vegetáriánus futó
 3 pont, 3648 karakter,  4489 output token – laktózérzékeny nő
 6 pont, 3527 karakter,  4259 output token – gluténmentes kosaras

=== v3-iranyelvek ===
 7 pont, 5491 karakter, 11573 output token
 8 pont, 5390 karakter,  8220 output token
 7 pont, 2497 karakter,  9363 output token

=== v4-iranyelvek-lepesek ===
 7 pont (CSONKA), 3902 karakter, 16000 output token
 7 pont, 4690 karakter, 11475 output token
 7 pont, 2845 karakter, 12566 output token

v2-egyertelmu: 4,7 / 10 (5, 3, 6)
v3-iranyelvek: 7,3 / 10 (7, 8, 7)
v4-iranyelvek-lepesek: 7,0 / 10 (7, 7, 7)

Tokenek: 37070 input, 98491 output
Kész: 177,2 másodperc.
```

Haiku 5.5 áron kb. 5,3 cent, a fejezet eddigi legdrágább futása. A költség szinte teljesen az output tokenekből jön.

## Az eredmény értelmezése

- **A v2 most 4,7 lett, a 16. leckében 7,0.** Ugyanaz a prompt, ugyanaz az adathalmaz. A különbség oka: a laktózérzékeny esetnél most ismét elmaradtak a pontos időpontok, így az eset legfeljebb 3 pontot kaphatott. A v2-nél tehát az időpontok megjelenése szerencse kérdése volt, nem a prompt garantálta.
- **A v3 legfőbb nyeresége az egyenletesség.** Mindhárom eset teljesítette a kötelező elemeket, a pontok 7 és 8 között vannak. Pontosan ezt ígéri a lecke: az irányelv kimondja, amit eddig a modellnek kellett kitalálnia (időpontok, grammok, makrók). A 7,3 közel van a kurzus 7,86-jához.
- **A v4 nem javított a pontszámon, viszont drágább lett.** Az átlaga 7,0, tehát a zajon belül egyezik a v3-mal. Közben a gondolkodás tovább nőtt: a válaszonkénti 8-11 ezer output token 11-16 ezerre emelkedett, és az egyik válasz a 16 000-es keretet is elérte.
- **A lépések látszanak a válaszban.** A v4 a kimenetbe is beírja a számítást (Mifflin–St Jeor-képlet, aktivitási szorzó, kalóriatöbblet), és ehhez a hiányzó adatokat feltételezi: „30 éves férfi”. A szempontok között tömörség is van, ezért ez inkább árt.
- **A kalóriaegyezés csak részben javult.** A pontozó a v4 első esetére azt írta, hogy a számítások konzisztensek, a többinél továbbra is talált eltérést. A modellalapú pontozó azonban maga sem megbízható számológép. Ezt valójában kóddal kellene mérni: strukturált kimenet számmezőkkel, és a kód adja össze (lásd [14](14-code-based-grading.md)).
- **Az adathalmaz hibája ismét előjött.** A laktózérzékeny esetnél a pontozó a „bemenetben nem szereplő nem és életkor feltételezését” rótta fel (v3), máskor az „átlagolt BMR” miatti túl magas kalóriacélt (v4). A nem és az életkor hiányzik a specifikációból (lásd [15](15-prompt-engineering.md)). Ezt a prompt nem tudja megoldani.
- **A tömörség továbbra sem javul.** Egyik irányelv sem szól a terjedelemről, a v3-válaszok inkább hosszabbak lettek (akár 5500 karakter).

## Amit magammal viszek

- **Minőségi irányelvek szinte mindig kellenek.** Ami kötelező a kimenetben, azt ki kell mondani, nem remélni. Az eval kötelező szempontjaiból egyenesen következnek a prompt irányelvei.
- **Egy futásból nem szabad javulást vagy romlást kihirdetni.** A v2 ugyanazzal a prompttal 7,0 és 4,7 lett. Három tesztesetnél egyetlen elbukott kötelező elem 2-3 ponttal mozdítja az átlagot.
- **Az egyenletesség is eredmény.** A v3 nemcsak az átlagban jobb: a legrosszabb esete is 7 pont, a v2-é 3 volt. Éles rendszernél a legrosszabb eset számít.
- **A folyamatlépések ára gondolkodó modellnél duplán jelentkezik.** Több gondolkodás és hosszabb látható kimenet. Itt nem hozott mérhető javulást, ezért összetett, valóban többlépéses feladatra tartogatom (hibakeresés, döntés, elemzés).
- **A számszerű helyességet kódnak kell ellenőriznie.** Se a promptbeli „add össze és igazítsd”, se a modellalapú pontozó nem ad garanciát.

## Buktatók

- **Csonka válasz 16 000 tokennél is:** a v4 egyik válasza elérte a keretet, a kimenet vége (a záró tippek) lemaradt. Az evaluátor jelezte, és a pontozó is levont érte. A keretet nem emeltem tovább, mert a v4-et a mérés alapján nem viszem tovább.
- **Hosszú futás:** 177 másodperc, mert a v3 és a v4 hívásai sokat gondolkodnak. A párhuzamosság (3) mellett ez elfogadható, nagyobb adathalmaznál viszont érdemes lehet streamingre váltani.

## Következő lépés

[18. lecke: Structure with XML tags](https://academy.claude.com/courses/building-with-the-claude-api/structure-with-xml-tags). A v3 lesz az alap, mert ugyanazt hozza, mint a v4, olcsóbban.
