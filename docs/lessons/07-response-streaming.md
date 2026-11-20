# 07 – Response streaming

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/response-streaming
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-17, magyar kérdésekkel és válaszokkal

## Miről szól

Egy hosszabb válasz 10–30 másodpercig is készülhet. Streaming nélkül a felhasználó addig egy töltésjelzőt néz. **Streamingnél** a válasz azonnal elindul, és apró darabokban, **eseményekként** érkezik. Mindez egyetlen kérésen belül történik.

| Esemény | Jelentés |
|---|---|
| `MessageStart` | Indul az üzenet (input tokenszám) |
| `ContentBlockStart` | Indul egy tartalomblokk (szöveg, gondolkodás, tool use) |
| `ContentBlockDelta` | Egy szövegdarab. Ebből sok érkezik. |
| `ContentBlockStop` | A blokk véget ért |
| `MessageDelta` | Az üzenet szintű adatok: leállás oka, output tokenszám |
| `MessageStop` | Vége |

A Python-lecke három lépésben halad:

1. nyers események (`stream=True`);
2. csak a szöveg (`client.messages.stream()` + `text_stream`);
3. a teljes üzenet a végén (`get_final_message()`), például adatbázisba mentéshez.

## Python → C#

| Python | C# |
|---|---|
| `client.messages.create(..., stream=True)` | `client.Messages.CreateStreaming(parameters)`, ami `IAsyncEnumerable<RawMessageStreamEvent>`-et ad |
| `for event in stream:` | `await foreach (RawMessageStreamEvent streamEvent in ...)` |
| `stream.text_stream` | `streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out TextDelta? text)` |
| `stream.get_final_message()` | A C# SDK dokumentációjában nem találtam ilyet, ezért `StringBuilder`-rel gyűjtöm a szöveget, a tokenszámokat pedig az eseményekből veszem |
| input tokenek | `TryPickStart(out RawMessageStartEvent? start)` → `start.Message.Usage.InputTokens` |
| output tokenek | `TryPickDelta(out RawMessageDeltaEvent? d)` → `d.Usage.OutputTokens` |

A `RawMessageStreamEvent` `TryPick…` metódusai: `TryPickStart`, `TryPickDelta`, `TryPickStop`, `TryPickContentBlockStart`, `TryPickContentBlockDelta`, `TryPickContentBlockStop`.

## A kód

A két lényeges függvény:

```csharp
static async Task PrintRawEvents(AnthropicClient client, List<MessageParam> messages, string system)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 1000,
        Messages = messages,
        System = system,
    };

    await foreach (RawMessageStreamEvent streamEvent in client.Messages.CreateStreaming(parameters))
    {
        string eventName = streamEvent.Value?.GetType().Name ?? "?";

        if (streamEvent.TryPickContentBlockStart(out RawContentBlockStartEvent? blockStart))
            Console.WriteLine($"{eventName} (blokk: {blockStart.ContentBlock.Value?.GetType().Name})");
        else if (streamEvent.TryPickContentBlockDelta(out RawContentBlockDeltaEvent? delta) && delta.Delta.TryPickText(out TextDelta? text))
            Console.WriteLine($"{eventName} \"{text.Text}\"");
        else
            Console.WriteLine(eventName);
    }
}

static async Task<string> ChatStreaming(AnthropicClient client, List<MessageParam> messages, string? system = null)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 1000,
        Messages = messages,
    };

    if (system is not null)
        parameters = parameters with { System = system };

    StringBuilder fullText = new();
    long inputTokens = 0;
    long outputTokens = 0;

    await foreach (RawMessageStreamEvent streamEvent in client.Messages.CreateStreaming(parameters))
    {
        if (streamEvent.TryPickStart(out RawMessageStartEvent? start))
        {
            inputTokens = start.Message.Usage.InputTokens;
        }
        else if (streamEvent.TryPickContentBlockDelta(out RawContentBlockDeltaEvent? delta) && delta.Delta.TryPickText(out TextDelta? text))
        {
            Console.Write(text.Text);
            fullText.Append(text.Text);
        }
        else if (streamEvent.TryPickDelta(out RawMessageDeltaEvent? messageDelta))
        {
            // Az output tokenszám csak a stream végén, a MessageDelta eseményben érkezik meg.
            outputTokens = messageDelta.Usage.OutputTokens;
        }
    }

    string answer = fullText.ToString();
    AddAssistantMessage(messages, answer);
    Console.WriteLine();
    Console.WriteLine($"[Input: {inputTokens}, output: {outputTokens}]");
    return answer;
}
```

A kérések: system prompt `"Mindig magyarul válaszolj."`, az 1. lépésben *„Írj egy egymondatos leírást egy kitalált adatbázisról.”*, a 2–3. lépésben *„Írj egy rövid, ötmondatos bekezdést egy kitalált adatbázisról.”* A Python-lecke 2. és 3. lépését egy hívásba vontam össze, mert csak abban térnek el, hogy a 3. a végén a teljes szöveget is visszaadja.

## Kimenet (rövidítve)

```
=== 1. lépés: nyers események ===
RawMessageStartEvent
RawContentBlockStartEvent (blokk: TextBlock)
RawContentBlockDeltaEvent "A("
RawContentBlockDeltaEvent "z"
RawContentBlockDeltaEvent ") „Köd"
RawContentBlockDeltaEvent "v"
RawContentBlockDeltaEvent "ár"
RawContentBlockDeltaEvent " Kr"
RawContentBlockDeltaEvent "ónika"
... (összesen kb. 40 delta)
RawContentBlockDeltaEvent "apján."
RawContentBlockStopEvent
RawMessageDeltaEvent
RawMessageStopEvent

=== 2–3. lépés: folyamatos szöveg + teljes üzenet a végén ===
A Lumen Adattár egy fiktív, felhőalapú nyilvántartórendszer, ... (öt mondat)
[Input: 56, output: 313]

[A teljes szöveg 663 karakter, ez kerülne pl. adatbázisba.]
```

## Az eredmény értelmezése

- **Az események sorrendje** pontosan a táblázat szerinti: Start → BlockStart → sok Delta → BlockStop → MessageDelta → MessageStop.
- **Most nem volt gondolkodásblokk.** Csak egy `TextBlock` jött. Az adaptív gondolkodás azt jelenti, hogy a modell maga dönti el, kell-e gondolkodnia, és egy ilyen egyszerű feladatnál nem gondolkodott. Ezért kell továbbra is típus szerint szűrni: egy nehezebb kérdésnél a gondolkodásblokk megjelenhet.
- **A deltákból látszik, milyen apróra töri a magyart a tokenizáló.** A darabok nem szavak, hanem szótöredékek („Köd” + „v” + „ár”, „f” + „i” + „ktív”). A magyar ragozó nyelv, és a tokenizáló szókincse főleg angol szövegeken alakult ki, ezért a magyar szavak több tokenre esnek szét.
- **Ennek ára van.** A 2–3. lépés 663 karakteres szövege 313 output token lett, ami kb. **2,1 karakter/token**. Angol szövegnél ez jellemzően 4 karakter körül van. Ugyanaz a tartalom magyarul tehát nagyjából **kétszer annyi tokenbe**, vagyis kétszer annyiba kerül. Mivel most nem volt gondolkodás, a 313 token mind látható szöveg, így a mérés tiszta.
- **Apró érdekesség:** a modell „A(z)”-nal kezdte a mondatot, mert az első token kiírásakor még nem tudta, mássalhangzóval vagy magánhangzóval kezdődő név jön-e. Ez szépen mutatja, hogy a modell tényleg tokenenként, előre nem tervezve generál.

## Amit magammal viszek

- **A streaming .NET-ben `IAsyncEnumerable` + `await foreach`.** Ugyanaz a minta, mint az EF Core `AsAsyncEnumerable`-je. ASP.NET Core-ban ez egyenesen továbbítható a kliensnek: Server-Sent Events, SignalR, vagy Blazor Serveren a komponens állapotának frissítése minden deltánál (`StateHasChanged`).
- **A szöveget nekem kell összegyűjtenem**, ha a végén szükségem van rá (mentés, `AssistantMessageParam`, naplózás). A `StringBuilder` erre a megfelelő eszköz, string-összefűzés helyett.
- **Az output tokenszám csak a végén ismert** (a `MessageDelta`-ban). Ha a streamet a felhasználó félbeszakítja, a pontos költség nem lesz meg. Ezt naplózásnál figyelembe kell venni.
- **A magyar nyelv kb. kétszer annyi token, mint az angol.** Magyar felhasználói felületnél ezzel számolni kell a költség- és `MaxTokens`-tervezésnél. A belső promptokat (system prompt, utasítások) érdemes lehet angolul írni, és csak a kimenetet kérni magyarul. Ez mérést igényel, nem automatikus nyereség.
- **Streamingnél is számít a típus szerinti szűrés.** A delta lehet szöveg, gondolkodás vagy később tool-input JSON is, ezért a `TryPickText` itt is kötelező.

## Következő lecke

[08 – Structured data](https://academy.claude.com/courses/building-with-the-claude-api/structured-data): strukturált (pl. JSON) kimenet kérése és kezelése.
