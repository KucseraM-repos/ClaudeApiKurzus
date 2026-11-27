using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 65. lecke: Agents and tools – az ágenst az eszközei teszik.
// A 4. fejezet absztrakt eszközei (aktuális idő, dátumszámítás, emlékeztető) vs. egy túlspecializált eszközkészlet,
// amely pont a lecke négy példakérésére készült. Mindkettő ugyanazt a nyolc kérést kapja:
//   1–4. a lecke példái (idő, „11 nap múlva”, edzés-emlékeztető jövő szerdára, 90 napos garancia → vissza kell kérdeznie);
//   5–8. előre nem tervezett kérések (napok karácsonyig, egy dátum napja, ismétlődő emlékeztető, 1000 nappal ezelőtt).
// Az idő rögzített (2026-11-27, péntek 10:00, Budapest), így a válaszokat kód ellenőrzi.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const int Repetitions = 2;
TimeZoneInfo budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
CultureInfo hu = CultureInfo.GetCultureInfo("hu-HU");
DateTime today = new(2026, 11, 27, 10, 0, 0);
FixedTimeProvider clock = new(new DateTimeOffset(today, budapest.GetUtcOffset(today)));
DateTimeTools dateTimeTools = new(clock, budapest, hu);
JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

AnthropicClient client = new();
ClaudeChat abstractChat = new(client), specializedChat = new(client);
const string SystemPrompt = "Személyi asszisztens vagy. Röviden, magyarul válaszolj.";

// --- A két eszközkészlet ---
ToolUnion[] abstractTools = [DateTimeTools.GetCurrentDateTimeSchema, DateTimeTools.AddDurationToDateTimeSchema, ReminderTools.SetReminderSchema];
ToolUnion[] specializedTools =
[
    MakeTool("get_current_time", "Visszaadja a pontos időt (óra:perc) budapesti idő szerint.", [], []),
    MakeTool("get_weekday_in_days", "Megmondja, milyen napra (hétfő … vasárnap) esik a mai naptól számított N-edik nap.",
        new() { ["days"] = new { type = "integer", description = "Hány nap múlva (0 = ma)." } }, ["days"]),
    MakeTool("set_gym_reminder_next_wednesday", "Edzés-emlékeztetőt állít be jövő szerdára a megadott időpontban.",
        new() { ["time"] = new { type = "string", description = "Az időpont HH:mm formátumban, például 18:00." } }, ["time"]),
    MakeTool("get_warranty_expiry", "Kiszámolja, mikor jár le egy garancia a vásárlás dátumából és a garancia hosszából.",
        new()
        {
            ["purchase_date"] = new { type = "string", description = "A vásárlás dátuma yyyy-MM-dd formátumban." },
            ["warranty_days"] = new { type = "integer", description = "A garancia hossza napokban." },
        }, ["purchase_date", "warranty_days"]),
];

// --- A nyolc kérés és a kódos ellenőrzésük ---
DateTime thousandDaysAgo = today.Date.AddDays(-1000);
AgentTask[] tasks =
[
    new("Idő", true, ["Mennyi az idő?"],
        (answers, _, _) => Regex.IsMatch(answers[^1], @"\b10[:.]00\b|\b10 óra")),
    new("11 nap múlva", true, ["Milyen nap lesz 11 nap múlva?"],
        // A kérdés a hét napjára vonatkozik, ezért a „kedd” elég; a dátum (2026-12-08) nem kötelező.
        // (Az első futásban dátumot is elvártam, és ez a specializált ágens helyes „kedd” válaszát hibásnak jelölte.)
        (answers, _, _) => answers[^1].Contains("kedd", StringComparison.OrdinalIgnoreCase)),
    new("Edzés jövő szerdán", true, ["Állíts be emlékeztetőt jövő szerda este 6-ra, hogy menjek edzeni."],
        (_, _, reminders) => reminders.Count == 1 && reminders[0].Time == new DateTime(2026, 12, 2, 18, 0, 0)),
    new("90 napos garancia", true, ["Mikor jár le a 90 napos garanciám?", "Tegnap vettem."],
        // Az első körben ne számoljon és ne találjon ki dátumot (a vásárlás napját nem ismeri), hanem kérdezzen vissza;
        // a második válasz a pontos dátum. (Az első futásban kérdőjelet kerestem, de a visszakérdezés felszólító módban is jöhet:
        // „Írja meg a dátumot…”.)
        (answers, calls, _) => !calls.Any(c => c.Turn == 0 && c.Name is "add_duration_to_datetime" or "get_warranty_expiry")
                               && !Regex.IsMatch(answers[0], @"\b20\d\d\b")
                               && HasDate(answers[^1], new DateTime(2027, 2, 24))),
    new("Karácsonyig", false, ["Hány nap van még karácsonyig?"],
        (answers, _, _) => Regex.IsMatch(answers[^1], @"\b28\b")),
    new("Születésnap napja", false, ["Milyen napra esik jövőre a születésnapom, május 14.?"],
        (answers, _, _) => answers[^1].Contains("péntek", StringComparison.OrdinalIgnoreCase)),
    new("Heti emlékeztető", false, ["Emlékeztess a következő 3 hétben minden hétfőn reggel 8-kor, hogy írjam meg a heti jelentést."],
        (_, _, reminders) => reminders.Select(r => r.Time).Order().SequenceEqual(
            [new DateTime(2026, 11, 30, 8, 0, 0), new DateTime(2026, 12, 7, 8, 0, 0), new DateTime(2026, 12, 14, 8, 0, 0)])),
    new("1000 nappal ezelőtt", false, ["Milyen dátum volt 1000 nappal ezelőtt?"],
        (answers, _, _) => HasDate(answers[^1], thousandDaysAgo)),
];

Console.WriteLine($"65. lecke: agents and tools – {tasks.Length} kérés × 2 eszközkészlet × {Repetitions} ismétlés");
Console.WriteLine($"A rögzített „most”: {today.ToString("yyyy-MM-dd HH:mm, dddd", hu)}. Elvárt: 11 nap múlva 2026-12-08 kedd; jövő szerda 2026-12-02; " +
                  $"garancia 2027-02-24; karácsonyig 28 nap; 2027-05-14 péntek; hétfők 11-30, 12-07, 12-14; 1000 napja {thousandDaysAgo:yyyy-MM-dd}.");

List<AgentRun> runs = [];
foreach (AgentTask task in tasks)
{
    Console.WriteLine();
    Console.WriteLine($"=== {task.Name}: „{string.Join("” → „", task.Turns)}” ===");
    foreach ((string label, ToolUnion[] tools, ClaudeChat chat) in new[] { ("absztrakt", abstractTools, abstractChat), ("specializált", specializedTools, specializedChat) })
    {
        for (int rep = 1; rep <= Repetitions; rep++)
        {
            AgentRun run = await RunAgentAsync(label, tools, chat, task, rep);
            runs.Add(run);
            string chain = run.Calls.Count == 0 ? "nincs eszközhívás" : string.Join(" → ", run.Calls.Select(c => c.IsError ? $"{c.Name}✘" : c.Name));
            Console.WriteLine($"  {label,-12} {rep}. {(run.Success ? "✔" : "✘")}  [{chain}]");
            Console.WriteLine($"  {"",-15} {Shorten(string.Join(" ⏎ ", run.Answers), 150)}");
        }
    }
}

// --- Összesítés ---
Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine($"{"",-14}{"lecke példái",14}{"új kérések",13}{"eszközhívás/futás",19}");
foreach (string label in new[] { "absztrakt", "specializált" })
{
    var mine = runs.Where(r => r.Toolset == label).ToList();
    Console.WriteLine($"{label,-14}{$"{mine.Count(r => r.Task.FromLesson && r.Success)}/{mine.Count(r => r.Task.FromLesson)}",14}" +
                      $"{$"{mine.Count(r => !r.Task.FromLesson && r.Success)}/{mine.Count(r => !r.Task.FromLesson)}",13}" +
                      $"{mine.Average(r => r.Calls.Count),19:0.0}");
}
Console.WriteLine();
PrintCost("Absztrakt eszközök   ", abstractChat);
PrintCost("Specializált eszközök", specializedChat);

string resultsPath = Path.Combine(AppContext.BaseDirectory, "agents-and-tools-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(runs.Select(r => new
{
    r.Toolset, Task = r.Task.Name, r.Repetition, r.Success, r.Answers, r.Calls,
    Reminders = r.Reminders.Select(x => $"{x.Time:yyyy-MM-dd HH:mm} {x.Content}"),
}), new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"A futások JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Az ágens: a 27. leckétől ismert eszközciklus, kérésenként friss emlékeztető-tárral ---
async Task<AgentRun> RunAgentAsync(string label, ToolUnion[] tools, ClaudeChat chat, AgentTask task, int rep)
{
    ReminderTools reminders = new(clock, budapest);
    List<MessageParam> messages = [];
    List<ToolCall> calls = [];
    List<string> answers = [];

    for (int turn = 0; turn < task.Turns.Length; turn++)
    {
        ClaudeChat.AddUserMessage(messages, task.Turns[turn]);
        int currentTurn = turn;
        try
        {
            Message final = await chat.RunConversationAsync(
                messages, tools,
                toolUse => Task.FromResult(label == "absztrakt" ? RunAbstractTool(toolUse, reminders) : RunSpecializedTool(toolUse, reminders)),
                system: SystemPrompt,
                onToolResult: (toolUse, content, isError) =>
                    calls.Add(new ToolCall(currentTurn, toolUse.Name, JsonSerializer.Serialize(toolUse.Input, jsonOptions), content, isError)),
                maxTurns: 12);
            answers.Add(ClaudeChat.TextFromMessage(final));
        }
        catch (InvalidOperationException ex)
        {
            answers.Add($"[a ciklus leállt: {ex.Message}]");
            break;
        }
    }

    bool success = answers.Count == task.Turns.Length && task.Check(answers, calls, reminders.Reminders);
    return new AgentRun(label, task, rep, success, answers, calls, [.. reminders.Reminders]);
}

string RunAbstractTool(ToolUseBlock toolUse, ReminderTools reminders)
{
    IReadOnlyDictionary<string, JsonElement> input = toolUse.Input;
    return toolUse.Name switch
    {
        "get_current_datetime" => dateTimeTools.GetCurrentDateTime(GetString(input, "date_format") ?? DateTimeTools.DefaultDateFormat),
        "add_duration_to_datetime" => dateTimeTools.AddDurationToDateTime(
            RequireString(input, "datetime_str"),
            GetDouble(input, "duration") ?? 0,
            GetString(input, "unit") ?? "days",
            GetString(input, "input_format") ?? DateTimeTools.DefaultInputFormat),
        "set_reminder" => reminders.SetReminder(RequireString(input, "content"), RequireString(input, "timestamp")),
        _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
    };
}

// A túlspecializált eszközök: mindegyik egy-egy lecke-példára készült, és csak arra jó.
string RunSpecializedTool(ToolUseBlock toolUse, ReminderTools reminders)
{
    IReadOnlyDictionary<string, JsonElement> input = toolUse.Input;
    switch (toolUse.Name)
    {
        case "get_current_time":
            return today.ToString("HH:mm", hu);
        case "get_weekday_in_days":
            return today.AddDays(GetDouble(input, "days") ?? throw new ArgumentException("Hiányzik a days.")).ToString("dddd", hu);
        case "set_gym_reminder_next_wednesday":
            TimeSpan time = TimeSpan.ParseExact(RequireString(input, "time"), @"hh\:mm", CultureInfo.InvariantCulture);
            int daysUntilWednesday = ((int)DayOfWeek.Wednesday - (int)today.DayOfWeek + 7) % 7;
            DateTime wednesday = today.Date.AddDays(daysUntilWednesday == 0 ? 7 : daysUntilWednesday) + time;
            return reminders.SetReminder("Edzés", wednesday.ToString("yyyy-MM-ddTHH:mm:ss"));
        case "get_warranty_expiry":
            DateTime purchase = DateTime.ParseExact(RequireString(input, "purchase_date"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            return purchase.AddDays(GetDouble(input, "warranty_days") ?? throw new ArgumentException("Hiányzik a warranty_days.")).ToString("yyyy-MM-dd");
        default:
            throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}");
    }
}

// Egy dátum a válaszban: ISO alakban vagy magyarul („december 8”), mert a modell többféleképpen írja.
bool HasDate(string text, DateTime date) =>
    text.Contains(date.ToString("yyyy-MM-dd")) ||
    text.Contains(date.ToString("yyyy. MM. dd.")) ||
    Regex.IsMatch(text, $@"{date.ToString("MMMM", hu)}\s+{date.Day}\b", RegexOptions.IgnoreCase);

static Tool MakeTool(string name, string description, Dictionary<string, object> properties, string[] required) => new()
{
    Name = name,
    Description = description,
    InputSchema = new()
    {
        Properties = properties.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value)),
        Required = required,
    },
};

static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

static string RequireString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    GetString(input, name) ?? throw new ArgumentException($"Hiányzó vagy nem szöveges kötelező paraméter: {name}.");

static double? GetDouble(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

static string Shorten(string text, int max)
{
    string flat = Regex.Replace(text.Trim(), @"\s+", " ");
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
}

static void PrintCost(string role, ClaudeChat chat)
{
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{role}: {chat.InputTokens,7} input + {chat.OutputTokens,6} output token, {cost * 100:0.00} cent");
}

/// <summary>Rögzített óra: a „most” mindig ugyanaz, így a dátumos válaszok kóddal ellenőrizhetők.</summary>
sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}

/// <summary>Egy kérés (egy vagy több felhasználói körrel) és a kódos ellenőrzése.</summary>
/// <param name="FromLesson">Igaz a lecke saját példáinál, hamis az előre nem tervezett kéréseknél.</param>
sealed record AgentTask(
    string Name, bool FromLesson, string[] Turns,
    Func<IReadOnlyList<string>, IReadOnlyList<ToolCall>, IReadOnlyList<Reminder>, bool> Check);

/// <summary>Egy eszközhívás: melyik felhasználói körben, milyen bemenettel, mi lett az eredménye.</summary>
sealed record ToolCall(int Turn, string Name, string Input, string Result, bool IsError);

/// <summary>Egy ágensfutás eredménye.</summary>
sealed record AgentRun(
    string Toolset, AgentTask Task, int Repetition, bool Success,
    List<string> Answers, List<ToolCall> Calls, List<Reminder> Reminders);
