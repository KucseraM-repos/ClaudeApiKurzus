# 19 – Providing examples

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/providing-examples
- **Típus:** technika-lecke (kb. 5 perc), a 15. lecke evaluátorával mérve. A 3. fejezet utolsó leckéje.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/19-providing-examples.cs`](code/19-providing-examples.cs)
- **A promptba tett példa:** [`code/19-meal-plan-example.md`](code/19-meal-plan-example.md)
- **Eredmény:** [`code/19-eval-results-v5.json`](code/19-eval-results-v5.json), [`code/19-eval-results-v6.json`](code/19-eval-results-v6.json), HTML-riport: [`code/19-report-v6.html`](code/19-report-v6.html)
- **Állapot:** ✅ 2026-11-19, v5 7,7 → v6 7,7, de a válaszok fele olyan hosszúak

## Miről szól

A példa megmutatja, amit szavakkal nehéz leírni. Ez a **one-shot** (egy példa) vagy **multi-shot** (több példa) promptolás: mintabemenet és ideális kimenet párok a promptban.

A lecke példája egy tweetek hangulatát osztályozó prompt, és az irónia a nehéz eset. A „Persze, ez volt a legjobb film a Plan 9 óta” elsőre pozitívnak tűnik, valójában negatív. Egy ironikus mintapéldával („Ó, pont egy késő esti járatkésés kellett! Kiváló!” → negatív) a modell megtanulja kezelni az ilyen eseteket.

Mikor hasznos a példa:

- szélső és határesetek kezelésére;
- összetett kimeneti formátum megmutatására (pl. egy konkrét JSON-szerkezet);
- a kívánt stílus vagy hangnem bemutatására;
- kétértelmű bemenetek kezelésére.

Multi-shot akkor kell, ha több különböző esetet vagy többféle jó választ kell lefedni.

**Honnan vegyünk példát?** Az eval legjobb pontszámú válaszaiból. Ezek megmutatják, hogyan néz ki a „tökéletes” kimenet az adott feladatnál.

Bevált gyakorlatok:

- a példát mindig XML-címkékbe tesszük (`<sample_input>`, `<ideal_output>`);
- kimondjuk, mit mutatunk („Íme egy mintabemenet és egy ideális válasz”);
- a leggyakoribb hibákat célzó példát választunk;
- **megindokoljuk, miért ideális a példa**, nem csak a párt adjuk meg;
- a példa a konkrét feladathoz kapcsolódjon.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Egy 10 pontos válasz az evalból | A 18. lecke 9 pontos válasza (v5, laktózérzékeny eset), a nem kért záró szakaszok nélkül | 10 pontos válasz nem volt. A levágott szakaszok (praktikumok, költség, orvosi figyelmeztetés) épp a nálunk leggyakoribb levonást okozták |
| `<sample_input>`, `<ideal_output>` | `<minta_bemenet>`, `<idealis_valasz>` | A többi címkénk is magyar, ékezet nélküli |
| A példa a promptba írva | `meal-plan-example.md` fájlból töltve | A hosszú példa nem a kódba való, így külön is szerkeszthető |
| Rövid indoklás | Négy szempont: tömörség, időpontok, grammok, az összegek egyezése, és a feltételezések kimondása | A korábbi leckékben ezeken bukott el vagy kapott levonást a modell |
| v6 a v5-re épül | v5 újramérve, v6 = v5 + példa | |

Mielőtt a példát betettem, kézzel ellenőriztem a számait: az étkezések összege 399 + 350 + 338 + 206 + 357 = 1650 kcal, pontosan a cél. A fehérje (104,8 g), a zsír (38,1 g) és a szénhidrát (230,6 g) is egyezik az összesítéssel. Egy hibás számú példa azt tanítaná, hogy a hibás szám elfogadható.

## A kód lényege

```csharp
string prompt = $"""
    Készíts egynapos étrendet a <sportolo_adatai> címkében leírt sportolónak, amely betartja az étrendi megkötéseit.

    <sportolo_adatai>
    ...
    </sportolo_adatai>

    {Guidelines}

    Íme egy mintabemenet és egy ideális válasz egy másik sportolóra:

    <minta_bemenet>
    - Magasság: 165 cm
    ...
    </minta_bemenet>

    <idealis_valasz>
    {mealPlanExample}
    </idealis_valasz>

    Ez a válasz azért ideális, mert tömör: csak a feltételezéseket, a napi összesítést és az étkezéseket
    tartalmazza, nem kért tanácsok nélkül. Minden étkezésnek pontos időpontja van, az adagok grammban szerepelnek,
    és az étkezések kalória- és makrotápanyag-értékeinek összege pontosan egyezik a napi összesítéssel.
    A hiányzó adatokat (nem, életkor, aktivitás) egy mondatban, feltételezésként mondja ki.
    A minta formáját kövesd, a tartalmat a <sportolo_adatai> alapján állítsd össze.
    """;
```

## Kimenet (rövidítve)

```
=== v5-xml ===
 7 pont, 4723 karakter, 15417 output token – vegetáriánus futó
 8 pont, 3956 karakter,  7278 output token – laktózérzékeny nő
 8 pont, 2684 karakter,  8601 output token – gluténmentes kosaras

=== v6-pelda ===
 7 pont, 2052 karakter, 10221 output token
 8 pont, 1573 karakter,  3567 output token
 8 pont, 1827 karakter,  8483 output token

v5-xml: 7,7 / 10 (7, 8, 8)
v6-pelda: 7,7 / 10 (7, 8, 8)

Tokenek: 25285 input, 64978 output
Kész: 132,4 másodperc.
```

Haiku 5.5 áron kb. 3,5 cent.

## Az eredmény értelmezése

- **A pontszám ugyanaz, a válasz mégis sokkal jobb.** A v6 válaszai átlagosan 1817 karakteresek, a v5-éi 3788-asak: 52%-kal rövidebbek. A tömörség eddig minden verzióban levonást okozott, a v6-nál a pontozó már egyszer sem rótta fel. Az output tokenek is 29%-kal csökkentek, vagyis a jobb válasz olcsóbb is.
- **A pontozó elérte a plafont, amit az adathalmaz hibája okoz.** A v6 mindhárom esetnél a nem és az életkor feltételezését rótta fel, ami a specifikációból hiányzik (lásd [15](15-prompt-engineering.md)). A példa ráadásul kifejezetten ezt tanítja: mondja ki a feltételezést. Amíg a bemenetből hiányzik a nem és az életkor, nagyjából 8 pont a felső határ. **Az eval itt nem a promptot méri, hanem a saját hiányosságát.**
- **A laktózérzékeny eset szennyezett.** A példa ebből az esetből jön, és meg is látszik rajta: a válasz 1573 karakteres, 3567 output tokennel. A modell lényegében a mintát igazította. Ezt az esetet nem lehet a technika mérésének tekinteni. A tisztességes összehasonlítást a másik két eset adja: ott 4723 → 2052 és 2684 → 1827 karakter, azonos pontszámmal.
- **A számolási hiba nem tűnt el teljesen.** A vegetáriánus esetnél a pontozó kb. 120 kcal eltérést talált a makrók és a kalóriaösszeg között. A gluténmentesnél viszont azt írta, hogy az összegek egyeznek. A példa segít, de garanciát nem ad.
- **A v5 stabil: 7,7 és 7,7.** Az irányelvek óta a futások közötti szórás jelentősen kisebb, mint a v2-nél volt.

## A 3. fejezet összesítése

| Verzió | Technika | Mérések | Kurzus |
|---|---|---|---|
| v1 | naiv kérdés | 3,0 · 2,3 · 3,0 | 2,32 |
| v2 | egyértelmű, cselekvő első sor | 7,0 · 4,7 | 3,92 |
| v3 | + minőségi irányelvek | 7,3 · 7,0 | 7,86 |
| v4 | + folyamatlépések | 7,0 | – |
| v5 | v3 + XML-címke | 7,7 · 7,7 | – |
| v6 | v5 + egy példa | 7,7 | – |

A legnagyobb hatású az **egyértelmű első sor** és az **irányelvek** volt, mert ezek tüntették el a kötelező elemek hiányát, ami 3 pontos plafont okozott. Az irányelvek a szórást is lecsökkentették. A példa a pontszámon nem látszott, de a válaszok minőségén és költségén igen.

## Amit magammal viszek

- **A példa formát tanít a leghatékonyabban.** Egy példa többet ért a tömörség érdekében, mint bármelyik eddigi irányelv. Amit szavakkal nehéz leírni (szerkezet, terjedelem, hangnem), azt meg kell mutatni.
- **A példát ellenőrizni és szerkeszteni kell.** Az eval legjobb válasza sem volt ideális: le kellett vágni a nem kért részeket, és ellenőrizni kellett a számokat. A példa a prompt része, tehát ugyanúgy kód, mint az utasítás.
- **A példa nem jöhet a tesztkészletből.** Ha mégis onnan jön, az az eset szennyezett, mint egy tanítóadat a tesztkészletben. Élesben a példát külön esetből érdemes venni, és a tesztkészletet ehhez igazítani.
- **Ha a pontszám nem mozdul, az eval is lehet a hibás.** A v6 a mért szempontok közül a tömörségben egyértelműen javított, a pontszám mégis maradt, mert az adathalmaz hiánya korlátozza. A következő lépés itt nem újabb prompttechnika lenne, hanem egy jobb eval: a nem és az életkor a bemenetekbe, a számok ellenőrzése kódba (strukturált kimenet + összeadás), a terjedelem kódos mérése.
- **A jobb prompt lehet olcsóbb is.** A v6 rövidebb kimenete kevesebb tokenbe került, pedig a prompt a példától jóval hosszabb lett. Az input token itt tizedannyiba kerül, mint az output.

## Buktatók

- **Smart App Control:** két egymás utáni build DLL-jét is letiltotta (0x800711C7). A harmadik, újabb kommentmódosítás utáni build elindult. A tiltás tényleg kiszámíthatatlan.
- **Szennyezett teszteset:** lásd fent. A kurzus ugyanígy az eval saját válaszából vesz példát, és erre nem hívja fel a figyelmet.

## Következő lépés

[Quiz on prompt engineering techniques](https://academy.claude.com/courses/building-with-the-claude-api/quiz-on-prompt-engineering-techniques), utána a 4. fejezet: [20. lecke: Introducing tool use](https://academy.claude.com/courses/building-with-the-claude-api/introducing-tool-use).
