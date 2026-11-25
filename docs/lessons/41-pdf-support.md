# 41 – PDF support

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/pdf-support
- **Típus:** kódos lecke (kb. 4 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/41-pdf-support.cs`](code/41-pdf-support.cs)
- **Mintadokumentum:** [`earth.pdf`](../../ClaudeApiKurzus/earth.pdf), a Wikipedia Earth szócikkének 4 oldala (CC BY-SA 4.0, lásd [`earth-credit.txt`](../../ClaudeApiKurzus/earth-credit.txt)), a lecke `earth.zip` letöltéséből. Mellette [`earth.txt`](../../ClaudeApiKurzus/earth.txt): ugyanennek a PDF-nek a `pdftotext`-tel kinyert szövege, összehasonlításhoz.
- **Állapot:** ✅ 2026-11-25

## Miről szól

Claude közvetlenül olvas PDF-et. A kód szinte ugyanaz, mint képeknél (40. lecke), csak négy dolog változik:

- a fájl kiterjesztése `.png` helyett `.pdf`;
- a változó neve `image_bytes` helyett `file_bytes`, az érthetőség kedvéért;
- a blokk típusa `"image"` helyett `"document"`;
- a médiatípus `"image/png"` helyett `"application/pdf"`.

```python
add_user_message(messages, [
    {"type": "document", "source": {"type": "base64", "media_type": "application/pdf", "data": file_bytes}},
    {"type": "text", "text": "Summarize the document in one sentence"},
])
```

**Mit lát Claude a PDF-ben?** Nem csak a szöveget nyeri ki, hanem érti:

- a teljes szöveges tartalmat;
- a beágyazott képeket és diagramokat;
- a táblázatokat és az adataik közötti összefüggéseket;
- a dokumentum szerkezetét és formázását.

A lecke szerint így Claude „egyablakos” megoldás bármilyen információ kinyerésére PDF-ből: összefoglalás, adatelemzés, konkrét tartalom kikeresése.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `{"type": "document", "source": {"type": "base64", "media_type": "application/pdf", "data": …}}` | `new DocumentBlockParam { Source = new Base64PdfSource { Data = base64 } }` | A `type` és a `media_type` mezőt az osztály állítja be, nem lehet elrontani |
| `add_user_message(messages, [document, text])` | `ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = prompt }])` | Ugyanaz, mint a képeknél |
| – | `new DocumentBlockParam { Source = new PlainTextSource { Data = text } }` | Sima szöveg is mehet dokumentumblokkban; ezzel vetettem össze a PDF-et |
| – | Tokenszámlálás (`client.Messages.CountTokens`) | Mennyibe kerül a PDF a kinyert szöveghez képest |
| – | 7 ellenőrző kérdés ismert válasszal, PDF-fel és csak szöveggel | Igaz-e, hogy Claude a képeket és a szerkezetet is látja |

A `DocumentBlockParam` forrása az SDK-ban ötféle lehet: `Base64PdfSource`, `UrlPdfSource` (PDF URL-ről), `PlainTextSource`, `ContentBlockSource` (saját tartalomblokkok) és `FileDocumentSource` (a Files API-ba feltöltött fájl, 46. lecke).

## A kód lényege

**A két dokumentumblokk:**

```csharp
DocumentBlockParam PdfBlock() => new() { Source = new Base64PdfSource { Data = pdfBase64 } };
DocumentBlockParam TextBlock() => new() { Source = new PlainTextSource { Data = pdfText } };

ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = prompt }]);
```

**Az ellenőrző kérdések** kategóriánként, ismert válasszal (a „kulcs” alapján a program maga ellenőriz):

```csharp
("szöveg",    "What percentage of Earth's crust is covered by the ocean?", ["70.8"]),
("táblázat",  "According to the infobox, what is Earth's mean radius?", ["6371", "6 371", "6,371"]),
("kép",       "Which two astronomical symbols are shown for Earth in the infobox? ...", ["⊕", "♁", "cross"]),
("kép",       "What are the dominant colors of the illustration on the last page?", ["red", "orange"]),
("szerkezet", "On which page of the document does the 'Natural history' section begin?", ["4", "four", "fourth"]),
("nincs benne", "What is the population of Earth according to the document?", []),
```

A rendszerprompt: rövid válasz, csak a dokumentum alapján, és ha nincs benne a válasz, mondja meg. A „kép” kérdéseket úgy választottam ki, hogy a válasz **ne** legyen a PDF szövegrétegében: a `pdftotext` a Föld-szimbólumokból csak az „and” szót hagyta meg, a 4. oldali illusztráció színeiről pedig a képaláírás sem szól.

## Kimenet

```text
A. Összefoglalás egy mondatban (a lecke promptja)
   Earth, the third planet from the Sun and the only known object to harbor life, is an ocean world with a dynamic atmosphere and tectonically active crust, formed about 4.5 billion years ago, whose name derives from Old English *eorðe* and has many alternative names and adjectives.

B. Tokenköltség (count_tokens: dokumentum + kérdés mínusz csak a kérdés)
   PDF (4 oldal, 1154 KB base64):  10829 token  (2707 token/oldal)
   Kinyert szöveg (11568 karakter):       4444 token
   A különbség (az oldalképek ára):            6385 token  (1596 token/oldal)

C. Kérdések a dokumentumról (PDF-blokk vs. csak a kinyert szöveg)
   [szöveg] What percentage of Earth's crust is covered by the ocean?
      PDF   ✓ The global ocean covers 70.8% of Earth's crust.
      szöveg ✓ According to the document, the global ocean covers 70.8% of Earth's crust.
   [táblázat] According to the infobox, what is Earth's mean radius?
      PDF   ✓ According to the infobox, Earth's mean radius is 6,371.0 km.
      szöveg ✓ According to the infobox, Earth's mean radius is 6,371.0 km.
   [táblázat] According to the infobox, what percentage of the atmosphere by volume is argon?
      PDF   ✓ According to the infobox, argon makes up 0.9340% of the atmosphere by volume.
      szöveg ✓ According to the infobox, argon makes up 0.9340% of the atmosphere by volume.
   [kép] Which two astronomical symbols are shown for Earth in the infobox? Describe how each looks.
      PDF   ✓ The infobox shows two symbols, **⊕** (a circle with a plus sign inside) and **♁** (a circle sitting on a cross). The document shows only these glyphs and doesn't describe them in more detail.
      szöveg ✗ The document doesn't describe Earth's astronomical symbols. The infobox has a "Symbol" field, but the text extracted from it shows only the word "and," with no symbols described.
   [kép] What are the dominant colors of the illustration on the last page?
      PDF   ✓ The illustration on the last page, an artistic impression of the early Solar System's protoplanetary disk, is dominated by reddish-pink and orange tones, with a dark band of dust running diagonally through the middle.
      szöveg ✗ The document doesn't describe the colors of any illustration. It only includes a caption, "The Blue Marble, Apollo 17, December 1972," and an artistic impression of the early Solar System's protoplanetary disk, without any color details.
   [szerkezet] On which page of the document does the 'Natural history' section begin?
      PDF   ✓ The 'Natural history' section begins on page 4.
      szöveg ✗ The document doesn't include page numbers, so I can't say which page the "Natural history" section begins on. It appears after the Etymology section and the infobox data.
   [nincs benne] What is the population of Earth according to the document?
      PDF   · The document does not state Earth's population.
      szöveg · The document does not state Earth's population. It only says that humans emerged about 300,000 years ago in Africa and have spread across every continent.

Összesen: 118635 input / 1404 output token, 1.26 cent
```

## Az eredmény értelmezése

- **A PDF szöveg + oldalkép.** A 4 oldal 10 829 token, a kinyert szöveg csak 4444. A különbség oldalanként kb. 1600 token, ami nagyjából egy 1000 px körüli kép ára a 40. lecke képlete szerint. Vagyis Claude minden oldalt kétszer kap meg: szövegként és képként. Ettől lát többet, de ettől is drágább: itt 2,4-szer annyiba került, mint a sima szöveg.
- **Szövegre és táblázatra a sima szöveg is elég.** A három szöveges és táblázatos kérdésre mindkét változat helyesen válaszolt. Az infobox számai (6371,0 km, 0,9340% argon) a `pdftotext` kimenetében is megvannak, csak szétszórva.
- **A képekhez és az oldalakhoz a PDF kell.** A három kép- és szerkezeti kérdésre csak a PDF-es változat válaszolt jól: felismerte a ⊕ és ♁ szimbólumot (ezek a szövegrétegből kimaradtak), leírta az illusztráció színeit, és megmondta, hogy a „Natural history” a 4. oldalon kezdődik. A sima szöveges változat mindháromnál őszintén jelezte, hogy a szövegből ez nem derül ki. Nem talált ki semmit.
- **Nem hallucinál.** A dokumentumban nem szereplő népességre mindkét változat azt mondta, hogy nincs benne. A rendszerprompt („ha nincs benne, mondd meg”) itt is működött, mint a 36. leckében.
- **Olcsó.** 15 hívás, 118 635 input token, 1,26 cent. A költség szinte teljesen az input: minden kérdés újra elküldi a teljes dokumentumot. Ezt a prompt caching (43–45. lecke) oldja meg.

## Amit magammal viszek

- **PDF = `DocumentBlockParam` + `Base64PdfSource`,** ugyanúgy a kérdés elé téve, mint a képet.
- **Egy PDF-oldal ≈ szöveg + egy kép tokenben.** Ha csak a szöveg kell, a saját szövegkinyerés (pl. `pdftotext`) és a `PlainTextSource` kb. feleannyiba kerül.
- **Ha a válasz képen, diagramon, oldalszámon vagy elrendezésen múlik, a PDF-et kell küldeni,** mert a kinyert szövegből ezek elvesznek.
- **Ismert válaszú kérdésekkel ellenőrizhető, mit lát a modell.** A 3. fejezet evaluációs gondolata itt is bevált.

## Buktatók

- **Az első futásban a gépi ellenőrzés hibás volt.** A sugárra adott válasz „6,371.0 km” volt (angol ezres elválasztóval), a kulcsom pedig csak a „6371” és a „6 371” változatot ismerte, így helyes választ jelölt ✗-nek. A kulcs javítása után újrafuttattam. A tanulság: a szöveges kulcsos ellenőrzésnél a számformátumokra is gondolni kell.
- **A válaszok futásonként kicsit eltérnek.** Az első futásban a szimbólumos kérdésre a PDF-es változat megadta a ⊕ és ♁ jelet, de azt írta, hogy a dokumentum nem írja le, hogyan néznek ki. A másodikban le is írta őket. Az összefoglaló mondat is más hangsúlyokat kapott. A ✓/✗ eredmények mindkét futásban ugyanazok voltak (a hibás kulcsot leszámítva).
- **A „cross” kulcs laza.** Egy olyan válasz is ✓-t kapna, amely csak a „cross” szót tartalmazza, a szimbólumot nem. A kimenetet ezért kézzel is átnéztem.
- **Az `earth.zip` a kurzus letöltése.** Külön mappába töltöttem le, megnéztem (egy 4 oldalas PDF és egy forrásmegjelölő szövegfájl), és csak utána másoltam a projektbe. A licenc (CC BY-SA 4.0) miatt a forrásmegjelölés (`earth-credit.txt`) is a repóba került.

## Következő lépés

[42. lecke: Citations](https://academy.claude.com/courses/building-with-the-claude-api/citations)
