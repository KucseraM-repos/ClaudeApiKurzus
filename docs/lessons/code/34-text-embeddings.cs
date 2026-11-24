using System.Globalization;
using System.Text;
using ClaudeApiKurzus;
using ClaudeApiKurzus.Rag;

// 34. lecke: Text embeddings – szöveg → számvektor a VoyageAI-jal.
// A lecke csak egy embedding előállításáig jut; itt megnézzük, milyen is egy embedding (hossz, értéktartomány,
// normáltság, determinizmus, kisebb dimenzió), és egy előzetes a 35. leckéhez: melyik szakasz „hasonlít” egy kérdésre.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Az API-kulcs az appsettings.Local.json-ból jön (gitignore), lásd AppSettings.
using VoyageEmbeddingClient voyage = VoyageEmbeddingClient.FromConfiguration(AppSettings.Load(), log: message => Console.WriteLine($"   [{message}]"));

string report = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.md")).ReplaceLineEndings("\n");
List<string> sections = TextChunker.ChunkBySection(report);
string sample = sections.First(s => s.StartsWith("## Section 2"));

// 1. A lecke generate_embedding függvénye egy szövegdarabon.
float[] embedding = await voyage.GenerateEmbeddingAsync(sample);
Console.WriteLine($"1. Embedding ({VoyageEmbeddingClient.DefaultModel}, input_type=query) a „Section 2” szakaszra ({sample.Length} kar):");
Console.WriteLine($"   dimenzió: {embedding.Length}");
Console.WriteLine($"   első 8 szám: [{string.Join(", ", embedding.Take(8).Select(x => x.ToString("0.0000")))}, …]");
Console.WriteLine($"   tartomány: {embedding.Min():0.0000} … {embedding.Max():0.0000}, átlagos |érték|: {embedding.Average(Math.Abs):0.0000}");
Console.WriteLine($"   hossz (L2-norma): {VectorMath.Norm(embedding):0.000000}");
Console.WriteLine();

// 2. Ugyanaz kisebb dimenzióval: a Voyage 4 modelljei 256/512/1024/2048 dimenziót tudnak.
float[] small = await voyage.GenerateEmbeddingAsync(sample, outputDimension: 256);
Console.WriteLine("2. Ugyanez output_dimension=256-tal:");
Console.WriteLine($"   dimenzió: {small.Length}, hossz: {VectorMath.Norm(small):0.000000}");
Console.WriteLine($"   koszinusz a 1024-es vektor első 256 elemével: {VectorMath.CosineSimilarity(embedding.AsSpan(0, 256), small):0.000000}");
Console.WriteLine();

// 3. Determinizmus: ugyanaz a kérés még egyszer.
float[] again = await voyage.GenerateEmbeddingAsync(sample);
int differing = embedding.Zip(again).Count(pair => pair.First != pair.Second);
Console.WriteLine($"3. Ugyanaz a kérés újra: koszinusz {VectorMath.CosineSimilarity(embedding, again):0.000000}, eltérő elemek: {differing} / {embedding.Length}");
Console.WriteLine();

// 4. Előzetes a 35. leckéhez: a szakaszok document, a kérdések query típusú embeddingje, koszinusz szerint rendezve.
float[][] sectionEmbeddings = await voyage.EmbedAsync(sections, inputType: "document");
string[] questions =
[
    "How many bugs did engineers fix this year?",
    "Hány hibát javítottak a mérnökök idén?",
    "What did the team learn about the rare neurodegenerative syndrome?",
];
float[][] questionEmbeddings = await voyage.EmbedAsync(questions, inputType: "query");

Console.WriteLine($"4. Kérdés → a {sections.Count} szakasz közül a 3 leghasonlóbb (koszinusz):");
for (int q = 0; q < questions.Length; q++)
{
    Console.WriteLine($"   > {questions[q]}");
    var ranked = sections
        .Select((section, i) => (Title: Title(section), Score: VectorMath.CosineSimilarity(questionEmbeddings[q], sectionEmbeddings[i])))
        .OrderByDescending(r => r.Score)
        .ToList();
    foreach (var (title, score) in ranked.Take(3))
        Console.WriteLine($"     {score:0.000}  {title}");
    Console.WriteLine($"     (a legkevésbé hasonló: {ranked[^1].Score:0.000}  {ranked[^1].Title})");
}
Console.WriteLine();

Console.WriteLine($"Voyage-tokenek összesen: {voyage.TotalTokens} (a {VoyageEmbeddingClient.DefaultModel} első 200 millió tokenje ingyenes)");

Console.ReadLine();

static string Title(string section)
{
    string firstLine = section.Split('\n')[0].TrimStart('#', ' ').Replace("**", "");
    return firstLine.Length <= 70 ? firstLine : firstLine[..70] + "…";
}
