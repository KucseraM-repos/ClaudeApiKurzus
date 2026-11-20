# 03 – Making a request

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/making-a-request
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-16

## Miről szól

Az első valódi API-hívás: létrehozunk egy klienst, elküldünk egy kérdést, és kiírjuk a választ. A kérdés: *„What is quantum computing? Answer in one sentence”*.

A `messages.create()` három kötelező paramétere:

- **`model`:** melyik modell válaszoljon.
- **`max_tokens`:** a válasz hosszának **felső korlátja, nem célja**. A modell nem próbálja kitölteni, leáll, ha végzett.
- **`messages`:** a beszélgetés üzenetei. Kétféle szerep van: `user` (amit mi írunk) és `assistant` (amit Claude válaszolt).

## Python → C#

| Python | C# |
|---|---|
| `client = Anthropic()` | `AnthropicClient client = new();` |
| `client.messages.create(...)` | `await client.Messages.Create(new MessageCreateParams { ... })` |
| `max_tokens=1000` | `MaxTokens = 1000` |
| `{"role": "user", "content": "..."}` | `new UserMessageParam { Content = "..." }` (a szerep a típusból derül ki) |
| `message.content[0].text` | `message.Content.Select(b => b.Value).OfType<TextBlock>()` |

## A kód

`Program.cs`, ahogy lefutott:

```csharp
using Anthropic;
using Anthropic.Models.Messages;

AnthropicClient client = new();

var message = await client.Messages.Create(new MessageCreateParams
{
    Model = "claude-haiku-5-5",
    MaxTokens = 1000,
    Messages = [new UserMessageParam { Content = "What is quantum computing? Answer in one sentence" }],
});

foreach (var text in message.Content.Select(b => b.Value).OfType<TextBlock>())
    Console.WriteLine(text.Text);

Console.WriteLine($"Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}");

Console.ReadLine();
```

Kimenet:

```
Quantum computing is a computing approach that uses quantum-mechanical phenomena, such as superposition and entanglement, to process information in ways that can solve certain problems much faster than classical computers.
Input: 24, output: 64
```

## A tokenszámok értelmezése

- **Input 24:** a kérdés maga kb. 10–12 token. A többi az API belső csomagolása (például a szerep jelölése). Egy üres kérésnek sem nulla az ára.
- **Output 64:** a kiírt mondat kb. 40 token. A különbözet valószínűleg a **gondolkodás**: a Haiku 5.5 alapból adaptív gondolkodással fut. A gondolkodás szövegét alapból nem kapjuk vissza, de a tokenjei benne vannak az `OutputTokens`-ben, és fizetősek.
- **Költség:** Haiku 5.5-tel (0,10 / 0,50 USD millió tokenenként) kb. 0,000034 USD. Ugyanez Opus 5.5-tel (4 / 20 USD) kb. 0,0014 USD lett volna, vagyis kb. 40-szer drágább.

## Amit magammal viszek

- **Az `AnthropicClient` paraméter nélkül a környezeti változóból veszi a kulcsot.** A kódba nem írok kulcsot.
- **A `ContentBlock` unió típus.** A `.Value` adja a tényleges blokkot (`TextBlock`, `ThinkingBlock`, később `ToolUseBlock`…). Szűrni típus szerint kell, nem index szerint, mert gondolkodó modellnél az első blokk lehet `ThinkingBlock`. Alternatíva: `block.TryPickText(out TextBlock? text)`.
- **A `Usage` értékét a kurzus alatt végig kiíratom**, mert ebből látszik, mennyibe kerül egy hívás. Ügynököknél, sok hívásnál ez már komoly összeg lehet.
- **A modellválasztás pénzkérdés.** Kísérletezéshez Haiku, a nehéz feladatokhoz Opus.

## Buktatók

### Smart App Control letiltotta a DLL-t

Hibaüzenet: `System.IO.FileLoadException: Could not load file or assembly '...ClaudeApiKurzus.dll'. Egy alkalmazásvezérlési házirend letiltotta ezt a fájlt. (0x800711C7)`

- **Ok:** a bekapcsolt Windows Smart App Control (SAC). A Code Integrity naplóban (`Microsoft-Windows-CodeIntegrity/Operational`, 3033-as és 3077-es esemény) látszik a tiltás.
- **A SAC fájlonként, a tartalom alapján dönt.** Ugyanaz a kód más mappában fordítva lefutott. A különbség a DLL-be beépülő fordítási útvonal volt.
- **Kerülőút**, a `ClaudeApiKurzus.csproj` `<PropertyGroup>`-jában:
  ```xml
  <PathMap>$(MSBuildProjectDirectory)=/src</PathMap>
  ```
  Ez nem garancia: a SAC minden új fordításról újra dönt. Ha visszajön a hiba, a tartós megoldás a SAC kikapcsolása (Windows Biztonság → Alkalmazás- és böngészővezérlés). Régebbi Windows-verziókon a SAC-ot kikapcsolás után csak újratelepítéssel lehetett visszakapcsolni.

### A VS nem látta a kulcsot

A `setx` utáni első futtatáshoz a Visual Studiót újra kell indítani (lásd [02](02-getting-an-api-key.md)).

## Következő lecke

[04 – Multi-Turn conversations](https://academy.claude.com/courses/building-with-the-claude-api/multi-turn-conversations): az API nem emlékszik semmire, a teljes beszélgetést minden kérésben újra el kell küldeni.
