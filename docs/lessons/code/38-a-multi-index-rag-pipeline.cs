using System.Globalization;
using System.Text;
using ClaudeApiKurzus;
using ClaudeApiKurzus.Rag;

// 38. lecke: A Multi-Index RAG pipeline – szemantikus + BM25 keresés egy Retrieverben, reciprok rangfúzióval (RRF).
// A. A lecke RRF-számpéldája (k = 1) újraszámolva.
// B. A hibrid kereső a 37. lecke négy kérdésén: összefésült sorrend, és hogy melyik index hányadikra tette.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// --- A. A lecke példája ---
List<RetrievalResult<string>> example = ReciprocalRankFusion.Fuse<string>(
[
    ["Section 2", "Section 7", "Section 6"],   // VectorIndex
    ["Section 6", "Section 2", "Section 7"],   // BM25Index
], k: 1);
Console.WriteLine("A. A lecke RRF-példája (k = 1)        lecke");
string[] lessonScores = ["0.833", "0.750", "0.583"];
for (int i = 0; i < example.Count; i++)
    Console.WriteLine($"   {example[i].Document,-10} {example[i].Score:0.000}  rangok: {Ranks(example[i])}   {lessonScores[i]}");
Console.WriteLine();

// --- B. Hibrid kereső a jelentésen ---
using VoyageEmbeddingClient voyage = VoyageEmbeddingClient.FromConfiguration(AppSettings.Load(), log: message => Console.WriteLine($"   [{message}]"));
Retriever<ReportChunk> retriever = new(
    new SemanticSearchIndex<ReportChunk>(voyage, c => c.Content),
    new LexicalSearchIndex<ReportChunk>(c => c.Content));

string report = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.md")).ReplaceLineEndings("\n");
List<ReportChunk> chunks = TextChunker.ChunkBySection(report).Select((c, i) => new ReportChunk(i, Title(c), c)).ToList();
await retriever.AddDocumentsAsync(chunks);

string[] questions =
[
    "What happened with INC-2023-Q4-011?",
    "What caused the TIMEOUT_QUERY_DB_0xDEADBEEF error?",
    "Which system returned 0xDEADBEEF?",
    "Hány hibát javítottak a mérnökök idén?",
];

Console.WriteLine($"B. Hibrid keresés ({string.Join(" + ", retriever.IndexNames)}, RRF k = 60, indexenként 3 jelölt)");
foreach (string question in questions)
{
    Console.WriteLine($"> {question}");
    foreach (RetrievalResult<ReportChunk> result in await retriever.SearchAsync(question, k: 3))
        Console.WriteLine($"   {result.Score:0.0000}  {Shorten(result.Document.Title, 50),-50} rangok: {Ranks(result)}");
    Console.WriteLine();
}

Console.WriteLine($"Voyage: {voyage.TotalTokens} token");

Console.ReadLine();

// [szemantikus, BM25] rangok; „–”, ha az adott index nem hozta a dokumentumot.
static string Ranks<T>(RetrievalResult<T> result) => $"[{string.Join(", ", result.Ranks.Select(r => r?.ToString() ?? "–"))}]";

static string Title(string chunk) => chunk.Split('\n')[0].TrimStart('#', ' ').Replace("**", "");

static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

/// <summary>Egy szakasz: sorszám, cím, teljes szöveg.</summary>
record ReportChunk(int Index, string Title, string Content);
