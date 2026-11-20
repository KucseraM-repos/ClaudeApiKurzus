# 11 – Generating test datasets

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/generating-test-datasets
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **Teljes kód:** [`code/11-generating-test-datasets.cs`](code/11-generating-test-datasets.cs)
- **Az adathalmaz mentése:** [`code/11-dataset.json`](code/11-dataset.json)
- **Állapot:** ✅ 2026-11-18, C#-feladatokkal és strukturált kimenettel

## Miről szól

A fejezet egy olyan promptot értékel ki, amely AWS-feladatokhoz készít kódot, és csak a kért formátumot adja vissza, magyarázat nélkül. A Python-leckében ez Python, JSON vagy reguláris kifejezés.

Az adathalmaz JSON-objektumok tömbje, és minden elemnek egy `task` mezője van. Készülhet kézzel is, a lecke azonban Claude-dal generáltatja, gyors modellel (Haiku). A `generate_dataset` három feladatot kér, az eredményt pedig `dataset.json` fájlba menti.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Prefill (` ```json `) + `stop_sequences` | `OutputConfig` + JSON séma | A Haiku 5.5 a prefillt elutasítja |
| `json.loads(text)` | `JsonSerializer.Deserialize<EvalDataset>(json)` | Típusos eredmény |
| Python-feladatok | C#-feladatok | A saját stackemre kell, és a 14. leckében C#-ban ellenőrizhető a szintaxis |
| Angol leírások | Magyar leírások | Magyar promptokkal dolgozom |
| `json.dump(dataset, f, indent=2)` | `File.WriteAllText` + `JsonSerializer.Serialize` (`WriteIndented`) | |
| Minden futás új adathalmazt ír | Ha van `dataset.json`, nem generál újat | A promptverziók csak azonos adathalmazon hasonlíthatók össze |

## A kód lényege

```csharp
string json = await Chat(client, messages, outputConfig: CreateDatasetOutputConfig());
EvalDataset dataset = JsonSerializer.Deserialize<EvalDataset>(json)
    ?? throw new InvalidOperationException("A válasz nem deszerializálható EvalDataset-té.");

record EvalDataset([property: JsonPropertyName("tasks")] EvalCase[] Tasks);
record EvalCase([property: JsonPropertyName("task")] string TaskDescription);
```

- A séma gyökere objektum, a tömb a `tasks` mezőben van. A fájlba már csak maga a tömb kerül.
- A darabszámot a prompt kéri („Pontosan 3 elemet készíts”), a séma nem garantálja.
- A `dataset.json` a projekt mappájába kerül: `AppContext.BaseDirectory` + három szint felfelé.
- A `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` miatt az ékezetek olvashatók maradnak a fájlban.
- A `Chat` hibát dob, ha strukturált kimenetnél a leállás oka nem `end_turn`.

## Az eredmény

Három feladat készült, típusonként egy:

1. **C#:** S3-objektumkulcsok szűrése `logs/` előtagra és `.gz` kiterjesztésre, `IAmazonS3` paraméterrel.
2. **JSON:** IAM-szabályzat, amely csak az `s3:GetObject` és `s3:PutObject` műveletet engedi a megadott erőforráson.
3. **Regex:** AWS Lambda függvény ARN-jének ellenőrzése.

A tokenszámokat nem rögzítettem: a bemásolt kimenet már a második futásé volt, amely csak beolvasta a fájlt, és nem hívott API-t.

## Az eredmény értelmezése

- **A feladatok jól pontozhatók**, mert konkrét, ellenőrizhető feltételeik vannak: „más műveletet ne engedjen”, „12 jegyű számlaazonosító”, „legfeljebb 64 karakter”.
- **Az 1. feladatban rejtett csapda van.** Az S3 listázása lapozott, egy válasz legfeljebb 1000 kulcsot ad. A feladat ezt nem mondja ki, de egy jó megoldásnak kezelnie kell. Ezt egy szintaxis-ellenőrzés nem veszi észre, csak a tartalmi pontozás.
- **Mindhárom típushoz más ellenőrzés illik.** A C# szintaxisa fordítóval, a JSON parserrel, a regex pedig mintaadatokkal is tesztelhető.
- **Az adathalmaz még kicsi és „szép”.** Három egyértelmű feladat van benne, nincs köztük hiányos, kétértelmű vagy szélső eset. A módszer kipróbálásához elég, de a mérés megbízhatóságához nem.

## Amit magammal viszek

- **Tesztadatot olcsó modellel generálok**, de a kimenetet átnézem. A generált adathalmaz a modell elképzelését tükrözi, és nem pótolja a valódi felhasználói kéréseket.
- **Ha sok eltérő eset kell, egy hívásban kérem őket**, és megadom a kívánt lefedettséget (6. lecke tanulsága). Nagyobb készletnél típusonként vagy témánként külön hívás is jó, így a kategóriák aránya is kézben marad.
- **Az adathalmaz verziózandó tesztadat.** A helye a repóban van, a tesztek mellett, és csak tudatosan szabad cserélni.
- **Az éles hibákból teszteset lesz.** Ugyanaz a szokás, mint a regressziós tesztnél: ami egyszer elromlott, bekerül a készletbe.

## Következő lecke

[12 – Running the eval](https://academy.claude.com/courses/building-with-the-claude-api/running-the-eval): a prompt lefuttatása az adathalmaz minden elemén.
