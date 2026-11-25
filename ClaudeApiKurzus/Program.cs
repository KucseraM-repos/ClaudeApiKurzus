using System.Globalization;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Files;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 46. lecke: Code execution and the Files API.
// A. Files API: a streaming.csv feltöltése, a kapott metaadatok.
// B. A lecke példája: lemorzsolódás (churn) elemzése kódfuttatással, a fájl a konténerbe kerül (container_upload).
// C. A Claude által készített fájlok (ábrák) letöltése a Files API-val.
// D. Saját ellenőrzés: a fő számokat C#-ban is kiszámolom ugyanabból a CSV-ből.
// E. Fájlhivatkozás üzenetben: az earth.pdf feltöltve, base64 helyett file_id-val – mennyi a tokenköltség?
// F. Takarítás: a futás által feltöltött és létrehozott fájlok törlése.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
const string Model = "claude-haiku-5-5";
string csvPath = Path.Combine(AppContext.BaseDirectory, "streaming.csv");
string outputDirectory = Path.Combine(AppContext.BaseDirectory, "outputs");
Directory.CreateDirectory(outputDirectory);
List<string> createdFileIds = [];
long inputTokens = 0, outputTokens = 0, cacheWrite = 0, cacheRead = 0;

// --- A. Feltöltés ---
Console.WriteLine("A. Files API: feltöltés");
FileMetadata csv = await UploadAsync(csvPath, "text/csv");
Console.WriteLine($"   {csv.ID}  {csv.Filename}  {csv.MimeType}  {csv.SizeBytes} bájt  letölthető: {csv.Downloadable}");
Console.WriteLine();

// --- B. Elemzés kódfuttatással ---
Console.WriteLine("B. Churn-elemzés kódfuttatással (a lecke promptja)");
List<MessageParam> messages = [];
ClaudeChat.AddUserMessage(messages,
[
    new TextBlockParam
    {
        Text = """
            Run a detailed analysis to determine major drivers of churn.
            Your final output should include at least one detailed plot summarizing your findings.
            """,
    },
    new ContainerUploadBlockParam { FileID = csv.ID },
]);
List<ToolUnion> tools = [new ToolUnion(new CodeExecutionTool20250825())];

string? containerId = null;
List<string> generatedFileIds = [];
int codeRuns = 0;
for (int request = 1; request <= 10; request++)
{
    MessageCreateParams parameters = new() { Model = Model, MaxTokens = 16000, Messages = messages, Tools = tools };
    // A pause_turn utáni folytatás ugyanabban a konténerben fut, különben elvesznének a korábbi lépések fájljai.
    if (containerId is not null)
        parameters = parameters with { Container = containerId };

    Message response = await client.Messages.Create(parameters);
    containerId = response.Container?.ID ?? containerId;
    Track(response.Usage);
    Console.WriteLine($"   --- {request}. kérés: {response.StopReason}, konténer {containerId}, lejár {response.Container?.ExpiresAt:HH:mm:ss}");

    foreach (ContentBlock block in response.Content)
    {
        if (block.TryPickText(out TextBlock? text))
            Console.WriteLine($"   [szöveg] {text.Text.Trim().ReplaceLineEndings("\n            ")}");
        else if (block.TryPickServerToolUse(out ServerToolUseBlock? use))
        {
            codeRuns++;
            Console.WriteLine($"   [{use.Name}] {Shorten(DescribeInput(use.Input), 300)}");
        }
        else if (block.TryPickBashCodeExecutionToolResult(out BashCodeExecutionToolResultBlock? bash))
        {
            if (bash.Content.TryPickBashCodeExecutionResultBlock(out BashCodeExecutionResultBlock? result))
            {
                List<string> fileIds = result.Content.Select(output => output.FileID).ToList();
                generatedFileIds.AddRange(fileIds);
                string files = fileIds.Count > 0 ? $", fájlok: {string.Join(", ", fileIds)}" : "";
                Console.WriteLine($"      → kilépési kód {result.ReturnCode}{files}");
                if (result.Stdout.Length > 0)
                    Console.WriteLine($"      stdout: {Shorten(result.Stdout, 500)}");
                if (result.Stderr.Length > 0)
                    Console.WriteLine($"      stderr: {Shorten(result.Stderr, 300)}");
            }
            else
                Console.WriteLine($"      → hiba: {bash.Content}");
        }
        else if (block.TryPickTextEditorCodeExecutionToolResult(out TextEditorCodeExecutionToolResultBlock? editor))
            Console.WriteLine($"      → fájlművelet kész: {Shorten(editor.Content.Json.ToString(), 150)}");
        else if (block.TryPickThinking(out _))
            Console.WriteLine("   [gondolkodás]");
    }

    ClaudeChat.AddAssistantMessage(messages, response);
    if (response.StopReason != StopReason.PauseTurn)
        break;
}
Console.WriteLine($"   Kódfuttatások: {codeRuns}, létrehozott fájlok: {generatedFileIds.Count}");
Console.WriteLine();

// --- C. Letöltés ---
Console.WriteLine("C. A létrehozott fájlok letöltése");
foreach (string fileId in generatedFileIds.Distinct())
{
    createdFileIds.Add(fileId);
    FileMetadata metadata = await client.Files.RetrieveMetadata(fileId);
    string target = Path.Combine(outputDirectory, Path.GetFileName(metadata.Filename));
    await using (Stream source = await (await client.Files.Download(fileId)).ReadAsStream())
    await using (FileStream destination = File.Create(target))
        await source.CopyToAsync(destination);
    Console.WriteLine($"   {fileId}  {metadata.Filename}  {metadata.MimeType}  {metadata.SizeBytes} bájt → {target}");
}
Console.WriteLine();

// --- D. Saját ellenőrzés ---
Console.WriteLine("D. Ellenőrzés C#-ban (ugyanabból a CSV-ből)");
string[] header = File.ReadLines(csvPath).First().Split(',');
List<string[]> rows = File.ReadLines(csvPath).Skip(1).Where(line => line.Length > 0).Select(line => line.Split(',')).ToList();
int Col(string name) => Array.IndexOf(header, name);
bool Churned(string[] row) => row[Col("Churned")] == "1";
Console.WriteLine($"   Felhasználók: {rows.Count}, lemorzsolódás: {rows.Count(Churned) * 100.0 / rows.Count:0.0}%");
void ChurnBy(string label, Func<string[], string> key)
{
    var groups = rows.GroupBy(key).OrderBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => $"{g.Key}: {g.Count(Churned) * 100.0 / g.Count():0}% (n={g.Count()})");
    Console.WriteLine($"   {label}: {string.Join(" | ", groups)}");
}
ChurnBy("Előfizetés", row => row[Col("SubscriptionTier")]);
ChurnBy("Ügyfélszolgálati kapcsolat/év", row => int.Parse(row[Col("CustomerServiceInteractionsLastYear")]) switch
{
    <= 1 => "0-1",
    <= 3 => "2-3",
    <= 5 => "4-5",
    _ => "6+",
});
ChurnBy("Nézési óra/hó", row => double.Parse(row[Col("TotalViewingHoursLastMonth")], CultureInfo.InvariantCulture) switch
{
    < 20 => "a: <20",
    < 40 => "b: 20-40",
    < 60 => "c: 40-60",
    _ => "d: 60+",
});
ChurnBy("Kedvenc műfaj", row => row[Col("TopGenre")]);
Console.WriteLine();

// --- E. Fájlhivatkozás ---
Console.WriteLine("E. Az earth.pdf file_id-val (base64 helyett)");
FileMetadata pdf = await UploadAsync(Path.Combine(AppContext.BaseDirectory, "earth.pdf"), "application/pdf");
Console.WriteLine($"   feltöltve: {pdf.ID}  {pdf.SizeBytes} bájt");
List<MessageParam> pdfMessages = [];
ClaudeChat.AddUserMessage(pdfMessages,
[
    new DocumentBlockParam { Source = new FileDocumentSource { FileID = pdf.ID } },
    new TextBlockParam { Text = "Summarize the document in one sentence" },
]);
Message pdfResponse = await client.Messages.Create(new MessageCreateParams { Model = Model, MaxTokens = 2000, Messages = pdfMessages });
Track(pdfResponse.Usage);
Console.WriteLine($"   input token: {pdfResponse.Usage.InputTokens} (a 41. leckében base64-gyel: 10829 + a kérdés)");
Console.WriteLine($"   {ClaudeChat.TextFromMessage(pdfResponse)}");
Console.WriteLine();

// --- F. Takarítás ---
Console.WriteLine("F. Takarítás: a futás fájljainak törlése");
foreach (string fileId in createdFileIds)
{
    await client.Files.Delete(fileId);
    Console.WriteLine($"   törölve: {fileId}");
}
Console.WriteLine();

decimal cost = (inputTokens * 0.10m + cacheWrite * 0.125m + cacheRead * 0.01m + outputTokens * 0.50m) / 1_000_000;
Console.WriteLine($"Tokenek: input {inputTokens}, írás {cacheWrite}, olvasás {cacheRead}, output {outputTokens} → {cost * 100:0.00} cent (a konténeridő nélkül)");

Console.ReadLine();

async Task<FileMetadata> UploadAsync(string path, string contentType)
{
    await using FileStream stream = File.OpenRead(path);
    FileMetadata metadata = await client.Files.Upload(new FileUploadParams
    {
        File = new BinaryContent { Stream = stream, FileName = Path.GetFileName(path), ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType) },
    });
    createdFileIds.Add(metadata.ID);
    return metadata;
}

void Track(Usage usage)
{
    inputTokens += usage.InputTokens;
    outputTokens += usage.OutputTokens;
    cacheWrite += usage.CacheCreationInputTokens ?? 0;
    cacheRead += usage.CacheReadInputTokens ?? 0;
}

static string DescribeInput(IReadOnlyDictionary<string, JsonElement> input) =>
    input.TryGetValue("command", out JsonElement command) && command.ValueKind == JsonValueKind.String
        ? (input.TryGetValue("path", out JsonElement path) ? $"{command.GetString()} {path.GetString()}" : command.GetString()!)
        : JsonSerializer.Serialize(input);

static string Shorten(string text, int max)
{
    string flat = text.Trim().ReplaceLineEndings(" ⏎ ");
    return flat.Length <= max ? flat : flat[..(max - 3)] + "...";
}
