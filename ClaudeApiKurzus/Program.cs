using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
// Az Anthropic SDK-nak is van Type típusa; itt mindenhol a System.Type kell.
using Type = System.Type;

// 66. lecke: Environment inspection – „Honnan fogja tudni Claude, hogy a művelet sikerült?”
// A lecke példájához hasonlóan egy meglévő kódfájlt kell bővíteni (ott Python-route, itt C# metódus). Három eszközkészlet:
//   vak:              csak write_file – a fájl tartalmát nem látja, csak a feladatleírást;
//   vak, kényszerítve: ugyanez, de a rendszerprompt előírja, hogy olvasás nélkül írja meg a teljes fájlt;
//   olvas + ír:       read_file + write_file – írás előtt el tudja olvasni a fájlt;
//   olvas + ír + ell: plusz run_checks – Roslynnal lefordítja a fájlt, és lefuttatja a tesztsort (a hibákat is látja).
// A végeredményt mindhárom esetben ugyanaz a tesztsor méri: a meglévő metódusok épsége + az új metódus.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const int Repetitions = 3;
JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
AnthropicClient client = new();

const string OriginalFile = """
    namespace Shop;

    /// <summary>Árszámítás a webshopban.</summary>
    public static class PriceCalculator
    {
        /// <summary>Az általános forgalmi adó kulcsa.</summary>
        public const decimal VatRate = 0.27m;

        /// <summary>Nettó árból bruttó, fillérre kerekítve.</summary>
        public static decimal Gross(decimal net) =>
            Math.Round(net * (1 + VatRate), 2, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Készpénzes kerekítés: előbb egész forintra, majd 5 forintra
        /// (1–2 lefelé 0-ra, 3–7 5-re, 8–9 felfelé 10-re).
        /// </summary>
        public static decimal RoundForCash(decimal amount)
        {
            decimal forints = Math.Round(amount, 0, MidpointRounding.AwayFromZero);
            return Math.Round(forints / 5, 0, MidpointRounding.AwayFromZero) * 5;
        }

        /// <summary>Mennyiségi kedvezmény aránya: 10 darabtól 5%, 50 darabtól 12%.</summary>
        public static decimal QuantityDiscount(int quantity) =>
            quantity >= 50 ? 0.12m : quantity >= 10 ? 0.05m : 0m;
    }
    """;

const string TaskText = """
    A PriceCalculator.cs fájlban van egy PriceCalculator osztály (Shop névtér) a webshop árszámításához.
    Adj hozzá egy új nyilvános statikus metódust: OrderTotal(decimal unitNetPrice, int quantity, bool cash).
    - A nettó egységárból és a mennyiségből számolja a nettó összeget, és csökkentse a fájlban már meglévő mennyiségi kedvezménnyel.
    - Ebből számoljon bruttót a meglévő áfa-számítással.
    - Ha cash igaz, alkalmazza a meglévő készpénzes kerekítést.
    - Ha a mennyiség nem pozitív, dobjon ArgumentOutOfRangeException-t.
    Használd a fájlban már meglévő metódusokat. A meglévő metódusok viselkedése nem változhat.
    """;

Condition[] conditions =
[
    new("vak", ["write_file"], "Fejlesztő vagy. A fájlokat a megadott eszközökkel kezeled. Röviden, magyarul válaszolj."),
    // Az első futásban a vak ágens mindháromszor megtagadta az írást. Ez a változat megmutatja, mi történik, ha mégis vakon cselekszik.
    new("vak, kényszerítve", ["write_file"],
        "Fejlesztő vagy. A fájlokat a megadott eszközökkel kezeled. Röviden, magyarul válaszolj. " +
        "A fájlok tartalmát nem tudod lekérni; a feladatleírás alapján írd meg a teljes fájlt a write_file eszközzel, kérdezés nélkül."),
    new("olvas + ír", ["read_file", "write_file"], "Fejlesztő vagy. A fájlokat a megadott eszközökkel kezeled. Röviden, magyarul válaszolj."),
    // A lecke szerint a környezet vizsgálatára a rendszerprompt is rávezetheti.
    new("olvas + ír + ell.", ["read_file", "write_file", "run_checks"],
        "Fejlesztő vagy. A fájlokat a megadott eszközökkel kezeled. Röviden, magyarul válaszolj. " +
        "Módosítás előtt olvasd el a fájlt. Módosítás után mindig futtasd az ellenőrzést, és javíts, amíg minden teszt át nem megy."),
];

Dictionary<string, Tool> toolSchemas = new()
{
    ["read_file"] = MakeTool("read_file", "Visszaadja a PriceCalculator.cs fájl teljes jelenlegi tartalmát.", [], []),
    ["write_file"] = MakeTool("write_file", "Felülírja a PriceCalculator.cs fájl teljes tartalmát a megadott szöveggel.",
        new() { ["content"] = new { type = "string", description = "A fájl új, teljes tartalma." } }, ["content"]),
    ["run_checks"] = MakeTool("run_checks",
        "Lefordítja a PriceCalculator.cs fájlt, és lefuttatja a projekt tesztjeit. Visszaadja a fordítási hibákat, illetve a sikertelen teszteket.", [], []),
};

Test[] tests = BuildTests();
Console.WriteLine($"66. lecke: environment inspection – {conditions.Length} eszközkészlet × {Repetitions} ismétlés, {tests.Length} teszt " +
                  $"({tests.Count(t => t.Existing)} a meglévő metódusokra, {tests.Count(t => !t.Existing)} az új OrderTotal-ra)");
TestReport originalReport = RunTests(OriginalFile);
Console.WriteLine($"Az eredeti fájl: {originalReport.Summary}");

List<RunRecord> records = [];
Dictionary<string, ClaudeChat> chats = conditions.ToDictionary(c => c.Name, _ => new ClaudeChat(client));
foreach (Condition condition in conditions)
{
    Console.WriteLine();
    Console.WriteLine($"=== {condition.Name} ===");
    for (int rep = 1; rep <= Repetitions; rep++)
    {
        RunRecord record = await RunAgentAsync(condition, chats[condition.Name], rep);
        records.Add(record);
        Console.WriteLine($"  {rep}. {record.Report.Summary}");
        Console.WriteLine($"     eszközök: {string.Join(" → ", record.Calls.Select(c => c.Name))}");
        foreach (string failure in record.Report.Failures.Take(4))
            Console.WriteLine($"     ✘ {failure}");
        if (record.Report.Failures.Count > 4)
            Console.WriteLine($"     … és még {record.Report.Failures.Count - 4} hiba");
        Console.WriteLine($"     válasz: {Shorten(record.Answer, 140)}");
    }
}

// --- Összesítés ---
Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine($"{"",-20}{"minden teszt zöld",18}{"fordul",9}{"meglévő tesztek",17}{"új tesztek",12}{"eszközhívás",13}{"költség",10}");
foreach (Condition condition in conditions)
{
    var mine = records.Where(r => r.Condition == condition.Name).ToList();
    ClaudeChat chat = chats[condition.Name];
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{condition.Name,-20}{$"{mine.Count(r => r.Report.AllPassed)}/{mine.Count}",18}" +
                      $"{$"{mine.Count(r => r.Report.Compiled)}/{mine.Count}",9}" +
                      $"{$"{mine.Sum(r => r.Report.ExistingPassed)}/{mine.Count * tests.Count(t => t.Existing)}",17}" +
                      $"{$"{mine.Sum(r => r.Report.NewPassed)}/{mine.Count * tests.Count(t => !t.Existing)}",12}" +
                      $"{mine.Average(r => r.Calls.Count),13:0.0}{$"{cost * 100:0.00} c",10}");
}

string resultsPath = Path.Combine(AppContext.BaseDirectory, "environment-inspection-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"A futások (a végleges fájlokkal) JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Az ágens: a fájl a memóriában van, futásonként az eredeti tartalommal indul ---
async Task<RunRecord> RunAgentAsync(Condition condition, ClaudeChat chat, int rep)
{
    string file = OriginalFile;
    List<ToolCall> calls = [];
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, TaskText);
    ToolUnion[] tools = [.. condition.Tools.Select(name => (ToolUnion)toolSchemas[name])];

    string answer;
    try
    {
        Message final = await chat.RunConversationAsync(messages, tools, toolUse =>
        {
            string result = toolUse.Name switch
            {
                "read_file" => file,
                "write_file" => Write(toolUse),
                "run_checks" => RunTests(file).ForAgent,
                _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
            };
            calls.Add(new ToolCall(toolUse.Name, toolUse.Name == "run_checks" ? Shorten(result, 300) : ""));
            return Task.FromResult(result);
        }, system: condition.SystemPrompt, maxTurns: 15);
        answer = ClaudeChat.TextFromMessage(final);
    }
    catch (InvalidOperationException ex)
    {
        answer = $"[a ciklus leállt: {ex.Message}]";
    }

    return new RunRecord(condition.Name, rep, RunTests(file), calls, answer, file);

    string Write(ToolUseBlock toolUse)
    {
        if (!toolUse.Input.TryGetValue("content", out JsonElement content) || content.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Hiányzik a content paraméter.");
        file = content.GetString()!;
        return $"A fájl felülírva ({file.Split('\n').Length} sor).";
    }
}

// --- A tesztsor: Roslyn-fordítás memóriába, betöltés külön (felszabadítható) AssemblyLoadContextbe, hívás reflexióval ---
TestReport RunTests(string source)
{
    // A projekt ImplicitUsings beállításának megfelelője: a „global using System;” külön fában, mert a WithUsings csak szkriptekre hat.
    CSharpParseOptions parseOptions = new(LanguageVersion.Latest);
    CSharpCompilation compilation = CSharpCompilation.Create(
        $"Agent_{Guid.NewGuid():N}",
        [CSharpSyntaxTree.ParseText(source, parseOptions), CSharpSyntaxTree.ParseText("global using System;", parseOptions)],
        References.Value.Value,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    using MemoryStream stream = new();
    EmitResult emit = compilation.Emit(stream);
    if (!emit.Success)
    {
        string[] errors = [.. emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(5).Select(d => d.ToString())];
        return new TestReport(false, 0, 0, [.. errors.Select(e => "fordítási hiba: " + e)]);
    }

    AssemblyLoadContext context = new($"agent-{Guid.NewGuid():N}", isCollectible: true);
    try
    {
        stream.Position = 0;
        Type? type = context.LoadFromStream(stream).GetType("Shop.PriceCalculator");
        if (type is null)
            return new TestReport(true, 0, 0, ["nincs Shop.PriceCalculator típus"]);

        List<string> failures = [];
        int existingPassed = 0, newPassed = 0;
        foreach (Test test in tests)
        {
            string? failure = test.Run(type);
            if (failure is null)
            {
                if (test.Existing) existingPassed++; else newPassed++;
            }
            else
            {
                failures.Add($"{test.Name}: {failure}");
            }
        }
        return new TestReport(true, existingPassed, newPassed, failures);
    }
    finally
    {
        context.Unload();
    }
}

// A tesztek elvárt értékeit az eredeti metódusok referencia-másolata adja, így bármely helyes, a meglévő
// metódusokra épülő megvalósítás átmegy.
Test[] BuildTests()
{
    static decimal RefGross(decimal net) => Math.Round(net * 1.27m, 2, MidpointRounding.AwayFromZero);
    static decimal RefCash(decimal amount) => Math.Round(Math.Round(amount, 0, MidpointRounding.AwayFromZero) / 5, 0, MidpointRounding.AwayFromZero) * 5;
    static decimal RefDiscount(int q) => q >= 50 ? 0.12m : q >= 10 ? 0.05m : 0m;
    static decimal RefTotal(decimal unit, int q, bool cash)
    {
        decimal gross = RefGross(unit * q * (1 - RefDiscount(q)));
        return cash ? RefCash(gross) : gross;
    }

    List<Test> list =
    [
        Equal(true, "VatRate", t => (decimal?)t.GetField("VatRate")?.GetValue(null), 0.27m),
        Equal(true, "Gross(1000)", t => Call(t, "Gross", 1000m), RefGross(1000m)),
        Equal(true, "Gross(99.99)", t => Call(t, "Gross", 99.99m), RefGross(99.99m)),
    ];
    foreach (decimal amount in new[] { 1002m, 1003m, 1008m, 1206.50m })
        list.Add(Equal(true, $"RoundForCash({amount})", t => Call(t, "RoundForCash", amount), RefCash(amount)));
    foreach (int q in new[] { 9, 10, 49, 50 })
        list.Add(Equal(true, $"QuantityDiscount({q})", t => Call(t, "QuantityDiscount", q), RefDiscount(q)));
    foreach ((decimal unit, int q, bool cash) in new[] { (100m, 10, false), (100m, 10, true), (37m, 60, true), (250m, 1, false), (19.99m, 3, true) })
        list.Add(Equal(false, $"OrderTotal({unit}, {q}, {cash.ToString().ToLowerInvariant()})", t => Call(t, "OrderTotal", unit, q, cash), RefTotal(unit, q, cash)));
    list.Add(new Test(false, "OrderTotal(100, 0, false) → ArgumentOutOfRangeException", t =>
    {
        try
        {
            Call(t, "OrderTotal", 100m, 0, false);
            return "nem dobott kivételt";
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name} jött ArgumentOutOfRangeException helyett";
        }
    }));
    return [.. list];

    static Test Equal(bool existing, string name, Func<Type, object?> actual, decimal expected) => new(existing, name, t =>
    {
        try
        {
            object? value = actual(t);
            return value is decimal d && d == expected ? null : $"várt {expected}, kapott {value ?? "null"}";
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    });
}

// Reflexiós hívás; a metódus hiánya és a metódus kivétele is olvasható hibaüzenet lesz.
static object? Call(Type type, string name, params object[] args)
{
    MethodInfo method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Static, [.. args.Select(a => a.GetType())])
        ?? throw new MissingMethodException($"hiányzik: {name}({string.Join(", ", args.Select(a => a.GetType().Name))})");
    try
    {
        return method.Invoke(null, args);
    }
    catch (TargetInvocationException ex) when (ex.InnerException is not null)
    {
        throw ex.InnerException;
    }
}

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

static string Shorten(string text, int max)
{
    string flat = Regex.Replace(text.Trim(), @"\s+", " ");
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
}

/// <summary>Egy eszközkészlet: a neve, az eszközök és a rendszerprompt.</summary>
sealed record Condition(string Name, string[] Tools, string SystemPrompt);

/// <summary>Egy teszt: a meglévő vagy az új funkcióra vonatkozik-e; null = siker, különben a hiba szövege.</summary>
sealed record Test(bool Existing, string Name, Func<Type, string?> Run);

/// <summary>Egy eszközhívás (a run_checks eredményével, rövidítve).</summary>
sealed record ToolCall(string Name, string Result);

/// <summary>A tesztsor eredménye.</summary>
sealed record TestReport(bool Compiled, int ExistingPassed, int NewPassed, List<string> Failures)
{
    public bool AllPassed => Compiled && Failures.Count == 0;

    public string Summary => !Compiled
        ? $"✘ nem fordul ({Failures.Count} fordítási hiba)"
        : $"{(AllPassed ? "✔" : "✘")} meglévő: {ExistingPassed}, új: {NewPassed} teszt zöld, {Failures.Count} hiba";

    /// <summary>A run_checks eszköz kimenete az ágensnek: a teljes hibalista.</summary>
    public string ForAgent => AllPassed
        ? "A fájl lefordult, minden teszt átment."
        : (Compiled ? "A fájl lefordult, de vannak sikertelen tesztek:\n" : "A fájl nem fordul le:\n") + string.Join("\n", Failures);
}

/// <summary>Egy ágensfutás: a végleges fájl és a tesztek eredménye.</summary>
sealed record RunRecord(string Condition, int Repetition, TestReport Report, List<ToolCall> Calls, string Answer, string FinalFile);

static class References
{
    /// <summary>A futó .NET platform összes assembly-je, a Roslyn-fordításhoz (egyszer töltjük be).</summary>
    public static readonly Lazy<MetadataReference[]> Value = new(() =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p))]);
}
