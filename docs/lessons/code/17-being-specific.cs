using System.Diagnostics;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Evaluation;

// 17. lecke: Being specific – minőségi irányelvek (v3), majd irányelvek + folyamatlépések (v4).
// A v2-t újramérjük alapnak; a v1-et a 15-16. lecke már háromszor mérte.

Console.OutputEncoding = Encoding.UTF8;

ClaudeChat chat = new(new AnthropicClient());
PromptEvaluator evaluator = new(chat, maxConcurrentTasks: 3);

// A bin\Debug\net10.0 mappából három szinttel feljebb van a projekt mappája.
string projectDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
string datasetPath = Path.Combine(projectDirectory, "meal-plan-dataset.json");

Stopwatch stopwatch = Stopwatch.StartNew();

TestCase[] dataset;
if (File.Exists(datasetPath))
{
    dataset = PromptEvaluator.LoadDataset(datasetPath);
    Console.WriteLine($"Meglévő adathalmaz: {dataset.Length} teszteset.");
}
else
{
    dataset = await evaluator.GenerateDatasetAsync(
        taskDescription: "Írj egy tömör, lényegre törő egynapos étrendet egyetlen sportoló számára.",
        promptInputsSpec: new Dictionary<string, string>
        {
            ["height"] = "A sportoló magassága cm-ben",
            ["weight"] = "A sportoló testsúlya kg-ban",
            ["goal"] = "A sportoló célja",
            ["restrictions"] = "A sportoló étrendi megkötései",
        },
        outputFile: datasetPath,
        numCases: 3);
    Console.WriteLine($"Új adathalmaz: {dataset.Length} teszteset → {datasetPath}");
}

Console.WriteLine();

const string ExtraCriteria = """
    A válasznak tartalmaznia kell:
    - a napi összes kalóriát;
    - a makrotápanyagok bontását;
    - az étkezéseket pontos ételekkel, adagokkal és időpontokkal.
    """;

PromptVersion[] versions =
[
    new("v2-egyertelmu", RunPromptClearAndDirect),
    new("v3-iranyelvek", RunPromptGuidelines),
    new("v4-iranyelvek-lepesek", RunPromptGuidelinesAndSteps),
];

List<EvalReport> reports = [];

foreach (PromptVersion version in versions)
{
    Console.WriteLine($"=== {version.Name} ===");

    EvalReport report = await evaluator.RunEvaluationAsync(
        name: version.Name,
        runPrompt: version.Run,
        dataset: dataset,
        extraCriteria: ExtraCriteria,
        resultsFile: Path.Combine(projectDirectory, $"meal-plan-{version.Name}-results.json"),
        htmlReportFile: Path.Combine(projectDirectory, $"meal-plan-{version.Name}-report.html"));
    reports.Add(report);

    foreach (EvalResult result in report.Results)
    {
        string truncated = result.Truncated ? " (CSONKA)" : "";
        Console.WriteLine($"{result.Grade.Score,2} pont{truncated}, {result.Output.Length} karakter, {result.OutputTokens} output token – {result.TestCase.PromptInputs["restrictions"]}");
        Console.WriteLine($"   {result.Grade.Reasoning}");
    }

    Console.WriteLine();
}

stopwatch.Stop();

Console.WriteLine("=== Összehasonlítás ===");
foreach (EvalReport report in reports)
    Console.WriteLine($"{report.Name}: {report.AverageScore:F1} / 10 ({string.Join(", ", report.Results.Select(r => r.Grade.Score))})");

Console.WriteLine();
Console.WriteLine($"Tokenek: {chat.InputTokens} input, {chat.OutputTokens} output");
Console.WriteLine($"Kész: {stopwatch.Elapsed.TotalSeconds:F1} másodperc.");

Console.ReadLine();

// 2. promptverzió (16. lecke): az első sor cselekvő igével kezdődő, egyértelmű utasítás.
async Task<ChatResponse> RunPromptClearAndDirect(IReadOnlyDictionary<string, string> inputs) =>
    await SendSingle(BasePrompt(inputs));

// 3. promptverzió: a v2 + minőségi irányelvek (a kurzus hat irányelve).
async Task<ChatResponse> RunPromptGuidelines(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        {BasePrompt(inputs)}

        Irányelvek:
        1. Add meg a pontos napi kalóriamennyiséget.
        2. Add meg a fehérje, a zsír és a szénhidrát mennyiségét.
        3. Add meg, mikor kell elfogyasztani az egyes étkezéseket.
        4. Csak olyan ételeket használj, amelyek megfelelnek a megkötéseknek.
        5. Minden adagot grammban adj meg.
        6. Ha a költségkeret szóba kerül, maradj pénztárcabarát.
        """;

    return await SendSingle(prompt);
}

// 4. promptverzió: a v3 + folyamatlépések. A lépések a v2-nél megmaradt hibát célozzák:
// a napi kalória nem egyezett az étkezések összegével.
async Task<ChatResponse> RunPromptGuidelinesAndSteps(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        {BasePrompt(inputs)}

        Irányelvek:
        1. Add meg a pontos napi kalóriamennyiséget.
        2. Add meg a fehérje, a zsír és a szénhidrát mennyiségét.
        3. Add meg, mikor kell elfogyasztani az egyes étkezéseket.
        4. Csak olyan ételeket használj, amelyek megfelelnek a megkötéseknek.
        5. Minden adagot grammban adj meg.
        6. Ha a költségkeret szóba kerül, maradj pénztárcabarát.

        Lépések:
        1. Becsüld meg a sportoló napi energiaigényét a magassága, testsúlya és célja alapján, és ebből határozd meg a napi kalóriacélt.
        2. Oszd fel a kalóriacélt fehérjére, zsírra és szénhidrátra a célnak megfelelően.
        3. Állítsd össze az étkezéseket időpontokkal és grammra pontos adagokkal.
        4. Add össze az étkezések kalóriáját és makrotápanyagait. Ha az összeg eltér a céltól, igazítsd az adagokat, amíg egyezik.
        """;

    return await SendSingle(prompt);
}

// A v2 óta közös rész: az egyértelmű első sor és a sportoló adatai.
static string BasePrompt(IReadOnlyDictionary<string, string> inputs) => $"""
    Készíts egynapos étrendet egy sportolónak, amely betartja az étrendi megkötéseit.

    - Magasság: {inputs["height"]}
    - Testsúly: {inputs["weight"]}
    - Cél: {inputs["goal"]}
    - Étrendi megkötések: {inputs["restrictions"]}
    """;

async Task<ChatResponse> SendSingle(string prompt)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);

    // 4000 tokennél a v2 mindhárom válasza csonka lett, mert a gondolkodás is ebből a keretből fogy.
    return await chat.SendAsync(messages, maxTokens: 16000);
}

/// <summary>Egy kiértékelendő promptverzió.</summary>
/// <param name="Name">A verzió neve; a riportfájlok nevébe is bekerül, ezért ékezet nélküli.</param>
/// <param name="Run">A promptot lefuttató függvény.</param>
record PromptVersion(string Name, Func<IReadOnlyDictionary<string, string>, Task<ChatResponse>> Run);
