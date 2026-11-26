# 54 – Accessing resources

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/accessing-resources
- **Típus:** kódos lecke (kb. 10 perc).
- **Alkalmazás:** [`DocumentMcpClient/`](../../DocumentMcpClient) (.NET 10, `ModelContextProtocol` 2.4.0, Anthropic 13.9.0)
- **A változás:**
  - [`DocumentMcpClient/McpDocumentClient.cs`](../../DocumentMcpClient/McpDocumentClient.cs): `ReadResourceAsync<T>`;
  - [`DocumentMcpClient/CliChat.cs`](../../DocumentMcpClient/CliChat.cs): `ListDocumentIdsAsync` és az `@` említés;
  - [`DocumentMcpClient/Program.cs`](../../DocumentMcpClient/Program.cs): a magában beírt `@` kilistázza a dokumentumokat.
- **Pillanatképek:** [`code/54-McpDocumentClient.cs`](code/54-McpDocumentClient.cs), [`code/54-CliChat.cs`](code/54-CliChat.cs), [`code/54-Program.cs`](code/54-Program.cs)
- **Állapot:** ✅ 2026-11-26

## Miről szól

Az erőforrásokkal a szerver adata közvetlenül a promptba kerülhet, eszközhívás nélkül. Ez hatékonyabb, mint ha Claude-nak egy eszközzel kellene lekérnie.

**A folyamat:** a felhasználó egy dokumentumra hivatkozik (`@report.pdf`). Az alkalmazás az MCP kliensen át lekéri az erőforrást a szervertől, és a tartalmát beteszi a Claude-nak küldött promptba.

**A kliens `read_resource` függvénye:**

```python
async def read_resource(self, uri: str) -> Any:
    result = await self.session().read_resource(AnyUrl(uri))
    resource = result.contents[0]

    if isinstance(resource, types.TextResourceContents):
        if resource.mimeType == "application/json":
            return json.loads(resource.text)

        return resource.text
```

A válasz egy `contents` lista. Általában csak az első eleme kell, ebben van az adat és a MIME-típus. A MIME-típus dönti el a feldolgozást: a JSON-ból Python-objektum lesz, a sima szöveg szöveg marad.

**A teszt a CLI-ben:** „What's in the @report.pdf document?” Az `@` gépelésekor automatikus kiegészítés kínálja a dokumentumokat. A kiválasztott dokumentum tartalma automatikusan bekerül a promptba, és Claude eszközhívás nélkül válaszol. Ez gyorsabb és hatékonyabb.

**Felelősségek szétválasztása:** a kliens a szerverrel kommunikál, az alkalmazás logikája azzal foglalkozik, hogyan használja az adatot.

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `session.read_resource(AnyUrl(uri))` | `Session.ReadResourceAsync(uri)` | Az SDK stringet is elfogad; `Uri`-t is lehetne, de a `docs://` sémához nem kell |
| `result.contents[0]` | `result.Contents.FirstOrDefault()` | Üres listára saját hibaüzenet |
| `isinstance(resource, types.TextResourceContents)` | `resource is not TextResourceContents textResource` | A Python-változat blob tartalomnál csendben `None`-t ad, nálunk `NotSupportedException` |
| `json.loads(resource.text)` → `Any` | `JsonSerializer.Deserialize<T>(textResource.Text)` | A hívó mondja meg a típust: `ReadResourceAsync<List<string>>("docs://documents")` |
| `return resource.text` | `textResource.Text is T text ? text : throw ...` | Szöveges tartalomhoz `T` = `string` |
| `prompt_toolkit` automatikus kiegészítés `@`-ra | Egy magában beírt `@` kilistázza a dokumentumokat | A `Console.ReadLine` nem tud kiegészítést; a lista ugyanabból az erőforrásból jön |

## A kód lényege

```csharp
public async Task<T?> ReadResourceAsync<T>(string uri, CancellationToken cancellationToken = default)
{
    ReadResourceResult result = await Session.ReadResourceAsync(uri, cancellationToken: cancellationToken);
    ResourceContents resource = result.Contents.FirstOrDefault()
        ?? throw new InvalidOperationException($"Az erőforrás üres: {uri}");

    if (resource is not TextResourceContents textResource)
        throw new NotSupportedException($"Bináris erőforrás ({resource.MimeType}) nem támogatott: {uri}");

    if (textResource.MimeType == "application/json")
        return JsonSerializer.Deserialize<T>(textResource.Text);

    return textResource.Text is T text
        ? text
        : throw new NotSupportedException($"A(z) {uri} szöveges erőforrás ({textResource.MimeType}), csak string-ként olvasható.");
}
```

A felhasználás a `CliChat`-ben (a 49. lecke óta megvolt, most kezdett működni):

```csharp
List<string> documentIds = await ListDocumentIdsAsync(cancellationToken);   // docs://documents, JSON → List<string>
foreach (string documentId in documentIds.Where(mentions.Contains))
{
    string? content = await documentClient.ReadResourceAsync<string>($"docs://documents/{documentId}", cancellationToken);
    parts.Add($"\n<document id=\"{documentId}\">\n{content}\n</document>\n");
}
```

## Kimenet

```text
Modell: claude-haiku-5-5. MCP szerverek: DocumentMCP 0.1.0. Eszközök: 2.
> @
   Dokumentumok: @deposition.md, @financials.docx, @outlook.pdf, @plan.md, @report.pdf, @spec.txt
> What's in the @report.pdf document?
   [1. kör: "end_turn", eszközhívás: nincs]

The report details the state of a 20m condenser tower.

> Compare @plan.md and @spec.txt in one sentence.
   [1. kör: "end_turn", eszközhívás: nincs]

The plan.md outlines the steps for the project's implementation, while spec.txt defines the technical requirements for the equipment.

> What is in @notes.md?
   [1. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → HIBA: Hiba: ["An error occurred invoking 'read_doc_contents': Doc with id notes.md not found"]]
   [2. kör: "end_turn", eszközhívás: nincs]

I couldn't find notes.md. The document doesn't seem to be available under that ID, so I can't tell you what's in it. Could you check the file name or confirm it's been uploaded?

> Tokenek: 4751 input, 255 output
```

**Költség:** a három kérdés összesen kb. $0,0006.

## Az eredmény értelmezése

- **Ugyanarra a kérdésre most egy kör kellett, nem kettő.** Az 52. leckében a „What is the contents of the report.pdf document?” kérdésre Claude előbb eszközt hívott (`tool_use`), és csak a második körben válaszolt. Most a dokumentum már a promptban volt, így az első körben `end_turn` lett, eszközhívás nélkül. Ez a lecke állítása: kevesebb oda-vissza, gyorsabb válasz.
- **Több említés is működik.** A `@plan.md` és a `@spec.txt` egyszerre került a promptba, két `<document>` blokkban, és Claude egy körben összevetette őket.
- **A nem létező dokumentum nem kerül a promptba,** mert a kliens csak a listában szereplő azonosítókat olvassa be. A `@notes.md`-nél ezért nem volt kontextus, és Claude a `read_doc_contents` eszközzel próbálkozott, amire a szerver hibát adott. Így az erőforrás és az eszköz kiegészíti egymást: ami a promptban van, azt nem kell lekérni, ami nincs, azt Claude megpróbálja.
- **A lista erőforrás kétszer is hasznos:** a magában beírt `@` kilistázza belőle a dokumentumokat (a kiegészítés helyett), és az említések szűrése is belőle dolgozik.
- **A válaszok nem hivatkoznak „a megadott kontextusra”,** ahogy a kurzus promptja kéri („Don't refer to or mention the provided context”).

## Amit magammal viszek

- **Erőforrással a kliens dönti el, mi kerüljön a kontextusba, eszközzel a modell.** Ha a felhasználó már megmondta, mi kell (`@report.pdf`), fölösleges egy eszközkörre bízni.
- **A MIME-típus a szerződés része.** A szerver `application/json`-t ír, és ebből tudja a kliens, hogy JSON-ként kell olvasni. C#-ban emellett a hívó adja meg a várt típust.
- **A szűrés a lista erőforrásból védi a promptot.** Csak létező dokumentum kerül bele, így egy elgépelt név nem okoz hibát az előkészítésben.

## Buktatók

- **A kurzus kódja szóközönként bontja a kérdést,** így az írásjellel végződő említés (például `@report.pdf?`) nem egyezik a dokumentum nevével, és nem kerül a promptba. Ilyenkor Claude az eszközzel olvassa el, tehát a válasz jó lesz, csak egy körrel több kell hozzá. Ezt a kódból látom, nem futtattam. A kurzussal való összevethetőség miatt nem változtattam rajta.
- **A Python-változat `Any`-t ad vissza,** C#-ban erre nincs jó megfelelő. Az `object` visszatérési érték a hívóra hagyná a típusellenőrzést, ezért lett generikus a metódus.
- **Az ismeretlen dokumentum olvasása az erőforrásnál kivétel (`McpProtocolException`),** nem hibaeredmény, mint az eszköznél (53. lecke). Az említéseknél ez nem fordul elő, mert csak listában szereplő azonosítót olvasunk.

## Következő lépés

[55. lecke: Defining prompts](https://academy.claude.com/courses/building-with-the-claude-api/defining-prompts)
