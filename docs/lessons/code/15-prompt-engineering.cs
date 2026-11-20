using System.Diagnostics;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Evaluation;

// 15. lecke: Prompt engineering – kiinduló mérés egy szándékosan naiv prompttal.
// A 16-19. lecke ugyanezen az adathalmazon javítja a promptot, ezért az adathalmaz csak egyszer készül.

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

foreach (TestCase testCase in dataset)
    Console.WriteLine($"- {testCase.Scenario}");

Console.WriteLine();

const string ExtraCriteria = """
    A válasznak tartalmaznia kell:
    - a napi összes kalóriát;
    - a makrotápanyagok bontását;
    - az étkezéseket pontos ételekkel, adagokkal és időpontokkal.
    """;

EvalReport report = await evaluator.RunEvaluationAsync(
    name: "v1-naiv",
    runPrompt: RunPromptNaive,
    dataset: dataset,
    extraCriteria: ExtraCriteria,
    resultsFile: Path.Combine(projectDirectory, "meal-plan-v1-results.json"),
    htmlReportFile: Path.Combine(projectDirectory, "meal-plan-v1-report.html"));

stopwatch.Stop();

foreach (EvalResult result in report.Results)
{
    string truncated = result.Truncated ? " (CSONKA)" : "";
    Console.WriteLine($"{result.Grade.Score,2} pont{truncated} – {result.TestCase.Scenario}");
    Console.WriteLine($"   {result.Grade.Reasoning}");
}

Console.WriteLine();
Console.WriteLine($"Átlag: {report.AverageScore:F1} / 10");
Console.WriteLine($"Tokenek: {chat.InputTokens} input, {chat.OutputTokens} output");
Console.WriteLine($"Kész: {stopwatch.Elapsed.TotalSeconds:F1} másodperc.");
Console.WriteLine($"HTML-riport: {Path.Combine(projectDirectory, "meal-plan-v1-report.html")}");

Console.ReadLine();

// Az 1. promptverzió: szándékosan naiv, ez a kiinduló mérés.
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
