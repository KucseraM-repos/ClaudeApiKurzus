# 40 – Image support

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/image-support
- **Típus:** kódos lecke (kb. 10 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/40-image-support.cs`](code/40-image-support.cs)
- **Mintaképek:** [`images/`](../../ClaudeApiKurzus/images): `prop1.png` … `prop7.png`, 7 műholdkép házakról, a lecke `images.zip` letöltéséből
- **Állapot:** ✅ 2026-11-25

## Miről szól

Claude képeket is elemez: le tudja írni a tartalmukat, össze tud hasonlítani több képet, meg tud számolni tárgyakat, és összetett vizuális elemzést is végez.

**Korlátok:**

- egy kérésben legfeljebb 600 kép (200K tokenes kontextusú modelleknél 100);
- képenként legfeljebb 10 MB, base64 kódolás után mérve;
- egy kép esetén legfeljebb 8000 px a szélesség vagy a magasság, több képnél 2000 px;
- a kép base64-ként vagy URL-lel küldhető;
- **tokenköltség:** ⌈szélesség / 28⌉ × ⌈magasság / 28⌉.

**A képblokk** a felhasználói üzenetben, a szövegblokk mellett:

```python
add_user_message(messages, [
    {"type": "image", "source": {"type": "base64", "media_type": "image/png", "data": image_bytes}},
    {"type": "text", "text": "What do you see in this image?"},
])
```

Az üzenetváltás ugyanúgy megy, mint szövegnél: a felhasználói üzenetben kép- és szövegblokk, a válaszban szövegblokk.

**Promptolás.** Képeknél ugyanazok a technikák működnek, mint szövegnél. Egy egyszerű kérdés („Hány golyó van a képen?”) gyakran rossz eredményt ad. Javítja a pontosságot:

- részletes útmutató és elemzési lépések megadása (pl. számozd meg egyenként a golyókat, majd ellenőrizd soronként, más módszerrel);
- egy vagy több példa (egy kép ismert válasszal, utána a vizsgált kép);
- a feladat kisebb lépésekre bontása.

**Valós példa: tűzkockázat-értékelés lakásbiztosításhoz.** Ellenőr kiküldése helyett műholdkép és Claude. Szempontok: sűrű, egymáshoz közeli fák a ház körül, nehéz megközelíthetőség a tűzoltóknak, a tetőre lógó ágak. Az egyszerű „adj tűzkockázati pontszámot” prompt helyett egy ötlépéses prompt:

1. a lakóépület azonosítása;
2. a tetőre lógó fák és a lefedettség becslése;
3. a tűzveszély értékelése;
4. a védőtávolság (defensible space) vizsgálata;
5. 1–4-es értékelés, pontos kritériumokkal.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `base64.standard_b64encode(f.read())` | `Convert.ToBase64String(File.ReadAllBytes(path))` | |
| `{"type": "image", "source": {"type": "base64", "media_type": "image/png", "data": …}}` | `new ImageBlockParam { Source = new Base64ImageSource { Data = base64, MediaType = MediaType.ImagePng } }` | A `type` mezőket a konstruktor állítja be |
| `add_user_message(messages, [image, text])` | `ClaudeChat.AddUserMessage(messages, [ImageBlock(base64), new TextBlockParam { Text = prompt }])` | A `List<ContentBlockParam>` túlterhelés a 24. lecke óta megvan |
| A token-képlet (csak leírás) | Ellenőrzés a tokenszámláló végponttal (`client.Messages.CountTokens`), ami ingyenes | Kép + szöveg mínusz csak szöveg = a kép ára |
| Az ötlépéses tűzkockázati prompt | Szó szerint átvéve (angolul), mellette egy egyszerű magyar prompt | Így a két prompt közvetlenül összevethető |
| `images/` a notebook mellett | `images/*.png` a projektben, `CopyToOutputDirectory`-val | |

## A kód lényege

**A képblokk:**

```csharp
static ImageBlockParam ImageBlock(string base64) => new()
{
    Source = new Base64ImageSource { Data = base64, MediaType = MediaType.ImagePng },
};

ClaudeChat.AddUserMessage(messages, [ImageBlock(base64), new TextBlockParam { Text = prompt }]);
```

**A token-képlet ellenőrzése:**

```csharp
long withImage = (await client.Messages.CountTokens(new MessageCountTokensParams
{
    Model = Model,
    Messages = [new UserMessageParam { Content = new List<ContentBlockParam> { ImageBlock(base64), new TextBlockParam { Text = "Mit látsz a képen?" } } }],
})).InputTokens;
int formula = (int)(Math.Ceiling(width / 28.0) * Math.Ceiling(height / 28.0));
```

A kép méretét a PNG fejlécéből (IHDR blokk) olvasom ki, külön képkezelő csomag nélkül.

**Az értékelés:** minden képre egyszer az egyszerű prompttal, kétszer a lecke ötlépéses promptjával. A válasz utolsó 1 és 4 közötti számát veszem értékelésnek, mert a lecke promptja szerint a végső válasz maga a szám.

## Kimenet

```text
A. Képek tokenköltsége (count_tokens: kép + szöveg mínusz csak szöveg)
   Kép              méret    base64  képlet   mért
   prop1.png     928×1226    783 KB    1496   1499
   prop2.png    1062×1134    720 KB    1558   1561
   prop3.png    1062×1154    700 KB    1596   1599
   prop4.png    1256×1790   1115 KB    2880   2883
   prop5.png     1148×954    659 KB    1435   1438
   prop6.png     1392×808    730 KB    1450   1453
   prop7.png     934×1256    790 KB    1530   1533

B. Tűzkockázat (1–4): egyszerű prompt 1×, a lecke lépésenkénti promptja 2×
   Kép         egyszerű  lépésenkénti  saját becslés
   prop1.png          3         4 / 4              4
   prop2.png          2         2 / 2              –
   prop3.png          2         1 / 1              –
   prop4.png          2         2 / 2              1
   prop5.png          2         3 / 3              –
   prop6.png          3         3 / 3              3
   prop7.png          4         3 / 3              –

A lépésenkénti prompt egy teljes válasza (prop6.png):
1. **Residence identification:** The primary residence is the large, dark-roofed L-shaped structure near the center of the property, with a driveway curving up to its east side.
2. **Tree overhang analysis:** Canopies from trees on the northeast, east, and south sides extend over roughly 25-50% of the roof edges, mainly along the east wing and the southern entry section.
3. **Fire risk assessment:** The dense east-side canopy touches the roof in several places, creating potential ember catch points and branch-to-roof bridges, though no chimneys or roof vents are clearly visible from above.
4. **Defensible space identification:** Trees on the east and south sides form a largely continuous canopy against the structure, and the lawn-to-tree transition on the west side could act as a fuel ladder.
5. **Fire risk rating:** The overhang and connected canopies place the property in the moderate-to-high range, and the rating is based on aerial imagery, so roof-level details could change it.

**3**

Összesen: 45593 input / 19968 output token, 1.45 cent
```

**Saját becslés.** A futás előtt a prop1, prop4 és prop6 képet néztem meg (4, 1, 3), utána a három leginkább vitatottat is: prop3 → 1 (nyílt terület, a fák távol), prop5 → 3 (a ház két oldalán nagy fák lógnak a tetőre), prop7 → 3–4 (sűrű erdő a ház körül, de a tető nagyrészt látszik). Ez nem hivatalos „helyes válasz”, csak egy emberi szemmel végzett viszonyítás a lecke kritériumai szerint.

## Az eredmény értelmezése

- **A token-képlet pontos.** Mind a hét képnél a mért érték pontosan a képlet + 3 token; a 3 token a képblokk saját kerete. Egy 1000×1000-es kép tehát kb. 1300 token, a Haiku 5.5 árán kb. 0,013 cent. A képek a 8000 px-es korlát alatt voltak, a szerver nem kicsinyítette őket. A legnagyobb (1256×1790) majdnem kétszer annyiba került, mint a többi.
- **Az ötlépéses prompt következetes.** Mind a hét képnél a két futás ugyanazt az értékelést adta. Az egyszerű prompt 5 képnél eltért tőle.
- **Az ötlépéses prompt a saját becslésemmel is jobban egyezik.** Az öt egyértelmű esetből (prop1, prop3, prop4, prop5, prop6) négyben egyezett. Csak a prop4-nél adott 2-t az én 1-esem helyett: a déli bejárat melletti fa koronája a tető szélét érintheti, így a „<25% átlógás” (2) védhető. Az egyszerű prompt az öt esetből egyben egyezett (prop6). A prop7 határeset, ott mindkét válasz (3 és 4) elfogadható.
- **Az egyszerű prompt a középre húz.** Hét képből hatszor 2-t vagy 3-at adott, és a nyílt területű prop3-ra is 2-t. Az ötlépéses prompt a skála szélét is használta (1 és 4), mert a kritériumok (átlógás százalékban, összefüggő lombkorona) megmondják, mikor jár szélsőséges érték. Ez a 3. fejezet tanulsága képekre: a pontos kritérium többet ér, mint egy általános kérés.
- **A válasz indokolt és ellenőrizhető.** A prop6-nál mind az öt lépésre adott egy-egy mondatot (az átlógás 25–50%, keleti oldal, összefüggő lombkorona), így egy biztosítási ügyintéző látja, miből jön a 3-as. Az 5. pontban jelezte, hogy légifotóból dolgozik, és a tetőszintű részletek módosíthatják az értékelést.
- **Olcsó.** 21 képes hívás 1,45 cent. A tokenszámlálás ingyenes, ezért képek költségének becslésére is jó.

## Amit magammal viszek

- **Képblokk + szövegblokk ugyanabban a felhasználói üzenetben;** C#-ban `ImageBlockParam` és `Base64ImageSource`.
- **Képköltség = ⌈szélesség / 28⌉ × ⌈magasság / 28⌉ token.** Ha a részletek nem kellenek, a kép kicsinyítése a legegyszerűbb spórolás.
- **Képeknél is a promptmérnökség dönt:** lépések, kritériumok, példák. Az egyszerű kérdés középre húzó, bizonytalan választ ad.
- **A következetesség mérhető akkor is, ha nincs „helyes válasz”:** ugyanaz a kép többször, ugyanazzal a prompttal.

## Buktatók

- **Az `images.zip` a kurzus letöltése.** Külön mappába töltöttem le, ellenőriztem (7 PNG, 4 MB), és csak utána másoltam a projektbe.
- **A saját becslésem nem objektív mérce.** Két képen (prop4, prop7) a modell és én is lehetünk jogosan más véleményen. A lecke nem ad hivatalos értékeléseket.
- **Az egyszerű promptot csak egyszer futtattam,** így annak következetességét nem mértem.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[41. lecke: PDF support](https://academy.claude.com/courses/building-with-the-claude-api/pdf-support)
