using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 26. lecke: Multi-turn conversations with tools – előkészítés a ciklushoz.
// A kurzus kérdése ("Melyik nap lesz 103 nap múlva?") két eszközt igényelne: az aktuális dátumot és a dátumhoz
// hozzáadást. Nálunk egyelőre csak az első van, és csak egy kört kezelünk. Megnézzük, mit kezd ezzel a modell,
// és a számolását C#-ban ellenőrizzük. A ciklus a 27., a második eszköz a 28. lecke.

Console.OutputEncoding = Encoding.UTF8;

const int Days = 103;
const int Runs = 3;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
CultureInfo hu = CultureInfo.GetCultureInfo("hu-HU");
ClaudeChat chat = new(new AnthropicClient());
DateTimeTools dateTimeTools = DateTimeTools.CreateDefault();
Tool[] tools = [DateTimeTools.GetCurrentDateTimeSchema];

// Az ellenőrzéshez ugyanazt az időzónát használjuk, mint az eszköz.
TimeZoneInfo budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, budapest).DateTime);
DateOnly expected = today.AddDays(Days);
Console.WriteLine($"Ma: {today.ToString("yyyy. MMMM d., dddd", hu)} → a helyes válasz: {expected.ToString("yyyy. MMMM d., dddd", hu)}");
Console.WriteLine();

string question = $"Melyik nap lesz {Days} nap múlva a mai naptól? Add meg a dátumot és a hét napját.";

for (int run = 1; run <= Runs; run++)
{
    Console.WriteLine($"=== {run}. futás: {question}");

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, question);

    // Egy kör, mint a 25. leckében: kérés → eszközök → eredmények → válasz.
    Message response = await chat.CreateAsync(messages, tools);
    PrintResponse(1, response);

    if (response.StopReason == StopReason.ToolUse)
    {
        ClaudeChat.AddUserMessage(messages, RunTools(response));
        Message final = await chat.CreateAsync(messages, tools);
        PrintResponse(2, final);

        if (final.StopReason == StopReason.ToolUse)
            Console.WriteLine("   (Újabb eszközkérés jött; ezt a 27. lecke ciklusa kezelné.)");
    }

    Console.WriteLine();
}

Console.WriteLine($"Tokenek összesen: {chat.InputTokens} input, {chat.OutputTokens} output");

Console.ReadLine();

void PrintResponse(int index, Message message)
{
    Console.WriteLine($"{index}. válasz: StopReason {message.StopReason}, {message.Usage.OutputTokens} output token");
    string text = ClaudeChat.TextFromMessage(message);
    if (text.Length > 0)
        Console.WriteLine($"   szöveg: {text.ReplaceLineEndings(" ")}");
}

// Minden tool_use blokkra egy tool_result. A 27. leckében ez kerül át a ciklusba.
List<ContentBlockParam> RunTools(Message message)
{
    List<ContentBlockParam> results = [];

    foreach (ContentBlock block in message.Content)
    {
        if (!block.TryPickToolUse(out ToolUseBlock? toolUse))
            continue;

        (string content, bool isError) = RunTool(toolUse);
        results.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = content, IsError = isError });
        Console.WriteLine($"   eszköz: {toolUse.Name}({JsonSerializer.Serialize(toolUse.Input, jsonOptions)}) → {(isError ? "HIBA: " : "")}{content}");
    }

    return results;
}

// A hibát nem dobjuk tovább: is_error = true-val visszaküldjük, hogy a modell javíthasson (25. lecke).
(string Content, bool IsError) RunTool(ToolUseBlock toolUse)
{
    try
    {
        string output = toolUse.Name switch
        {
            "get_current_datetime" => dateTimeTools.GetCurrentDateTime(
                toolUse.Input.TryGetValue("date_format", out JsonElement format) && format.ValueKind == JsonValueKind.String
                    ? format.GetString()!
                    : DateTimeTools.DefaultDateFormat),
            _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
        };

        return (output, false);
    }
    catch (ArgumentException ex)
    {
        return (ex.Message, true);
    }
}
