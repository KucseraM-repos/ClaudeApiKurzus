namespace DocumentMcpServer;

/// <summary>
/// Roots (MCP: Advanced topics, 5. lecke): annak eldöntése, hogy egy útvonal a kliens által megadott gyökérmappák
/// (roots) valamelyikén belül van-e. Az MCP SDK ezt nem ellenőrzi, minden fájlt érintő eszköznek magának kell.
/// </summary>
/// <remarks>
/// A kurzus <c>is_path_allowed</c> függvényének megfelelője (a 6. lecke mintaprojektjéből), ugyanazzal a viselkedéssel:
/// <list type="bullet">
/// <item>az útvonalat feloldja: a <c>..</c> részeket és a szimbolikus linkeket / junctionöket is (a Python <c>Path.resolve()</c>);</item>
/// <item>nem létező útvonalra <see langword="false"/> (így új fájl létrehozására sem ad engedélyt);</item>
/// <item>fájlnál a szülőmappát vizsgálja;</item>
/// <item>a tartalmazást relatív útvonallal dönti el (a Python <c>relative_to</c>), nem szöveges előtaggal: a
/// <c>C:\Movies2</c> nincs a <c>C:\Movies</c> alatt, pedig a szövege azzal kezdődik.</item>
/// <item>hálózati útvonalat (<c>\\server\share</c>, <c>file://server/share</c>) a fájlrendszer érintése <em>előtt</em>
/// elutasít, csak a szövege alapján (6. lecke, a kurzus <c>is_local</c>-ja): Windows egy hálózati útvonal puszta
/// megnézésekor is elküldheti a felhasználó bejelentkezési adatait (NTLM) a megnevezett gépnek.</item>
/// </list>
/// A gyökereket a kliens adja <c>file://</c> URI-ként; a nem <c>file://</c> és a hálózati gyökereket a függvény figyelmen kívül hagyja.
/// Statikus, I/O-n kívül mellékhatás nélküli osztály, így Claude és MCP nélkül is tesztelhető.
/// </remarks>
public static class RootGuard
{
    /// <summary>Egy <c>file://</c> URI helyi útvonala (a kurzus <c>file_url_to_path</c>-ja); más sémánál <see langword="null"/>.</summary>
    public static string? FileUriToPath(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile ? parsed.LocalPath : null;

    /// <summary>Helyi útvonal <c>file://</c> URI-ja (a kliens így adja meg a gyökereket; a szóköz <c>%20</c> lesz).</summary>
    public static string PathToFileUri(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

    /// <summary>
    /// Igaz, ha a <paramref name="requestedPath"/> létezik, és (a linkek feloldása után) valamelyik gyökéren belül van.
    /// </summary>
    /// <param name="requestedPath">A vizsgált fájl vagy mappa; relatív útvonal az aktuális mappához képest értendő.</param>
    /// <param name="rootUris">A kliens gyökerei <c>file://</c> URI-ként.</param>
    public static bool IsPathAllowed(string requestedPath, IEnumerable<string> rootUris)
    {
        if (!IsLocal(requestedPath))
            return false;
        string? resolved = ResolveExisting(requestedPath);
        if (resolved is null)
            return false;

        // Fájlnál a mappáját vizsgáljuk, mint a kurzusban.
        if (File.Exists(resolved))
            resolved = Path.GetDirectoryName(resolved)!;

        foreach (string uri in rootUris)
        {
            if (FileUriToPath(uri) is not { } rootPath || !IsLocal(rootPath) || ResolveExisting(rootPath) is not { } root)
                continue;
            if (IsSameOrInside(resolved, root))
                return true;
        }
        return false;
    }

    /// <summary>A kliens gyökerei közül a helyiek, helyi útvonalként (a kurzus <c>local_roots</c>-a).</summary>
    public static IReadOnlyList<string> LocalRootPaths(IEnumerable<string> rootUris) =>
        [.. rootUris.Select(FileUriToPath).OfType<string>().Where(IsLocal)];

    /// <summary>
    /// Igaz, ha az útvonal a szövege alapján helyi: relatív, vagy meghajtóbetűvel kezdődik (<c>C:\…</c>). Hamis minden
    /// <c>\\</c> vagy <c>//</c> kezdetűre (UNC: <c>\\server\share</c>, <c>\\?\UNC\…</c>, eszközútvonal <c>\\.\…</c>) és a
    /// meghajtó nélküli gyökeres alakra (<c>\foo</c>), amelyet a .NET az aktuális meghajtóhoz igazítana.
    /// A fájlrendszert nem érinti, így hálózati kérés sem indul.
    /// </summary>
    public static bool IsLocal(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        if (!OperatingSystem.IsWindows())
            return !path.StartsWith("//", StringComparison.Ordinal);
        if (path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/')
            return false;
        if (!Path.IsPathRooted(path))
            return true;    // relatív: az aktuális (helyi) mappához képest
        return path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
    }

    /// <summary>
    /// Igaz, ha a <paramref name="path"/> maga a <paramref name="root"/>, vagy alatta van. Mindkettő teljes, feloldott
    /// útvonal. A <see cref="Path.GetRelativePath"/> Windowson kis- és nagybetűt nem különböztet meg, más meghajtónál
    /// abszolút útvonalat ad.
    /// </summary>
    internal static bool IsSameOrInside(string path, string root)
    {
        string relative = Path.GetRelativePath(root, path);
        return relative == "."
            || (!Path.IsPathRooted(relative)
                && relative != ".."
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal));
    }

    /// <summary>
    /// A létező útvonal teljes, feloldott alakja: a <c>..</c> részek összevonva, és minden szimbolikus link vagy junction
    /// a végső céljára cserélve, az útvonal minden szintjén. Nem létező útvonalnál <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// A .NET-ben nincs a Python <c>Path.resolve()</c>-nak (realpath) megfelelő hívás: a <see cref="FileSystemInfo.ResolveLinkTarget"/>
    /// csak az utolsó elemet oldja fel. Ezért az útvonalat szintenként építjük fel, és minden szinten feloldjuk a linket.
    /// </remarks>
    internal static string? ResolveExisting(string path, int depth = 0)
    {
        // Körkörös linkek (A → B → A) ellen: ennyi egymásba ágyazott feloldás után feladjuk.
        if (depth > 32)
            throw new IOException($"Túl sok egymásba ágyazott link: {path}");

        string full = Path.GetFullPath(path);
        string current = Path.GetPathRoot(full)!;
        string[] segments = full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

        foreach (string segment in segments)
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!info.Exists)
                return null;
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                // A link mutathat hálózati útvonalra: azt meg sem nézzük (a ResolveLinkTarget csak a linket olvassa).
                if (!IsLocal(target.FullName))
                    return null;
                if (!target.Exists)
                    return null;
                // A link célja maga is lehet olyan útvonal, amelynek egy szülője link: azt is fel kell oldani.
                current = ResolveExisting(target.FullName, depth + 1) ?? throw new IOException($"A link célja nem oldható fel: {current}");
            }
        }
        return current;
    }
}
