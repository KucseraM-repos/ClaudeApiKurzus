# 14 – Code based grading

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/code-based-grading
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0, `Microsoft.CodeAnalysis.CSharp` 5.12.0)
- **Teljes kód:** [`code/14-code-based-grading.cs`](code/14-code-based-grading.cs)
- **Adathalmaz `format` mezővel:** [`code/14-dataset.json`](code/14-dataset.json)
- **A futás eredménye:** [`code/14-eval-results.json`](code/14-eval-results.json)
- **Állapot:** ✅ 2026-11-18, két promptverzió összehasonlításával

## Miről szól

A formátumot és a szintaxist kóddal ellenőrizzük, a feladat teljesítését továbbra is modell pontozza. A végső pontszám a kettő átlaga. A lecke szerint a pontszám önmagában nem sokat mond, a szerepe az, hogy látsszon, javít-e a prompt változtatása.

Minden teszteset kap egy `format` mezőt, ez dönti el, melyik ellenőrzés fut.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `json.loads` | `JsonDocument.Parse`, a gyökér objektum kell legyen | A feladat JSON-objektumot kér |
| `re.compile` | `new Regex(...)`, és a válasz csak egysoros lehet | Szinte bármilyen mondat érvényes regex |
| `ast.parse` (Python) | Roslyn: `CSharpSyntaxTree.ParseText`, script módban | C#-feladataim vannak, és önálló metódust kell elfogadni |
| `format` nélküli eset regexként fut | Ismeretlen formátumnál kivétel | Így az adathiba nem marad rejtve |
| Prefill + stop sequence | `OutputConfig` `solution` mezővel | A Haiku 5.5 a prefillt elutasítja |
| Egy prompt, kiinduló mérés | Két promptverzió ugyanazon az adathalmazon | Az eval célja az összehasonlítás |
| Új adathalmaz generálása `format` mezővel | A meglévő `dataset.json` kézzel kapott `format` mezőt | A feladatok így azonosak maradnak |

## A kód lényege

```csharp
static int ValidateCSharp(string text)
{
    // Script módban osztály nélküli, önálló metódus is érvényes.
    CSharpParseOptions options = CSharpParseOptions.Default.WithKind(SourceCodeKind.Script);
    SyntaxTree tree = CSharpSyntaxTree.ParseText(text, options);

    bool hasError = tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);
    bool hasMethod = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Any();

    return !hasError && hasMethod ? 10 : 0;
}
```

A pontszám: `(syntaxScore + grade.Score) / 2.0`. A két promptverzió `PromptVersion` rekordban van, a futás a végén összehasonlítást ír ki.

## Kimenet (rövidítve)

```
=== v1-szabad-szoveg ===
csharp: szintaxis 0, modell 8, összesen 4,0
json:   szintaxis 0, modell 9, összesen 4,5
regex:  szintaxis 0, modell 9, összesen 4,5

=== v2-csak-megoldas ===
csharp: szintaxis 10, modell 9,  összesen 9,5
json:   szintaxis 10, modell 10, összesen 10,0
regex:  szintaxis 10, modell 8,  összesen 9,0

v1-szabad-szoveg: összesen 4,3, szintaxis 0,0, modell 8,7
v2-csak-megoldas: összesen 9,5, szintaxis 10,0, modell 9,0

Kész: 64,2 másodperc.
```

Összesen 9779 input és 10868 output token, Haiku 5.5 áron kb. 0,64 cent.

| | v1 | v2 |
|---|---|---|
| A megoldó hívások output tokenje | 4135 | 717 |
| A megoldó hívások költsége | kb. 0,21 cent | kb. 0,05 cent |
| A teljes verzió költsége (pontozóval) | kb. 0,42 cent | kb. 0,23 cent |

## Az eredmény értelmezése

- **A 4,3 → 9,5 ugrás a formátumról szól.** A v1 szintaxispontja azért 0, mert a válasz magyarázatot és kódblokkot is tartalmaz. Ez a mérés felépítéséből következett, nem a kód minősége változott ennyit.
- **A modell pontszáma alig mozdult (8,7 → 9,0).** Három tesztesetnél ez a különbség belefér az ingadozásba, tartalmi javulást nem bizonyít.
- **A v2 jóval olcsóbb.** A strukturált kimenet sémája növeli az inputot, de a megoldó output tokenjei 83%-kal csökkentek. A magyarázat elhagyása itt pénzben is látszik.
- **A .NET megnevezése hatott.** A v2 regexe `\z` horgonyt használ, így a korábbi záró sortörés-probléma megszűnt. A mintatesztben ezt `False` eredmény igazolta.
- **A regexben maradt két gyenge pont, és egyik pontozó sem szűrte ki.** 11 mintából 9-re a vártat adta. A `\d` .NET-ben Unicode-számjegyet is elfogad, ezért arab számjegyes számlaazonosító is átmegy. A `-\d` csak egyjegyű régiószámot enged. Az első hibát a modell említette, de Python példával, a másodikat nem vette észre.
- **A szigorúbb prompt mellékhatása a tömörített kód.** A v2 C# metódusa egyetlen sor, behúzás nélkül. Szintaktikailag hibátlan, 10 pontot kapott, a modell pedig csak hiányosságként említette, és így is 9 pontot adott. Az olvashatóságot egyik szempont sem méri.
- **A pontozó következetlen.** Ugyanazt a `Task<List<string>>` típust a v1-nél hiányosságnak, a v2-nél a szignatúra betartásának vette.
- **A pontozó büntethette a kért rövidséget.** A v2 regexénél hiányosságként írta, hogy nincs magyarázat, pedig a prompt pont ezt kérte, a pontozónak pedig a formátumot nem kellett volna néznie.
- **A szintaxis nem bizonyít működést.** A Roslyn itt nem tudja, létezik-e egy AWS-típus vagy -tulajdonság, a regex fordíthatósága pedig nem jelenti, hogy helyes mintákra illeszkedik.

## Amit magammal viszek

- **A determinisztikus szempont kódba való.** Olcsó, gyors, és ugyanarra a bemenetre mindig ugyanazt adja.
- **A validátornak azt kell mérnie, amit a nevében ígér.** A puszta `new Regex` formátum-ellenőrzésnek kevés.
- **A Roslyn jó eszköz LLM-kimenet ellenőrzésére .NET-ben.** Szintaxishoz elég a `CSharpSyntaxTree`. Ha típushelyesség is kell, `CSharpCompilation` és a szükséges referenciák kellenek.
- **Regexhez és kódhoz funkcionális teszt kell.** A jó és rossz mintákat az adathalmazban érdemes tárolni, tesztesetenként.
- **A pontszámot részenként is megnézem.** Az összesített átlag elfedte volna, hogy a javulás teljes egészében a szintaxisból jött.
- **Minden új szigorítás új mellékhatást hozhat.** Itt a magyarázat eltűnésével a kód formázása is eltűnt, ezért az olvashatóság is szempont lehet.
- **A pontozó promptját a kimenet formájához kell igazítani.** Meg kell mondani neki, hogy a magyarázat hiánya szándékos.

## Buktatók

- **Smart App Control:** az új build első változatát letiltotta (0x800711C7). A C#-ellenőrző valódi javítása után a következő build elindult.
- **Önálló metódus a Roslynnál:** normál módban a `public` módosító hibát adhat, ezért script módban elemzek.

## Következő lépés

[Quiz on prompt evaluation](https://academy.claude.com/courses/building-with-the-claude-api/quiz-on-prompt-evaluation), utána a 15. lecke: Prompt engineering.
