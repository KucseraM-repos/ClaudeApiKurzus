# 24 – Handling message blocks

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/handling-message-blocks
- **Típus:** kódos lecke (kb. 7 perc), az első eszközös modellhívás.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg:** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (`CreateAsync`, `ToParams`), pillanatkép: [`code/24-ClaudeChat.cs`](code/24-ClaudeChat.cs)
- **A lecke kódja:** [`code/24-handling-message-blocks.cs`](code/24-handling-message-blocks.cs)
- **Állapot:** ✅ 2026-11-20

## Miről szól

Ha a hívásban eszközök is vannak (`tools` paraméter, a sémák listája), a modell válasza **több blokkból** állhat:

- **text blokk:** ember által olvasható szöveg, pl. „Megnézem, mennyi az idő.”
- **tool_use blokk:** utasítás a kódunknak: melyik eszközt hívja és milyen paraméterekkel. Részei: `id` (a hívás követéséhez), `name` (pl. `get_current_datetime`), `input` (a paraméterek) és a `"tool_use"` típus.

A modell nem tárol előzményt, azt nekünk kell kezelni. Eszközhasználatnál a válasz **teljes tartalmát** kell visszatenni az előzménybe, minden blokkjával együtt:

```python
messages.append({"role": "assistant", "content": response.content})
```

Az eszközhasználat menete:

1. felhasználói üzenet + eszközsémák a modellnek;
2. asszisztensüzenet szöveg- és tool_use blokkal;
3. az eszköz adatainak kinyerése és a függvény futtatása;
4. az eszköz eredménye vissza a modellnek, a teljes előzménnyel együtt;
5. a modell végső válasza.

Az `add_user_message` és `add_assistant_message` segédfüggvényeket ehhez át kell alakítani, hogy a többblokkos tartalmat is kezeljék.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `client.messages.create(..., tools=[schema])` | `ClaudeChat.CreateAsync(messages, [DateTimeTools.GetCurrentDateTimeSchema])` | A `Tool` implicit átalakul `ToolUnion`-ná, a `MessageCreateParams.Tools` ezt várja |
| `"content": response.content` | `ClaudeChat.ToParams(response.Content)` | **A C# SDK-ban nincs `.ToParam()`.** A válasz `ContentBlock`-jai nem küldhetők vissza közvetlenül, típusonként kell `*BlockParam`-ot építeni |
| Szöveg és tool_use | Szöveg, **gondolkodás**, rejtett gondolkodás és tool_use | A Haiku 5.5 gondolkodhat, és a gondolkodást az aláírással együtt vissza kell adni |
| A segédfüggvények kibővítése | `AddUserMessage(List<ContentBlockParam>)` és `AddAssistantMessage(Message)` túlterhelés | A régi szöveges változatok maradnak, a 3. fejezet evaluátora azokat használja |
| `response.content[0].text` | `TryPickText` / `TryPickThinking` / `TryPickToolUse` | A blokkok sorrendje és száma nem garantált |
| `max_tokens=1000` | `maxTokens: 16000` | A gondolkodás is ebből fogy (16. lecke) |

## A kód lényege

```csharp
public static List<ContentBlockParam> ToParams(IReadOnlyList<ContentBlock> content)
{
    List<ContentBlockParam> blocks = [];

    foreach (ContentBlock block in content)
    {
        if (block.TryPickText(out TextBlock? text))
            blocks.Add(new TextBlockParam { Text = text.Text });
        // A gondolkodást az aláírással együtt vissza kell adni, különben eszközhasználat közben az API elutasítja.
        else if (block.TryPickThinking(out ThinkingBlock? thinking))
            blocks.Add(new ThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
        else if (block.TryPickRedactedThinking(out RedactedThinkingBlock? redacted))
            blocks.Add(new RedactedThinkingBlockParam { Data = redacted.Data });
        else if (block.TryPickToolUse(out ToolUseBlock? toolUse))
            blocks.Add(new ToolUseBlockParam { ID = toolUse.ID, Name = toolUse.Name, Input = toolUse.Input });
        else
            throw new NotSupportedException($"Nem kezelt válaszblokk: {block.Json}");
    }

    return blocks;
}
```

Az ismeretlen blokktípus kivételt dob, nem marad ki csendben. Egy kihagyott blokk (pl. egy új szerveroldali eszköz eredménye) a következő hívásnál nehezen visszakövethető hibát okozna.

A `CreateAsync` a teljes `Message`-et adja vissza, mert a hívónak kell a `StopReason` és a `ToolUseBlock`. A válasz minden blokkját maga teszi az előzménybe.

## Kimenet

```
> Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.
StopReason: "tool_use", tokenek: 787 input, 60 output
--- A válasz 1 blokkja ---
tool_use: id=toolu_016S2J8AertQEH9vjVKR1LKm, name=get_current_datetime, input={"date_format":"HH:mm:ss"}
--- Az előzmény (messages) a hívás után ---
user: text (string)
assistant: tool_use

> Hány nap van még hátra az idei évből, és melyik napra esik idén szenteste? Írd le röviden, hogyan számolsz.
StopReason: "tool_use", tokenek: 805 input, 80 output
--- A válasz 2 blokkja ---
thinking: 0 karakter szöveg, aláírás: 860 karakter
tool_use: id=toolu_01W3uT1WCi1zrQgftZp2p1Uj, name=get_current_datetime, input={"date_format":"yyyy-MM-dd dddd"}
--- Az előzmény (messages) a hívás után ---
user: text (string)
assistant: thinking, tool_use
```

A két hívás összesen kb. 1600 input és 140 output token, kb. 0,02 cent.

## Az eredmény értelmezése

- **A séma leírása működik.** A modell mindkét esetben .NET-formátumot küldött (`HH:mm:ss`, `yyyy-MM-dd dddd`), strftime-ot egyszer sem. A második kérdésnél a hét napját is kérte (`dddd`), mert a szentestéhez szüksége van rá.
- **A kurzus szöveg + tool_use párosa nálunk nem jött elő.** A Haiku 5.5 egyik esetben sem írt szöveges bevezetőt („Megnézem…”), egyből az eszközt kérte. A blokkok összetétele modellenként és kérdésenként változik, ezért a kód nem építhet arra, hogy van szöveg, vagy hogy az az első blokk.
- **A gondolkodás akkor jelenik meg, amikor a feladat összetettebb.** Az egyszerű időkérdésnél nem gondolkodott, a dátumszámolós kérdésnél igen. A gondolkodás szövege üres, mert a Haiku 5.5-nél az alapértelmezett megjelenítés `omitted`, de a 860 karakteres aláírás megvan. Ezt kell változatlanul visszaküldeni.
- **Az eszköz definíciója nem ingyenes.** A rövid kérdés 787 input tokenbe került. Ennek nagy része az eszközhasználat rendszerszintű leírása és a sémánk (a 4 mondatos magyar leírással). Minden eszközös hívásnál újra elküldjük.
- **A `StopReason` `tool_use`.** Ez jelzi a kódunknak, hogy most az eszközt kell futtatni, és nem a végső válasz jött. Erre épül a 26–27. lecke ciklusa.

## Amit magammal viszek

- **A C# SDK-ban a válasz és a kérés típusai külön vannak.** A Pythonban a `response.content` egy az egyben visszamehet, C#-ban a `ContentBlock` → `ContentBlockParam` átalakítást nekünk kell megírni. Egyszer kell jól megcsinálni, egy helyen.
- **A gondolkodás blokkja a beszélgetés része.** Nem elég a szöveget és az eszközkérést visszaküldeni: a gondolkodást az aláírásával együtt is vissza kell adni, különben az eszköz eredményével folytatott hívás hibát adhat.
- **Ne feltételezd a blokkok sorrendjét.** Nincs `content[0]`: típus szerint kell keresni (`TryPick*`).
- **Ismeretlen blokknál inkább hiba, mint csendes kihagyás.** Ugyanaz az elv, mint a 22. leckében a strftime-formátumnál.

## Buktatók

- **A `StopReason` kiírása idézőjelekkel jön** (`"tool_use"`), mert `ApiEnum` típusú. Összehasonlításra a `StopReason.ToolUse` való, nem a szöveg.
- **Smart App Control:** ezúttal nem tiltott le semmit.

## Következő lépés

[25. lecke: Sending tool results](https://academy.claude.com/courses/building-with-the-claude-api/sending-tool-results). Lefuttatjuk az eszközt, és `ToolResultBlockParam`-ként visszaküldjük az eredményt.
