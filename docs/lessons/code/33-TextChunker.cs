using System.Text.RegularExpressions;

namespace ClaudeApiKurzus.Rag;

/// <summary>
/// Szövegdarabolási stratégiák a RAG-hoz (33. lecke): méret, mondat és szerkezet (Markdown-szakasz) szerint.
/// A Python-lecke függvényeinek megfelelői, két javítással: hibás paraméternél nem kerülnek végtelen ciklusba,
/// és a mondat szerinti darabolás nem ad a végén olyan darabot, amely teljesen benne van az előzőben.
/// </summary>
public static partial class TextChunker
{
    /// <summary>
    /// Egyforma hosszú darabok, a szomszédos darabok <paramref name="chunkOverlap"/> karakternyi átfedéssel.
    /// Bármilyen szövegen működik (kódon is), de szót, mondatot és szakaszt is kettévághat.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Ha az átfedés nem kisebb a darabméretnél: a Pythonban ez végtelen ciklus lenne.
    /// </exception>
    public static List<string> ChunkByChar(string text, int chunkSize = 150, int chunkOverlap = 20)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize);
        ArgumentOutOfRangeException.ThrowIfNegative(chunkOverlap);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chunkOverlap, chunkSize);

        List<string> chunks = [];
        int start = 0;

        while (start < text.Length)
        {
            int end = Math.Min(start + chunkSize, text.Length);
            chunks.Add(text[start..end]);
            // A következő darab az előző vége előtt kezdődik, így a határon lévő szöveg mindkettőbe bekerül.
            start = end < text.Length ? end - chunkOverlap : text.Length;
        }

        return chunks;
    }

    /// <summary>
    /// Mondatokra bontás (pont, felkiáltójel, kérdőjel után álló szóköz mentén), majd legfeljebb
    /// <paramref name="maxSentencesPerChunk"/> mondatos csoportok, <paramref name="overlapSentences"/> mondat átfedéssel.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Ha az átfedés nem kisebb a csoportméretnél.</exception>
    public static List<string> ChunkBySentence(string text, int maxSentencesPerChunk = 5, int overlapSentences = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSentencesPerChunk);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapSentences);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(overlapSentences, maxSentencesPerChunk);

        string[] sentences = SplitSentences(text);
        List<string> chunks = [];

        for (int start = 0; start < sentences.Length; start += maxSentencesPerChunk - overlapSentences)
        {
            int end = Math.Min(start + maxSentencesPerChunk, sentences.Length);
            chunks.Add(string.Join(" ", sentences[start..end]));

            // A Python-változat itt nem áll meg, és a végén még egy darabot készíthet az átfedő mondatokból,
            // ami teljesen benne van az előző darabban.
            if (end == sentences.Length)
                break;
        }

        return chunks;
    }

    /// <summary>
    /// Markdown-szakaszok (<c>## </c> címsorok) mentén vág. A Python <c>re.split(r"\n## ", …)</c> a címsor jelét
    /// eldobja; itt minden darab a saját címsorával kezdődik, mert a cím a darab tartalmának fontos része.
    /// </summary>
    public static List<string> ChunkBySection(string markdown) =>
        SectionStart().Split(markdown.ReplaceLineEndings("\n"))
            .Select(chunk => chunk.Trim())
            .Where(chunk => chunk.Length > 0)
            .ToList();

    /// <summary>
    /// A mondatokra bontás külön is, hogy a statisztikához is használható legyen. Az üres elemeket elhagyja
    /// (a Python <c>re.split</c> a szöveg végi sortörésnél egy üres „mondatot” is ad).
    /// </summary>
    public static string[] SplitSentences(string text) =>
        SentenceEnd().Split(text.Trim()).Where(sentence => sentence.Length > 0).ToArray();

    // Pont, felkiáltójel vagy kérdőjel utáni szóköz(ök); a jel a mondatnál marad.
    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();

    // Olyan sor eleje, amely "## " címsorral kezdődik (a "### " nem, mert ott a harmadik karakter is #).
    [GeneratedRegex(@"(?=^## )", RegexOptions.Multiline)]
    private static partial Regex SectionStart();
}
