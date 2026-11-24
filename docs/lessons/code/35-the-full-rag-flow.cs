using System.Globalization;
using System.Text;
using ClaudeApiKurzus;
using ClaudeApiKurzus.Rag;

// 35. lecke: The full RAG flow – a teljes folyamat egy elképzelt, kétdimenziós embeddinggel.
// A. A lecke számpéldája újraszámolva (normalizálás, koszinusz-hasonlóság és -távolság).
// B. Ugyanaz a két „csapdás” mondat a valódi voyage-4-large modellel: becsapja-e a „bug” és az „infection vectors”?

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// --- A. Az elképzelt modell: [mennyire orvosi, mennyire szoftveres] ---
float[] medical = [0.97f, 0.34f];
float[] software = [0.30f, 0.97f];
float[] query = [0.10f, 0.89f];

Console.WriteLine("A. A lecke kétdimenziós példája");
foreach ((string name, float[] raw) in new[] { ("Medical", medical), ("Software", software), ("Kérdés", query) })
    Console.WriteLine($"   {name,-9} {Format(raw)} → normalizálva {Format(VectorMath.Normalize(raw), "0.000")}");

Console.WriteLine($"   {"",-9} {"hasonlóság",11} {"távolság",9}   (a lecke szerint)");
Console.WriteLine($"   {"Software",-9} {VectorMath.CosineSimilarity(query, software),11:0.000} {VectorMath.CosineDistance(query, software),9:0.000}   0.983");
Console.WriteLine($"   {"Medical",-9} {VectorMath.CosineSimilarity(query, medical),11:0.000} {VectorMath.CosineDistance(query, medical),9:0.000}   0.398");

// Milyen kérdésvektor adná a lecke 0.398-as értékét? A szög szerint visszafejtve.
double angleMedical = Math.Atan2(medical[1], medical[0]);
double angleForLesson = angleMedical + Math.Acos(0.398);
Console.WriteLine($"   A 0.398-hoz a kérdésnek {angleForLesson * 180 / Math.PI:0.0}°-os irány kellene; a [0.112, 0.993] iránya {Math.Atan2(query[1], query[0]) * 180 / Math.PI:0.0}°.");
Console.WriteLine();

// --- B. Ugyanez valódi embeddinggel ---
using VoyageEmbeddingClient voyage = VoyageEmbeddingClient.FromConfiguration(AppSettings.Load(), log: message => Console.WriteLine($"   [{message}]"));

string[] chunks =
[
    "## Section 1: Medical Research\nThis year saw significant strides in our understanding of XDR-47, a 'bug' we have not seen before.",
    "## Section 2: Software Engineering\nThis division dedicated significant effort to studying various infection vectors in our distributed systems",
];
string[] questions =
[
    "I'm curious about the company. In particular, what did the software engineering dept do this year?",
    "How many bugs did engineers fix this year?",
    "What new bug did the researchers discover?",
];

float[][] chunkEmbeddings = await voyage.EmbedAsync(chunks, inputType: "document");
float[][] questionEmbeddings = await voyage.EmbedAsync(questions, inputType: "query");

Console.WriteLine($"B. Valódi embedding ({VoyageEmbeddingClient.DefaultModel}, {chunkEmbeddings[0].Length} dimenzió)");
Console.WriteLine($"   {"Kérdés",-62} {"Medical",8} {"Software",9}  győztes");
for (int q = 0; q < questions.Length; q++)
{
    double toMedical = VectorMath.CosineSimilarity(questionEmbeddings[q], chunkEmbeddings[0]);
    double toSoftware = VectorMath.CosineSimilarity(questionEmbeddings[q], chunkEmbeddings[1]);
    string winner = toSoftware > toMedical ? "Software" : "Medical";
    Console.WriteLine($"   {Shorten(questions[q], 62),-62} {toMedical,8:0.000} {toSoftware,9:0.000}  {winner} (különbség {Math.Abs(toSoftware - toMedical):0.000})");
}
Console.WriteLine($"   A két szakasz egymáshoz: {VectorMath.CosineSimilarity(chunkEmbeddings[0], chunkEmbeddings[1]):0.000}");
Console.WriteLine();
Console.WriteLine($"Voyage-tokenek: {voyage.TotalTokens}");

Console.ReadLine();

static string Format(float[] vector, string format = "0.00") => $"[{string.Join(", ", vector.Select(x => x.ToString(format)))}]";

static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
