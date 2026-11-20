using System.Diagnostics;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Evaluation;

// 19. lecke: Providing examples – egy ideális mintaválasz a promptban (v6, one-shot), a v5-höz mérve.
// A v5-öt újramérjük alapnak, mert a futások közti szórás eddig 2 pont körül volt.

Console.OutputEncoding = Encoding.UTF8;

ClaudeChat chat = new(new AnthropicClient());
PromptEvaluator evaluator = new(chat, maxConcurrentTasks: 3);

// A bin\Debug\net10.0 mappából három szinttel feljebb van a projekt mappája.
string projectDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
string datasetPath = Path.Combine(projectDirectory, "meal-plan-dataset.json");
string mealPlanExample = File.ReadAllText(Path.Combine(projectDirectory, "meal-plan-example.md")).Trim();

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

// A kurzus hat irányelve (17. lecke); a v3 óta minden verzióban szó szerint ugyanez a szöveg.
const string Guidelines = """
    Irányelvek:
    1. Add meg a pontos napi kalóriamennyiséget.
    2. Add meg a fehérje, a zsír és a szénhidrát mennyiségét.
    3. Add meg, mikor kell elfogyasztani az egyes étkezéseket.
    4. Csak olyan ételeket használj, amelyek megfelelnek a megkötéseknek.
    5. Minden adagot grammban adj meg.
    6. Ha a költségkeret szóba kerül, maradj pénztárcabarát.
    """;

PromptVersion[] versions =
[
    new("v5-xml", RunPromptXmlTags),
    new("v6-pelda", RunPromptOneShot),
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

// 5. promptverzió (18. lecke): egyértelmű első sor + a sportoló adatai XML-címkében + minőségi irányelvek.
async Task<ChatResponse> RunPromptXmlTags(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        Készíts egynapos étrendet a <sportolo_adatai> címkében leírt sportolónak, amely betartja az étrendi megkötéseit.

        <sportolo_adatai>
        - Magasság: {inputs["height"]}
        - Testsúly: {inputs["weight"]}
        - Cél: {inputs["goal"]}
        - Étrendi megkötések: {inputs["restrictions"]}
        </sportolo_adatai>

        {Guidelines}
        """;

    return await SendSingle(prompt);
}

// 6. promptverzió: a v5 + egy példa (one-shot). A példa a 18. lecke legjobb (9 pontos) válasza,
// a nem kért záró szakaszok nélkül. A laktózérzékeny tesztesetből származik, ezért az az eset szennyezett.
async Task<ChatResponse> RunPromptOneShot(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        Készíts egynapos étrendet a <sportolo_adatai> címkében leírt sportolónak, amely betartja az étrendi megkötéseit.

        <sportolo_adatai>
        - Magasság: {inputs["height"]}
        - Testsúly: {inputs["weight"]}
        - Cél: {inputs["goal"]}
        - Étrendi megkötések: {inputs["restrictions"]}
        </sportolo_adatai>

        {Guidelines}

        Íme egy mintabemenet és egy ideális válasz egy másik sportolóra:

        <minta_bemenet>
        - Magasság: 165 cm
        - Testsúly: 58 kg
        - Cél: Fogyás és az állóképesség javítása
        - Étrendi megkötések: Laktózérzékeny; az étrendnek követhetőnek kell lennie a munkahelyen, és egy délutáni edzés előtt is be kell illeszthetőnek lennie
        </minta_bemenet>

        <idealis_valasz>
        {mealPlanExample}
        </idealis_valasz>

        Ez a válasz azért ideális, mert tömör: csak a feltételezéseket, a napi összesítést és az étkezéseket
        tartalmazza, nem kért tanácsok nélkül. Minden étkezésnek pontos időpontja van, az adagok grammban szerepelnek,
        és az étkezések kalória- és makrotápanyag-értékeinek összege pontosan egyezik a napi összesítéssel.
        A hiányzó adatokat (nem, életkor, aktivitás) egy mondatban, feltételezésként mondja ki.
        A minta formáját kövesd, a tartalmat a <sportolo_adatai> alapján állítsd össze.
        """;

    return await SendSingle(prompt);
}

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
