# 53 – Defining resources

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/defining-resources
- **Típus:** kódos lecke (kb. 10 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../DocumentMcpServer) (.NET 10, `ModelContextProtocol` 2.4.0)
- **Az erőforrások:** [`DocumentMcpServer/DocumentResources.cs`](../../DocumentMcpServer/DocumentResources.cs), a regisztráció: [`DocumentMcpServer/Program.cs`](../../DocumentMcpServer/Program.cs) (`WithResourcesFromAssembly()`)
- **Pillanatképek:** [`code/53-DocumentResources.cs`](code/53-DocumentResources.cs), [`code/53-Program.cs`](code/53-Program.cs)
- **Ellenőrző szkript:** [`code/53-resourcecheck.cs`](code/53-resourcecheck.cs), egy .NET 10-es fájlalapú alkalmazás (`dotnet run 53-resourcecheck.cs -- <szerver.csproj>`), amely Claude nélkül, közvetlenül az MCP protokollon olvassa az erőforrásokat
- **Állapot:** ✅ 2026-11-26

## Miről szól

Az MCP szerver **erőforrásai (resources)** adatot adnak a kliensnek, mint egy HTTP szerver GET-kezelői. Akkor valók, amikor információt kell lekérni, nem műveletet végezni.

**A példa egy `@dokumentumnév` említés funkció,** amelyhez két művelet kell:

- az összes dokumentum listája, az automatikus kiegészítéshez, amikor a felhasználó `@`-ot gépel;
- egy dokumentum tartalma: amikor az üzenetben említés van, a kliens a tartalmat automatikusan beteszi a Claude-nak küldött promptba.

**A működés kérés-válasz:** a kliens egy `ReadResourceRequest`-et küld egy URI-val, a szerver visszaadja az adatot. Az URI az erőforrás címe.

**Kétféle erőforrás van:**

- **közvetlen (direct):** statikus URI, például `docs://documents`;
- **sablonos (templated):** paraméteres URI, például `docs://documents/{doc_id}`. A Python SDK a paramétert kiolvassa az URI-ból, és kulcsszavas argumentumként adja át a függvénynek.

```python
@mcp.resource("docs://documents", mime_type="application/json")
def list_docs() -> list[str]:
    return list(docs.keys())

@mcp.resource("docs://documents/{doc_id}", mime_type="text/plain")
def fetch_doc(doc_id: str) -> str:
    if doc_id not in docs:
        raise ValueError(f"Doc with id {doc_id} not found")
    return docs[doc_id]
```

**A MIME-típus** jelzi a kliensnek, milyen adat jön (`application/json`, `text/plain` vagy bármi más). A Python SDK a visszatérési értéket automatikusan szerializálja. Az inspectorban a közvetlen erőforrások a Resources, a sablonosak a Resource Templates listában jelennek meg.

**A lényeg:** az erőforrás adatot ad, az eszköz műveletet végez. Statikus adathoz közvetlen, paraméteres lekérdezéshez sablonos erőforrás kell.

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `@mcp.resource("docs://documents", mime_type=...)` | `[McpServerResource(UriTemplate = "docs://documents", Name = "list_docs", MimeType = "application/json")]` | Az osztályon `[McpServerResourceType]`, a regisztráció `WithResourcesFromAssembly()` |
| A függvény neve (`list_docs`) | `Name = "list_docs"` | Enélkül a metódus neve lenne (`ListDocuments`) |
| `-> list[str]`, az SDK JSON-ná alakítja | `JsonSerializer.Serialize(store.Ids)`, a metódus `string`-et ad | **A C# SDK nem szerializál JSON-ná:** egy `IEnumerable<string>`-ből elemenként külön szöveges tartalmat csinálna (az SDK dokumentációja szerint) |
| `{doc_id}` → `doc_id: str` kulcsszavas argumentum | `{doc_id}` → `string doc_id` paraméter | **A kötés név szerinti:** egy `docId` nevű paraméter kötetlen marad (lásd Buktatók) |
| `raise ValueError(...)` | `throw new McpProtocolException(message, McpErrorCode.InvalidParams)` | Az erőforrás hibája JSON-RPC hiba, nem `isError` eredmény; ismeretlen erőforrásra az SDK az `InvalidParams` (-32602) kódot ajánlja |
| – | `[Description(...)]` | A leírás bekerül a `resources/list` válaszába |

## A kód lényege

```csharp
[McpServerResourceType]
public sealed class DocumentResources(DocumentStore store)
{
    [McpServerResource(UriTemplate = "docs://documents", Name = "list_docs", MimeType = "application/json")]
    [Description("The ids of all documents, as a JSON array of strings.")]
    public string ListDocuments() => JsonSerializer.Serialize(store.Ids);

    [McpServerResource(UriTemplate = "docs://documents/{doc_id}", Name = "fetch_doc", MimeType = "text/plain")]
    [Description("The contents of a single document.")]
    public string FetchDocument(string doc_id)
    {
        try { return store.Read(doc_id); }
        catch (KeyNotFoundException ex) { throw new McpProtocolException(ex.Message, McpErrorCode.InvalidParams); }
    }
}
```

## Kimenet (az ellenőrző szkript)

```text
Szerver: DocumentMCP 0.1.0
Képességek: {"resources":{"subscribe":null,"listChanged":true},"tools":{"listChanged":true},...}
--- resources/list
{"name":"list_docs","uri":"docs://documents","description":"The ids of all documents, as a JSON array of strings.","mimeType":"application/json",...}
--- resources/templates/list
{"name":"fetch_doc","uriTemplate":"docs://documents/{doc_id}","description":"The contents of a single document.","mimeType":"text/plain",...}
--- resources/read
docs://documents → [{"uri":"docs://documents","mimeType":"application/json","text":"[\"deposition.md\",\"financials.docx\",\"outlook.pdf\",\"plan.md\",\"report.pdf\",\"spec.txt\"]"}]
docs://documents/report.pdf → [{"uri":"docs://documents/report.pdf","mimeType":"text/plain","text":"The report details the state of a 20m condenser tower."}]
docs://documents/missing.pdf → McpProtocolException (-32602 InvalidParams): Request failed (remote): Doc with id missing.pdf not found
docs://other → McpProtocolException (-32602 InvalidParams): Request failed (remote): Unknown resource URI: 'docs://other'
```

**Az első futás, még `string docId` paraméterrel:**

```text
docs://documents/report.pdf → McpProtocolException (-32603 InternalError): Request failed (remote): An error occurred.
docs://documents/missing.pdf → McpProtocolException (-32603 InternalError): Request failed (remote): An error occurred.
```

## Az eredmény értelmezése

- **A szerver most már erőforrás-képességet is hirdet** (`"resources":{"listChanged":true}`) a kézfogáskor. Ebből tudja a kliens (és az inspector), hogy van mit listáznia. A `prompts` még `null`, az az 55. lecke.
- **A két erőforrás külön listában jelenik meg,** ahogy a lecke mondja. A közvetlen a `resources/list`, a sablonos a `resources/templates/list` válaszában. Az SDK a sablon alapján dönti el, melyik melyik: ha van benne `{…}` változó, sablonos.
- **A válasz egy tartalomlista,** mindegyik elemben benne van az URI, a MIME-típus és a szöveg. A kliens a `mimeType` alapján dönti el, hogy JSON-ként olvassa-e (`application/json`) vagy sima szövegként (`text/plain`). Ezt csinálja majd az 54. leckében a `ReadResourceAsync`.
- **A lista erőforrás szövege JSON-tömb,** pontosan az, amit a Python SDK is küldene. Ezért kellett kézzel szerializálni.
- **Az erőforrás hibája nem olyan, mint az eszközé.** Az eszköz hibája `isError` eredmény, amit Claude elolvashat (50. lecke). Az erőforrásé JSON-RPC hiba, a kliens kivételt kap. Ez logikus: erőforrást a kliens kódja olvas, nem a modell, így a hibát a kódnak kell kezelnie.
- **Az ismeretlen URI-ra (`docs://other`) maga az SDK válaszol** `InvalidParams`-szal, nekünk nem kell kezelni.

## Amit magammal viszek

- **Az erőforrás a kliensalkalmazásnak szól, az eszköz a modellnek.** Az erőforrást a kliens kódja olvassa (például egy `@mention`-höz), az eszközt Claude hívja.
- **A C# SDK másképp alakítja át a visszatérési értéket, mint a Python.** JSON-t magam szerializálok, és a `MimeType`-pal jelzem.
- **Az URI-sablon változója és a paraméter neve egyezzen meg.** Ha nem, az SDK nem jelez hibát indításkor, csak futáskor ad egy általános hibát.

## Buktatók

- **A `{doc_id}` sablonváltozó nem kötődik a `docId` paraméterhez.** Az első futásban mindkét dokumentumlekérés `InternalError`-t adott, „An error occurred” üzenettel. A kliens felé az SDK elrejti a belső kivétel részleteit, így a valódi ok nem derült ki belőle.
  - Két megoldás lehetséges: a sablont `{docId}`-ra írni, vagy a paramétert `doc_id`-ra. A kurzus URI-sablonját tartottam meg, mert a kliensek ezt látják.
  - A C#-ban szokatlan nevet egy megjegyzés és egy `#pragma warning disable IDE1006` indokolja.
- **Az eszközparaméterek nevét az 50. leckében az SDK camelCase-re fordította a sémában** (`docId`). Az erőforrás-sablonnál ilyen átalakítás nincs, ott a név szó szerint számít.
- **A `#:property PublishAot=false` most is kellett** az ellenőrző szkripthez, ahogy az 50. leckében.

## Következő lépés

[54. lecke: Accessing resources](https://academy.claude.com/courses/building-with-the-claude-api/accessing-resources)
