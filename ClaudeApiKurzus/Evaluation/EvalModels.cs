using System.Text.Json.Serialization;

namespace ClaudeApiKurzus.Evaluation;

/// <summary>Egy teszteset: a prompt bemenetei és a feladatspecifikus értékelési szempontok.</summary>
/// <param name="Scenario">A tesztötlet rövid leírása, amiből az eset készült.</param>
/// <param name="PromptInputs">A prompt bemenetei; a kulcsok a bemeneti specifikáció kulcsai.</param>
/// <param name="SolutionCriteria">1-4 tömör szempont, amit egy jó válasznak teljesítenie kell.</param>
public sealed record TestCase(
    [property: JsonPropertyName("scenario")] string Scenario,
    [property: JsonPropertyName("prompt_inputs")] Dictionary<string, string> PromptInputs,
    [property: JsonPropertyName("solution_criteria")] string[] SolutionCriteria);

/// <summary>A pontozó modell értékelése.</summary>
/// <param name="Strengths">A válasz 1-3 fő erőssége.</param>
/// <param name="Weaknesses">A válasz 1-3 fő hiányossága.</param>
/// <param name="Reasoning">Az értékelés tömör indoklása.</param>
/// <param name="Score">Egész pontszám 1 és 10 között.</param>
public sealed record Grade(
    [property: JsonPropertyName("strengths")] string[] Strengths,
    [property: JsonPropertyName("weaknesses")] string[] Weaknesses,
    [property: JsonPropertyName("reasoning")] string Reasoning,
    [property: JsonPropertyName("score")] int Score);

/// <summary>Egy teszteset kiértékelésének eredménye.</summary>
/// <param name="TestCase">A kiértékelt teszteset.</param>
/// <param name="Output">A vizsgált prompt válasza.</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
/// <param name="OutputTokens">A vizsgált prompt hívásának output tokenjei, a gondolkodással együtt.</param>
/// <param name="Grade">A pontozó modell értékelése.</param>
public sealed record EvalResult(
    [property: JsonPropertyName("test_case")] TestCase TestCase,
    [property: JsonPropertyName("output")] string Output,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("output_tokens")] long OutputTokens,
    [property: JsonPropertyName("grade")] Grade Grade);

/// <summary>Egy teljes kiértékelés eredménye.</summary>
/// <param name="Name">A promptverzió neve.</param>
/// <param name="AverageScore">A pontszámok átlaga (1-10).</param>
/// <param name="ExtraCriteria">A kötelező többletszempontok, amelyekkel a futás pontozott.</param>
/// <param name="Results">A tesztesetek eredményei, az adathalmaz sorrendjében.</param>
public sealed record EvalReport(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("average_score")] double AverageScore,
    [property: JsonPropertyName("extra_criteria")] string? ExtraCriteria,
    [property: JsonPropertyName("results")] IReadOnlyList<EvalResult> Results);

/// <summary>A tesztötlet-generálás strukturált válasza.</summary>
/// <param name="Ideas">Egymástól eltérő tesztötletek, egy-egy mondatban.</param>
internal sealed record IdeaList(
    [property: JsonPropertyName("ideas")] string[] Ideas);

/// <summary>Egy teszteset generálásának strukturált válasza (a forgatókönyv nélkül).</summary>
/// <param name="PromptInputs">A prompt bemenetei.</param>
/// <param name="SolutionCriteria">Az értékelési szempontok.</param>
internal sealed record GeneratedTestCase(
    [property: JsonPropertyName("prompt_inputs")] Dictionary<string, string> PromptInputs,
    [property: JsonPropertyName("solution_criteria")] string[] SolutionCriteria);
