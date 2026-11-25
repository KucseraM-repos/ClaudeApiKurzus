# 42 – Citations

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/citations
- **Típus:** kódos lecke (kb. 7 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/42-citations.cs`](code/42-citations.cs)
- **Mintadokumentum:** ugyanaz az [`earth.pdf`](../../ClaudeApiKurzus/earth.pdf), mint a 41. leckében (a lecke ugyanazt az `earth.zip`-et adja), és a belőle kinyert [`earth.txt`](../../ClaudeApiKurzus/earth.txt)
- **Állapot:** ✅ 2026-11-25

## Miről szól

Ha Claude egy általunk adott dokumentum alapján válaszol, a felhasználó nem tudja, hogy a válasz a dokumentumból vagy a modell tanult tudásából jön. A **citations** (forrásmegjelölés) ezt oldja meg. Claude megjelöli, hogy a válasz egyes állításai a dokumentum melyik részéből származnak. Így a válasz visszakövethető és ellenőrizhető.

**Bekapcsolás:** a dokumentumblokk két új mezőt kap.

```python
{
    "type": "document",
    "source": {"type": "base64", "media_type": "application/pdf", "data": file_bytes},
    "title": "earth.pdf",
    "citations": {"enabled": True},
}
```

A `title` olvasható nevet ad a dokumentumnak, a `citations` bekapcsolja a forráskövetést.

**A válasz szerkezete.** A válasz nem egyetlen szövegblokk, hanem több. Az állításokhoz tartozó blokkoknak idézetlistájuk van. Egy idézet mezői:

- `cited_text`: a dokumentum szó szerinti szövege, ami az állítást alátámasztja;
- `document_index`: melyik dokumentumból (több dokumentumnál fontos);
- `document_title`: a dokumentumnak adott cím;
- `start_page_number` és `end_page_number`: hol kezdődik és hol végződik az idézett szöveg.

**Felhasználói felület.** Az idézetekből olyan felület építhető, ahol a felhasználó egy jelölő fölé víve az egeret látja, honnan jön az információ. Így látja, hogy a válasz a forrásanyagon alapul, ellenőrizheti az eredeti dokumentumban, és megértheti a tágabb összefüggést.

**Sima szöveggel is működik** (`"source": {"type": "text", "media_type": "text/plain", "data": …}`). Ilyenkor oldalszám helyett karakterpozíciót kapunk.

**Mikor érdemes használni:** ha a felhasználónak ellenőriznie kell az információt, ha hiteles dokumentumokkal dolgozunk, ha fontos az átláthatóság, vagy ha a felhasználó a tágabb összefüggést is meg akarja nézni. A lecke összegzése: így Claude „fekete doboz” helyett olyan kutatási asszisztens lesz, amely megmutatja a munkáját.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `"title": "earth.pdf", "citations": {"enabled": True}` | `Title = "earth.pdf", Citations = new CitationsConfigParam { Enabled = true }` | |
| `{"type": "text", "media_type": "text/plain", "data": …}` | `new PlainTextSource { Data = text }` | A `type` és a `media_type` mezőt az osztály állítja be |
| A válasz kiírása (a notebookban nyers JSON) | Minden szövegblokk `Citations` listája, `TryPickCitationPageLocation` / `TryPickCitationCharLocation` | Az idézet típusa a forrástól függ: PDF → oldal, sima szöveg → karakter |
| Hover-es felület (csak képen) | Konzolos változat: a szöveg `[n]` jelölőkkel, alatta lábjegyzetek | |
| – | Gépi ellenőrzés: tényleg szó szerint benne van-e az idézet a dokumentumban | A lecke szerint a `cited_text` szó szerinti; ezt mérni akartam |
| – | Magyar kérdés, olyan kérdés, amire nincs válasz, és tokenszámlálás | Amit a lecke nem mutat meg |

## A kód lényege

**A dokumentumblokk citations-szel:**

```csharp
DocumentBlockParam PdfBlock(bool citations) => new()
{
    Source = new Base64PdfSource { Data = pdfBase64 },
    Title = "earth.pdf",
    Citations = new CitationsConfigParam { Enabled = citations },
};
```

**A válasz feldolgozása:** a szövegblokkokat egymás után fűzöm, és minden idézet után egy `[n]` jelölőt teszek:

```csharp
foreach (ContentBlock block in response.Content)
{
    if (!block.TryPickText(out TextBlock? text))
        continue;
    answer.Append(text.Text);
    foreach (TextCitation citation in text.Citations ?? [])
    {
        footnotes.Add(...);                         // hely + idézett szöveg
        answer.Append($"[{footnotes.Count}]");
    }
}
```

**Az ellenőrzés.** Sima szövegnél pontos: `pdfText[start..end] == chars.CitedText`. PDF-nél a `pdftotext`-tel kinyert szövegben keresem az idézetet (a szóközök normalizálva). Ha egyben nincs meg, soronként nézem, mert a két szövegkinyerés más sorrendben olvashatja a hasábokat.

Az `end_page_number` az API dokumentációja szerint kizáró (exclusive) határ: egyoldalas idézetnél `start = 4, end = 5`. Ezért a kiírásnál eggyel csökkentem. Az `end_char_index` is kizáró, ezt a futás igazolta: a `[start..end]` szelet pontosan az idézett szöveget adta.

## Kimenet

```text
A. PDF + citations: „How did Earth's atmosphere and oceans form?”
   According to the document, Earth's atmosphere and oceans were formed by volcanic activity and outgassing.[1] Water vapor from these sources condensed into the oceans, augmented by water and ice from asteroids, protoplanets, and comets.[2]

   The document also notes that sufficient water to fill the oceans may have been on Earth since it formed.[3]

   Regarding the early atmosphere's role, atmospheric greenhouse gases kept the oceans from freezing when the newly forming Sun had only 70% of its current luminosity.[4] Later, by 3.5 Ga, Earth's magnetic field was established, which helped prevent the atmosphere from being stripped away by the solar wind.[5]
      [1] #0 earth.pdf, 4. oldal, 86 kar., soronként 2/2, ✗ „[42] Earth's atmosphere and oceans were formed by volcanic activity and outgassing.”
      [2] #0 earth.pdf, 4. oldal, 135 kar., egyben, ✓ „[43] Water vapor from these sources condensed into the oceans, augmented by water and ice from asteroids, p...”
      [3] #0 earth.pdf, 4. oldal, 80 kar., egyben, ✓ „[44] Sufficient water to fill the oceans may have been on Earth since it formed.”
      [4] #0 earth.pdf, 4. oldal, 150 kar., egyben, ✓ „[45] In this model, atmospheric greenhouse gases kept the oceans from freezing when the newly forming Sun h...”
      [5] #0 earth.pdf, 4. oldal, 138 kar., egyben, ✓ „[46] By 3.5 Ga, Earth's magnetic field was established, which helped prevent the atmosphere from being stri...”
   10 szövegblokk, 5 idézet, ebből 4 szó szerint megtalálható a dokumentumban

B. Sima szöveg + citations: „How did Earth's atmosphere and oceans form?”
   Earth's atmosphere and oceans were formed mainly through volcanic activity and water sources from space. Earth's atmosphere and oceans were formed by volcanic activity and outgassing.[1] Water vapor from these sources condensed into the oceans, augmented by water and ice from asteroids, protoplanets, and comets.[2]
   (…)
   Overall, the ocean formed during the first billion years of Earth's history, as the ocean formed and then life developed within it.[6]
      [1] #0 earth_article, 10147–10250. karakter, ✓ „[42] After formation Earth's atmosphere and oceans were formed by volcanic activity and outgassing.”
      [2] #0 earth_article, 10250–10381. karakter, ✓ „[43] Water vapor from these sources condensed into the oceans, augmented by water and ice from asteroids, p...”
      [3] #0 earth_article, 10381–10461. karakter, ✓ „[44] Sufficient water to fill the oceans may have been on Earth since it formed.”
      [4] #0 earth_article, 10461–10606. karakter, ✓ „[45] In this model, atmospheric greenhouse gases kept the oceans from freezing when the newly forming Sun h...”
      [5] #0 earth_article, 10606–10741. karakter, ✓ „[46] By 3.5 Ga, Earth's magnetic field was established, which helped prevent the atmosphere from being stri...”
      [6] #0 earth_article, 3617–3720. karakter, ✓ „During the first billion years of Earth's history, the ocean formed and then life developed within it.”
   12 szövegblokk, 6 idézet, ebből 6 szó szerint megtalálható a dokumentumban

C. PDF + citations, magyar kérdés: „Mekkora a Föld átlagos sugara és a felszíni gravitációja, és mekkora része óceán?”
   A Föld átlagos sugara **6 371,0 km**. Mean radius 6 371.0 km[1]

   A felszíni gravitáció **9,806 65 m/s²**, ami pontosan 1 g₀. Surface gravity 9.806 65 m/s2 (exactly 1 g0)[2]

   Az óceán a felszín **70,8%-át** borítja: Almost all of Earth's water is contained in its global ocean, covering 70.8% of Earth's crust.[3] A táblázat szerint a vízfelület Water: 361 132 000 km2[4], a teljes felszín pedig 510 072 000 km², így ez az arány nagyjából a fenti 70,8%.
      [1] #0 earth.pdf, 2. oldal, 1145 kar., soronként 65/73, ✗ „1.578 69° – invariable plane; [4] 0.000 05° – J2000 ecliptic Longitude of ascending node −11.260 64° – J200...”
      [2] #0 earth.pdf, 2. oldal, 1145 kar., soronként 65/73, ✗ „1.578 69° – invariable plane; [4] 0.000 05° – J2000 ecliptic Longitude of ascending node −11.260 64° – J200...”
      [3] #0 earth.pdf, 1. oldal, 97 kar., egyben, ✓ „Almost all of Earth's water is contained in its global ocean, covering 70.8% of Earth's crust.”
      [4] #0 earth.pdf, 2. oldal, 1145 kar., soronként 65/73, ✗ „1.578 69° – invariable plane; [4] 0.000 05° – J2000 ecliptic Longitude of ascending node −11.260 64° – J200...”
   9 szövegblokk, 4 idézet, ebből 1 szó szerint megtalálható a dokumentumban

D. PDF + citations, a dokumentumban nem szereplő adat: „What is the current human population of Earth?”
   The documents don't say how many people live on Earth. They mention only that humans emerged 300,000 years ago in Africa and have spread across every continent on Earth[1], and that humans depend on Earth's biosphere and natural resources for their survival, but have increasingly impacted the planet's environment.[2]

   From general knowledge, not the document: the world population passed 8 billion in 2022 and was still growing slowly. For the latest figure, check a current source such as the UN World Population Prospects or the U.S. Census Bureau's world population clock.
      [1] #0 earth.pdf, 2. oldal, 94 kar., egyben, ✓ „Humans emerged 300,000 years ago in Africa and have spread across every continent on Earth.”
      [2] #0 earth.pdf, 2. oldal, 137 kar., egyben, ✓ „Humans depend on Earth's biosphere and natural resources for their survival, but have increasingly impacted...”
   5 szövegblokk, 2 idézet, ebből 2 szó szerint megtalálható a dokumentumban

E. Tokenköltség (count_tokens, a teljes kérés)
   PDF          citations nélkül  10871, citations-szel  12670  (+1799)
   sima szöveg  citations nélkül   4484, citations-szel   6246  (+1762)

Összesen: 44271 input / 1677 output token, 0.53 cent
```

## Az eredmény értelmezése

- **Az idézetek valódiak.** Sima szövegnél mind a 6 karakterpozíció pontosan az idézett szöveget adta vissza (`pdfText[start..end] == cited_text`). PDF-nél a 11 idézetből 7 egyben, szó szerint megvan a `pdftotext` kimenetében. A többi 4 csak azért nem, mert a két szövegkinyerés más sorrendben olvassa a hasábokat. Soronként nézve az [A1] idézet 2/2 sora, az infobox-idézetek 73 sorából 65 megvan; a hiányzó sorok a felső indexek (km², 10²⁴) eltérő kinyerései. Kitalált idézetet nem találtam.
- **Az idézet egysége a mondat, és ezt az API vágja, nem a modell.** A sima szövegnél a karakterpozíciók hézag nélkül követik egymást (10147–10250, 10250–10381, …). A dokumentumot tehát előre mondatokra bontja, és a modell ezek közül választ. Ezért van az, hogy a modell az idézett mondatot a válaszba is szinte szó szerint átveszi.
- **A lábjegyzetszámok elcsúsznak.** A Wikipedia-szövegben a hivatkozás a mondat *végén* áll („…outgassing.[43]”), az API viszont a pont után vág. Így a `[43]` a *következő* mondat idézetének elejére kerül („[43] Water vapor…”). Ha egy felület ezt a számot a mondathoz tartozónak mutatná, rossz forrásra hivatkozna.
- **A táblázatok idézete durva.** Az infoboxot az API egyetlen 1145 karakteres blokként kezeli. A sugár, a gravitáció és a vízfelület is ugyanazt a blokkot kapta idézetnek, a `cited_text` tehát nem mutatja meg, melyik sorból jön a szám. Szövegnél egy idézet egy mondat, táblázatnál egy egész oldalnyi táblázat.
- **A magyar válaszba angol idézetek kerülnek.** A C részben a modell magyarul válaszolt, de az idézett részeket eredeti angol szövegként szúrta be („Mean radius 6 371.0 km”, „Water: 361 132 000 km2”). A `cited_text` mindig a dokumentum nyelvén van. Magyar felületnél ezt érdemes tudni, vagy a rendszerpromptban kérni, hogy a válasz szövege magyar legyen.
- **Az idézet nélküli mondat jelez.** A D részben nem volt rendszerprompt, ami tiltotta volna a tanult tudást. A modell a dokumentumból két idézettel válaszolt, majd hozzátette, hogy „általános tudásból, nem a dokumentumból” a népesség 2022-ben 8 milliárd fölé ment. Ehhez a részhez nem volt idézet. A citations tehát pont azt teszi láthatóvá, amit a lecke ígér: mi jön a dokumentumból és mi nem.
- **A citations nem ingyenes.** Bekapcsolva kérésenként kb. 1780 tokennel több az input, PDF-nél és sima szövegnél is, tehát a dokumentum méretétől független többletről van szó. Ez valószínűleg a citations-hoz tartozó rendszerutasítás és a dokumentum mondatokra bontott jelölése. A Haiku 5.5 árán ez kérésenként kb. 0,018 cent.
- **Több szövegblokk.** A válasz 5–13 szövegblokkból állt. Az idézett állítások külön blokkok, a kötőszövegek is. Ezért nem elég a `Content[0]`, végig kell menni a blokkokon (mint a 24. lecke óta mindig).

## Amit magammal viszek

- **Citations = `Title` + `Citations = new CitationsConfigParam { Enabled = true }`** a dokumentumblokkon. A válaszban a szövegblokkok `Citations` listája PDF-nél oldalt, sima szövegnél karakterpozíciót ad.
- **Az `end_page_number` és az `end_char_index` kizáró határ** (a karakterindexnél mérve, az oldalszámnál a dokumentáció szerint).
- **Az idézet mondat-, táblázatnál blokk-szintű.** Pontos táblázatos hivatkozáshoz érdemes a táblázatot soronként szövegként (vagy saját tartalomblokkokként) átadni.
- **Sima szövegnél gépileg ellenőrizhető az idézet** (`text[start..end] == cited_text`). Kritikus alkalmazásban érdemes ezt meg is tenni.
- **Ami nincs idézve, az nem a dokumentumból jön.** Felületen érdemes jelölni az idézet nélküli mondatokat.

## Buktatók

- **Az első ellenőrzésem túl szigorú volt.** Az első futásban a PDF-idézeteket csak egyben kerestem a `pdftotext` szövegében. Ez az infobox-idézeteket és az [A1]-et hamisnak jelölte, pedig a tartalmuk megvan, csak más sorrendben. A soronkénti ellenőrzéssel derült ki, hogy ez a szövegkinyerés különbsége, nem a modell hibája. A második futás kimenete van fent (a válaszok szövege kicsit eltér, a megállapítások ugyanazok).
- **A lábjegyzetszám-csúszás könnyen félrevisz.** Ha egy felület a `cited_text` elején álló `[43]`-at forrásként mutatná, rossz hivatkozásra mutatna.
- **Az `earth.zip`-et nem kellett újra letölteni:** ugyanaz a fájl (`earth-cy92tvmb.zip`), mint a 41. leckében.

## Következő lépés

[43. lecke: Prompt caching](https://academy.claude.com/courses/building-with-the-claude-api/prompt-caching)
