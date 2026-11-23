using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 28. lecke: Using multiple tools – három eszköz: aktuális idő, dátumszámítás, emlékeztető.
// A ciklus (ClaudeChat.RunConversationAsync) változatlan; új eszköz = séma a listába + egy ág a RunTool-ba.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
ClaudeChat chat = new(new AnthropicClient());
DateTimeTools dateTimeTools = DateTimeTools.CreateDefault();
ReminderTools reminderTools = ReminderTools.CreateDefault();
Tool[] tools = [DateTimeTools.GetCurrentDateTimeSchema, DateTimeTools.AddDurationToDateTimeSchema, ReminderTools.SetReminderSchema];

string[] questions =
[
    // A kurzus esete: dátumszámítás, majd emlékeztető. Helyes dátum: 2050-06-27 (hétfő).
    "Állíts be egy emlékeztetőt az orvosi időpontomra. 2050. január 1. után 177 nappal lesz.",
    // Relatív időpont: mindhárom eszköz kell (mai dátum → +2 hónap → emlékeztető).
    "Emlékeztess 2 hónap múlva reggel 9-kor, hogy vigyem el az autót műszaki vizsgára.",
    // Hónap végi igazítás: január 31. + 1 hónap = február 28. (2027 nem szökőév).
    "Állíts be emlékeztetőt a havi zárásra: 2027. január 31. után egy hónappal, délután 4-kor.",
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

Console.WriteLine("Beállított emlékeztetők:");
foreach (Reminder reminder in reminderTools.Reminders)
    Console.WriteLine($"   {reminder.Time:yyyy-MM-dd HH:mm} – {reminder.Content}");
Console.WriteLine();

Console.WriteLine($"Tokenek összesen: {chat.InputTokens} input, {chat.OutputTokens} output");

Console.ReadLine();

// Az eszközök név szerinti elosztása. Új eszköz = új sor a switch-ben; a ciklushoz nem kell nyúlni.
Task<string> RunTool(ToolUseBlock toolUse)
{
    IReadOnlyDictionary<string, JsonElement> input = toolUse.Input;

    return Task.FromResult(toolUse.Name switch
    {
        "get_current_datetime" => dateTimeTools.GetCurrentDateTime(
            GetString(input, "date_format") ?? DateTimeTools.DefaultDateFormat),
        "add_duration_to_datetime" => dateTimeTools.AddDurationToDateTime(
            RequireString(input, "datetime_str"),
            GetDouble(input, "duration") ?? 0,
            GetString(input, "unit") ?? "days",
            GetString(input, "input_format") ?? DateTimeTools.DefaultInputFormat),
        "set_reminder" => reminderTools.SetReminder(
            RequireString(input, "content"),
            RequireString(input, "timestamp")),
        _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
    });
}

// A JSON-paraméterek kiolvasása; C#-ban nincs **kwargs. A hiányzó kötelező paraméter hibaként megy a modellnek.
static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

static string RequireString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    GetString(input, name) ?? throw new ArgumentException($"Hiányzó vagy nem szöveges kötelező paraméter: {name}.");

static double? GetDouble(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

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
