# 05 – System prompts

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/system-prompts
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-17

## Miről szól

A **system prompt** a beszélgetésen kívüli, általános utasítás. Megadja, milyen szerepben, stílusban és hozzáállással válaszoljon Claude. Nem egy üzenet a `messages` listában, hanem egy **külön `system` mező** a kérésben, és az egész beszélgetésre érvényes.

A példa egy matektanár. A kérdés: *„How do I solve 5x + 2 = 3 for x?”*

- **System prompt nélkül:** Claude azonnal megadja a teljes megoldást.
- **Tanári system prompttal:** Claude nem mondja meg a választ, hanem kérdésekkel vezet rá.

A lecke a `chat` segédfüggvényt is átalakítja: a `system` opcionális paraméter lesz, és csak akkor kerül bele a kérésbe, ha van értéke, mert az API nem fogadja el az üres (`None`) értéket.

## Python → C#

| Python | C# |
|---|---|
| `system=system_prompt` | `System = systemPrompt` (string, implicit konverzióval) |
| `def chat(messages, system=None)` | `Chat(AnthropicClient client, List<MessageParam> messages, string? system = null)` |
| `params = {...}`, majd `if system: params["system"] = system` | `MessageCreateParams parameters = new() {...}`, majd `if (system is not null) parameters = parameters with { System = system };` |
| `client.messages.create(**params)` | `client.Messages.Create(parameters)` |
| `"""..."""` többsoros string | `"""..."""` raw string literal (C# 11) |

## A kód

```csharp
using Anthropic;
using Anthropic.Models.Messages;

AnthropicClient client = new();

const string question = "How do I solve 5x + 2 = 3 for x?";
const string tutorSystemPrompt = """
    You are a patient math tutor.
    Do not directly answer a student's questions.
    Guide them to a solution step by step.
    """;

// Két külön lista: ha közös lenne, a második hívás látná az első beszélgetést.
List<MessageParam> withoutSystem = [];
AddUserMessage(withoutSystem, question);
Console.WriteLine("=== System prompt nélkül ===");
Console.WriteLine(await Chat(client, withoutSystem));

List<MessageParam> withSystem = [];
AddUserMessage(withSystem, question);
Console.WriteLine();
Console.WriteLine("=== Matektanár system prompttal ===");
Console.WriteLine(await Chat(client, withSystem, tutorSystemPrompt));

static void AddUserMessage(List<MessageParam> messages, string text) =>
    messages.Add(new UserMessageParam { Content = text });

static void AddAssistantMessage(List<MessageParam> messages, string text) =>
    messages.Add(new AssistantMessageParam { Content = text });

static async Task<string> Chat(AnthropicClient client, List<MessageParam> messages, string? system = null)
{
    MessageCreateParams parameters = new()
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 1000,
        Messages = messages,
    };

    // System = null esetén a kérésbe "system": null kerülne, amit az API nem fogad el,
    // ezért a mezőt csak akkor állítjuk be, ha van értéke.
    if (system is not null)
        parameters = parameters with { System = system };

    Message message = await client.Messages.Create(parameters);
    string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));

    AddAssistantMessage(messages, answer);
    Console.WriteLine($"[Input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}]");
    return answer;
}
```

Kimenet:

```
=== System prompt nélkül ===
[Input: 27, output: 121]
Subtract 2 from both sides, then divide both sides by 5:

1. Start with: 5x + 2 = 3
2. Subtract 2 from both sides: 5x = 1
3. Divide both sides by 5: x = 1/5 (or 0.2)

**Check:** 5(1/5) + 2 = 1 + 2 = 3 ?

=== Matektanár system prompttal ===
[Input: 65, output: 113]
Let's work through it together. Your goal is to get x alone on one side of the equation.

The 2 is added to 5x. What operation would undo adding 2? Once you've chosen it, apply it to both sides of the equation and tell me what you get.
```

## Az eredmény értelmezése

- **A viselkedés pontosan az, amit a lecke ígért.** Prompt nélkül kész megoldás jön ellenőrzéssel. A tanári prompttal egyetlen irányított kérdés jön („What operation would undo adding 2?”), és az eredményt nem árulja el.
- **Input 27 → 65:** a különbség, kb. 38 token, maga a system prompt. Minden kérésnél újra elmegy, és újra fizetni kell érte. Egy hosszú system promptnál ez az első jelölt a prompt cachingre (43–45. lecke).
- **A sorrend:** a tokenszámok a válasz előtt jelennek meg, mert a `Chat` belül írja ki őket, a választ pedig a hívó csak utána.

## Amit magammal viszek

- **A system prompt helye a `System` mező, nem a `messages` lista.** Ez a „szerepkör és szabályok” réteg, a felhasználó szava pedig külön marad.
- **A null nem azonos a hiányzó mezővel.** `System = null` esetén a JSON-ba `"system": null` kerül. A fordító CS8604-es figyelmeztetéssel jelzi is, ezt nem szabad elnyomni. Opcionális mezőt a `with` kifejezéssel állítok be, mert a `MessageCreateParams` egy record.
- **A `.ToString()` megmutatja a kérés törzsét.** A `MessageCreateParams.ToString()` kiírja a ténylegesen elküldött JSON-t (`BodyData`). Hibakeresésnél ez aranyat ér.
- **Többsoros promptokhoz raw string literal** (`"""`). Webalkalmazásban a system prompt inkább konfigurációba vagy erőforrásfájlba való, nem a kódba.

## Buktatók

### Kérdőjel a pipa helyén

A `**Check:** ... = 3 ?` sor végén eredetileg egy ✓ karakter van. A Windows-konzol alapértelmezett kódlapja ezt nem tudja megjeleníteni. Javítás a program elején:

```csharp
Console.OutputEncoding = System.Text.Encoding.UTF8;
```

## Következő lecke

[06 – Temperature](https://academy.claude.com/courses/building-with-the-claude-api/temperature). Figyelem: a C# SDK 13.x az új API-verziót (`2026-10-21`) küldi, amelyben a `temperature` minden modellen 400-as hibát ad. A Haiku 5.5 ráadásul API-verziótól függetlenül elutasítja az alapértelmezettől eltérő értéket. Ehhez a leckéhez külön megoldás kell.
