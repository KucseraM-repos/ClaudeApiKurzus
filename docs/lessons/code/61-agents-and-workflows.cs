using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Evaluation;
using ClaudeApiKurzus.Workflows;

// 61. lecke: Agents and workflows – az evaluator-optimizer minta.
// A lecke példája (kép → CadQuery-modell → renderelés → összevetés a képpel) Pythont és CAD-könyvtárat igényelne,
// ezért a mintát a 3. fejezet étrendes adathalmazán próbálom ki:
//   producer: Claude strukturált (JSON) napi étrendet ír a teszteset bemeneteiből;
//   bíráló:   kódos ellenőrzés (összegek, fehérje- és kalóriacél, mennyiségek) + modelles bírálat (a teszteset szempontjai,
//             reális tápértékek), külön beszélgetésben, strukturált kimenettel;
//   ciklus:   amíg a bíráló nem fogadja el, a hibalista visszamegy a producer beszélgetésébe (legfeljebb 4 kör).

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
// Külön példány a két szerepre, hogy a tokenek szerepenként is látszódjanak.
ClaudeChat producerChat = new(client);
ClaudeChat graderChat = new(client);

// A bin\Debug\net10.0 mappából három szinttel feljebb van a projekt mappája.
string projectDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
TestCase testCase = PromptEvaluator.LoadDataset(Path.Combine(projectDirectory, "meal-plan-dataset.json"))[0];

// Az alkalmazás saját, számszerű elvárásai (ezeket kód ellenőrzi, nem a modell).
double weightKg = double.Parse(Regex.Match(testCase.PromptInputs["weight"], @"\d+").Value);
int minProtein = (int)Math.Ceiling(1.6 * weightKg);   // izomépítéshez ajánlott alsó határ: 1,6 g/testsúlykg
const int MinKcal = 2800, MaxKcal = 3600;             // maratonra készülő, izmot építő férfi
const int MaxRounds = 4;

string inputs = string.Join("\n", testCase.PromptInputs.Select(kv => $"<{kv.Key}>{kv.Value}</{kv.Key}>"));
string firstPrompt = $"""
    Írj egynapos étrendet egy sportolónak az alábbi adatok alapján.

    {inputs}

    Követelmények:
    - Az étkezések reggelitől vacsoráig tartanak.
    - Minden ételnél add meg a mennyiséget (g, ml vagy db).
    - Minden étkezésnél add meg a becsült kalóriát (kcal) és fehérjét (g), és a napi összesítést is.
    - A napi fehérje legalább {minProtein} g, a napi energia {MinKcal}–{MaxKcal} kcal.
    """;

Console.WriteLine("61. lecke: evaluator-optimizer");
Console.WriteLine($"Teszteset: {testCase.Scenario}");
Console.WriteLine($"Kódos elvárások: fehérje ≥ {minProtein} g, energia {MinKcal}–{MaxKcal} kcal, az összesítés = az étkezések összege, minden ételnél mennyiség.");
Console.WriteLine($"Modelles szempontok: a teszteset {testCase.SolutionCriteria.Length} szempontja + reális tápértékek. Legfeljebb {MaxRounds} kör.");

List<MessageParam> producerMessages = [];
OutputConfig mealPlanSchema = MealPlanSchema();
OutputConfig gradeSchema = GradeSchema();
string[] graderCriteria =
[
    .. testCase.SolutionCriteria,
    "Az étkezésenként megadott kalória- és fehérjeértékek reálisak a felsorolt ételekre és mennyiségekre (legfeljebb kb. 15% eltérés egy szokásos tápérték-táblázathoz képest).",
];

Stopwatch stopwatch = Stopwatch.StartNew();
OptimizationResult<MealPlan> result = await EvaluatorOptimizer.RunAsync<MealPlan>(
    produce: ProduceAsync,
    evaluate: EvaluateAsync,
    maxRounds: MaxRounds,
    onAttempt: PrintAttempt);
stopwatch.Stop();

Console.WriteLine();
Console.WriteLine(result.Accepted
    ? $"Eredmény: a bíráló a(z) {result.Attempts.Count}. körben elfogadta az étrendet."
    : $"Eredmény: {MaxRounds} kör után sem fogadta el; az utolsó változat maradt.");
Console.WriteLine($"Hibák körönként: {string.Join(" → ", result.Attempts.Select(a => a.Verdict.Issues.Count))}");
PrintCost("Producer", producerChat);
PrintCost("Bíráló  ", graderChat);
Console.WriteLine($"Idő: {stopwatch.Elapsed.TotalSeconds:0} s");

string resultsPath = Path.Combine(AppContext.BaseDirectory, "evaluator-optimizer-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(result, new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
}));
Console.WriteLine($"A körök JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Producer: egy beszélgetés, amely körről körre a bíráló visszajelzésével folytatódik ---
async Task<MealPlan> ProduceAsync(Attempt<MealPlan>? previous)
{
    string prompt = previous is null
        ? firstPrompt
        : $"""
            Egy bíráló átnézte az étrendet, és ezeket a hibákat találta:
            {string.Join("\n", previous.Verdict.Issues.Select(i => "- " + i))}

            Javítsd ki az összes hibát, és add vissza a teljes, javított étrendet.
            """;
    ClaudeChat.AddUserMessage(producerMessages, prompt);
    return await producerChat.SendJsonAsync<MealPlan>(producerMessages, mealPlanSchema, maxTokens: 16000);
}

// --- Bíráló: kódos ellenőrzés + modelles bírálat, a producer előzménye nélkül ---
async Task<Verdict> EvaluateAsync(MealPlan plan)
{
    List<string> issues = [.. CodeChecks(plan)];

    List<MessageParam> graderMessages = [];
    ClaudeChat.AddUserMessage(graderMessages, $"""
        Szigorú dietetikus bírálóként értékeld az alábbi egynapos étrendet.

        <bemenetek>
        {inputs}
        </bemenetek>

        <etrend>
        {JsonSerializer.Serialize(plan)}
        </etrend>

        <szempontok>
        {string.Join("\n", graderCriteria.Select((c, i) => $"{i + 1}. {c}"))}
        </szempontok>

        Minden szempontot külön értékelj, a megadott sorrendben. Ha egy szempont nem teljesül, a feedback mezőben
        konkrétan írd le, mi a hiba és hogyan javítható (melyik étel, melyik szám). Ha teljesül, a feedback legyen üres.
        """);
    GraderResult grade = await graderChat.SendJsonAsync<GraderResult>(graderMessages, gradeSchema, maxTokens: 16000);
    issues.AddRange(grade.Checks.Where(c => !c.Passed).Select(c => $"[bíráló] {c.Feedback}"));

    return new Verdict(issues.Count == 0, issues);
}

IEnumerable<string> CodeChecks(MealPlan plan)
{
    int kcalSum = plan.Meals.Sum(m => m.Kcal);
    int proteinSum = plan.Meals.Sum(m => m.ProteinG);
    if (Math.Abs(kcalSum - plan.TotalKcal) > plan.TotalKcal * 0.01)
        yield return $"[kód] A napi összesítés {plan.TotalKcal} kcal, de az étkezések összege {kcalSum} kcal.";
    if (Math.Abs(proteinSum - plan.TotalProteinG) > 2)
        yield return $"[kód] A napi összesítés {plan.TotalProteinG} g fehérje, de az étkezések összege {proteinSum} g.";
    if (proteinSum < minProtein)
        yield return $"[kód] A napi fehérje {proteinSum} g, legalább {minProtein} g kell (1,6 g/testsúlykg).";
    if (kcalSum is < MinKcal or > MaxKcal)
        yield return $"[kód] A napi energia {kcalSum} kcal, {MinKcal}–{MaxKcal} kcal között kell lennie.";
    foreach (string food in plan.Meals.SelectMany(m => m.Foods))
        if (!Regex.IsMatch(food, @"\d+\s*(g|ml|db|dkg|kg|l)\b", RegexOptions.IgnoreCase))
            yield return $"[kód] Hiányzik a mennyiség: „{food}”.";
}

void PrintAttempt(Attempt<MealPlan> attempt)
{
    MealPlan plan = attempt.Output;
    Console.WriteLine();
    Console.WriteLine($"--- {attempt.Round}. kör ---");
    foreach (Meal meal in plan.Meals)
        Console.WriteLine($"  {meal.Name} ({meal.Kcal} kcal, {meal.ProteinG} g fehérje): {string.Join("; ", meal.Foods)}");
    Console.WriteLine($"  Összesítés: {plan.TotalKcal} kcal, {plan.TotalProteinG} g fehérje " +
                      $"(az étkezések összege: {plan.Meals.Sum(m => m.Kcal)} kcal, {plan.Meals.Sum(m => m.ProteinG)} g)");
    if (attempt.Verdict.Accepted)
    {
        Console.WriteLine("  Bíráló: ELFOGADVA");
        return;
    }
    Console.WriteLine($"  Bíráló: VISSZAKÜLDVE, {attempt.Verdict.Issues.Count} hiba");
    foreach (string issue in attempt.Verdict.Issues)
        Console.WriteLine($"    - {issue}");
}

static void PrintCost(string role, ClaudeChat chat)
{
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{role}: {chat.InputTokens} input + {chat.OutputTokens} output token, {cost * 100:0.000} cent");
}

static OutputConfig MealPlanSchema()
{
    Dictionary<string, object> meal = new()
    {
        ["type"] = "object",
        ["properties"] = new Dictionary<string, object>
        {
            ["name"] = new { type = "string", description = "Az étkezés neve, pl. Reggeli" },
            ["foods"] = new { type = "array", items = new { type = "string", description = "Étel mennyiséggel, pl. zabpehely 80 g" } },
            ["kcal"] = new { type = "integer" },
            ["protein_g"] = new { type = "integer" },
        },
        ["required"] = new[] { "name", "foods", "kcal", "protein_g" },
        ["additionalProperties"] = false,
    };
    return ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
    {
        ["meals"] = new Dictionary<string, object> { ["type"] = "array", ["items"] = meal },
        ["total_kcal"] = new { type = "integer" },
        ["total_protein_g"] = new { type = "integer" },
    });
}

static OutputConfig GradeSchema()
{
    Dictionary<string, object> check = new()
    {
        ["type"] = "object",
        ["properties"] = new Dictionary<string, object>
        {
            ["criterion"] = new { type = "string" },
            ["passed"] = new { type = "boolean" },
            ["feedback"] = new { type = "string" },
        },
        ["required"] = new[] { "criterion", "passed", "feedback" },
        ["additionalProperties"] = false,
    };
    return ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
    {
        ["checks"] = new Dictionary<string, object> { ["type"] = "array", ["items"] = check },
    });
}

/// <summary>Egy étkezés a producer strukturált válaszában.</summary>
sealed record Meal(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("foods")] string[] Foods,
    [property: JsonPropertyName("kcal")] int Kcal,
    [property: JsonPropertyName("protein_g")] int ProteinG);

/// <summary>A producer kimenete: az étkezések és a napi összesítés (amit a modell maga számolt).</summary>
sealed record MealPlan(
    [property: JsonPropertyName("meals")] Meal[] Meals,
    [property: JsonPropertyName("total_kcal")] int TotalKcal,
    [property: JsonPropertyName("total_protein_g")] int TotalProteinG);

/// <summary>A modelles bíráló egy szempontra adott értékelése.</summary>
sealed record CriterionCheck(
    [property: JsonPropertyName("criterion")] string Criterion,
    [property: JsonPropertyName("passed")] bool Passed,
    [property: JsonPropertyName("feedback")] string Feedback);

/// <summary>A modelles bíráló strukturált válasza.</summary>
sealed record GraderResult(
    [property: JsonPropertyName("checks")] CriterionCheck[] Checks);
