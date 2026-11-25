# 45 – Prompt caching in action

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/prompt-caching-in-action
- **Típus:** kódos lecke (kb. 7 perc). A notebook a kurzus oldalán nem érhető el, a kódrészletek a lecke szövegében vannak.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A hívási réteg (bővítve):** [`Claude/ClaudeChat.cs`](../../ClaudeApiKurzus/Claude/ClaudeChat.cs) (`cache`, `cacheMessages` paraméter, gyorsítótár-számlálók), pillanatkép: [`code/45-ClaudeChat.cs`](code/45-ClaudeChat.cs)
- **A lecke kódja:** [`code/45-prompt-caching-in-action.cs`](code/45-prompt-caching-in-action.cs)
- **Állapot:** ✅ 2026-11-25

## Miről szól

A gyorsítótár akkor hasznos, ha ismételten ugyanazt küldjük, és sok alkalmazásban ez nagyon gyakran előfordul:

- nagy rendszerprompt (pl. egy 6000 tokenes kódolóasszisztens-prompt);
- összetett eszközsémák (több eszköz részletes definíciója);
- ismétlődő üzenettartalom.

**Az eszközsémák gyorsítótárazása:** a `cache_control` az utolsó eszközre kerül, de az eredeti definíciók módosítása nélkül:

```python
if tools:
    tools_clone = tools.copy()
    last_tool = tools_clone[-1].copy()
    last_tool["cache_control"] = {"type": "ephemeral"}
    tools_clone[-1] = last_tool
    params["tools"] = tools_clone
```

A lista és az utolsó séma is másolat. A lecke szerint a közvetlen `tools[-1]["cache_control"] = …` is működne, de ha később átrendezzük az eszközöket, a töréspont rossz helyen maradna.

**A rendszerprompt gyorsítótárazása:** a sima szöveg helyett szövegblokk-lista, `cache_control`-lal:

```python
if system:
    params["system"] = [{"type": "text", "text": system, "cache_control": {"type": "ephemeral"}}]
```

**Mit mutat a `usage`:**

- **az első kérésnél:** `cache_creation_input_tokens`, vagyis írás;
- **a következőknél:** `cache_read_input_tokens`, ugyanannyi token olvasása;
- **ha a tartalom változik:** új írás.

Egyetlen karakter változása az eszközökben vagy a rendszerpromptban az adott rész teljes gyorsítótárát érvényteleníti.

**Sorrend:** eszközök → rendszerprompt → üzenetek. Ha csak a rendszerprompt változik, részleges olvasás lesz (az eszközök), és írás (az új rendszerprompt). A részleges olvasáshoz az eszközöknek maguknak is el kell érniük a minimális hosszt, mert a minimum alatti töréspont nem ír semmit.

**Mikor hatékony:** állandó eszközsémák, stabil rendszerprompt, sok hasonló kontextusú kérés. Az alapértelmezett élettartam 5 perc (minden használat megújítja), drágábban 1 óra. A gyorsítótár gyakori API-használatra való, nem hosszú távú tárolásra.

## Python → C#

| Python-lecke | Nálam (`ClaudeChat`) | Miért |
|---|---|---|
| `tools.copy()` + `last_tool.copy()` + `cache_control` | `WithLastToolBreakpoint(tools)`: új lista, az utolsó elem `tool with { CacheControl = … }` | A `Tool` record, a `with` eleve másolatot ad; az eredeti séma (statikus property) érintetlen marad |
| – | A beépített eszközökre (szövegszerkesztő, webes keresés) JSON-on át | A `ToolUnion`-nak több mint 20 változata van, nem írok mindegyikre ágat |
| `params["system"] = [{"type": "text", …, "cache_control": …}]` | `System = new List<TextBlockParam> { new() { Text = system, CacheControl = … } }` | |
| A `chat()` függvény `tools` / `system` ága | `CreateAsync(..., cache: true)` és `RunConversationAsync(..., cache: true)` | Alapból kikapcsolva, így a korábbi leckék kódja nem változik |
| – | `cacheMessages: true`: töréspont a legutolsó felhasználói üzenet utolsó blokkján is | A leckén túl: a 44. lecke üzeneteken átívelő gyorsítótára az eszközciklusban |
| `response.usage.cache_*` | `chat.CacheWriteTokens`, `chat.CacheReadTokens` (összesítve) | Az `InputTokens` ezeket nem tartalmazza, a költséghez mind a három kell |

## A kód lényege

**A hívási réteg:**

```csharp
if (tools is { Count: > 0 })
    parameters = parameters with { Tools = cache ? WithLastToolBreakpoint(tools) : tools.ToList() };
if (system is not null)
{
    parameters = cache
        ? parameters with { System = new List<TextBlockParam> { new() { Text = system, CacheControl = new CacheControlEphemeral() } } }
        : parameters with { System = system };
}
```

**Az üzenet-töréspont** (`WithLastMessageBreakpoint`): az üzenetlista másolata, a legutolsó felhasználói üzenet utolsó blokkján (szöveg, tool result, dokumentum vagy kép) `CacheControl`-lal. A rövid, csak szöveges üzenet hosszú formára alakul. Az előzmény maga nem változik, így a következő körben az előző töréspont már nincs rajta. A szerver a korábbi blokkhatáron is megtalálja a bejegyzést (44. lecke).

**A mérés:** a 4. fejezet emlékeztetős eszközciklusa (aktuális idő → dátumszámítás → emlékeztető, 4 modellhívás), egy kb. 1500 tokenes magyar rendszerprompttal és a három eszközzel (kb. 1700 token). Öt változat ugyanarra a kérésre: „Emlékeztess 3 nap múlva reggel 9-kor, hogy hívjam fel a fogorvost.” Az első eszköz leírásának elején egy futásonként egyedi azonosító áll, hogy egy korábbi futás gyorsítótára ne zavarjon bele.

## Kimenet

```text
Beépített eszköz töréspontja (JSON-ág): {"name":"str_replace_based_edit_tool","type":"text_editor_20250728","cache_control":{"type":"ephemeral"}}

1. gyorsítótár nélkül
   kör   input   írás  olvasás  output  eszközök
   1      3322      0        0     102  get_current_datetime
   2      3441      0        0     153  add_duration_to_datetime
   3      3615      0        0      95  set_reminder
   4      3754      0        0     111
   Válasz: Beállítottam az emlékeztetőt 2026. november 28., szombat, 9:00-ra: „Hívd fel a fogorvost”. Figyelem, ez szombatra esik, így lehet, hogy a rendelő zárva lesz, és érdemes lehet hétfőre áthelyezni a hívást.

2. eszközök + rendszerprompt (a lecke), első futás
   kör   input   írás  olvasás  output  eszközök
   1       116   3206        0      72  get_current_datetime
   2       205      0     3206     153  add_duration_to_datetime
   3       379      0     3206     175  set_reminder
   4       599      0     3206     118

3. ugyanez újra
   kör   input   írás  olvasás  output  eszközök
   1       116      0     3206      39  get_current_datetime
   2       172      0     3206     107  add_duration_to_datetime
   3       300      0     3206      95  set_reminder
   4       439      0     3206     125

4. egy karakter a rendszerpromptban („Te” → „Ön”)
   kör   input   írás  olvasás  output  eszközök
   1       116   1471     1736     102  get_current_datetime
   2       235      0     3207     153  add_duration_to_datetime
   3       409      0     3207      95  set_reminder
   4       548      0     3207     103

5. + töréspont a legutolsó üzeneten is
   kör   input   írás  olvasás  output  eszközök
   1         4    112     3206      59  get_current_datetime
   2         2     78     3318     139  add_duration_to_datetime
   3         2    160     3396      95  set_reminder
   4         2    139     3556     113

Összesítés (USD-cent; Haiku 5.5: input 0,10, írás 0,125, olvasás 0,01, output 0,50 USD / millió token)
                                                        kérés   input    írás  olvasás  output   költség
   1. gyorsítótár nélkül                                    4   14132       0        0     461   0.164 c
   2. eszközök + rendszerprompt (a lecke), első futás       4    1299    3206     9618     518   0.089 c
   3. ugyanez újra                                          4    1027       0    12824     366   0.041 c
   4. egy karakter a rendszerpromptban („Te” → „Ön”)        4    1308    1471    11357     453   0.065 c
   5. + töréspont a legutolsó üzeneten is                   4      10     489    13476     406   0.040 c

ClaudeChat számlálói: input 17776, írás 5166, olvasás 47275, output 2204
```

(A 2–5. változat válasza tartalomban ugyanaz, mint az 1.-é: november 28., szombat, 9:00, figyelmeztetés a hétvégére. Mind az öt emlékeztető helyesen állt be.)

## Az eredmény értelmezése

- **A lecke mintája működik, már az első futásban is megéri.** Az első kör 3206 tokent írt (eszközök + rendszerprompt), az eszközciklus további három köre ezt olvasta. Egyetlen eszközciklus is négy kérés ugyanazzal az elejével, ezért az első futás is olcsóbb: 0,164 helyett 0,089 cent (−46%). Meleg gyorsítótárral 0,041 cent (−75%).
- **A részleges olvasás pontosan a lecke szerint.** A rendszerprompt egyetlen karakterének változásakor (4.) az első kör 1736 tokent olvasott (az eszközök, ugyanannyi, mint a 44. leckében) és 1471-et írt (az új rendszerprompt). A további körök már az új változatot olvasták (3207). Ez csak azért működött, mert az eszközök maguk is elérik az 512 tokenes minimumot.
- **A gyorsítótáron kívüli rész a beszélgetés.** A 2–3. változatban az `input` körről körre nő (116 → 599): ez az eszközkérések és -eredmények, amiket a lecke mintája nem gyorsítótáraz.
- **Az üzenet-töréspont itt alig hoz többet.** Az 5. változatban körönként csak 2–4 token megy teljes áron, a többi olvasás, és csak az új rész íródik (78–160 token). A költség mégis csak 0,041-ről 0,040 centre csökkent, mert az írás 1,25-szörös árú, és ebben a ciklusban a változó rész kicsi (pár száz token). Hosszú beszélgetésnél vagy nagy eszközeredményeknél (pl. fájltartalom, keresési találatok) a különbség sokkal nagyobb.
- **A beépített eszközre is jó a JSON-ág:** a szövegszerkesztő eszköz sémájába bekerült a `"cache_control":{"type":"ephemeral"}`, a többi mező változatlan.
- **A modell munkája nem változik.** Mind az öt változat ugyanazt az emlékeztetőt állította be (november 28., szombat, 9:00), és mindegyik szólt, hogy hétvégére esik, ahogy a rendszerprompt kéri.

## Amit magammal viszek

- **Az eszközök és a rendszerprompt gyorsítótárazása szinte ingyen van:** két töréspont a hívási rétegben, a hívó kódjához nem kell nyúlni (`cache: true`).
- **Az eredeti sémát nem szabad módosítani;** C#-ban a `with` erre való (record → másolat).
- **A költséghez mind a három `Usage` szám kell:** `InputTokens` (teljes ár), `CacheCreationInputTokens` (1,25×), `CacheReadInputTokens` (0,1×). A régi `InputTokens`-alapú költségszámítás gyorsítótárral túl alacsony értéket ad.
- **Az eszközciklus a prompt caching legjobb terepe:** egy kérésből 3–5 hívás lesz, mindegyik ugyanazzal az elejével.
- **Az üzenet-töréspont akkor éri meg, ha a beszélgetés hosszú vagy az eszközeredmények nagyok.**

## Buktatók

- **A `ClaudeChat.InputTokens` gyorsítótárral már nem a teljes input.** Ezért kapott a réteg két új számlálót. A korábbi leckék költségszámítása (`InputTokens × ár`) gyorsítótár nélkül továbbra is helyes.
- **Egyedi azonosító nélkül a második programfuttatás már olvasással kezdene,** mert a gyorsítótár 5 percig él, és a tartalom azonosítja. Egy valódi alkalmazásban ez a cél, a méréshez viszont zavaró.
- **A gondolkodás bekapcsolva maradt (adaptív).** A gondolkodási blokkok az előzményben vannak, de nem zavarták a gyorsítótárat, mert a beállítás körről körre ugyanaz.
- **Költség:** az egész futás (20 hívás) kb. 0,4 cent.

## Következő lépés

[46. lecke: Code execution and the Files API](https://academy.claude.com/courses/building-with-the-claude-api/code-execution-and-the-files-api)
