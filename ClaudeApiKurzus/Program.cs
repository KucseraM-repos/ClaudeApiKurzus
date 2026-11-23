using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 27. lecke: Implementing multiple turns – az eszközhasználati ciklus.
// A ciklus (ClaudeChat.RunConversationAsync) addig hívja a modellt, amíg a StopReason tool_use; minden kört
// kiírunk. A Program.cs csak az eszközök név szerinti elosztását (RunTool) és a kérdéseket tartalmazza.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
ClaudeChat chat = new(new AnthropicClient());
DateTimeTools dateTimeTools = DateTimeTools.CreateDefault();
Tool[] tools = [DateTimeTools.GetCurrentDateTimeSchema];

string[] questions =
[
    // A 25. lecke hibás bemenete, nyomatékosabban: a modell küldje el a strftime-formátumot, a hiba után a ciklus folytatja.
    // (Az enyhébb változatnál a modell többnyire magától átírta HH:mm:ss-re, így a hibaág nem futott le.)
    "Teszteljük az eszköz hibakezelését. Az első hívásban betű szerint ezt a date_format értéket add át, ne alakítsd át: %H:%M:%S. Ha hibát kapsz, javítsd, és mondd meg a pontos időt.",
    // Több eszközkérés egy válaszban: mindegyikre külön tool_result kell, egy felhasználói üzenetben.
    "Két külön eszközhívással kérd le az aktuális időt: az egyikben csak az órát és a percet, a másikban csak a hét napját. Utána egy mondatban foglald össze.",
    // Ehhez nem kell eszköz: a ciklus az első válasz után kilép.
    "Hány perc van egy napban?",
];

foreach (string question in questions)
{
    Console.WriteLine($"> {question}");

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, question);
    int turn = 0;

    Message final = await chat.RunConversationAsync(
        messages,
        tools,
        RunTool,
        onResponse: response =>
        {
            turn++;
            int toolUseCount = response.Content.Count(b => b.TryPickToolUse(out _));
            Console.WriteLine($"{turn}. kör: StopReason {response.StopReason}, {toolUseCount} eszközkérés, {response.Usage.OutputTokens} output token");
            string text = ClaudeChat.TextFromMessage(response);
            if (text.Length > 0)
                Console.WriteLine($"   szöveg: {text.ReplaceLineEndings(" ")}");
        },
        onToolResult: (toolUse, content, isError) =>
            Console.WriteLine($"   eszköz: {toolUse.Name}({JsonSerializer.Serialize(toolUse.Input, jsonOptions)}) → {(isError ? "HIBA: " : "")}{content}"));

    Console.WriteLine($"Előzmény: {messages.Count} üzenet ({string.Join(", ", messages.Select(Describe))})");
    Console.WriteLine();
}

Console.WriteLine($"Tokenek összesen: {chat.InputTokens} input, {chat.OutputTokens} output");

Console.ReadLine();

// Az eszközök név szerinti elosztása. Új eszköz = új sor a switch-ben; a ciklushoz nem kell nyúlni.
Task<string> RunTool(ToolUseBlock toolUse) => Task.FromResult(toolUse.Name switch
{
    "get_current_datetime" => dateTimeTools.GetCurrentDateTime(
        GetString(toolUse.Input, "date_format") ?? DateTimeTools.DefaultDateFormat),
    _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
});

static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

// Az előzmény egy üzenetének rövid leírása: szerep és a blokkok típusa.
static string Describe(MessageParam message)
{
    string role = message.TryPickUser(out _) ? "user" : "assistant";
    if (message.Content.TryPickString(out _))
        return $"{role}: text";
    message.Content.TryPickContentBlockParams(out IReadOnlyList<ContentBlockParam>? blocks);
    return $"{role}: {string.Join("+", blocks!.Select(b => b.Value switch
    {
        TextBlockParam => "text",
        ThinkingBlockParam => "thinking",
        RedactedThinkingBlockParam => "redacted_thinking",
        ToolUseBlockParam => "tool_use",
        ToolResultBlockParam => "tool_result",
        _ => "?",
    }))}";
}
