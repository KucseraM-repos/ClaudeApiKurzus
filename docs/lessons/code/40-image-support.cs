using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 40. lecke: Image support – képek küldése Claude-nak.
// A. Mennyi tokenbe kerül egy kép? A lecke képlete (⌈szélesség/28⌉ × ⌈magasság/28⌉) a tokenszámláló végponttal összevetve.
// B. A lecke valós példája: tűzkockázat-értékelés 7 műholdképen, egyszerű prompttal és a lecke lépésenkénti promptjával.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat chat = new(client);
const string Model = "claude-haiku-5-5";

string imagesDirectory = Path.Combine(AppContext.BaseDirectory, "images");
string[] imagePaths = Directory.GetFiles(imagesDirectory, "*.png").Order().ToArray();

// --- A. Tokenköltség ---
Console.WriteLine("A. Képek tokenköltsége (count_tokens: kép + szöveg mínusz csak szöveg)");
long textOnly = (await client.Messages.CountTokens(new MessageCountTokensParams
{
    Model = Model,
    Messages = [new UserMessageParam { Content = "Mit látsz a képen?" }],
})).InputTokens;

Console.WriteLine($"   {"Kép",-10} {"méret",11} {"base64",9} {"képlet",7} {"mért",6}");
foreach (string path in imagePaths)
{
    (int width, int height) = PngSize(path);
    string base64 = Convert.ToBase64String(File.ReadAllBytes(path));
    long withImage = (await client.Messages.CountTokens(new MessageCountTokensParams
    {
        Model = Model,
        Messages = [new UserMessageParam { Content = new List<ContentBlockParam> { ImageBlock(base64), new TextBlockParam { Text = "Mit látsz a képen?" } } }],
    })).InputTokens;
    int formula = (int)(Math.Ceiling(width / 28.0) * Math.Ceiling(height / 28.0));
    Console.WriteLine($"   {Path.GetFileName(path),-10} {width + "×" + height,11} {base64.Length / 1024 + " KB",9} {formula,7} {withImage - textOnly,6}");
}
Console.WriteLine();

// --- B. Tűzkockázat-értékelés ---
const string SimplePrompt = "Adj tűzkockázati értékelést (1–4) a műholdképen látható ingatlanra. A válasz utolsó sora csak a szám legyen.";
const string DetailedPrompt = """
    Analyze the attached satellite image of a property with these specific steps:

    1. Residence identification: Locate the primary residence on the property by looking for:
       - The largest roofed structure
       - Typical residential features (driveway connection, regular geometry)
       - Distinction from other structures (garages, sheds, pools)

    2. Tree overhang analysis: Examine all trees near the primary residence:
       - Identify any trees whose canopy extends directly over any portion of the roof
       - Estimate the percentage of roof covered by overhanging branches (0-25%, 25-50%, 50-75%, 75%+)
       - Note particularly dense areas of overhang

    3. Fire risk assessment: For any overhanging trees, evaluate:
       - Potential wildfire vulnerability (ember catch points, continuous fuel paths to structure)
       - Proximity to chimneys, vents, or other roof openings if visible
       - Areas where branches create a "bridge" between wildland vegetation and the structure

    4. Defensible space identification: Assess the property's overall vegetative structure:
       - Identify if trees connect to form a continuous canopy over or near the home
       - Note any obvious fuel ladders (vegetation that can carry fire from ground to tree to roof)

    5. Fire risk rating: Based on your analysis, assign a Fire Risk Rating from 1-4:
       - Rating 1 (Low Risk): No tree branches overhanging the roof, good defensible space around the home
       - Rating 2 (Moderate Risk): Minimal overhang (<25% of roof), some separation between tree canopies
       - Rating 3 (High Risk): Significant overhang (25-50% of roof), connected tree canopies, multiple vulnerability points
       - Rating 4 (Severe Risk): Extensive overhang (>50% of roof), dense vegetation against structure

    For each item above (1-5), write one sentence summarizing your findings, with your final response being the numerical rating.
    """;

// Saját, szemmel végzett becslésem három képre (nem hivatalos „helyes válasz”, csak viszonyítás).
Dictionary<string, int> myEstimate = new() { ["prop1.png"] = 4, ["prop4.png"] = 1, ["prop6.png"] = 3 };

Console.WriteLine("B. Tűzkockázat (1–4): egyszerű prompt 1×, a lecke lépésenkénti promptja 2×");
Console.WriteLine($"   {"Kép",-10} {"egyszerű",9} {"lépésenkénti",13} {"saját becslés",14}");
string? sampleAnswer = null;
foreach (string path in imagePaths)
{
    string base64 = Convert.ToBase64String(File.ReadAllBytes(path));
    int? simple = await RateAsync(base64, SimplePrompt);
    List<int?> detailed = [];
    for (int run = 0; run < 2; run++)
    {
        string answer = await AskAsync(base64, DetailedPrompt);
        detailed.Add(LastRating(answer));
        if (Path.GetFileName(path) == "prop6.png" && run == 0)
            sampleAnswer = answer;
    }
    string mine = myEstimate.TryGetValue(Path.GetFileName(path), out int estimate) ? estimate.ToString() : "–";
    Console.WriteLine($"   {Path.GetFileName(path),-10} {Show(simple),9} {string.Join(" / ", detailed.Select(Show)),13} {mine,14}");
}
Console.WriteLine();
Console.WriteLine("A lépésenkénti prompt egy teljes válasza (prop6.png):");
Console.WriteLine(sampleAnswer);
Console.WriteLine();

decimal cost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
Console.WriteLine($"Összesen: {chat.InputTokens} input / {chat.OutputTokens} output token, {cost * 100:0.00} cent");

Console.ReadLine();

async Task<string> AskAsync(string base64, string prompt)
{
    List<MessageParam> messages = [];
    // A lecke sorrendje: előbb a kép, utána a szöveg.
    ClaudeChat.AddUserMessage(messages, [ImageBlock(base64), new TextBlockParam { Text = prompt }]);
    Message response = await chat.CreateAsync(messages);
    return ClaudeChat.TextFromMessage(response);
}

async Task<int?> RateAsync(string base64, string prompt) => LastRating(await AskAsync(base64, prompt));

static ImageBlockParam ImageBlock(string base64) => new()
{
    Source = new Base64ImageSource { Data = base64, MediaType = MediaType.ImagePng },
};

// A válasz utolsó 1–4 közötti száma (a lecke szerint a végső válasz maga az értékelés).
static int? LastRating(string answer)
{
    MatchCollection matches = Regex.Matches(answer, @"\b([1-4])\b");
    return matches.Count > 0 ? int.Parse(matches[^1].Groups[1].Value) : null;
}

static string Show(int? rating) => rating?.ToString() ?? "?";

// A PNG IHDR blokkjából: szélesség és magasság (big-endian, a 16. és 20. bájttól).
static (int Width, int Height) PngSize(string path)
{
    byte[] header = new byte[24];
    using FileStream stream = File.OpenRead(path);
    stream.ReadExactly(header);
    return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)));
}
