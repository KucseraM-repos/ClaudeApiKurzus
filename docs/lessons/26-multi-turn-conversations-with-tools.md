# 26 – Multi-turn conversations with tools

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/multi-turn-conversations-with-tools
- **Típus:** elméleti és refaktoráló lecke (kb. 10 perc). A ciklus megvalósítása a 27. lecke.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg:** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (új: `TextFromMessage`)
- **A lecke kódja:** [`code/26-multi-turn-conversations-with-tools.cs`](code/26-multi-turn-conversations-with-tools.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

Egy kérdés megválaszolásához a modellnek **egymás után több eszközhívás** is kellhet. A kurzus példája: „Melyik nap lesz 103 nap múlva?”

1. A modell kéri a `get_current_datetime` eszközt.
2. A kódunk lefuttatja, és visszaküldi az eredményt.
3. A modell rájön, hogy még egy eszköz kell, és kéri az `add_duration_to_datetime`-ot.
4. A kódunk ezt is lefuttatja, és visszaküldi.
5. A modell megadja a végső választ.

Ehhez egy **ciklus** kell, amely addig fut, amíg a modell eszközt kér:

```python
def run_conversation(messages):
    while True:
        response = chat(messages)
        add_assistant_message(messages, response)
        if response isn't asking for a tool:   # pszeudokód
            break
        tool_result_blocks = run_tools(response)
        add_user_message(messages, tool_result_blocks)
    return messages
```

A lecke a ciklus előkészítése. A segédfüggvényeket alakítja át:

- `add_user_message` / `add_assistant_message`: szöveget, blokklistát vagy egy teljes `Message` objektumot is elfogadnak.
- `chat`: megkapja az eszközöket (`tools`), és a teljes `Message`-et adja vissza, nem csak a szöveget.
- `text_from_message`: a válasz szöveges blokkjait sortöréssel összefűzi, a megjelenítéshez.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `chat(..., tools=None)`, a teljes `Message` visszaadása | `ClaudeChat.CreateAsync(messages, tools)` | A 24. leckében már elkészült |
| `add_assistant_message(messages, response)` a `chat` után | A `CreateAsync` maga fűzi az előzményhez | Így nem lehet elfelejteni. A ciklusban ez egy sorral kevesebb |
| `add_user_message(messages, message)`, ahol a `message` lehet `Message` is | Nincs ilyen túlterhelés | A `Message` az asszisztens válasza, felhasználói üzenetbe nem illik. Típusosan a `List<ContentBlockParam>` változat kell (25. lecke) |
| `isinstance(message, Message)` | Túlterhelések (`string`, `List<ContentBlockParam>`, `Message`) | A fordító választ, futásidejű típusvizsgálat nem kell |
| `text_from_message(message)` | `ClaudeChat.TextFromMessage(Message)` | A `Program.cs`-ben lévő `ResponseText` került át a hívási rétegbe, `\n`-nel fűz, mint a kurzus |
| `temperature`, `stop_sequences` paraméter | Nincs | Az API-verzió nem fogadja el a `temperature`-t (lásd a README-t) |
| `max_tokens: 1000` | `16000` | A gondolkodás is ebből fogy |

## A kód lényege

```csharp
public static string TextFromMessage(Message message) =>
    string.Join("\n", message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim();
```

A `SendAsync` (a 3. fejezet evaluátora) maradt a saját `string.Concat`-jánál. A strukturált kimenet egyetlen szövegblokk, ott a kettő ugyanazt adja, és a működő evaluátorhoz nem nyúltam.

A refaktorálás mellé a kurzus kérdését futtattam le, 3-szor, a 25. lecke egykörös folyamatával. Nálunk csak a `get_current_datetime` eszköz van meg, az `add_duration_to_datetime` a 28. leckében jön. A modell válaszát C#-ban ellenőriztem: `DateOnly.AddDays(103)`, budapesti idő szerint.

## Kimenet

```
Ma: 2026. november 23., hétfő → a helyes válasz: 2027. március 6., szombat

=== 1. futás: Melyik nap lesz 103 nap múlva a mai naptól? Add meg a dátumot és a hét napját.
1. válasz: StopReason "tool_use", 78 output token
   eszköz: get_current_datetime({"date_format":"yyyy-MM-dd dddd"}) → 2026-11-23 hétfő
2. válasz: StopReason "end_turn", 335 output token
   szöveg: 103 nap múlva **2027. március 6., szombat** lesz.  A mai nap 2026. november 23., hétfő.

=== 2. futás: ...
   eszköz: get_current_datetime({"date_format":"yyyy-MM-dd dddd"}) → 2026-11-23 hétfő
2. válasz: StopReason "end_turn", 348 output token
   szöveg: **2027. március 6., szombat** lesz 103 nap múlva.  A mai nap 2026. november 23., hétfő.

=== 3. futás: ...
   eszköz: get_current_datetime({"date_format":"yyyy-MM-dd dddd"}) → 2026-11-23 hétfő
2. válasz: StopReason "end_turn", 315 output token
   szöveg: **2027. március 6., szombat.**  A mai nap 2026. november 23., hétfő. Ehhez 103 napot hozzáadva a dátum 2027. március 6., ami szombat.

Tokenek összesen: 5064 input, 1232 output
```

A 3 futás összesen kb. 0,1 cent.

## Az eredmény értelmezése

- **A kurzus kétlépéses forgatókönyve nálunk nem jött elő.** A Haiku 5.5 egyetlen eszközzel, fejben számolva is 3/3-szor helyes dátumot és napot adott, a hónaphosszakkal és az évváltással együtt. A kurzus a régebbi `claude-haiku-4-5`-tel készült, a mi modellünk viszont adaptív gondolkodással fut.
- **A számolás tokenbe kerül.** A második válasz 315–348 output token volt, a látható szöveg ebből kb. 30–60. A többi gondolkodás: így ellenőrizte a dátumaritmetikát. Egy `add_duration_to_datetime` eszköz ezt a munkát a kódra bízná, ami determinisztikus, és nem fogyaszt output tokent.
- **3 helyes futás nem bizonyíték.** A 3. fejezetben láttuk, mekkora a futásonkénti szórás. Dátumszámításnál a hiba ritka lehet, de ha előfordul, csendes: a válasz magabiztosan rossz. Éles rendszerben ezért eszköz kell, nem a modell fejszámolása.
- **A modell előrelátóan kért.** Mindhárom futásban `yyyy-MM-dd dddd` formátumot kért, vagyis a mai nap nevét is. Ezzel a hét napja egyszerű maradékszámítás: 103 = 14 × 7 + 5, és hétfő + 5 nap = szombat. A 24. leckében a szentestés kérdésnél ugyanezt láttuk.
- **A többkörös helyzet nálunk már a 25. leckében előjött:** a hibás `%H:%M:%S` után a modell újabb `tool_use`-t kért. Ezt a 27. lecke ciklusa fogja kezelni.

## Amit magammal viszek

- **A ciklus feltétele a `StopReason`, nem a válasz szövege.** Amíg `tool_use`, futtatni kell az eszközöket, és visszaküldeni az eredményt.
- **Az előzménykezelés egy helyen legyen.** A `CreateAsync` maga fűzi a választ az előzményhez, így a ciklusban nem lehet kihagyni. Ha kimarad, a következő `tool_result` egy nem létező `tool_use`-ra hivatkozna, és az API hibát adna.
- **Amit a kód pontosan ki tud számolni, azt ne a modell számolja.** A modell meg tudja csinálni, de drágábban, és nem garantáltan helyesen.
- **Egy Pythonos „bármit elfogadó” függvény C#-ban túlterhelésekre bomlik.** Ahol a változat értelmetlen (felhasználói üzenet `Message`-ből), azt kihagyjuk.

## Buktatók

- **Smart App Control:** kikapcsolva (25. lecke), nem volt gond.

## Következő lépés

[27. lecke: Implementing multiple turns](https://academy.claude.com/courses/building-with-the-claude-api/implementing-multiple-turns). A `run_conversation` ciklus, a `run_tools` és az eszközök névalapú elosztása (`run_tool`).
