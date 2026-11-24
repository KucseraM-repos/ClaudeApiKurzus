# 36 – Implementing the RAG flow

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/implementing-the-rag-flow
- **Típus:** kódos lecke (kb. 15 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0, VoyageAI REST)
- **A vektortár:** [`Rag/VectorIndex.cs`](../../ClaudeApiKurzus/Rag/VectorIndex.cs), pillanatkép: [`code/36-VectorIndex.cs`](code/36-VectorIndex.cs)
- **A lecke kódja:** [`code/36-implementing-the-rag-flow.cs`](code/36-implementing-the-rag-flow.cs)
- **Felhasznált építőkockák:** `TextChunker` (33.), `VoyageEmbeddingClient` és `VectorMath` (34–35.), `ClaudeChat`
- **Állapot:** ✅ 2026-11-24

## Miről szól

A 35. lecke folyamatát kódban valósítja meg, öt lépésben:

1. **Darabolás szakaszonként:** `chunk_by_section(text)`. Próbának a `chunks[2]` a tartalomjegyzék.
2. **Embedding az összes darabra egyszerre:** a `generate_embedding` mostantól listát is elfogad, így egy kérés elég.
3. **Vektortár:** `VectorIndex`, minden embedding mellé az eredeti szöveggel (`{"content": chunk}`).
4. **A kérdés embeddingje:** „What did the software engineering dept do last year?”
5. **Keresés:** `store.search(user_embedding, 2)`, a két legközelebbi darab koszinusz-távolsággal.

**Miért kell az eredeti szöveg is a tárba?** Kereséskor a számok önmagukban nem érnek semmit, a darab szövegére van szükség. Ezért az embedding mellé a szöveget (vagy legalább egy hivatkozást rá) is eltároljuk.

A lecke eredménye: Section 2 (Software Engineering) 0.71-es távolsággal, utána a Methodology 0.72-vel. A kisebb távolság nagyobb hasonlóságot jelent.

A lecke vége: ez az egyszerű megvalósítás alapesetekben jól működik, de vannak helyzetek, ahol nem. A következő leckék ezeken javítanak. A lényeg: a RAG szöveg → szám (embedding), a számok hatékony tárolása, majd matematikai hasonlóság alapján a releváns tartalom megkeresése.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `chunk_by_section(text)` | `TextChunker.ChunkBySection(report)` (33. lecke) | Itt is a `chunks[2]` a tartalomjegyzék, mert a címsort megtartó vágás ugyanazt a sorrendet adja |
| `generate_embedding(chunks)` (alapból `input_type="query"`) | `voyage.EmbedAsync(chunks, inputType: "document")` | A darab `document`, a kérdés `query`. A lecke a darabokat is `query`-ként ágyazza be; összevetésnek ezt is lefuttattam |
| `VectorIndex()`, `add_vector(embedding, {"content": chunk})` | `VectorIndex<ReportChunk>`, `AddVector(embedding, new ReportChunk(i, title, content))` | Generikus: a dokumentum típusos record, nem szótár. Ellenőrzi, hogy minden vektor ugyanannyi dimenziós |
| `store.search(user_embedding, 2)` → `(doc, distance)` | `store.Search(questionEmbedding, 3)` → `(Document, Distance)` | Koszinusz-távolság szerint növekvő sorrend, ahogy a leckében |
| (a lecke itt megáll) | 6. lépés: prompt a 3 legjobb darabbal + Claude válasza | A 35. lecke promptformája. Csak így látszik, mit kezd a modell a talált darabokkal |

## A kód lényege

**A vektortár:** teljes összehasonlítás, minden kérdésnél minden vektorral.

```csharp
public sealed class VectorIndex<TDocument>
{
    private readonly List<(float[] Vector, TDocument Document)> _items = [];

    public void AddVector(float[] vector, TDocument document) { … _items.Add((vector, document)); }

    public List<(TDocument Document, double Distance)> Search(float[] query, int k = 1) => _items
        .Select(item => (item.Document, Distance: VectorMath.CosineDistance(query, item.Vector)))
        .OrderBy(result => result.Distance)
        .Take(k)
        .ToList();
}
```

15 darabnál ez azonnali. Néhány ezer darabig is elég, ennél nagyobb méretnél közelítő indexet használó vektoradatbázis kell (pl. pgvector, Qdrant).

**A folyamat:**

```csharp
List<string> chunks = TextChunker.ChunkBySection(report);                         // 1.
float[][] embeddings = await voyage.EmbedAsync(chunks, inputType: "document");    // 2.
VectorIndex<ReportChunk> store = new();                                           // 3.
for (int i = 0; i < chunks.Count; i++)
    store.AddVector(embeddings[i], new ReportChunk(i, Title(chunks[i]), chunks[i]));

float[][] questionEmbeddings = await voyage.EmbedAsync(questions, inputType: "query");  // 4.
var results = store.Search(questionEmbeddings[q], 3);                                  // 5.
// 6. prompt: <user_question>…</user_question> <report>a 3 darab szövege</report>
```

**A 6. lépés promptja:** a 35. lecke formája, két kiegészítéssel. Magyarul válaszoljon, legfeljebb 3 mondatban, és ha a részletek nem tartalmazzák a választ, ezt mondja ki, ne találjon ki adatot.

**Három kérdés:**

1. a lecke kérdése;
2. a 35. lecke végső promptjának kérdése (a „bugs”-csapda);
3. egy pontos azonosítóra (INC-2023-Q4-011) vonatkozó kérdés, magyarul.

## Kimenet

```text
1. 15 darab; a lecke próbája, chunks[2]: „Table of Contents”
2. 15 embedding, 1024 dimenzió
3. A vektortárban 15 elem

> What did the software engineering dept do last year?
   4–5. A 3 legközelebbi darab (koszinusz-távolság)   | a lecke módján (darabok is query típussal)
     0.637  Executive Summary                          | 0.725  Executive Summary
     0.662  Section 2: Software Engineering - Project… | 0.735  Methodology
     0.747  Future Directions                          | 0.736  Future Directions
   6. Claude: A Software Engineering részleg a Project Phoenix stabilitásának javításán dolgozott: a csúcsterhelés alatti `ERR_MEM_ALLOC_FAIL_0x8007000E` hibára patch-et telepített, ami szimulált stressztesztekben 40%-kal csökkentette a kritikus hibákat (2024 negyedik negyedév). Az adatlekérdezési `TIMEOUT_QUERY_DB_0xDEADBEEF` hibát a következő kiadási ciklusra ütemezett lekérdezőmodul-refaktorálással tervezik megoldani. A gyökérok-elemzés a gyorsítótárazó algoritmus és az adatbázis-indexelés hatékonysági problémáit azonosította.

> How many bugs did engineers fix this year?
   4–5. A 3 legközelebbi darab (koszinusz-távolság)   | a lecke módján (darabok is query típussal)
     0.668  Section 2: Software Engineering - Project… | 0.722  Section 2: Software Engineering - Project…
     0.702  Executive Summary                          | 0.775  Executive Summary
     0.813  Methodology                                | 0.780  Methodology
   6. Claude: A jelentés nem adja meg, hány hibát javítottak a mérnökök ebben az évben. Csak egy konkrét javításról esik szó: a `ERR_MEM_ALLOC_FAIL_0x8007000E` memóriafoglalási hibát javító patchről, amely a szimulált terhelési teszteken 40%-os csökkenést eredményezett a kritikus hibákban. A `TIMEOUT_QUERY_DB_0xDEADBEEF` hibát a következő kiadási ciklusban tervezett refaktorálás fogja kezelni, de ez még nem történt meg.

> Mi történt az INC-2023-Q4-011 incidenssel?
   4–5. A 3 legközelebbi darab (koszinusz-távolság)   | a lecke módján (darabok is query típussal)
     0.518  Section 10: Cybersecurity Analysis - Inci… | 0.563  Section 10: Cybersecurity Analysis - Inci…
     0.616  Section 2: Software Engineering - Project… | 0.626  Section 2: Software Engineering - Project…
     0.774  Executive Summary                          | 0.728  Table of Contents
   6. Claude: Az INC-2023-Q4-011 incidens egy célzott behatolási kísérlet volt, amelyet a Kiberbiztonsági Műveleti Központ sikeresen elszigetelt és elhárított. A támadás spear-phishing e-mailen keresztül jutott be a pénzügyi osztály munkatársaihoz, majd a `WS-FIN-112` munkaállomáson gyanús folyamatvégrehajtást és malware-t észleltek, amely az `SRV-FIN-03` szerver felé próbált oldalirányban terjedni. A válasz részeként az érintett rendszereket izolálták, […] a kriminalisztikai vizsgálat azonban még folyamatban van.

Voyage: 7226 token (ingyenes keret); Claude: 5125 input / 1462 output token, 0.12 cent
```

## Az eredmény értelmezése

- **A teljes folyamat működik.** A keresés minden kérdésnél behozta a releváns szakaszt a legjobb háromba, és Claude ebből pontos, a jelentésre támaszkodó választ adott (hibakódokkal, szervernevekkel).
- **A lecke kérdésére a vezetői összefoglaló az első, a Section 2 csak a második.** A lecke a `voyage-3-large`-dzsal a Section 2-t kapta elsőnek. Ez a 33–34. lecke óta előre jelzett zaj: az összefoglaló minden témát érint. Itt nem okozott bajt, mert a legjobb három darab ment a promptba. Egyetlen darabbal (k = 1) Claude csak az összefoglaló egy mondatát látta volna a szoftveres munkáról.
- **Az `input_type` számít.** A lecke módján (a darabok is `query` típussal) a Section 2 ki sem fér a legjobb háromba: az összefoglaló, a Methodology és a Future Directions előzi. A távolságok (0.725–0.736) a lecke 0.71–0.72-es értékeihez hasonlók, és alig különböznek egymástól. `document` típussal a távolságok kisebbek, jobban szétválnak (0.637, 0.662, 0.747), és a Section 2 a második. A darabot `document`, a kérdést `query` típussal kell beágyazni.
- **A „bugs”-kérdésre Claude nem talált ki számot.** A keresés jól működött (Section 2 az első), de a jelentésben nincs benne, hány hibát javítottak. Claude ezt kimondta, és elmondta, ami valóban benne van. Ez a promptban kért „ne találj ki adatot” utasítás és a jó darab együttes eredménye. A 35. lecke elméleti promptjára (ott egyetlen, „infection vectors”-ról szóló mondat volt a kontextus) ugyanez lenne a helyes válasz.
- **A pontos azonosítóra is jól keresett, de ez könnyű eset volt.** Az INC-2023-Q4-011 a Section 10 címében is szerepel („Incident Response Report: INC-2023-Q4-011”), és a darab egésze erről az incidensről szól. A Section 2 a második: abban a szövegben háromszor is előfordul az azonosító, mégis hátrébb került, mert a témája más. Az embedding a jelentést hasonlítja, nem a karaktersorozatot. Ha egy azonosító csak egy félmondatban szerepel, a szemantikus keresés könnyen elvétheti. Erre jön a 37. lecke BM25 szövegkeresése.
- **Olcsó.** Claude három válasza 0,12 cent, a Voyage-tokenek az ingyenes keretből mentek. A két 15 darabos beágyazás 7 ezer token volt, a fizetési mód nélküli percenkénti 10 ezres korlát alatt.

## Amit magammal viszek

- **A RAG öt (hat) lépése kódban:** darabolás → batch embedding → vektortár (vektor + szöveg) → a kérdés embeddingje → keresés → prompt.
- **A tárban a szöveg (vagy hivatkozás) is kell,** nem csak a vektor.
- **`document` a darabhoz, `query` a kérdéshez.** A lecke alapértelmezett paramétere ezt elrontja, és mérhetően rosszabb sorrendet ad.
- **Egy helyett néhány darab (k = 3).** A legjobb találat lehet egy általános összefoglaló; a második-harmadik hozza a lényeget.
- **„Ha nincs benne, mondd ki”:** a RAG-prompt fontos része, mert a keresés nem garantálja, hogy a válasz a darabokban van.

## Buktatók

- **A lecke kódjában a darabok is `query` típusúak.** A Python `generate_embedding(text, model, input_type="query")` alapértelmezését a darabokra is használja. Nem okoz hibát, csak rosszabb keresést.
- **API-kulcsok:** a Claude-kulcs a felhasználói környezeti változóban van, ezt a Git Bash nem látja, ezért PowerShellből futtattam. A Voyage-kulcs az `appsettings.Local.json`-ból jön.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[37. lecke: BM25 lexical search](https://academy.claude.com/courses/building-with-the-claude-api/bm25-lexical-search)
