# 27 – Implementing multiple turns

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/implementing-multiple-turns
- **Típus:** kódos lecke (kb. 15 perc), az eszközhasználati ciklus.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg:** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (új: `RunConversationAsync`, `RunToolsAsync`), pillanatkép: [`code/27-ClaudeChat.cs`](code/27-ClaudeChat.cs)
- **A lecke kódja:** [`code/27-implementing-multiple-turns.cs`](code/27-implementing-multiple-turns.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

A 26. lecke pszeudokódjából működő ciklus lesz. Négy része van:

1. **A ciklus feltétele a `stop_reason`.** Ha `"tool_use"`, a modell eszközt kér, és a ciklus folytatódik. Ha más, akkor kész a végső válasz, és kilépünk.
2. **`run_conversation`:** `chat` az eszközökkel → a válasz az előzménybe → kiírás → ha nem eszközkérés, vége → `run_tools` → az eredmények felhasználói üzenetként az előzménybe → újra.
3. **`run_tools`:** egy válaszban **több** `tool_use` blokk is lehet. Mindegyikre pontosan egy `tool_result` kell, ugyanazzal az azonosítóval. Az eszköz kimenete `json.dumps`-szal szöveg lesz. Kivételnél `"Error: {e}"` és `is_error: True` megy vissza, hogy a modell is tudjon róla.
4. **`run_tool`:** az eszköz neve alapján eldönti, melyik függvényt kell hívni (`if tool_name == ...`). Új eszköznél csak ide kell egy ág, a ciklushoz nem kell nyúlni.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `while True:` | `for (turn = 1; ; turn++)` és `maxTurns = 10` | Egy beragadt modell (pl. mindig hibát kap, és mindig újrapróbálja) végtelen ciklusban égetné a tokent. 10 kör után kivétel |
| `run_conversation` → `messages` | `RunConversationAsync` → a végső `Message`; az előzmény a `messages` listában marad | A hívónak a végső válasz kell, az előzményt amúgy is ő adta át |
| `print(text_from_message(response))` a cikluson belül | `onResponse` és `onToolResult` visszahívás | A ciklus a hívási rétegben van, a kiírás a `Program.cs` dolga. A réteg nem ír a konzolra |
| `run_tool(name, input)` → bármilyen érték, `json.dumps` | `Func<ToolUseBlock, Task<string>>` | Az eszközeink eleve szöveget adnak. Az `async` a későbbi, hálózatot használó eszközök (webkeresés, RAG) miatt kell |
| `get_current_datetime(**tool_input)` | `GetString(toolUse.Input, "date_format") ?? DefaultDateFormat` | C#-ban nincs `**kwargs`, a JSON-paramétereket egyenként kell kiolvasni |
| `except Exception as e` | `catch (Exception ex) when (ex is not OperationCanceledException)` | A megszakítás nem az eszköz hibája, azt tovább kell engedni |
| `f"Error: {e}"` | `$"Hiba: {ex.Message}"` | Csak az üzenet megy a modellnek. A stack trace nem segít neki, és belső részleteket fedne fel |
| A blokkok egymás után futnak | Ugyanígy, egymás után | Párhuzamosan is futhatnának (`Task.WhenAll`), de a sorrend és a hibakezelés így egyszerűbb. Lassú eszközöknél érdemes lesz átgondolni |

## A kód lényege

```csharp
public async Task<Message> RunConversationAsync(List<MessageParam> messages, IReadOnlyList<Tool> tools,
    Func<ToolUseBlock, Task<string>> runTool, string? system = null, Action<Message>? onResponse = null,
    Action<ToolUseBlock, string, bool>? onToolResult = null, int maxTurns = 10)
{
    for (int turn = 1; ; turn++)
    {
        Message response = await CreateAsync(messages, tools, system);   // az előzményhez is hozzáfűzi
        onResponse?.Invoke(response);

        // A leállás oka mondja meg, kell-e eszközt futtatni; a szöveg tartalma nem számít.
        if (response.StopReason != StopReason.ToolUse)
            return response;

        if (turn == maxTurns)
            throw new InvalidOperationException($"A modell {maxTurns} hívás után is eszközt kér; a ciklus leállt.");

        AddUserMessage(messages, await RunToolsAsync(response, runTool, onToolResult));
    }
}
```

A `RunToolsAsync` minden `ToolUseBlock`-ra egy `ToolResultBlockParam`-ot készít. A kivételt elkapja, és `is_error = true`-val adja vissza. Az elosztás a `Program.cs`-ben egy `switch`:

```csharp
Task<string> RunTool(ToolUseBlock toolUse) => Task.FromResult(toolUse.Name switch
{
    "get_current_datetime" => dateTimeTools.GetCurrentDateTime(
        GetString(toolUse.Input, "date_format") ?? DateTimeTools.DefaultDateFormat),
    _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
});
```

Három kérdést futtattam, mindegyik a ciklus egy-egy útját próbálja ki:

1. **hibaág:** a modell szándékosan rossz formátumot küld, hibát kap, javít;
2. **több eszközkérés egy válaszban;**
3. **eszköz nélküli kérdés:** a ciklus az első válasz után kilép.

## Kimenet

```
> Teszteljük az eszköz hibakezelését. Az első hívásban betű szerint ezt a date_format értéket add át, ne alakítsd át: %H:%M:%S. Ha hibát kapsz, javítsd, és mondd meg a pontos időt.
1. kör: StopReason "tool_use", 1 eszközkérés, 117 output token
   eszköz: get_current_datetime({"date_format":"%H:%M:%S"}) → HIBA: Hiba: A date_format (%H:%M:%S) Python strftime formátumnak tűnik. .NET egyéni formátum kell, például: yyyy-MM-dd HH:mm:ss.
2. kör: StopReason "tool_use", 1 eszközkérés, 140 output token
   szöveg: Hibát kaptam: az eszköz szerint a `%H:%M:%S` Python strftime formátum, de .NET egyéni formátum kell. Javítom a formátumot `HH:mm:ss`-re és újra hívom.
   eszköz: get_current_datetime({"date_format":"HH:mm:ss"}) → 15:21:39
3. kör: StopReason "end_turn", 0 eszközkérés, 103 output token
   szöveg: A javított hívás sikeres volt. A pontos budapesti helyi idő: **15:21:39**.  Az első hívás hibát adott, mert a `%` jelű Python strftime formátumot nem fogadja el az eszköz. A `HH:mm:ss` .NET formátummal már működött.
Előzmény: 6 üzenet (user: text, assistant: thinking+tool_use, user: tool_result, assistant: text+tool_use, user: tool_result, assistant: text)

> Két külön eszközhívással kérd le az aktuális időt: az egyikben csak az órát és a percet, a másikban csak a hét napját. Utána egy mondatban foglald össze.
1. kör: StopReason "tool_use", 2 eszközkérés, 109 output token
   eszköz: get_current_datetime({"date_format":"HH:mm"}) → 15:21
   eszköz: get_current_datetime({"date_format":"dddd"}) → hétfő
2. kör: StopReason "end_turn", 0 eszközkérés, 31 output token
   szöveg: Budapesten most hétfő van, és a helyi idő szerint 15:21 van.
Előzmény: 4 üzenet (user: text, assistant: tool_use+tool_use, user: tool_result+tool_result, assistant: text)

> Hány perc van egy napban?
1. kör: StopReason "end_turn", 0 eszközkérés, 44 output token
   szöveg: Egy napban 24 óra van, egy óra pedig 60 perc, így:  24 × 60 = **1440 perc**
Előzmény: 2 üzenet (user: text, assistant: text)

Tokenek összesen: 5673 input, 544 output
```

A futás kb. 0,07 cent. A „HIBA: Hiba:” dupla: az első a napló jelzése (`is_error`), a második a modellnek küldött szöveg eleje.

## Az eredmény értelmezése

- **A ciklus mindhárom utat jól kezeli.** A hibaágon 3 kör kellett (hiba → javítás → válasz), két eszközkérésnél 2, eszköz nélkül 1. A kód ugyanaz, a körök számát a modell dönti el.
- **Az önjavítás végig lefutott.** A 25. leckében a javított kérés már nem futott le, mert csak egy kört kezeltünk. Most a modell elolvasta a hibaüzenetet, `HH:mm:ss`-sel újra kérte az eszközt, és a végén meg is magyarázta, mi történt.
- **Az enyhe kérés nem elég a hibaághoz.** Az első futásban a 25. lecke kérdését használtam („pontosan ezt a formátumot add át”). Ekkor a modell magától átírta `HH:mm:ss`-re, és hiba nem keletkezett. Hogy a hibaág biztosan lefusson, nyomatékosabb kérés kellett („betű szerint add át, ne alakítsd át”). Hibakezelést tesztelni ezért megbízhatóbb **kódból**, egy hamis eszközzel, mint a modell rábeszélésével.
- **Végre megjelent a szöveg + tool_use páros.** A kurzus ezt a 24. leckében mutatta, nálunk eddig nem jött elő. A hibaág 2. körében a modell előbb leírta, mit csinál („Javítom… és újra hívom”), utána kérte az eszközt. A `TextFromMessage` és a `ToParams` ezt is kezeli.
- **A párhuzamos eszközkérés működik.** A két kérés egy válaszban jött, a két eredmény egy felhasználói üzenetben ment vissza (`tool_result+tool_result`). Az API ezt el is fogadta, tehát a párosítás jó.
- **Az eszköz nélküli kérdés nem fizet a ciklusért.** Egy hívás, `end_turn`, kilépés. A sémát persze ilyenkor is elküldtük, ami kb. 700 input token.

## Amit magammal viszek

- **A ciklus kicsi, a lényeg a szerződés:** a `StopReason` dönt, minden `tool_use`-ra pontosan egy `tool_result` megy, és az előzménybe minden blokk bekerül.
- **A `while (true)` mellé korlát kell.** Egy LLM-es ciklusban a végtelen ciklus nem lefagyás, hanem számla.
- **A ciklus legyen egy helyen és általános.** Az eszközök a `switch`-be kerülnek, a kiírás visszahívásba. Így a 28. lecke új eszközeinél a ciklushoz nem kell nyúlni.
- **Az eszköz kivétele adat a modellnek, a megszakítás nem az.** A `catch (Exception)` mellé `when (ex is not OperationCanceledException)` kell.
- **A hibakezelést kódból teszteld.** A modell „rábeszélése” nem determinisztikus.

## Buktatók

- **`MessageParam.Role` helyett `TryPickUser`.** Az előzmény kiírásához a szerepet a `Role.User` enummal akartam vizsgálni, de ilyen típus nincs. A `MessageParam` unió (user / assistant), a `TryPickUser(out _)` a helyes kérdés.
- **Az `onToolResult` első változata a `ToolResultBlockParam`-ot is átadta.** Ebből a tartalom csak uniótípusként érhető el (25. lecke), ezért a visszahívás most a szöveget és az `isError`-t kapja.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[28. lecke: Using multiple tools](https://academy.claude.com/courses/building-with-the-claude-api/using-multiple-tools). Több eszköz egyszerre (pl. `add_duration_to_datetime`), a ciklus változatlan.
