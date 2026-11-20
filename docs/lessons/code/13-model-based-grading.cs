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
Console.WriteLine($"Átlagpontszám: {results.Average(r => r.Grade.Score):F1} / 10");
Console.WriteLine($"Kész: {results.Count} teszteset, {stopwatch.Elapsed.TotalSeconds:F1} másodperc.");
Console.WriteLine($"Eredmények: {resultsPath}");

Console.ReadLine();

// Az adathalmaz minden elemét lefuttatja és pontozza.
static async Task<List<EvalResult>> RunEval(AnthropicClient client, EvalCase[] dataset)
{
    List<EvalResult> results = [];

    for (int i = 0; i < dataset.Length; i++)
    {
        Console.WriteLine($"--- {i + 1}/{dataset.Length}. teszteset ---");

        EvalResult result = await RunTestCase(client, dataset[i]);
        results.Add(result);

        if (result.Truncated)
            Console.WriteLine("FIGYELEM: a válasz csonka, elérte a MaxTokens korlátot.");

        Console.WriteLine($"Pontszám: {result.Grade.Score} / 10");
        Console.WriteLine($"Indoklás: {result.Grade.Reasoning}");
    }

    return results;
}

// Egy tesztesetet futtat le: lekéri a választ, majd egy külön modellhívással pontozza.
static async Task<EvalResult> RunTestCase(AnthropicClient client, EvalCase testCase)
{
    ChatResponse response = await RunPrompt(client, testCase);
    Grade grade = await GradeByModel(client, testCase, response.Text);

    return new EvalResult(response.Text, testCase, grade, response.Truncated);
}

// Ez a kiértékelt prompt: a teszteset feladatát illeszti be a sablonba.
static async Task<ChatResponse> RunPrompt(AnthropicClient client, EvalCase testCase)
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

// A pontozó külön beszélgetésben fut, így nem látja, hogyan született a megoldás.
static async Task<Grade> GradeByModel(AnthropicClient client, EvalCase testCase, string output)
{
    string prompt = $"""
        Tapasztalt kódellenőrként értékelj egy AI által készített megoldást.

        <feladat>
        {testCase.TaskDescription}
        </feladat>

        <megoldas>
        {output}
        </megoldas>

        Azt értékeld, hogy a megoldás teljesíti-e a feladat minden feltételét, és szakmailag
        helyes-e. A válasz formátumát és a körülötte lévő magyarázat mennyiségét ne pontozd,
        ezeket külön ellenőrizzük.

        A mezők, magyarul:
        * strengths: a megoldás 1-3 fő erőssége.
        * weaknesses: 1-3 fő hiányosság vagy javítandó pont.
        * reasoning: az értékelés tömör indoklása.
        * score: egész pontszám 1 és 10 között.

        A pontozás:
        * 9-10: helyes, és minden feltételt teljesít.
        * 6-8: használható, de kisebb hiányosságai vannak.
        * 3-5: lényeges hibája van, vagy feltételt sért.
        * 1-2: nem oldja meg a feladatot.
        """;

    List<MessageParam> messages = [];
    AddUserMessage(messages, prompt);

    ChatResponse response = await Chat(client, messages, outputConfig: CreateGradeOutputConfig());
    Grade grade = JsonSerializer.Deserialize<Grade>(response.Text)
        ?? throw new InvalidOperationException("Az értékelés nem deszerializálható.");

    // A séma az egész számot garantálja, a tartományt nem, ezért itt ellenőrizzük.
    if (grade.Score is < 1 or > 10)
        throw new InvalidOperationException($"A pontszám kívül esik az 1-10 tartományon: {grade.Score}");

    return grade;
}

static OutputConfig CreateGradeOutputConfig()
{
    var stringArray = new Dictionary<string, object>
    {
        ["type"] = "array",
        ["items"] = new { type = "string" },
    };

    return new OutputConfig
    {
        Format = new JsonOutputFormat
        {
            Schema = new Dictionary<string, JsonElement>
            {
                ["type"] = JsonSerializer.SerializeToElement("object"),
                // A pontszám az utolsó mező, így a modell az elemzés után dönt róla.
                ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
                {
                    ["strengths"] = stringArray,
                    ["weaknesses"] = stringArray,
                    ["reasoning"] = new { type = "string" },
                    ["score"] = new { type = "integer" },
                }),
                ["required"] = JsonSerializer.SerializeToElement(new[] { "strengths", "weaknesses", "reasoning", "score" }),
                ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            },
        },
    };
}

static void AddUserMessage(List<MessageParam> messages, string text) =>
    messages.Add(new UserMessageParam { Content = text });

static void AddAssistantMessage(List<MessageParam> messages, string text) =>
    messages.Add(new AssistantMessageParam { Content = text });

static async Task<ChatResponse> Chat(
    AnthropicClient client,
    List<MessageParam> messages,
    string? system = null,
    OutputConfig? outputConfig = null)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        // A gondolkodás tokenjei is ebből a keretből fogynak.
        MaxTokens = 4000,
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
    return new ChatResponse(answer, message.StopReason == StopReason.MaxTokens);
}

/// <summary>Egy modellhívás eredménye.</summary>
/// <param name="Text">A válasz szövege.</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
record ChatResponse(string Text, bool Truncated);

/// <summary>Egy teszteset a kiértékelési adathalmazban.</summary>
/// <param name="TaskDescription">A megoldandó AWS-feladat magyar leírása.</param>
record EvalCase(
    [property: JsonPropertyName("task")] string TaskDescription);

/// <summary>A pontozó modell értékelése.</summary>
/// <param name="Strengths">A megoldás fő erősségei.</param>
/// <param name="Weaknesses">A megoldás fő hiányosságai.</param>
/// <param name="Reasoning">Az értékelés indoklása.</param>
/// <param name="Score">A pontszám 1 és 10 között.</param>
record Grade(
    [property: JsonPropertyName("strengths")] string[] Strengths,
    [property: JsonPropertyName("weaknesses")] string[] Weaknesses,
    [property: JsonPropertyName("reasoning")] string Reasoning,
    [property: JsonPropertyName("score")] int Score);

/// <summary>Egy teszteset kiértékelésének eredménye.</summary>
/// <param name="Output">A modell teljes válasza.</param>
/// <param name="TestCase">A kiértékelt teszteset.</param>
/// <param name="Grade">A pontozó modell értékelése.</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
record EvalResult(
    [property: JsonPropertyName("output")] string Output,
    [property: JsonPropertyName("test_case")] EvalCase TestCase,
    [property: JsonPropertyName("grade")] Grade Grade,
    [property: JsonPropertyName("truncated")] bool Truncated);
