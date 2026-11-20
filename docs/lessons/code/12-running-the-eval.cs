using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Models.Messages;

Console.OutputEncoding = Encoding.UTF8;

AnthropicClient client = new();

// A bin\Debug\net10.0 mappából három szinttel feljebb van a projekt mappája.
string projectDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
string datasetPath = Path.Combine(projectDirectory, "dataset.json");
string resultsPath = Path.Combine(projectDirectory, "eval-results.json");

JsonSerializerOptions jsonOptions = new()
{
    WriteIndented = true,
    // Így az ékezetes betűk és a kódban lévő < > " karakterek olvashatók maradnak a fájlban.
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

EvalCase[] dataset = JsonSerializer.Deserialize<EvalCase[]>(File.ReadAllText(datasetPath))
    ?? throw new InvalidOperationException("A dataset.json nem olvasható be.");

Stopwatch stopwatch = Stopwatch.StartNew();
List<EvalResult> results = await RunEval(client, dataset);
stopwatch.Stop();

File.WriteAllText(resultsPath, JsonSerializer.Serialize(results, jsonOptions));

Console.WriteLine();
Console.WriteLine($"Kész: {results.Count} teszteset, {stopwatch.Elapsed.TotalSeconds:F1} másodperc.");
Console.WriteLine($"Eredmények: {resultsPath}");

Console.ReadLine();

// Az adathalmaz minden elemét lefuttatja, és összegyűjti az eredményeket.
static async Task<List<EvalResult>> RunEval(AnthropicClient client, EvalCase[] dataset)
{
    List<EvalResult> results = [];

    for (int i = 0; i < dataset.Length; i++)
    {
        Console.WriteLine($"--- {i + 1}/{dataset.Length}. teszteset ---");

        EvalResult result = await RunTestCase(client, dataset[i]);
        results.Add(result);

        Console.WriteLine($"Válasz: {result.Output.Length} karakter, pontszám: {result.Score}");
    }

    return results;
}

// Egy tesztesetet futtat le: lekéri a választ, majd pontozza.
static async Task<EvalResult> RunTestCase(AnthropicClient client, EvalCase testCase)
{
    string output = await RunPrompt(client, testCase);

    // TODO: valódi pontozás a 13. leckében. Addig minden válasz fix 10 pontot kap.
    const int score = 10;

    return new EvalResult(output, testCase, score);
}

// Ez a kiértékelt prompt: a teszteset feladatát illeszti be a sablonba.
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

static void AddUserMessage(List<MessageParam> messages, string text) =>
    messages.Add(new UserMessageParam { Content = text });

static void AddAssistantMessage(List<MessageParam> messages, string text) =>
    messages.Add(new AssistantMessageParam { Content = text });

static async Task<string> Chat(
    AnthropicClient client,
    List<MessageParam> messages,
    string? system = null,
    OutputConfig? outputConfig = null)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 2000,
        Messages = messages,
    };

    if (system is not null)
        parameters = parameters with { System = system };
    if (outputConfig is not null)
        parameters = parameters with { OutputConfig = outputConfig };

    Message message = await client.Messages.Create(parameters);
    Console.WriteLine($"[Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}, stop: {message.StopReason}]");

    // Ha a válasz nem normálisan ért véget, a JSON csonka vagy hiányos lehet.
    if (outputConfig is not null && message.StopReason != StopReason.EndTurn)
        throw new InvalidOperationException($"A strukturált válasz nem teljes, a leállás oka: {message.StopReason}");

    string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    AddAssistantMessage(messages, answer);
    return answer;
}

/// <summary>Egy teszteset a kiértékelési adathalmazban.</summary>
/// <param name="TaskDescription">A megoldandó AWS-feladat magyar leírása.</param>
record EvalCase(
    [property: JsonPropertyName("task")] string TaskDescription);

/// <summary>Egy teszteset kiértékelésének eredménye.</summary>
/// <param name="Output">A modell teljes válasza.</param>
/// <param name="TestCase">A kiértékelt teszteset.</param>
/// <param name="Score">A válasz pontszáma.</param>
record EvalResult(
    [property: JsonPropertyName("output")] string Output,
    [property: JsonPropertyName("test_case")] EvalCase TestCase,
    [property: JsonPropertyName("score")] int Score);
