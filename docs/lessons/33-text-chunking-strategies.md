# 33 – Text chunking strategies

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/text-chunking-strategies
- **Típus:** kódos lecke (kb. 10 perc), API-hívás nélkül.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10)
- **A darabolók:** [`Rag/TextChunker.cs`](../../ClaudeApiKurzus/Rag/TextChunker.cs), pillanatkép: [`code/33-TextChunker.cs`](code/33-TextChunker.cs)
- **A lecke kódja:** [`code/33-text-chunking-strategies.cs`](code/33-text-chunking-strategies.cs)
- **Mintadokumentum:** [`report.md`](../../ClaudeApiKurzus/report.md), a lecke `report.zip` letöltéséből (kitalált, angol nyelvű éves jelentés, 10 szakasz)
- **Állapot:** ✅ 2026-11-24

## Miről szól

A darabolás a RAG egyik legfontosabb lépése: ha rossz darabok készülnek, rossz kontextus kerül a promptba, és a modell rossz választ ad. A lecke példája: egy dokumentumban orvosi és szoftverfejlesztési szakasz is van. Rossz darabolásnál a „Hány bugot javítottak a mérnökök idén?” kérdésre az orvosi szakasz jöhet, csak mert ott is szerepel a „bug” szó, más értelemben.

A stratégiák:

| Stratégia | Hogyan vág | Előny | Hátrány |
|---|---|---|---|
| **Méret szerinti** | egyforma hosszú karaktersorozatok, opcionális átfedéssel | egyszerű, bármilyen szövegen működik (kódon is) | szót, mondatot vág ketté; a címsor elszakadhat a tartalmától |
| **Szerkezet szerinti** | a dokumentum szerkezete mentén (Markdownban `## ` címsorok) | a legtisztább, értelmes darabok | csak akkor működik, ha a szerkezet garantált |
| **Szemantikus** | mondatokra bont, és NLP-vel összetartozó mondatcsoportokat képez | a legrelevánsabb darabok | számításigényes, bonyolult |
| **Mondat szerinti** | regexszel mondatokra bont, majd csoportosít, opcionális átfedéssel | jó középút a legtöbb szöveghez | a regex nem tökéletes |

Az **átfedés** a méret szerinti darabolás gyengéjét enyhíti: minden darab tartalmaz egy kicsit a szomszédjából is, így a határon lévő szöveg teljes környezettel kerül legalább az egyik darabba.

**Melyiket válasszuk?**

- **Szerkezet szerinti:** ha mi felelünk a dokumentum formátumáért (pl. belső jelentések).
- **Mondat szerinti:** a legtöbb szöveges dokumentumhoz.
- **Méret szerinti, átfedéssel:** a legmegbízhatóbb tartalék, bármilyen tartalomra. Élesben gyakran ez a választás, mert egyszerű és nem töri el a folyamatot.

Nincs egyetlen „legjobb” stratégia: a dokumentumoktól, a felhasználási módtól és attól függ, mennyi bonyolultságot vállalunk a jobb darabokért.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `chunk_by_char(text, chunk_size=150, chunk_overlap=20)` | `TextChunker.ChunkByChar(text, 150, 20)` | Ugyanaz a logika, plusz paraméter-ellenőrzés |
| `chunk_by_sentence(text, 5, 1)`, `re.split(r"(?<=[.!?])\s+", text)` | `TextChunker.ChunkBySentence(text, 5, 1)`, `[GeneratedRegex]` | A végén nem ad felesleges darabot, és az üres „mondatokat” elhagyja |
| `chunk_by_section`: `re.split(r"\n## ", text)` | `TextChunker.ChunkBySection(text)`: vágás a `## ` sorok előtt (`(?=^## )`) | A Python-változat a `## ` jelet eldobja; nálam minden darab a saját címsorával kezdődik |
| Szemantikus darabolás (csak leírás) | – | A lecke sem valósítja meg. Embeddingekkel (34. lecke) lehetne |
| `report.md` a notebook mellett | `report.md` a projektben, `CopyToOutputDirectory`-val a kimenetbe másolva | A program az `AppContext.BaseDirectory`-ból olvassa, a munkakönyvtártól függetlenül |

## A kód lényege

**A méret szerinti darabolás:**

```csharp
public static List<string> ChunkByChar(string text, int chunkSize = 150, int chunkOverlap = 20)
{
    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chunkOverlap, chunkSize);
    …
    while (start < text.Length)
    {
        int end = Math.Min(start + chunkSize, text.Length);
        chunks.Add(text[start..end]);
        start = end < text.Length ? end - chunkOverlap : text.Length;
    }
}
```

A Python-változatban, ha `chunk_overlap >= chunk_size`, a `start_idx` nem halad előre, és a ciklus végtelen lesz. Nálam ilyenkor `ArgumentOutOfRangeException` jön.

**A mondat szerinti darabolás:** a Python-ciklus nem áll meg, amikor egy darab elérte a szöveg végét. Átfedésnél így a végén még egy darab készülhet, ami teljesen benne van az előzőben. Nálam a ciklus ilyenkor kilép:

```csharp
for (int start = 0; start < sentences.Length; start += maxSentencesPerChunk - overlapSentences)
{
    int end = Math.Min(start + maxSentencesPerChunk, sentences.Length);
    chunks.Add(string.Join(" ", sentences[start..end]));
    if (end == sentences.Length)
        break;
}
```

**A szakasz szerinti darabolás:** a regex egy nulla szélességű előretekintés, a `## ` sorok előtt vág, így a címsor a darabban marad:

```csharp
[GeneratedRegex(@"(?=^## )", RegexOptions.Multiline)]
private static partial Regex SectionStart();
```

**Az összehasonlítás (`Program.cs`):** a négy beállítás (méret 150/20 és 1000/100, mondat 5/1, szakasz) darabszáma és hossza. Emellett két mérőszám:

- **szót vág:** a darab szó közepén kezdődik vagy végződik;
- **szakaszhatárt átlép:** a darab belsejében új `## ` szakasz kezdődik.

Végül a „Section 2: Software Engineering” határán lévő darabok és a regex hibái.

## Kimenet

```text
report.md: 18305 karakter, 82 sor, 130 „mondat”, 14 szakaszcím (##)

Stratégia                         darab    min  átlag    max  szót vág  szakaszhatárt átlép
Méret (150 kar, 20 átfedés)         141    105    150    150       131                   17
Méret (1000 kar, 100 átfedés)        21    305    967   1000        19                   14
Mondat (5 mondat, 1 átfedés)         33    237    701   1023         –                   15
Szakasz (## címsor)                  15     69   1218   2187         0                    0

A „Section 2: Software Engineering” címsort tartalmazó darab(ok) eleje és vége:
  Méret (150 kar, 20 átfedés):
    „.  Table of Contents⏎3.  Methodology⏎4.  Section 1: Medical Research - … ding XDR-471 Syndrome⏎5.  Section 2: Software Engineering - Project Ph” (150 kar)
    „derstanding.⏎⏎## Section 2: Software Engineering - Project Phoenix Sta … ancements⏎⏎The Software Engineering division dedicated considerable ef” (150 kar)
  Méret (1000 kar, 100 átfedés):
    „romising biomarker results. Finally, **Cybersecurity Analysis** addres … ection 9: Pharmaceutical Development - Compound CTX-204b Phase IIa Upd” (1000 kar)
    „ymptom severity and marker expression levels, measured via quantitativ …  Project Phoenix. Recurring issues, particularly `ERR_MEM_ALLOC_FAIL_0” (1000 kar)
  Mondat (5 mondat, 1 átfedés):
    „Table of Contents⏎3. Methodology⏎4. Section 1: Medical Research - Unde … ments⏎6. Section 3: Financial Analysis - Q3 Performance and Outlook⏎7.” (237 kar)
    „These results provide a much-needed foundation for future clinical str … ry data caching algorithm and suboptimal database indexing strategies.” (861 kar)
  Szakasz (## címsor):
    „## Table of Contents⏎⏎1.  Executive Summary⏎2.  Table of Contents⏎3.   … ybersecurity Analysis - Incident Response Report⏎14. Future Directions” (856 kar)
    „## Section 2: Software Engineering - Project Phoenix Stability Enhance … eam also assisted with helping regarding the INC-2023-Q4-011 incident.” (1245 kar)

Szakaszdarabok, amelyekben előfordul a „Software Engineering” kifejezés:
  ## Executive Summary
  ## Table of Contents
  ## Section 2: Software Engineering - Project Phoenix Stability Enhance
  ## Section 6: Product Engineering - Finalizing Model Zircon-5 Specific
  ## Future Directions

Átfedés két szomszédos darab között (méret, 150/20):
  3. darab vége:  „…allenges that transcend traditional disc”
  4. darab eleje: „end traditional disciplinary boundaries.…”

A 6 legrövidebb „mondat” (itt látszanak a regex hibái):
  „2.”
  „3.”
  „4.”
  „Methodology⏎4.”
  „Executive Summary⏎2.”
  „Table of Contents⏎3.”

9 mondat, 5-ös csoportok, 1 átfedés:
  Python-logika: 1,2,3,4,5 | 5,6,7,8,9 | 9
  C#-változat:   1,2,3,4,5 | 5,6,7,8,9
  Átfedés = darabméret: ArgumentOutOfRangeException (a Pythonban végtelen ciklus) – chunkOverlap ('100') must be less than '100'. …
```

(A 18 305 karakter és a fájl 18 308 bájtja közti különbség három, UTF-8-ban kétbájtos karakter.)

## Az eredmény értelmezése

- **A lecke példája élőben: kevert darabok.** A mondat szerinti darabolásnál a „Section 2” címsort tartalmazó darab az orvosi szakasz végével kezdődik („These results provide a much-needed foundation for future clinical str…”), és a szoftveres szakasz elejével végződik. Az 1000 karakteres darabnál ugyanez a helyzet. Egy ilyen darab mindkét témájú kérdésre „találat” lehet, és félig irreleváns kontextust visz a promptba.
- **Az átfedés a kontextust javítja, a szóvágást nem.** A 150 karakteres darabok 93%-a (141-ből 131) szó közepén kezdődik vagy végződik, átfedéssel együtt is. Az átfedés annyit ad, hogy a határon lévő szöveg („traditional disciplinary”) legalább az egyik darabban egészben megvan.
- **A kis darab nem tudja, hova tartozik.** A 150 karakteres darabok egy-két tagmondatnyiak, címsor nélkül. A „The Software Engineering division dedicated considerable ef…” darab még tudja, hogy szoftveres. A következő darabok viszont már csak a „Project Phoenix” nevet, hibakódokat (`ERR_MEM_ALLOC_FAIL_0x8007000E`) és gyorsítótárazást említenek, a szakasz címe nélkül. A darabméret nem csak technikai paraméter: azt is eldönti, mennyi kontextus marad egy darabban.
- **A szakasz szerinti darabolás itt a legjobb,** mert a jelentés jól formázott Markdown. Egyik darab sem lép át szakaszhatárt, és minden darab a saját címével kezdődik. Az első darab (69 karakter) csak a főcím (`# …`), mert az még az első `## ` előtt van. A darabok hossza viszont nagyon eltér (69–2187 karakter). Egy hosszú szakasz sok témát tartalmazhat, egy rövid kevés információt.
- **A „Software Engineering” öt szakaszdarabban is szerepel:** a saját szakaszán kívül a vezetői összefoglalóban, a tartalomjegyzékben, a Product Engineering és a Future Directions szakaszban. A tartalomjegyzék és az összefoglaló minden témát érint, ezért szinte minden keresésre „találat” lehet, holott a kérdésre ritkán adnak választ. Ez a keresés (35–38. lecke) problémája, de a darabolásnál is dönthetünk úgy, hogy a tartalomjegyzéket kihagyjuk.
- **A mondat-regex a számozott listákon téved.** A tartalomjegyzék „2.  Table of Contents⏎3.  Methodology” sorait mondatoknak nézi: a „2.”, „3.” után szóköz jön, tehát mondatvégnek látja. A 130 „mondatból” több ilyen töredék. Magyar szövegen ehhez jönnének a rövidítések (pl., stb., kb.) és a sorszámnevek („2026. november”), amelyek után szintén pont és szóköz áll.
- **A Python-kód két hibája:** egy felesleges záró darab (9 mondatnál `| 9`), és végtelen ciklus, ha az átfedés nem kisebb a méretnél. Egyik sem súlyos a lecke példáiban, de egy könyvtári függvénynél ezek a határesetek számítanak.

## Amit magammal viszek

- **A darabolás a RAG minőségét határozza meg:** amit rosszul vágunk szét, azt a kereső sem tudja jól megtalálni.
- **Ha a szerkezet garantált, szerkezet szerint vágjunk,** és a címsor maradjon a darabban.
- **Ha nem garantált, méret szerint, átfedéssel.** Elég nagy darabokkal ahhoz, hogy egy darab önmagában is értelmes legyen.
- **Hibrid megoldás:** szakaszonként vágni, és a túl hosszú szakaszokat azon belül méret vagy mondat szerint tovább bontani, a szakasz címét minden résznél megtartva. A lecke nem említi, de a mért adatok (69–2187 karakteres szakaszok) ebbe az irányba mutatnak.
- **A mondatbontás nyelvfüggő.** Magyar szövegen a pont nem megbízható mondatvég-jel.

## Buktatók

- **A `report.zip` a kurzus letöltése.** Egy saját mappába töltöttem le, megnéztem a tartalmát (egyetlen 18 KB-os `report.md`), és csak utána másoltam a projektbe.
- **A szóvágás a mondatdaraboknál nem mérhető** a nyers szövegen, mert a mondatokat szóközzel fűzzük össze (az eredeti sortörések helyett). Ezért a táblázatban „–” áll. Mondathatáron vágunk, így szóvágás nem is fordulhat elő.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[34. lecke: Text embeddings](https://academy.claude.com/courses/building-with-the-claude-api/text-embeddings). Ott derül ki, hogyan hasonlítjuk össze a darabokat a kérdéssel, és hogy C#-ban mivel készítünk embeddinget.
