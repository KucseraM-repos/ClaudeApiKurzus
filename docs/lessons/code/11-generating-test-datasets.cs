using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Models.Messages;

Console.OutputEncoding = Encoding.UTF8;

AnthropicClient client = new();

// A bin\Debug\net10.0 mappából három szinttel feljebb van a projekt mappája.
string datasetPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "dataset.json"));

JsonSerializerOptions jsonOptions = new()
{
    WriteIndented = true,
    // Így az ékezetes betűk olvashatók maradnak a fájlban, nem \uXXXX formában kerülnek bele.
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

// A promptverziók csak ugyanazon az adathalmazon hasonlíthatók össze, ezért a meglévőt nem írjuk felül.
if (File.Exists(datasetPath))
{
    Console.WriteLine($"Az adathalmaz már létezik, nem generálom újra: {datasetPath}");
    Console.WriteLine("Új adathalmazhoz töröld a fájlt.");
    Console.WriteLine();

    EvalCase[] existingCases = JsonSerializer.Deserialize<EvalCase[]>(File.ReadAllText(datasetPath))
        ?? throw new InvalidOperationException("A dataset.json nem olvasható be.");
    PrintCases(existingCases);
}
else
{
    EvalCase[] cases = await GenerateDataset(client);
    PrintCases(cases);

    File.WriteAllText(datasetPath, JsonSerializer.Serialize(cases, jsonOptions));
    Console.WriteLine();
    Console.WriteLine($"Elmentve: {datasetPath}");
}

Console.ReadLine();

static async Task<EvalCase[]> GenerateDataset(AnthropicClient client)
{
    const string prompt = """
        Készíts kiértékelési adathalmazt egy prompt kiértékeléséhez. Az adathalmazzal olyan
        promptokat fogunk értékelni, amelyek AWS-hez kapcsolódó feladatokra C# kódot, JSON-t
        vagy reguláris kifejezést állítanak elő.

        Minden elem egy feladat leírása, amelynek a megoldásához C# kód, JSON vagy reguláris
        kifejezés kell. A leírások magyarul készüljenek.

        Követelmények:
        * Olyan feladatokat adj, amelyek egyetlen C# metódussal, egyetlen JSON-objektummal
          vagy egyetlen reguláris kifejezéssel megoldhatók.
        * Olyan feladatokat adj, amelyekhez nem kell sok kódot írni.
        * Mindhárom megoldástípus szerepeljen.

        Pontosan 3 elemet készíts.
        """;

    List<MessageParam> messages = [];
    AddUserMessage(messages, prompt);

    string json = await Chat(client, messages, outputConfig: CreateDatasetOutputConfig());
    EvalDataset dataset = JsonSerializer.Deserialize<EvalDataset>(json)
        ?? throw new InvalidOperationException("A válasz nem deszerializálható EvalDataset-té.");
    return dataset.Tasks;
}

static OutputConfig CreateDatasetOutputConfig()
{
    // A gyökér objektum, a tömb a "tasks" mezőben van; a darabszámot a prompt adja meg.
    var evalCaseSchema = new Dictionary<string, object>
    {
        ["type"] = "object",
        ["properties"] = new Dictionary<string, object> { ["task"] = new { type = "string" } },
        ["required"] = new[] { "task" },
        ["additionalProperties"] = false,
    };

    return new OutputConfig
    {
        Format = new JsonOutputFormat
        {
            Schema = new Dictionary<string, JsonElement>
            {
                ["type"] = JsonSerializer.SerializeToElement("object"),
                ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
                {
                    ["tasks"] = new Dictionary<string, object> { ["type"] = "array", ["items"] = evalCaseSchema },
                }),
                ["required"] = JsonSerializer.SerializeToElement(new[] { "tasks" }),
                ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            },
        },
    };
}

static void PrintCases(EvalCase[] cases)
{
    for (int i = 0; i < cases.Length; i++)
        Console.WriteLine($"{i + 1}. {cases[i].TaskDescription}");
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

/// <summary>A modell válaszának gyökérobjektuma a strukturált kimenethez.</summary>
/// <param name="Tasks">A generált tesztesetek.</param>
record EvalDataset(
    [property: JsonPropertyName("tasks")] EvalCase[] Tasks);

/// <summary>Egy teszteset a kiértékelési adathalmazban.</summary>
/// <param name="TaskDescription">A megoldandó AWS-feladat magyar leírása.</param>
record EvalCase(
    [property: JsonPropertyName("task")] string TaskDescription);
