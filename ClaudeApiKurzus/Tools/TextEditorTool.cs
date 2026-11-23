using System.Text;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace ClaudeApiKurzus.Tools;

/// <summary>
/// A beépített szövegszerkesztő eszköz (text_editor_20250728) megvalósítása (30. lecke). A sémát a modell ismeri,
/// a parancsokat (view, str_replace, create, insert) nekünk kell végrehajtani. Minden útvonal a megadott
/// gyökérkönyvtáron belül marad: a modell nem olvashat és nem írhat azon kívül.
/// </summary>
/// <param name="rootDirectory">A homokozó gyökérkönyvtára; a modell útvonalai ehhez képest értendők.</param>
public sealed class TextEditorTool(string rootDirectory)
{
    /// <summary>Az eszköz neve a tool_use blokkokban; a típushoz rögzített, nem választhatjuk meg.</summary>
    public const string Name = "str_replace_based_edit_tool";

    // Ekkora fájlnál nagyobbat nem olvasunk be: a teljes tartalom a kontextusba kerülne.
    private const long MaxFileBytes = 256 * 1024;

    private readonly string _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));

    /// <summary>
    /// A kérésbe elég ez a rövid csonk (típus + név); a modell ebből a teljes eszközleírást ismeri.
    /// Claude 4-től ez a változat, a régebbi modellekhez a text_editor_20250124 / str_replace_editor kellett.
    /// </summary>
    public static ToolUnion Schema { get; } = new ToolTextEditor20250728();

    /// <summary>Végrehajt egy parancsot; hibánál <see cref="ArgumentException"/>-t dob, amit a ciklus is_error-ként küld vissza.</summary>
    public string Run(IReadOnlyDictionary<string, JsonElement> input)
    {
        string command = RequireString(input, "command");
        string path = RequireString(input, "path");

        return command switch
        {
            "view" => View(path, GetViewRange(input)),
            "str_replace" => StrReplace(path, RequireString(input, "old_str"), GetString(input, "new_str") ?? ""),
            "create" => Create(path, RequireString(input, "file_text")),
            "insert" => Insert(path, RequireInt(input, "insert_line"), RequireString(input, "insert_text")),
            _ => throw new ArgumentException($"Ismeretlen parancs: {command}. Lehetséges: view, str_replace, create, insert."),
        };
    }

    /// <summary>Könyvtárnál a tartalom két szint mélységig, fájlnál a sorok számozva (opcionálisan egy tartományuk).</summary>
    private string View(string path, (int Start, int End)? range)
    {
        string fullPath = Resolve(path);

        if (Directory.Exists(fullPath))
        {
            StringBuilder listing = new($"A(z) {path} tartalma (2 szint mélységig, rejtett fájlok nélkül):\n");
            foreach (string entry in ListEntries(fullPath, depth: 2))
                listing.Append(entry).Append('\n');
            return listing.ToString();
        }

        string[] lines = ReadLines(fullPath, path);
        int start = 1, end = lines.Length;

        if (range is var (from, to))
        {
            // A view_range 1-től számoz, a -1 vég a fájl végét jelenti.
            int last = to == -1 ? lines.Length : to;
            if (from < 1 || from > Math.Max(lines.Length, 1) || last < from || last > lines.Length)
                throw new ArgumentException($"Érvénytelen view_range: [{from}, {to}]. A fájl {lines.Length} soros; a tartomány 1-től számoz, a -1 a fájl végét jelenti.");
            (start, end) = (from, last);
        }

        StringBuilder numbered = new();
        for (int i = start; i <= end; i++)
            numbered.Append(i).Append('\t').Append(lines[i - 1]).Append('\n');
        return numbered.Length > 0 ? numbered.ToString() : "(a fájl üres)";
    }

    /// <summary>Pontosan egy előfordulást cserél; nulla vagy több egyezésnél hibát ad, hogy a modell pontosítson.</summary>
    private string StrReplace(string path, string oldStr, string newStr)
    {
        string fullPath = Resolve(path);
        string text = ReadText(fullPath, path);

        if (oldStr.Length == 0)
            throw new ArgumentException("Az old_str nem lehet üres.");

        int count = CountOccurrences(text, oldStr);
        if (count == 0)
            throw new ArgumentException($"Nincs egyezés: az old_str szövege nem található a(z) {path} fájlban. Ellenőrizd a szóközöket és a behúzást (a view paranccsal).");
        if (count > 1)
            throw new ArgumentException($"Az old_str {count} helyen szerepel a(z) {path} fájlban. Adj meg több környezetet, hogy pontosan egy egyezés legyen.");

        File.WriteAllText(fullPath, text.Replace(oldStr, newStr, StringComparison.Ordinal), Utf8NoBom);
        return $"A(z) {path} fájl módosítva (1 csere).";
    }

    /// <summary>Új fájlt hoz létre (a hiányzó könyvtárakkal együtt); meglévőt felülír, és ezt jelzi is.</summary>
    private string Create(string path, string fileText)
    {
        string fullPath = Resolve(path);
        if (Directory.Exists(fullPath))
            throw new ArgumentException($"A(z) {path} egy könyvtár, nem fájl.");

        bool existed = File.Exists(fullPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, fileText, Utf8NoBom);
        return existed ? $"A(z) {path} fájl felülírva." : $"A(z) {path} fájl létrehozva.";
    }

    /// <summary>A megadott sor után szúr be szöveget; a 0 a fájl elejét jelenti.</summary>
    private string Insert(string path, int insertLine, string insertText)
    {
        string fullPath = Resolve(path);
        List<string> lines = [.. ReadLines(fullPath, path)];

        if (insertLine < 0 || insertLine > lines.Count)
            throw new ArgumentException($"Érvénytelen insert_line: {insertLine}. A fájl {lines.Count} soros; 0 (a fájl eleje) és {lines.Count} között lehet.");

        lines.InsertRange(insertLine, insertText.ReplaceLineEndings("\n").Split('\n'));
        File.WriteAllText(fullPath, string.Join("\n", lines) + "\n", Utf8NoBom);
        return $"A(z) {path} fájl módosítva: beszúrás a(z) {insertLine}. sor után.";
    }

    /// <summary>
    /// A modell útvonalát a homokozón belüli teljes útvonallá alakítja. A „/” elejű útvonalat is a gyökérhez
    /// képest értelmezzük; ami a gyökérből kivezetne (pl. „../”), azt elutasítjuk.
    /// </summary>
    private string Resolve(string path)
    {
        string relative = path.TrimStart('/', '\\');
        string fullPath = Path.GetFullPath(Path.Combine(_root, relative));

        bool inside = fullPath.Equals(_root, StringComparison.OrdinalIgnoreCase)
            || fullPath.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (!inside)
            throw new ArgumentException($"A(z) {path} útvonal a munkakönyvtáron kívülre mutat; csak a munkakönyvtáron belüli fájlok érhetők el.");

        return fullPath;
    }

    private static string ReadText(string fullPath, string path)
    {
        if (!File.Exists(fullPath))
            throw new ArgumentException($"A(z) {path} fájl nem létezik.");
        if (new FileInfo(fullPath).Length > MaxFileBytes)
            throw new ArgumentException($"A(z) {path} fájl túl nagy (legfeljebb {MaxFileBytes / 1024} KB olvasható be). Használj view_range-et.");
        return File.ReadAllText(fullPath);
    }

    private static string[] ReadLines(string fullPath, string path)
    {
        string text = ReadText(fullPath, path).ReplaceLineEndings("\n");
        if (text.Length == 0)
            return [];
        return (text.EndsWith('\n') ? text[..^1] : text).Split('\n');
    }

    private IEnumerable<string> ListEntries(string directory, int depth)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(entry);
            if (name.StartsWith('.'))
                continue;

            string relative = Path.GetRelativePath(_root, entry).Replace('\\', '/');
            bool isDirectory = Directory.Exists(entry);
            yield return isDirectory ? relative + "/" : relative;

            if (isDirectory && depth > 1)
                foreach (string child in ListEntries(entry, depth - 1))
                    yield return child;
        }
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    private static (int, int)? GetViewRange(IReadOnlyDictionary<string, JsonElement> input)
    {
        if (!input.TryGetValue("view_range", out JsonElement range) || range.ValueKind == JsonValueKind.Null)
            return null;
        if (range.ValueKind != JsonValueKind.Array || range.GetArrayLength() != 2
            || !range[0].TryGetInt32(out int start) || !range[1].TryGetInt32(out int end))
            throw new ArgumentException("A view_range két egész számból álló tömb legyen, például [10, 20] vagy [10, -1].");
        return (start, end);
    }

    private static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
        input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string RequireString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
        GetString(input, name) ?? throw new ArgumentException($"Hiányzó vagy nem szöveges kötelező paraméter: {name}.");

    private static int RequireInt(IReadOnlyDictionary<string, JsonElement> input, string name) =>
        input.TryGetValue(name, out JsonElement value) && value.TryGetInt32(out int number)
            ? number
            : throw new ArgumentException($"Hiányzó vagy nem egész szám kötelező paraméter: {name}.");

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
}
