# 04 – Multi-Turn conversations

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/multi-turn-conversations
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-17

## Miről szól

Az API **állapotmentes**: minden kérés önálló, és semmire nem emlékszik az előzőekből. Ha az első válasz után csak annyit kérünk, hogy „Write another sentence”, Claude nem tudja, minek a folytatására gondolunk. Többfordulós beszélgetéshez ezért két dolog kell:

1. A kódban kell tárolni az összes üzenetet egy listában.
2. Minden kérésben a **teljes** listát el kell küldeni.

A menet:

1. user kérdés
2. Claude válasza `assistant` üzenetként a listába
3. új user kérdés
4. a teljes lista elküldése

A Python-lecke ehhez három segédfüggvényt ír: `add_user_message`, `add_assistant_message` és `chat`. Ezek a kurzus további részében is visszatérnek.

## Python → C#

| Python | C# |
|---|---|
| `messages = []` | `List<MessageParam> messages = [];` |
| `{"role": "user", "content": text}` | `new UserMessageParam { Content = text }` |
| `{"role": "assistant", "content": text}` | `new AssistantMessageParam { Content = text }` |
| `messages.append(...)` | `messages.Add(...)` |
| `message.content[0].text` | `string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text))` |

## A kód

A helyes változat. Az első futásnál a válaszokat még `UserMessageParam`-ként tettem vissza, erről lásd a Buktatók részt.

```csharp
using Anthropic;
using Anthropic.Models.Messages;

AnthropicClient client = new();
List<MessageParam> messages = [];

messages.Add(new UserMessageParam { Content = "Define quantum computing in one sentence" });
Message message = await client.Messages.Create(new MessageCreateParams
{
    Model = "claude-haiku-5-5",
    MaxTokens = 1000,
    Messages = messages,
});
string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
Console.WriteLine(answer);
Console.WriteLine($"Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}");

messages.Add(new AssistantMessageParam { Content = answer });
messages.Add(new UserMessageParam { Content = "Write another sentence" });

message = await client.Messages.Create(new MessageCreateParams
{
    Model = "claude-haiku-5-5",
    MaxTokens = 1000,
    Messages = messages,
});
answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
Console.WriteLine(answer);
Console.WriteLine($"Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}");
```

Kimenet (az első futásból):

```
Quantum computing is a computing paradigm that uses quantum-mechanical phenomena, such as superposition and entanglement, to process information in ways that can solve certain problems far more efficiently than classical computers.
Input: 20, output: 69
________
Quantum computers use qubits, which can represent 0 and 1 simultaneously, allowing them to explore many computational paths at once.
Input: 95, output: 45
```

A második mondat tényleg a kvantumszámítógépről szól, vagyis a kontextus átment.

## A tokenszámok értelmezése

- **Első kérés:** 20 input token, csak a kérdés.
- **Második kérés:** 95 input token. Ebben benne van az első kérdés, az első válasz (kb. 45 token) és az új kérdés.
- **Tanulság:** mivel minden kérés a teljes előzményt viszi, az input fordulóról fordulóra nő, és vele a költség is. Egy hosszú chatnél a régi üzeneteket újra és újra kifizetjük. Erre a megoldás a prompt caching (43–45. lecke), illetve hosszú beszélgetésnél a tömörítés.

## Amit magammal viszek

- **A `MessageParam` unió típus**, hasonló a `OneOf<T1, T2>`-höz. Nem a burkot hozom létre (`new MessageParam(...)`), hanem a konkrét változatot (`UserMessageParam` / `AssistantMessageParam`), és az implicit operátor becsomagolja. Ezért működik a `messages.Add(new UserMessageParam { ... })`.
- **A beszélgetés állapota az enyém.** Webalkalmazásban ez azt jelenti, hogy az üzenetlistát nekem kell tárolnom felhasználónként vagy beszélgetésenként: Blazor Serveren a circuit-ben (scoped service), WebAPI-ban adatbázisban vagy cache-ben, beszélgetésazonosítóval.
- **A szerep számít.** Claude a saját korábbi válaszait `assistant` szerepben várja vissza.
- **A segédfüggvényeket ki fogom emelni** (`AddUserMessage`, `AddAssistantMessage`, `Chat`), mert a következő leckékben is kellenek.

## Buktatók

### A válasz rossz szereppel került vissza

Az első változatban Claude válaszát `UserMessageParam`-ként tettem a listába. Így a lista három egymást követő `user` üzenet lett. Az API ezt elfogadja, mert az egymást követő azonos szerepű üzeneteket egy fordulóvá vonja össze, ezért hibát sem kaptam. Csakhogy Claude így úgy látta, mintha **én** írtam volna a definíciót. Most véletlenül jó lett az eredmény, de egy valódi beszélgetésben ez félrevezeti a modellt: nem tudja, mit mondott ő, és mit a felhasználó. A javítás: `new AssistantMessageParam { Content = answer }`.

## Következő lecke

[05 – System prompts](https://academy.claude.com/courses/building-with-the-claude-api/system-prompts)
