using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

Console.OutputEncoding = Encoding.UTF8;

AnthropicClient client = new();

const string systemPrompt = "Mindig magyarul válaszolj.";
const string question = "Generálj egy nagyon rövid AWS EventBridge szabályt JSON-ként, amely az EC2 példányok elindulását figyeli.";

// 1. lépés: a probléma – sima kérésnél a JSON markdown-blokkba és magyarázatba csomagolva jön.
Console.WriteLine("=== 1. lépés: sima kérés ===");
List<MessageParam> plainMessages = [];
AddUserMessage(plainMessages, question);
Console.WriteLine(await Chat(client, plainMessages, systemPrompt));




// 2. lépés: a Python-lecke módszere (prefill + stop sequence). A Claude 4.6 és újabb modellek
// a prefillt 400-as hibával elutasítják – ezt mutatjuk meg.
Console.WriteLine();
Console.WriteLine("=== 2. lépés: prefill + stop sequence (a Python-lecke módszere) ===");
List<MessageParam> prefillMessages = [];
AddUserMessage(prefillMessages, question);
AddAssistantMessage(prefillMessages, "```json");
try
{
    Console.WriteLine(await Chat(client, prefillMessages, systemPrompt, stopSequences: ["```"]));
}
catch (AnthropicBadRequestException ex)
{
    Console.WriteLine($"400-as hiba, ahogy vártuk: {ex.Message}");
}

// 3. lépés: a modern megoldás – strukturált kimenet JSON sémával.
Console.WriteLine();
Console.WriteLine("=== 3. lépés: strukturált kimenet ===");
List<MessageParam> structuredMessages = [];
AddUserMessage(structuredMessages, question);
string json = await Chat(client, structuredMessages, systemPrompt, outputConfig: CreateEventBridgeRuleOutputConfig());
Console.WriteLine("Nyers válasz:");
Console.WriteLine(json);

EventBridgeRule rule = JsonSerializer.Deserialize<EventBridgeRule>(json)
    ?? throw new InvalidOperationException("A válasz nem deszerializálható EventBridgeRule-lá.");
Console.WriteLine();
Console.WriteLine("Deszerializálva C# recordba:");
Console.WriteLine($"  Source:     {string.Join(", ", rule.Source)}");
Console.WriteLine($"  DetailType: {string.Join(", ", rule.DetailType)}");
Console.WriteLine($"  State:      {string.Join(", ", rule.Detail.State)}");

Console.ReadLine();

static OutputConfig CreateEventBridgeRuleOutputConfig()
{
    // additionalProperties: false minden objektumszinten – így a modell nem tehet bele kitalált mezőket.
    var stringArray = new { type = "array", items = new { type = "string" } };

    return new OutputConfig
    {
        Format = new JsonOutputFormat
        {
            Schema = new Dictionary<string, JsonElement>
            {
                ["type"] = JsonSerializer.SerializeToElement("object"),
                ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
                {
                    ["source"] = stringArray,
                    ["detail-type"] = stringArray,
                    ["detail"] = new Dictionary<string, object>
                    {
                        ["type"] = "object",
                        ["properties"] = new Dictionary<string, object> { ["state"] = stringArray },
                        ["required"] = new[] { "state" },
                        ["additionalProperties"] = false,
                    },
                }),
                ["required"] = JsonSerializer.SerializeToElement(new[] { "source", "detail-type", "detail" }),
                ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            },
        },
    };
}

static void AddUserMessage(List<MessageParam> messages, string text) =>
    messages.Add(new UserMessageParam { Content = text });

static void AddAssistantMessage(List<MessageParam> messages, string text) =>
    messages.Add(new AssistantMessageParam { Content = text });

static async Task<string> Chat(
    AnthropicClient client,
    List<MessageParam> messages,
    string? system = null,
    OutputConfig? outputConfig = null,
    List<string>? stopSequences = null)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 1000,
        Messages = messages,
    };

    // Az opcionális mezőket csak akkor állítjuk be, ha van értékük, különben null menne a kérésbe.
    if (system is not null)
        parameters = parameters with { System = system };
    if (outputConfig is not null)
        parameters = parameters with { OutputConfig = outputConfig };
    if (stopSequences is not null)
        parameters = parameters with { StopSequences = stopSequences };

    Message message = await client.Messages.Create(parameters);
    string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));

    AddAssistantMessage(messages, answer);
    Console.WriteLine($"[Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}, stop: {message.StopReason}]");
    return answer;
}

/// <summary>Egy AWS EventBridge szabály eseménymintája (event pattern), a strukturált kimenet sémája szerint.</summary>
/// <param name="Source">Az eseményforrások, pl. <c>aws.ec2</c>.</param>
/// <param name="DetailType">Az eseménytípusok, pl. <c>EC2 Instance State-change Notification</c>.</param>
/// <param name="Detail">Az esemény részleteire vonatkozó szűrés.</param>
record EventBridgeRule(
    [property: JsonPropertyName("source")] string[] Source,
    [property: JsonPropertyName("detail-type")] string[] DetailType,
    [property: JsonPropertyName("detail")] EventBridgeDetail Detail);

/// <summary>Az EventBridge esemény részleteire vonatkozó szűrés.</summary>
/// <param name="State">A figyelt EC2 állapotok, pl. <c>running</c>.</param>
record EventBridgeDetail(
    [property: JsonPropertyName("state")] string[] State);
