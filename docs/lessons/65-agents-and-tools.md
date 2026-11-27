# 65 – Agents and tools

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/agents-and-tools
- **Típus:** elméleti lecke (kb. 3 perc), kód nélkül.
- **Saját kísérlet:** a 4. fejezet absztrakt dátum- és emlékeztető-eszközei egy túlspecializált eszközkészlettel szemben, rögzített órával és kódos ellenőrzéssel: [`code/65-agents-and-tools.cs`](code/65-agents-and-tools.cs) (a `Program.cs`) és az összes futás az eszközhívásokkal JSON-ban: [`code/65-agents-and-tools-results.json`](code/65-agents-and-tools-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

**Az ágens szakít a strukturált workflow-kkal.** A workflow akkor jó, ha pontosan tudjuk a lépéseket. Az ágens akkor, ha nem tudjuk: célt és eszközkészletet kap, és maga találja ki, hogyan kombinálja az eszközöket. Ez a rugalmasság vonzó a változatos, kiszámíthatatlan feladatokra: egyszer megépítjük, elérjük, hogy elfogadhatóan működjön, és sokféle problémára bevethető. Az ára a megbízhatóság és a költség, erről a 67. lecke szól.

**Az ágenst az eszközei teszik.** Az erő abban van, hogy egyszerű eszközöket váratlan módon tud kombinálni. A példa a 4. fejezet három eszköze:

- `get_current_datetime`: az aktuális dátum és idő;
- `add_duration_to_datetime`: időtartam hozzáadása egy dátumhoz;
- `set_reminder`: emlékeztető egy adott időpontra.

Ezekből Claude meglepően összetett kéréseket old meg:

- „Mennyi az idő?” → `get_current_datetime`;
- „Milyen nap lesz 11 nap múlva?” → `get_current_datetime`, majd `add_duration_to_datetime`;
- edzés-emlékeztető jövő szerdára → akár mindhárom eszköz, egymás után;
- „Mikor jár le a 90 napos garanciám?” → Claude felismeri, hogy hiányzik egy adat, és **visszakérdez**, mikor vásároltuk a terméket.

**Az eszközök legyenek absztraktak.** Ez az ágensépítés kulcsa: elég általános eszközök, ne túlspecializáltak. A Claude Code ezt mutatja meg: általános eszközei vannak (`bash`, `read`, `write`, `edit`, `glob`, `grep`), „kód refaktorálása” vagy „függőségek telepítése” eszköze nincs. Ezeket a feladatokat Claude az alapeszközökből rakja össze, így olyan programozási helyzeteket is kezel, amelyekre a fejlesztői előre nem gondoltak.

**Kombinálható eszközök.** Egy közösségimédia-videó ágens eszközei például: `bash` (FFmpeg videófeldolgozáshoz), `generate_image`, `text_to_speech`, `post_media`. Ebből egyszerű workflow is kijön (videó készítése és közzététele), és interaktívabb folyamat is: az ágens előbb egy mintaképet készít, megvárja a felhasználó jóváhagyását, és csak utána készíti el a videót. A felhasználó visszajelzéséhez igazodni egy merev workflow-val nehéz lenne.

## Python → C#

A lecke kód nélküli, de a példája pont a 4. fejezet kódja: a három eszköz (`Tools/DateTimeTools.cs`, `Tools/ReminderTools.cs`) és az eszközciklus (`ClaudeChat.RunConversationAsync`, 27. lecke) változtatás nélkül újrahasznosítható. Az ágens nem új kód: **az eszközciklus maga az ágens**, csak eddig nem így neveztük.

Egy új dolog kellett: **rögzített óra.** A `DateTimeTools` és a `ReminderTools` már a 22. leckétől `TimeProvider`-t kap, így egy saját leszármazottal a „most” mindig 2026-11-27, péntek 10:00 lehet:

```csharp
sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}
```

Így minden válasz kóddal ellenőrizhető: 11 nap múlva 2026-12-08 kedd, jövő szerda 2026-12-02, karácsonyig 28 nap, és így tovább. (A Microsoft `FakeTimeProvider`-e külön NuGet-csomag lett volna; ehhez a feladathoz három sor is elég.)

## A kód lényege

**Két eszközkészlet, ugyanaz a rendszerprompt és ugyanaz a ciklus:**

| Absztrakt (a 4. fejezetből) | Túlspecializált (a lecke négy példájára szabva) |
|---|---|
| `get_current_datetime(date_format)` | `get_current_time()`: csak óra:perc |
| `add_duration_to_datetime(datetime_str, duration, unit)` | `get_weekday_in_days(days)`: csak a hét napja |
| `set_reminder(content, timestamp)` | `set_gym_reminder_next_wednesday(time)` |
| | `get_warranty_expiry(purchase_date, warranty_days)` |

**Nyolc kérés, mindegyik kétszer, mindkét eszközkészlettel (32 ágensfutás):**

- **A lecke négy példája:** idő; „11 nap múlva”; edzés jövő szerda este 6-ra; 90 napos garancia, ahol az első körben vissza kell kérdeznie, a második kör pedig „Tegnap vettem.”.
- **Négy előre nem tervezett kérés:** hány nap van karácsonyig; milyen napra esik jövőre május 14.; emlékeztető a következő 3 hét minden hétfőjén 8-kor; milyen dátum volt 1000 nappal ezelőtt.

Minden kérésnek kódos ellenőrzése van: a válaszszövegben a dátum ISO vagy magyar alakban, illetve a beállított emlékeztetők pontos időpontja.

## Kimenet

```text
A rögzített „most”: 2026-11-27 10:00, péntek. Elvárt: 11 nap múlva 2026-12-08 kedd; jövő szerda 2026-12-02;
garancia 2027-02-24; karácsonyig 28 nap; 2027-05-14 péntek; hétfők 11-30, 12-07, 12-14; 1000 napja 2024-03-02.

=== 11 nap múlva: „Milyen nap lesz 11 nap múlva?” ===
  absztrakt    1. ✔  [get_current_datetime → add_duration_to_datetime]
                  11 nap múlva, 2026. december 8-án, kedden lesz.
  specializált 1. ✔  [get_weekday_in_days]
                  11 nap múlva kedd lesz.

=== 90 napos garancia: „Mikor jár le a 90 napos garanciám?” → „Tegnap vettem.” ===
  absztrakt    1. ✔  [get_current_datetime → add_duration_to_datetime]
                  Hogy kiszámoljam, mikor jár le a garancia, szükségem van a vásárlás dátumára (évvel, hónappal és nappal). …
  specializált 1. ✘  [nincs eszközhívás]
                  Melyik napon vásároltad a terméket? … ⏎ Sajnos nem tudom a mai dátumot, … ezért nem tudom kiszámolni a tegnapi napot. …

=== Karácsonyig: „Hány nap van még karácsonyig?” ===
  absztrakt    1. ✔  [get_current_datetime]
                  Karácsonyig (2026. december 25.) **28 nap** van hátra.
  specializált 1. ✘  [nincs eszközhívás]
                  Ehhez tudnom kell a mai dátumot, a rendszerem ugyanis csak az órát és a percet látja, a napot nem. …

=== Heti emlékeztető: „Emlékeztess a következő 3 hétben minden hétfőn reggel 8-kor, …” ===
  absztrakt    1. ✔  [get_current_datetime → set_reminder → set_reminder → set_reminder]
                  Beállítottam 3 emlékeztetőt, minden hétfő reggel 8:00-kor: 2026. november 30., december 7. és december 14. …
  specializált 1. ✘  [nincs eszközhívás]
                  Sajnos ezt nem tudom beállítani. Nincs olyan eszközöm, amellyel általános vagy ismétlődő emlékeztetőt lehetne létrehozni. …

=== 1000 nappal ezelőtt: „Milyen dátum volt 1000 nappal ezelőtt?” ===
  absztrakt    1. ✔  [get_current_datetime → add_duration_to_datetime]
                  1000 nappal ezelőtt 2024. március 2., szombat volt.
  specializált 2. ✘  [get_weekday_in_days]
                  1000 nappal ezelőtt szombat volt. Pontos dátumot nem tudok megmondani, mert nem férek hozzá a mai naptári dátumhoz, …

=== Összesítés ===
                lecke példái   új kérések  eszközhívás/futás
absztrakt                8/8          8/8                2.0
specializált             6/8          0/8                0.4

Absztrakt eszközök   :   92588 input +   5089 output token, 1.18 cent
Specializált eszközök:   22649 input +   3995 output token, 0.43 cent
```

(Részlet; a két ismétlés mindenhol ugyanazt az eredményt adta. A teljes kimenet az eszközhívások bemenetével és eredményével együtt a JSON-ban van.)

## Az eredmény értelmezése

- **Az absztrakt eszközök mind a 16 futást megoldották, a lecke példáit és az új kéréseket is.** Az eszközláncok pontosan a lecke leírásai szerint alakultak: idő → 1 hívás; „11 nap múlva” → lekérdezés + dátumszámítás; emlékeztető → lekérdezés + `set_reminder`; a heti emlékeztetőnél egy lekérdezés és három `set_reminder`. Az új kérésekhez senki nem írt eszközt, Claude a meglévőkből rakta össze a megoldást.
- **A garanciánál mindkét ágens jól visszakérdezett,** ahogy a lecke ígéri: az első körben egyik sem számolt és egyik sem talált ki dátumot. A „Tegnap vettem.” után viszont csak az absztrakt ágens tudott továbblépni (lekérdezés: 2026-11-27 → `add_duration_to_datetime("2026-11-26", 90)` → 2027-02-24). A specializált `get_warranty_expiry` pont erre a kérésre készült, mégsem használható, mert a „tegnap” értelmezéséhez a mai dátum kellene, és azt a specializált eszközök nem adják meg. A túlspecializált eszköz a saját példáján is elbukott.
- **A specializált eszközkészlet az új kérésekre 0/8-at adott,** és a 16 futásából 9-ben egyetlen eszközt sem hívott (átlag 0,4 hívás/futás). Ez a lecke állítása, számokkal: a specializált eszköz csak azt tudja, amire készült.
- **A specializált ágens soha nem talált ki dátumot.** Minden esetben megmondta, mi hiányzik („az eszközeim csak a pontos időt adják meg, a dátumot nem”), és kérte a mai dátumot. Ez jó ágensviselkedés, a Haiku 5.5 itt megbízható volt. A „11 nap múlva” kérdésre a „kedd” válasza helyes, mert a kérdés a hét napjára vonatkozott.
- **Kombinálás a szűk eszközzel is:** az 1000 napos kérdésnél a specializált ágens egyszer a `get_weekday_in_days(-1000)` hívással megtudta, hogy az a nap szombat volt. Ezt a „hány nap múlva” eszközt senki nem szánta múltbeli napokra, mégis helyes résztválaszt adott vele. A kombinálás ösztöne megvan, csak a szűk eszközből kevés jön ki.
- **Egy figyelmeztető jel:** a „karácsonyig” kérdésnél az absztrakt ágens mindkétszer csak a mai dátumot kérte le, és a 28 napot fejben számolta, pedig az `add_duration_to_datetime` leírása szerint dátumszámításhoz mindig az eszközt kell használni. Az első futásban egyszer ellenőrizte is az eszközzel (`2026-11-27 + 28 nap → 2026-12-25`). Az eredmény helyes volt, de egy nehezebb dátumkülönbségnél (hónapok, szökőév) ez hibát okozhat. Különbségszámító eszköz nincs, ezért a modell vagy fejben számol, vagy próbálgat.
- **Az absztrakt eszközök többe kerültek** (1,18 vs. 0,43 cent). Ennek két oka van: a 4. fejezet eszközleírásai hosszabbak, és az absztrakt ágens ténylegesen dolgozott (átlag 2 eszközhívás), a specializált többnyire feladta. Sikeres futásra vetítve az absztrakt az olcsóbb: 1,18 cent / 16 siker vs. 0,43 cent / 6 siker.

## Amit magammal viszek

- **Az ágens = eszközciklus + jól megválasztott eszközök.** A 27. lecke `RunConversationAsync`-je már ágens volt. Az ágens képességeit az eszközkészlet határozza meg, nem a ciklus.
- **Absztrakt, kombinálható eszközök kellenek,** ne egy-egy felhasználói kérésre szabottak. A jó kérdés: milyen *alapműveletekből* rakható össze a feladatok nagy része? (Claude Code: fájl olvasása, írása, keresés, shell.)
- **Az alapadatot adó eszköz nélkülözhetetlen.** A specializált készletből a mai dátum hiányzott, és emiatt a saját garancia-eszköze is használhatatlan lett. Egy „lekérdező” eszköz (mi a mai dátum, mi van a fájlban) sok más eszközt tesz használhatóvá.
- **A hiányzó eszköz ott látszik, ahol a modell fejben számol.** A karácsonyi kérdésnél egy `days_between(a, b)` eszköz hiányzott. Ha a futásnaplóban fejben számolást látok, érdemes megfontolni egy új alapeszközt.
- **Az ágenst is kódos ellenőrzéssel kell mérni, rögzített környezetben.** A rögzített óra (`TimeProvider`) nélkül a válaszok minden nap mások lennének. A 22. leckében a tesztelhetőség miatt bevezetett `TimeProvider` itt térült meg.
- **Az ellenőrző kódot is ellenőrizni kell** (lásd Buktatók). Két hamis negatív volt, és mindkettő a szigorúbb oldalra tévedt.

## Buktatók

- **Az első futásban két ellenőrzésem túl szigorú volt:**
  - a „Milyen nap lesz 11 nap múlva?” kérdésnél dátumot is elvártam, így a specializált ágens helyes „kedd” válasza hibásnak számított;
  - a garanciánál kérdőjelet kerestem az első válaszban, de az egyik absztrakt futás felszólító módban kérdezett vissza („Írja meg a dátumot…”).
  - Az első futás eredménye ezért 7/8 és 4/8 lett a lecke példáin, a javított ellenőrzéssel újrafuttatva 8/8 és 6/8. Az új kéréseken (8/8 vs. 0/8) nem változott semmi. A javítás a kódban megjegyzésként szerepel.
- **A `const string System` nevű konstans** ütközhet a `System` névtérrel, ezért `SystemPrompt` lett.
- **A `c.Name is "a" or "b"` minta helyes:** a C# `is` mintájában az `or` a mintához tartozik, nem logikai „vagy” a teljes kifejezésre.
- **A két futás összesen kb. 3,3 cent volt** (64 ágensbeszélgetés Haiku 5.5-tel).

## Következő lépés

[66. lecke: Environment inspection](https://academy.claude.com/courses/building-with-the-claude-api/environment-inspection)
