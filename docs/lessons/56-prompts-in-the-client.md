# 56 – Prompts in the client

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/prompts-in-the-client
- **Típus:** kódos lecke (kb. 9 perc).
- **Alkalmazás:** [`DocumentMcpClient/`](../../DocumentMcpClient) (.NET 10, `ModelContextProtocol` 2.4.0, Anthropic 13.9.0)
- **A változás:**
  - [`DocumentMcpClient/McpDocumentClient.cs`](../../DocumentMcpClient/McpDocumentClient.cs): `ListPromptsAsync`, `GetPromptAsync`;
  - [`DocumentMcpClient/Program.cs`](../../DocumentMcpClient/Program.cs): a magában beírt `/` kilistázza a promptokat;
  - [`DocumentMcpClient/CliChat.cs`](../../DocumentMcpClient/CliChat.cs): javított példa a hibaüzenetben.
- **Pillanatképek:** [`code/56-McpDocumentClient.cs`](code/56-McpDocumentClient.cs), [`code/56-CliChat.cs`](code/56-CliChat.cs), [`code/56-Program.cs`](code/56-Program.cs)
- **Állapot:** ✅ 2026-11-26

## Miről szól

A szerver promptjai (55. lecke) a kliens oldalán válnak használhatóvá. Két metódus kell hozzájuk:

```python
async def list_prompts(self) -> list[types.Prompt]:
    result = await self.session().list_prompts()
    return result.prompts

async def get_prompt(self, prompt_name, args: dict[str, str]):
    result = await self.session().get_prompt(prompt_name, args)
    return result.messages
```

**A `get_prompt` a prompt üzeneteit adja vissza, az argumentumokkal behelyettesítve.** Az argumentumszótár kulcsainak egyezniük kell a szerver promptfüggvényének paramétereivel (itt `doc_id`), mert a szerver kulcsszavas argumentumként adja át őket. Az üzenetek egy beszélgetést alkotnak, ami egyenesen Claude-nak küldhető.

**A CLI-ben** a `/` gépelésekor a promptok parancsként jelennek meg. A nyilakkal kiválasztod a promptot, szóközzel listázod a lehetőségeit (például a dokumentumokat), és Enterrel elküldöd. A lecke figyelmeztet: ha Entert nyomsz, mielőtt kiválasztanál egy dokumentumot, az alkalmazás összeomlik.

**A folyamat:**

1. a felhasználó kiválaszt egy promptot (`format`);
2. megadja a szükséges argumentumot (melyik dokumentum);
3. a behelyettesített prompt Claude-hoz kerül;
4. Claude az eszközökkel lekéri a további adatokat, és elvégzi a feladatot.

## Python → C#

| Python | C# (`ModelContextProtocol` 2.4.0) | Megjegyzés |
|---|---|---|
| `(await session.list_prompts()).prompts` | `await Session.ListPromptsAsync()` | Közvetlenül a listát adja (`IList<McpClientPrompt>`), és lapoz, ha kell |
| `session.get_prompt(name, args)` | `Session.GetPromptAsync(name, arguments)` | Az argumentum `IReadOnlyDictionary<string, object?>`; a Pythonban `dict[str, str]` |
| `result.messages` | `result.Messages` (`IList<PromptMessage>`) | A `CliChat.ToMessageParam` alakítja Claude üzeneteivé (49. lecke óta megvolt) |
| `prompt_toolkit` parancsmenü `/`-re | Egy magában beírt `/` kilistázza a promptokat az argumentumaikkal | A `Console.ReadLine` nem tud kiegészítést, mint az 54. leckében az `@`-nál |
| Enter argumentum nélkül → összeomlás | `ArgumentException`, a főciklus elkapja és kiírja | A CLI fut tovább |

## A kód lényege

```csharp
public async Task<IList<McpClientPrompt>> ListPromptsAsync(CancellationToken cancellationToken = default) =>
    await Session.ListPromptsAsync(cancellationToken: cancellationToken);

public async Task<IList<PromptMessage>> GetPromptAsync(string promptName, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken = default)
{
    GetPromptResult result = await Session.GetPromptAsync(promptName, arguments, cancellationToken: cancellationToken);
    return result.Messages;
}
```

A `/parancs dokumentum` feldolgozása a 49. lecke óta a `CliChat`-ben volt, most kezdett működni:

```csharp
IList<PromptMessage> promptMessages = await documentClient.GetPromptAsync(
    words[0][1..], new Dictionary<string, object?> { ["doc_id"] = words[1] }, cancellationToken);
_messages.AddRange(promptMessages.Select(ToMessageParam));
```

## Kimenet

~~~text
Modell: claude-haiku-5-5. MCP szerverek: DocumentMCP 0.1.0. Eszközök: 2.
> /
   /format <doc_id> – Rewrites the contents of the document in Markdown format.
> /format
Hiba: A parancs után meg kell adni a dokumentum azonosítóját, pl. /summarize report.pdf
> /format missing.md
Hiba: Request failed (remote): Doc with id missing.md not found
> /format plan.md
   [1. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → ["The plan outlines the steps for the project's implementation."]]
   [2. kör: "tool_use", eszközhívás: 1]
   [eszköz: edit_document → ["Replaced 1 occurrence(s) in plan.md."]]
   [3. kör: "tool_use", eszközhívás: 1]
   [eszköz: read_doc_contents → ["# Project Plan\n\n## Overview\n\nThe plan outlines the steps for the project's implementation."]]
   [4. kör: "end_turn", eszközhívás: nincs]

# Project Plan

## Overview

The plan outlines the steps for the project's implementation.

> What does @plan.md say now?
   [1. kör: "end_turn", eszközhívás: nincs]

```markdown
# Project Plan

## Overview

The plan outlines the steps for the project's implementation.
```

> Tokenek: 5159 input, 572 output
~~~

**Költség:** az egész futás kb. $0,0008.

A futás után a hibaüzenet példáját `/format report.pdf`-re javítottam, mert `summarize` prompt nincs.

## Az eredmény értelmezése

- **A három MCP-képesség most együtt dolgozik:**
  - a prompt adta az utasítást;
  - az eszközök végezték a munkát (olvasás, szerkesztés, visszaolvasás);
  - az erőforrás a következő kérdésnél tette a promptba a módosított dokumentumot.
- **A `/format plan.md` négy kört használt.** Claude először elolvasta a dokumentumot, mert a prompt csak az azonosítót tartalmazza. Aztán az `edit_document`-tel az egész mondatot a Markdown-változatra cserélte (`oldStr` = a teljes eredeti szöveg). Végül visszaolvasta, és a végleges változatot adta válaszként, ahogy a prompt kéri („respond with the final version of the doc. Don't explain your changes.”).
- **A szerkesztés tényleg a szerveren történt.** A következő kérdésnél az `@plan.md` erőforrás már a Markdown-változatot adta, és Claude eszközhívás nélkül, egy körben válaszolt.
- **A hibák még a Claude-hívás előtt megállnak:**
  - argumentum nélkül a kliens szól;
  - nem létező dokumentumnál a szerver, mert az 55. leckében a prompt ellenőrzi az azonosítót.
  - Egyik esetben sem fogyott token, és a CLI fut tovább. A kurzus CLI-je ilyenkor összeomlik.
- **A `/` lista a `prompts/list`-ből jön,** az argumentum nevével (`<doc_id>`) és a leírással. Ugyanezekből az adatokból építi a kurzus CLI-je a parancsmenüt.

## Amit magammal viszek

- **A prompt a felhasználó parancsa, nem a modell döntése.** Az eszközt Claude választja, az erőforrást a kliens kódja teszi a promptba, a promptot a felhasználó indítja.
- **A prompt argumentumainak neve szerződés a kliens és a szerver között.** A kliens név szerint küldi őket. Robusztusabb lenne a `prompts/list` argumentumlistájából venni a nevet, mint beégetni a `doc_id`-t.
- **A prompt és az eszközök együtt adnak egy többlépéses munkafolyamatot.** Egy rövid parancs mögött olvasás, szerkesztés és ellenőrzés áll.

## Buktatók

- **A `CliChat` a `doc_id` argumentumnevet beégetve küldi** (a kurzus kódja is). Ha egy prompt más nevű vagy több argumentumot várna, ez nem működne. A szerveroldalon ezért kellett az 55. leckében a `doc_id` paraméternév.
- **A szerkesztés az egész szöveget cserélte.** A `find-and-replace` eszközzel Claude a teljes eredeti mondatot adta meg régi szövegként. Rövid dokumentumnál ez rendben van, hosszúnál viszont sok kimeneti token, és egyetlen eltérő karakter is meghiúsítja a cserét. Erre szolgál az eszköz hibaüzenete („must match exactly”).
- **A második kérdés válasza Markdown kódblokkban jött.** Claude szó szerint idézte a dokumentumot. Ez formázási döntés, a kurzus promptja nem szabályozza.

## Következő lépés

[Kvíz: Quiz on Model Context Protocol](https://academy.claude.com/courses/building-with-the-claude-api/quiz-on-model-context-protocol), utána az 57. lecke: Anthropic apps: Claude Code and computer use
