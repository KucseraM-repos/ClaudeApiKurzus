# 34 – Text embeddings

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/text-embeddings
- **Típus:** kódos lecke (kb. 9 perc). Az első külső (nem Anthropic) szolgáltatás a kurzusban.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10)
- **Az embedding-kliens:** [`Rag/VoyageEmbeddingClient.cs`](../../ClaudeApiKurzus/Rag/VoyageEmbeddingClient.cs), pillanatkép: [`code/34-VoyageEmbeddingClient.cs`](code/34-VoyageEmbeddingClient.cs)
- **Vektorműveletek:** [`Rag/VectorMath.cs`](../../ClaudeApiKurzus/Rag/VectorMath.cs), pillanatkép: [`code/34-VectorMath.cs`](code/34-VectorMath.cs)
- **Beállítások:** [`AppSettings.cs`](../../ClaudeApiKurzus/AppSettings.cs), [`appsettings.json`](../../ClaudeApiKurzus/appsettings.json); a kulcs a gitignore-olt `appsettings.Local.json`-ban
- **A lecke kódja:** [`code/34-text-embeddings.cs`](code/34-text-embeddings.cs)
- **Állapot:** ✅ 2026-11-24

## Miről szól

A darabolás után meg kell találni, melyik darab releváns a kérdéshez. Ez keresési feladat. A leggyakoribb megoldás a **szemantikus keresés**: nem szóegyezést keres, mint a kulcsszavas keresés, hanem a kérdés és a darabok **jelentését** hasonlítja össze. Ehhez kellenek az embeddingek.

**Az embedding** egy szöveg jelentésének számszerű ábrázolása:

1. a szöveget egy embedding-modellnek adjuk;
2. a modell egy hosszú számlistát ad vissza (ez az embedding);
3. minden szám −1 és +1 közé esik;
4. a számok a szöveg különböző tulajdonságait jelölik.

Minden szám egyfajta „pontszám” a szöveg valamilyen tulajdonságára. A fontos megkötés: **nem tudjuk pontosan, melyik szám mit jelent.** Elképzelhetjük úgy, hogy az egyik azt méri, „mennyire vidám a szöveg”, a másik azt, „mennyire szól az óceánokról”, de ezek csak szemléltető példák. A dimenziók jelentését a modell tanulja meg, és ember számára nem értelmezhető.

**VoyageAI.** Az Anthropic nem készít embeddinget, a javasolt szolgáltató a VoyageAI. Kell hozzá külön fiók és API-kulcs, ingyenesen lehet kezdeni. A kurzus kódja:

```python
client = voyageai.Client()

def generate_embedding(text, model="voyage-3-large", input_type="query"):
    result = client.embed([text], model=model, input_type=input_type)
    return result.embeddings[0]
```

A következő lépés (35. lecke): hogyan hasonlítjuk össze az embeddingeket, hogy megtaláljuk a kérdéshez leginkább hasonló darabokat.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `voyageai` csomag | `VoyageEmbeddingClient`: `HttpClient` + `POST https://api.voyageai.com/v1/embeddings` | C#-hoz nincs hivatalos Voyage SDK |
| `VOYAGE_API_KEY` a `.env`-ben | `appsettings.Local.json` → `VoyageAI:ApiKey` (gitignore), tartalékként a `VOYAGE_API_KEY` környezeti változó | Kényelmesebb bemásolni, és nem kerül a repóba (`AppSettings.Load()`: JSON → Local JSON → környezeti változók) |
| `model="voyage-3-large"` | `voyage-4-large` | A 3-as már a régebbi generáció, ingyenes keret nélkül (0,18 USD / millió token). A 4-es a Voyage szerint a legjobb általános és többnyelvű modell, 200 millió ingyenes tokennel |
| `generate_embedding(text)` | `GenerateEmbeddingAsync(text)` | Egy szöveg, alapból `input_type = "query"` |
| `client.embed([...])` | `EmbedAsync(inputs, inputType, outputDimension)` | Egy kérésben akár 1000 szöveg; az eredményt a válasz `index` mezője szerint rendezem |
| (nincs a leckében) | 429-nél várakozás és újrapróbálás | Fizetési mód nélkül percenként 3 kérés és 10 ezer token a korlát |
| (nincs a leckében) | `VectorMath.Norm`, `Dot`, `CosineSimilarity` | Az embeddingek vizsgálatához és a 35. leckéhez |

## A kód lényege

**A REST-hívás:** a kérés és a válasz egy-egy `record`, a JSON-nevek a Voyage dokumentációjából.

```csharp
EmbeddingRequest request = new(inputs, model, inputType, outputDimension);   // input, model, input_type, output_dimension
HttpResponseMessage response = await _http.PostAsJsonAsync("embeddings", request, cancellationToken);
…
EmbeddingResponse result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken);
TotalTokens += result.Usage.TotalTokens;
return result.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToArray();
```

Az `input_type` a Voyage oldalán egy utasítást illeszt a szöveg elé:
- `query` → „Represent the query for retrieving supporting documents: ”;
- `document` → „Represent the document for retrieval: ”.

A kérdés tehát `query`, a keresendő darab `document` típusú embeddinget kap.

**Kéréskorlát:** 429-es válasznál a `Retry-After` fejléc szerint vár (ha nincs ilyen fejléc, 21 másodpercet), legfeljebb ötször. A várakozásról a kliens a `Log` callbackkel szól, a konzolra maga nem ír.

**A beállítások:**

```csharp
public static IConfiguration Load() => new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile("appsettings.Local.json", optional: true)
    .AddEnvironmentVariables()
    .Build();
```

**A program négy vizsgálata:**

1. egy embedding a „Section 2” szakaszra: dimenzió, értéktartomány, hossz;
2. ugyanaz 256 dimenzióval;
3. ugyanaz a kérés még egyszer (determinizmus);
4. előzetes a 35. leckéhez: a 15 szakasz `document`, három kérdés `query` embeddingje, koszinusz-hasonlóság szerint rendezve.

## Kimenet

```text
1. Embedding (voyage-4-large, input_type=query) a „Section 2” szakaszra (1245 kar):
   dimenzió: 1024
   első 8 szám: [0.0245, -0.0267, 0.0134, 0.0342, 0.0451, 0.0041, 0.0215, 0.0146, …]
   tartomány: -0.0811 … 0.1285, átlagos |érték|: 0.0251
   hossz (L2-norma): 1.000000

2. Ugyanez output_dimension=256-tal:
   dimenzió: 256, hossz: 1.000000
   koszinusz a 1024-es vektor első 256 elemével: 1.000000

3. Ugyanaz a kérés újra: koszinusz 1.000000, eltérő elemek: 60 / 1024

   [VoyageAI 429 (kéréskorlát), várakozás 21 mp, 1. újrapróbálás]
   [VoyageAI 429 (kéréskorlát), várakozás 21 mp, 2. újrapróbálás]
   [VoyageAI 429 (kéréskorlát), várakozás 21 mp, 3. újrapróbálás]
4. Kérdés → a 15 szakasz közül a 3 leghasonlóbb (koszinusz):
   > How many bugs did engineers fix this year?
     0.332  Section 2: Software Engineering - Project Phoenix Stability Enhancemen…
     0.298  Executive Summary
     0.187  Methodology
     (a legkevésbé hasonló: 0.017  Section 7: Historical Research - Re-evaluating the Galveston Accords (…)
   > Hány hibát javítottak a mérnökök idén?
     0.367  Section 2: Software Engineering - Project Phoenix Stability Enhancemen…
     0.247  Executive Summary
     0.201  Section 6: Product Engineering - Finalizing Model Zircon-5 Specificati…
     (a legkevésbé hasonló: -0.000  Annual Interdisciplinary Research Review: Cross-Domain Insights)
   > What did the team learn about the rare neurodegenerative syndrome?
     0.441  Section 1: Medical Research - Understanding XDR-471 Syndrome
     0.281  Executive Summary
     0.182  Table of Contents
     (a legkevésbé hasonló: 0.034  Section 3: Financial Analysis - Q3 Performance and Outlook)

Voyage-tokenek összesen: 4443 (a voyage-4-large első 200 millió tokenje ingyenes)
```

(Az első két 429-es üzenet a program elejéről, az előző futás kéréseinek percéből maradt; itt kihagytam.)

## Az eredmény értelmezése

- **1024 szám, de messze nem ±1 között.** A lecke szerint a számok −1 és +1 közé esnek. Ez igaz, de ennél többet is tudunk: a legnagyobb érték 0,13, az átlagos abszolút érték 0,025. Ennek oka, hogy a vektor hossza pontosan 1: ha 1024 szám négyzetösszege 1, akkor egy-egy szám jellemzően 1/√1024 ≈ 0,03 körül van.
- **Az embeddingek egységvektorok.** A Voyage dokumentációja ezt nem mondja ki, de mérve mindhárom vektor hossza 1,000000. Ezért a skaláris szorzat itt egyenlő a koszinusz-hasonlósággal, a 35. leckében elég lesz a szorzat.
- **A 256 dimenziós vektor a teljes vektor eleje, újranormálva** (koszinusz = 1,000000). Ez az úgynevezett Matryoshka-embedding: a fontosabb információ az első dimenziókban van, így a vektor levágható. Négyszer kevesebb tárhely, kevés minőségvesztéssel. Nagy darabszámnál ez számít.
- **Majdnem determinisztikus.** Ugyanarra a kérésre a koszinusz 1,000000, de 1024-ből 24, egy másik futásban 60 szám az utolsó jegyekben eltért. Ez a szerveroldali lebegőpontos számolás zaja. A keresésre nincs hatása, de embeddingeket bitre pontosan összehasonlítani (pl. gyorsítótár-kulcsként) nem szabad.
- **A szemantikus keresés működik, nyelvtől függetlenül.** A „Hány hibát javítottak a mérnökök idén?” magyar kérdés az angol szoftveres szakaszt találta meg, sőt nagyobb pontszámmal (0,367), mint az angol változat (0,332). A „bug” szó a jelentésben sem szerepel; a szakasz hibakódokról, javításokról és stabilitásról szól, és a modell ezt kapcsolta össze. Az orvosi kérdés („rare neurodegenerative syndrome”) az XDR-471-es szakaszt találta meg a legnagyobb pontszámmal (0,441). Ez könnyű eset volt, mert a szakasz szövegében szó szerint szerepel a „rare neurodegenerative condition”.
- **A vezetői összefoglaló mindhárom kérdésnél a második.** Ezt a 33. leckében előre jeleztük: az összefoglaló minden témát érint, ezért mindenhez hasonlít egy kicsit. A tartalomjegyzék is felbukkan (0,182).
- **A pontszámok relatívak.** A legjobb találat 0,33–0,44, a legrosszabb 0 körül. A koszinusz nem százalék, és nincs univerzális küszöb: a sorrend számít, és az, hogy a legjobb találat mennyivel jobb a többinél.
- **Olcsó.** Az egész futás 4443 Voyage-token volt, az ingyenes keretből. A korlátot az idő jelenti: fizetési mód nélkül percenként 3 kérés.

## Amit magammal viszek

- **Embedding = egységvektor a „jelentés-térben”.** A hasonló jelentésű szövegek vektorai közel esnek egymáshoz, nyelvtől függetlenül (a többnyelvű modelleknél).
- **`query` és `document`:** a kérdést és a keresendő szöveget más-más típussal ágyazzuk be.
- **A dimenzió csökkenthető** (`output_dimension`), ez a tárhely és a minőség közti kompromisszum.
- **Külső szolgáltatásnál a kéréskorlát a kód része.** A 429 kezelése nélkül a program már a negyedik kérésnél elszállt.
- **A kulcs helye:** `appsettings.Local.json`, gitignore-ban. A repóba csak a kulcs nélküli sablon kerül.

## Buktatók

- **429 TooManyRequests.** Fizetési mód nélkül 3 kérés/perc és 10 ezer token/perc a korlát. Az első futás a 4. kérésnél ezzel állt le, utána tettem bele az újrapróbálást. Az egész futás így kb. 2,5 perc. A hibaüzenet szerint fizetési mód megadása után is megmarad az ingyenes keret, és néhány perc múlva nő a korlát. Ez a te döntésed, a kurzushoz nem kell.
- **A hibaüzenet és a dokumentáció eltér.** A 429-es üzenet „200M tokens for Voyage series 3”-at említ, az árlista szerint viszont a 4-es generáció (`voyage-4-large`, `voyage-4`, `voyage-4-lite`) kapja a 200 millió ingyenes tokent, a régebbi modellek nem. Az árlistát tekintem mérvadónak.
- **Az `appsettings.Local.json` csak akkor kerül a kimenetbe, ha létezik** (feltételes `None` elem a csproj-ban). A kulcs bemásolása után újra kell fordítani, hogy a frissített fájl a `bin` mappába kerüljön.
- **A `Microsoft.Extensions.Configuration.*` 11.0.0-s csomagok** gond nélkül mennek a net10.0-s projekttel.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[35. lecke: The full RAG flow](https://academy.claude.com/courses/building-with-the-claude-api/the-full-rag-flow)
