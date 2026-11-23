using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;

// 29. lecke: Fine grained tool calling – eszközhívás streameléssel, a paraméter-JSON darabjainak időzítése.
// Ugyanazt a save_article hívást kétféleképp kérjük: alapértelmezésben (az API kulcsonként puffereli és validálja
// a JSON-t) és eager_input_streaming = true-val (a darabok azonnal jönnek, validálás nélkül). A darabok érkezési
// idejéből látszik a különbség; a végén a teljes JSON-t szigorúan feldolgozzuk és ellenőrizzük.

Console.OutputEncoding = Encoding.UTF8;

const string Model = "claude-haiku-5-5";
const int RunsPerMode = 2;
// Az ennél közelebb érkező darabokat egy „löketnek” tekintjük.
const double BurstGapMs = 50;

AnthropicClient client = new();

Tool saveArticleSchema = new()
{
    Name = "save_article",
    Description = "Elment egy tudományos cikket: az absztraktot és a metaadatokat (szószám, rövid bírálat).",
    InputSchema = new()
    {
        Properties = new Dictionary<string, JsonElement>
        {
            ["abstract"] = JsonSerializer.SerializeToElement(new { type = "string", description = "A cikk absztraktja." }),
            ["meta"] = JsonSerializer.SerializeToElement(new
            {
                type = "object",
                properties = new
                {
                    word_count = new { type = "integer", description = "Az absztrakt szavainak száma." },
                    review = new { type = "string", description = "2-3 mondatos szakmai bírálat a cikkről." },
                },
                required = new[] { "word_count", "review" },
            }),
        },
        Required = ["abstract", "meta"],
    },
};

const string Prompt =
    "Írj egy kb. 150 szavas absztraktot egy kitalált cikkhez, amely egy kvantum-neurális hálózatot (QuanNet) mutat be, " +
    "és mentsd el a save_article eszközzel. A meta.word_count az absztrakt szavainak száma, a meta.review egy 2-3 mondatos bírálat.";

long totalInput = 0, totalOutput = 0;

for (int run = 1; run <= RunsPerMode; run++)
{
    foreach (bool eager in new[] { false, true })
    {
        Console.WriteLine($"=== {run}. futás, eager_input_streaming = {eager.ToString().ToLowerInvariant()} ===");
        await StreamToolCallAsync(saveArticleSchema with { EagerInputStreaming = eager });
        Console.WriteLine();
    }
}

Console.WriteLine($"Tokenek összesen: {totalInput} input, {totalOutput} output");

Console.ReadLine();

async Task StreamToolCallAsync(Tool tool)
{
    MessageCreateParams parameters = new()
    {
        Model = Model,
        MaxTokens = 16000,
        Messages = [new UserMessageParam { Content = Prompt }],
        Tools = [tool],
    };

    Stopwatch clock = Stopwatch.StartNew();
    double? toolStartMs = null;
    List<(double Ms, string Json)> chunks = [];
    StringBuilder json = new();
    string? stopReason = null;

    // A C# SDK-ban nincs a Python-féle „snapshot”: a partial_json darabokat magunk fűzzük össze.
    await foreach (RawMessageStreamEvent streamEvent in client.Messages.CreateStreaming(parameters))
    {
        if (streamEvent.TryPickStart(out var start))
            totalInput += start.Message.Usage.InputTokens;
        else if (streamEvent.TryPickContentBlockStart(out var blockStart) && blockStart.ContentBlock.TryPickToolUse(out _))
            toolStartMs = clock.Elapsed.TotalMilliseconds;
        else if (streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickInputJson(out var inputJson))
        {
            chunks.Add((clock.Elapsed.TotalMilliseconds, inputJson.PartialJson));
            json.Append(inputJson.PartialJson);
        }
        else if (streamEvent.TryPickDelta(out var messageDelta))
        {
            stopReason = messageDelta.Delta.StopReason?.ToString();
            totalOutput += messageDelta.Usage.OutputTokens;
        }
    }

    double totalMs = clock.Elapsed.TotalMilliseconds;

    if (toolStartMs is null || chunks.Count == 0)
    {
        Console.WriteLine($"Nem jött eszközhívás (StopReason: {stopReason}).");
        return;
    }

    double firstChunkMs = chunks[0].Ms;
    Console.WriteLine($"tool_use blokk kezdete: {toolStartMs:F0} ms, első JSON-darab: {firstChunkMs:F0} ms (várakozás: {firstChunkMs - toolStartMs:F0} ms), utolsó: {chunks[^1].Ms:F0} ms, a stream vége: {totalMs:F0} ms");
    Console.WriteLine($"{chunks.Count} darab, {json.Length} karakter, StopReason: {stopReason}");

    // A közel egyszerre érkező darabokat löketekbe vonjuk össze: így látszik a pufferelés.
    // Az üres kezdő darabot (a tool_use blokk nyitása) kihagyjuk.
    List<(double Start, double End, int Count, string Text)> bursts = [];
    foreach ((double ms, string text) in chunks.Where(c => c.Json.Length > 0))
    {
        if (bursts.Count > 0 && ms - bursts[^1].End < BurstGapMs)
            bursts[^1] = (bursts[^1].Start, ms, bursts[^1].Count + 1, bursts[^1].Text + text);
        else
            bursts.Add((ms, ms, 1, text));
    }

    Console.WriteLine($"{bursts.Count} löket ({BurstGapMs:F0} ms-nál nagyobb szünet választja el őket):");
    foreach (var (startMs, endMs, count, text) in bursts.Take(12))
        Console.WriteLine($"   {startMs,6:F0}–{endMs,6:F0} ms ({endMs - startMs,5:F0} ms)  {count,3} darab  {text.Length,4} kar  {Preview(text)}");
    if (bursts.Count > 12)
        Console.WriteLine($"   … még {bursts.Count - 12} löket");

    // Validálás nélkül (eager) érvénytelen JSON is jöhet: szigorúan dolgozzuk fel, és a sémát is ellenőrizzük.
    try
    {
        using JsonDocument document = JsonDocument.Parse(json.ToString());
        Console.WriteLine($"JSON: érvényes; séma: {ValidateArticle(document.RootElement)}");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"JSON: ÉRVÉNYTELEN ({ex.Message}) – az eszközt nem futtatnánk, a hibát visszaküldenénk a modellnek.");
    }
}

// A save_article bemenetének ellenőrzése kódból, a modell által megadott szószámmal együtt.
static string ValidateArticle(JsonElement root)
{
    if (!root.TryGetProperty("abstract", out JsonElement abstractElement) || abstractElement.ValueKind != JsonValueKind.String)
        return "HIBA: hiányzik vagy nem szöveg az abstract";
    if (!root.TryGetProperty("meta", out JsonElement meta) || meta.ValueKind != JsonValueKind.Object)
        return "HIBA: hiányzik vagy nem objektum a meta";
    if (!meta.TryGetProperty("word_count", out JsonElement wordCount) || !wordCount.TryGetInt32(out int claimed))
        return $"HIBA: a meta.word_count nem egész szám ({(meta.TryGetProperty("word_count", out JsonElement w) ? w.GetRawText() : "hiányzik")})";
    if (!meta.TryGetProperty("review", out JsonElement review) || review.ValueKind != JsonValueKind.String)
        return "HIBA: hiányzik vagy nem szöveg a meta.review";

    int actual = Regex.Matches(abstractElement.GetString()!, @"\S+").Count;
    return $"rendben; word_count: {claimed} (a modell szerint), {actual} (valójában)";
}

static string Preview(string text)
{
    string oneLine = text.ReplaceLineEndings(" ");
    return oneLine.Length <= 60 ? oneLine : oneLine[..30] + " … " + oneLine[^25..];
}
