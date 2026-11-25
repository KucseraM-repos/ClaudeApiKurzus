using System.Diagnostics;
using System.Globalization;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 43. lecke: Prompt caching – elméleti lecke; a lecke két állítását mérem meg:
// „a gyorsítótárazott kérés gyorsabb és olcsóbb”, és „az első kérés ír a gyorsítótárba, a továbbiak olvasnak belőle”.
// A lecke példája: ugyanannak a hosszú szövegnek az összefoglalóját finomítjuk egy beszélgetésben.
// A dokumentum az earth.pdf (kb. 11 ezer token). A gyorsítótár-töréspontot (cache_control) a dokumentumblokkra teszem;
// a töréspontok szabályai a 44. lecke témája.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
const string Model = "claude-haiku-5-5";
string pdfBase64 = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "earth.pdf")));

string[] turns =
[
    "Summarize the document in five sentences.",
    "Make it shorter: three sentences.",
    "Rewrite it for a ten-year-old.",
    "Translate that version into Hungarian.",
];

// Haiku 5.5 árak (USD / millió token): input 0,10; 5 perces gyorsítótár-írás 1,25× = 0,125; olvasás 0,1× = 0,01; output 0,50.
const decimal InputPrice = 0.10m, CacheWritePrice = 0.125m, CacheReadPrice = 0.01m, OutputPrice = 0.50m;

List<(string Name, Stats Total)> summary = [];
summary.Add(("1. gyorsítótár nélkül", await RunConversationAsync("1. Gyorsítótár nélkül", cache: false)));
summary.Add(("2. gyorsítótárral (első)", await RunConversationAsync("2. Gyorsítótárral (cache_control a dokumentumon)", cache: true)));
summary.Add(("3. gyorsítótárral (újra)", await RunConversationAsync("3. Gyorsítótárral, ugyanez a beszélgetés újra (5 percen belül)", cache: true)));

Console.WriteLine("Összesítés (4-4 kérés)");
Console.WriteLine($"   {"",-26} {"input",7} {"írás",7} {"olvasás",8} {"output",7} {"első token",11} {"teljes",8} {"költség",10}");
foreach ((string name, Stats s) in summary)
    Console.WriteLine($"   {name,-26} {s.Input,7} {s.CacheWrite,7} {s.CacheRead,8} {s.Output,7} {s.FirstTokenMs / 4,8} ms {s.TotalMs / 4,5} ms {s.Cost * 100,7:0.000} c");
Console.WriteLine("   (az időkből kérésenkénti átlag)");
Console.WriteLine();

// --- Sebesség nagy bemenettel ---
// 11 ezer tokennél a feldolgozási idő eltűnik a hálózati zajban. Itt kb. 89 ezer token (az earth.txt 20-szor, sorszámozott
// fejezetekként), ami még a Haiku 5.5 100 ezres árküszöbe alatt van. A gyorsítótáras és a gyorsítótár nélküli kérések
// váltakoznak, hogy a hálózat ingadozása mindkettőt egyformán érje. A válasz egyetlen szó, így a teljes idő is
// szinte csak a bemenet feldolgozása.
string earthText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "earth.txt"));
string bigText = string.Concat(Enumerable.Range(1, 20).Select(i => $"=== Copy {i} ===\n{earthText}\n"));
Console.WriteLine("Sebesség nagy bemenettel (az earth.txt 20×, egyszavas válasz, váltakozó sorrend)");
Console.WriteLine($"   {"#",-3} {"változat",-16} {"input",7} {"írás",7} {"olvasás",8} {"első token",11} {"teljes",8}");
List<long> plainFirst = [], cachedFirst = [];
for (int round = 1; round <= 4; round++)
{
    foreach (bool cache in new[] { false, true })
    {
        TextBlockParam document = new() { Text = bigText };
        if (cache)
            document = document with { CacheControl = new CacheControlEphemeral() };
        List<MessageParam> messages = [];
        ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = "How many copies of the article are above? Reply with the number only." }]);
        (Stats s, string answer) = await SendStreamingAsync(messages);
        (cache ? cachedFirst : plainFirst).Add(s.FirstTokenMs);
        summary.Add(($"nagy, {(cache ? "gyorsítótárral" : "nélküle")}", s));
        Console.WriteLine($"   {round,-3} {(cache ? "gyorsítótárral" : "nélküle"),-16} {s.Input,7} {s.CacheWrite,7} {s.CacheRead,8} {s.FirstTokenMs,8} ms {s.TotalMs,5} ms  „{answer.Trim()}”");
    }
}
Console.WriteLine($"   Első token, medián: nélküle {Median(plainFirst)} ms, gyorsítótárral (csak az olvasók) {Median(cachedFirst.Skip(1).ToList())} ms");
decimal allCost = summary.Sum(item => item.Total.Cost);
Console.WriteLine();
Console.WriteLine($"A teljes futás költsége: {allCost * 100:0.00} cent");

Console.ReadLine();

static long Median(List<long> values)
{
    List<long> sorted = values.Order().ToList();
    return sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
}

async Task<Stats> RunConversationAsync(string title, bool cache)
{
    Console.WriteLine(title);
    Console.WriteLine($"   {"kör",-4} {"input",7} {"írás",7} {"olvasás",8} {"output",7} {"első token",11} {"teljes",8}");
    List<MessageParam> messages = [];
    Stats total = new();
    string lastAnswer = "";
    for (int i = 0; i < turns.Length; i++)
    {
        if (i == 0)
        {
            DocumentBlockParam document = new() { Source = new Base64PdfSource { Data = pdfBase64 } };
            if (cache)
                document = document with { CacheControl = new CacheControlEphemeral() };
            ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = turns[i] }]);
        }
        else
        {
            ClaudeChat.AddUserMessage(messages, turns[i]);
        }

        (Stats stats, string answer) = await SendStreamingAsync(messages);
        ClaudeChat.AddAssistantMessage(messages, answer);
        lastAnswer = answer;
        total += stats;
        Console.WriteLine($"   {i + 1,-4} {stats.Input,7} {stats.CacheWrite,7} {stats.CacheRead,8} {stats.Output,7} {stats.FirstTokenMs,8} ms {stats.TotalMs,5} ms");
    }
    Console.WriteLine($"   Az utolsó válasz: {lastAnswer.ReplaceLineEndings(" ")}");
    Console.WriteLine();
    return total;
}

// Streaminggel kérdezek, hogy az első token idejét is mérni tudjam: a gyorsítótár a bemenet feldolgozását
// (az első token előtti szakaszt) rövidíti, a válasz generálását nem.
async Task<(Stats Stats, string Answer)> SendStreamingAsync(List<MessageParam> messages)
{
    MessageCreateParams parameters = new()
    {
        Model = Model,
        MaxTokens = 2000,
        Messages = messages,
        // Gondolkodás nélkül, hogy az első token ideje a bemenet feldolgozását mérje, ne a gondolkodás hosszát.
        Thinking = new ThinkingConfigDisabled(),
    };

    Stopwatch stopwatch = Stopwatch.StartNew();
    long firstTokenMs = -1;
    Usage? startUsage = null;
    long outputTokens = 0;
    StringBuilder text = new();
    await foreach (RawMessageStreamEvent streamEvent in client.Messages.CreateStreaming(parameters))
    {
        if (streamEvent.TryPickStart(out RawMessageStartEvent? start))
            startUsage = start.Message.Usage;
        else if (streamEvent.TryPickContentBlockDelta(out RawContentBlockDeltaEvent? delta) && delta.Delta.TryPickText(out TextDelta? textDelta))
        {
            if (firstTokenMs < 0)
                firstTokenMs = stopwatch.ElapsedMilliseconds;
            text.Append(textDelta.Text);
        }
        else if (streamEvent.TryPickDelta(out RawMessageDeltaEvent? messageDelta))
            outputTokens = messageDelta.Usage.OutputTokens;
    }
    long totalMs = stopwatch.ElapsedMilliseconds;

    long input = startUsage?.InputTokens ?? 0;
    long write = startUsage?.CacheCreationInputTokens ?? 0;
    long read = startUsage?.CacheReadInputTokens ?? 0;
    decimal cost = (input * InputPrice + write * CacheWritePrice + read * CacheReadPrice + outputTokens * OutputPrice) / 1_000_000;
    return (new Stats(input, write, read, outputTokens, firstTokenMs, totalMs, cost), text.ToString());
}

readonly record struct Stats(long Input, long CacheWrite, long CacheRead, long Output, long FirstTokenMs, long TotalMs, decimal Cost)
{
    public static Stats operator +(Stats a, Stats b) => new(
        a.Input + b.Input, a.CacheWrite + b.CacheWrite, a.CacheRead + b.CacheRead, a.Output + b.Output,
        a.FirstTokenMs + b.FirstTokenMs, a.TotalMs + b.TotalMs, a.Cost + b.Cost);
}
