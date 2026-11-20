# 18 – Structure with XML tags

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/structure-with-xml-tags
- **Típus:** technika-lecke (kb. 4 perc), a 15. lecke evaluátorával mérve.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/18-structure-with-xml-tags.cs`](code/18-structure-with-xml-tags.cs)
- **Eredmény:** [`code/18-eval-results-v3.json`](code/18-eval-results-v3.json), [`code/18-eval-results-v5.json`](code/18-eval-results-v5.json), HTML-riport: [`code/18-report-v5.html`](code/18-report-v5.html)
- **Állapot:** ✅ 2026-11-19, v3 7,0 → v5 7,7 (a zajon belül)

## Miről szól

Ha a promptba sok tartalom kerül, a modellnek nehéz eldönteni, mi az utasítás és mi az adat, és melyik szövegrész tartozik össze. Az XML-címkék egyszerű határolók:

- Egy 20 oldalas értékesítési adatsor `<sales_records>` címkében egyértelműen elválik az utasítástól.
- Kód és dokumentáció együtt: `<my_code>` és `<docs>` nélkül szinte lehetetlen megmondani, melyik melyik.

A címke neve **szabadon választható**, és minél beszédesebb, annál jobb: `<sales_records>` jobb, mint `<data>`.

Mikor érdemes használni:

- sok kontextus vagy adat kerül a promptba;
- különböző fajta tartalmak keverednek (kód, dokumentáció, adat);
- egyértelművé akarjuk tenni a tartalom határait;
- több változót illesztünk be egy összetett promptba.

Az étrendes példában a sportoló adatai kerülnek `<athlete_information>` címkébe. A lecke kifejezetten jelzi, hogy egyszerű promptnál **nem kell látványos javulásra számítani**, ezért pontszámot sem közöl. Az érték a prompt méretével és összetettségével nő.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `<athlete_information>`, előbb az adat, utána az utasítás | `<sportolo_adatai>`, az első sor marad utasítás, és a címkére hivatkozik | A 16. lecke szerint az első sor a legfontosabb, ezt nem bontottam meg. Egyszerre egy változtatás |
| Nincs pontszám | v3 újramérve, v5 = v3 + XML-címke | A v4 (folyamatlépések) nem javított, ezért a v3 az alap |
| Angol címkenév | Magyar, ékezet nélküli címkenév | A pontozó prompt is így használja (`<bemenetek>`, `<valasz>`) |
| – | Az irányelvek `Guidelines` konstansba kerültek | Látszik, hogy a v3 és a v5 csak a címkében tér el |

## A kód lényege

```csharp
// 5. promptverzió: a v3, de a sportoló adatai XML-címkében vannak, és az első sor erre hivatkozik.
string prompt = $"""
    Készíts egynapos étrendet a <sportolo_adatai> címkében leírt sportolónak, amely betartja az étrendi megkötéseit.

    <sportolo_adatai>
    - Magasság: {inputs["height"]}
    - Testsúly: {inputs["weight"]}
    - Cél: {inputs["goal"]}
    - Étrendi megkötések: {inputs["restrictions"]}
    </sportolo_adatai>

    {Guidelines}
    """;
```

## Kimenet (rövidítve)

```
=== v3-iranyelvek ===
 6 pont, 6512 karakter, 14056 output token – vegetáriánus futó
 7 pont, 3872 karakter,  8138 output token – laktózérzékeny nő
 8 pont, 4171 karakter,  7476 output token – gluténmentes kosaras

=== v5-xml ===
 7 pont, 5444 karakter, 14934 output token
 9 pont, 3412 karakter,  9085 output token
 7 pont, 4120 karakter,  9443 output token

v3-iranyelvek: 7,0 / 10 (6, 7, 8)
v5-xml: 7,7 / 10 (7, 9, 7)

Tokenek: 26789 input, 73999 output
Kész: 152,5 másodperc.
```

Haiku 5.5 áron kb. 4,0 cent.

## Az eredmény értelmezése

- **A +0,7 pont nem bizonyít javulást.** Esetenként +1, +2 és −1 pont: az egyik eset jobb lett, egy rosszabb. A v2 két futása között 2,3 pont volt a különbség, ehhez képest a 0,7 bőven belefér a zajba. Pontosan ezt jósolta a lecke.
- **A v3 most stabil volt: 7,3, majd 7,0.** A v2 két futása 7,0 és 4,7 volt. Az irányelvek óta a kötelező elemek mindig megvannak, ezért nincs „legfeljebb 3 pontos” bukás, és a szórás kisebb lett. Ez a 17. lecke valódi eredménye, és most megerősítést kapott.
- **Rövid, egyféle adatnál nincs mit szétválasztani.** Négy felsorolt adatsor egy egyértelmű utasítás után: a modell címke nélkül is érti, mi az adat. Az XML-címke értéke a hosszú, vegyes tartalmú promptoknál jön elő (RAG-dokumentumok, kód + dokumentáció, több beillesztett változó).
- **Az adathalmazunkban van egy eset, ahol számíthatna.** Az első teszteset `restrictions` mezőjében utasítás is van („kiegészítő fehérjeforrásokkal együtt adjon napi étrendet”, lásd [15](15-prompt-engineering.md)). Címkén belül ez egyértelműen az adat része. Egy esetből és ilyen zaj mellett ezt nem lehet kimérni.
- **A gondolkodás költsége nem változott.** Mindkét verzió 7-15 ezer output tokent használt válaszonként. A címke nem drágította a hívást.
- **A maradék hiányosságok ugyanazok:** terjedelmes válaszok (3400-6500 karakter), és a nem és az életkor feltételezése. Ezeket a címke nem érinti.

## Amit magammal viszek

- **Beillesztett adatot mindig címkébe teszek.** Nem kerül semmibe, nem rontott, és ahogy nő a prompt, egyre többet ér. A pontozó promptom eleve így épül fel (`<bemenetek>`, `<valasz>`, `<szempontok>`).
- **Felhasználói vagy külső szöveg határolása biztonsági kérdés is.** Ha a beillesztett adatban utasításnak látszó szöveg van (mint a `restrictions` mezőben), a címke segít, hogy a modell adatként kezelje. A prompt-injekció ellen önmagában nem elég, de az alapja.
- **Beszédes címkenevek.** `<sportolo_adatai>`, nem `<adat>`. A magyar, ékezet nélküli név jól működött.
- **Kis hatást ekkora evallal nem lehet kimérni.** Három tesztesettel csak a nagy, kötelező elemeken múló különbség látszik. Ha a finom technikákat is mérni akarnám, több teszteset és több futás kellene, átlagolva.

## Buktatók

- **Smart App Control:** az első build DLL-jét ismét letiltotta (0x800711C7). Egy kommentmódosítás és újrafordítás után elindult.

## Következő lépés

[19. lecke: Providing examples](https://academy.claude.com/courses/building-with-the-claude-api/providing-examples), utána a 3. fejezet kvíze.
