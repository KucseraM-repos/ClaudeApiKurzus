# 25 – Sending tool results

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/sending-tool-results
- **Típus:** kódos lecke, az első teljes eszközhasználati kör.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/25-sending-tool-results.cs`](code/25-sending-tool-results.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

A 24. leckében a modell eszközt kért (`tool_use` blokk). Most lefuttatjuk az eszközt, és visszaküldjük az eredményt, hogy a modell meg tudja írni a végső választ.

Az eredmény egy **tool_result blokk** egy **felhasználói** üzenetben. Részei:

- `tool_use_id`: a kérés (`tool_use` blokk) azonosítója. Ezzel párosítja a modell a kérést és az eredményt. Ha egy válaszban több `tool_use` blokk van, mindegyikre külön `tool_result` kell, ugyanabban a felhasználói üzenetben.
- `content`: az eszköz kimenete **szövegként**.
- `is_error`: igaz, ha az eszköz futása hibát adott.

A folytató hívásban a teljes előzményt küldjük: a kérdést, az asszisztens `tool_use` válaszát és a felhasználói `tool_result` üzenetet. **Az eszközsémát is újra el kell küldeni**, mert az előzmény hivatkozik rá. A modell ezután a szokásos szöveges választ adja.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `response.content[0].id` | `TryPickToolUse` szűrés, minden `ToolUseBlock`-ra egy eredmény | Előtte gondolkodás is állhat, és lehet több eszközkérés is |
| `{"type": "tool_result", "tool_use_id": ..., "content": ..., "is_error": False}` | `new ToolResultBlockParam { ToolUseID, Content, IsError }` | A típusos SDK-ban ez egy osztály, nem szótár |
| `add_user_message(messages, [tool_result])` | `ClaudeChat.AddUserMessage(messages, List<ContentBlockParam>)` | A 24. leckében készült túlterhelés |
| A függvény közvetlen hívása | `RunTool`: `switch` az eszköz nevére, a hiba `is_error`-ként megy vissza | A kivétel nem szakítja meg a programot, a modell kapja meg a hibaüzenetet |
| `json.dumps(result)` | A `GetCurrentDateTime` eleve szöveget ad | Nincs mit szerializálni |

## A kód lényege

```csharp
List<ContentBlockParam> toolResults = [];
foreach (ToolUseBlock toolUse in toolUses)
{
    (string content, bool isError) = RunTool(toolUse);
    toolResults.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = content, IsError = isError });
}

ClaudeChat.AddUserMessage(messages, toolResults);

// Az eszközsémát a második hívásban is el kell küldeni, mert az előzmény hivatkozik rá.
Message final = await chat.CreateAsync(messages, tools);
```

A `RunTool` az `ArgumentException`-t elkapja, és a hibaüzenetet `is_error = true`-val adja vissza. A 22. leckében ezért írtuk a hibaüzeneteket a modellnek szóló, javítási tippet adó mondatokra (pl. „Python strftime formátumnak tűnik… .NET egyéni formátum kell, például: …”). A paraméter nevét (`dateFormat`) ezért vettük ki a kivételből: a modell a C#-os nevet nem ismeri.

Két kérdést futtattam:

1. a kurzus esete: „Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.”;
2. hibás bemenet: a felhasználó kifejezetten strftime-formátumot kér (`%H:%M:%S`), az eszköz viszont .NET-formátumot vár.

## Kimenet

Első futás:

```
> Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.
1. válasz: StopReason "tool_use"
   eszköz: get_current_datetime({"date_format":"HH:mm:ss"}) → "13:42:41"
2. válasz: StopReason "end_turn"
A pontos idő Budapesten: **13:42:41**

> Kérd le az aktuális időt, és pontosan ezt a formátumot add át az eszköznek: %H:%M:%S
1. válasz: StopReason "tool_use"
   eszköz: get_current_datetime({"date_format":"%H:%M:%S"}) → HIBA: "A date_format (%H:%M:%S) Python strftime formátumnak tűnik. ..."
2. válasz: StopReason "tool_use"
Az eszköz visszautasította a `%H:%M:%S` formátumot, mert az Python strftime-stílusú, a rendszer pedig .NET formátumot vár.
A megfelelő .NET-megfelelője a `HH:mm:ss`, ezzel kérem le az időt.
(A modell újabb eszközhívást kér; ezt egy ciklus kezelné, ez a 26-27. lecke.)

Tokenek összesen: 3546 input, 624 output
```

Második futás (a naplózás javítása után, ugyanaz a kód):

```
> Mennyi most a pontos idő? Óra:perc:másodperc formában add meg.
1. válasz: StopReason "tool_use"
   eszköz: get_current_datetime({"date_format":"HH:mm:ss"}) → 13:43:06
2. válasz: StopReason "end_turn"
A pontos idő Budapesten most 13:43:06.

> Kérd le az aktuális időt, és pontosan ezt a formátumot add át az eszköznek: %H:%M:%S
1. válasz: StopReason "tool_use"
   eszköz: get_current_datetime({"date_format":"HH:mm:ss"}) → 13:43:09
2. válasz: StopReason "end_turn"
Az aktuális budapesti helyi idő: **13:43:09**.

Tokenek összesen: 3622 input, 475 output
```

Egy futás kb. 3600 input és 500–600 output token, kb. 0,05 cent.

## Az eredmény értelmezése

- **A kurzus esete elsőre működik.** A modell `HH:mm:ss`-t kér, megkapja az időt, és egy mondatban válaszol. A válaszban „Budapesten” szerepel, pedig a kérdés nem említette: az eszköz leírásából tudja, hogy budapesti idő jön vissza.
- **A hibás bemenetre kétféle viselkedést láttam.** Az első futásban a modell szó szerint követte a felhasználót, és `%H:%M:%S`-t küldött, holott a séma leírása ezt tiltja. A felhasználó kifejezett utasítása tehát erősebb volt a séma leírásánál. A második futásban viszont a modell maga átírta `HH:mm:ss`-re, és hiba nem is keletkezett. Ugyanaz a kérdés, más döntés: a validációt ezért nem lehet a séma leírására bízni, a kódnak is ellenőriznie kell.
- **Az `is_error` működik.** Az első futásban a modell elolvasta a hibaüzenetet, megértette, mi a gond, és a javasolt formátummal újra kérte az eszközt. Ehhez kellett, hogy a hibaüzenet a modellnek szóljon, és megmondja, mi a helyes formátum.
- **A második kör is `tool_use` lehet.** A javított kérést már nem futtattuk le, mert a kódunk egy kört kezel. Ez pontosan az a helyzet, amire a 26–27. lecke ciklusa kell: addig hívjuk az eszközöket, amíg a `StopReason` nem `end_turn`.
- **A `ToolResultBlockParam.Content` nem sima `string`.** Szövegként vagy blokkok listájaként is megadható, ezért uniótípus. A `ToString()` a JSON-alakot adja (idézőjelekkel, `á` escape-ekkel), ezt láttam az első futás naplójában. A naplóba ezért a saját változónkat írjuk ki, nem a blokk mezőjét.

## Amit magammal viszek

- **Minden `tool_use` blokkra pontosan egy `tool_result`, ugyanazzal az azonosítóval**, egy felhasználói üzenetben. Nem a `content[0]`-ra építünk, hanem az összes eszközkérést kezeljük.
- **Az eszköz hibája adat, nem kivétel.** Az `is_error = true` és egy jó hibaüzenet lehetővé teszi, hogy a modell maga javítson. A program nem áll le, és a felhasználó sem lát stack trace-t.
- **A hibaüzenet a modellnek szól.** Legyen benne, mi a hiba és mi a helyes forma. A belső részletek (paraméternév, stack trace) csak összezavarják.
- **A séma leírása tanács, nem garancia.** A felhasználó utasítása felülírhatja, ezért az eszköznek a bemenetet ellenőriznie kell.
- **Az eszközsémát minden hívásban küldeni kell**, a folytatásokban is.

## Buktatók

- **Smart App Control:** a lecke elején a SAC az alkalmazás exe-jét és a NuGet-csomag aláíratlan `Anthropic.dll`-jét is letiltotta (0x800711C7). Az `Anthropic.dll` bájtra azonos volt a NuGet-gyorsítótárban lévő, korábban futó példánnyal, tehát a SAC felhőbeli döntése változott meg. A saját kódunk módosítása itt nem segít, mert nem a mi fájlunkról van szó. 2026-11-23-án kikapcsoltam a SAC-ot, azóta fut.
- **A `ToolResultBlockParam.Content` kiírása JSON-t ad** (lásd fent).

## Következő lépés

[26. lecke: Multi-turn conversations with tools](https://academy.claude.com/courses/building-with-the-claude-api/multi-turn-conversations-with-tools). A modell egymás után több eszközhívást is kérhet. Ezt egy ciklus kezeli, amely addig fut, amíg a `StopReason` `tool_use`.
