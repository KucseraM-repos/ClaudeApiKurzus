# 39 – Extended thinking

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/extended-thinking
- **Típus:** kódos lecke (kb. 10 perc), a 6. fejezet (Features of Claude) nyitóleckéje.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg (bővítve):** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (`thinking`, `effort` paraméter), pillanatkép: [`code/39-ClaudeChat.cs`](code/39-ClaudeChat.cs)
- **A lecke kódja:** [`code/39-extended-thinking.cs`](code/39-extended-thinking.cs)
- **Állapot:** ✅ 2026-11-25

## Miről szól

Az **extended thinking** (kiterjesztett gondolkodás) során Claude a végső válasz előtt végiggondolja a problémát. Ez a „piszkozatpapírja”, és a gondolkodás menete láthatóvá is tehető. Ilyenkor a válasz két részből áll: egy gondolkodási blokkból és a szöveges válaszból.

| Előnyök | Hátrányok |
|---|---|
| jobb érvelés összetett feladatokon | drágább (a gondolkodás tokenjeit is fizetjük) |
| nagyobb pontosság nehéz problémákon | lassabb (a gondolkodás időbe telik) |
| belelátunk a gondolkodás menetébe | bonyolultabb válaszkezelés a kódban |

**Mikor használjuk?** A promptértékelés (2. fejezet) alapján. Először gondolkodás nélkül futtassuk a promptot. Ha a pontosság a prompt optimalizálása után sem elég, akkor kapcsoljuk be a gondolkodást.

**Aláírás (signature).** A gondolkodási blokk mellé egy kriptográfiai token jár, amely garantálja, hogy a gondolkodás szövegét nem módosították. Így a fejlesztő nem tudja manipulálni a modell gondolatmenetét, ami nem biztonságos irányba vihetné.

**Redacted thinking.** Ha a gondolkodást a belső biztonsági rendszer megjelöli, olvasható szöveg helyett titkosított blokk érkezik. Ezt is vissza lehet küldeni a következő körben, így a kontextus nem vész el. Teszteléshez egy speciális karakterlánccal kikényszeríthető, hogy az alkalmazás hibakezelését ki lehessen próbálni.

**A kurzus kódja** (Haiku 4.5):

```python
if thinking:
    params["max_tokens"] = thinking_budget + 1000
    params["thinking"] = {"type": "enabled", "budget_tokens": thinking_budget}   # minimum 1024, és < max_tokens
```

A lecke maga is jelzi: Claude 4.7-től a `budget_tokens` hibát ad, ott adaptív gondolkodás kell. A gondolkodás nem kompatibilis néhány funkcióval (pl. prefill), és korlátozza a `temperature` használatát.

## Python → C# (és Haiku 4.5 → Haiku 5.5)

| Kurzus (Haiku 4.5) | Nálam (Haiku 5.5) | Miért |
|---|---|---|
| `thinking={"type": "enabled", "budget_tokens": 1024}` | `Thinking = new ThinkingConfigAdaptive()` | A Haiku 5.5 csak adaptív gondolkodást ismer, a `budget_tokens` 400-as hibát ad (kipróbálva) |
| `thinking_budget` (mennyit gondolkodhat) | `OutputConfig = new OutputConfig { Effort = Effort.Low … Effort.Max }` | Token-keret helyett mélységi szint. A Haiku 5.5 alapértelmezése a `medium` |
| `thinking=False` (alapból nincs gondolkodás) | `Thinking = new ThinkingConfigDisabled()` | A Haiku 5.5-ön a gondolkodás alapból be van kapcsolva. Kikapcsolni csak `high` vagy kisebb efforton lehet |
| A gondolkodás szövege olvasható | Alapból üres szöveg + aláírás; `Display = Display.Summarized` mellett összefoglaló | Az 5.5-ös modellek a nyers gondolkodást nem adják vissza |
| `chat(messages, thinking=True)` | `chat.CreateAsync(messages, thinking: …, effort: …)` | A `ClaudeChat` két új opcionális paramétere |
| `max_tokens = thinking_budget + 1000` | `MaxTokens = 16000` | Adaptív módban nincs külön keret, a gondolkodás a `MaxTokens`-ből fogy (ezt a 16. leckében tanultuk meg) |

## A kód lényege

**A `ClaudeChat.CreateAsync` új paraméterei:**

```csharp
public async Task<Message> CreateAsync(List<MessageParam> messages, …,
    ThinkingConfigParam? thinking = null, Effort? effort = null)
{
    …
    if (thinking is not null)
        parameters = parameters with { Thinking = thinking };
    if (effort is { } effortValue)
        parameters = parameters with { OutputConfig = new OutputConfig { Effort = effortValue } };
}
```

A gondolkodási blokkok visszaküldését (aláírással, illetve a redacted blokkét a titkosított adattal) a `ToParams` már a 25–27. lecke óta kezeli.

**A négy kísérlet:**

- **A.** A kurzus API-ja (`ThinkingConfigEnabled { BudgetTokens = 1024 }`) a Haiku 5.5-ön.
- **B.** Két, kódból ellenőrizhető dátumfeladat (a helyes választ a `DateOnly` számolja):
  - 1000 nap 2026. november 25. után;
  - az 500. munkanap.

  Öt beállítással (gondolkodás nélkül, majd adaptív low/medium/high/max), beállításonként 2 futással. A válasz utolsó sora `VÁLASZ: ÉÉÉÉ-HH-NN` formájú, ezt regex olvassa ki.
- **C.** A gondolkodási blokk tartalma alapértelmezetten és `Display = Summarized` mellett.
- **D.** Redacted thinking a dokumentált tesztkarakterlánccal, majd egy követő kérdés ugyanabban a beszélgetésben.

## Kimenet

```text
A. budget_tokens (a kurzus API-ja) a claude-haiku-5-5-ön:
   AnthropicBadRequestException: {"type":"error","error":{"type":"invalid_request_error","message":"\"thinking.type.enabled\" is not supported for this model. Use \"thinking.type.adaptive\" and \"output_config.effort\" to control thinking behavior."},…}

B. Pontosság (helyes válasz: 2029-08-21 és 2028-10-25; konfigurációnként 2 futás)
   Feladat       Beállítás            helyes  gondolk.  output tok.  idő (mp)
   1000 nap      gondolkodás nélkül      0/2       0/2          685       3.7
   1000 nap      adaptív, low            2/2       2/2          774       3.7
   1000 nap      adaptív, medium         2/2       2/2          943       4.4
   1000 nap      adaptív, high           2/2       2/2         1378       6.4
   1000 nap      adaptív, max            2/2       2/2         2638      10.7
   500 munkanap  gondolkodás nélkül      1/2       0/2         1286       7.2
   500 munkanap  adaptív, low            2/2       2/2         1057       5.1
   500 munkanap  adaptív, medium         2/2       2/2         1158       5.5
   500 munkanap  adaptív, high           2/2       2/2         1396       6.7
   500 munkanap  adaptív, max            2/2       2/2         7462      29.1

C. A gondolkodási blokk tartalma (500 munkanap, effort high)
   alapértelmezett: 954 output token
     thinking: 0 kar szöveg, aláírás 2912 kar
     text: 297 kar
   Display = Summarized: 1679 output token
     thinking: 1262 kar szöveg, aláírás 4440 kar
       „I'm working out what day of the year November 25, 2026 falls on, by adding up the days in each month before it. That puts it at day 329, and I'm about to check which weekday that is.  Checking the weekday of day 329 gave Wednesday, so I'm counting 500 working days forward from there. Every five working days lands on the same weekday one week later, so 500 working days is exactly 100 weeks and shou…”
     text: 448 kar

D. Redacted thinking a tesztkarakterlánccal
   blokkok: thinking, text
   követő kérdés: StopReason "end_turn", válasz: „391”

Összesen: 2739 input / 40399 output token, 2.05 cent
```

## Az eredmény értelmezése

- **A kurzus kódja a Haiku 5.5-ön nem fut.** A hibaüzenet pontosan megmondja a megoldást: `thinking.type.adaptive` és `output_config.effort`.
- **Gondolkodás nélkül a modell hibázik, gondolkodással nem.** A „1000 nap” feladatot gondolkodás nélkül egyszer sem oldotta meg jól (0/2), pedig a válaszban számolt is (685 output token). Az adaptív gondolkodással minden beállításon 2/2. Az „500 munkanap” feladat gondolkodás nélkül 1/2. A lecke állítása („nehéz problémákon pontosabb”) itt tisztán mérhető.
- **A low effort a legjobb ár-érték.** Mindkét feladatban hibátlan, és a munkanapos feladatban kevesebb tokenbe (1057) és időbe (5,1 mp) került, mint a gondolkodás nélküli, hibás próbálkozás (1286 token, 7,2 mp). Gondolkodás nélkül a modell a válasz szövegében „gondolkodik”, csak rosszabbul.
- **A max effort pazarlás ezeken a feladatokon.** A pontosság nem javult, a költség viszont a munkanapos feladatban a low hétszerese (7462 token, 29 mp). A lecke tanácsa itt az effortra is igaz: a legkisebb beállítással kezdjünk, ami a mérés szerint elég.
- **A gondolkodás alapból nem olvasható.** A blokkban üres szöveg és egy 2912 karakteres aláírás van. `Display = Summarized` mellett 1262 karakteres összefoglaló érkezik, angolul, bár a kérdés magyar volt. Jól látszik benne a megoldás kulcsa: „500 munkanap pontosan 100 hét”, vagyis 700 nap, és mivel a kezdőnap szerda, a végeredmény is szerda lesz. A két futás tokenszáma (954 és 1679) egy-egy futás, és a gondolkodás hossza futásonként változik. Ebből nem lehet arra következtetni, hogy az összefoglaló drágább.
- **A redacted tesztkarakterlánc a Haiku 5.5-ön nem váltott ki redacted blokkot.** Normál (üres szövegű, aláírt) gondolkodási blokk jött. A redacted ág kezelése (`TryPickRedactedThinking`, visszaküldés a `ToParams`-ban) így élesben nem tesztelhető. A kód megvan, de ezen a modellen nem fut le. A követő kérdés (391) mutatja, hogy a gondolkodási blokkok visszaküldése működik.
- **Olcsó.** A 24 hívás 2,05 cent volt, a 40 ezer output token nagy része gondolkodás. A Haiku 5.5 árán a gondolkodás költsége ilyen feladatoknál elhanyagolható. A késleltetés (3,7 mp kontra 29 mp) jobban számít.

## Amit magammal viszek

- **Haiku 5.5: a gondolkodás alapból be van kapcsolva (adaptív),** a mélységét az `effort` szabályozza, a régi `budget_tokens` hibát ad.
- **Először mérni, aztán bekapcsolni:** a lecke tanácsa. Az 5.5-ös modelleknél ennek a fordítottja is igaz: ha gondolkodás nélkül is elég jó, a `ThinkingConfigDisabled` gyorsabb és olcsóbb.
- **Az effort-skála alja gyakran elég.** A max nem jobb, csak drágább és lassabb.
- **A gondolkodás szövege alapból nem jön vissza.** Hibakereséshez és átláthatósághoz `Display = Summarized` kell, de ez is csak összefoglaló, nem a teljes gondolatmenet.
- **A gondolkodási blokkot (és a redacted blokkot) változatlanul vissza kell küldeni,** az aláírással együtt.

## Buktatók

- **`budget_tokens` → 400.** A kurzus kódja a Haiku 5.5-ön nem fut. A hibaüzenet jó: megnevezi az adaptív módot és az effortot.
- **A redacted tesztkarakterlánc a Haiku 5.5-ön hatástalan.** A kurzus szerint teszteléshez használható, itt nem váltott ki redacted blokkot.
- **A `ThinkingConfigDisabled` csak `high` vagy kisebb efforton megengedett.** A B kísérletben effort nélkül (alapból `medium`) küldtem.
- **Smart App Control:** kikapcsolva, nem volt gond.

## Következő lépés

[40. lecke: Image support](https://academy.claude.com/courses/building-with-the-claude-api/image-support)
