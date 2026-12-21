# 05 – Roots

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/roots
- **Típus:** videó + szöveg, kód nélkül (kb. 2 perc).
- **A kód:** [`DocumentMcpServer/RootGuard.cs`](../../../DocumentMcpServer/RootGuard.cs): a lecke `is_path_allowed` mintájának C#-os megvalósítása, a 6. lecke eszközei erre épülnek
- **Pillanatkép:** [`code/05-RootGuard.cs`](code/05-RootGuard.cs)
- **Ellenőrző szkript:** [`code/05-rootguardcheck.cs`](code/05-rootguardcheck.cs), .NET 10-es fájlalapú alkalmazás (`dotnet run 05-rootguardcheck.cs`), MCP és Claude nélkül. A `#:project` direktívával közvetlenül a szerverprojekt `RootGuard` osztályát hívja. Kimenete: [`code/05-rootguardcheck-output.txt`](code/05-rootguardcheck-output.txt).
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A roots (gyökérmappák) azt adják meg, mely helyi fájlokhoz és mappákhoz férhet hozzá egy MCP szerver.** Olyan, mint egy engedélyrendszer („ezekhez a fájlokhoz hozzányúlhatsz”), de ennél többet is tud.

**A megoldott probléma:** egy videókonvertáló eszköz fájlútvonalat vár, és MP4-ből MOV-ot csinál. A felhasználó azt mondja: „alakítsd át a biking.mp4-et mov formátumba”. Claude csak a fájlnevet tudja átadni, és nincs módja átkutatni az egész fájlrendszert, hogy megtalálja. A felhasználó tudja, hogy a Movies mappában van, Claude nem. Teljes útvonalat követelni a felhasználótól működne, de kényelmetlen.

**A roots-szal a folyamat:**

1. A felhasználó kéri a konvertálást.
2. Claude meghívja a `list_roots` eszközt, és megnézi, mely mappákhoz fér hozzá.
3. A `read_dir` eszközzel átnézi ezeket a mappákat, és megkeresi a fájlt.
4. A konvertáló eszközt már a teljes útvonallal hívja.

Ez magától történik, a felhasználónak továbbra is elég annyit mondania, hogy „alakítsd át a biking.mp4-et”.

**Biztonság és határok:** a roots megmondja a szervernek, mely mappákban maradjon, de **ezt a szervernek magának kell betartania**. Ha csak az Asztal van engedélyezve, egy a gyökereit ellenőrző szerver a Dokumentumok vagy a Letöltések fájljait elutasítja, Claude pedig hibát kap, és szólhat a felhasználónak, hogy a fájl ebből a szerverből nem érhető el.

**A megvalósítás:** az MCP SDK nem kényszeríti ki a korlátozást. A szokásos minta egy `is_path_allowed()` segédfüggvény, amely megkapja a kért útvonalat, lekéri a gyökerek listáját, megnézi, hogy az útvonal valamelyik gyökér alá esik-e, és igazat vagy hamisat ad. Minden fájlt vagy mappát érintő eszköz ezzel kezd, a tényleges művelet előtt.

**Az előnyei:** felhasználóbarát (nem kell teljes útvonal), célzott keresés (Claude csak az engedélyezett mappákban keres, ezért gyorsabb), biztonság (nem nyúl véletlenül érzékeny fájlokhoz), rugalmasság (a gyökerek eszközön át vagy közvetlenül a promptba téve is átadhatók).

**A kurzus figyelmeztetése:** a 2026-07-28-as specifikáció elavulttá tette a roots-ot is.

## Python → C#

A leckében nincs kód, de a 6. lecke mintaprojektjében ott van a teljes `is_path_allowed`. Ennek a megfelelőjét írtam meg előre, hogy a 6. leckében az eszközökre és a kliensre lehessen figyelni.

| Python (`mcp_server.py`) | C# (`RootGuard`) |
|---|---|
| `requested_path = local_path(requested_path).resolve()`: a `..` és a linkek feloldása | `ResolveExisting`: `Path.GetFullPath`, majd szintenként a linkek feloldása (`ResolveLinkTarget(returnFinalTarget: true)`) |
| `if not requested_path.exists(): return False` | a `ResolveExisting` nem létező útvonalra `null`-t ad → `false` |
| `if requested_path.is_file(): requested_path = requested_path.parent` | `File.Exists` → `Path.GetDirectoryName` |
| `requested_path.relative_to(root_path)` (kivétel, ha nincs alatta) | `IsSameOrInside`: `Path.GetRelativePath(root, path)`; nincs alatta, ha `..`-tal kezdődik vagy abszolút (másik meghajtó) |
| `file_url_to_path(root.uri)` | `FileUriToPath`: `Uri.IsFile` → `LocalPath`; nem `file://` sémánál `null` |
| `await ctx.session.list_roots()` minden ellenőrzésnél | a gyökereket a hívó adja át (a 6. leckében a `McpServer.RequestRootsAsync`-ből), így a függvény MCP nélkül tesztelhető |

**A .NET-es különbség:** a .NET-ben nincs a Python `Path.resolve()`-nak (POSIX `realpath`) megfelelő hívás. A `FileSystemInfo.ResolveLinkTarget` csak az útvonal *utolsó* elemét oldja fel, a köztes mappákban lévő linket nem. Ezért a `ResolveExisting` szintenként építi fel az útvonalat, és minden szinten feloldja a linket. Körkörös linkek ellen mélységkorlátja van.

## A kód lényege

[`RootGuard.cs`](../../../DocumentMcpServer/RootGuard.cs) statikus osztály, MCP-függőség nélkül:

- `IsPathAllowed(requestedPath, rootUris)`: a kurzus `is_path_allowed`-je, ugyanazzal a viselkedéssel;
- `FileUriToPath(uri)` és `PathToFileUri(path)`: átalakítás `file://` URI és helyi útvonal között (a specifikáció szerint a gyökerek URI-ja `file://`-lal kezdődik; a szóköz `%20` lesz);
- a belső `ResolveExisting` és `IsSameOrInside` végzi a feloldást és a tartalmazás vizsgálatát.

Az ellenőrző szkript egy ideiglenes mappában felépít egy kis fájlrendszert: `Movies` (a gyökér), `Movies2`, `Documents`, `My Videos` (szóközös gyökér), és a `Movies`-ban egy linket a `Documents`-re. Tíz esetet néz meg, és mindegyiknél kiírja egy naiv `StartsWith`-ellenőrzés eredményét is.

## Kimenet

```text
Gyökerek (a kliens így küldi): file:///C:/Users/…/rootguardcheck-9d21e060/Movies, file:///C:/Users/…/rootguardcheck-9d21e060/My%20Videos
A link típusa: junction

OK  fájl a gyökérben                           várt: engedve   RootGuard: engedve   naiv StartsWith: engedve
OK  maga a gyökér                              várt: engedve   RootGuard: engedve   naiv StartsWith: engedve
OK  szóközös gyökér (URI-ban %20)              várt: engedve   RootGuard: engedve   naiv StartsWith: engedve
OK  kis- és nagybetű (Windowson egy mappa)     várt: engedve   RootGuard: engedve   naiv StartsWith: engedve
OK  előtag-csapda: Movies2                     várt: tiltva    RootGuard: tiltva    naiv StartsWith: engedve
OK  kilépés ..-tal                             várt: tiltva    RootGuard: tiltva    naiv StartsWith: tiltva
OK  link a gyökérben, kifelé mutat             várt: tiltva    RootGuard: tiltva    naiv StartsWith: engedve
OK  nem létező fájl a gyökérben                várt: tiltva    RootGuard: tiltva    naiv StartsWith: engedve
OK  a gyökér szülője                           várt: tiltva    RootGuard: tiltva    naiv StartsWith: tiltva
OK  másik meghajtó / a fájlrendszer gyökere    várt: tiltva    RootGuard: tiltva    naiv StartsWith: tiltva

FileUriToPath("https://example.com/x") = null (nem file:// gyökér: kimarad)
Minden eset a várt eredményt adta.
```

## Az eredmény értelmezése

**A `RootGuard` mind a tíz esetben a várt eredményt adta. A naiv `StartsWith` háromban engedett volna:**

- **Előtag-csapda:** a `…\Movies2\other.mp4` szövege a `…\Movies`-szal kezdődik, pedig egy másik mappa. A tartalmazást útvonal-szinten kell vizsgálni, nem szövegként.
- **Kifelé mutató link:** a `Movies\link-to-documents\secret.txt` szövegre a `Movies` alatt van, valójában a `Documents`-ben. A linkeket fel kell oldani az ellenőrzés előtt. A szimbolikus link Windowson fejlesztői módot vagy admin jogot kér, ezért a szkript junctiont hozott létre (`mklink /J`), a `RootGuard` azt is feloldotta.
- **Nem létező fájl:** a naiv ellenőrzés engedné, a kurzus mintája tiltja. Ennek ára is van: a minta új fájl létrehozására sem ad engedélyt, egy író eszközhöz a szülőmappát kellene vizsgálni.

**A `..`-os kilépést a naiv ellenőrzés is kiszűrte,** de csak azért, mert a szkript előtte `Path.GetFullPath`-t hívott. Egy valóban naiv, normalizálás nélküli `StartsWith` ezt is átengedné.

**A Windows-sajátosságokat** a `Path.GetRelativePath` kezeli: kis- és nagybetűt nem különböztet meg, más meghajtónál abszolút útvonalat ad. Ez Linuxon másképp viselkedik; a szkript a kis- és nagybetűs esetnél ezt figyelembe veszi.

## Amit magammal viszek

- **A roots kérés, nem kényszer.** A kliens csak megmondja, hol dolgozhat a szerver; a betartás a szerver kódjának felelőssége. Az SDK nem véd.
- **Útvonal-ellenőrzés három lépésben:** normalizálás (`..`), linkfeloldás, majd tartalmazás útvonal-szinten. Bármelyik kihagyása kijátszható. Ez nemcsak MCP-ben igaz, hanem minden olyan webes vagy API-s végpontnál, amely fájlnevet kap a felhasználótól (path traversal).
- **A .NET-ben a teljes linkfeloldást kézzel kell megírni,** mert a `ResolveLinkTarget` csak az utolsó elemre vonatkozik.
- **A tesztelhetőség miatt a gyökereket paraméterként kapja a függvény,** nem maga kéri le a klienstől. Így MCP nélkül, egy ideiglenes fájlrendszeren ki lehet próbálni.
- **A roots is elavult a 2026-07-28-as specifikációban.** Az útvonal-ellenőrzés viszont attól független, és ugyanígy kell bármilyen fájlt kezelő eszközhöz.

## Buktatók

- **Szimbolikus link Windowson:** a `Directory.CreateSymbolicLink` jogosultság nélkül nem megy. A szkript ilyenkor junctiont hoz létre, a `RootGuard` mindkettőt feloldja.

## Következő lépés

[6. lecke: Roots walkthrough](https://academy.claude.com/courses/model-context-protocol-advanced-topics/roots-walkthrough)
