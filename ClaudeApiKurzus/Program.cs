using System.Globalization;
using System.Text;
using ClaudeApiKurzus;
using ClaudeApiKurzus.Rag;

// 37. lecke: BM25 lexical search – kifejezés alapú keresés a szemantikus mellé.
// Ugyanazokra a kérdésekre egymás mellett: szemantikus keresés (Voyage, 36. lecke), BM25 az azonosítókat egyben
// hagyó tokenizálással, és BM25 egyszerű (minden írásjelnél vágó) tokenizálással. Plusz: melyik szakaszban szerepel
// ténylegesen a keresett kifejezés.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string report = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.md")).ReplaceLineEndings("\n");
List<ReportChunk> chunks = TextChunker.ChunkBySection(report).Select((c, i) => new ReportChunk(i, Title(c), c)).ToList();

// BM25: két tokenizálással.
Bm25Index<ReportChunk> bm25 = new(c => c.Content);
Bm25Index<ReportChunk> bm25Simple = new(c => c.Content, Bm25Tokenizer.TokenizeSimple);
foreach (ReportChunk chunk in chunks)
{
    bm25.AddDocument(chunk);
    bm25Simple.AddDocument(chunk);
}

// Szemantikus: a 36. lecke vektortára.
using VoyageEmbeddingClient voyage = VoyageEmbeddingClient.FromConfiguration(AppSettings.Load(), log: message => Console.WriteLine($"   [{message}]"));
float[][] embeddings = await voyage.EmbedAsync(chunks.Select(c => c.Content).ToList(), inputType: "document");
VectorIndex<ReportChunk> vectors = new();
for (int i = 0; i < chunks.Count; i++)
    vectors.AddVector(embeddings[i], chunks[i]);

(string Question, string? ExactTerm)[] questions =
[
    ("What happened with INC-2023-Q4-011?", "INC-2023-Q4-011"),               // a lecke kérdése
    ("What caused the TIMEOUT_QUERY_DB_0xDEADBEEF error?", "TIMEOUT_QUERY_DB_0xDEADBEEF"),
    ("Which system returned 0xDEADBEEF?", "0xDEADBEEF"),                       // a hibakód egy része
    ("Hány hibát javítottak a mérnökök idén?", null),                          // magyarul: nincs közös szó
];
float[][] questionEmbeddings = await voyage.EmbedAsync(questions.Select(q => q.Question).ToList(), inputType: "query");

// A lecke 2–3. lépése: a kérdés kifejezései és a súlyuk (IDF) a 15 szakaszban.
Console.WriteLine($"A lecke kérdésének kifejezései és súlyuk (IDF, {bm25.Count} dokumentum):");
foreach (string term in Bm25Tokenizer.Tokenize(questions[0].Question))
    Console.WriteLine($"   {term,-18} {bm25.InverseDocumentFrequency(term):0.000}");
Console.WriteLine();

for (int q = 0; q < questions.Length; q++)
{
    (string question, string? exactTerm) = questions[q];
    Console.WriteLine($"> {question}");
    if (exactTerm is not null)
    {
        IEnumerable<string> containing = chunks.Where(c => c.Content.Contains(exactTerm, StringComparison.OrdinalIgnoreCase)).Select(c => Shorten(c.Title, 30));
        Console.WriteLine($"   A(z) „{exactTerm}” ezekben szerepel: {string.Join("; ", containing)}");
    }

    var semantic = vectors.Search(questionEmbeddings[q], 3);
    var lexical = bm25.Search(question, 3);
    var lexicalSimple = bm25Simple.Search(question, 3);

    Console.WriteLine($"   {"Szemantikus (távolság)",-40} | {"BM25 (pontszám)",-40} | BM25, egyszerű tokenizálás");
    for (int r = 0; r < 3; r++)
        Console.WriteLine($"   {Cell(semantic, r, d => d.ToString("0.000")),-40} | {Cell(lexical, r, s => s.ToString("0.00")),-40} | {Cell(lexicalSimple, r, s => s.ToString("0.00"))}");
    Console.WriteLine();
}

Console.WriteLine($"Voyage: {voyage.TotalTokens} token");

Console.ReadLine();

static string Cell(List<(ReportChunk Document, double Value)> results, int index, Func<double, string> format) =>
    index < results.Count ? $"{format(results[index].Value)}  {Shorten(results[index].Document.Title, 30)}" : "–";

static string Title(string chunk) => chunk.Split('\n')[0].TrimStart('#', ' ').Replace("**", "");

static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

/// <summary>Egy szakasz: sorszám, cím, teljes szöveg.</summary>
record ReportChunk(int Index, string Title, string Content);
