using System.Globalization;
using System.Text;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Rag;

// 36. lecke: Implementing the RAG flow – darabolás, embedding, vektortár, keresés.
// A lecke az 5. lépésnél (keresés) megáll; itt a 6. lépés (prompt + Claude válasza, 35. lecke) is megvan,
// hogy a teljes folyamat végigfusson. Plusz egy összevetés: a lecke a darabokat is "query" típussal ágyazza be.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

using VoyageEmbeddingClient voyage = VoyageEmbeddingClient.FromConfiguration(AppSettings.Load(), log: message => Console.WriteLine($"   [{message}]"));
ClaudeChat chat = new(new AnthropicClient());

// 1. Darabolás szakaszonként.
string report = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.md")).ReplaceLineEndings("\n");
List<string> chunks = TextChunker.ChunkBySection(report);
Console.WriteLine($"1. {chunks.Count} darab; a lecke próbája, chunks[2]: „{Title(chunks[2])}”");

// 2. Embedding az összes darabra egy kérésben, "document" típussal.
float[][] embeddings = await voyage.EmbedAsync(chunks, inputType: "document");
Console.WriteLine($"2. {embeddings.Length} embedding, {embeddings[0].Length} dimenzió");

// 3. Vektortár: az embedding mellé a darab szövege is bekerül.
VectorIndex<ReportChunk> store = new();
for (int i = 0; i < chunks.Count; i++)
    store.AddVector(embeddings[i], new ReportChunk(i, Title(chunks[i]), chunks[i]));
Console.WriteLine($"3. A vektortárban {store.Count} elem");

// Összevetésnek a lecke változata: a Python generate_embedding alapértelmezett input_type-ja "query", a darabokra is.
float[][] queryTypeEmbeddings = await voyage.EmbedAsync(chunks, inputType: "query");
VectorIndex<ReportChunk> lessonStore = new();
for (int i = 0; i < chunks.Count; i++)
    lessonStore.AddVector(queryTypeEmbeddings[i], new ReportChunk(i, Title(chunks[i]), chunks[i]));
Console.WriteLine();

// 4–5. A kérdések embeddingje és a keresés.
string[] questions =
[
    "What did the software engineering dept do last year?",   // a lecke kérdése
    "How many bugs did engineers fix this year?",             // a 35. lecke végső promptjának kérdése
    "Mi történt az INC-2023-Q4-011 incidenssel?",              // pontos azonosító, magyarul
];
float[][] questionEmbeddings = await voyage.EmbedAsync(questions, inputType: "query");

for (int q = 0; q < questions.Length; q++)
{
    Console.WriteLine($"> {questions[q]}");
    List<(ReportChunk Document, double Distance)> results = store.Search(questionEmbeddings[q], 3);
    List<(ReportChunk Document, double Distance)> lessonResults = lessonStore.Search(questionEmbeddings[q], 3);

    Console.WriteLine("   4–5. A 3 legközelebbi darab (koszinusz-távolság)   | a lecke módján (darabok is query típussal)");
    for (int r = 0; r < results.Count; r++)
        Console.WriteLine($"     {results[r].Distance:0.000}  {Shorten(results[r].Document.Title, 42),-42} | {lessonResults[r].Distance:0.000}  {Shorten(lessonResults[r].Document.Title, 42)}");

    // 6. A végső prompt a 35. lecke formájában, a 3 legjobb darabbal.
    string context = string.Join("\n\n", results.Select(r => r.Document.Content));
    string prompt = $"""
        Válaszolj a felhasználó kérdésére a jelentés alábbi részletei alapján, magyarul, legfeljebb 3 mondatban.
        Ha a részletek nem tartalmazzák a választ, ezt mondd ki, és ne találj ki adatot.

        <user_question>
        {questions[q]}
        </user_question>

        <report>
        {context}
        </report>
        """;

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);
    ChatResponse answer = await chat.SendAsync(messages);
    Console.WriteLine($"   6. Claude: {answer.Text.ReplaceLineEndings(" ")}");
    Console.WriteLine();
}

decimal claudeCost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
Console.WriteLine($"Voyage: {voyage.TotalTokens} token (ingyenes keret); Claude: {chat.InputTokens} input / {chat.OutputTokens} output token, {claudeCost * 100:0.00} cent");

Console.ReadLine();

static string Title(string chunk) => chunk.Split('\n')[0].TrimStart('#', ' ').Replace("**", "");

static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

/// <summary>A vektortár dokumentuma: a darab sorszáma, címe és teljes szövege.</summary>
record ReportChunk(int Index, string Title, string Content);
