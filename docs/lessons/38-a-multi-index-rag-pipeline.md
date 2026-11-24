# 38 – A Multi-Index RAG pipeline

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/a-multi-index-rag-pipeline
- **Típus:** kódos lecke (kb. 8 perc), az 5. fejezet (RAG and Agentic Search) utolsó leckéje.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10)
- **A Retriever és az RRF:** [`Rag/Retriever.cs`](../../ClaudeApiKurzus/Rag/Retriever.cs), pillanatkép: [`code/38-Retriever.cs`](code/38-Retriever.cs)
- **A közös felület és az indexek:** [`Rag/SearchIndexes.cs`](../../ClaudeApiKurzus/Rag/SearchIndexes.cs), pillanatkép: [`code/38-SearchIndexes.cs`](code/38-SearchIndexes.cs)
- **A lecke kódja:** [`code/38-a-multi-index-rag-pipeline.cs`](code/38-a-multi-index-rag-pipeline.cs)
- **Állapot:** ✅ 2026-11-24

## Miről szól

A szemantikus (36.) és a lexikális (37.) keresés összekapcsolása egy közös keresővé.

**A többindexes felépítés.** A `VectorIndex` és a `BM25Index` felülete szinte azonos (`add_document()`, `search()`). Ezért egy új osztály, a **`Retriever`**, mindkettőt be tudja csomagolni: a kérdést mindkét indexnek továbbítja, összegyűjti az eredményeket, és **reciprok rangfúzióval** (Reciprocal Rank Fusion, RRF) fésüli össze őket.

**Miért kell külön összefésülés?** A két keresés pontszáma más skálán van, a listákat nem lehet egyszerűen egymás után fűzni. Az RRF csak a helyezéseket használja:

```text
RRF_score(d) = Σ 1 / (k + rangᵢ(d))
```

A `k` állandó, általában 60. A lecke a példában 1-et használ, hogy a számok szemléletesebbek legyenek. A `rangᵢ(d)` a `d` dokumentum helyezése az i-edik rangsorban.

A lecke példája („INC-2023-Q4-011”):

| | VectorIndex | BM25Index | RRF (k = 1) |
|---|---|---|---|
| Section 2 | 1. | 2. | 1/2 + 1/3 = 0.833 |
| Section 6 | 3. | 1. | 1/4 + 1/2 = 0.75 |
| Section 7 | 2. | 3. | 1/3 + 1/4 = 0.583 |

A végső sorrend Section 2, Section 6, Section 7. A Section 2 mindkét indexben jól szerepelt, ezért kerül az élre.

**A `Retriever`:** legalább egy indexet vár. Az `add_document` minden indexnek továbbadja a dokumentumot, a `search(query_text, k, k_rrf=60)` minden indexben keres, és RRF-fel fésül.

**Az eredmény.** A 36. lecke csak szemantikus keresése a „what happened with INC-2023-Q4-011?” kérdésre a Section 10 után a pénzügyi szakaszt (Section 3) hozta. A hibrid kereső sorrendje: Section 10, Section 2, Section 5 (Legal).

**Bővíthetőség.** Minden index ugyanazt a `SearchIndex` protokollt valósítja meg, így új keresési módszer (kulcsszavas, gráf alapú, szakterületi index) egyszerűen beköthető, a `Retriever` automatikusan bevonja a fúzióba. Minden kereső külön fókuszált és tesztelhető marad.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `SearchIndex` protokoll (`add_document`, `search`) | `ISearchIndex<TDocument>`: `Name`, `AddDocumentsAsync`, `SearchAsync` | Aszinkron, mert a szemantikus index hozzáadáskor és kereséskor is a Voyage-ot hívja. Kötegelt hozzáadás: 15 darab egy kérés, nem 15 |
| `VectorIndex` (embedding-függvénnyel) | `SemanticSearchIndex<TDocument>(voyage, getText)`, belül a 36. lecke `VectorIndex`-e | A darab `document`, a kérdés `query` típusú embeddinget kap. Pontszámként hasonlóságot ad (1 − távolság), hogy a felületen mindenhol a nagyobb legyen a jobb |
| `BM25Index` | `LexicalSearchIndex<TDocument>(getText)`, belül a 37. lecke `Bm25Index`-e | |
| `Retriever(*indexes)` | `Retriever<TDocument>(params ISearchIndex<TDocument>[] indexes)` | Üres listára `ArgumentException`, ahogy a leckében `ValueError` |
| `search(query_text, k=1, k_rrf=60)` | `SearchAsync(query, k, kRrf = 60, candidatesPerIndex = k)` | Az indexekben párhuzamosan keres (`Task.WhenAll`). Hogy indexenként hány jelölt menjen a fúzióba, külön paraméter |
| Az RRF a `search`-ön belül (vázlat) | `ReciprocalRankFusion.Fuse(rankings, k)`, külön statikus függvény | Önmagában tesztelhető. A lecke számpéldáját így közvetlenül ellenőriztem |
| `(doc, score)` | `RetrievalResult<TDocument>(Document, Score, Ranks)` | A helyezések indexenként is megmaradnak, így látszik, miért került előre egy találat |

## A kód lényege

**Az RRF:**

```csharp
public static List<RetrievalResult<TDocument>> Fuse<TDocument>(IReadOnlyList<IReadOnlyList<TDocument>> rankings, int k = 60)
{
    // dokumentumonként a helyezés minden rangsorban (null, ha nem szerepel benne)
    …
    return firstSeen
        .Select((document, order) => (Result: new RetrievalResult<TDocument>(
            document,
            ranks[document].Where(rank => rank is not null).Sum(rank => 1.0 / (k + rank!.Value)),
            ranks[document]), Order: order))
        .OrderByDescending(x => x.Result.Score)
        .ThenBy(x => x.Order)       // döntetlennél az első rangsorban előbb látott dokumentum nyer
        .Select(x => x.Result)
        .ToList();
}
```

A dokumentumok azonosítása egyenlőség alapján történik (`Dictionary<TDocument, …>`). A `ReportChunk` record, tehát érték szerint egyenlő.

**A `Retriever`:**

```csharp
List<(TDocument Document, double Score)>[] rankings = await Task.WhenAll(
    _indexes.Select(index => index.SearchAsync(query, candidates, cancellationToken)));
return ReciprocalRankFusion.Fuse(rankings.Select(r => r.Select(x => x.Document).ToList()).ToList(), kRrf).Take(k).ToList();
```

**Az összerakás:**

```csharp
Retriever<ReportChunk> retriever = new(
    new SemanticSearchIndex<ReportChunk>(voyage, c => c.Content),
    new LexicalSearchIndex<ReportChunk>(c => c.Content));
await retriever.AddDocumentsAsync(chunks);
var results = await retriever.SearchAsync(question, k: 3);
```

## Kimenet

```text
A. A lecke RRF-példája (k = 1)        lecke
   Section 2  0.833  rangok: [1, 2]   0.833
   Section 6  0.750  rangok: [3, 1]   0.750
   Section 7  0.583  rangok: [2, 3]   0.583

B. Hibrid keresés (Szemantikus + BM25, RRF k = 60, indexenként 3 jelölt)
> What happened with INC-2023-Q4-011?
   0.0325  Section 10: Cybersecurity Analysis - Incident Res… rangok: [1, 2]
   0.0325  Section 2: Software Engineering - Project Phoenix… rangok: [2, 1]
   0.0159  Table of Contents                                  rangok: [3, –]

> What caused the TIMEOUT_QUERY_DB_0xDEADBEEF error?
   0.0328  Section 2: Software Engineering - Project Phoenix… rangok: [1, 1]
   0.0317  Executive Summary                                  rangok: [3, 3]
   0.0161  Table of Contents                                  rangok: [2, –]

> Which system returned 0xDEADBEEF?
   [VoyageAI 429 (kéréskorlát), várakozás 21 mp, 1–3. újrapróbálás]
   0.0323  Section 2: Software Engineering - Project Phoenix… rangok: [1, 3]
   0.0164  Section 6: Product Engineering - Finalizing Model… rangok: [–, 1]
   0.0161  Executive Summary                                  rangok: [2, –]

> Hány hibát javítottak a mérnökök idén?
   0.0164  Section 2: Software Engineering - Project Phoenix… rangok: [1, –]
   0.0164  Section 1: Medical Research - Understanding XDR-4… rangok: [–, 1]
   0.0161  Executive Summary                                  rangok: [2, –]

Voyage: 3649 token
```

## Az eredmény értelmezése

- **A lecke számpéldája pontosan kijön** (0,833 / 0,750 / 0,583). A 35. lecke számhibája után ezt érdemes volt ellenőrizni.
- **A lecke kérdésére a hibrid kereső a két jó szakaszt adja** (Section 10 és Section 2), ahogy a leckében. A harmadik nálunk a tartalomjegyzék, a leckében a Legal szakasz. Mindkettő csak az egyik indexből jön, és nem tartalmazza az azonosítót, vagyis a harmadik hely mindkét esetben zaj.
- **A szimmetrikus helyezés mindig döntetlen.** A Section 10 [1, 2] és a Section 2 [2, 1] pontszáma pontosan azonos (0,0325). Az RRF csak összeget számol, így nem tudja, melyik index „fontosabb”. A sorrendet itt a döntetlenkezelés adja: az első index, vagyis a szemantikus sorrendje nyer. A lecke csak a végeredményt mutatja, ezt a részletet nem.
- **Az RRF a konszenzust jutalmazza, a középszerűt is.** A TIMEOUT-kérdésnél a vezetői összefoglaló a második, mert mindkét indexben harmadik lett [3, 3]. Ez több, mint a tartalomjegyzék egyetlen második helye. Az összefoglaló minden témát érint, ezért mindkét keresőnél „közepesen jó”, és a fúzió ezt felerősíti. Ez a 33. lecke óta visszatérő zaj, a hibrid keresés sem szünteti meg.
- **A fúzió kijavítja az egyik index hibáját.** A „0xDEADBEEF” kérdésnél a BM25 a tokenizálás miatt csak harmadiknak hozta a Section 2-t (37. lecke). A szemantikus első helyével együtt viszont messze az élre került (0,0323 a 0,0164 ellen). Ez a hibrid keresés lényege.
- **A magyar kérdésnél csak a döntetlenkezelés menti meg az eredményt.** A BM25 első helye (Section 1, orvosi) zaj, az egyetlen közös szóból, az „a” névelőből jön. Mégis ugyanannyit ér (1/61), mint a szemantikus kereső helyes első helye, és a kettő pontosan döntetlen. Ha a BM25 lenne az első index, az orvosi szakasz kerülne az élre. Az RRF nem tudja, hogy az egyik rangsor megbízhatatlan, mert a pontszámokat eldobja.
  - **Lehetséges javítások:** súlyozott RRF (indexenként szorzó), minimális BM25-pontszám a jelöltekhez, nyelvfelismerés (eltérő nyelvnél a BM25 kihagyása), vagy több jelölt indexenként, hogy a döntetlenek ritkábbak legyenek.
- **k = 60 mellett a pontszámok kicsik és közel vannak egymáshoz** (0,016–0,033), de csak a sorrend számít. A nagy `k` kiegyenlíti a helyezéseket: az első és a harmadik hely között 1/61 kontra 1/63 a különbség. A `k = 1` (lecke) az első helyeket sokkal jobban jutalmazza (1/2 kontra 1/4).

## Amit magammal viszek

- **Hibrid keresés = több index + rangfúzió.** A pontszámokat nem lehet összeadni, a sorrendeket igen.
- **Közös felület (`ISearchIndex`):** az új keresési módszer csak egy újabb implementáció, a `Retriever` változatlan.
- **Az RRF egyszerű és robusztus, de vak:** nem tudja, melyik index megbízható az adott kérdésnél, és a döntetleneket a sorrend dönti el. Ha egy index tipikusan zajt ad (pl. más nyelvű kérdésnél a BM25), azt külön kell kezelni.
- **A tartalomjegyzék és az összefoglaló a fejezet visszatérő zaja.** Éles rendszerben érdemes kihagyni őket az indexből, vagy külön kezelni.

## Az 5. fejezet összefoglalása

| Lecke | Építőkocka | Fájl |
|---|---|---|
| 33 | Darabolás (méret, mondat, szakasz) | `Rag/TextChunker.cs` |
| 34 | Embedding (VoyageAI REST) és vektorműveletek | `Rag/VoyageEmbeddingClient.cs`, `Rag/VectorMath.cs` |
| 36 | Vektortár, a teljes RAG-folyamat Claude-dal | `Rag/VectorIndex.cs` |
| 37 | BM25 lexikális keresés | `Rag/Bm25Index.cs` |
| 38 | Közös indexfelület, Retriever, RRF | `Rag/SearchIndexes.cs`, `Rag/Retriever.cs` |

## Buktatók

- **A lecke `Retriever.search` kódja csak vázlat** (a ciklus az üres `all_results` listán megy végig). A megvalósítás a saját döntésem, beleértve a döntetlenkezelést és az indexenkénti jelöltszámot.
- **Voyage-kéréskorlát:** a szemantikus index minden kérdésnél egy Voyage-kérést küld, így a 4. kérésnél (a darabok beágyazása után a 3. kérdésnél) jött a 429, és a kliens várt.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

A 6. fejezet (Features of Claude): [39. lecke: Extended thinking](https://academy.claude.com/courses/building-with-the-claude-api/extended-thinking).
