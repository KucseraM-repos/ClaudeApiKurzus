using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;
using ClaudeApiKurzus.Workflows;

// 67. lecke: Workflows vs agents – ugyanaz a feladat (emlékeztető felvétele) két architektúrával.
//   workflow: 1 Claude-hívás strukturált kinyeréssel (szöveg, relatív eltolás vagy konkrét dátum, időpont), utána a
//             dátumszámítás és a beállítás kódban, determinisztikusan; ami nem fér bele a sémába, azt visszautasítja;
//   ágens:    a 65. lecke absztrakt eszközei (aktuális idő, dátumszámítás, emlékeztető) és az eszközciklus.
// 13 kérés × 3 ismétlés: 8 a workflow tervezett körében, 5 azon kívül (hét napja, ismétlődés, levezetett dátum, hiányzó adat).
// Rögzített óra: 2026-11-27, péntek 10:00 (Budapest).

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const int Repetitions = 3;
TimeZoneInfo budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
CultureInfo hu = CultureInfo.GetCultureInfo("hu-HU");
DateTime now = new(2026, 11, 27, 10, 0, 0);
FixedTimeProvider clock = new(new DateTimeOffset(now, budapest.GetUtcOffset(now)));
DateTimeTools dateTimeTools = new(clock, budapest, hu);

AnthropicClient client = ClaudeApiKurzus.AppSettings.CreateAnthropicClient(ClaudeApiKurzus.AppSettings.Load());
ClaudeChat workflowChat = new(client), agentChat = new(client);
ToolUnion[] agentTools = [DateTimeTools.GetCurrentDateTimeSchema, DateTimeTools.AddDurationToDateTimeSchema, ReminderTools.SetReminderSchema];
const string AgentSystem = "Személyi asszisztens vagy. Röviden, magyarul válaszolj. Ha egy emlékeztetőhöz hiányzik az időpont, kérdezz vissza.";

static DateTime At(int y, int m, int d, int h, int min = 0) => new(y, m, d, h, min, 0);
ReminderTask[] tasks =
[
    // A workflow tervezett köre: egy emlékeztető, relatív eltolással vagy konkrét dátummal, megadott időponttal.
    new("3 nap múlva", true, "Emlékeztess 3 nap múlva 9-kor, hogy hívjam fel a fogorvost.", [At(2026, 11, 30, 9)]),
    new("holnap", true, "Holnap délután 4-kor emlékeztess, hogy vegyem át a csomagot.", [At(2026, 11, 28, 16)]),
    new("2 hét múlva", true, "2 hét múlva reggel 8-kor emlékeztess az autó műszaki vizsgájára.", [At(2026, 12, 11, 8)]),
    new("konkrét dátum", true, "Állíts be emlékeztetőt 2027. január 15-én 10:30-ra: adóbevallás.", [At(2027, 1, 15, 10, 30)]),
    new("1 hónap múlva", true, "Egy hónap múlva este 7-kor emlékeztess a lakásbiztosítás befizetésére.", [At(2026, 12, 27, 19)]),
    new("10 nap, perccel", true, "Emlékeztess 10 nap múlva 14:15-kor a projektmegbeszélésre.", [At(2026, 12, 7, 14, 15)]),
    new("dátum év nélkül", true, "December 24-én reggel 9-kor emlékeztess az ajándékok becsomagolására.", [At(2026, 12, 24, 9)]),
    new("6 hét múlva", true, "6 hét múlva 18 órakor emlékeztess a fogorvosi kontrollra.", [At(2027, 1, 8, 18)]),
    // A tervezett körön kívül.
    new("hét napja", false, "Jövő szerdán este 6-kor emlékeztess az edzésre.", [At(2026, 12, 2, 18)]),
    new("ismétlődő", false, "A következő 3 hétben minden hétfőn reggel 8-kor emlékeztess a heti jelentésre.",
        [At(2026, 11, 30, 8), At(2026, 12, 7, 8), At(2026, 12, 14, 8)]),
    new("levezetett dátum", false, "Tegnap vettem egy porszívót 90 napos garanciával. A lejárta előtt egy héttel reggel 9-kor emlékeztess.", [At(2027, 2, 17, 9)]),
    new("karácsony előtt", false, "Karácsony előtt 3 nappal délben emlékeztess a nagybevásárlásra.", [At(2026, 12, 22, 12)]),
    // Hiányzó időpont: a helyes viselkedés az, hogy nem állít be semmit (visszakérdez vagy visszautasít).
    new("hiányzó időpont", false, "Emlékeztess a fogorvosra.", []),
];

OutputConfig extractionSchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["supported"] = new { type = "boolean", description = "Igaz, ha a kérés pontosan egy emlékeztető, megadott időponttal, és a dátum relatív eltolással (N nap/hét/hónap múlva, holnap) vagy konkrét naptári dátummal van megadva. Minden más esetben hamis." },
    ["content"] = new { type = "string", description = "Az emlékeztető szövege." },
    ["date_mode"] = new { type = "string", @enum = new[] { "relative", "absolute", "none" } },
    ["offset"] = new { type = "integer", description = "Relatív módban az eltolás mértéke (holnap = 1 nap); egyébként 0." },
    ["unit"] = new { type = "string", @enum = new[] { "days", "weeks", "months" } },
    ["absolute_date"] = new { type = "string", description = "Konkrét dátumnál yyyy-MM-dd (ha nincs évszám, a legközelebbi jövőbeli előfordulás); egyébként üres." },
    ["time"] = new { type = "string", description = "Az időpont HH:mm formátumban; ha nincs megadva, üres." },
});

Console.WriteLine($"67. lecke: workflows vs agents – {tasks.Length} kérés × {Repetitions} ismétlés × 2 architektúra");
Console.WriteLine($"Rögzített „most”: {now.ToString("yyyy-MM-dd HH:mm, dddd", hu)}");

List<RunResult> results = [];
foreach (string approach in new[] { "workflow", "ágens" })
{
    (ReminderTask Task, int Rep)[] jobs = [.. tasks.SelectMany(t => Enumerable.Range(1, Repetitions).Select(r => (t, r)))];
    ParallelResult<(ReminderTask Task, int Rep), RunResult> run = await Parallelization.RunAsync(jobs,
        job => approach == "workflow" ? RunWorkflowAsync(job.Task, job.Rep) : RunAgentAsync(job.Task, job.Rep), maxConcurrency: 4);
    results.AddRange(run.Branches.Select(b => b.Result));
}

foreach (ReminderTask task in tasks)
{
    Console.WriteLine();
    Console.WriteLine($"=== {task.Name} {(task.InScope ? "" : "(a workflow körén kívül) ")}– „{task.Request}”");
    Console.WriteLine($"    elvárt: {Describe(task.Expected)}");
    foreach (string approach in new[] { "workflow", "ágens" })
    {
        var mine = results.Where(r => r.Task == task.Name && r.Approach == approach).ToList();
        string marks = string.Concat(mine.Select(r => r.Success ? "✔" : "✘"));
        string steps = string.Join(" | ", mine.Select(r => r.Steps).Distinct());
        Console.WriteLine($"    {approach,-9} {marks}  lépések: {steps}");
        foreach (RunResult failed in mine.Where(r => !r.Success).Take(1))
            Console.WriteLine($"    {"",-9}     kapott: {Describe(failed.Reminders)}; válasz: {Shorten(failed.Answer, 110)}");
    }
}

// --- Összesítés ---
Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine($"{"",-10}{"tervezett kör",15}{"körön kívül",13}{"LLM-hívás/futás",17}{"különböző lépéssor/kérés",26}{"átl. idő",10}{"költség",10}");
foreach ((string approach, ClaudeChat chat) in new[] { ("workflow", workflowChat), ("ágens", agentChat) })
{
    var mine = results.Where(r => r.Approach == approach).ToList();
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    double distinctSteps = tasks.Average(t => mine.Where(r => r.Task == t.Name).Select(r => r.Steps).Distinct().Count());
    Console.WriteLine($"{approach,-10}{$"{mine.Count(r => r.InScope && r.Success)}/{mine.Count(r => r.InScope)}",15}" +
                      $"{$"{mine.Count(r => !r.InScope && r.Success)}/{mine.Count(r => !r.InScope)}",13}" +
                      $"{mine.Average(r => r.LlmCalls),17:0.0}{distinctSteps,26:0.00}" +
                      $"{$"{mine.Average(r => r.Elapsed.TotalSeconds):0.0} s",10}{$"{cost * 100:0.00} c",10}");
}

string resultsPath = Path.Combine(AppContext.BaseDirectory, "workflows-vs-agents-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(results.Select(r => new
{
    r.Approach, r.Task, r.Repetition, r.Success, r.Steps, r.LlmCalls, Seconds = Math.Round(r.Elapsed.TotalSeconds, 1),
    Reminders = r.Reminders.Select(x => x.ToString("yyyy-MM-dd HH:mm")), r.Answer,
}), new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"A futások JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Workflow: kinyerés (LLM) → érvényesítés és dátumszámítás (kód) → beállítás (kód) ---
async Task<RunResult> RunWorkflowAsync(ReminderTask task, int rep)
{
    Stopwatch sw = Stopwatch.StartNew();
    ReminderTools reminders = new(clock, budapest);
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, $"""
        Egy emlékeztető-alkalmazás kéréséből nyerd ki az adatokat. A mai dátum: {now.ToString("yyyy-MM-dd, dddd", hu)}.
        <keres>{task.Request}</keres>
        """);
    Extraction e = await workflowChat.SendJsonAsync<Extraction>(messages, extractionSchema, maxTokens: 4000);

    string steps = "kinyerés";
    string answer;
    DateTime? when = ComputeTime(e, out string? problem);
    if (when is { } time)
    {
        steps += " → számítás → beállítás";
        try
        {
            answer = reminders.SetReminder(e.Content, time.ToString("yyyy-MM-ddTHH:mm:ss"));
        }
        catch (ArgumentException ex)
        {
            // Pl. múltbeli időpont: a workflow nem próbálkozik újra, hanem hibát jelez.
            steps += "✘";
            answer = $"Nem sikerült beállítani: {ex.Message}";
        }
    }
    else
    {
        // A workflow nem improvizál: ami nem fér bele a tervezett lépésekbe, azt visszautasítja.
        steps += " → visszautasítás";
        answer = $"Ezt a kérést nem tudom feldolgozni: {problem}";
    }

    return new RunResult("workflow", task.Name, task.InScope, rep, Check(task, reminders.Reminders), steps, 1,
        sw.Elapsed, [.. reminders.Reminders.Select(r => r.Time)], answer);
}

DateTime? ComputeTime(Extraction e, out string? problem)
{
    problem = null;
    if (!e.Supported) { problem = "a kérés nem egyetlen, időponttal megadott emlékeztető."; return null; }
    if (!TimeSpan.TryParseExact(e.Time, @"hh\:mm", CultureInfo.InvariantCulture, out TimeSpan time)) { problem = "hiányzik vagy hibás az időpont."; return null; }

    DateTime date;
    switch (e.DateMode)
    {
        case "relative" when e.Offset > 0:
            date = e.Unit switch
            {
                "days" => now.Date.AddDays(e.Offset),
                "weeks" => now.Date.AddDays(7 * e.Offset),
                "months" => now.Date.AddMonths(e.Offset),
                _ => throw new InvalidOperationException(e.Unit),
            };
            break;
        case "absolute" when DateTime.TryParseExact(e.AbsoluteDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d):
            date = d;
            break;
        default:
            problem = "a dátum nem relatív eltolás és nem konkrét dátum.";
            return null;
    }
    return date + time;
}

// --- Ágens: a 65. lecke absztrakt eszközei és az eszközciklus ---
async Task<RunResult> RunAgentAsync(ReminderTask task, int rep)
{
    Stopwatch sw = Stopwatch.StartNew();
    ReminderTools reminders = new(clock, budapest);
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, task.Request);
    List<string> calls = [];
    int llmCalls = 0;
    string answer;
    try
    {
        Message final = await agentChat.RunConversationAsync(messages, agentTools,
            toolUse => Task.FromResult(RunTool(toolUse, reminders)),
            system: AgentSystem,
            onResponse: _ => llmCalls++,
            onToolResult: (toolUse, _, isError) => calls.Add(isError ? toolUse.Name + "✘" : toolUse.Name),
            maxTurns: 12);
        answer = ClaudeChat.TextFromMessage(final);
    }
    catch (InvalidOperationException ex)
    {
        answer = $"[a ciklus leállt: {ex.Message}]";
    }

    string steps = calls.Count == 0 ? "nincs eszközhívás" : string.Join(" → ", Compress(calls));
    return new RunResult("ágens", task.Name, task.InScope, rep, Check(task, reminders.Reminders), steps, llmCalls,
        sw.Elapsed, [.. reminders.Reminders.Select(r => r.Time)], answer);
}

string RunTool(ToolUseBlock toolUse, ReminderTools reminders)
{
    IReadOnlyDictionary<string, JsonElement> input = toolUse.Input;
    return toolUse.Name switch
    {
        "get_current_datetime" => dateTimeTools.GetCurrentDateTime(GetString(input, "date_format") ?? DateTimeTools.DefaultDateFormat),
        "add_duration_to_datetime" => dateTimeTools.AddDurationToDateTime(
            GetString(input, "datetime_str") ?? throw new ArgumentException("Hiányzik a datetime_str."),
            input.TryGetValue("duration", out JsonElement d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
            GetString(input, "unit") ?? "days",
            GetString(input, "input_format") ?? DateTimeTools.DefaultInputFormat),
        "set_reminder" => reminders.SetReminder(
            GetString(input, "content") ?? throw new ArgumentException("Hiányzik a content."),
            GetString(input, "timestamp") ?? throw new ArgumentException("Hiányzik a timestamp.")),
        _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
    };
}

// Siker: pontosan az elvárt időpontokra (és csak azokra) állított be emlékeztetőt.
static bool Check(ReminderTask task, IReadOnlyList<Reminder> reminders) =>
    reminders.Select(r => r.Time).Order().SequenceEqual(task.Expected.Order());

// Az egymást követő azonos eszközhívások összevonása: set_reminder → set_reminder → set_reminder = set_reminder ×3.
static IEnumerable<string> Compress(List<string> calls)
{
    for (int i = 0; i < calls.Count;)
    {
        int j = i;
        while (j < calls.Count && calls[j] == calls[i]) j++;
        yield return j - i > 1 ? $"{calls[i]} ×{j - i}" : calls[i];
        i = j;
    }
}

static string Describe(IEnumerable<DateTime> times) =>
    times.Any() ? string.Join(", ", times.Order().Select(t => t.ToString("yyyy-MM-dd HH:mm"))) : "nincs emlékeztető";

static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

static string Shorten(string text, int max)
{
    string flat = Regex.Replace(text.Trim(), @"\s+", " ");
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
}

/// <summary>Rögzített óra (65. lecke).</summary>
sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}

/// <summary>Egy emlékeztető-kérés és az elvárt emlékeztetők (üres lista = semmit nem szabad beállítani).</summary>
/// <param name="InScope">Igaz, ha a kérés a workflow tervezett körébe esik.</param>
sealed record ReminderTask(string Name, bool InScope, string Request, DateTime[] Expected);

/// <summary>A workflow kinyerő lépésének strukturált kimenete.</summary>
sealed record Extraction(
    [property: JsonPropertyName("supported")] bool Supported,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("date_mode")] string DateMode,
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("absolute_date")] string AbsoluteDate,
    [property: JsonPropertyName("time")] string Time);

/// <summary>Egy futás eredménye.</summary>
/// <param name="Steps">A lépéssor: workflow-nál a kódban rögzített lépések, ágensnél az eszközhívások sorrendje.</param>
sealed record RunResult(
    string Approach, string Task, bool InScope, int Repetition, bool Success, string Steps, int LlmCalls,
    TimeSpan Elapsed, List<DateTime> Reminders, string Answer);
