# 13 – Model based grading

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/model-based-grading
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Teljes kód:** [`code/13-model-based-grading.cs`](code/13-model-based-grading.cs)
- **A futás eredménye:** [`code/13-eval-results.json`](code/13-eval-results.json)
- **Állapot:** ✅ 2026-11-18, magyar pontozó prompttal és strukturált kimenettel

## Miről szól

A pontozó a modell válaszából mérhető visszajelzést készít, jellemzően 1 és 10 közötti pontszámot.

| Pontozó | Mire jó | Hátránya |
|---|---|---|
| Kódalapú | Hossz, kötelező szavak, szintaxis, olvashatóság | Csak azt méri, ami kóddal megfogható |
| Modellalapú | Minőség, utasításkövetés, teljesség, segítőkészség, biztonság | Pénzbe kerül, és az eredménye ingadozhat |
| Emberi | Bármi, ami megítélést igényel | Lassú és fárasztó |

A fejezet példájában három szempont van: **formátum** és **érvényes szintaxis** (kóddal), valamint a **feladat követése** (modellel). Ez a lecke az utóbbit készíti el, és átlagpontszámot számol, amelyet a prompt javítása közben lehet követni.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Prefill + `stop_sequences` | `OutputConfig` + JSON séma | A Haiku 5.5 a prefillt elutasítja, és a séma megbízhatóbb |
| `json.loads` → dict | `JsonSerializer.Deserialize<Grade>` | Típusos eredmény |
| Az eredményben csak `score` és `reasoning` marad | A teljes `Grade` megmarad | Az erősségek és hiányosságok elemzéshez hasznosak |
| `mean(...)` | `results.Average(r => r.Grade.Score)` | |
| Általános kódellenőri prompt | Csak a feladat teljesítését és a szakmai helyességet pontozza, rögzített pontsávokkal | A formátumot a 14. lecke méri, így nem számolom kétszer |
| – | `truncated` mező, `MaxTokens` = 4000 | A 12. leckében az egyik válasz csonka lett |

## A kód lényege

```csharp
static async Task<EvalResult> RunTestCase(AnthropicClient client, EvalCase testCase)
{
    ChatResponse response = await RunPrompt(client, testCase);
    Grade grade = await GradeByModel(client, testCase, response.Text);

    return new EvalResult(response.Text, testCase, grade, response.Truncated);
}

record Grade(
    [property: JsonPropertyName("strengths")] string[] Strengths,
    [property: JsonPropertyName("weaknesses")] string[] Weaknesses,
    [property: JsonPropertyName("reasoning")] string Reasoning,
    [property: JsonPropertyName("score")] int Score);
```

- A pontozó külön, üres beszélgetésben fut.
- A feladat és a megoldás `<feladat>` és `<megoldas>` címkék között van, így elkülönül az utasításoktól.
- A `score` a séma utolsó mezője, tehát a modell az elemzés után ír pontszámot.
- A séma az egész számot garantálja, az 1–10 tartományt kód ellenőrzi.

## Kimenet (rövidítve)

```
--- 1/3. teszteset ---
[Input: 166, output: 2083, stop: "end_turn"]
[Input: 2118, output: 903, stop: "end_turn"]
Pontszám: 9 / 10
--- 2/3. teszteset ---
[Input: 173, output: 282, stop: "end_turn"]
[Input: 1102, output: 444, stop: "end_turn"]
Pontszám: 9 / 10
--- 3/3. teszteset ---
[Input: 203, output: 2014, stop: "end_turn"]
[Input: 2062, output: 1437, stop: "end_turn"]
Pontszám: 9 / 10

Átlagpontszám: 9,0 / 10
Kész: 3 teszteset, 37,8 másodperc.
```

Összesen 5824 input és 7163 output token, Haiku 5.5 áron kb. 0,4 cent. Ennek kb. 46%-a a pontozóé.

## Az eredmény értelmezése

- **A 9,0-s átlag most kevés információt ad.** Mindhárom válasz 9 pontot kapott, tehát a pontszám nem különbözteti meg őket. A feladatok könnyűek, a formátumot pedig szándékosan kihagytam a pontozásból.
- **A szöveges értékelés többet ér, mint a szám.** A pontozó észrevette, hogy a regex `$` horgonya záró sortörést is elfogadhat, és azt is, hogy az 1. feladat „kulcsai (fájlnevei)” megfogalmazása kétértelmű. Ez utóbbi az adathalmaz hibája, nem a megoldásé.
- **A pontozó is tévedhet.** A 3. feladatnál hibának jelölte, hogy a verziót vagy aliast leíró bővítésben szerepel a `$`. A Lambda minősítőjében ez helyes, lásd `$LATEST`. A pontozó itt összekeverte a minősítőt a függvénynévvel, és ezt az indoklásba is beleírta.
- **A pontozó nem kifogásolta a `Task<List<string>>` típust.** A feladat `List<string>` eredményt kért, de aszinkron AWS-hívásnál ez ésszerű megoldás. Ha szigorú egyezést akarok, azt a feladatban vagy a pontozási szempontban ki kell mondani.
- **A pontozó részben figyelmen kívül hagyta az utasítást.** A 2. feladatnál az egyetlen hiányosságként a formátumot írta, amelyet nem kellett volna pontoznia. A 9 pont oka ebből nem állapítható meg biztosan.
- **A válaszok futásonként változnak.** Az 1. válasz most más metódusnévvel és paramétersorrenddel készült, mint a 12. leckében. Egy-egy futás különbsége ezért még nem bizonyítja, hogy a prompt javult.
- **A csonkolás megszűnt.** Az 1. válasz 2083 tokenje épp a korábbi 2000-es keret felett van.
- **A gondolkodásra most van becslés.** A 2. feladatnál a pontozó bemenete 1102, a válasz 282 token, így a sablon és a séma nagyjából 820 token. Ezt levonva az 1. és a 3. válasz látható része kb. 1300 és 1200 token, miközben a kimenetük 2083 és 2014. A különbség, kb. 800 token válaszonként, valószínűleg gondolkodás. Ez becslés, mert a tokenszámok nem teljesen összeadhatók.

## Amit magammal viszek

- **A modellalapú pontozó is tesztelendő komponens.** Néhány kézzel ellenőrzött példán látni kell, jól pontoz-e.
- **A pontozási szempontokat le kell írni.** Amit nem mondok ki (például a pontos visszatérési típust), azt a pontozó a saját ízlése szerint kezeli.
- **Egy szám kevés.** Megtartom az indoklást és a hiányosságokat, mert ezekből derül ki, mit kell javítani.
- **Az átlag elfedi a különbségeket.** Tesztesetenkénti pontszám és több, nehezebb feladat kell ahhoz, hogy az eval érzékeny legyen.
- **A determinisztikus szempontokat kóddal mérem.** Ami kóddal ellenőrizhető, arra nem érdemes modellt fizetni.
- **Az eval költsége nő.** A pontozó itt megduplázta a hívások számát, és a költség közel felét adta. Nagy adathalmaznál ezt tervezni kell.

## Következő lecke

[14 – Code based grading](https://academy.claude.com/courses/building-with-the-claude-api/code-based-grading): a formátum és a szintaxis ellenőrzése kóddal.
