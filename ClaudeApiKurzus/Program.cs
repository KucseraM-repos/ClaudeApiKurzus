using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 39. lecke: Extended thinking – a gondolkodás („piszkozatpapír”) a válasz előtt.
// A kurzus Haiku 4.5-tel budget_tokens-t használ; a Haiku 5.5 csak adaptív gondolkodást ismer, a mélységet az effort adja.
// A. A kurzus API-ja (budget_tokens) a Haiku 5.5-ön.
// B. Pontosság, tokenek és idő: gondolkodás nélkül, illetve adaptív gondolkodással low/medium/high/max efforton,
//    két kódból ellenőrizhető dátumfeladaton.
// C. A gondolkodás tartalma: alapból üres szöveg + aláírás, Display = Summarized mellett összefoglaló.
// D. Redacted thinking: a dokumentált tesztkarakterlánccal, majd egy követő kérdés ugyanabban a beszélgetésben.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat chat = new(client);

// --- A. A kurzus kódja: thinking = {type: "enabled", budget_tokens: 1024} ---
Console.WriteLine("A. budget_tokens (a kurzus API-ja) a claude-haiku-5-5-ön:");
try
{
    await client.Messages.Create(new MessageCreateParams
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 2024,
        Thinking = new ThinkingConfigEnabled { BudgetTokens = 1024 },
        Messages = [new UserMessageParam { Content = "Szia!" }],
    });
    Console.WriteLine("   elfogadta");
}
catch (AnthropicApiException ex)
{
    Console.WriteLine($"   {ex.GetType().Name}: {FirstLine(ex.Message)}");
}
Console.WriteLine();

// --- B. Pontosság és költség ---
DateOnly start = new(2026, 11, 25);
DateOnly plusDays = start.AddDays(1000);
DateOnly plusWorkdays = AddWorkdays(start, 500);

(string Name, string Prompt, DateOnly Expected)[] tasks =
[
    ("1000 nap", "Melyik dátum lesz 1000 nappal 2026. november 25. után?", plusDays),
    ("500 munkanap", "Melyik dátum a 2026. november 25. utáni 500. munkanap? Munkanap a hétfőtől péntekig tartó napok; ünnepnapokkal nem kell számolni, a kezdőnap nem számít bele.", plusWorkdays),
];
Console.WriteLine($"B. Pontosság (helyes válasz: {plusDays:yyyy-MM-dd} és {plusWorkdays:yyyy-MM-dd}; konfigurációnként 2 futás)");

(string Name, ThinkingConfigParam Thinking, Effort? Effort)[] configs =
[
    ("gondolkodás nélkül", new ThinkingConfigDisabled(), null),
    ("adaptív, low", new ThinkingConfigAdaptive(), Effort.Low),
    ("adaptív, medium", new ThinkingConfigAdaptive(), Effort.Medium),
    ("adaptív, high", new ThinkingConfigAdaptive(), Effort.High),
    ("adaptív, max", new ThinkingConfigAdaptive(), Effort.Max),
];

Console.WriteLine($"   {"Feladat",-13} {"Beállítás",-19} {"helyes",7} {"gondolk.",9} {"output tok.",12} {"idő (mp)",9}");
foreach (var task in tasks)
{
    foreach (var config in configs)
    {
        int correct = 0, thinkingResponses = 0;
        long outputTokens = 0;
        double seconds = 0;
        for (int run = 0; run < 2; run++)
        {
            List<MessageParam> messages = [];
            ClaudeChat.AddUserMessage(messages, task.Prompt + "\nA válasz utolsó sora pontosan ilyen legyen: VÁLASZ: ÉÉÉÉ-HH-NN");
            Stopwatch stopwatch = Stopwatch.StartNew();
            Message response = await chat.CreateAsync(messages, maxTokens: 16000, thinking: config.Thinking, effort: config.Effort);
            seconds += stopwatch.Elapsed.TotalSeconds;

            outputTokens += response.Usage.OutputTokens;
            if (response.Content.Any(b => b.TryPickThinking(out _) || b.TryPickRedactedThinking(out _)))
                thinkingResponses++;
            if (ParseAnswer(ClaudeChat.TextFromMessage(response)) == task.Expected)
                correct++;
        }
        Console.WriteLine($"   {task.Name,-13} {config.Name,-19} {correct + "/2",7} {thinkingResponses + "/2",9} {outputTokens / 2,12} {seconds / 2,9:0.0}");
    }
}
Console.WriteLine();

// --- C. Mit látunk a gondolkodásból? ---
Console.WriteLine("C. A gondolkodási blokk tartalma (500 munkanap, effort high)");
foreach ((string name, ThinkingConfigAdaptive thinking) in new[]
{
    ("alapértelmezett", new ThinkingConfigAdaptive()),
    ("Display = Summarized", new ThinkingConfigAdaptive { Display = Display.Summarized }),
})
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, tasks[1].Prompt);
    Message response = await chat.CreateAsync(messages, thinking: thinking, effort: Effort.High);
    Console.WriteLine($"   {name}: {response.Usage.OutputTokens} output token");
    foreach (ContentBlock block in response.Content)
    {
        if (block.TryPickThinking(out ThinkingBlock? t))
            Console.WriteLine($"     thinking: {t.Thinking.Length} kar szöveg, aláírás {t.Signature.Length} kar" +
                              (t.Thinking.Length > 0 ? $"\n       „{Shorten(t.Thinking.ReplaceLineEndings(" "), 400)}”" : ""));
        else if (block.TryPickText(out TextBlock? text))
            Console.WriteLine($"     text: {text.Text.Length} kar");
    }
}
Console.WriteLine();

// --- D. Redacted thinking ---
const string RedactedTrigger = "ANTHROPIC_MAGIC_STRING_TRIGGER_REDACTED_THINKING_46C9A13E193C177646C7398A98432ECCCE4C1253D5E2D82641AC0E52CC2876CB";
Console.WriteLine("D. Redacted thinking a tesztkarakterlánccal");
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, RedactedTrigger);
    Message response = await chat.CreateAsync(messages, thinking: new ThinkingConfigAdaptive(), effort: Effort.High);
    Console.WriteLine($"   blokkok: {string.Join(", ", response.Content.Select(BlockLabel))}");
    foreach (ContentBlock block in response.Content)
        if (block.TryPickRedactedThinking(out RedactedThinkingBlock? redacted))
            Console.WriteLine($"   redacted_thinking: {redacted.Data.Length} kar titkosított adat");

    // A teljes választ (a redacted blokkal együtt) a CreateAsync már az előzményhez fűzte; jöhet a követő kérdés.
    ClaudeChat.AddUserMessage(messages, "Mennyi 17 · 23? Csak a számot írd.");
    Message followUp = await chat.CreateAsync(messages, thinking: new ThinkingConfigAdaptive(), effort: Effort.Low);
    Console.WriteLine($"   követő kérdés: StopReason {followUp.StopReason}, válasz: „{ClaudeChat.TextFromMessage(followUp)}”");
}
Console.WriteLine();

decimal cost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
Console.WriteLine($"Összesen: {chat.InputTokens} input / {chat.OutputTokens} output token, {cost * 100:0.00} cent");

Console.ReadLine();

static DateOnly AddWorkdays(DateOnly date, int workdays)
{
    while (workdays > 0)
    {
        date = date.AddDays(1);
        if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            workdays--;
    }
    return date;
}

static DateOnly? ParseAnswer(string text)
{
    Match match = Regex.Match(text, @"VÁLASZ:\s*(\d{4}-\d{2}-\d{2})");
    return match.Success && DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", out DateOnly date) ? date : null;
}

static string BlockLabel(ContentBlock block) => block.Json.GetProperty("type").GetString() ?? "?";

static string FirstLine(string text) => text.Split('\n').FirstOrDefault(l => l.Contains("budget") || l.Contains("message")) ?? text.Split('\n')[0];

static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + "…";
