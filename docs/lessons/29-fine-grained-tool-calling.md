# 29 – Fine grained tool calling

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/fine-grained-tool-calling
- **Típus:** kódos lecke (kb. 15 perc), eszközhívás streameléssel.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/29-fine-grained-tool-calling.cs`](code/29-fine-grained-tool-calling.cs)
- **Állapot:** ✅ 2026-11-23

## Miről szól

Streamelésnél az eszköz paramétereit is darabokban kapjuk meg, menet közben. Ezek az **`input_json`** események. Két mezőjük van:

- `partial_json`: a paraméter-JSON következő darabja;
- `snapshot`: az eddig összegyűlt JSON.

**Alapértelmezésben az API pufferel és validál.** Addig visszatartja a darabokat, amíg egy teljes **legfelső szintű kulcs–érték pár** el nem készül. Azt ellenőrzi a séma alapján, és utána egyben küldi el. A kurzus példájában (`abstract`, majd `meta` a `word_count`-tal és a `review`-val) először csend van, aztán egyszerre megjön a teljes `abstract`. Utána megint csend, aztán egyszerre a `meta`. Ezért látunk streamelés közben is „szünet, majd löket” mintát.

**Fine-grained tool calling** (`"eager_input_streaming": true` az eszköz definícióján): kikapcsolja az API oldali validálást.

- A darabok azonnal jönnek, ahogy a modell generálja őket, és nincs pufferelés.
- Cserébe **érvénytelen JSON is jöhet** (pl. `"word_count": undefined`), ezt a kódunknak kell kezelnie (`try` / `json.loads`). Validálással az API ilyenkor javítana, pl. szöveggé alakítaná az értéket, ami viszont nem biztos, hogy megfelel a sémának.

Akkor érdemes használni, ha a felhasználónak menet közben kell mutatni a paraméterek készülését, vagy a részeredmény feldolgozását minél korábban el kell kezdeni. A legtöbb alkalmazásnak az alapértelmezés is megfelel.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `client.messages.stream(...)`, `for chunk in stream` | `await foreach (RawMessageStreamEvent e in client.Messages.CreateStreaming(parameters))` | A 7. leckében is ezt használtuk |
| `chunk.type == "input_json"` | `e.TryPickContentBlockDelta(out var d) && d.Delta.TryPickInputJson(out var j)` | Uniótípusok, `TryPick*` |
| `chunk.partial_json` | `j.PartialJson` | |
| `chunk.snapshot` | **Nincs.** `StringBuilder`-be fűzzük a darabokat | A Python SDK stream-segédje építi a snapshotot, a C# SDK nyers eseményeket ad |
| `{**save_article_schema, "eager_input_streaming": True}` | `saveArticleSchema with { EagerInputStreaming = true }` | A `Tool` record, a `with` másolatot készít |
| `json.loads(chunk.snapshot)` + `except JSONDecodeError` | `JsonDocument.Parse(...)` + `catch (JsonException)`, utána sémaellenőrzés kódból | Az érvényes JSON sem biztos, hogy illeszkedik a sémára: a típusokat és a kötelező mezőket is ellenőrizni kell |
| A különbséget a videóban látni | Időbélyeg minden darabra, a darabok **löketekbe** csoportosítva (50 ms-nál nagyobb szünet választja el őket) | Így a pufferelés mérhető, nem csak érezhető |

## A kód lényege

```csharp
await foreach (RawMessageStreamEvent streamEvent in client.Messages.CreateStreaming(parameters))
{
    if (streamEvent.TryPickContentBlockStart(out var blockStart) && blockStart.ContentBlock.TryPickToolUse(out _))
        toolStartMs = clock.Elapsed.TotalMilliseconds;
    else if (streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickInputJson(out var inputJson))
    {
        chunks.Add((clock.Elapsed.TotalMilliseconds, inputJson.PartialJson));
        json.Append(inputJson.PartialJson);   // a „snapshot” kézzel
    }
    // ...
}

// Validálás nélkül (eager) érvénytelen JSON is jöhet: szigorúan dolgozzuk fel, és a sémát is ellenőrizzük.
try
{
    using JsonDocument document = JsonDocument.Parse(json.ToString());
    Console.WriteLine($"JSON: érvényes; séma: {ValidateArticle(document.RootElement)}");
}
catch (JsonException ex) { /* az eszközt nem futtatnánk, a hibát is_error-ral visszaküldenénk */ }
```

A `ValidateArticle` a kötelező mezőket és a típusokat ellenőrzi. A modell által megadott `word_count`-ot össze is veti az absztrakt valódi szószámával.

Ugyanazt a kérést (kb. 150 szavas absztrakt egy kitalált QuanNet-cikkhez, `save_article`-lel mentve) 2 × 2-szer futtattam, felváltva a két móddal.

## Kimenet

```
=== 1. futás, eager_input_streaming = false ===
tool_use blokk kezdete: 9292 ms, első JSON-darab: 9293 ms (várakozás: 0 ms), utolsó: 11903 ms, a stream vége: 11907 ms
242 darab, 1684 karakter, StopReason: "tool_use"
2 löket (50 ms-nál nagyobb szünet választja el őket):
    10900– 10903 ms (    3 ms)  183 darab  1279 kar  {"abstract": "Ebben a cikkben  … k nyilvánosan elérhetők."
    11903– 11903 ms (    1 ms)   58 darab   405 kar  , "meta": {"word_count":154,"r … ené a meggyőző erejét."}}
JSON: érvényes; séma: rendben; word_count: 154 (a modell szerint), 154 (valójában)

=== 1. futás, eager_input_streaming = true ===
tool_use blokk kezdete: 8500 ms, első JSON-darab: 8500 ms (várakozás: 0 ms), utolsó: 11482 ms, a stream vége: 11484 ms
143 darab, 1887 karakter, StopReason: "tool_use"
3 löket (50 ms-nál nagyobb szünet választja el őket):
     8539–  8877 ms (  338 ms)   17 darab   306 kar  {"abstract": "Ebben a cikkben  … eretben mutassa be. A jav
     8975– 10158 ms ( 1182 ms)   63 darab  1024 kar  asolt modell kétlépcsős felépí …  bemutatott kísérleteket.
    10217– 11482 ms ( 1266 ms)   62 darab   557 kar  ", "meta": {"word_count": 152, … ben kellene tárgyalni."}}
JSON: érvényes; séma: rendben; word_count: 152 (a modell szerint), 152 (valójában)

=== 2. futás, eager_input_streaming = false ===
tool_use blokk kezdete: 9131 ms, első JSON-darab: 9131 ms (várakozás: 0 ms), utolsó: 11809 ms, a stream vége: 11809 ms
242 darab, 1683 karakter, StopReason: "tool_use"
2 löket (50 ms-nál nagyobb szünet választja el őket):
    10867– 10869 ms (    2 ms)  190 darab  1328 kar  {"abstract": "Ez a tanulmány a … k nyilvánosan elérhetők."
    11809– 11809 ms (    0 ms)   51 darab   355 kar  , "meta": {"word_count":150,"r … ok alátámasztottságát."}}
JSON: érvényes; séma: rendben; word_count: 150 (a modell szerint), 150 (valójában)

=== 2. futás, eager_input_streaming = true ===
tool_use blokk kezdete: 11157 ms, első JSON-darab: 11157 ms (várakozás: 0 ms), utolsó: 14098 ms, a stream vége: 14099 ms
141 darab, 1820 karakter, StopReason: "tool_use"
2 löket (50 ms-nál nagyobb szünet választja el őket):
    11195– 12808 ms ( 1613 ms)   80 darab  1343 kar  {"abstract": "Ez a cikk a Quan … ábbi vizsgálatot igényel.
    12869– 14098 ms ( 1228 ms)   60 darab   477 kar  ", "meta": {"word_count": 146, …  szakmai hitelességét."}}
JSON: érvényes; séma: rendben; word_count: 146 (a modell szerint), 146 (valójában)

Tokenek összesen: 2560 input, 12039 output
```

Egy teljes futás (4 hívás) kb. 0,6 cent. Szinte az egész az output, és annak nagy része gondolkodás.

## Az eredmény értelmezése

- **A pufferelés pontosan úgy viselkedik, ahogy a kurzus leírja.** Validálással a teljes `abstract` (kb. 1300 karakter, 180–190 darab) **2–3 ms alatt**, egyszerre érkezett meg, kb. 1,6 másodperccel a `tool_use` blokk kezdete után. A `meta` szintén egyben jött, a stream legvégén. Egy legfelső szintű kulcs = egy löket. A darabolás megmarad, csak a darabok egyszerre jönnek meg.
- **Eagerrel a darabok folyamatosan jöttek**, kb. 3 másodpercen át, az első szöveg 39 ms-mal a blokk kezdete után. A löketek itt csak a generálás apró szünetei, nem a kulcsok határai: az első futásban az `abstract` közepén is volt egy 100 ms-os szünet.
- **Az eager nem teszi gyorsabbá a hívást, csak korábban mutat valamit.** A stream vége mindkét módban ugyanakkor jön (a `tool_use` kezdete után kb. 2,6–2,9 másodperccel). A nyereség az, hogy az `abstract` eleje kb. 1,6 másodperccel korábban látszik. Egy sok ezer tokenes paraméternél, pl. egy teljes fájl tartalmánál, ez a különbség percekre nőhet.
- **A várakozás nagy része nem a pufferelés, hanem a gondolkodás.** A `tool_use` blokk csak 8,5–11 másodperc után kezdődött. Előtte a modell gondolkodott (hívásonként kb. 2500–3000 output token). A pufferelés ehhez képest csak 1,6 másodperc. Ha a felhasználói élmény a cél, előbb a gondolkodás mennyiségét érdemes mérni és szabályozni (`effort`), és csak utána az eager streamelést.
- **Validálással az API újraszerializálja a JSON-t.** A puffereltben `"word_count":154` áll, szóköz nélkül. Az eagerben `"word_count": 152`, ahogy a modell írta. Ebből is látszik, hogy pufferelt módban az API feldolgozta és újra kiírta a paramétert, eagerben pedig a modell nyers kimenetét kapjuk. Ezért vannak eagerben kevesebb, de hosszabb darabok (141–143 a 242 helyett).
- **Érvénytelen JSON nem jött.** Mind a 8 eszközhívás (a két futás összesen) érvényes és sémahelyes volt. Egy ilyen rövid, egyszerű sémánál ez várható. A hibakezelés ettől még kell, mert ha egyszer előjön, csendes adatromlás lesz belőle.
- **A modell szószáma nem mindig pontos.** Az első (javítás előtti) futásban 155 / 157, 157 / 159 és 150 / 148 volt a modell szerinti és a valódi szószám. A második futásban mind egyezett. Amit kódból meg lehet számolni, azt kódból kell számolni (26. lecke).

## Amit magammal viszek

- **A pufferelés kulcsonként történik.** Egy nagy legfelső szintű mező (fájltartalom, hosszú szöveg) csak a végén, egyben érkezik meg. Ha ezt menet közben kell mutatni, akkor kell az `eager_input_streaming`.
- **Az eager a megjelenést gyorsítja, nem a választ.** Az összidő ugyanannyi.
- **Eagerrel a validálás a mi dolgunk:** szigorú feldolgozás (`JsonDocument.Parse`), sémaellenőrzés, a `max_tokens` leállás figyelése. Hiba esetén az eszközt nem futtatjuk, a hibát `is_error`-ral visszaküldjük.
- **A C# SDK-ban nincs `snapshot`,** a darabokat magunk fűzzük össze.
- **Mérni kell, nem érezni.** Az időbélyeges löketnézetből derült ki, hogy a késés nagy része a gondolkodás, nem a pufferelés.

## Buktatók

- **Az első löketnézet félrevezető volt.** Csak a löketek kezdetét írtam ki, ezért a folyamatos eager streamelés egyetlen nagy löketnek látszott (20 ms-os darabok, 50 ms-os küszöb). A löketek végét és hosszát is ki kell írni: a pufferelt löket 2–3 ms, az eager 1–1,6 másodperc.
- **A `tool_use` blokk egy üres `partial_json`-nal nyit.** A löketek számolásakor ezt ki kell hagyni.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[30. lecke: The text edit tool](https://academy.claude.com/courses/building-with-the-claude-api/the-text-edit-tool).
