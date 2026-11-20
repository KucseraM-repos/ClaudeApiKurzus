# 16 – Being clear and direct

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/being-clear-and-direct
- **Típus:** rövid technika-lecke (kb. 2 perc), a 15. lecke evaluátorával mérve.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A lecke kódja:** [`code/16-being-clear-and-direct.cs`](code/16-being-clear-and-direct.cs)
- **Eredmény (16 000 tokenes keret):** [`code/16-eval-results-v1.json`](code/16-eval-results-v1.json), [`code/16-eval-results-v2.json`](code/16-eval-results-v2.json), HTML-riport: [`code/16-report-v2.html`](code/16-report-v2.html)
- **Az elrontott első futás (4000 tokenes keret):** [`code/16-eval-results-4000-v1.json`](code/16-eval-results-4000-v1.json), [`code/16-eval-results-4000-csonka.json`](code/16-eval-results-4000-csonka.json)
- **Állapot:** ✅ 2026-11-19, v1 3,0 → v2 7,0

## Miről szól

A prompt **első sora** a legfontosabb rész: ez mondja meg, mi a feladat. Két elv:

- **Egyértelmű (clear):** egyszerű nyelv, kertelés nélkül, rögtön a feladattal kezdve. Nem „azokról a napelem-izékről szeretnék tudni valamit”, hanem „Írj három bekezdést arról, hogyan működnek a napelemek.”
- **Közvetlen (direct):** utasítás, nem kérdés, és cselekvő igével kezdődik („Írj”, „Készíts”, „Generálj”).

Az étrendes példán:

| | Prompt első sora |
|---|---|
| Előtte | „Mit egyen ez a személy?” |
| Utána | „Készíts egynapos étrendet egy sportolónak, amely betartja az étrendi megkötéseit.” |

Az új sor megmondja a **teendőt** (készíts), a **terméket** (étrend) és a **kereteket** (egy nap, sportoló, megkötések). A kurzusban ettől 2,32-ről 3,92-re nőtt a pontszám.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Egy új `run_prompt`, egy futás | `PromptVersion` rekord, v1 és v2 ugyanabban a futásban | 3 tesztesetnél a futások közti szórás akkora lehet, mint a javulás. A v1 újramérése megmutatja a zajt |
| `max_tokens=1000` a chat helperben | A megoldó hívás `maxTokens: 16000`, a pontozó marad 4000 | 4000-nél a v2 mindhárom válasza csonka lett (lásd lent) |
| – | `ChatResponse.OutputTokens`, `EvalResult.OutputTokens` | Látszik, mennyit gondolkodott a modell a látható szöveghez képest |
| Angol első sor | Magyar, cselekvő igével: „Készíts …” | |

## A kód lényege

Csak az első sor változott, a bemenetek listája szó szerint ugyanaz:

```csharp
PromptVersion[] versions =
[
    new("v1-naiv", RunPromptNaive),
    new("v2-egyertelmu", RunPromptClearAndDirect),
];

async Task<ChatResponse> RunPromptClearAndDirect(IReadOnlyDictionary<string, string> inputs)
{
    string prompt = $"""
        Készíts egynapos étrendet egy sportolónak, amely betartja az étrendi megkötéseit.

        - Magasság: {inputs["height"]}
        - Testsúly: {inputs["weight"]}
        - Cél: {inputs["goal"]}
        - Étrendi megkötések: {inputs["restrictions"]}
        """;

    return await SendSingle(prompt);
}

async Task<ChatResponse> SendSingle(string prompt)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);

    // 4000 tokennél a v2 mindhárom válasza csonka lett, mert a gondolkodás is ebből a keretből fogy.
    return await chat.SendAsync(messages, maxTokens: 16000);
}
```

## Első futás: 4000 tokenes keret, csonka válaszok

```
=== v1-naiv ===
 2 pont, 3034 karakter
 3 pont, 2877 karakter
 2 pont, 3302 karakter

=== v2-egyertelmu ===
 1 pont (CSONKA), 103 karakter
 6 pont (CSONKA), 3580 karakter
 2 pont (CSONKA), 599 karakter

v1-naiv: 2,3 / 10 (2, 3, 2)
v2-egyertelmu: 3,0 / 10 (1, 6, 2)
```

A v2 egyik válasza 103 karakter lett: egy cím és a kiinduló adatok fele. A modell a keret szinte egészét gondolkodásra költötte, mielőtt írni kezdett volna. A 3,0 itt nem a prompt minőségét méri, hanem a token-keretet. Ha nem figyelek a `CSONKA` jelzésre, azt a téves következtetést vonom le, hogy a technika alig segít.

## Második futás: 16 000 tokenes keret

```
=== v1-naiv ===
 5 pont, 4009 karakter, 3964 output token – vegetáriánus futó
 2 pont, 3414 karakter, 3068 output token – laktózérzékeny nő
 2 pont, 3272 karakter, 2597 output token – gluténmentes kosaras

=== v2-egyertelmu ===
 6 pont, 4316 karakter, 5306 output token – vegetáriánus futó
 8 pont, 3673 karakter, 5215 output token – laktózérzékeny nő
 7 pont, 2459 karakter, 2921 output token – gluténmentes kosaras

v1-naiv: 3,0 / 10 (5, 2, 2)
v2-egyertelmu: 7,0 / 10 (6, 8, 7)

Tokenek: 21267 input, 31349 output
Kész: 71,4 másodperc.
```

Haiku 5.5 áron a második futás kb. 1,8 cent, az elrontott első kb. 1,6 cent.

## Az eredmény értelmezése

- **A v2 mindhárom esetben teljesítette a kötelező szempontokat, a v1 csak egyben.** A v1 kétszer is elbukott az időpontokon: „Reggeli”, „Ebéd” tagolást adott órák nélkül. A „Készíts egynapos étrendet” után a modell magától időpontos napi tervet írt. A pontszám ugrása (3,0 → 7,0) innen jön: kikerült a v2 a „legfeljebb 3 pont” sávból.
- **A javulás nagyobb a zajnál, de a zaj sem kicsi.** A v1-et háromszor mértem ugyanazon az adathalmazon: 3,0, 2,3, 3,0. Egy-egy eset pontszáma 2 és 5 között mozgott. A v2 egyik esete sem ment 6 alá, így a +4 pont nem véletlen. Egy +0,5-ös különbséget viszont 3 tesztesettel nem tudnék elkülöníteni a zajtól.
- **Nálunk nagyobb az ugrás, mint a kurzusban (2,32 → 3,92).** Valószínű ok, hogy a Haiku 5.5 gondolkodik: egy egyértelmű feladatnál többet tervez, és a kötelező elemeket is beleírja. Ez feltételezés, egyetlen futásból nem bizonyítható.
- **A v2 többet gondolkodik, nem többet ír.** A látható szöveg hasonló hosszú (2500-4300 karakter), de az output tokenek két esetben kb. 5200-5300-ra nőttek a v1 3000-4000-éről. Az egyértelmű feladat drágább hívást hozott, és ezért nem fért bele a 4000-es keretbe.
- **A kalóriaszámítás továbbra is következetlen.** Mindhárom v2-válasznál előjön, hogy a célérték nem egyezik a táblázat összegével. Ezen az első sor nem segít, ezt a következő technikák (konkrétság) vagy kódos ellenőrzés javíthatja.
- **A tömörség továbbra is hiányzik.** A válaszok kiegészítő tanácsokat is tartalmaznak. A „tömör” szó sincs a promptban, ez a 17. lecke (Being specific) terepe.

## Amit magammal viszek

- **Cselekvő igével kezdődő első sor.** Olcsó változtatás, és itt a legnagyobb hatású volt. A saját promptjaimat (pl. a címtisztítóét) is érdemes átnézni, hogy kérdéssel vagy körülírással kezdődnek-e.
- **Gondolkodó modellnél a `MaxTokens` a gondolkodást is fedezi.** A 4000 a korábbi leckékben elég volt, itt nem. Nem streamelt hívásnál 16 000 körül érdemes kezdeni, és mindig figyelni a `StopReason.MaxTokens`-t.
- **A csonka választ ki kell zárni vagy jelezni az evalban.** Különben a pontszám a token-keretet méri, nem a promptot. Ezért jelzi az evaluátor és a riport is.
- **A promptváltozás költségét is mérni kell.** A jobb prompt itt kb. 1,5-szer több output tokent hozott. Nagy forgalomnál ez számít, ezért került az output token az eredménybe.
- **Az alapverziót is újra kell mérni.** Egy korábbi futás pontszámához hasonlítani félrevezető lehet, a v1 újramérése olcsó, és megmutatja a zajt.

## Buktatók

- **Smart App Control:** az első build DLL-jét letiltotta (0x800711C7). Egy kommentmódosítás és újrafordítás után elindult.
- **Csonka válaszok 4000 tokennél:** lásd fent. Javítás: a megoldó hívás keretét 16 000-re emeltem, a pontozóét nem, mert a strukturált értékelés elfér 4000-ben.

## Következő lépés

[17. lecke: Being specific](https://academy.claude.com/courses/building-with-the-claude-api/being-specific). Ugyanez az adathalmaz és pontozó, egy `v3` promptverzióval.
