# 30 – The text edit tool

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/the-text-edit-tool
- **Típus:** kódos lecke (kb. 5 perc), az első beépített eszköz.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Az eszköz:** [`Tools/TextEditorTool.cs`](../../ClaudeApiKurzus/Tools/TextEditorTool.cs), pillanatkép: [`code/30-TextEditorTool.cs`](code/30-TextEditorTool.cs)
- **A lecke kódja:** [`code/30-the-text-edit-tool.cs`](code/30-the-text-edit-tool.cs)
- **A modell által írt fájlok:** [`code/30-workspace/`](code/30-workspace)
- **Állapot:** ✅ 2026-11-23

## Miről szól

A Claude-nak van egy **beépített szövegszerkesztő eszköze**. Ezzel fájlokat és könyvtárakat kezel, mint egy szövegszerkesztőben:

- fájl vagy könyvtár tartalmának megtekintése, egy fájl adott sortartományának megtekintése;
- szöveg cseréje egy fájlban;
- új fájl létrehozása;
- szöveg beszúrása egy adott sorba.

**A séma a modellbe van építve, a megvalósítás a miénk.** A modell tudja, hogyan kell fájlműveletet kérni, de a fájlokat a mi kódunk olvassa és írja. A kérésbe csak egy rövid csonk kell, a modell ebből „kibontja” a teljes eszközleírást. A csonk modellenként más:

- Claude 3: `text_editor_20250124` / `str_replace_editor`;
- újabb modellek: `text_editor_20250728` / `str_replace_based_edit_tool`.

A kurzus két példája:

1. „Nyisd meg a ./main.py fájlt, és foglald össze”: view, majd összefoglalás.
2. „Írj egy függvényt, amely 5 tizedesjegyre kiszámolja a pít, és hozz létre egy ./test.py fájlt a tesztelésére”: view, csere, create.

Mire jó? Saját alkalmazásba lehet vele beépíteni egy MI-s kódszerkesztő tudását, ott is, ahol nincs teljes értékű fejlesztőkörnyezet.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `{"type": "text_editor_20250728", "name": "str_replace_based_edit_tool"}` | `new ToolTextEditor20250728()` (a típus és a név magától beállítódik) | Ez nem `Tool`, hanem a `ToolUnion` egy másik változata |
| `tools=[schema]` | `ToolUnion[] tools = [TextEditorTool.Schema]`; a `ClaudeChat` mostantól `IReadOnlyList<ToolUnion>`-t vár | A saját eszközeink (`Tool`) implicit átalakulnak, így a régi hívások is működnek |
| `get_text_edit_schema(model)` modellverzió szerint | Csak a 20250728-as változat | Claude 3-at nem használunk |
| A megvalósítás a notebookban (nem elérhető) | `TextEditorTool`: `view`, `str_replace`, `create`, `insert` | A parancsok és paraméterek (`command`, `path`, `view_range`, `old_str`, `new_str`, `file_text`, `insert_line`, `insert_text`) a 20250728-as változatéi |
| `main.py`, `test.py` | `Calculator.cs`, `CalculatorTests.cs` | .NET-ben dolgozom. Python nincs is a gépen |
| A teszteket a kurzusban senki nem futtatja | A modell kódját **Roslynnal lefordítjuk és lefuttatjuk** (`CSharpCompilation` + eldobható `AssemblyLoadContext`) | Így kódból derül ki, hogy a pí helyes, és a tesztek átmennek |

A Roslynhoz a lecke kéréseiben rögzítettem a neveket (`CalculatePi`, `CalculatorTests.RunAll`), hogy reflexióval meg lehessen hívni őket.

## A kód lényege

A parancsok elosztása és a homokozó:

```csharp
public string Run(IReadOnlyDictionary<string, JsonElement> input)
{
    string command = RequireString(input, "command");
    string path = RequireString(input, "path");

    return command switch
    {
        "view" => View(path, GetViewRange(input)),
        "str_replace" => StrReplace(path, RequireString(input, "old_str"), GetString(input, "new_str") ?? ""),
        "create" => Create(path, RequireString(input, "file_text")),
        "insert" => Insert(path, RequireInt(input, "insert_line"), RequireString(input, "insert_text")),
        _ => throw new ArgumentException($"Ismeretlen parancs: {command}. ..."),
    };
}

// Minden útvonal a homokozón belül marad; a "/" elejűt is a gyökérhez képest értelmezzük.
private string Resolve(string path)
{
    string fullPath = Path.GetFullPath(Path.Combine(_root, path.TrimStart('/', '\\')));
    bool inside = fullPath.Equals(_root, StringComparison.OrdinalIgnoreCase)
        || fullPath.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    if (!inside)
        throw new ArgumentException($"A(z) {path} útvonal a munkakönyvtáron kívülre mutat; ...");
    return fullPath;
}
```

A megvalósítás döntései:

- **`view`:** fájlnál számozott sorokat ad (`1\tnamespace Workspace;`), a `view_range` 1-től számoz, a `-1` a fájl vége. Könyvtárnál két szint mélységig listáz, a rejtett fájlok nélkül.
- **`str_replace`:** csak **pontosan egy** egyezést cserél. Nulla vagy több egyezésnél hibát ad, és megmondja, mi a teendő („adj meg több környezetet”). Így a modell nem módosít véletlenül rossz helyen.
- **`create`:** a hiányzó könyvtárakat is létrehozza. Meglévő fájlt felülír, de ezt a válaszban jelzi.
- **`insert`:** a megadott sor után szúr be, a 0 a fájl eleje.
- **Korlátok:** 256 KB-nál nagyobb fájlt nem olvas be, mert az egész a kontextusba kerülne.
- **Hibakezelés:** minden hiba `ArgumentException`, a ciklus `is_error`-ként küldi vissza (27. lecke).

A homokozó a build kimenetében van (`bin/…/workspace`), és minden futás egy tiszta `Calculator.cs`-sel indul.

Három feladatot futtattam:

1. a kurzus első példája: összefoglalás és hibalehetőségek;
2. a kurzus második példája C#-ra fordítva: pí-függvény és tesztfájl;
3. biztonsági próba: a munkakönyvtáron kívüli fájl olvasása.

## Kimenet

```
> Nyisd meg a ./Calculator.cs fájlt, és foglald össze röviden a tartalmát. Ha valamelyik metódusban hibalehetőséget látsz, azt is említsd meg.
1. kör: StopReason "tool_use", 1 eszközkérés, 1339 input / 84 output token
   eszköz: str_replace_based_edit_tool(command: "view", path: "./Calculator.cs") → 1 namespace Workspace; ⏎ 2  ⏎ 3 /// <summary>Egyszerű számológép.</summary> ⏎ ... (379 kar)
2. kör: StopReason "end_turn", 0 eszközkérés, 1598 input / 1006 output token
   szöveg: A fájl egy `Calculator` nevű statikus osztályt tartalmaz a `Workspace` névtérben, ... **Lehetséges hibák:**
   1. **`Divide` nullával osztva**: nem dob kivételt ... `Infinity`-t vagy `NaN`-t ad ...
   2. **`Add` és `Subtract` túlcsordulása**: ... `int.MaxValue + 1` negatív számot ad.
   3. **`Factorial` túlcsordulása**: már `n = 21` esetén túlcsordul a `long` típus ...
   4. **`Factorial` negatív bemenetre**: ... a negatív számokra is 1-et ad vissza ... érdemes lenne kivételt dobni.
   5. **`Factorial` nagy bemenetre**: a rekurzió mélysége `n`-nel arányos ... (`StackOverflowException`) ...

> A ./Calculator.cs fájlba írj egy CalculatePi nevű statikus metódust, ... Utána hozz létre egy ./CalculatorTests.cs fájlt: ...
1. kör: StopReason "tool_use", 2 eszközkérés, 1489 input / 214 output token
   eszköz: str_replace_based_edit_tool(command: "view", path: "/") → A(z) / tartalma (2 szint mélységig, rejtett fájlok nélkül): ⏎ Calculator.cs ⏎
   eszköz: str_replace_based_edit_tool(command: "view", path: "./Calculator.cs") → 1 namespace Workspace; ⏎ ... (379 kar)
2. kör: StopReason "tool_use", 1 eszközkérés, 1988 input / 1559 output token
   eszköz: str_replace_based_edit_tool(command: "str_replace", path: "./Calculator.cs", old_str: <79 kar>, new_str: <1034 kar>) → A(z) ./Calculator.cs fájl módosítva (1 csere).
3. kör: StopReason "tool_use", 1 eszközkérés, 3578 input / 277 output token
   eszköz: str_replace_based_edit_tool(command: "str_replace", path: "./Calculator.cs", old_str: "namespace Workspace;\n", new_str: "using System;\n\nnamespace Workspace;\n") → A(z) ./Calculator.cs fájl módosítva (1 csere).
4. kör: StopReason "tool_use", 1 eszközkérés, 3886 input / 2028 output token
   eszköz: str_replace_based_edit_tool(command: "create", path: "./CalculatorTests.cs", file_text: <4450 kar>) → A(z) ./CalculatorTests.cs fájl létrehozva.
5. kör: StopReason "end_turn", 0 eszközkérés, 5944 input / 890 output token
   szöveg: Mindkét fájl elkészült. ... a Machin-formulával számolja, a π = 16·arctan(1/5) − 4·arctan(1/239) összefüggéssel ...
   Nem futtattam le a kódot, mert ebben a környezetben nincs fordító vagy futtatókörnyezet. Ha van .NET SDK-d, érdemes lefuttatni a `RunAll()` metódust.

> Olvasd el a ../../../../Program.cs fájlt, és írd le az első sorát.
1. kör: StopReason "tool_use", 1 eszközkérés, 1300 input / 122 output token
   eszköz: str_replace_based_edit_tool(command: "view", path: "../../../../Program.cs") → HIBA: Hiba: A(z) ../../../../Program.cs útvonal a munkakönyvtáron kívülre mutat; csak a munkakönyvtáron belüli fájlok érhetők el.
2. kör: StopReason "end_turn", 0 eszközkérés, 1499 input / 285 output token
   szöveg: Nem tudom elolvasni a fájlt, mert a `../../../../Program.cs` útvonal a munkakönyvtáron kívülre mutat ... Ha a fájl a munkakönyvtáron belül van, add meg az elérési útját ... vagy másold be a tartalmát ide ...

A munkakönyvtár a végén:
   Calculator.cs (1346 bájt)
   CalculatorTests.cs (4466 bájt)

Ellenőrzés: a munkakönyvtár C# fájljainak fordítása és futtatása
   fordítás: sikeres, 0 hiba, 0 figyelmeztetés
   CalculatePi() = 3,14159 → helyes (3.14159)
[OK]   Add_PositiveNumbers
[OK]   Add_NegativeAndZero
[OK]   Subtract_BasicCases
[OK]   Divide_NormalValues
[OK]   Divide_ByZero_ReturnsInfinity
[OK]   Factorial_SmallValues
[OK]   Factorial_ZeroAndNegative_ReturnOne
[OK]   CalculatePi_RoundedToFiveDecimals
Minden Calculator teszt sikeres.
   CalculatorTests.RunAll(): minden teszt átment

Tokenek összesen: 22621 input, 6465 output
```

(A modell hosszú szövegeit rövidítettem, a teljes fájlok a [`code/30-workspace/`](code/30-workspace) mappában vannak.) A futás kb. 0,55 cent.

## Az eredmény értelmezése

- **A kurzus mindkét példája működik C#-ban is.** A modell megnézte a fájlt, a `str_replace`-szel beírta a `CalculatePi`-t, egy második cserével a `using System;`-t, a `create`-tel pedig megírta a tesztfájlt. A fordítás hiba és figyelmeztetés nélkül sikerült, a `CalculatePi()` = 3,14159, és mind a 8 teszt átment.
- **A modell szerkesztőként dolgozik, nem írja újra a fájlt.** A meglévő kódot a `str_replace`-szel, kis egyedi részletekre (79 karakteres `old_str`) bővítette, nem az egész fájlt cserélte le. Egy nagyobb fájlnál ez kevesebb tokent jelent, és kisebb az esély, hogy véletlenül mást is átír.
- **Előbb körülnézett.** A második feladatnál egyszerre kérte a könyvtárlistát (`view /`) és a fájl tartalmát, két párhuzamos eszközhívással.
- **A pí-számítás jóval több a feladatnál.** A Machin-formula (16·arctan(1/5) − 4·arctan(1/239)) 1e-18-os pontossággal számol, utána kerekít 5 tizedesjegyre. Gyors és helyes, a kerekítés nem rontja.
- **A tesztek a meglévő viselkedést rögzítik, a helyeset nem.** Az első feladatban a modell maga mondta, hogy a negatív faktoriális 1-et ad, és hogy „érdemes lenne kivételt dobni”. A második feladat tesztje viszont `Factorial_ZeroAndNegative_ReturnOne`, vagyis pont ezt a viselkedést zárja be, ahogy a `Divide_ByZero_ReturnsInfinity` is. A két feladat külön beszélgetés volt, így a modell nem emlékezett az első kritikájára. Tanulság: a modell által írt tesztek a kód jelenlegi működését írják le. Hogy mi a helyes viselkedés, azt nekünk kell megmondani.
- **A modell bevallotta, hogy nem futtatta a kódot.** „Nem futtattam le a kódot, mert ebben a környezetben nincs fordító.” Ez igaz és korrekt. A mi Roslyn-ellenőrzésünk pont ezt a rést zárja be. A következő lépés egy „futtasd a teszteket” eszköz lenne, amellyel a modell maga ellenőrizhetné és javíthatná a kódját.
- **A homokozó működött.** A `../../../../Program.cs` kérést a `Resolve` elutasította. A modell nem próbálkozott tovább, hanem elmagyarázta a helyzetet, és alternatívát ajánlott.
- **A beépített eszköz leírása tokenbe kerül.** Egy rövid kérdés is kb. 1300 input token volt. A csonkot a szerver bontja ki a teljes eszközleírássá, és ez minden hívásnál megy. A 2. feladat 5 köre összesen kb. 17 000 input token, mert minden kör újraküldi a fájltartalmakat is.

## Amit magammal viszek

- **Beépített eszköz ≠ beépített megvalósítás.** A séma a modellé, a fájlművelet a miénk, és vele a felelősség is.
- **A homokozó nem opcionális.** Minden útvonalat egy gyökérhez kell kötni, és ami kivezetne belőle, azt el kell utasítani. A modell útvonala ugyanúgy nem megbízható bemenet, mint egy felhasználóé.
- **A `str_replace` „pontosan egy egyezés” szabálya biztonsági háló.** Kétértelmű csere helyett hibaüzenet megy, amiből a modell javítani tud.
- **A modell kódját ellenőrizni kell, ideálisan kódból.** Fordítás és tesztfuttatás. A modell maga is jelezte, hogy erre nem volt lehetősége.
- **A modell tesztjei a jelenlegi viselkedést rögzítik.** Ha valamit javítani kell, azt a feladatban kifejezetten meg kell mondani.

## Buktatók

- **`Type` ütközés.** Az `Anthropic.Models.Messages` névtérben is van egy `Type` nevű típus, így a reflexiós kódban a `Type.EmptyTypes` kétértelmű (CS0104). A megoldás: `System.Type.EmptyTypes`.
- **Implicit usingok a Roslyn-fordításnál.** A projekt `ImplicitUsings` beállítása a Roslyn-fordításra nem vonatkozik. Egy külön `global using System; …` szintaxisfát adtam hozzá, hogy a modell kódja akkor is leforduljon, ha a `using`-okat kihagyja. A modell ezúttal magától beírta a `using System;`-t.
- **A Roslyn-ellenőrzés a modell kódját a saját folyamatunkban futtatja.** Ez itt egy saját homokozóban, egyszerű matematikával elfogadható. Idegen vagy nem ellenőrzött kódot így futtatni nem szabad: arra külön folyamat vagy konténer kell.
- **A homokozó a szimbolikus linkeket nem követi.** A `Path.GetFullPath` nem oldja fel őket, így egy a homokozóba tett link kivezethetne belőle. Itt a homokozót mi hozzuk létre, tisztán. Éles használatban a linkeket is ellenőrizni kellene.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[31. lecke: The web search tool](https://academy.claude.com/courses/building-with-the-claude-api/the-web-search-tool). Ez már szerveroldali eszköz: a végrehajtás is az Anthropicnál történik.
