# 10 – A typical eval workflow

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/a-typical-eval-workflow
- **Típus:** elméleti, API-hívás nélkül (kb. 10 perc)
- **Állapot:** ✅ 2026-11-18

## Miről szól

Egy öt lépéses ciklus, amellyel a promptot mérés alapján lehet javítani. Sokféle eval-munkafolyamat és eszköz létezik, a lecke azt javasolja, hogy kicsiben kezdjünk.

| # | Lépés | A lecke példája |
|---|---|---|
| 1 | Prompt megírása | `Please answer the user's question:` + a kérdés |
| 2 | Eval-adathalmaz összeállítása | „What's 2+2?”, „How do I make oatmeal?”, „How far away is the Moon?” |
| 3 | Futtatás Claude-dal | Minden kérdés bekerül a sablonba, és elmegy a modellnek |
| 4 | Pontozás | A pontozó látja a kérdést és a választ, és 1–10 pontot ad: 10, 4, 9 |
| 5 | Prompt módosítása, majd újra | A v2 egy sort kap: „Answer the question with ample detail” |

Az eredmény: a v1 átlaga 7,66, a v2-é 8,7. A jobb pontszámú verzió marad, és a ciklus folytatódik. Valódi adathalmaz tíz elemtől több ezerig terjedhet, kézzel vagy Claude-dal is készíthető.

## Python → C#

| Python-lecke | C# |
|---|---|
| f-string sablon: `f"...{question}"` | Interpolált string: `$"...{question}"` |
| Az adathalmaz listája | `List<EvalCase>` vagy `EvalCase[]` |
| Átlagszámítás | `results.Average(r => r.Score)` |

Vázlat a következő leckékhez (még nincs lefordítva, a végleges forma a 11–13. leckében alakul ki):

```csharp
record EvalCase(string Question);
record EvalResult(EvalCase Case, string Output, int Score);

double average = results.Average(r => r.Score);
```

## Amit magammal viszek

- **Az adathalmaz verziók között nem változhat.** Két prompt pontszáma csak ugyanazon a készleten hasonlítható össze, ugyanúgy, mint két kódverzió ugyanazon a teszteken.
- **Kis mintán a javulás lehet zaj.** A v1 és a v2 közötti különbség három kérdésnél összesen kb. 3 pont. Ennyit egyetlen válasz is elmozdíthat, és a modell kimenete futásonként változik. Döntés előtt több eset és ismételt futtatás kell.
- **Az átlag elfedi a hibát.** Egy 10-es és egy 4-es válasz átlaga ugyanannyi, mint két 7-esé. A leggyengébb eseteket külön is át kell nézni, mert ezekből derül ki, mit kell javítani.
- **A pontozót is ellenőrizni kell.** Az „ample detail” azért is emelhet pontot, mert a pontozó a hosszabb választ jobbnak látja. Ha a feladat rövid választ kér, ez rossz irányba viszi a promptot. A pontozási szempontokat le kell írni.
- **Az evalnak ára van.** Modellalapú pontozásnál egy eset két hívás, tehát 100 eset és 3 promptverzió 600 hívás. A pontozáshoz érdemes olcsó modellt használni, ha a pontozás minősége ezt elbírja.

## Megjegyzés

A lecke 7,66-ot ír, a (10 + 4 + 9) ÷ 3 kerekítve pontosan 7,67.

## Következő lecke

[11 – Generating test datasets](https://academy.claude.com/courses/building-with-the-claude-api/generating-test-datasets): tesztadatok generálása Claude-dal. Itt újra lesz kód, és jól jön a 8. leckében tanult strukturált kimenet.
