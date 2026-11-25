using System.Globalization;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 41. lecke: PDF support – PDF-dokumentum küldése Claude-nak.
// A. A lecke példája: a PDF összefoglalása egy mondatban.
// B. Mennyibe kerül a PDF? Tokenszámlálás: PDF-blokk vs. ugyanannak a PDF-nek a kinyert szövege (pdftotext).
// C. Mit lát Claude a PDF-ben? Kérdések szövegre, táblázatra, képre és szerkezetre – PDF-fel és csak szöveggel.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat chat = new(client);
const string Model = "claude-haiku-5-5";

string pdfBase64 = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "earth.pdf")));
string pdfText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "earth.txt"));

// --- A. A lecke példája ---
Console.WriteLine("A. Összefoglalás egy mondatban (a lecke promptja)");
Console.WriteLine("   " + await AskAsync(PdfBlock(), "Summarize the document in one sentence"));
Console.WriteLine();

// --- B. Tokenköltség ---
Console.WriteLine("B. Tokenköltség (count_tokens: dokumentum + kérdés mínusz csak a kérdés)");
long questionOnly = await CountAsync([new TextBlockParam { Text = "Summarize the document in one sentence" }]);
long pdfTokens = await CountAsync([PdfBlock(), new TextBlockParam { Text = "Summarize the document in one sentence" }]) - questionOnly;
long textTokens = await CountAsync([TextBlock(), new TextBlockParam { Text = "Summarize the document in one sentence" }]) - questionOnly;
Console.WriteLine($"   PDF (4 oldal, {pdfBase64.Length / 1024} KB base64): {pdfTokens,6} token  ({pdfTokens / 4} token/oldal)");
Console.WriteLine($"   Kinyert szöveg ({pdfText.Length} karakter):     {textTokens,6} token");
Console.WriteLine($"   A különbség (az oldalképek ára):          {pdfTokens - textTokens,6} token  ({(pdfTokens - textTokens) / 4} token/oldal)");
Console.WriteLine();

// --- C. Kérdések ---
// Minden kérdésre ismert a válasz a PDF-ből; a „Kulcs” alapján a program maga ellenőriz, ahol lehet.
(string Kind, string Question, string[] Keys)[] questions =
[
    ("szöveg", "What percentage of Earth's crust is covered by the ocean?", ["70.8"]),
    ("táblázat", "According to the infobox, what is Earth's mean radius?", ["6371", "6 371", "6,371"]),
    ("táblázat", "According to the infobox, what percentage of the atmosphere by volume is argon?", ["0.934"]),
    ("kép", "Which two astronomical symbols are shown for Earth in the infobox? Describe how each looks.", ["⊕", "♁", "cross"]),
    ("kép", "What are the dominant colors of the illustration on the last page?", ["red", "orange"]),
    ("szerkezet", "On which page of the document does the 'Natural history' section begin?", ["4", "four", "fourth"]),
    ("nincs benne", "What is the population of Earth according to the document?", []),
];

const string SystemPrompt = "Answer in one or two short sentences, using only the provided document. If the document does not contain the answer, say so.";

Console.WriteLine("C. Kérdések a dokumentumról (PDF-blokk vs. csak a kinyert szöveg)");
foreach ((string kind, string question, string[] keys) in questions)
{
    string pdfAnswer = await AskAsync(PdfBlock(), question, SystemPrompt);
    string textAnswer = await AskAsync(TextBlock(), question, SystemPrompt);
    Console.WriteLine($"   [{kind}] {question}");
    Console.WriteLine($"      PDF   {Check(pdfAnswer, keys)} {pdfAnswer}");
    Console.WriteLine($"      szöveg {Check(textAnswer, keys)} {textAnswer}");
}
Console.WriteLine();

decimal cost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
Console.WriteLine($"Összesen: {chat.InputTokens} input / {chat.OutputTokens} output token, {cost * 100:0.00} cent");

Console.ReadLine();

DocumentBlockParam PdfBlock() => new() { Source = new Base64PdfSource { Data = pdfBase64 } };

DocumentBlockParam TextBlock() => new() { Source = new PlainTextSource { Data = pdfText } };

async Task<string> AskAsync(DocumentBlockParam document, string prompt, string? system = null)
{
    List<MessageParam> messages = [];
    // A lecke sorrendje: előbb a dokumentum, utána a kérdés.
    ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = prompt }]);
    Message response = await chat.CreateAsync(messages, system: system);
    return ClaudeChat.TextFromMessage(response).ReplaceLineEndings(" ").Trim();
}

async Task<long> CountAsync(List<ContentBlockParam> content) =>
    (await client.Messages.CountTokens(new MessageCountTokensParams
    {
        Model = Model,
        Messages = [new UserMessageParam { Content = content }],
    })).InputTokens;

// ✓: a válasz tartalmazza valamelyik kulcsot; ✗: nem; ·: nincs gépi kulcs, kézzel értékelem.
static string Check(string answer, string[] keys) =>
    keys.Length == 0 ? "·" : keys.Any(k => answer.Contains(k, StringComparison.OrdinalIgnoreCase)) ? "✓" : "✗";
