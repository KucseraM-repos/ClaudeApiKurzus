using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 63. lecke: Chaining workflows – a „hosszú prompt probléma” és a kétlépéses lánc.
// Egy magyar szakcikk sok, kóddal ellenőrizhető megkötéssel. Témánként három eredmény:
//   1.  egyetlen hosszú prompt (a lánc első lépése, a lecke szerint „elfogadjuk, hogy nem tökéletes”);
//   2B. második lépés: a lecke mintájára általános javítási lépéssor, az összes megkötéssel;
//   2C. második lépés kódos feldolgozással a lépések között: csak a kód által talált hibák, konkrétan megnevezve
//       (ha nincs hiba, a lépés elmarad).

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
ClaudeChat writer = new(client), reviserB = new(client), reviserC = new(client);
const int Repetitions = 2;
const int MinWords = 280, MaxWords = 350, Headings = 3, MaxSentences = 3;

// A tiltott szavak a Haiku magyar szövegeinek jellemző fordulatai; töredékkel is egyeznek (pl. forradalm → forradalmi).
string[] bannedPhrases = ["kulcsfontosságú", "napjainkban", "forradalm", "izgalmas", "elengedhetetlen", "rendkívül", "számos", "nem csupán", "összességében", "mai világban"];

string[] topics =
[
    "Hogyan működik a hőszivattyú?",
    "Az SSD és a HDD közti különbségek",
    "Mire jó a git rebase, és mikor kerüljük?",
    "Az indexek szerepe a relációs adatbázisokban",
    "A HTTPS és a TLS-kézfogás működése",
];

string constraintsText = $"""
    - Ne utalj arra, hogy a szöveget MI, nyelvi modell vagy asszisztens írta.
    - Ne használj emojit.
    - Ne használj felkiáltójelet.
    - Ne használj félkövér vagy dőlt kiemelést (** vagy *).
    - Ne használj felsorolást vagy számozott listát; mindent folyó szövegben írj.
    - Egy darab főcím legyen (# kezdetű sor), és pontosan {Headings} alcím (## kezdetű sorok).
    - A cikk hossza {MinWords}–{MaxWords} szó legyen, a címekkel együtt.
    - Egy bekezdés legfeljebb {MaxSentences} mondatból álljon.
    - Kerüld ezeket a kifejezéseket: {string.Join(", ", bannedPhrases.Select(p => $"„{p}…”"))}.
    - Szakmai, tárgyilagos hangnemben írj, kerüld a közhelyeket és a túl laza fogalmazást.
    """;

Console.WriteLine($"63. lecke: chaining workflow – {topics.Length} téma × {Repetitions} ismétlés");
Console.WriteLine("Hibák (megsértett megkötések) cikkenként: 1 = csak a hosszú prompt, 2B = + általános javítás, 2C = + a kód által talált hibák célzott javítása");

List<ArticleRecord> records = [];
for (int rep = 1; rep <= Repetitions; rep++)
{
    Console.WriteLine();
    Console.WriteLine($"=== {rep}. ismétlés ===");
    foreach (string topic in topics)
    {
        // 1. lépés: a hosszú prompt.
        string draft = await AskAsync(writer, $"""
            Írj egy rövid szakcikket fejlesztőknek és műszaki érdeklődésű olvasóknak a következő témáról: {topic}

            A cikk magyarázza el a működést egy konkrét példán keresztül, és térjen ki a gyakorlati következményekre is.
            Markdown formátumban írj. Csak a cikket add vissza, előszó és utószó nélkül.

            Megkötések:
            {constraintsText}
            """);
        List<string> draftIssues = Check(draft);

        // 2B. lépés: a lecke általános javítási lépéssora, minden megkötéssel.
        string revisedB = await AskAsync(reviserB, $"""
            Javítsd át az alább megadott cikket. A javításhoz kövesd ezeket a lépéseket:
            1. Keresd meg és töröld azokat a részeket, amelyek MI-t, nyelvi modellt vagy asszisztenst neveznek meg szerzőként.
            2. Keresd meg és töröld az összes emojit, felkiáltójelet, félkövér és dőlt kiemelést.
            3. A felsorolásokat és számozott listákat írd át folyó szöveggé.
            4. Ellenőrizd, hogy egy főcím (#) és pontosan {Headings} alcím (##) van-e; ha nem, javítsd.
            5. Ellenőrizd a hosszt: {MinWords}–{MaxWords} szó a címekkel együtt; ha nem fér bele, rövidíts vagy bővíts.
            6. Ahol egy bekezdés {MaxSentences} mondatnál hosszabb, bontsd fel vagy tömörítsd.
            7. Cseréld le ezeket a kifejezéseket: {string.Join(", ", bannedPhrases.Select(p => $"„{p}…”"))}.
            8. A közhelyes vagy túl laza fogalmazást cseréld olyanra, amilyet egy műszaki író írna.

            Csak a javított cikket add vissza, megjegyzés nélkül.

            <cikk>
            {draft}
            </cikk>
            """);
        List<string> issuesB = Check(revisedB);

        // 2C. lépés: kódos feldolgozás a két lépés között – csak a ténylegesen talált hibák mennek tovább.
        string revisedC = draft;
        List<string> issuesC = draftIssues;
        if (draftIssues.Count > 0)
        {
            revisedC = await AskAsync(reviserC, $"""
                Az alábbi cikkben egy automatikus ellenőrzés pontosan ezeket a hibákat találta:
                {string.Join("\n", draftIssues.Select(i => "- " + i))}

                Javítsd ki az összes felsorolt hibát úgy, hogy közben ne keletkezzen új hiba. Ami nem hibás, azt hagyd változatlanul.
                A teljes cikkre ezek a szabályok érvényesek:
                {constraintsText}

                Csak a javított cikket add vissza, megjegyzés nélkül.

                <cikk>
                {draft}
                </cikk>
                """);
            issuesC = Check(revisedC);
        }

        records.Add(new ArticleRecord(rep, topic, draft, draftIssues, revisedB, issuesB, revisedC, issuesC));
        Console.WriteLine($"  {Shorten(topic, 44),-44} 1: {draftIssues.Count,2} ({WordCount(draft)} szó)   2B: {issuesB.Count,2} ({WordCount(revisedB)} szó)   2C: {issuesC.Count,2} ({WordCount(revisedC)} szó)");
        if (rep == 1 && topic == topics[0])
        {
            Console.WriteLine("    Az 1. lépés hibái:");
            draftIssues.ForEach(i => Console.WriteLine($"      - {i}"));
            Console.WriteLine("    2B után megmaradt vagy új hibák:");
            issuesB.ForEach(i => Console.WriteLine($"      - {i}"));
            Console.WriteLine("    2C után megmaradt vagy új hibák:");
            issuesC.ForEach(i => Console.WriteLine($"      - {i}"));
        }
    }
}

// --- Összesítés ---
Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine($"{"",-4}{"hibátlan cikk",15}{"összes hiba",13}");
Console.WriteLine($"{"1",-4}{$"{records.Count(r => r.DraftIssues.Count == 0)}/{records.Count}",15}{records.Sum(r => r.DraftIssues.Count),13}");
Console.WriteLine($"{"2B",-4}{$"{records.Count(r => r.IssuesB.Count == 0)}/{records.Count}",15}{records.Sum(r => r.IssuesB.Count),13}");
Console.WriteLine($"{"2C",-4}{$"{records.Count(r => r.IssuesC.Count == 0)}/{records.Count}",15}{records.Sum(r => r.IssuesC.Count),13}");

Console.WriteLine();
Console.WriteLine("Hibák típusonként (1 / 2B / 2C):");
foreach (string kind in records.SelectMany(r => r.DraftIssues.Concat(r.IssuesB).Concat(r.IssuesC)).Select(Kind).Distinct().Order())
    Console.WriteLine($"  {kind,-22} {Count(r => r.DraftIssues, kind),3} / {Count(r => r.IssuesB, kind),3} / {Count(r => r.IssuesC, kind),3}");

Console.WriteLine();
PrintCost("1. lépés (író) ", writer);
PrintCost("2B (általános) ", reviserB);
PrintCost("2C (célzott)   ", reviserC);
Console.WriteLine($"2C lépés lefutott: {records.Count(r => r.DraftIssues.Count > 0)}/{records.Count} cikknél (hibátlan vázlatnál elmarad).");

string resultsPath = Path.Combine(AppContext.BaseDirectory, "chaining-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(records, new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
}));
Console.WriteLine($"A cikkek és hibák JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- A kódos ellenőrzés: minden hiba „típus: részletek” alakú, hogy a 2C-ben konkrét javítási utasítás legyen belőle ---
List<string> Check(string article)
{
    List<string> issues = [];
    string[] lines = article.ReplaceLineEndings("\n").Split('\n');

    // Az AI/MI rövidítés kis- és nagybetűre érzékeny, különben a „mi” kérdőszó is egyezne.
    if (Regex.IsMatch(article, @"(?-i:\b(AI|MI)\b)|mesterséges intelligencia|nyelvi modell|asszisztens", RegexOptions.IgnoreCase))
        issues.Add("MI-szerzőség: a szöveg MI-t, nyelvi modellt vagy asszisztenst említ.");

    int emojis = article.EnumerateRunes().Count(r => r.Value > 0x2000 && Rune.GetUnicodeCategory(r) == UnicodeCategory.OtherSymbol);
    if (emojis > 0)
        issues.Add($"emoji: {emojis} darab emoji van a szövegben.");

    int exclamations = article.Count(c => c == '!');
    if (exclamations > 0)
        issues.Add($"felkiáltójel: {exclamations} darab felkiáltójel van a szövegben.");

    if (Regex.IsMatch(article, @"\*\*|(?<![\*\w])\*(?=\S)[^*\n]+\*(?!\*)"))
        issues.Add("kiemelés: félkövér vagy dőlt kiemelés (* vagy **) van a szövegben.");

    int listLines = lines.Count(l => Regex.IsMatch(l, @"^\s*([-*+]|\d+[.)])\s+"));
    if (listLines > 0)
        issues.Add($"felsorolás: {listLines} felsorolás- vagy listasor van, folyó szöveg kell.");

    int titles = lines.Count(l => Regex.IsMatch(l, @"^#\s"));
    int subheadings = lines.Count(l => Regex.IsMatch(l, @"^##\s"));
    if (titles != 1 || subheadings != Headings)
        issues.Add($"címek: {titles} főcím és {subheadings} alcím van; 1 főcím és pontosan {Headings} alcím kell.");

    int words = WordCount(article);
    if (words is < MinWords or > MaxWords)
        issues.Add($"hossz: a cikk {words} szó; {MinWords}–{MaxWords} szó kell.");

    string[] paragraphs = Regex.Split(article.ReplaceLineEndings("\n").Trim(), @"\n\s*\n")
        .Where(p => !p.TrimStart().StartsWith('#'))
        .ToArray();
    for (int i = 0; i < paragraphs.Length; i++)
    {
        int sentences = Regex.Split(paragraphs[i].Trim(), @"(?<=[.!?…])\s+(?=[A-ZÁÉÍÓÖŐÚÜŰ„])").Length;
        if (sentences > MaxSentences)
            issues.Add($"bekezdéshossz: a(z) {i + 1}. bekezdés („{Shorten(paragraphs[i], 40)}”) {sentences} mondatból áll; legfeljebb {MaxSentences} lehet.");
    }

    foreach (string phrase in bannedPhrases)
    {
        int count = Regex.Matches(article, Regex.Escape(phrase), RegexOptions.IgnoreCase).Count;
        if (count > 0)
            issues.Add($"tiltott kifejezés: „{phrase}…” {count}× szerepel.");
    }

    return issues;
}

async Task<string> AskAsync(ClaudeChat chat, string prompt)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);
    ChatResponse response = await chat.SendAsync(messages, maxTokens: 16000);
    if (response.Truncated)
        throw new InvalidOperationException("A válasz csonka (MaxTokens).");
    return response.Text.Trim();
}

int Count(Func<ArticleRecord, List<string>> pick, string kind) => records.Sum(r => pick(r).Count(i => Kind(i) == kind));

static string Kind(string issue) => issue[..issue.IndexOf(':')];

// A címek # jelei nem szavak; minden más szóközzel elválasztott egység igen.
static int WordCount(string text) => Regex.Matches(text, @"\S+").Count(m => !Regex.IsMatch(m.Value, @"^#+$"));

static string Shorten(string text, int max)
{
    string flat = Regex.Replace(text.Trim(), @"\s+", " ");
    return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
}

static void PrintCost(string role, ClaudeChat chat)
{
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{role}: {chat.InputTokens,6} input + {chat.OutputTokens,6} output token, {cost * 100:0.00} cent");
}

/// <summary>Egy téma egy ismétlése: a vázlat és a két javított változat, mindegyik a kódos ellenőrzés hibáival.</summary>
sealed record ArticleRecord(
    int Repetition, string Topic,
    string Draft, List<string> DraftIssues,
    string RevisedB, List<string> IssuesB,
    string RevisedC, List<string> IssuesC);
