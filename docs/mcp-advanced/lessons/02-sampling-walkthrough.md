# 02 – Sampling walkthrough

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/sampling-walkthrough
- **Típus:** interaktív bemutató (kb. 15 perc). Hat lépésben végigvezet egy mintaprojekten (`server.py`, `client.py`), lépésenként kiemelt kóddal.
- **Alkalmazás:** [`DocumentMcpServer/`](../../../DocumentMcpServer) és [`DocumentMcpClient/`](../../../DocumentMcpClient)
- **A kód:** [`DocumentMcpServer/SamplingTools.cs`](../../../DocumentMcpServer/SamplingTools.cs) (új `summarize_document` eszköz, közös sampling-segédfüggvény); [`DocumentMcpClient/Program.cs`](../../../DocumentMcpClient/Program.cs) (új `--summarize` és `--summarize-document` kapcsoló)
- **Pillanatképek:** [`code/02-SamplingTools.cs`](code/02-SamplingTools.cs), [`code/02-Program.cs`](code/02-Program.cs)
- **Kimenet:** [`code/02-cli-output.txt`](code/02-cli-output.txt)
- **Állapot:** ✅ 2026-12-21

## Miről szól

Az 1. lecke samplingje egy kész mintaprojekten, hat lépésben. A projekt két fájl: egy „Demo Server” (`server.py`) a `summarize` eszközzel, és egy kliens (`client.py`), amely chat nélkül, közvetlenül meghívja az eszközt.

1. **A sampling indítása:** a szerveren, eszközhívás közben a `create_message()` hívással a szerver üzeneteket küld a nyelvi modellnek, a kliensen át.
2. **A sampling callback:** a kliensen meg kell írni egy callbacket. Ez megkapja a szerver üzeneteinek listáját.
3. **Üzenetformátumok:** a szerver üzenetei MCP-formátumúak, és nem biztos, hogy illeszkednek a használt LLM SDK-hoz. Az Anthropic SDK-hoz egy kis átalakító kód kell.
4. **A generált szöveg visszaadása:** a callback egy `CreateMessageResult`-ot ad vissza, benne a generált szöveggel.
5. **A callback bekötése:** a callbacket át kell adni a `ClientSession`-nek, különben a kliens nem jelzi a sampling képességet.
6. **Az eredmény felhasználása:** a szerver bármit kezdhet a visszakapott szöveggel. Beépítheti az eszköze munkafolyamatába, kérhet még egy samplinget, vagy egyszerűen visszaadhatja.

**A kurzus `client.py`-ja röviden:** `chat()` függvény, amely a `SamplingMessage`-eket Anthropic-üzenetekké alakítja (csak a szöveges `user` és `assistant` üzeneteket), meghívja a `messages.create`-et, és összefűzi a szöveges blokkokat. A `sampling_callback` ezt hívja, és `CreateMessageResult`-ba csomagolja. A `run()` elindítja a szervert (`uv run server.py`), átadja a callbacket a `ClientSession`-nek, meghívja a `summarize` eszközt `"lots of text"` bemenettel, és kiírja az eredményt.

## Python → C#

| Lépés | Python (kurzus) | Nálam (.NET) |
|---|---|---|
| 1. Indítás | `ctx.session.create_message(...)` | `server.SampleAsync(...)` a közös `SampleSummaryAsync` segédben (1. lecke) |
| 2. Callback | `async def sampling_callback(context, params)` | `SamplingHandler.HandleAsync` (1. lecke) |
| 3. Átalakítás | `chat()`: szöveges `user`/`assistant` üzenetek → `{"role", "content"}` szótár; a többit **csendben eldobja** | `SamplingHandler.ToMessageParam`: `UserMessageParam` / `AssistantMessageParam`; nem szöveges tartalomnál **hibát dob** |
| 3. A Claude-hívás | `messages.create(model, messages, max_tokens)`, a `max_tokens` a `chat()` saját alapértéke (4000) | `ClaudeChat.SendAsync(messages, system: request.SystemPrompt, maxTokens: request.MaxTokens)` |
| 4. Visszaadás | `CreateMessageResult(role, model, content=TextContent(...))` | ugyanez, plusz `StopReason` (`endTurn` vagy `maxTokens`) |
| 5. Bekötés | `ClientSession(read, write, sampling_callback=...)` | `McpClientOptions.Handlers.SamplingHandler` a `McpDocumentClient`-ben |
| 6. Felhasználás | a `summarize` visszaadja a szöveget | a `summarize` is; az új `summarize_document` pedig beépíti a saját munkafolyamatába |
| A kliens futtatása | `client.py`: `call_tool("summarize", {"text_to_summarize": "lots of text"})` | `dotnet run --project DocumentMcpClient -- --summarize "lots of text"` |

**Két eltérés a kurzus kliensétől, szándékosan:**

- **A kurzus `chat()`-je figyelmen kívül hagyja a szerver `system_prompt`-ját és `max_tokens`-ét.** A szerver „You are a helpful research assistant” rendszerpromptja így el sem jut Claude-hoz, és a keretet is a kliens alapértéke adja. A specifikáció szerint a `maxTokens`-t a kliensnek tiszteletben kell tartania, a rendszerpromptot módosíthatja vagy elhagyhatja. Nálam mindkettő átmegy.
- **A kurzus a nem szöveges üzeneteket csendben kihagyja,** ami félrevezető választ adhat (Claude a beszélgetés egy részét nem látja). Nálam ilyenkor hiba megy vissza a szervernek.

## A kód lényege

**Szerver ([`SamplingTools.cs`](../../../DocumentMcpServer/SamplingTools.cs)):** az 1. lecke `summarize` eszközének törzse egy privát `SampleSummaryAsync` segédbe került, a hibakezeléssel együtt. Erre épül két eszköz:

- `summarize`: a kurzus eszköze, változatlanul;
- `summarize_document` (új, a 6. lépéshez): a szerver előbb a saját adatából dolgozik (beolvassa a dokumentumot a `DocumentStore`-ból), csak utána kér samplinget, és az eredményt keretbe foglalja (`Summary of report.pdf (54 characters): …`). Ez az 1. lecke Wikipédiás kutatóeszközének mintája kicsiben: a szerver végzi a saját munkáját, a nyelvi modellt a kliens adja. Ismeretlen dokumentumnál sampling nélkül, rendes eszközhibával áll meg.

Az osztály emiatt már nem statikus: konstruktorban kapja a `DocumentStore`-t, mint a `DocumentTools`. Az `McpServer` paramétert továbbra is hívásonként az SDK adja.

**Kliens ([`Program.cs`](../../../DocumentMcpClient/Program.cs)):** két új kapcsoló, a kurzus `client.py`-jának megfelelője. Chat és „fő” Claude nélkül csatlakozik a szerverhez, meghívja az eszközt, kiírja az eredményt és a tokeneket. A sampling-kérést ugyanaz a `SamplingHandler` szolgálja ki, jóváhagyással.

```powershell
dotnet run --project DocumentMcpClient -- --summarize "lots of text"
dotnet run --project DocumentMcpClient -- --summarize-document report.pdf
```

## Kimenet

```text
===== 1) --summarize "lots of text"   (a kurzus client.py-jának bemenete, szó szerint)
   [sampling-kérés a szervertől: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”]
   [üzenet (49 karakter): Please summarize the following text: lots of text]
   Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n) i
[summarize eredménye, isError=False]
It looks like your message contains only the placeholder "lots of text" rather than the actual content you meant to share. Could you paste the full text you'd like me to summarize? Once I have it, I'll provide a concise summary.
Tokenek: 33 input, 70 output (benne 1 sampling-kérés)
kilépési kód: 0

===== 2) --summarize-document report.pdf
   [sampling-kérés a szervertől: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”]
   [üzenet (91 karakter): Please summarize the following text: The report details the state of a 20m condenser tower.]
   Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n) i
[summarize_document eredménye, isError=False]
Summary of report.pdf (54 characters):
The report describes the current condition of a 20-meter condenser tower.
Tokenek: 45 input, 78 output (benne 1 sampling-kérés)
kilépési kód: 0

===== 3) --summarize-document missing.pdf   (nincs ilyen dokumentum)
[summarize_document eredménye, isError=True]
An error occurred invoking 'summarize_document': Doc with id missing.pdf not found
Tokenek: 0 input, 0 output (benne 0 sampling-kérés)
kilépési kód: 1
```

## Az eredmény értelmezése

- **A kurzus bemenetére („lots of text”) Claude visszakérdezett,** mert felismerte, hogy ez helyőrző, nem valódi szöveg. Tanulság: a sampling válasza nem feltétlenül az, amit a szerver vár. A szerver ezt a szöveget gondolkodás nélkül eszközeredményként adja vissza, egy valódi munkafolyamatban pedig ellenőrizni kellene, használható-e.
- **A `summarize_document` mutatja a 6. lépést:** a szerver a saját adatából dolgozott, a modellt csak az összefoglaláshoz kérte el, és az eredményt a saját formátumába tette.
- **Ismeretlen dokumentumnál nem indult sampling** (0 token): a szerver a saját ellenőrzését a drága lépés előtt végzi el. A kliens a hibát rendes eszközhibaként kapta, és 1-es kóddal lépett ki.
- **Chat nélkül a tokenek csak a samplingből jönnek** (33 + 70 és 45 + 78). Az 1. lecke chates futásában ugyanez a munka 7791 input token volt, mert ott a „fő” Claude két köre is számít.

## Amit magammal viszek

- **A kliens a sampling-kérés kapuőre.** A szerver promptját, rendszerpromptját és keretét a kliens kapja meg, ő dönt, mit enged át belőle. Ugyanaz az MCP-kérés kliensenként másképp teljesülhet: a kurzus kliense például a rendszerpromptot el sem küldi.
- **Az MCP- és az LLM-üzenetformátum külön világ,** egy vékony átalakító réteg kell köztük. Ide tartozik az is, mi legyen a nem támogatott tartalommal: csendben eldobni rosszabb, mint hibát adni.
- **A sampling eredményét a szervernek is ellenőriznie kellene,** mert a modell visszakérdezhet vagy elutasíthat, és az is szöveg. A „lots of text” futás ezt jól megmutatta.
- **Drága lépés előtt a saját ellenőrzés:** a `summarize_document` előbb megnézi, létezik-e a dokumentum, és csak utána kér modellt.

## Buktatók

- **`or`-mintában nem lehet változót deklarálni** (CS8780): az `args is ["--summarize", string text] or [...]` nem fordul. Javítás: eldobó minták (`_`), az érték az `args[1]`-ből. A sikertelen build után a régi bináris futott, és a kapcsolókat szerverprojekt-útvonalnak nézte („The provided file path does not exist: …\--summarize”). Tanulság: a build eredményét futtatás előtt ellenőrizni kell.

## Következő lépés

[3. lecke: Log and progress notifications](https://academy.claude.com/courses/model-context-protocol-advanced-topics/log-and-progress-notifications)
