using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 42. lecke: Citations – forrásmegjelölés a dokumentumokból.
// A. A lecke példája: PDF citations-szel, a válasz [n] jelölőkkel és lábjegyzetekkel (oldalszám + idézett szöveg).
// B. Ugyanez sima szöveggel: karakterpozíciók, és gépi ellenőrzés, hogy a megadott szakasz tényleg az idézett szöveg-e.
// C. Magyar kérdés az infobox adataira: milyen nyelvű az idézet, és honnan idéz?
// D. Olyan kérdés, amire a dokumentumban nincs válasz: van-e idézet?
// E. Mennyibe kerül a citations bekapcsolása? (tokenszámlálás)

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat chat = new(client);
const string Model = "claude-haiku-5-5";

string pdfBase64 = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "earth.pdf")));
string pdfText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "earth.txt"));
string normalizedText = Normalize(pdfText);

const string AtmosphereQuestion = "How did Earth's atmosphere and oceans form?";

// --- A. PDF ---
Console.WriteLine($"A. PDF + citations: „{AtmosphereQuestion}”");
await AskAndShowAsync(PdfBlock(citations: true), AtmosphereQuestion);

// --- B. Sima szöveg ---
Console.WriteLine($"B. Sima szöveg + citations: „{AtmosphereQuestion}”");
await AskAndShowAsync(TextBlock(citations: true), AtmosphereQuestion);

// --- C. Magyar kérdés ---
const string HungarianQuestion = "Mekkora a Föld átlagos sugara és a felszíni gravitációja, és mekkora része óceán?";
Console.WriteLine($"C. PDF + citations, magyar kérdés: „{HungarianQuestion}”");
await AskAndShowAsync(PdfBlock(citations: true), HungarianQuestion);

// --- D. Nincs a dokumentumban ---
const string MissingQuestion = "What is the current human population of Earth?";
Console.WriteLine($"D. PDF + citations, a dokumentumban nem szereplő adat: „{MissingQuestion}”");
await AskAndShowAsync(PdfBlock(citations: true), MissingQuestion);

// --- E. Tokenköltség ---
Console.WriteLine("E. Tokenköltség (count_tokens, a teljes kérés)");
foreach ((string name, Func<bool, DocumentBlockParam> block) in new (string, Func<bool, DocumentBlockParam>)[] { ("PDF", PdfBlock), ("sima szöveg", TextBlock) })
{
    long off = await CountAsync(block(false));
    long on = await CountAsync(block(true));
    Console.WriteLine($"   {name,-12} citations nélkül {off,6}, citations-szel {on,6}  (+{on - off})");
}
Console.WriteLine();

decimal cost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
Console.WriteLine($"Összesen: {chat.InputTokens} input / {chat.OutputTokens} output token, {cost * 100:0.00} cent");

Console.ReadLine();

DocumentBlockParam PdfBlock(bool citations) => new()
{
    Source = new Base64PdfSource { Data = pdfBase64 },
    Title = "earth.pdf",
    Citations = new CitationsConfigParam { Enabled = citations },
};

DocumentBlockParam TextBlock(bool citations) => new()
{
    Source = new PlainTextSource { Data = pdfText },
    Title = "earth_article",
    Citations = new CitationsConfigParam { Enabled = citations },
};

// A válasz kiírása „felhasználói felület” módra: a szöveg [n] jelölőkkel, alatta a lábjegyzetek.
async Task AskAndShowAsync(DocumentBlockParam document, string question)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, [document, new TextBlockParam { Text = question }]);
    Message response = await chat.CreateAsync(messages);

    StringBuilder answer = new();
    List<string> footnotes = [];
    int textBlocks = 0, verified = 0;
    foreach (ContentBlock block in response.Content)
    {
        if (!block.TryPickText(out TextBlock? text))
            continue;
        textBlocks++;
        answer.Append(text.Text);
        foreach (TextCitation citation in text.Citations ?? [])
        {
            (string where, string cited, bool ok) = Describe(citation);
            if (ok)
                verified++;
            footnotes.Add($"[{footnotes.Count + 1}] {where}, {(ok ? "✓" : "✗")} „{Shorten(cited)}”");
            answer.Append($"[{footnotes.Count}]");
        }
    }

    Console.WriteLine("   " + answer.ToString().ReplaceLineEndings("\n   "));
    foreach (string footnote in footnotes)
        Console.WriteLine("      " + footnote);
    Console.WriteLine($"   {textBlocks} szövegblokk, {footnotes.Count} idézet, ebből {verified} szó szerint megtalálható a dokumentumban");
    Console.WriteLine();
}

// Hol van az idézet, mi az idézett szöveg, és tényleg benne van-e a dokumentumban?
(string Where, string Cited, bool Ok) Describe(TextCitation citation)
{
    if (citation.TryPickCitationPageLocation(out CitationPageLocation? page))
    {
        string pages = page.EndPageNumber - 1 > page.StartPageNumber
            ? $"{page.StartPageNumber}–{page.EndPageNumber - 1}. oldal"
            : $"{page.StartPageNumber}. oldal";
        // A PDF-nél a pdftotext-tel kinyert szövegben keresem (a sortörések és szóközök normalizálva).
        // Ha egyben nincs meg (a két szövegkinyerés más sorrendben olvashatja a hasábokat), soronként nézem.
        bool whole = normalizedText.Contains(Normalize(page.CitedText));
        string[] lines = page.CitedText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int found = lines.Count(line => normalizedText.Contains(Normalize(line)));
        string match = whole ? "egyben" : $"soronként {found}/{lines.Length}";
        return ($"#{page.DocumentIndex} {page.DocumentTitle}, {pages}, {page.CitedText.Length} kar., {match}", page.CitedText, whole);
    }
    if (citation.TryPickCitationCharLocation(out CitationCharLocation? chars))
    {
        // Sima szövegnél a karakterpozíció pontosan ellenőrizhető.
        int start = (int)chars.StartCharIndex, end = (int)chars.EndCharIndex;
        bool exact = end <= pdfText.Length && pdfText[start..end] == chars.CitedText;
        return ($"#{chars.DocumentIndex} {chars.DocumentTitle}, {start}–{end}. karakter", chars.CitedText, exact);
    }
    return ("ismeretlen idézettípus", citation.ToString() ?? "", false);
}

async Task<long> CountAsync(DocumentBlockParam document) =>
    (await client.Messages.CountTokens(new MessageCountTokensParams
    {
        Model = Model,
        Messages = [new UserMessageParam { Content = new List<ContentBlockParam> { document, new TextBlockParam { Text = AtmosphereQuestion } } }],
    })).InputTokens;

static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();

static string Shorten(string text)
{
    string flat = Normalize(text);
    return flat.Length <= 110 ? flat : flat[..107] + "...";
}
