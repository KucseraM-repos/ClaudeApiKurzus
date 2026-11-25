# 44 – Rules of prompt caching

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/rules-of-prompt-caching
- **Típus:** elméleti lecke (kb. 3 perc) ábrákkal, kód nélkül. A szabályokat egyenként megmértem.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10, `Anthropic` 13.9.0)
- **A mérés kódja:** [`code/44-rules-of-prompt-caching.cs`](code/44-rules-of-prompt-caching.cs)
- **Állapot:** ✅ 2026-11-25

## Miről szól

A gyorsítótár csak akkor segít, ha ugyanazt a tartalmat ismételten, az élettartamán belül küldjük el. Az élettartam alapból 5 perc, drágább írási áron 1 óra is lehet.

**Töréspontok (cache breakpoints):**

- a munka nem kerül magától a gyorsítótárba;
- egy blokkra kézzel kell töréspontot tenni;
- a töréspont előtti munka (a blokkot is beleértve) kerül a gyorsítótárba;
- a következő kérés csak akkor használja, ha a tartalom a törésponttal bezárólag **azonos**. Egy „please” beszúrása is érvényteleníti.

Ehhez a szövegblokk hosszú formája kell (`{"type": "text", "text": …, "cache_control": {"type": "ephemeral"}}`), mert a rövid, csak szöveges formában nincs hová tenni a `cache_control` mezőt.

**Üzeneteken átívelő gyorsítótár.** Ha a töréspont egy későbbi üzenetben van, az összes előző üzenet (felhasználói, asszisztens) is a gyorsítótárba kerül.

**Nem csak szövegblokk:** töréspont tehető rendszerpromptra, eszközdefinícióra, képblokkra, valamint tool use és tool result blokkra. A rendszerprompt és az eszközdefiníciók a legjobb jelöltek, mert ritkán változnak.

**Sorrend:** a kérés részeit Claude ebben a sorrendben dolgozza fel: **eszközök → rendszerprompt → üzenetek**. Legfeljebb **4 töréspont** lehet egy kérésben, például egy az eszközök végén és egy a beszélgetés közepén.

**Minimális hossz:** modellenként más. A kurzus Haiku 4.5-jén legalább 4096 token, és ez az összes gyorsítótárazandó blokk együttes hossza, nem blokkonként értendő. A rövidebb tartalom egyszerűen nem kerül a gyorsítótárba, hibaüzenet nélkül; ilyenkor a `cache_creation_input_tokens` és a `cache_read_input_tokens` is 0.

## Python → C#

| Python | C# (`Anthropic` 13.9.0) |
|---|---|
| `{"type": "text", "text": …, "cache_control": {"type": "ephemeral"}}` | `new TextBlockParam { Text = …, CacheControl = new CacheControlEphemeral() }` |
| `system=[{"type": "text", …, "cache_control": …}]` | `System = new List<TextBlockParam> { … }` (a `System` string és lista is lehet) |
| `cache_control` az utolsó eszközön | `ReminderTools.SetReminderSchema with { CacheControl = … }` (a `Tool` record, a `with` működik) |
| `cache_control` képblokkon | `new ImageBlockParam { Source = …, CacheControl = … }` |
| 5. töréspont → hiba | `AnthropicBadRequestException` |

## A mérés

Minden kísérlet egyedi azonosítót (nonce) kap a prefix legelején, mert a gyorsítótár a tartalomhoz kötődik, és egy korábbi futás bejegyzése különben belezavarna (ezt a 43. leckében láttam). A gondolkodás ki van kapcsolva, mert a gondolkodási beállítás változása is érvényteleníti az üzenetek gyorsítótárát.

- **A. Minimális hossz.** Egyre hosszabb rendszerprompt törésponttal, kétszer elküldve: olvas-e a második kérés? A Haiku 5.5 mellett a kurzus Haiku 4.5-jén is.
- **B. Sorrend és érvénytelenítés.** Három töréspont: az utolsó eszközön (a 4. fejezet három eszköze), a rendszerprompton és a dokumentumot tartalmazó üzenetblokkon. Utána mindig egy apró változás más-más részben.
- **C. Beszélgetés.** Négy kör, a töréspont mindig csak az utolsó felhasználói üzeneten (az előzőről lekerül).
- **D. Képblokk** törésponttal, kétszer.
- **E. Öt töréspont** egy kérésben.

## Kimenet

A második futás. A D rész ott már az első futás gyorsítótárából olvasott, mert a képhez nem tettem nonce-ot. Az első futásban az első kérés 1500 tokent írt, a második 1500-at olvasott.

```text
A. Minimális hossz (rendszerprompt törésponttal, kétszer elküldve: 2. kérés olvas-e?)
   modell             prefix  1. írás  2. olvasás  gyorsítótárazva?
   claude-haiku-5-5      291        0           0  nem
   claude-haiku-5-5      424        0           0  nem
   claude-haiku-5-5      467        0           0  nem
   claude-haiku-5-5      487        0           0  nem
   claude-haiku-5-5      551      538         538  igen
   claude-haiku-5-5      971      958         958  igen
   claude-haiku-5-5     1920     1907        1907  igen
   claude-haiku-4-5     3487        0           0  nem
   claude-haiku-4-5     3904        0           0  nem
   claude-haiku-4-5     4242     4232        4232  igen

B. Sorrend és érvénytelenítés (töréspont az utolsó eszközön, a rendszerprompton és a dokumentum-üzeneten)
   kérés                                             input   írás  olvasás
   1. alap                                              15   7322        0
   2. ugyanaz még egyszer                               15      0     7322
   3. más kérdés (a töréspont után)                     11      0     7322
   4. „Please” a dokumentum elé (üzenet változik)       11   4481     2846
   5. egy szó a rendszerpromptban (careful → precise)   11   5587     1735
   6. egy szó az első eszköz leírásában                 11   7324        0
   7. vissza az eredetihez                              11      0     7322

C. Beszélgetés: a töréspont mindig csak az utolsó felhasználói üzeneten
   kör   input   írás  olvasás
   1         4   4433        0
   2         4    224     4433
   3         4    250     4657
   4         4    214     4907

D. Töréspont képblokkon (prop1.png, kétszer)
   1. kérés: input 21, írás 0, olvasás 1500
   2. kérés: input 21, írás 0, olvasás 1500

E. Öt töréspont egy kérésben
   AnthropicBadRequestException: Status Code: BadRequest {"type":"error","error":{"type":"invalid_request_error","message":"A maximum of 4 blocks with cache_control may be provided. Found 5."},"request_id":"req_011ChPeoSZ8eNAUaUarPTkCv"}

A teljes futás költsége: 2.61 cent
```

## Az eredmény értelmezése

- **A minimális hossz a Haiku 5.5-ön 512 token, a Haiku 4.5-ön 4096.** A gyorsítótárazandó rész (a prefix mínusz a 13 tokenes kérdés) 474 tokennél még nem, 538-nál már bekerült. A Haiku 4.5-ön 3894 tokennél még nem, 4232-nél már igen. Mindkettő egyezik a dokumentált értékkel (512, illetve 4096). A rövidebb prompt hiba nélkül, csendben nem kerül a gyorsítótárba, ahogy a lecke mondja. Ez a kurzus egyik fontos eltérése: a Haiku 5.5-ön egy 600 tokenes rendszerprompt is gyorsítótárazható, a Haiku 4.5-ön csak a 4096 tokennél hosszabb.
- **A tokenizálók eltérnek.** Ugyanarra a szövegre a Haiku 5.5 kb. 2,7, a Haiku 4.5 kb. 3,7 karakterenként számol egy tokent, vagyis az újabb modell kb. 38%-kal több tokent számol. A két küszöb szövegben mérve ezért nem nyolcszoros, hanem kb. 11-szeres különbség: kb. 1400 karakter a Haiku 5.5-ön, kb. 15 000 a Haiku 4.5-ön.
- **A sorrend pontosan látszik az érvénytelenítésen.** A B részből a három rész mérete is kiolvasható: eszközök 1735 token, rendszerprompt 1111, dokumentum 4476.
  - **A töréspont utáni változás nem árt** (3. kérés): más kérdés, ugyanúgy 7322 token olvasás.
  - **Az üzenet változása** (4., „Please”): az eszközök és a rendszerprompt olvasható (2846), az üzenet újra íródik (4481).
  - **A rendszerprompt változása** (5., egyetlen szó): csak az eszközök maradnak (1735), a rendszerprompt és az üzenet újra íródik.
  - **Az eszköz változása** (6., egyetlen szó az első eszköz leírásában): minden újra íródik, mert az eszközök vannak elöl.
  - Ez a „tools → system → messages” sorrend: egy változás mindent érvénytelenít, ami **utána** jön.
- **Egy változat nem írja felül a másikat.** A 7. kérés (vissza az eredetihez) mind a 7322 tokent olvasta. A gyorsítótárban egyszerre több változat él, mindegyik a saját tartalmához kötve.
- **A gyorsítótár üzeneteken átível.** A beszélgetésben minden kör csak az előző kör óta hozzáadott részt írta (kb. 220–250 token: az előző válasz és az új kérdés), az egész korábbi beszélgetést olvasta (4433 → 4657 → 4907). Pedig a töréspont minden körben máshol volt, és az előző kör töréspontja lekerült. A szerver a korábbi blokkhatárokon is keres találatot.
- **A képblokk is gyorsítótárazható:** az első futásban 1500 token írás, utána olvasás. A második futás már az elsőből olvasott.
- **Legfeljebb 4 töréspont.** Az ötödikre 400-as hiba: „A maximum of 4 blocks with cache_control may be provided. Found 5.” Ez nem csendes figyelmen kívül hagyás, hanem elutasítás.

## Amit magammal viszek

- **A töréspont a stabil rész végére kerül:** eszközök vége, rendszerprompt, és beszélgetésnél a legutolsó felhasználói üzenet. Ami gyakran változik, az a töréspont után legyen.
- **Egy változás mindent érvénytelenít, ami utána jön** (eszközök → rendszerprompt → üzenetek). Az eszközlistát és a rendszerpromptot ezért nem érdemes kérésenként módosítani, mert az egész gyorsítótárat elviszi.
- **A minimális hossz modellfüggő:** Haiku 5.5-ön 512, Haiku 4.5-ön 4096 token. Hogy bekerült-e, az csak a `Usage`-ből látszik.
- **Legfeljebb 4 töréspont**, az ötödik 400-as hibát ad.
- **Mérésnél egyedi azonosító kell a prefix elejére**, különben egy korábbi futás gyorsítótára meghamisítja az eredményt.

## Buktatók

- **Az első futásban a Haiku 4.5-ös próba nem érte el a küszöböt.** Tokenszámot becsültem a karakterszámból, a Haiku 5.5 arányával. A régebbi tokenizáló ugyanarra a szövegre kevesebb tokent ad, így a „4200 tokenes” próba valójában 3031 token lett. Hosszabb szöveggel futtattam újra. A B rész a két futásban ±2 tokenre ugyanaz volt; a C részben a válaszok hossza miatt kicsit eltért az írás (pl. 248 vs. 224).
- **A képhez nem tettem nonce-ot,** ezért a második futás D része az első futás bejegyzéséből olvasott. Ez nem hiba, csak az írás az első futás kimenetében látszik.
- **Költség:** a két futás együtt 4,2 cent. Ennek kb. kétharmada a Haiku 4.5-ös próba, mert ott tízszeres az ár.

## Következő lépés

[45. lecke: Prompt caching in action](https://academy.claude.com/courses/building-with-the-claude-api/prompt-caching-in-action)
