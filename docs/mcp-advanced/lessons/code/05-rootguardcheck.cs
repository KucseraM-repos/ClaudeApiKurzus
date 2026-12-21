#:project ../../../../DocumentMcpServer/DocumentMcpServer.csproj
#:property PublishAot=false
#:property NoWarn=$(NoWarn);MCP9005
using System.Diagnostics;
using DocumentMcpServer;

// Ellenőrző (MCP: Advanced topics, 5. lecke): a RootGuard.IsPathAllowed a trükkös eseteken, MCP és Claude nélkül.
// Egy ideiglenes mappában felépít egy kis fájlrendszert (Movies, Movies2, Documents, link a Movies-ban a Documents-re),
// a gyökér csak a Movies. Minden esetnél kiírja a várt és a kapott eredményt, és egy naiv StartsWith-ellenőrzés
// eredményét is, hogy látszódjon, miért nem elég a szöveges előtag.
// Futtatás: dotnet run 05-rootguardcheck.cs
Console.OutputEncoding = System.Text.Encoding.UTF8;

string sandbox = Path.Combine(Path.GetTempPath(), "rootguardcheck-" + Guid.NewGuid().ToString("N")[..8]);
string movies = Path.Combine(sandbox, "Movies");
string movies2 = Path.Combine(sandbox, "Movies2");
string documents = Path.Combine(sandbox, "Documents");
string spaced = Path.Combine(sandbox, "My Videos");
Directory.CreateDirectory(movies);
Directory.CreateDirectory(movies2);
Directory.CreateDirectory(documents);
Directory.CreateDirectory(spaced);
File.WriteAllText(Path.Combine(movies, "biking.mp4"), "");
File.WriteAllText(Path.Combine(movies2, "other.mp4"), "");
File.WriteAllText(Path.Combine(documents, "secret.txt"), "");
File.WriteAllText(Path.Combine(spaced, "holiday.mp4"), "");

// Link a gyökéren belül, amely a gyökéren kívülre mutat. Szimbolikus link Windowson fejlesztői módot vagy admint kér,
// ezért ha nem megy, junctiont próbálunk (mklink /J), ahhoz nem kell jogosultság.
string link = Path.Combine(movies, "link-to-documents");
string linkKind;
try
{
    Directory.CreateSymbolicLink(link, documents);
    linkKind = "szimbolikus link";
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    using Process mklink = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, documents])
    {
        RedirectStandardOutput = true,
        UseShellExecute = false,
    })!;
    mklink.WaitForExit();
    linkKind = Directory.Exists(link) ? "junction" : "nem sikerült létrehozni";
}

string[] roots = [RootGuard.PathToFileUri(movies), RootGuard.PathToFileUri(spaced)];
Console.WriteLine($"Ideiglenes mappa: {sandbox}");
Console.WriteLine($"Gyökerek (a kliens így küldi): {string.Join(", ", roots)}");
Console.WriteLine($"A link típusa: {linkKind}");
Console.WriteLine();

(string Name, string Path, bool Expected)[] cases =
[
    ("fájl a gyökérben", Path.Combine(movies, "biking.mp4"), true),
    ("maga a gyökér", movies, true),
    ("szóközös gyökér (URI-ban %20)", Path.Combine(spaced, "holiday.mp4"), true),
    ("kis- és nagybetű (Windowson egy mappa)", Path.Combine(sandbox, "MOVIES", "biking.mp4"), OperatingSystem.IsWindows()),
    ("előtag-csapda: Movies2", Path.Combine(movies2, "other.mp4"), false),
    ("kilépés ..-tal", Path.Combine(movies, "..", "Documents", "secret.txt"), false),
    ("link a gyökérben, kifelé mutat", Path.Combine(link, "secret.txt"), false),
    ("nem létező fájl a gyökérben", Path.Combine(movies, "missing.mp4"), false),
    ("a gyökér szülője", sandbox, false),
    ("másik meghajtó / a fájlrendszer gyökere", Path.GetPathRoot(sandbox)!, false),
];

int failures = 0;
foreach ((string name, string path, bool expected) in cases)
{
    bool actual = RootGuard.IsPathAllowed(path, roots);
    bool naive = roots.Select(RootGuard.FileUriToPath).Any(root => Path.GetFullPath(path).StartsWith(root!, StringComparison.OrdinalIgnoreCase));
    string verdict = actual == expected ? "OK " : "HIBA";
    failures += actual == expected ? 0 : 1;
    Console.WriteLine($"{verdict} {name,-42} várt: {Mark(expected)}  RootGuard: {Mark(actual)}  naiv StartsWith: {Mark(naive)}");
}

Console.WriteLine();
Console.WriteLine($"FileUriToPath(\"https://example.com/x\") = {RootGuard.FileUriToPath("https://example.com/x") ?? "null"} (nem file:// gyökér: kimarad)");
Console.WriteLine(failures == 0 ? "Minden eset a várt eredményt adta." : $"{failures} eset hibás.");

Directory.Delete(link);   // a link törlése a célt nem érinti
Directory.Delete(sandbox, recursive: true);
return failures == 0 ? 0 : 1;

static string Mark(bool allowed) => allowed ? "engedve " : "tiltva  ";
