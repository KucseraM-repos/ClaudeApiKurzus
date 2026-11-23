using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 25. lecke: Sending tool results – az eszköz lefuttatása és az eredmény visszaküldése tool_result blokkban.
// Egyetlen kör: kérdés → tool_use → tool_result → válasz. A ciklus (több kör) a 26-27. lecke.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
ClaudeChat chat = new(new AnthropicClient());
DateTimeTools dateTimeTools = DateTimeTools.CreateDefault();
Tool[] tools = [DateTimeTools.GetCurrentDateTimeSchema];

string[] questions =
[
    // A kurzus esete.
    "Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.",
    // Hibás bemenet: a felhasználó strftime-formátumot kér, az eszköz .NET-formátumot vár.
    "Kérd le az aktuális időt, és pontosan ezt a formátumot add át az eszköznek: %H:%M:%S",
];

foreach (string question in questions)
{
    Console.WriteLine($"> {question}");

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, question);

    Message response = await chat.CreateAsync(messages, tools);
    Console.WriteLine($"1. válasz: StopReason {response.StopReason}");

    // A tool_use blokkot típus szerint keressük: előtte lehet gondolkodás vagy szöveg, vagy semmi.
    List<ToolUseBlock> toolUses = response.Content
        .Select(b => b.TryPickToolUse(out ToolUseBlock? toolUse) ? toolUse : null)
        .OfType<ToolUseBlock>()
        .ToList();

    if (toolUses.Count == 0)
    {
        Console.WriteLine($"Nem kért eszközt: {ResponseText(response)}");
        Console.WriteLine();
        continue;
    }

    // Minden tool_use blokkra pontosan egy tool_result kell, ugyanazzal az azonosítóval.
    List<ContentBlockParam> toolResults = [];
    foreach (ToolUseBlock toolUse in toolUses)
    {
        (string content, bool isError) = RunTool(toolUse);
        toolResults.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = content, IsError = isError });
        Console.WriteLine($"   eszköz: {toolUse.Name}({JsonSerializer.Serialize(toolUse.Input, jsonOptions)}) → {(isError ? "HIBA: " : "")}{content}");
    }

    ClaudeChat.AddUserMessage(messages, toolResults);

    // Az eszközsémát a második hívásban is el kell küldeni, mert az előzmény hivatkozik rá.
    Message final = await chat.CreateAsync(messages, tools);
    Console.WriteLine($"2. válasz: StopReason {final.StopReason}");
    Console.WriteLine(ResponseText(final));

    if (final.StopReason == StopReason.ToolUse)
        Console.WriteLine("(A modell újabb eszközhívást kér; ezt egy ciklus kezelné, ez a 26-27. lecke.)");

    Console.WriteLine();
}

Console.WriteLine($"Tokenek összesen: {chat.InputTokens} input, {chat.OutputTokens} output");

Console.ReadLine();

// Lefuttatja a kért eszközt. A hibát nem dobjuk tovább: is_error = true-val visszaküldjük, hogy a modell javíthasson.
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

static string ResponseText(Message message) =>
    string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim();
