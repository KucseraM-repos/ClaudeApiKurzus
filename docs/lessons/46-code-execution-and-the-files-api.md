# 46 – Code execution and the Files API

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/code-execution-and-the-files-api
- **Típus:** kódos lecke (kb. 10 perc), a 6. fejezet (Features of Claude) utolsó leckéje. A notebook a kurzus oldalán nem érhető el, a kódrészletek a lecke szövegében vannak.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg (bővítve):** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (a `ToParams` a kódfuttatási blokkokat is visszaadja), pillanatkép: [`code/46-ClaudeChat.cs`](code/46-ClaudeChat.cs)
- **A lecke kódja:** [`code/46-code-execution-and-the-files-api.cs`](code/46-code-execution-and-the-files-api.cs)
- **Adat:** [`streaming.csv`](../../ClaudeApiKurzus/streaming.csv), 500 előfizető adatai, a lecke `streaming.zip` letöltéséből
- **Claude kimenetei:** [`code/46-churn_drivers_dashboard.png`](code/46-churn_drivers_dashboard.png) (az ábra), [`code/46-effects.csv`](code/46-effects.csv) (a modell együtthatói)
- **Állapot:** ✅ 2026-11-25

## Miről szól

A Files API és a kódfuttatás külön is használható, de együtt különösen erősek: összetett, számításigényes feladatokat lehet Claude-ra bízni.

**Files API.** A képet vagy PDF-et nem kell minden üzenetben base64-ként elküldeni:

1. a fájlt egy külön hívással feltöltjük;
2. visszakapunk egy metaadat-objektumot egyedi fájlazonosítóval;
3. az üzenetekben a nyers adat helyett erre az azonosítóra hivatkozunk.

Ez akkor hasznos, ha ugyanarra a fájlra többször hivatkozunk, vagy ha a fájl nagy.

**Kódfuttatás (code execution).** Szerveroldali eszköz, nekünk nem kell implementálni: elég egy előre definiált sémát a kérésbe tenni, és Claude Python kódot futtathat egy elszigetelt Docker-konténerben. Jellemzői:

- elszigetelt Docker-konténerben fut;
- nincs hálózati hozzáférése, külső API-t nem hívhat;
- egy beszélgetésen belül többször is futtathat kódot;
- az eredményeket Claude értelmezi, és beépíti a végső válaszba.

**A kettő együtt.** Mivel a konténernek nincs hálózata, a Files API a fő út az adatok be- és kivitelére. A tipikus folyamat:

1. az adatfájl (pl. CSV) feltöltése a Files API-val;
2. a fájlazonosító egy `container_upload` blokkban az üzenetben;
3. az elemzési kérés;
4. Claude kódot ír és futtat a fájlon;
5. a keletkező fájlok (pl. ábrák) letölthetők.

**A példa:** egy streamingszolgáltatás felhasználói adatai (előfizetési szint, nézési szokások, lemondta-e). A prompt: „Run a detailed analysis to determine major drivers of churn. Your final output should include at least one detailed plot summarizing your findings.” Az eszköz: `{"type": "code_execution_20250825", "name": "code_execution"}`.

**A válasz blokkjai:** szöveg (Claude elemzése), `server_tool_use` (a futtatott kód) és a kódfuttatás eredménye. Claude egy válaszon belül többször is futtathat kódot. A létrehozott fájlok azonosítói a `bash_code_execution_output` blokkokban vannak, ezekkel a Files API-ból letölthetők.

**Adatelemzésen túl:** képfeldolgozás, dokumentumok feldolgozása és átalakítása, matematikai számítások és modellezés, egyedi formázású riportok.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| `upload('streaming.csv')` (segédfüggvény) | `client.Files.Upload(new FileUploadParams { File = new BinaryContent { Stream, FileName, ContentType } })` | A Files API a 13.9.0-s SDK-ban már nem béta (`client.Files`, nem `client.Beta.Files`) |
| `{"type": "container_upload", "file_id": …}` | `new ContainerUploadBlockParam { FileID = csv.ID }` | |
| `{"type": "code_execution_20250825", "name": "code_execution"}` | `new ToolUnion(new CodeExecutionTool20250825())` | A lecke verzióját használtam; vannak újabbak is (`20260120`, `20260521`) |
| `chat(messages, tools=…)` | Saját ciklus a `Program.cs`-ben, `pause_turn` esetén ugyanazzal a `Container` azonosítóval folytatva | Hogy a folytatás ugyanabban a konténerben fusson, a korábbi fájlokkal |
| A válasz kiírása | `TryPickServerToolUse` (a kód), `TryPickBashCodeExecutionToolResult` (stdout, stderr, kilépési kód, fájlazonosítók) | |
| `download_file(file_id)` | `client.Files.RetrieveMetadata(id)` (fájlnév) + `client.Files.Download(id)` → `ReadAsStream()` | |
| – | `ClaudeChat.ToParams`: a kódfuttatási eredményblokkok nyers JSON-ból visszaépítve | Különben az előzmény visszaküldése `NotSupportedException`-t dobna |
| – | Saját ellenőrzés C#-ban, a PDF `file_id`-s hivatkozása, a fájlok törlése a végén | Amit a lecke nem mutat meg |

## A kód lényege

```csharp
FileMetadata csv = await client.Files.Upload(new FileUploadParams
{
    File = new BinaryContent { Stream = stream, FileName = "streaming.csv", ContentType = new MediaTypeHeaderValue("text/csv") },
});

ClaudeChat.AddUserMessage(messages,
[
    new TextBlockParam { Text = "Run a detailed analysis to determine major drivers of churn. ..." },
    new ContainerUploadBlockParam { FileID = csv.ID },
]);
List<ToolUnion> tools = [new ToolUnion(new CodeExecutionTool20250825())];

// A válaszban: kód, eredmény, létrehozott fájlok
if (block.TryPickBashCodeExecutionToolResult(out BashCodeExecutionToolResultBlock? bash)
    && bash.Content.TryPickBashCodeExecutionResultBlock(out BashCodeExecutionResultBlock? result))
    generatedFileIds.AddRange(result.Content.Select(output => output.FileID));

// Letöltés
await using Stream source = await (await client.Files.Download(fileId)).ReadAsStream();
```

**Fájlhivatkozás üzenetben (E rész):** `new DocumentBlockParam { Source = new FileDocumentSource { FileID = pdf.ID } }`, base64 helyett.

**Takarítás (F rész):** a program a végén törli az általa feltöltött és Claude által létrehozott fájlokat (`client.Files.Delete`). A Files API-ban a fájlok maguktól nem tűnnek el.

## Kimenet (rövidítve)

```text
A. Files API: feltöltés
   file_01Fqa7G1JJxW4WgpgF6WKSYf  streaming.csv  text/csv  25733 bájt  letölthető: False

B. Churn-elemzés kódfuttatással (a lecke promptja)
   --- 1. kérés: "end_turn", konténer container_01Ete6Dpzazgec7sBjUS4rv3, lejár 13:55:37
   [szöveg] I'll start by inspecting the uploaded file.
   ["bash_code_execution"] cd $INPUT_DIR && ls -la && head -5 streaming.csv && wc -l streaming.csv && python3 -c " import pandas as pd ..."
      → kilépési kód 0
   [szöveg] The data is clean: 500 users, no missing values, and a 38.6% churn rate. Next I'll look at churn by each segment ...
   ["bash_code_execution"] ... pd.crosstab(df.SubscriptionTier, df.MonthlyCost) ...
   [szöveg] Engagement metrics are strongly intercorrelated (r ≈ 0.75–0.85) ... I'll fit a standardized logistic regression, check cross-validated performance, and run permutation importance.
   ["bash_code_execution"] ... print(sklearn.__version__, statsmodels.__version__) → 1.7.1 0.14.5, matplotlib 3.10.5
   ["bash_code_execution"] mkdir -p /tmp/churn && cat > /tmp/churn/model.py << 'EOF' ...
   [szöveg] ... MonthlyCost is perfectly determined by tier, so including both makes those coefficients unidentified (the NaNs). I'll refit without cost ...
   ["bash_code_execution"] cat > /tmp/churn/followup.py ...
   ["bash_code_execution"] cat > /tmp/churn/plot.py ...
   [szöveg] The figure rendered. I can't view the image directly, so I'll fix a likely overlap in panel A ...
   ["bash_code_execution"] cd /tmp/churn && sed -i "s/.../" plot.py && ...
      → kilépési kód 0, fájlok: file_017jxq7VBN4BLVT2zvXuH3E3, file_0196q6c1hZw6Ur5cUmdoNriW, file_01DiC515DTR8HGVgyqwzDrcM, file_01MSdmnoowXPf5f9e5RWfqwQ, file_01MvEaCi9xSfAGDZetnBzS7E
   [szöveg] ## Churn drivers: summary
            I analyzed 500 subscribers (38.6% churned). The main finding is that customer service contact volume is the strongest single driver of churn, and low viewing engagement is the second. ...
            1. Customer service contacts: 27% for 1 contact, 41% for 3, 57% for 4, and 62–75% for 5–6. Adjusted OR 1.60 per +1 SD (95% CI 1.19–2.16, p = 0.002).
            2. Viewing engagement: churn falls from 54% in the lowest viewing quartile to 22% in the highest ...
            3. Subscription tier: Basic 43.5%, Standard 39.5%, Premium 24.1%. Adjusted: Premium OR 0.47 (p = 0.014) ...
            4. Genre (weak): Horror (52%), Thriller (48%) ... Documentary (26%); χ² p = 0.12, not significant ...
            Predictive power: cross-validated AUC ≈ 0.66 ... GBM worse (AUC 0.60) ...
            Caveats: cross-sectional snapshot, association not causation ...
   Kódfuttatások: 7, létrehozott fájlok: 5

C. A létrehozott fájlok letöltése
   file_017jxq7VBN4BLVT2zvXuH3E3  effects.csv                  text/csv              967 bájt
   file_0196q6c1hZw6Ur5cUmdoNriW  followup.py                  text/x-script.python  2451 bájt
   file_01DiC515DTR8HGVgyqwzDrcM  model.py                     text/x-script.python  3738 bájt
   file_01MSdmnoowXPf5f9e5RWfqwQ  plot.py                      text/x-script.python  6573 bájt
   file_01MvEaCi9xSfAGDZetnBzS7E  churn_drivers_dashboard.png  image/png             469800 bájt

D. Ellenőrzés C#-ban (ugyanabból a CSV-ből)
   Felhasználók: 500, lemorzsolódás: 38.6%
   Előfizetés: Basic: 43% (n=207) | Premium: 24% (n=83) | Standard: 40% (n=210)
   Ügyfélszolgálati kapcsolat/év: 0-1: 24% (n=74) | 2-3: 33% (n=299) | 4-5: 58% (n=119) | 6+: 75% (n=8)
   Nézési óra/hó: a: <20: 64% (n=14) | b: 20-40: 69% (n=52) | c: 40-60: 35% (n=93) | d: 60+: 34% (n=341)
   Kedvenc műfaj: Action: 45% | Comedy: 33% | Documentary: 26% | Drama: 35% | Horror: 52% | Romance: 42% | SciFi: 40% | Thriller: 48%

E. Az earth.pdf file_id-val (base64 helyett)
   feltöltve: file_011WsmnSpbmHPZDG38sbdDiT  886832 bájt
   input token: 10848 (a 41. leckében base64-gyel: 10829 + a kérdés)

F. Takarítás: a futás fájljainak törlése
   törölve: (7 fájl)

Tokenek: input 90666, írás 0, olvasás 0, output 12141 → 1.51 cent (a konténeridő nélkül)
```

A teljes kimenet a futtatáskor a konzolon látszik; a fenti kivonat a lényeget tartja meg. Az ábra:

![Claude ábrája a lemorzsolódás okairól](code/46-churn_drivers_dashboard.png)

## Az eredmény értelmezése

- **Egyetlen API-hívás, hét kódfuttatás.** A teljes elemzés egy kérésben lefutott (`end_turn`, nem kellett `pause_turn` miatt folytatni). Claude a szerveroldali cikluson belül hétszer futtatott kódot: adatellenőrzés, csoportos arányok, csomagverziók, logisztikus regresszió, javított modell, ábra, majd az ábra javítása. A ciklus a szerveren fut, a mi kódunknak csak egy kérés.
- **Claude jól dolgozott, mint egy adatelemző.** Észrevette, hogy a `MonthlyCost` és a `SubscriptionTier` tökéletesen összefügg (minden csomagnak egy ára van), ezért az első regresszió együtthatói nem becsülhetők (NaN). Az ár nélkül újraillesztette a modellt. Megnézte a változók közötti korrelációt is, és figyelmeztetett, hogy keresztmetszeti adatból csak összefüggés következik, nem ok-okozat.
- **A számai pontosak.** Mindet ellenőriztem C#-ban és `awk`-kal ugyanabból a CSV-ből:
  - 38,6% lemorzsolódás;
  - csomagonként 43,5 / 39,5 / 24,1%;
  - ügyfélszolgálati kapcsolatonként 27% (1), 41% (3), 57% (4), 62–75% (5–6);
  - nézési idő szerint a legalsó negyedben (52,3 óra alatt) 54%, a legfelsőben 22%;
  - műfajonként Horror 52%, Thriller 48%, Documentary 26%.
  Kitalált szám nem volt.
- **Egy apró túlzás.** A szöveg és az ábra B paneljének címe is azt mondja, hogy a lemorzsolódás „egyenletesen nő” az ügyfélszolgálati kapcsolatok számával. Valójában 1 kapcsolatnál 27%, 2-nél 25%, és 0 kapcsolatnál 0% (de csak 8 fővel). A trend egyértelmű, de az „egyenletesen” nem pontos: a 2-es értéket a szöveg kihagyta. A 4. fejezet tanulsága itt is érvényes: a számokat érdemes ellenőrizni.
- **Az ábra jó minőségű:** 7 panel, a fontos számok feliratozva, a kis mintájú cellák (n=2, n=8) is jelölve. Claude jelezte, hogy a képet nem látja, ezért egy valószínű feliratátfedést vakon javított. A G panelen így is maradt egy kisebb átfedés.
- **A Files API és a konténer két külön világ.** A feltöltött CSV `downloadable: False`, a Claude által a konténerben létrehozott fájlok viszont letölthetők. Az öt kimenet között a szkriptek (`model.py`, `followup.py`, `plot.py`) és egy CSV is ott van, így az elemzés megismételhető. A konténernek lejárata van (a válasz `Container.ExpiresAt` mezője); itt kb. egy órával a létrehozása után.
- **A `file_id` nem olcsóbb tokenben.** Az `earth.pdf` hivatkozással 10 848 input token, base64-gyel a 41. leckében 10 829 + a kérdés, vagyis gyakorlatilag ugyanannyi. A Files API sávszélességet és kódot spórol (nem kell kérésenként 1,15 MB base64-et küldeni), tokent nem. A tokenre a prompt caching való (43–45. lecke).
- **Költség:** 1,51 cent tokenben. A 90 ezer input token nagy része a kódfuttatás eredményeinek visszaolvasása a szerveroldali cikluson belül. A konténeridő külön díjtétel: az ingyenes keret után óradíjas.

## Amit magammal viszek

- **Files API: egyszer feltöltés, utána `file_id`.** C#-ban a stabil `client.Files` szolgáltatás, a `BinaryContent`-ben a fájlnév és a médiatípus is megadható.
- **Kódfuttatás: egy eszközséma, és Claude saját Python-környezetet kap** (pandas, scikit-learn, statsmodels, matplotlib), hálózat nélkül. Az adat a `container_upload` blokkal kerül be, az eredmény a kimeneti fájlazonosítókon át jön ki.
- **A szerveroldali ciklus egy kérésben többször is futtat kódot;** hosszú feladatnál `pause_turn` jöhet, ilyenkor ugyanazzal a konténerrel kell folytatni.
- **A kódfuttatás eredményblokkjait is vissza kell adni az előzményben.** A `ClaudeChat.ToParams` ezért nyers JSON-ból építi vissza őket.
- **A Files API fájljai maguktól nem tűnnek el:** a program végén takarítani kell.
- **Claude elemzését is ellenőrizni kell.** Itt a számok mind pontosak voltak, a megfogalmazásban mégis volt egy túlzás.

## Buktatók

- **A Files API a 13.9.0-s SDK-ban már stabil.** A skill dokumentációjában még `client.Beta.Files` szerepelt, de a régi példák elavultak. A nem béta `Messages` is elfogadja a `FileDocumentSource`-t és a `ContainerUploadBlockParam`-ot.
- **A `BinaryContent.ContentType` `MediaTypeHeaderValue`, nem string.** Ezt a fordító jelezte.
- **A `StopReason` kiírása idézőjeles (`"end_turn"`),** mert a `ToString()` a JSON-értéket adja. Összehasonlításnál a `StopReason.PauseTurn` konstans a helyes.
- **A saját ellenőrzés első változata rossz sávokat használt:** a nézési időt 20 órás sávokra bontottam, pedig a felhasználók kétharmada 60 óra fölött van. A Claude-dal való összevetéshez negyedekre (kvartilisekre) bontva kellett újraszámolni (`awk`). A program kimenetében a sávos bontás megmaradt, de az nem vethető össze közvetlenül Claude negyedeivel.
- **A kurzus `streaming.zip`-jének (6,6 KB) letöltéséhez engedélyt kértem.** Külön mappában ellenőriztem (egy CSV, 500 sor), és csak utána másoltam a projektbe.
- **A törlés végleges.** A program csak a saját futása során feltöltött és létrehozott 7 fájlt törli, azonosító szerint. Más fájlhoz nem nyúl.

## Következő lépés

A 6. fejezet vége: **Quiz on features of Claude**. Utána a 7. fejezet: [47. lecke: Introducing MCP](https://academy.claude.com/courses/building-with-the-claude-api/introducing-mcp).
