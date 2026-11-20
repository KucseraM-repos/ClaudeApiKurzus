using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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

// Ugyanazon az adathalmazon futtatjuk mindkét promptot, így az eredményük összehasonlítható.
PromptVersion[] versions =
[
    new("v1-szabad-szoveg", RunPromptFreeText),
    new("v2-csak-megoldas", RunPromptSolutionOnly),
];

Stopwatch stopwatch = Stopwatch.StartNew();
List<VersionReport> reports = [];

foreach (PromptVersion version in versions)
{
    Console.WriteLine($"=== {version.Name} ===");

    List<EvalResult> results = await RunEval(client, dataset, version);
    reports.Add(new VersionReport(
        version.Name,
        results.Average(r => r.Score),
        results.Average(r => r.SyntaxScore),
        results.Average(r => r.Grade.Score),
        results));

    Console.WriteLine();
}

stopwatch.Stop();

File.WriteAllText(resultsPath, JsonSerializer.Serialize(reports, jsonOptions));

Console.WriteLine("=== Összehasonlítás ===");
foreach (VersionReport report in reports)
    Console.WriteLine($"{report.Name}: összesen {report.AverageScore:F1}, szintaxis {report.AverageSyntaxScore:F1}, modell {report.AverageModelScore:F1}");

Console.WriteLine();
Console.WriteLine($"Kész: {stopwatch.Elapsed.TotalSeconds:F1} másodperc.");
Console.WriteLine($"Eredmények: {resultsPath}");

Console.ReadLine();

// Az adathalmaz minden elemét lefuttatja és pontozza az adott promptverzióval.
static async Task<List<EvalResult>> RunEval(AnthropicClient client, EvalCase[] dataset, PromptVersion version)
{
    List<EvalResult> results = [];

    for (int i = 0; i < dataset.Length; i++)
    {
        Console.WriteLine($"--- {i + 1}/{dataset.Length}. teszteset ({dataset[i].Format}) ---");

        EvalResult result = await RunTestCase(client, dataset[i], version);
        results.Add(result);

        if (result.Truncated)
            Console.WriteLine("FIGYELEM: a válasz csonka, elérte a MaxTokens korlátot.");

        Console.WriteLine($"Szintaxis: {result.SyntaxScore}, modell: {result.Grade.Score}, összesen: {result.Score:F1} / 10");
    }

    return results;
}

// Lefuttatja a promptot, majd kóddal és modellel is pontozza a választ.
static async Task<EvalResult> RunTestCase(AnthropicClient client, EvalCase testCase, PromptVersion version)
{
    ChatResponse response = await version.Run(client, testCase);

    int syntaxScore = GradeSyntax(response.Text, testCase);
    Grade grade = await GradeByModel(client, testCase, response.Text);

    // A két pontszám egyenlő súllyal számít.
    double score = (syntaxScore + grade.Score) / 2.0;

    return new EvalResult(response.Text, testCase, grade, syntaxScore, score, response.Truncated);
}

// 1. promptverzió: nincs formátumra vonatkozó utasítás.
static async Task<ChatResponse> RunPromptFreeText(AnthropicClient client, EvalCase testCase)
{
    string prompt = $"""
        Oldd meg a következő feladatot:

        {testCase.TaskDescription}
        """;

    List<MessageParam> messages = [];
    AddUserMessage(messages, prompt);

    return await Chat(client, messages);
}

// 2. promptverzió: csak a megoldást kéri, külön JSON-mezőben.
static async Task<ChatResponse> RunPromptSolutionOnly(AnthropicClient client, EvalCase testCase)
{
    string prompt = $"""
        Oldd meg a következő feladatot:

        {testCase.TaskDescription}

        A solution mezőbe kizárólag {DescribeFormat(testCase.Format)} kerüljön.
        Ne írj mellé magyarázatot, és ne használj Markdown kódblokkot.
        """;

    List<MessageParam> messages = [];
    AddUserMessage(messages, prompt);

    OutputConfig outputConfig = CreateObjectOutputConfig(new Dictionary<string, object>
    {
        ["solution"] = new { type = "string" },
    });

    ChatResponse response = await Chat(client, messages, outputConfig: outputConfig);
    SolutionResponse solution = JsonSerializer.Deserialize<SolutionResponse>(response.Text)
        ?? throw new InvalidOperationException("A megoldás nem deszerializálható.");

    return response with { Text = solution.Solution };
}

static string DescribeFormat(string format) => format switch
{
    "csharp" => "egyetlen C# metódus",
    "json" => "egyetlen JSON-objektum",
    "regex" => "egyetlen, a .NET Regex osztályával használható reguláris kifejezés",
    _ => throw new InvalidOperationException($"Ismeretlen formátum: {format}"),
};

// A teszteset formátuma alapján választja ki az ellenőrzést.
static int GradeSyntax(string output, EvalCase testCase)
{
    string text = output.Trim();

    if (text.Length == 0)
        return 0;

    return testCase.Format switch
    {
        "csharp" => ValidateCSharp(text),
        "json" => ValidateJson(text),
        "regex" => ValidateRegex(text),
        _ => throw new InvalidOperationException($"Ismeretlen formátum: {testCase.Format}"),
    };
}

static int ValidateJson(string text)
{
    try
    {
        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Object ? 10 : 0;
    }
    catch (JsonException)
    {
        return 0;
    }
}

static int ValidateRegex(string text)
{
    // Szinte bármilyen mondat érvényes regex, ezért a többsoros választ külön kizárjuk.
    if (text.Contains('\n'))
        return 0;

    try
    {
        _ = new Regex(text);
        return 10;
    }
    catch (ArgumentException)
    {
        return 0;
    }
}

static int ValidateCSharp(string text)
{
    // Csak a szintaxist nézzük, a típusokat nem, ezért az AWS SDK-ra nincs szükség.
    // Script módban osztály nélküli, önálló metódus is érvényes.
    CSharpParseOptions options = CSharpParseOptions.Default.WithKind(SourceCodeKind.Script);
    SyntaxTree tree = CSharpSyntaxTree.ParseText(text, options);

    bool hasError = tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);
    bool hasMethod = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Any();

    return !hasError && hasMethod ? 10 : 0;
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

    var stringArray = new Dictionary<string, object>
    {
        ["type"] = "array",
        ["items"] = new { type = "string" },
    };

    // A pontszám az utolsó mező, így a modell az elemzés után dönt róla.
    OutputConfig outputConfig = CreateObjectOutputConfig(new Dictionary<string, object>
    {
        ["strengths"] = stringArray,
        ["weaknesses"] = stringArray,
        ["reasoning"] = new { type = "string" },
        ["score"] = new { type = "integer" },
    });

    ChatResponse response = await Chat(client, messages, outputConfig: outputConfig);
    Grade grade = JsonSerializer.Deserialize<Grade>(response.Text)
        ?? throw new InvalidOperationException("Az értékelés nem deszerializálható.");

    // A séma az egész számot garantálja, a tartományt nem, ezért itt ellenőrizzük.
    if (grade.Score is < 1 or > 10)
        throw new InvalidOperationException($"A pontszám kívül esik az 1-10 tartományon: {grade.Score}");

    return grade;
}

// Olyan objektumsémát készít, amelyben minden mező kötelező.
static OutputConfig CreateObjectOutputConfig(Dictionary<string, object> properties) => new()
{
    Format = new JsonOutputFormat
    {
        Schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(properties),
            ["required"] = JsonSerializer.SerializeToElement(properties.Keys),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        },
    },
};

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

/// <summary>Egy kiértékelendő promptverzió.</summary>
/// <param name="Name">A verzió neve.</param>
/// <param name="Run">A promptot lefuttató függvény.</param>
record PromptVersion(string Name, Func<AnthropicClient, EvalCase, Task<ChatResponse>> Run);

/// <summary>Egy modellhívás eredménye.</summary>
/// <param name="Text">A válasz szövege.</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
record ChatResponse(string Text, bool Truncated);

/// <summary>A 2. promptverzió strukturált válasza.</summary>
/// <param name="Solution">A feladat megoldása, magyarázat nélkül.</param>
record SolutionResponse(
    [property: JsonPropertyName("solution")] string Solution);

/// <summary>Egy teszteset a kiértékelési adathalmazban.</summary>
/// <param name="TaskDescription">A megoldandó AWS-feladat magyar leírása.</param>
/// <param name="Format">A várt megoldás típusa: csharp, json vagy regex.</param>
record EvalCase(
    [property: JsonPropertyName("task")] string TaskDescription,
    [property: JsonPropertyName("format")] string Format);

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
/// <param name="Output">A modell válasza.</param>
/// <param name="TestCase">A kiértékelt teszteset.</param>
/// <param name="Grade">A pontozó modell értékelése.</param>
/// <param name="SyntaxScore">A kódalapú ellenőrzés pontszáma: 0 vagy 10.</param>
/// <param name="Score">A két pontszám átlaga.</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
record EvalResult(
    [property: JsonPropertyName("output")] string Output,
    [property: JsonPropertyName("test_case")] EvalCase TestCase,
    [property: JsonPropertyName("grade")] Grade Grade,
    [property: JsonPropertyName("syntax_score")] int SyntaxScore,
    [property: JsonPropertyName("score")] double Score,
    [property: JsonPropertyName("truncated")] bool Truncated);

/// <summary>Egy promptverzió összesített eredménye.</summary>
/// <param name="Name">A verzió neve.</param>
/// <param name="AverageScore">Az összesített pontszámok átlaga.</param>
/// <param name="AverageSyntaxScore">A kódalapú pontszámok átlaga.</param>
/// <param name="AverageModelScore">A modell pontszámainak átlaga.</param>
/// <param name="Results">A tesztesetek eredményei.</param>
record VersionReport(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("average_score")] double AverageScore,
    [property: JsonPropertyName("average_syntax_score")] double AverageSyntaxScore,
    [property: JsonPropertyName("average_model_score")] double AverageModelScore,
    [property: JsonPropertyName("results")] List<EvalResult> Results);
