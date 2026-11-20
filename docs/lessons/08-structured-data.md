# 08 – Structured data

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/structured-data
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Állapot:** ✅ 2026-11-17, a Python-lecke módszere helyett strukturált kimenettel

## Miről szól

Ha Claude-tól JSON-t, kódot vagy listát kérünk, általában „becsomagolja”: markdown-blokkba teszi, és magyarázatot fűz hozzá. Egy alkalmazásnak viszont tiszta, géppel feldolgozható kimenet kell. A példa egy **AWS EventBridge szabálygenerátor**.

A Python-lecke megoldása:

1. **Prefill:** a beszélgetés végére egy ` ```json ` asszisztensüzenet kerül, így Claude egyből a JSON tartalmával folytatja.
2. **Stop sequence:** a `stop_sequences=["```"]` leállítja a generálást, amikor Claude le akarná zárni a blokkot.
3. **Feldolgozás:** `json.loads(text.strip())`.

A lecke maga jelzi: **a Claude 4.6 és az újabb modellek a prefillt hibával elutasítják.** Ezeken strukturált kimenetet kell használni.

## Python → C#

| Python-lecke | C# (modern megoldás) |
|---|---|
| `add_assistant_message(messages, "```json")` (prefill) | Nem használható (400). Helyette `OutputConfig = new OutputConfig { Format = new JsonOutputFormat { Schema = ... } }` |
| `stop_sequences=["```"]` | `StopSequences = ["```"]` (létezik, de prefill nélkül itt nincs értelme) |
| `json.loads(text.strip())` | `JsonSerializer.Deserialize<EventBridgeRule>(json)` egy recordba |
| — | `catch (AnthropicBadRequestException ex)` a 400-as hibára |

## A kód (a lényeges részek)

A teljes változat itt van elmentve: [`code/08-structured-data.cs`](code/08-structured-data.cs) (három lépés: sima kérés, prefill-próba, strukturált kimenet).

```csharp
// 3. lépés: strukturált kimenet
string json = await Chat(client, structuredMessages, systemPrompt, outputConfig: CreateEventBridgeRuleOutputConfig());
EventBridgeRule rule = JsonSerializer.Deserialize<EventBridgeRule>(json)
    ?? throw new InvalidOperationException("A válasz nem deszerializálható EventBridgeRule-lá.");

static OutputConfig CreateEventBridgeRuleOutputConfig()
{
    // additionalProperties: false minden objektumszinten – így a modell nem tehet bele kitalált mezőket.
    var stringArray = new { type = "array", items = new { type = "string" } };

    return new OutputConfig
    {
        Format = new JsonOutputFormat
        {
            Schema = new Dictionary<string, JsonElement>
            {
                ["type"] = JsonSerializer.SerializeToElement("object"),
                ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
                {
                    ["source"] = stringArray,
                    ["detail-type"] = stringArray,
                    ["detail"] = new Dictionary<string, object>
                    {
                        ["type"] = "object",
                        ["properties"] = new Dictionary<string, object> { ["state"] = stringArray },
                        ["required"] = new[] { "state" },
                        ["additionalProperties"] = false,
                    },
                }),
                ["required"] = JsonSerializer.SerializeToElement(new[] { "source", "detail-type", "detail" }),
                ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            },
        },
    };
}

// A Chat új opcionális paraméterei – mindet csak akkor állítjuk be, ha van értékük:
//   OutputConfig? outputConfig = null, List<string>? stopSequences = null
//   if (outputConfig is not null) parameters = parameters with { OutputConfig = outputConfig };
//   if (stopSequences is not null) parameters = parameters with { StopSequences = stopSequences };

record EventBridgeRule(
    [property: JsonPropertyName("source")] string[] Source,
    [property: JsonPropertyName("detail-type")] string[] DetailType,
    [property: JsonPropertyName("detail")] EventBridgeDetail Detail);

record EventBridgeDetail(
    [property: JsonPropertyName("state")] string[] State);
```

## Kimenet

```
=== 1. lépés: sima kérés ===
[Input: 74, output: 262, stop: "end_turn"]
Itt egy minimális EventBridge szabálymintát (event pattern) találsz, ... :

```json
{
  "source": ["aws.ec2"],
  "detail-type": ["EC2 Instance State-change Notification"],
  "detail": { "state": ["running"] }
}
```

Ha az összes állapotváltozást figyelni szeretnéd, ... (+ egy aws CLI példa bash blokkban)

=== 2. lépés: prefill + stop sequence (a Python-lecke módszere) ===
400-as hiba, ahogy vártuk: Status Code: BadRequest
{"type":"error","error":{"type":"invalid_request_error","message":"This model does not support assistant message prefill. The conversation must end with a user message."}, ...}

=== 3. lépés: strukturált kimenet ===
[Input: 414, output: 51, stop: "end_turn"]
Nyers válasz:
{"source":["aws.ec2"],"detail-type":["EC2 Instance State-change Notification"],"detail":{"state":["running"]}}

Deszerializálva C# recordba:
  Source:     aws.ec2
  DetailType: EC2 Instance State-change Notification
  State:      running
```

## Az eredmény értelmezése

- **1. lépés:** a JSON tartalmilag jó, de markdown-blokkban jön, előtte bevezető, utána magyarázat és még egy bash-példa is. Géppel így nem lehet feldolgozni anélkül, hogy kivágnánk belőle a JSON-t.
- **2. lépés:** az API egyértelműen megmondja, mi a baj: *„This model does not support assistant message prefill. The conversation must end with a user message.”*
- **3. lépés:** pontosan a sémára illeszkedő, tömör JSON jött, amit egyetlen sorral recordba lehetett deszerializálni.
- **A tokenek:** az input 74-ről **414-re** nőtt. A strukturált kimenetnél az API a sémát és a formátumra vonatkozó utasításokat is hozzáadja a kéréshez, és ez input tokennek számít. Az output viszont 262-ről **51-re** esett, mert elmaradt a magyarázat és a markdown. Haiku 5.5-ös árakon (input 0,10 USD, output 0,50 USD millió tokenenként) a kb. +340 input token kevesebbe kerül, mint amennyit a kb. −211 output token megspórol, ezért ez a hívás összességében olcsóbb lett.

## Amit magammal viszek

- **Gépi feldolgozásra mindig strukturált kimenetet használok, nem promptot és nem prefillt.** A prompt csak kér, a séma kényszerít. A prefill az új modelleken amúgy sem működik.
- **A séma szabályai:** minden objektumnál `required` és `additionalProperties: false` kell, különben a modell kitalált mezőket tehet bele.
- **A `StopReason` értékét továbbra is ellenőrizni kell.** `max_tokens` esetén a JSON csonka lehet, és a deszerializálás elszáll. Elutasításnál (`refusal`) sem jön érvényes JSON.
- **A séma ára az input oldalon jelenik meg.** Egy nagy séma minden hívásnál input token. Sok hívásnál ez a prompt caching (43–45. lecke) egyik jelöltje.
- **.NET-es ötlet:** a .NET 9-től a `System.Text.Json.Schema.JsonSchemaExporter` egy C# típusból JSON sémát generál. Így a séma a recordból jöhetne, nem kézzel írt dictionaryből. A `required` és az `additionalProperties: false` miatt valószínűleg utólag igazítani kell rajta. Érdemes kipróbálni, ha bonyolultabb sémák jönnek.
- **Kötőjeles JSON-mezőnevekhez `[JsonPropertyName]`** kell. A C# azonosító maradjon PascalCase.

## Buktatók

### A Smart App Control ismét letiltotta a fordítást

A 8. lecke első fordítását a SAC letiltotta (`FileLoadException`, 0x800711C7). Kiderült, hogy a SAC döntése fordításonként (hash-enként) gyakorlatilag kiszámíthatatlan, és a `PathMap` sem véd ellene. A determinisztikus fordítás miatt egy sima Rebuild ugyanazt a letiltott DLL-t adja vissza, ezért a forráson kellett egy apró változtatás, utána ment át. A tartós megoldás a SAC kikapcsolása lenne. Ez az én döntésem.

## Következő

- **Kvíz:** „Quiz on accessing Claude with the API”, az 1. fejezet zárása (a kurzus oldalán).
- **Következő lecke:** [09 – Prompt evaluation](https://academy.claude.com/courses/building-with-the-claude-api/prompt-evaluation), a 2. fejezet kezdete. Arról szól, hogyan mérjük objektíven, hogy egy prompt jól működik-e.
