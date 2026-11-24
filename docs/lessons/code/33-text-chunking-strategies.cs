using System.Text;
using ClaudeApiKurzus.Rag;

// 33. lecke: Text chunking strategies – darabolás méret, mondat és szerkezet szerint.
// API-hívás nincs: a három stratégiát a kurzus mintajelentésén (report.md, 10 szakasz) hasonlítjuk össze,
// főleg azon, hogy mi történik a szakaszhatárokon. A RAG-ban egy rossz darab rossz kontextust visz a promptba.

Console.OutputEncoding = Encoding.UTF8;

string report = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.md")).ReplaceLineEndings("\n");
string[] sentences = TextChunker.SplitSentences(report);
Console.WriteLine($"report.md: {report.Length} karakter, {report.Split('\n').Length} sor, {sentences.Length} „mondat”, {report.Split("\n## ").Length - 1} szakaszcím (##)");
Console.WriteLine();

(string Name, List<string> Chunks)[] strategies =
[
    ("Méret (150 kar, 20 átfedés)", TextChunker.ChunkByChar(report, 150, 20)),
    ("Méret (1000 kar, 100 átfedés)", TextChunker.ChunkByChar(report, 1000, 100)),
    ("Mondat (5 mondat, 1 átfedés)", TextChunker.ChunkBySentence(report, 5, 1)),
    ("Szakasz (## címsor)", TextChunker.ChunkBySection(report)),
];

Console.WriteLine($"{"Stratégia",-32} {"darab",6} {"min",6} {"átlag",6} {"max",6} {"szót vág",9} {"szakaszhatárt átlép",20}");
foreach ((string name, List<string> chunks) in strategies)
{
    // A mondat szerinti darabok szóközzel összefűzött mondatok, nem pontos részszövegei a jelentésnek; ott a
    // szóvágás nem mérhető (és nem is fordulhat elő, mert mondathatáron vágunk).
    string cutWords = chunks.All(c => report.Contains(c, StringComparison.Ordinal)) ? chunks.Count(CutsWord).ToString() : "–";
    int crossing = chunks.Count(CrossesSection);
    Console.WriteLine($"{name,-32} {chunks.Count,6} {chunks.Min(c => c.Length),6} {chunks.Average(c => c.Length),6:0} {chunks.Max(c => c.Length),6} {cutWords,9} {crossing,20}");
}
Console.WriteLine();

// A lecke példája: az orvosi (1.) és a szoftveres (2.) szakasz határa. Melyik darabba kerül a „Section 2” címe?
Console.WriteLine("A „Section 2: Software Engineering” címsort tartalmazó darab(ok) eleje és vége:");
foreach ((string name, List<string> chunks) in strategies)
{
    Console.WriteLine($"  {name}:");
    foreach (string chunk in chunks.Where(c => c.Contains("Section 2: Software")))
        Console.WriteLine($"    „{Edges(chunk, 70)}” ({chunk.Length} kar)");
}
Console.WriteLine();

// Még a tiszta szakaszdarabolásnál is: a „Software Engineering” kifejezés nem csak a saját szakaszában szerepel.
Console.WriteLine("Szakaszdarabok, amelyekben előfordul a „Software Engineering” kifejezés:");
foreach (string chunk in strategies[3].Chunks.Where(c => c.Contains("Software Engineering", StringComparison.OrdinalIgnoreCase)))
    Console.WriteLine($"  {OneLine(chunk[..Math.Min(chunk.IndexOf('\n') is var nl && nl > 0 ? nl : chunk.Length, 70)])}");
Console.WriteLine();

// Átfedés: két egymást követő méret szerinti darab, a közös rész kiemelve.
List<string> small = strategies[0].Chunks;
Console.WriteLine("Átfedés két szomszédos darab között (méret, 150/20):");
Console.WriteLine($"  3. darab vége:  „…{OneLine(small[2][^40..])}”");
Console.WriteLine($"  4. darab eleje: „{OneLine(small[3][..40])}…”");
Console.WriteLine();

// A mondatokra bontó regex gyengéi: a legrövidebb „mondatok” mutatják, hol vágott rosszul.
Console.WriteLine("A 6 legrövidebb „mondat” (itt látszanak a regex hibái):");
foreach (string sentence in sentences.OrderBy(s => s.Length).Take(6))
    Console.WriteLine($"  „{OneLine(sentence)}”");
Console.WriteLine();

// A Python-változat két hibája, a javított C#-változattal összevetve.
string nine = string.Join(" ", Enumerable.Range(1, 9).Select(i => $"Mondat {i}."));
Console.WriteLine("9 mondat, 5-ös csoportok, 1 átfedés:");
Console.WriteLine($"  Python-logika: {string.Join(" | ", PythonChunkBySentence(nine, 5, 1).Select(Numbers))}");
Console.WriteLine($"  C#-változat:   {string.Join(" | ", TextChunker.ChunkBySentence(nine, 5, 1).Select(Numbers))}");
try
{
    TextChunker.ChunkByChar(report, chunkSize: 100, chunkOverlap: 100);
}
catch (ArgumentOutOfRangeException ex)
{
    Console.WriteLine($"  Átfedés = darabméret: {ex.GetType().Name} (a Pythonban végtelen ciklus) – {ex.Message.ReplaceLineEndings(" ")}");
}

Console.ReadLine();

// Szót vág: a darab egy szó közepén kezdődik vagy végződik (a szöveg elején/végén ez nem számít).
bool CutsWord(string chunk)
{
    int start = report.IndexOf(chunk, StringComparison.Ordinal);
    int end = start + chunk.Length;
    bool cutAtStart = start > 0 && char.IsLetterOrDigit(report[start - 1]) && char.IsLetterOrDigit(report[start]);
    bool cutAtEnd = end < report.Length && char.IsLetterOrDigit(report[end - 1]) && char.IsLetterOrDigit(report[end]);
    return cutAtStart || cutAtEnd;
}

// Szakaszhatárt átlép: a darab belsejében (nem az elején) új "## " szakasz kezdődik.
static bool CrossesSection(string chunk) => chunk.IndexOf("## ", 1, StringComparison.Ordinal) > 0;

static string OneLine(string text) => text.Replace("\n", "⏎");

static string Edges(string text, int length) =>
    text.Length <= 2 * length ? OneLine(text) : $"{OneLine(text[..length])} … {OneLine(text[^length..])}";

static string Numbers(string chunk) => string.Join(",", chunk.Split(' ').Where(w => w.EndsWith('.')).Select(w => w.TrimEnd('.')));

// A Python-lecke chunk_by_sentence függvénye betű szerint, összehasonlításnak.
static List<string> PythonChunkBySentence(string text, int maxSentencesPerChunk, int overlapSentences)
{
    string[] sentences = TextChunker.SplitSentences(text);
    List<string> chunks = [];
    int start = 0;
    while (start < sentences.Length)
    {
        int end = Math.Min(start + maxSentencesPerChunk, sentences.Length);
        chunks.Add(string.Join(" ", sentences[start..end]));
        start += maxSentencesPerChunk - overlapSentences;
        if (start < 0)
            start = 0;
    }
    return chunks;
}
