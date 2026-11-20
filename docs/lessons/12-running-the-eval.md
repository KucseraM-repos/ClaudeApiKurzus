# 12 – Running the eval

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/running-the-eval
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Teljes kód:** [`code/12-running-the-eval.cs`](code/12-running-the-eval.cs)
- **A futás eredménye:** [`code/12-eval-results.json`](code/12-eval-results.json)
- **Állapot:** ✅ 2026-11-18, magyar prompttal, a 11. leckében generált adathalmazon

## Miről szól

Ez az eval gerince: az adathalmaz minden elemét beillesztjük a kiértékelendő promptba, elküldjük a modellnek, a választ pedig pontszámmal együtt eltesszük.

```
dataset.json → prompt + feladat → Claude → pontozó → eredmények
```

A pontozó ebben a leckében még helyőrző, minden válasz fix 10 pontot kap. A valódi pontozás a 13. és a 14. leckében jön.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `run_prompt(test_case)` | `RunPrompt(client, testCase)` | |
| `run_test_case(test_case)` → dict | `RunTestCase(client, testCase)` → `EvalResult` rekord | Típusos eredmény |
| `run_eval(dataset)` | `RunEval(client, dataset)` | |
| Angol prompt | `Oldd meg a következő feladatot:` | Magyar promptokkal dolgozom |
| Az eredmény JSON-ként a konzolra kerül | `eval-results.json` fájlba mentem, a konzolra csak összegzés kerül | A hosszú válaszok a konzolon olvashatatlanok, a fájl később összehasonlítható |
| – | `Stopwatch` a teljes futásra | A lecke szerint a futás akár 30 másodperc is lehet, ezt mérni akartam |

## A kód lényege

```csharp
static async Task<EvalResult> RunTestCase(AnthropicClient client, EvalCase testCase)
{
    string output = await RunPrompt(client, testCase);

    // TODO: valódi pontozás a 13. leckében. Addig minden válasz fix 10 pontot kap.
    const int score = 10;

    return new EvalResult(output, testCase, score);
}

static async Task<string> RunPrompt(AnthropicClient client, EvalCase testCase)
{
    string prompt = $"""
        Oldd meg a következő feladatot:

        {testCase.TaskDescription}
        """;

    // Minden teszteset saját, üres beszélgetéssel indul, hogy ne hassanak egymásra.
    List<MessageParam> messages = [];
    AddUserMessage(messages, prompt);

    return await Chat(client, messages);
}
```

A prompt szándékosan gyenge, nincs benne formátumra vonatkozó utasítás. Ez a kiinduló állapot, amelyhez a javításokat mérni lehet.

## Kimenet

```
--- 1/3. teszteset ---
[Input: 166, output: 2000, stop: "max_tokens"]
Válasz: 2529 karakter, pontszám: 10
--- 2/3. teszteset ---
[Input: 173, output: 401, stop: "end_turn"]
Válasz: 798 karakter, pontszám: 10
--- 3/3. teszteset ---
[Input: 203, output: 1788, stop: "end_turn"]
Válasz: 1789 karakter, pontszám: 10

Kész: 3 teszteset, 18,9 másodperc.
```

Összesen 542 input és 4189 output token, Haiku 5.5 áron kb. 0,2 cent.

## Az eredmény értelmezése

| # | Tartalom | Hiba vagy hiányosság |
|---|---|---|
| 1. C# | A kód teljes, és kezeli a lapozást (`ContinuationToken`), tehát a 11. leckében várt csapdát elkerülte | A válasz a végén lévő megjegyzések közben megszakadt (`max_tokens`). A kért `List<string>` helyett `Task<List<string>>` a visszatérési típus. |
| 2. JSON | A szabályzat megfelel a feladatnak | Az elején felesleges mondat áll („A feladat nyelve magyar…”), utána kódblokk és magyarázat |
| 3. Regex | A kipróbált mintákra helyesen működik | A feladat nem kötötte meg a nyelvet, ezért Python-példát adott. A `$` egy záró sortörést is elfogad. |

- **A fix 10 pont semmit nem mond.** A csonka válasz is 10 pontot kapott. Ezért kell a pontozás, és ezért érdemes a leállás okát is az eredmény részévé tenni.
- **Egyik válasz sem használható közvetlenül.** Mindhárom magyarázatot is tartalmaz, a válaszok közvetlen JSON-feldolgozása mindháromnál hibát ad. A 14. leckében a kódalapú ellenőrzéshez a promptnak csak a megoldást kell kérnie, vagy a megoldást strukturált mezőben kell visszakapni.
- **A regexet kipróbáltam 8 mintán.** A 3 érvényes ARN, a 64 karakteres név és a hibás minták (65 karakteres név, 5 jegyű számla, üres név) mind a várt eredményt adták. Kivétel a `...function:fv\n`: ezt is elfogadja, mert .NET-ben a `$` a záró sortörés előtt is illeszkedik. Szigorú ellenőrzéshez `\z` kell.
- **A tokenszám nem csak a látható szöveg.** A 3. válasznál kb. 1 karakter jut egy tokenre, a 2. válasznál kb. 2. A kód és a regex sűrűbben tokenizálódik, de az eltérés mögött adaptív gondolkodás is állhat. A `Chat` csak a `TextBlock`-okat tartja meg, ezért ezt ez a futás nem bizonyítja.

## Amit magammal viszek

- **Az eval szerkezete három rétegű:** prompt futtatása, egy teszteset kiértékelése, teljes futás. A kísérletek során csak az első változik, a többi állandó marad.
- **A teszteseteket elszigetelem.** Mindegyik saját, üres `messages` listával indul.
- **A `max_tokens` leállás adat, nem apróság.** A csonka választ az evalnak jeleznie kell, különben a pontszám félrevezet. A gondolkodás tokenjei is az output keretből fogynak, ezért a `MaxTokens` értéket gondolkodó modellnél bőven kell megadni.
- **Az eredményfájl a kiinduló mérés.** Ehhez lehet hasonlítani a prompt későbbi változatait.
- **Nagyobb adathalmaznál a soros futás lassú lesz.** .NET-ben erre a `Task.WhenAll` és a `SemaphoreSlim` a kézenfekvő, a párhuzamosságot pedig a rate limithez kell igazítani.

## Következő lecke

[13 – Model based grading](https://academy.claude.com/courses/building-with-the-claude-api/model-based-grading): a fix pontszám helyett egy modell értékeli a válaszokat.
