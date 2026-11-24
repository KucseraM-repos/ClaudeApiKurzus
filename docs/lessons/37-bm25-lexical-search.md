# 37 – BM25 lexical search

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/bm25-lexical-search
- **Típus:** kódos lecke (kb. 5 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10)
- **A BM25-index:** [`Rag/Bm25Index.cs`](../../ClaudeApiKurzus/Rag/Bm25Index.cs) (`Bm25Index<TDocument>` + `Bm25Tokenizer`), pillanatkép: [`code/37-Bm25Index.cs`](code/37-Bm25Index.cs)
- **A lecke kódja:** [`code/37-bm25-lexical-search.cs`](code/37-bm25-lexical-search.cs)
- **Állapot:** ✅ 2026-11-24

## Miről szól

A szemantikus keresés önmagában nem mindig hozza a legjobb találatot: néha **pontos kifejezésegyezés** kell. A lecke példája: az „INC-2023-Q4-011” incidensazonosítóra a szemantikus keresés behozta a kiberbiztonsági szakaszt (abban szerepel), de egy pénzügyi szakaszt is, amelyben egyáltalán nincs benne. A szemantikus keresés fogalmi hasonlóságot néz, nem karakteregyezést.

**Hibrid keresés:** a szemantikus és a lexikális keresés párhuzamosan fut, és az eredményeiket összefésüljük.
- A szemantikus keresés embeddingekkel találja meg a fogalmilag kapcsolódó tartalmat.
- A lexikális keresés klasszikus szövegkereséssel találja meg a pontos egyezéseket.
- A kettő együtt pontosabb.

**A BM25 (Best Match 25) lépései:**

1. **Tokenizálás:** a kérdést kifejezésekre bontja, pl. „a INC-2023-Q4-011” → `["a", "INC-2023-Q4-011"]`.
2. **Gyakoriság:** megszámolja, melyik kifejezés hányszor fordul elő a dokumentumokban (az „a” pl. ötször, az azonosító egyszer).
3. **Súlyozás:** a ritkább kifejezés nagyobb súlyt kap. Az „a” keveset, mert gyakori, az azonosító sokat, mert ritka.
4. **Rangsor:** azok a dokumentumok kerülnek előre, amelyekben több nagy súlyú kifejezés van.

```python
store = BM25Index()
for chunk in chunks:
    store.add_document({"content": chunk})
results = store.search("What happened with INC-2023-Q4-011?", 3)
```

A lecke eredménye: a BM25 a Software Engineering és a Cybersecurity szakaszt hozza előre, és mindkettőben tényleg szerepel az azonosító.

**Miért működik?** A ritka, specifikus kifejezéseket súlyozza, a gyakori szavakat lényegében figyelmen kívül hagyja, és gyakoriságot néz, nem jelentést. Ezért technikai kifejezésekre, azonosítókra és pontos megfogalmazásokra különösen jó. A két módszer kiegészíti egymást. A következő lecke összefésüli őket.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `BM25Index()` (a notebookban, nem elérhető) | `Bm25Index<TDocument>(getText, tokenizer, k1 = 1.5, b = 0.75)` | Szabványos Okapi BM25, a Lucene-féle (mindig pozitív) IDF-fel |
| `add_document({"content": chunk})` | `AddDocument(chunk)`; a szöveget a `getText` adja | Típusos dokumentum, mint a `VectorIndex`-nél |
| `search(query, 3)` → `(doc, distance)` | `Search(query, 3)` → `(Document, Score)` | A BM25 pontszám, nem távolság: a nagyobb a jobb. A 0 pontos találatok kimaradnak |
| tokenizálás: `["a", "INC-2023-Q4-011"]` | `Bm25Tokenizer.Tokenize`: kisbetű, betű/szám sorozatok a belső `-` és `_` jelekkel együtt | Az azonosító egyben marad, ahogy a leckében. Összehasonlításnak: `TokenizeSimple` (minden írásjelnél vág) |
| (nincs a leckében) | A szemantikus keresés (36. lecke) ugyanazokra a kérdésekre, egymás mellett | Így látszik, mikor melyik hibázik |

## A kód lényege

**A pontszám** dokumentumonként a kérdés kifejezéseire összegezve:

```csharp
// IDF(q) = ln(1 + (N − n + 0.5) / (n + 0.5)): N dokumentum, ebből n tartalmazza a kifejezést
public double InverseDocumentFrequency(string term) { … }

private double TermScore(string term, Dictionary<string, int> termCounts, int length, double averageLength)
{
    int f = termCounts.GetValueOrDefault(term);           // hányszor szerepel a dokumentumban
    if (f == 0) return 0;
    double lengthNorm = 1 - b + b * length / averageLength;   // hosszú dokumentum ne nyerjen csak a hossza miatt
    return InverseDocumentFrequency(term) * f * (k1 + 1) / (f + k1 * lengthNorm);
}
```

- **A `k1` a telítődést szabályozza.** Egy kifejezés 10. előfordulása már alig ér többet, mint a 3. Ez a BM25 különbsége a sima előfordulás-számlálástól.
- **A `b` a hossz-normalizálás.** Egy hosszú szakasz nem kerül előre pusztán azért, mert több szó van benne.

**A tokenizálás:**

```csharp
[GeneratedRegex(@"[\p{L}\p{N}]+(?:[-_][\p{L}\p{N}]+)*")]   // "INC-2023-Q4-011" → "inc-2023-q4-011"
[GeneratedRegex(@"[\p{L}\p{N}]+")]                         // "INC-2023-Q4-011" → "inc", "2023", "q4", "011"
```

A `GeneratedRegex` külön, nem generikus osztályba (`Bm25Tokenizer`) került: a forrásgenerátorral generikus osztályban óvatosabb nem próbálkozni.

**A program:** a 15 szakaszt a BM25 kétféle tokenizálással indexeli, a szemantikus keresés a 36. lecke `VectorIndex`-e. Négy kérdést futtat, mindháromra a legjobb hármat írja ki, és azt is, melyik szakaszban szerepel ténylegesen a keresett kifejezés.

## Kimenet

```text
A lecke kérdésének kifejezései és súlyuk (IDF, 15 dokumentum):
   what               3.466
   happened           3.466
   with               0.421
   inc-2023-q4-011    1.856

> What happened with INC-2023-Q4-011?
   A(z) „INC-2023-Q4-011” ezekben szerepel: Section 2: Software Engineeri…; Section 10: Cybersecurity Ana…
   Szemantikus (távolság)                   | BM25 (pontszám)                          | BM25, egyszerű tokenizálás
   0.590  Section 10: Cybersecurity Ana…    | 3.45  Section 2: Software Engineeri…     | 12.93  Section 2: Software Engineeri…
   0.660  Section 2: Software Engineeri…    | 3.24  Section 10: Cybersecurity Ana…     | 11.05  Section 10: Cybersecurity Ana…
   0.790  Table of Contents                 | 0.62  Methodology                        | 0.63  Methodology

> What caused the TIMEOUT_QUERY_DB_0xDEADBEEF error?
   A(z) „TIMEOUT_QUERY_DB_0xDEADBEEF” ezekben szerepel: Section 2: Software Engineeri…
   Szemantikus (távolság)                   | BM25 (pontszám)                          | BM25, egyszerű tokenizálás
   0.649  Section 2: Software Engineeri…    | 4.65  Section 2: Software Engineeri…     | 13.35  Section 2: Software Engineeri…
   0.852  Table of Contents                 | 1.79  Methodology                        | 1.81  Methodology
   0.871  Executive Summary                 | 1.44  Executive Summary                  | 1.45  Executive Summary

> Which system returned 0xDEADBEEF?
   A(z) „0xDEADBEEF” ezekben szerepel: Section 2: Software Engineeri…
   Szemantikus (távolság)                   | BM25 (pontszám)                          | BM25, egyszerű tokenizálás
   0.774  Section 2: Software Engineeri…    | 1.54  Section 6: Product Engineerin…     | 3.70  Section 2: Software Engineeri…
   0.816  Executive Summary                 | 1.49  Section 8: Project Management…     | 1.53  Section 6: Product Engineerin…
   0.849  Section 10: Cybersecurity Ana…    | 1.48  Section 2: Software Engineeri…     | 1.51  Section 8: Project Management…

> Hány hibát javítottak a mérnökök idén?
   Szemantikus (távolság)                   | BM25 (pontszám)                          | BM25, egyszerű tokenizálás
   0.633  Section 2: Software Engineeri…    | 0.48  Section 1: Medical Research -…     | 0.48  Section 1: Medical Research -…
   0.753  Executive Summary                 | 0.42  Methodology                        | 0.43  Methodology
   0.799  Section 6: Product Engineerin…    | 0.41  Section 5: Legal Developments…     | 0.41  Section 3: Financial Analysis…

Voyage: 3649 token
```

## Az eredmény értelmezése

- **A lecke kérdésére most mindhárom keresés jó.** A BM25 a két azonosítót tartalmazó szakaszt hozza előre, ahogy a leckében, és a Section 2-t teszi elsőnek, mert abban háromszor szerepel az azonosító. A szemantikus keresés a `voyage-4-large`-dzsal szintén a két jó szakaszt adta. A lecke hibás szemantikus találata (pénzügyi szakasz) itt nem jött elő, a harmadik helyen a tartalomjegyzék áll. Abban nincs benne az azonosító, csak az „Incident Response Report” cím, a 0,790-es távolság jelentésbeli hasonlóság.
- **Az IDF a kis gyűjteményben furcsa értékeket ad.** A „what” és a „happened” a legnagyobb súlyt kapta (3,466), mert egyik szakaszban sem szerepel; a pontszámhoz így nem is adnak semmit. A „with” 0,421, mert majdnem mindenhol ott van. Az azonosító 1,856 (2 szakaszban van). A lecke „a gyakori szó kevés súlyt kap” elve működik, de 15 dokumentumnál a súlyok durvák.
- **A tokenizálás dönt.** A „Which system returned 0xDEADBEEF?” kérdésnél az azonosítót egyben hagyó tokenizálás elbukik. A szövegben a teljes hibakód (`TIMEOUT_QUERY_DB_0xDEADBEEF`) egyetlen token, így a `0xdeadbeef` sehol sem egyezik. A Section 2 csak a „system” szó miatt jön be harmadiknak, két másik szakasz mögött. Az egyszerű tokenizálás (minden írásjelnél vág) megtalálja (3,70, messze az első). Viszont ugyanez a tokenizálás az INC-azonosítót négy darabra („inc”, „2023”, „q4”, „011”) bontja. Itt szerencsére mind a négy ugyanabban a két szakaszban van, de egy másik dokumentumban a „2023” vagy a „q4” sok helyen előfordulhat. Nincs tökéletes tokenizálás. Éles rendszerben gyakran mindkét formát indexelik.
- **A szemantikus keresés a hibakód-részletre is jól keresett** (Section 2, 0,774). A hibakódok embeddingje is hordoz jelentést („timeout”, „query”, „db”), így részleges egyezésnél is közel van.
- **A magyar kérdésre a BM25 csak zajt ad.** Egyik magyar szó sincs az angol szövegben, kivéve az „a” névelőt, amely angolul is „a”, és 12 szakaszban szerepel. A 0,4 körüli pontszámok ebből jönnek, és véletlenszerű sorrendet adnak. A szemantikus keresés közben a nyelvtől függetlenül megtalálja a szoftveres szakaszt. A BM25 nem tud „nincs találat”-ot mondani, ha egy közös szó is van, ezért a pontszámot küszöb nélkül nem lehet megbízhatónak tekinteni.
- **A két keresés tényleg kiegészíti egymást.** A BM25 a pontos kifejezéseken erős, a szemantikus keresés az átfogalmazásokon és más nyelveken. Mindkettő elbukott valahol, de nem ugyanott. Ezt használja ki a 38. lecke összefésülése.

## Amit magammal viszek

- **BM25 = ritka kifejezés nagy súllyal, gyakoriság telítődéssel, hossz-normalizálással.** Nem kell hozzá embedding, gyors, és teljesen determinisztikus.
- **A tokenizálás a BM25 legkényesebb része:** azonosítók, kötőjelek, aláhúzások, kis- és nagybetűk. Ugyanaz a döntés az egyik kérdésnél segít, a másiknál árt.
- **Különböző nyelvű kérdés és dokumentum esetén a BM25 használhatatlan,** a szemantikus keresés nem.
- **A két keresés pontszáma nem összemérhető** (távolság 0–2, BM25 0–∞). Az összefésüléshez a sorrendet érdemes használni, nem a számokat. Ez a 38. lecke témája.

## Buktatók

- **A lecke `distance`-nak nevezi a BM25 eredményét.** Nálam `Score`, mert nagyobb a jobb, a távolságnál fordítva.
- **A notebook `BM25Index` kódja nem elérhető,** ezért a paraméterek (`k1 = 1.5`, `b = 0.75`) és a tokenizálás a saját döntésem. A lecke tokenizálási példájához (`"INC-2023-Q4-011"` egyben) igazodtam.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[38. lecke: A Multi-Index RAG pipeline](https://academy.claude.com/courses/building-with-the-claude-api/a-multi-index-rag-pipeline)
