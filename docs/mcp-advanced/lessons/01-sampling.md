# 01 – Sampling

- **Lecke:** https://academy.claude.com/courses/model-context-protocol-advanced-topics/sampling
- **Típus:** szöveges lecke kóddal (kb. 19 perc).
- **Alkalmazás:** [`DocumentMcpServer/`](../../../DocumentMcpServer) és [`DocumentMcpClient/`](../../../DocumentMcpClient) (.NET 10, `ModelContextProtocol` 2.4.0)
- **A kód:** a szerver eszköze: [`DocumentMcpServer/SamplingTools.cs`](../../../DocumentMcpServer/SamplingTools.cs); a kliens kezelője: [`DocumentMcpClient/SamplingHandler.cs`](../../../DocumentMcpClient/SamplingHandler.cs); a bekötés: [`McpDocumentClient.cs`](../../../DocumentMcpClient/McpDocumentClient.cs) és [`Program.cs`](../../../DocumentMcpClient/Program.cs)
- **Pillanatképek:** [`code/01-SamplingTools.cs`](code/01-SamplingTools.cs), [`code/01-SamplingHandler.cs`](code/01-SamplingHandler.cs), [`code/01-Program.cs`](code/01-Program.cs)
- **Ellenőrző szkript:** [`code/01-samplingcheck.cs`](code/01-samplingcheck.cs), .NET 10-es fájlalapú alkalmazás (`dotnet run 01-samplingcheck.cs -- <szerver.csproj>`). Claude nélkül, kamu kezelővel járja végig a sampling oda-vissza útját, mindkét protokollverzión. Kimenete: [`code/01-samplingcheck-output.txt`](code/01-samplingcheck-output.txt).
- **Claude-os futás kimenete:** [`code/01-cli-output.txt`](code/01-cli-output.txt)
- **Állapot:** ✅ 2026-12-21

## Miről szól

**A sampling azt jelenti, hogy egy MCP szerver a kapcsolódó kliensen keresztül használ nyelvi modellt.** A szerver nem hívja Claude-ot közvetlenül. Megkéri a klienst, hogy hívja meg helyette, és visszakapja a generált szöveget.

**A példa egy kutatóeszköz,** amely letölti a Wikipédia-cikkeket, és össze kellene foglalnia őket. Két lehetőség van:

1. **Közvetlen hozzáférés:** a szervernek saját Claude-hozzáférés kell: API-kulcs, hitelesítés, költségkezelés és a teljes Claude-integráció. Működik, de sokkal bonyolultabb.
2. **Sampling:** a szerver megírja a promptot, és a klienstől kéri a generálást. A kliensnek amúgy is van kapcsolata Claude-dal.

**A folyamat:**

1. A szerver elvégzi a saját munkáját (pl. letölti a cikkeket).
2. Megírja a promptot.
3. Sampling-kérést küld a kliensnek (`sampling/createMessage`).
4. A kliens meghívja Claude-ot a prompttal.
5. A kliens visszaadja a generált szöveget a szervernek.
6. A szerver beépíti a saját válaszába.

**Az előnyei:** egyszerűbb szerver (nincs LLM-integráció), a tokenek költsége a kliensé, a szervernek nem kell API-kulcs. Ezért a **nyilvános MCP szervereknél** a leghasznosabb: a szerver üzemeltetője nem fizeti minden felhasználó MI-használatát, mindenki a saját kulcsán fut.

**A kurzus figyelmeztetése:** a lecke példájában a kliens callbackje minden kérést elfogad, és mindegyik a mi API-kulcsunkra megy. Idegen szerverhez kapcsolódva a felhasználó lássa és utasíthassa el a kéréseket, és korlátozni kell, milyen gyakran kérhet a szerver.

## Python → C#

| Python (kurzus) | C# (`ModelContextProtocol` 2.4.0) |
|---|---|
| `@mcp.tool()` + `async def summarize(text_to_summarize: str, ctx: Context)` | `[McpServerTool(Name = "summarize")]` + `static async Task<string> SummarizeAsync(McpServer server, string textToSummarize, CancellationToken ct)`. Az `McpServer` és a `CancellationToken` paramétert az SDK tölti ki, a sémában nem jelennek meg. |
| `await ctx.session.create_message(messages=[...], max_tokens=4000, system_prompt=...)` | `await server.SampleAsync(new CreateMessageRequestParams { Messages = [...], MaxTokens = 4000, SystemPrompt = ... }, ct)` |
| `SamplingMessage(role="user", content=TextContent(type="text", text=prompt))` | `new SamplingMessage { Role = Role.User, Content = [new TextContentBlock { Text = prompt }] }`. Itt a `Content` lista. |
| `result.content.type == "text"` → `result.content.text` | `result.Content.OfType<TextContentBlock>()`. A válasz is lista, a szöveges blokkokat fűzöm össze. |
| `raise ValueError("Sampling failed")` | `throw new McpException("Sampling failed")`. Csak az `McpException` üzenete jut el a klienshez, és rendes eszközhiba (`isError`) lesz belőle. |
| `async def sampling_callback(context, params)` | `McpClientOptions.Handlers.SamplingHandler`, aláírása: `(CreateMessageRequestParams?, IProgress<ProgressNotificationValue>, CancellationToken) → ValueTask<CreateMessageResult>` |
| `ClientSession(read, write, sampling_callback=sampling_callback)` | `McpClient.CreateAsync(transport, options)`. Ha van `SamplingHandler`, a kliens jelzi a sampling képességet. |
| `CreateMessageResult(role="assistant", model=model, content=TextContent(...))` | `new CreateMessageResult { Role = Role.Assistant, Model = model, Content = [new TextContentBlock { ... }], StopReason = "endTurn" }` |

Egy eltérés a sémában: a C# SDK a paraméterneveket camelCase-re fordítja, ezért az eszköz bemenete `textToSummarize` (a kurzusban `text_to_summarize`). A meglévő eszközöknél (`docId`) is így van.

## A kód lényege

**Szerver ([`SamplingTools.cs`](../../../DocumentMcpServer/SamplingTools.cs)):** a kurzus `summarize` eszköze, szó szerint ugyanazzal a prompttal (`Please summarize the following text:`) és rendszerprompttal (`You are a helpful research assistant`). A `WithToolsFromAssembly()` magától felveszi, a `Program.cs`-hez nem kellett nyúlni. Két hibaágat kezel, mindkettőből rendes eszközhiba lesz:

- `InvalidOperationException`: a kliens nem jelezte a sampling képességet;
- `McpProtocolException`: a kliens hibát válaszolt, például a felhasználó elutasította a kérést. Ha ezt nem kapom el, az egész `tools/call` protokollhibává válik (lásd Buktatók).

**Kliens ([`SamplingHandler.cs`](../../../DocumentMcpClient/SamplingHandler.cs)):** a kurzus `sampling_callback`-je, két védelemmel, amit a lecke ajánl:

- **jóváhagyás:** minden kérés előtt egy `approve` függvény dönt. A CLI-ben ez kiírja a kérés adatait (max_tokens, rendszerprompt, az üzenet eleje), és megkérdezi: „Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n)”;
- **korlát:** egy munkamenetben legfeljebb 10 kérés teljesül.

A kezelő a szerver üzeneteit Claude üzeneteivé alakítja, és a `ClaudeChat.SendAsync`-kel hívja Claude-ot. A szerver `MaxTokens` értékét tiszteletben tartja (a specifikáció ezt előírja), és csonka válasznál `maxTokens` leállási okot küld vissza. A sampling tokenjei is a `ClaudeChat` számlálójába kerülnek, a kilépéskor kiírt összesítés külön mutatja a sampling-kérések számát.

A CLI ezen kívül kiírja az egyeztetett protokollverziót is, mert ettől függ, hogyan utazik a sampling (lásd lent).

## Kimenet

### Ellenőrzés Claude nélkül (`01-samplingcheck.cs`)

```text
===== Kért protokollverzió: alapértelmezett (a legújabb)
--- 1) jóváhagyott sampling
   egyeztetett protokoll: 2026-07-28
   [kliens] sampling-kérés: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”, 1 üzenet
   [kliens] az üzenet: Please summarize the following text: ⏎ Az MCP egy nyílt szabvány. ⏎ A szerver eszközöket kínál.
   [eszköz eredménye] isError=False: KAMU ÖSSZEFOGLALÓ
--- 2) elutasított sampling
   egyeztetett protokoll: 2026-07-28
   [a CallToolAsync kivételt dobott] McpException: User rejected sampling request
--- 3) sampling-kezelő nélküli kliens
   egyeztetett protokoll: 2026-07-28
   [eszköz eredménye] isError=True: An error occurred invoking 'summarize': Sampling failed: the client does not support sampling.
===== Kért protokollverzió: 2025-11-25
--- 1) jóváhagyott sampling
   egyeztetett protokoll: 2025-11-25
   [kliens] sampling-kérés: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”, 1 üzenet
   [kliens] az üzenet: Please summarize the following text: ⏎ Az MCP egy nyílt szabvány. ⏎ A szerver eszközöket kínál.
   [eszköz eredménye] isError=False: KAMU ÖSSZEFOGLALÓ
--- 2) elutasított sampling
   egyeztetett protokoll: 2025-11-25
   [eszköz eredménye] isError=True: An error occurred invoking 'summarize': Sampling failed: Request failed (remote): User rejected sampling request
--- 3) sampling-kezelő nélküli kliens
   egyeztetett protokoll: 2025-11-25
   [eszköz eredménye] isError=True: An error occurred invoking 'summarize': Sampling failed: the client does not support sampling.
```

### A CLI-chat Claude-dal

Két kérés `claude-haiku-5-5`-tel: az elsőnél jóváhagytam a samplinget, a másodiknál elutasítottam. A teljes kimenet: [`code/01-cli-output.txt`](code/01-cli-output.txt). A hosszú bemeneti szöveget itt rövidítettem.

```text
Modell: claude-haiku-5-5. MCP szerverek: DocumentMCP 0.1.0 (protokoll: 2026-07-28). Eszközök: 3.
> Foglald össze a summarize eszközzel ezt a szöveget: A Model Context Protocol (MCP) egy nyílt szabvány, […] távolról HTTP-n.
   [1. kör: "tool_use", eszközhívás: 1]
   [sampling-kérés a szervertől: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”]
   [üzenet (596 karakter): Please summarize the following text: A Model Context Protocol (MCP) egy nyílt szabvány, amely egységes módon köti össze a nyelvi modelleket külső adatforrásokka…]
   Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n) i
   [eszköz: summarize → ["The text, written in Hungarian, describes the Model Context Protocol (MCP), an open standard […]
- **How it works:** An MCP server offers tools, resources, and prompts, and the client makes them available to the model.
- **Main advantage:** A server only needs to be written once […]
- **Communication:** Messages use JSON-RPC. Locally, they travel over standard input and output; remotely, they use HTTP."]]
   [2. kör: "end_turn", eszközhívás: nincs]

A Model Context Protocol (MCP) egy nyílt szabvány, amely egységesen köti össze a nyelvi modelleket külső adatforrásokkal és eszközökkel. […]

> Most foglald össze ugyanezt a szöveget még egyszer a summarize eszközzel, egyetlen mondatban.
   [1. kör: "tool_use", eszközhívás: 1]
   [sampling-kérés a szervertől: max_tokens=4000, rendszerprompt: „You are a helpful research assistant”]
   [üzenet (631 karakter): Please summarize the following text: A Model Context Protocol (MCP) egy nyílt szabvány, […]]
   Engedélyezed a Claude-hívást a te API-kulcsodon? (i/n) n
   [eszköz: summarize → HIBA: Hiba: User rejected sampling request]
   [2. kör: "end_turn", eszközhívás: nincs]

A summarize eszköz hívását a kliens elutasította ("User rejected sampling request"), ezért nem kaptam vissza összefoglalót. Nem próbáltam újra, mert a elutasítás valószínűleg szándékos volt.

Ha megfelel, egy mondatos összefoglalót is írhatok a saját szövegemmel, nem az eszközzel: […]

> Tokenek: 7791 input, 1595 output (benne 1 sampling-kérés)
```

## Az eredmény értelmezése

**A jóváhagyott eset mindkét protokollon ugyanaz:** a szerver promptja és paraméterei változatlanul érkeznek a klienshez, a kliens szövege pedig az eszköz eredménye lesz.

**Az elutasításnál viszont kiderül, hogy a sampling a két protokollon máshogy utazik:**

- **2025-11-25 (amit a kurzus tanít):** a szerver a `tools/call` feldolgozása közben külön kérést küld a kliensnek (`sampling/createMessage`), és megvárja a választ. Az elutasítás hibaválaszként ér vissza a szerverhez, ott a `SampleAsync` `McpProtocolException`-t dob, és a szerver dönti el, mi legyen vele. Nálam rendes eszközhiba lesz belőle.
- **2026-07-28 (az SDK alapértelmezése):** a szerver nem indít kérést. A `tools/call` válasza azt jelzi, hogy a befejezéshez bemenet kell, és ebben benne van a sampling-kérés (MRTR, *multi round-trip request*, a kódban `InputRequiredResult` és `InputRequest`). A kliens SDK-ja ezt még a `CallToolAsync`-en belül feloldja: meghívja a `SamplingHandler`-t, és a válasszal újra elküldi a `tools/call`-t. Ezért a kezelő kivétele **a kliens saját `CallToolAsync` hívásából** jön ki, a szerverhez nem jut el.

**A CLI-ben ez nem okoz gondot:** a `ClaudeChat` eszközciklusa minden kivételt `is_error` eszközeredménnyé alakít, így Claude mindkét protokollon azt látja, hogy az összefoglalás nem sikerült, és miért.

**A Claude-os futásban két Claude-hívás dolgozik egy kérésen.** A „fő” Claude dönt az eszközhívásról. A szerver a `summarize` eszközben a kliensen át egy második hívást kér, ez írja az összefoglalót. Mindkettő a kliens kulcsán és számlálóján fut: a 7791 input token a két kör és a sampling-hívás együtt.

**Megfigyelések:**

- **A sampling-hívás angolul válaszolt,** mert a szerver promptja angol („Please summarize…”), és a rendszerprompt sem kér magyart. A fő Claude a végső válaszban visszafordította magyarra. Egy valódi szerverben a nyelvet a promptban kellene megadni, vagy a kliensre bízni.
- **A második kérésnél 631 karakteres lett az üzenet** az első 596-jával szemben, ugyanarra a szövegre. A fő Claude a `textToSummarize`-ba valószínűleg az „egy mondatban” kérést is beleírta. A szerver promptja ugyanis nem ad helyet ilyen utasításnak: amit a fő Claude a samplingnek üzenni akar, csak a szövegbe tudja tenni.
- **Az elutasítást Claude helyesen kezelte:** nem hívta újra az eszközt, megnevezte az okot, és felajánlotta, hogy eszköz nélkül összefoglalja. A jóváhagyás tehát tényleg a felhasználó kezében van, a modell nem kerüli meg.

## Amit magammal viszek

- **A sampling a költséget és az integrációt a kliensre teszi.** Nyilvános MCP szervernél ez a lényeg: a szerver üzemeltetője nem fizeti a felhasználók tokenjeit, és nem kell API-kulcsot tárolnia.
- **A kliens oldalán a sampling biztonsági kérdés.** Egy idegen szerver a mi kulcsunkon generáltat, és a promptot is ő írja. Ezért jóváhagyás és darabszám-korlát kell; élesben költségkeret is.
- **A sampling a 2026-07-28-as specifikációban elavult (SEP-2577).** Új szervernél nem erre építenék. Interjún érdemes tudni, mi volt a célja, és hogy az új protokoll a szerver által indított kéréseket a kliens kérésén belüli oda-vissza úttá (MRTR) alakította.
- **A C# SDK mindkét protokollt beszéli, és a különbséget elrejti** a jóváhagyott esetben. A hibakezelésnél viszont nem mindegy, melyik fut: érdemes kiírni az egyeztetett verziót (`NegotiatedProtocolVersion`).

## Buktatók

- **Az elutasított sampling a régi protokollon az egész `tools/call`-t protokollhibává tette.** Az első változat csak az `InvalidOperationException`-t kapta el. A kliens hibaválaszából a szerveren `McpProtocolException` lett, az SDK pedig ezt nem eszközhibaként, hanem JSON-RPC hibaként adta tovább („Request failed (remote): Request failed (remote): User rejected sampling request”). Megoldás: a szerver ezt is elkapja, és `McpException`-ként dobja újra.
- **Az új protokollon a kezelő kivétele a kliens hívásából jön ki,** nem a szerver eszközéből. Az első ellenőrző futás emiatt kezeletlen kivétellel állt le.
- **MCP9005 figyelmeztetés:** a sampling összes típusa `[Obsolete]`. A két MCP-projekt csproj-ja megjegyzéssel elnyomja (`<NoWarn>$(NoWarn);MCP9005</NoWarn>`), az ellenőrző szkript a `#:property NoWarn=...` sorral.
- **API-kulcs:** a felhasználói `ANTHROPIC_API_KEY` 2026-12-21-én „invalid x-api-key” hibát adott. Az új kulcs az `appsettings.Local.json`-ba került, ezért a Claude-os futáshoz csak arra a folyamatra állítottam be a környezeti változót.

## Következő lépés

[2. lecke: Sampling walkthrough](https://academy.claude.com/courses/model-context-protocol-advanced-topics/sampling-walkthrough)
