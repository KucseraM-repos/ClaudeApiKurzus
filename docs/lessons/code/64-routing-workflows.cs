using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Workflows;

// 64. lecke: Routing workflows – a lecke videóforgatókönyv-példája C#-ban.
// Témánként:
//   1. router: a téma műfajba sorolása strukturált kimenettel (enum), háromszor a konzisztencia miatt;
//      az első besorolás után a Router a műfaj specializált ágát futtatja (saját prompt műfajonként);
//   2. a lecke sima szöveges besorolása is („Claude azt válaszolja: Educational”): pontosan kategórianevet ad-e vissza;
//   3. összevetés: általános prompt (műfaj nélkül) vs. a specializált ág forgatókönyve, vak páros bírálattal, mindkét sorrendben;
//   4. router 2. változat: a séma előbb rövid indoklást kér, csak utána a kategóriát (háromszor, csak besorolás).
//      Az első futásban az enum-os router gondolkodás nélkül, hívásonként kb. 27 tokennel válaszolt, és többet tévedett,
//      mint a mondatban indokló sima szöveges változat. (Akkor a kategórialista még csak a sémában volt, a promptban nem;
//      most mindhárom változat ugyanazt a promptot kapja, így csak a kimenet formája különbözik.)

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat routerChat = new(client), reasoningRouterChat = new(client), plainRouterChat = new(client),
    specialistChat = new(client), genericChat = new(client), judgeChat = new(client);

// A lecke hat műfaja és a sablonok lényege, magyarul.
Dictionary<string, string> genres = new()
{
    ["szórakoztató"] = "Pörgős, kulturálisan aktuális forgatókönyvet írj, trendi nyelvezettel és erős, látványos képekkel; az izgalmat és a vizuális élményt hangsúlyozd.",
    ["oktató"] = "Világos, lebilincselő forgatókönyvet írj, amely az összetett információt könnyen emészthető tudássá alakítja, hétköznapi példákkal és elgondolkodtató kérdésekkel. A kulcsfogalmakat röviden definiáld.",
    ["vígjáték"] = "Csattanós, váratlan fordulatokra épülő forgatókönyvet írj, okos, hétköznapi megfigyelésekkel és jó időzítéssel; a poénok előtti szüneteket jelöld.",
    ["személyes vlog"] = "Hiteles, bensőséges, beszélgetős hangú forgatókönyvet írj egyes szám első személyben, személyes történetmeséléssel, mintha a néző egy barát lenne.",
    ["értékelés"] = "Határozott, tapasztalatra épülő forgatókönyvet írj, amely konkrétan kiemeli az erősségeket és a gyengeségeket, és egyértelmű ítélettel zárul (kinek ajánlod, kinek nem).",
    ["történetmesélés"] = "Magával ragadó forgatókönyvet írj élénk érzéki részletekkel és érzelmi kapcsolódással, történetívvel: felvezetés, fordulópont, lezárás.",
};
string[] categories = [.. genres.Keys];

// Az elfogadott műfajok az én becslésem; a kétértelmű témáknál kettőt is elfogadok.
Topic[] topics =
[
    new("Python-függvények", ["oktató"]),
    new("Szörfözés Portugáliában", ["szórakoztató"]),
    new("Hogyan működik a hitelkártya kamata?", ["oktató"]),
    new("Az új telefonom három hét használat után", ["értékelés"]),
    new("Egy napom távmunkásként Lisszabonban", ["személyes vlog"]),
    new("Amikor a GPS a tóba vezet", ["vígjáték"]),
    new("Nagyapám menekülése 1956-ban", ["történetmesélés"]),
    new("Melyik a legjobb robotporszívó 100 ezer forint alatt?", ["értékelés"]),
    new("A Balaton legjobb nyári fesztiváljai", ["szórakoztató"]),
    new("Programozók és a hétfő reggel", ["vígjáték"]),
    new("Hogyan lettem 40 évesen fejlesztő", ["személyes vlog", "történetmesélés"]),
    new("A Titanic utolsó órái", ["történetmesélés", "oktató"]),
];

const string ScriptFormat = "Kb. 150 szavas forgatókönyvet írj egy kb. 60 másodperces, rövid közösségimédia-videóhoz, magyarul. Csak a forgatókönyvet add vissza.";

OutputConfig categorySchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["category"] = new { type = "string", @enum = categories },
});
// A mezők sorrendje számít: a modell a JSON-t sorban írja, így előbb indokol, és csak utána választ.
OutputConfig reasonedCategorySchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["reasoning"] = new { type = "string", description = "Egy-két mondat: milyen videót várna a közönség ennél a témánál, és melyik műfaj illik hozzá." },
    ["category"] = new { type = "string", @enum = categories },
});
OutputConfig verdictSchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["reasoning"] = new { type = "string", description = "Legfeljebb két mondat." },
    ["winner"] = new { type = "string", @enum = new[] { "1", "2", "döntetlen" } },
});

// A router: osztályozó + műfajonként egy ág. Az enum miatt ismeretlen kategória nem jöhet, a tartalék ág csak biztosíték.
Router<string, string> router = new(
    classify: ClassifyAsync,
    routes: genres.ToDictionary(g => g.Key, g => (Func<string, Task<string>>)(topic => WriteAsync(specialistChat, $"""
        A videó témája: {topic}
        Műfaj: {g.Key}. {g.Value}
        {ScriptFormat}
        """))),
    fallback: "oktató");

Console.WriteLine($"64. lecke: routing workflow – {topics.Length} téma, {categories.Length} műfaj");

// A témák egymástól függetlenek, ezért a 62. lecke párhuzamos lépésével futnak (egyszerre legfeljebb 4).
ParallelResult<Topic, TopicResult> run = await Parallelization.RunAsync(topics, ProcessTopicAsync, maxConcurrency: 4);
TopicResult[] results = [.. run.Branches.Select(b => b.Result)];

foreach (TopicResult r in results)
{
    string plainOk = categories.Contains(r.PlainAnswer.Trim().ToLowerInvariant()) ? "✔" : "✘";
    Console.WriteLine();
    Console.WriteLine($"{r.Topic.Name} (elvárt: {string.Join(" vagy ", r.Topic.Accepted)})");
    Console.WriteLine($"  router (enum):            {string.Join("/", r.Routes)} {Mark(r.Topic, r.Routes[0])}");
    Console.WriteLine($"  router (indoklás + enum): {string.Join("/", r.ReasonedRoutes)} {Mark(r.Topic, r.ReasonedRoutes[0])}");
    Console.WriteLine($"  sima szöveges besorolás:  „{Shorten(r.PlainAnswer, 60)}” pontos név: {plainOk}, kinyerve: {r.PlainExtracted ?? "–"} {Mark(r.Topic, r.PlainExtracted)}");
    Console.WriteLine($"  bíráló: {r.Verdict} (specializált={WordCount(r.Specialized)} szó, általános={WordCount(r.Generic)} szó)");
    Console.WriteLine($"    {Shorten(r.FirstReasoning, 160)}");
}

// --- Összesítés ---
int accurate = results.Count(r => r.Topic.Accepted.Contains(r.Routes[0]));
int consistent = results.Count(r => r.Routes.Distinct().Count() == 1);
int plainExact = results.Count(r => categories.Contains(r.PlainAnswer.Trim().ToLowerInvariant()));
int plainExtracted = results.Count(r => r.PlainExtracted is { } c && r.Topic.Accepted.Contains(c));
int reasonedAccurate = results.Count(r => r.Topic.Accepted.Contains(r.ReasonedRoutes[0]));
int reasonedConsistent = results.Count(r => r.ReasonedRoutes.Distinct().Count() == 1);
// Mind a 3 besorolás közül hány volt elfogadható (36-ból), hogy az egyes futások szerencséje kevésbé torzítson.
int allRoutesOk = results.Sum(r => r.Routes.Count(c => r.Topic.Accepted.Contains(c)));
int allReasonedOk = results.Sum(r => r.ReasonedRoutes.Count(c => r.Topic.Accepted.Contains(c)));
int specialistWins = results.Count(r => r.Verdict == "specializált nyert");
int genericWins = results.Count(r => r.Verdict == "általános nyert");
int firstPicked = results.Sum(r => r.Picks.Count(p => p == "1"));
int secondPicked = results.Sum(r => r.Picks.Count(p => p == "2"));

Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine($"Router (enum):            pontos {accurate}/{results.Length}, konzisztens (3× ugyanaz) {consistent}/{results.Length}, mind a 3 besorolás: {allRoutesOk}/{results.Length * 3}");
Console.WriteLine($"Router (indoklás + enum): pontos {reasonedAccurate}/{results.Length}, konzisztens (3× ugyanaz) {reasonedConsistent}/{results.Length}, mind a 3 besorolás: {allReasonedOk}/{results.Length * 3}");
Console.WriteLine($"Sima szöveges besorolás:  pontosan egy kategórianév {plainExact}/{results.Length}, a szövegből kinyerve pontos {plainExtracted}/{results.Length}");
Console.WriteLine($"Páros bírálat:            specializált nyert {specialistWins}, általános nyert {genericWins}, " +
                  $"döntetlen vagy sorrendfüggő {results.Length - specialistWins - genericWins}");
Console.WriteLine($"A bíráló {results.Length * 2} döntéséből {firstPicked}× az első, {secondPicked}× a második változatot választotta.");
Console.WriteLine($"Átlagos hossz: specializált {results.Average(r => WordCount(r.Specialized)):0} szó, általános {results.Average(r => WordCount(r.Generic)):0} szó");
Console.WriteLine();
decimal routerCost = PrintCost("Router (3× / téma)   ", routerChat);
PrintCost("Indokló router (3×)  ", reasoningRouterChat);
PrintCost("Sima szöveges router ", plainRouterChat);
decimal specialistCost = PrintCost("Specializált ág      ", specialistChat);
PrintCost("Általános prompt     ", genericChat);
PrintCost("Bíráló (2× / téma)   ", judgeChat);
Console.WriteLine($"Egy besorolás a specializált írás költségének kb. {routerCost / 3 / specialistCost * 100:0}%-a.");
Console.WriteLine($"Idő: {run.WallClock.TotalSeconds:0} s (egymás után {run.SequentialTime.TotalSeconds:0} s lett volna)");

string resultsPath = Path.Combine(AppContext.BaseDirectory, "routing-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(results, new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
}));
Console.WriteLine($"A forgatókönyvek és döntések JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Egy téma teljes feldolgozása ---
async Task<TopicResult> ProcessTopicAsync(Topic topic)
{
    // 1. A router: besorolás + a specializált ág. Utána még két besorolás, csak a konzisztencia méréséhez.
    RoutedResult<string> routed = await router.RouteAsync(topic.Name);
    string[] extra = await Task.WhenAll(ClassifyAsync(topic.Name), ClassifyAsync(topic.Name));

    // 2. A lecke sima szöveges besorolása, strukturált kimenet nélkül (ugyanaz a prompt, mint az enum-os változatoké).
    List<MessageParam> plain = [];
    ClaudeChat.AddUserMessage(plain, ClassifyPrompt(topic.Name));
    string plainAnswer = (await plainRouterChat.SendAsync(plain, maxTokens: 4000)).Text;

    // 2b. A router 2. változata: előbb indoklás, aztán kategória.
    string[] reasoned = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => ClassifyWithAsync(topic.Name, withReasoning: true)));

    // 3. Az általános prompt, műfaj nélkül.
    string generic = await WriteAsync(genericChat, $"""
        A videó témája: {topic.Name}
        {ScriptFormat}
        """);

    // 4. Vak páros bírálat mindkét sorrendben; csak az egybehangzó döntés számít győzelemnek.
    PairVerdict first = await JudgeAsync(topic.Name, generic, routed.Output);   // 1 = általános, 2 = specializált
    PairVerdict second = await JudgeAsync(topic.Name, routed.Output, generic);  // 1 = specializált, 2 = általános
    string verdict = (first.Winner, second.Winner) switch
    {
        ("2", "1") => "specializált nyert",
        ("1", "2") => "általános nyert",
        ("döntetlen", "döntetlen") => "döntetlen",
        _ => $"sorrendfüggő ({first.Winner}/{second.Winner})",
    };

    return new TopicResult(topic, [routed.Category, .. extra], reasoned, plainAnswer, ExtractCategory(plainAnswer),
        routed.Output, generic, verdict, [first.Winner, second.Winner], first.Reasoning);
}

// A lecke besoroló promptja; mindhárom változat ezt kapja, csak a kimenet formája más.
string ClassifyPrompt(string topic) => $"""
    Sorold be egy videó témáját a felsorolt kategóriák egyikébe:
    <topic>{topic}</topic>

    <categories>
    {string.Join("\n", categories.Select(c => "- " + c))}
    </categories>
    """;

// A helyi függvények nem terhelhetők túl, ezért külön neve van a két változatnak.
Task<string> ClassifyAsync(string topic) => ClassifyWithAsync(topic, withReasoning: false);

async Task<string> ClassifyWithAsync(string topic, bool withReasoning)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, ClassifyPrompt(topic));
    ClaudeChat chat = withReasoning ? reasoningRouterChat : routerChat;
    string text = (await chat.SendAsync(messages, outputConfig: withReasoning ? reasonedCategorySchema : categorySchema, maxTokens: 4000)).Text;
    using JsonDocument json = JsonDocument.Parse(text);
    return json.RootElement.GetProperty("category").GetString()!;
}

// Kategória a szabad szövegből: előbb a **kiemelt** részben keres, aztán a szövegben elsőként előforduló kategórianevet adja.
string? ExtractCategory(string answer)
{
    foreach (Match bold in Regex.Matches(answer, @"\*\*(.+?)\*\*"))
        if (categories.FirstOrDefault(c => bold.Groups[1].Value.Contains(c, StringComparison.OrdinalIgnoreCase)) is { } c)
            return c;
    return categories
        .Select(c => (Category: c, Index: answer.IndexOf(c, StringComparison.OrdinalIgnoreCase)))
        .Where(x => x.Index >= 0)
        .OrderBy(x => x.Index)
        .Select(x => x.Category)
        .FirstOrDefault();
}

static string Mark(Topic topic, string? category) => category is not null && topic.Accepted.Contains(category) ? "✔" : "✘";

async Task<string> WriteAsync(ClaudeChat chat, string prompt)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);
    return (await chat.SendAsync(messages, maxTokens: 16000)).Text.Trim();
}

async Task<PairVerdict> JudgeAsync(string topic, string script1, string script2)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, $"""
        Két forgatókönyv-változat készült egy kb. 60 másodperces közösségimédia-videóhoz erről a témáról: {topic}

        <forgatokonyv_1>
        {script1}
        </forgatokonyv_1>

        <forgatokonyv_2>
        {script2}
        </forgatokonyv_2>

        Melyik működne jobban ennél a témánál? Szempontok: mennyire illik a hangnem és a műfaj a témához és a valószínű
        közönséghez, mennyire köti le a nézőt az első másodpercektől, és mennyire használható forgatókönyvként.
        A hosszúság nem szempont. Döntetlent csak akkor adj, ha tényleg nem tudsz választani.
        """);
    return await judgeChat.SendJsonAsync<PairVerdict>(messages, verdictSchema, maxTokens: 16000);
}

static int WordCount(string text) => Regex.Matches(text, @"\S+").Count;

static string Shorten(string text, int max)
{
    string flat = Regex.Replace(text.Trim(), @"\s+", " ");
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
}

static decimal PrintCost(string role, ClaudeChat chat)
{
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{role}: {chat.InputTokens,6} input + {chat.OutputTokens,6} output token, {cost * 100:0.00} cent");
    return cost;
}

/// <summary>Egy videótéma és az általam elfogadott műfaj(ok).</summary>
sealed record Topic(string Name, string[] Accepted);

/// <summary>A páros bíráló strukturált válasza.</summary>
sealed record PairVerdict(
    [property: JsonPropertyName("reasoning")] string Reasoning,
    [property: JsonPropertyName("winner")] string Winner);

/// <summary>Egy téma eredményei.</summary>
/// <param name="Routes">A három enum-os besorolás; az első alapján futott a specializált ág.</param>
/// <param name="ReasonedRoutes">A három „indoklás + enum” besorolás (csak mérés, nem futtat ágat).</param>
/// <param name="PlainAnswer">A sima szöveges besorolás nyers válasza.</param>
/// <param name="PlainExtracted">A szöveges válaszból kinyert kategória, ha volt benne.</param>
/// <param name="Picks">A bíráló két döntése (1. sorrend: általános–specializált, 2. sorrend: fordítva).</param>
sealed record TopicResult(
    Topic Topic, string[] Routes, string[] ReasonedRoutes, string PlainAnswer, string? PlainExtracted,
    string Specialized, string Generic, string Verdict, string[] Picks, string FirstReasoning);
