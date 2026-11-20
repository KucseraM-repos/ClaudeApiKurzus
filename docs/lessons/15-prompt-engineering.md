# 15 – Prompt engineering

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/prompt-engineering
- **Típus:** a 3. fejezet (Prompt engineering techniques) nyitóleckéje, kóddal (kb. 15 perc).
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/15-prompt-engineering.cs`](code/15-prompt-engineering.cs)
- **Az újrahasznosítható evaluátor:** [`Evaluation/PromptEvaluator.cs`](../../ClaudeApiKurzus/Evaluation/PromptEvaluator.cs), [`Evaluation/EvalModels.cs`](../../ClaudeApiKurzus/Evaluation/EvalModels.cs), [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs)
- **Adathalmaz:** [`code/15-meal-plan-dataset.json`](code/15-meal-plan-dataset.json)
- **Eredmény:** [`code/15-eval-results.json`](code/15-eval-results.json), HTML-riport: [`code/15-report.html`](code/15-report.html)
- **Állapot:** ✅ 2026-11-19, kiinduló pontszám: 3,0 / 10

## Miről szól

A prompt engineering itt nem trükkgyűjtemény, hanem egy mérhető javítási ciklus:

1. **Cél kitűzése:** mit kell a promptnak csinálnia.
2. **Első prompt:** egy egyszerű, akár naiv első változat.
3. **Kiértékelés:** pontozás egy adathalmazon.
4. **Technika alkalmazása:** egyszerre egy változtatás.
5. **Újramérés:** tényleg javult-e a pontszám.

A 4–5. lépést addig ismételjük, amíg elég jó nem lesz. A fejezet végig ugyanazt a feladatot javítja: **egynapos étrend egy sportolónak** a magassága, testsúlya, célja és étrendi megkötései alapján. A 16–19. lecke egy-egy technikát (egyértelműség, konkrétság, XML-címkék, példák) próbál ki ugyanezen az adathalmazon.

A Python-kurzus ehhez egy kész `PromptEvaluator` osztályt ad (adathalmaz-generálás, párhuzamos futtatás, modellalapú pontozás, HTML-riport). A 2. fejezetben ezt lépésenként felépítettük; most egy osztályba kerül, hogy a következő leckékben csak a promptot kelljen cserélni.

A lecke két fontos tanácsa:

- **Fejlesztés közben kevés teszteset (2-3) elég,** a gyors iteráció a lényeg. A végső ellenőrzéshez lehet több.
- **Az alacsony első pontszám normális.** A kurzusban 2,3 / 10 jött ki, és ez a kiindulópont, nem kudarc.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Kész `prompt_evaluator.py` | Saját `PromptEvaluator` osztály + `ClaudeChat` réteg külön fájlokban | A 15–19. lecke ugyanezt használja, a `Program.cs` csak a promptot tartalmazza |
| `max_concurrent_tasks=5` (asyncio) | `SemaphoreSlim(3)` + `Task.WhenAll` | A kurzus is 3-mal javasolja kezdeni a 429-es hibák miatt. A `Task.WhenAll` megtartja az adathalmaz sorrendjét |
| `generate_dataset(task_description, prompt_inputs_spec, ...)` | `GenerateDatasetAsync(..., IReadOnlyDictionary<string, string> promptInputsSpec, ...)` | A specifikáció kulcsaiból JSON-séma készül, így a modell minden bemenetet kötelezően kitölt |
| Prefill + stop sequence a JSON-hoz | `OutputConfig` JSON-sémával (ötletek, teszteset, pontozás) | A Haiku 5.5 a prefillt elutasítja (lásd [08](08-structured-data.md)) |
| `run_prompt(prompt_inputs)` | `Func<IReadOnlyDictionary<string, string>, Task<ChatResponse>>` | A `ChatResponse` a csonkaságot is jelzi, és a riportba is bekerül |
| `extra_criteria` | `extraCriteria` paraméter | Kötelező szempontok: ha bármelyik sérül, legfeljebb 3 pont jár |
| A riport `output.html` | `meal-plan-v1-report.html` + JSON | Verziónként külön fájl, hogy a 16–19. lecke eredményei mellé tehetők legyenek |
| Angol prompt és adathalmaz | Magyar prompt és adathalmaz, angol kulcsok (`height`, `weight`, `goal`, `restrictions`) | A kulcs kódazonosító, a tartalom a domain nyelve |

## A kód lényege

A lecke saját kódja rövid: a naiv prompt és a kiértékelés meghívása.

```csharp
EvalReport report = await evaluator.RunEvaluationAsync(
    name: "v1-naiv",
    runPrompt: RunPromptNaive,
    dataset: dataset,
    extraCriteria: ExtraCriteria,
    resultsFile: Path.Combine(projectDirectory, "meal-plan-v1-results.json"),
    htmlReportFile: Path.Combine(projectDirectory, "meal-plan-v1-report.html"));

async Task<ChatResponse> RunPromptNaive(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        Mit egyen ez a személy?

        - Magasság: {inputs["height"]}
        - Testsúly: {inputs["weight"]}
        - Cél: {inputs["goal"]}
        - Étrendi megkötések: {inputs["restrictions"]}
        """;

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);
    return await chat.SendAsync(messages);
}
```

Az adathalmaz csak akkor generálódik, ha a `meal-plan-dataset.json` még nem létezik. Így a 16–19. lecke ugyanazon a három eseten mér, és a pontszámok összehasonlíthatók.

Az evaluátor párhuzamosítása:

```csharp
private readonly SemaphoreSlim _throttle = new(maxConcurrentTasks, maxConcurrentTasks);

EvalResult[] results = await Task.WhenAll(dataset.Select(testCase =>
    Throttled(() => RunTestCaseAsync(runPrompt, testCase, extraCriteria))));
```

A tesztesetek bemeneteinek sémája a specifikációból készül, ezért a modell nem hagyhat ki és nem találhat ki mezőt:

```csharp
Dictionary<string, object> inputProperties = promptInputsSpec.Keys
    .ToDictionary(key => key, _ => (object)new { type = "string" });
```

A pontozó prompt a kurzus pontozójának magyar változata. Két fontos sora a 14. lecke tanulságaira is válasz: „KIZÁRÓLAG a felsorolt szempontok és követelmények alapján pontozz” és „ne hiányold, hogy csak a kért dolgokat tudja”.

## Kimenet (rövidítve)

```
Új adathalmaz: 3 teszteset
- 182 cm, 74 kg, maratonra készülő vegetáriánus futó, izomtömeg-növelés
- 165 cm, 58 kg, nő, fogyás + állóképesség, laktózérzékeny, munkahelyi étkezés
- 175 cm, 90 kg, amatőr kosaras, fogyás a gyorsaság megtartásával, gluténmentes, kevés hozzávaló

 4 pont – vegetáriánus futó
 3 pont – laktózérzékeny nő
 2 pont – gluténmentes kosaras

Átlag: 3,0 / 10
Tokenek: 14015 input, 14040 output
Kész: 38,1 másodperc.
```

Haiku 5.5 áron ($0,10 / $0,50 per millió token) a teljes futás, az adathalmaz generálásával együtt, kb. 0,84 cent.

## Az eredmény értelmezése

- **A 3,0 jó kiindulópont.** A kurzus 2,3-at mutat, a nagyságrend stimmel. A naiv prompt nem tudja, mit várunk tőle, ezért nem is teljesíti.
- **Két esetben a pontos időpontok hiánya buktatta el.** A válasz „Reggeli”, „Ebéd” jellegű tagolást adott órák nélkül, ez kötelező követelmény, ezért legfeljebb 3 pont járt. A prompt erről egy szót sem szól, tehát ez a hiba a prompté, nem a modellé.
- **A válaszok hosszúak: 3200-4300 karakter.** A feladatleírás „tömör” étrendet kér, a naiv prompt ezt nem mondja ki. A modell célérték-táblázatot, fehérjeforrás-listát, tanácsokat és záró kérdést is írt.
- **A pontozó kiszúrta a számolási hibákat.** Két válaszban a fejlécben lévő napi kalória nem egyezik az étkezések összegével (pl. 450+650+250+550+300 = 2200 kcal a „kb. 2300 kcal” helyett). Ez fontos: a modell a saját számait sem adja össze megbízhatóan. Egy éles étrendgenerátornál ezt kóddal érdemes ellenőrizni (lásd [14](14-code-based-grading.md)).
- **Az első eset 4 pontot kapott, holott minden kötelező elemet teljesített.** A szempontok között szerepelt a tömörség, és a számok ellentmondtak egymásnak. A pontozó tehát nem csak a kötelező listát nézi.

## Az adathalmaz gyengeségei

A generált adathalmazon is látszik, amit a 11. leckében tanultam: szemmel át kell nézni.

- **Az elvárt megoldás beszivárgott a bemenetbe.** Az első eset `restrictions` mezője ez lett: „Vegetáriánus étrend; kiegészítő fehérjeforrásokkal együtt adjon napi étrendet”. Ez nem megkötés, hanem utasítás a promptnak, pedig a generáló prompt kifejezetten tiltotta.
- **A forgatókönyvben több információ van, mint a bemenetekben.** A második esetben a forgatókönyv nőről szól, de a specifikációban nincs nem és életkor, így ez a bemenetekbe nem került be. A pontozó ennek ellenére a „165 cm-es, 58 kg-os nőre szabott” szempontot kérte számon, és hiányolta, hogy a válasz a nemet csak feltételezi. Ez a specifikáció hibája: a kalóriaszükséglet becsléséhez a nem és az életkor is kellene.
- **A cél néha önmagának ellentmondó.** Maratonra készülés és izomtömeg-növelés egyszerre: valószerű, de nehéz eset. Nem baj, csak tudni kell, hogy ez az eset a nehezebb.

Az adathalmazon most nem javítok, mert a fejezet lényege, hogy a 16–19. lecke ugyanezen méri a javulást. A nem és az életkor hiányát viszont a végén érdemes pótolni.

## Amit magammal viszek

- **A prompt engineering mérnöki ciklus, nem ihlet.** Egyszerre egy változtatás, utána újramérés. Ha egyszerre többet változtatok, nem tudom, melyik segített.
- **Az evaluátor a promptok tesztkerete.** Mint egy NUnit-fixture: egyszer megírom, utána csak a tesztelt kód (itt a prompt) változik. Ezért került külön osztályba.
- **A `SemaphoreSlim` + `Task.WhenAll` a .NET-es `max_concurrent_tasks`.** A sorrend megmarad, a párhuzamosság korlátozott. Legfeljebb 3 párhuzamos hívással a 10 hívás (1 ötletgenerálás, 3 teszteset, 3 válasz, 3 pontozás) 38 másodperc alatt lefutott.
- **A JSON-séma a specifikációból generálható.** A Python-kurzus a modellre bízza, hogy minden kulcsot kitöltsön, nálam ezt a séma garantálja.
- **A kötelező szempontokat a promptba is bele kell írni.** A kiértékelés csak megmutatja, mi hiányzik. A javítás a következő leckék dolga, de már most látszik: időpontok, tömörség, napi összesítés.
- **A generált adathalmaz specifikációja is lehet hiányos.** Ha a pontozó olyat kér számon, ami nincs a bemenetekben, az a specifikáció hibája, és torzítja a pontszámot.

## Buktatók

- **Nincs `temperature` az ötletgeneráláshoz.** A Python-evaluátor magasabb temperature-rel kér változatos ötleteket. Az SDK 13.x-ben ez nem állítható (lásd [06](06-temperature.md)), ezért a generáló prompt kéri a változatosságot.
- **A séma a tömb hosszát nem garantálja.** Az ötletek számát kódban ellenőrzöm, és kivételt dobok, ha kevesebb jön vissza.
- **A Smart App Control ezúttal nem lépett közbe,** az új build elsőre elindult.

## Következő lépés

[16. lecke: Being clear and direct](https://academy.claude.com/courses/building-with-the-claude-api/being-clear-and-direct). Ugyanez az adathalmaz és pontozó, a `Program.cs`-ben egy új, `v2` promptverzióval.
