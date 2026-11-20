# 23 – Tool schemas

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/tool-schemas
- **Típus:** kódos lecke (kb. 7 perc), modellhívás nélkül.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A séma:** [`Tools/DateTimeTools.cs`](../../ClaudeApiKurzus/Tools/DateTimeTools.cs) (`GetCurrentDateTimeSchema`), pillanatkép: [`code/23-DateTimeTools.cs`](code/23-DateTimeTools.cs)
- **A lecke kódja:** [`code/23-tool-schemas.cs`](code/23-tool-schemas.cs)
- **Állapot:** ✅ 2026-11-20

## Miről szól

Az eszközfüggvény után a következő lépés a **JSON-séma**, ami megmondja a modellnek, milyen argumentumokat vár a függvény, és mikor kell használni. A séma a modellnek szóló dokumentáció.

A JSON Schema nem AI-specifikus: régóta használt adatvalidációs szabvány, és az AI-világ azért vette át, mert kényelmesen leírja a függvényparamétereket.

Egy eszköz specifikációja három részből áll:

| Rész | Tartalom |
|---|---|
| `name` | Rövid, beszédes név (pl. `get_weather`) |
| `description` | Mit csinál az eszköz, mikor kell használni, mit ad vissza |
| `input_schema` | Az argumentumokat leíró JSON-séma |

A jó leírás:

- 3-4 mondat arról, mit csinál az eszköz;
- leírja, **mikor** használja a modell;
- elmondja, milyen adatot ad vissza;
- minden argumentumnak részletes leírása van.

**Az egyszerű út:** a sémát nem kell kézzel írni. Elég bemásolni a függvényt Claude-nak az Anthropic tool use dokumentációjával együtt, és megkérni, hogy írjon hozzá sémát a bevált gyakorlatok szerint.

Elnevezési minta a kódban: `get_current_datetime` mellé `get_current_datetime_schema`. Pythonban a `ToolParam` típus adja a típusellenőrzést.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `get_current_datetime_schema = {...}` dict | `DateTimeTools.GetCurrentDateTimeSchema` statikus `Tool` tulajdonság, a függvény mellett | Ugyanaz az elnevezési minta, a függvény és a séma egy osztályban |
| `ToolParam({...})` a típusellenőrzéshez | `Anthropic.Models.Messages.Tool` + `InputSchema` | C#-ban a típus eleve kötelező. Az `InputSchema.Type` értéke automatikusan `"object"` |
| `properties` beágyazott dict | `Dictionary<string, JsonElement>`, a tulajdonságok `JsonSerializer.SerializeToElement`-tel | Így bármilyen JSON Schema kulcsszó megadható. A `default` C#-ban foglalt szó, ezért `@default` |
| strftime a leírásban | .NET egyéni formátum, a `%` tiltását is kimondva | Ugyanaz a szerződés, mint a függvény validálásáé (22. lecke) |
| Angol leírás | Magyar leírás, angol név (`get_current_datetime`, `date_format`) | A név azonosító, a leírás a modellnek szóló utasítás |
| Claude generálja a sémát | Kézzel írt séma, mellé összehasonlításként az `AIFunctionFactory` által generált | .NET-ben a metódusból is generálható séma, lásd lent |

## A kód lényege

```csharp
public static Tool GetCurrentDateTimeSchema { get; } = new()
{
    Name = "get_current_datetime",
    Description =
        "Visszaadja az aktuális dátumot és időt budapesti helyi idő szerint (Europe/Budapest, a nyári időszámítással együtt), a megadott formátumban. " +
        "Akkor használd, ha a válaszhoz tudni kell a mai dátumot, a pontos időt vagy a hét napját, például relatív időpontok („holnap”, „jövő csütörtök”) értelmezéséhez. " +
        "A mai dátumot magadtól nem ismered, ezért ilyenkor mindig ezt az eszközt hívd, ne becsülj. " +
        "Az eredmény egy formázott szöveg, például „2026-11-20 14:30:25”; a hét napjának és a hónapnak a neve magyarul jelenik meg.",
    InputSchema = new()
    {
        Properties = new Dictionary<string, JsonElement>
        {
            ["date_format"] = JsonSerializer.SerializeToElement(new
            {
                type = "string",
                description =
                    ".NET egyéni dátumformátum, nem Python strftime: a % jel nem használható. " +
                    "Példák: yyyy-MM-dd HH:mm:ss (alapértelmezett), HH:mm (óra és perc), dddd (a hét napja), " +
                    "yyyy-MM-ddTHH:mm:sszzz (ISO 8601 az időzóna-eltolással).",
                @default = DefaultDateFormat,
            }),
        },
        Required = [],
    },
};
```

A leírás négy mondata pontosan a lecke négy szempontját követi: mit csinál, mikor kell használni, miért ne becsüljön (ez a 21. lecke próbájából jön), és mit ad vissza.

## Kimenet: a séma a dróton

A `Tool` objektum `JsonSerializer`-rel szerializálva pontosan a wire-formátumot adja:

```json
{
  "name": "get_current_datetime",
  "description": "Visszaadja az aktuális dátumot és időt budapesti helyi idő szerint [...]",
  "input_schema": {
    "type": "object",
    "properties": {
      "date_format": {
        "type": "string",
        "description": ".NET egyéni dátumformátum, nem Python strftime: a % jel nem használható. [...]",
        "default": "yyyy-MM-dd HH:mm:ss"
      }
    },
    "required": []
  }
}
```

## Az egyszerű út .NET-ben: `AIFunctionFactory`

A kurzus Claude-dal generáltatja a sémát. .NET-ben van egy determinisztikus út is: a Microsoft.Extensions.AI `AIFunctionFactory.Create` a metódus szignatúrájából és a `[Description]` attribútumokból generálja a sémát. A csomag (`Microsoft.Extensions.AI.Abstractions` 10.5.1) tranzitív függőségként már bent van, mert az Anthropic SDK hozza.

```csharp
AIFunction generated = AIFunctionFactory.Create(
    ([Description(".NET egyéni dátumformátum, nem Python strftime.")] string date_format = DateTimeTools.DefaultDateFormat)
        => tools.GetCurrentDateTime(date_format),
    name: "get_current_datetime",
    description: "Visszaadja az aktuális dátumot és időt budapesti helyi idő szerint.");
```

```json
{
  "type": "object",
  "properties": {
    "date_format": {
      "description": ".NET egyéni dátumformátum, nem Python strftime.",
      "type": "string",
      "default": "yyyy-MM-dd HH:mm:ss"
    }
  }
}
```

| | Kézzel írt (`Tool`) | Generált (`AIFunctionFactory`) |
|---|---|---|
| Név és leírás | A sémában (`name`, `description`) | Az `AIFunction.Name` és `.Description` tulajdonságban, külön |
| Paraméter típusa | Kézzel: `"type": "string"` | A C#-os típusból |
| Alapértelmezett érték | Kézzel: `"default"` | A C#-os paraméter alapértelmezett értékéből |
| `required` | Kézzel: üres tömb | Kimarad, mert minden paraméternek van alapértéke |
| Elcsúszhat-e a kódtól? | Igen, ha a függvény változik, a sémát is kézzel kell követni | Nem, a szignatúrából készül |

## Amit magammal viszek

- **A leírás a prompt része.** Ugyanazok a szabályok vonatkoznak rá, mint a 3. fejezet promptjaira: egyértelmű, konkrét, és kimondja, mikor kell használni. A „ne becsülj, hívd az eszközt” mondat egy mért hibára válasz.
- **A séma és a függvény szerződése egy.** A `date_format` leírása, a függvény validálása és a hibaüzenete ugyanazt mondja (.NET-formátum, nincs `%`). Ha az egyik változik, a másik kettőt is igazítani kell.
- **A kézzel írt séma elcsúszhat a kódtól.** A generált sémánál ez nem fordulhat elő. Kevés eszköznél a kézi séma átlátható és tanulságos, sok eszköznél az `AIFunctionFactory` vagy egy MEAI-s `IChatClient` a biztonságosabb. Ezt a fejezet végén összehasonlítom.
- **A tranzitív függőségre építeni törékeny.** Ha az `AIFunctionFactory`-t élesben használnám, a `Microsoft.Extensions.AI` csomagot közvetlenül is hivatkoznám, ne az Anthropic SDK verziójától függjön.
- **A `Tool` szerializálása megmutatja, mi megy át a dróton.** Hibakereséskor ez gyorsabb, mint a dokumentációt böngészni.

## Buktatók

- **A `default` foglalt szó C#-ban:** a névtelen típusban `@default` kell, a JSON-ba `default` kerül.
- **Smart App Control:** ezúttal nem tiltott le semmit.

## Következő lépés

[24. lecke: Handling message blocks](https://academy.claude.com/courses/building-with-the-claude-api/handling-message-blocks). Itt hívjuk először a modellt eszközzel.
