using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 24. lecke: Handling message blocks – első hívás eszközzel. A válasz több blokkból állhat
// (gondolkodás, szöveg, eszközkérés), és mindet vissza kell tenni az előzménybe.
// Az eszközt még nem futtatjuk le: az eredmény visszaküldése a 25. lecke.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
ClaudeChat chat = new(new AnthropicClient());

string[] questions =
[
    // A kurzus kérdése.
    "Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.",
    // Összetettebb kérdés: itt valószínűbb a szöveges bevezető és a gondolkodás is.
    "Hány nap van még hátra az idei évből, és melyik napra esik idén szenteste? Írd le röviden, hogyan számolsz.",
];

foreach (string question in questions)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, question);

    Message response = await chat.CreateAsync(messages, [DateTimeTools.GetCurrentDateTimeSchema]);

    Console.WriteLine($"> {question}");
    Console.WriteLine($"StopReason: {response.StopReason}, tokenek: {response.Usage.InputTokens} input, {response.Usage.OutputTokens} output");
    Console.WriteLine($"--- A válasz {response.Content.Count} blokkja ---");

    foreach (ContentBlock block in response.Content)
    {
        if (block.TryPickThinking(out ThinkingBlock? thinking))
            Console.WriteLine($"thinking: {thinking.Thinking.Length} karakter szöveg, aláírás: {thinking.Signature.Length} karakter");
        else if (block.TryPickText(out TextBlock? text))
            Console.WriteLine($"text: {text.Text}");
        else if (block.TryPickToolUse(out ToolUseBlock? toolUse))
            Console.WriteLine($"tool_use: id={toolUse.ID}, name={toolUse.Name}, input={JsonSerializer.Serialize(toolUse.Input, jsonOptions)}");
        else
            Console.WriteLine($"egyéb: {block.Json}");
    }

    Console.WriteLine("--- Az előzmény (messages) a hívás után ---");
    foreach (MessageParam message in messages)
    {
        // A szerializált üzenetből olvassuk ki a szerepet és a blokkok típusát: ez menne vissza a következő hívásban.
        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(message));
        JsonElement root = json.RootElement;
        JsonElement content = root.GetProperty("content");
        string blocks = content.ValueKind == JsonValueKind.String
            ? "text (string)"
            : string.Join(", ", content.EnumerateArray().Select(b => b.GetProperty("type").GetString()));
        Console.WriteLine($"{root.GetProperty("role").GetString()}: {blocks}");
    }

    Console.WriteLine();
}

Console.ReadLine();
