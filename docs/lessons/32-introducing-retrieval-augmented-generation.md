# 32 – Introducing Retrieval Augmented Generation

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/introducing-retrieval-augmented-generation
- **Típus:** elméleti, kód nélkül (kb. 5 perc). Az 5. fejezet (RAG and Agentic Search) nyitóleckéje.
- **Állapot:** ✅ 2026-11-23

## Miről szól

A **RAG** (Retrieval Augmented Generation, keresővel kiegészített szöveggenerálás) olyan dokumentumokhoz való, amelyek túl nagyok ahhoz, hogy egyben a promptba kerüljenek. A RAG a dokumentumot darabokra (chunkokra) bontja, és egy kérdéshez csak a releváns darabokat adja a modellnek.

**A probléma.** Van egy 800 oldalas pénzügyi jelentésünk, és azt kérdezzük: „Milyen kockázati tényezői vannak a cégnek?” A választ tartalmazó részt valahogy a modell elé kell juttatni.

**1. megoldás: minden a promptba.** A dokumentum teljes szövege a kérdés mellé kerül:

```text
Answer the user's question about the financial document.

<user_question>
{user_question}
</user_question>

<financial_document>
{financial_document}
</financial_document>
```

Ennek korlátai:

- a prompt hossza felülről korlátos, a dokumentum túl hosszú lehet;
- a modell nagyon hosszú promptnál kevésbé hatékony;
- a nagyobb prompt drágább;
- és lassabb is.

**2. megoldás: darabolás (RAG).** Két lépésből áll:

1. **Előfeldolgozás, egyszer:** a dokumentumot darabokra bontjuk.
2. **Kérdésenként:** megkeressük a kérdéshez leginkább illő darabokat, és csak ezek kerülnek a promptba.

A kockázatos kérdésnél a keresés megtalálja a „Risk Factors” fejezetet, és csak az megy a modellnek.

| Előnyök | Kihívások |
|---|---|
| A modell csak a lényeges tartalomra figyel | Kell egy előfeldolgozó lépés a daraboláshoz |
| Nagyon nagy dokumentumokra is skálázódik | Kell egy kereső, ami megtalálja a „releváns” darabokat |
| Több dokumentummal is működik | A kiválasztott darabokból hiányozhat a szükséges környezet |
| Kisebb prompt: olcsóbb és gyorsabb | Sokféleképpen lehet darabolni: melyik a legjobb? |

Darabolni lehet például egyforma méretű részekre, vagy a dokumentum szerkezete (címsorok, fejezetek) mentén. Mindkettőnek vannak előnyei és hátrányai, ezeket az adott alkalmazásra kell kiértékelni.

**Mikor éri meg?** A RAG sok technikai döntéssel és több munkával jár, mint a „mindent a promptba” megoldás. Akkor éri meg, ha nagyon nagy vagy sok dokumentummal dolgozunk, vagy ha a költség és a sebesség számít. A lecke összegzése: **a RAG az egyszerűséget skálázhatóságra és hatékonyságra cseréli.**

## A mi helyzetünk számokban

A lecke érvei 2026-ban is állnak, de érdemes megnézni, mit jelentenek a mi modellünkkel (`claude-haiku-5-5`):

- **A kontextusablak 1M token.** Egy 800 oldalas angol dokumentum (oldalanként kb. 500 token) kb. 400 ezer token, tehát elférne. A „hard limit” érv tehát ma kevésbé szigorú, mint a lecke készültekor. Viszont magyarul a szöveg kb. kétszer annyi token ([07](07-response-streaming.md)), és a több dokumentum összeadódik.
- **100 ezer token fölött az árak ötszörösre ugranak.** A Haiku 5.5 ára 100K tokenig $0.10 / $0.50 per millió token, fölötte $0.50 / $2.50. A „drágább” érv tehát nem csak arányosan igaz: egy kérdés a teljes 400K-s dokumentummal kb. 20 cent csak inputként. Egy RAG-prompt, néhány darabbal (kb. 3000 token), kb. 0,03 cent. Ez nagyjából hétszázszoros különbség, kérdésenként.
- **A „hosszú promptnál kevésbé hatékony” érv a gyakorlatban is jelentkezik.** A 3. fejezetben láttuk, hogy a prompt minősége mérhetően számít. A releváns rész megtalálása egy hosszú szövegben a modellnek is nehezebb, mint egy rövidben.

(A promptgyorsítótár, a 43–45. lecke, a „mindent a promptba” megoldást ismételt kérdéseknél olcsóbbá teheti. Ezt a fejezet végén érdemes lesz összevetni a RAG-gal.)

## Amit magammal viszek

- **A RAG két fázisa:** egyszeri előfeldolgozás (darabolás, indexelés) és kérdésenkénti keresés + generálás.
- **A modell csak azt tudja, amit a promptban lát.** Ha a kereső rossz darabot talál, a válasz is rossz lesz, bármilyen jó a modell. A RAG minősége nagyrészt a keresés minőségén múlik.
- **Nem mindig kell RAG.** Kis dokumentumnál a „mindent a promptba” az egyszerűbb és jobb. A döntés: méret, darabszám, költség, sebesség.
- **A darabolás tervezési kérdés,** nincs egyetlen jó megoldás. Ezt a 33. lecke részletezi.

## Hogyan folytatódik az 5. fejezet C#-ban

- **Darabolás (33.):** sima C#: méret, mondat vagy szerkezet (Markdown-címsorok) szerinti felosztás.
- **Embeddingek (34.):** az Anthropicnak nincs saját embedding-modellje, a kurzus a VoyageAI-t használja. C#-ban ehhez nincs hivatalos SDK, a REST API-t `HttpClient`-tel kell hívni. Alternatíva lehet egy helyi modell is. Ezt a 34. leckénél kell eldönteni.
- **Keresés (35–38.):** vektoros hasonlóság (koszinusz), BM25 szövegkeresés, majd a kettő kombinálása. Mindez C#-ban kis saját kóddal megírható, külső vektoradatbázis nélkül.

## Következő lépés

[33. lecke: Text chunking strategies](https://academy.claude.com/courses/building-with-the-claude-api/text-chunking-strategies)
