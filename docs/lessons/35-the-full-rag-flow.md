# 35 – The full RAG flow

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/the-full-rag-flow
- **Típus:** elméleti (kb. 6 perc). A teljes RAG-folyamat egy elképzelt, kétdimenziós embeddinggel.
- **Ellenőrzés:** [`code/35-the-full-rag-flow.cs`](code/35-the-full-rag-flow.cs): a lecke számpéldája újraszámolva, és a két példamondat a valódi Voyage-modellel
- **Vektorműveletek (bővítve):** [`Rag/VectorMath.cs`](../../ClaudeApiKurzus/Rag/VectorMath.cs), pillanatkép: [`code/35-VectorMath.cs`](code/35-VectorMath.cs)
- **Állapot:** ✅ 2026-11-24

## Miről szól

A lecke a darabolás és az embeddingek után a teljes folyamatot mutatja be, hat lépésben. Az első három lépés előfeldolgozás (egyszer, előre), a második három kérdésenként fut.

| # | Lépés | A lecke példájában |
|---|---|---|
| 1 | **Darabolás** | Két szakasz: orvosi („…XDR-47, a 'bug' we have not seen before”) és szoftveres („…studying various infection vectors in our distributed systems”) |
| 2 | **Embedding** | Egy elképzelt, tökéletes modell két számmal: [mennyire orvosi, mennyire szoftveres]. Orvosi: [0.97, 0.34] (a „bug” miatt van benne egy kis szoftver), szoftveres: [0.30, 0.97] (az „infection vectors” miatt van benne egy kis orvosi) |
| 2b | **Normalizálás** | Az API minden vektort 1 hosszúra skáláz: [0.944, 0.331] és [0.295, 0.955]. Ezek egy egységkör pontjai |
| 3 | **Tárolás vektoradatbázisban** | Számlisták tárolására, összehasonlítására és keresésére optimalizált adatbázis. Itt az előfeldolgozás véget ér, és várunk a kérdésre |
| 4 | **A kérdés embeddingje** | „…what did the software engineering dept do this year?” → [0.1, 0.89], normalizálva [0.112, 0.993] |
| 5 | **Hasonló embeddingek keresése** | Az adatbázis a szoftveres szakaszt adja vissza, mert az van a legközelebb |
| 6 | **A végső prompt** | A kérdés és a talált darab együtt megy Claude-nak |

**Koszinusz-hasonlóság:** a két vektor közti szög koszinusza.
- Az értéke −1 és 1 között van.
- 1 közelében: nagyon hasonló; −1 közelében: nagyon különböző; 0: merőleges, nincs kapcsolat.
- A példában a kérdés a szoftveres darabbal 0.983, az orvosival csak 0.398 (a lecke szerint).

**Koszinusz-távolság** = 1 − koszinusz-hasonlóság. A vektoradatbázisok dokumentációjában gyakran ez szerepel: 0 közelében hasonló, nagyobb értéknél kevésbé.

A végső prompt:

```text
Answer the user's question about the financial document.

<user_question>
How many bugs did engineers fix this year?
</user_question>

<report>
## Section 2: Software Engineering
This division dedicated significant effort to studying various infection vectors in our distributed systems
</report>
```

## A fogalmak nálunk

| Lecke | Nálam | Megjegyzés |
|---|---|---|
| Embedding-modell | `VoyageEmbeddingClient` (34. lecke), `voyage-4-large`, 1024 dimenzió | |
| Normalizálás | A Voyage már normalizált vektort ad (a 34. leckében mérve: hossz = 1,000000). `VectorMath.Normalize` a kétdimenziós példához | |
| Koszinusz-hasonlóság / -távolság | `VectorMath.CosineSimilarity`, `VectorMath.CosineDistance` | |
| Vektoradatbázis | A 36. leckében egy egyszerű memóriabeli lista, teljes összehasonlítással | Néhány tucat darabhoz nem kell adatbázis. Nagyobb méretnél jöhet egy valódi (pl. PostgreSQL + pgvector, Qdrant) |

## Ellenőrzés: a lecke számai és a valódi modell

```text
A. A lecke kétdimenziós példája
   Medical   [0.97, 0.34] → normalizálva [0.944, 0.331]
   Software  [0.30, 0.97] → normalizálva [0.295, 0.955]
   Kérdés    [0.10, 0.89] → normalizálva [0.112, 0.994]
              hasonlóság  távolság   (a lecke szerint)
   Software        0.982     0.018   0.983
   Medical         0.434     0.566   0.398
   A 0.398-hoz a kérdésnek 85.9°-os irány kellene; a [0.112, 0.993] iránya 83.6°.

B. Valódi embedding (voyage-4-large, 1024 dimenzió)
   Kérdés                                                          Medical  Software  győztes
   I'm curious about the company. In particular, what did the so…    0.238     0.389  Software (különbség 0.151)
   How many bugs did engineers fix this year?                        0.297     0.243  Medical (különbség 0.054)
   What new bug did the researchers discover?                        0.260     0.226  Medical (különbség 0.034)
   A két szakasz egymáshoz: 0.634

Voyage-tokenek: 87
```

## Az eredmény értelmezése

- **A lecke 0.398-as értéke hibás, helyesen 0.434.** A normalizált vektorokat és a 0.983-at vissza tudtam számolni (0.982, kerekítési különbség). Az orvosi darab hasonlósága viszont 0.1117 · 0.9437 + 0.9937 · 0.3308 ≈ 0.434. A 0.398 egy kb. 2,3 fokkal elforgatott kérdésvektorhoz tartozna. A lecke állításán ez nem változtat, a szoftveres darab így is messze közelebb van, csak a szám pontatlan.
- **A valódi modell a lecke saját kérdésénél a rossz darabot választja.** A 6. lépés promptjában a kérdés már „How many bugs did engineers fix this year?”, nem a 4. lépésbeli „what did the software engineering dept do”. Erre a kérdésre a `voyage-4-large` az **orvosi** darabot hozza (0.297, szemben a szoftveres 0.243-mal), mert abban szerepel a „bug” szó. Ez pontosan a 33. lecke figyelmeztetése, ezúttal mérve. Az elképzelt, „tökéletes” modell jól döntene, a valódi nem mindig.
- **A szoftveres darab erre a kérdésre amúgy sem adna választ.** A darab „infection vectors” vizsgálatáról szól, javított hibák számáról nem. Így a lecke végső promptjára a helyes válasz az lenne, hogy a dokumentum ezt nem tartalmazza. A RAG minősége a darabok tartalmán múlik: ha a válasz nincs a darabban, a keresés nem tudja pótolni.
- **A valódi jelentésen a valódi modell jól döntött** (34. lecke): ott a teljes Section 2 hibákról, javításokról és stabilitásról szól, és a „bugs” kérdés azt hozta. A különbség a darab tartalmában van. Egy-egy mondatos darabnál egy félrevezető szó dönthet, egy teljes szakasznál a teljes tartalom.
- **A valódi pontszámok kicsik és közel vannak egymáshoz.** A különbségek 0.03–0.15, a két darab egymáshoz 0.634 (mindkettő angol nyelvű, céges jelentés-szöveg). A kétdimenziós példa 0.98 kontra 0.43-as tiszta szétválása 1024 dimenzióban nem így néz ki. Ezért fontos, hogy a sorrend számít, és hogy egy darab helyett gyakran a legjobb néhányat adjuk a promptba.

## Amit magammal viszek

- **A RAG két fázisa:** előfeldolgozás (darabolás, embedding, tárolás) és kérdésenkénti lépések (a kérdés embeddingje, keresés, prompt).
- **Ugyanaz az embedding-modell kell** a darabokhoz és a kérdéshez, különben a vektorok nem összehasonlíthatók.
- **Koszinusz-hasonlóság normalizált vektoroknál = skaláris szorzat.** A távolság = 1 − hasonlóság.
- **A tankönyvi számokat érdemes újraszámolni,** és a szemléltető példákat a valódi modellen is kipróbálni. Itt mindkettő eltérést hozott.
- **A keresés gyenge pontja a félrevezető szó** (a lecke és a 33. lecke példája). A 37. lecke BM25 szövegkeresése és a 38. lecke kombinált keresése erre (is) válasz lehet.

## Buktatók

- **A kérdés a 4. és a 6. lépésben más.** Könnyű átsiklani felette, de a valódi modellnél pont ez a különbség dönt.
- **Fizetési mód nélküli Voyage-fiók:** most csak két kérés volt, nem jött 429.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[36. lecke: Implementing the RAG flow](https://academy.claude.com/courses/building-with-the-claude-api/implementing-the-rag-flow)
