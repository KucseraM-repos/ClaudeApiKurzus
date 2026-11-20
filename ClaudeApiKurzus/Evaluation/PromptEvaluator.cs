using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

namespace ClaudeApiKurzus.Evaluation;

/// <summary>
/// A Python-kurzus PromptEvaluator osztályának C#-os megfelelője: adathalmazt generál,
/// lefuttatja rajta a promptot, modellel pontoz, és JSON + HTML riportot ír.
/// </summary>
/// <param name="chat">A modellhívásokhoz használt kliens.</param>
/// <param name="maxConcurrentTasks">Egyszerre futó hívások száma; alacsonyan tartva elkerülhető a 429-es hiba.</param>
public sealed class PromptEvaluator(ClaudeChat chat, int maxConcurrentTasks = 3)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Így az ékezetes betűk olvashatók maradnak a fájlban.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly SemaphoreSlim _throttle = new(maxConcurrentTasks, maxConcurrentTasks);

    /// <summary>
    /// Két lépésben generál adathalmazt: előbb egymástól eltérő tesztötleteket,
    /// majd ötletenként egy konkrét tesztesetet (bemenetek + értékelési szempontok).
    /// </summary>
    /// <param name="taskDescription">Mit kell a promptnak megoldania.</param>
    /// <param name="promptInputsSpec">A prompt bemenetei: kulcs → leírás. A kulcsok kerülnek a tesztesetekbe.</param>
    /// <param name="outputFile">Ide menti az adathalmazt.</param>
    /// <param name="numCases">A tesztesetek száma; fejlesztés közben 2-3 elég.</param>
    public async Task<TestCase[]> GenerateDatasetAsync(
        string taskDescription,
        IReadOnlyDictionary<string, string> promptInputsSpec,
        string outputFile,
        int numCases = 3)
    {
        string[] ideas = await GenerateIdeasAsync(taskDescription, promptInputsSpec, numCases);

        TestCase[] dataset = await Task.WhenAll(ideas.Select(idea =>
            Throttled(() => GenerateTestCaseAsync(taskDescription, promptInputsSpec, idea))));

        await File.WriteAllTextAsync(outputFile, JsonSerializer.Serialize(dataset, JsonOptions));
        return dataset;
    }

    /// <summary>Beolvas egy korábban generált adathalmazt.</summary>
    public static TestCase[] LoadDataset(string datasetFile) =>
        JsonSerializer.Deserialize<TestCase[]>(File.ReadAllText(datasetFile))
            ?? throw new InvalidOperationException($"Az adathalmaz nem olvasható be: {datasetFile}");

    /// <summary>
    /// Lefuttatja a promptot az adathalmaz minden esetén, pontozza, és kiírja a JSON- és HTML-riportot.
    /// </summary>
    /// <param name="name">A promptverzió neve (a riportba kerül).</param>
    /// <param name="runPrompt">A vizsgált prompt: a teszteset bemeneteiből választ készít.</param>
    /// <param name="dataset">Az adathalmaz.</param>
    /// <param name="extraCriteria">Kötelező többletszempontok; ha bármelyik sérül, a pontszám legfeljebb 3.</param>
    /// <param name="resultsFile">A JSON-riport útvonala.</param>
    /// <param name="htmlReportFile">A HTML-riport útvonala.</param>
    public async Task<EvalReport> RunEvaluationAsync(
        string name,
        Func<IReadOnlyDictionary<string, string>, Task<ChatResponse>> runPrompt,
        IReadOnlyList<TestCase> dataset,
        string? extraCriteria,
        string resultsFile,
        string htmlReportFile)
    {
        EvalResult[] results = await Task.WhenAll(dataset.Select(testCase =>
            Throttled(() => RunTestCaseAsync(runPrompt, testCase, extraCriteria))));

        EvalReport report = new(name, results.Average(r => r.Grade.Score), extraCriteria, results);

        await File.WriteAllTextAsync(resultsFile, JsonSerializer.Serialize(report, JsonOptions));
        await File.WriteAllTextAsync(htmlReportFile, BuildHtmlReport(report));
        return report;
    }

    private async Task<string[]> GenerateIdeasAsync(
        string taskDescription,
        IReadOnlyDictionary<string, string> promptInputsSpec,
        int numCases)
    {
        string prompt = $"""
            Készíts {numCases} egyedi, egymástól jól eltérő tesztötletet egy olyan prompt
            kiértékeléséhez, amely a következő feladatot oldja meg:

            <feladat>
            {taskDescription}
            </feladat>

            A prompt bemenetei:
            <bemenetek>
            {FormatInputsSpec(promptInputsSpec)}
            </bemenetek>

            Minden ötlet egy mondatban írjon le egy konkrét, valószerű helyzetet, amely a feladat
            egy másik oldalát próbálja ki (eltérő adottságok, célok, korlátozások). Kerüld a szélsőséges,
            irreális eseteket. Az ötletek magyarul legyenek.
            """;

        List<MessageParam> messages = [];
        ClaudeChat.AddUserMessage(messages, prompt);

        OutputConfig outputConfig = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
        {
            ["ideas"] = ClaudeChat.StringArraySchema(),
        });

        IdeaList ideas = await chat.SendJsonAsync<IdeaList>(messages, outputConfig);

        // A séma a tömb hosszát nem garantálja.
        if (ideas.Ideas.Length < numCases)
            throw new InvalidOperationException($"{numCases} ötlet helyett {ideas.Ideas.Length} jött vissza.");

        return ideas.Ideas.Take(numCases).ToArray();
    }

    private async Task<TestCase> GenerateTestCaseAsync(
        string taskDescription,
        IReadOnlyDictionary<string, string> promptInputsSpec,
        string idea)
    {
        string prompt = $"""
            Készíts egyetlen részletes tesztesetet egy prompt kiértékeléséhez.

            <feladat>
            {taskDescription}
            </feladat>

            <tesztotlet>
            {idea}
            </tesztotlet>

            A prompt bemenetei:
            <bemenetek>
            {FormatInputsSpec(promptInputsSpec)}
            </bemenetek>

            A mezők:
            * prompt_inputs: a bemenetek konkrét, valószerű értékei a tesztötlet alapján, magyarul.
              Tömörek legyenek, ne írd bele a várt megoldást.
            * solution_criteria: 1-4 tömör, ellenőrizhető szempont, amit egy jó válasznak ebben
              az esetben teljesítenie kell. Csak a feladathoz és ehhez az esethez tartozzanak.
            """;

        List<MessageParam> messages = [];
        ClaudeChat.AddUserMessage(messages, prompt);

        // A bemenetek sémája a specifikáció kulcsaiból készül, így minden kulcs kötelezően kitöltött.
        Dictionary<string, object> inputProperties = promptInputsSpec.Keys
            .ToDictionary(key => key, _ => (object)new { type = "string" });

        OutputConfig outputConfig = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
        {
            ["prompt_inputs"] = new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = inputProperties,
                ["required"] = inputProperties.Keys,
                ["additionalProperties"] = false,
            },
            ["solution_criteria"] = ClaudeChat.StringArraySchema(),
        });

        GeneratedTestCase generated = await chat.SendJsonAsync<GeneratedTestCase>(messages, outputConfig);
        return new TestCase(idea, generated.PromptInputs, generated.SolutionCriteria);
    }

    private async Task<EvalResult> RunTestCaseAsync(
        Func<IReadOnlyDictionary<string, string>, Task<ChatResponse>> runPrompt,
        TestCase testCase,
        string? extraCriteria)
    {
        ChatResponse output = await runPrompt(testCase.PromptInputs);
        Grade grade = await GradeAsync(testCase, output.Text, extraCriteria);
        return new EvalResult(testCase, output.Text, output.Truncated, output.OutputTokens, grade);
    }

    // A pontozó külön beszélgetésben fut, így nem látja, hogyan született a válasz.
    private async Task<Grade> GradeAsync(TestCase testCase, string output, string? extraCriteria)
    {
        string extraSection = string.IsNullOrWhiteSpace(extraCriteria)
            ? ""
            : $"""

              Kötelező követelmények – BÁRMELYIK MEGSÉRTÉSE AUTOMATIKUS BUKÁS (legfeljebb 3 pont):
              <kotelezo_kovetelmenyek>
              {extraCriteria.Trim()}
              </kotelezo_kovetelmenyek>
              """;

        string prompt = $"""
            Értékeld RENDKÍVÜL SZIGORÚAN az alábbi, AI által készített választ.

            A feladat bemenetei:
            <bemenetek>
            {JsonSerializer.Serialize(testCase.PromptInputs, JsonOptions)}
            </bemenetek>

            Az értékelendő válasz:
            <valasz>
            {output}
            </valasz>

            Az értékelés szempontjai:
            <szempontok>
            {string.Join('\n', testCase.SolutionCriteria.Select(c => $"- {c}"))}
            </szempontok>
            {extraSection}

            Pontozás:
            * 1-3: egy vagy több kötelező követelményt megsért.
            * 4-6: minden kötelező követelményt teljesít, de a szempontokban jelentős hiányosságai vannak.
            * 7-8: minden kötelező követelményt és a legtöbb szempontot teljesíti, kisebb hibákkal.
            * 9-10: minden kötelező követelményt és szempontot teljesít.

            Fontos:
            * KIZÁRÓLAG a felsorolt szempontok és követelmények alapján pontozz, ne találj ki újakat.
            * Ha a válasz mindent teljesít, adj 10 pontot. Ne hiányold, hogy „csak” a kért dolgokat tudja.
            * Bármely kötelező követelmény megsértése legfeljebb 3 pontot ér.
            * Használd ki a teljes 1-10 skálát, ne félj alacsony pontot adni, ha indokolt.

            A mezők, magyarul:
            * strengths: a válasz 1-3 fő erőssége.
            * weaknesses: 1-3 fő hiányosság.
            * reasoning: az értékelés tömör indoklása.
            * score: egész pontszám 1 és 10 között.
            """;

        List<MessageParam> messages = [];
        ClaudeChat.AddUserMessage(messages, prompt);

        // A pontszám az utolsó mező, így a modell az elemzés után dönt róla.
        OutputConfig outputConfig = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
        {
            ["strengths"] = ClaudeChat.StringArraySchema(),
            ["weaknesses"] = ClaudeChat.StringArraySchema(),
            ["reasoning"] = new { type = "string" },
            ["score"] = new { type = "integer" },
        });

        Grade grade = await chat.SendJsonAsync<Grade>(messages, outputConfig);

        // A séma az egész számot garantálja, a tartományt nem.
        if (grade.Score is < 1 or > 10)
            throw new InvalidOperationException($"A pontszám kívül esik az 1-10 tartományon: {grade.Score}");

        return grade;
    }

    private async Task<T> Throttled<T>(Func<Task<T>> action)
    {
        await _throttle.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _throttle.Release();
        }
    }

    private static string FormatInputsSpec(IReadOnlyDictionary<string, string> spec) =>
        string.Join('\n', spec.Select(kv => $"- {kv.Key}: {kv.Value}"));

    private static string BuildHtmlReport(EvalReport report)
    {
        static string E(string? text) => WebUtility.HtmlEncode(text ?? "");
        static string Bullets(IEnumerable<string> items) => "<ul>" + string.Concat(items.Select(i => $"<li>{E(i)}</li>")) + "</ul>";
        static string ScoreClass(int score) => score >= 8 ? "jo" : score >= 5 ? "kozepes" : "gyenge";

        StringBuilder html = new();
        html.Append($$"""
            <!doctype html>
            <html lang="hu">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Eval riport – {{E(report.Name)}}</title>
            <style>
              body { font-family: Segoe UI, sans-serif; margin: 24px; color: #1f2328; background: #fff; }
              table { border-collapse: collapse; width: 100%; }
              th, td { border: 1px solid #d0d7de; padding: 8px; vertical-align: top; text-align: left; }
              th { background: #f6f8fa; }
              pre { white-space: pre-wrap; max-height: 420px; overflow: auto; margin: 0; font-size: 13px; }
              .score { font-weight: 700; font-size: 20px; text-align: center; }
              .jo { color: #1a7f37; } .kozepes { color: #9a6700; } .gyenge { color: #cf222e; }
              .osszesito { font-size: 18px; margin-bottom: 16px; }
            </style>
            </head>
            <body>
            <h1>Eval riport – {{E(report.Name)}}</h1>
            <p class="osszesito">Átlagpontszám: <strong>{{report.AverageScore:F1}} / 10</strong>, {{report.Results.Count}} teszteset</p>
            <table>
            <tr><th>Forgatókönyv és bemenetek</th><th>Válasz</th><th>Pont</th><th>Értékelés</th></tr>
            """);

        foreach (EvalResult result in report.Results)
        {
            string inputs = string.Concat(result.TestCase.PromptInputs.Select(kv => $"<li><b>{E(kv.Key)}:</b> {E(kv.Value)}</li>"));
            string truncated = result.Truncated ? "<p class=\"gyenge\">Csonka válasz (MaxTokens).</p>" : "";

            html.Append($"""
                <tr>
                <td><p>{E(result.TestCase.Scenario)}</p><ul>{inputs}</ul><b>Szempontok:</b>{Bullets(result.TestCase.SolutionCriteria)}</td>
                <td>{truncated}<pre>{E(result.Output)}</pre></td>
                <td class="score {ScoreClass(result.Grade.Score)}">{result.Grade.Score}</td>
                <td><b>Erősségek:</b>{Bullets(result.Grade.Strengths)}<b>Hiányosságok:</b>{Bullets(result.Grade.Weaknesses)}<b>Indoklás:</b><p>{E(result.Grade.Reasoning)}</p></td>
                </tr>
                """);
        }

        html.Append("</table>\n</body>\n</html>\n");
        return html.ToString();
    }
}
