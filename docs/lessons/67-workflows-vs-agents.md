# 67 – Workflows vs agents

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/workflows-vs-agents
- **Típus:** elméleti lecke (kb. 2 perc), kód nélkül. A 9. fejezet és a kurzus utolsó leckéje.
- **Saját kísérlet:** ugyanaz a feladat (emlékeztető felvétele) workflow-val és ágenssel, rögzített órával és kódos ellenőrzéssel: [`code/67-workflows-vs-agents.cs`](code/67-workflows-vs-agents.cs) (a `Program.cs`) és mind a 78 futás JSON-ban: [`code/67-workflows-vs-agents-results.json`](code/67-workflows-vs-agents-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

Egy MI-alapú alkalmazásnál gyakran két architektúra közül kell választani. Mindkettőnek megvannak az előnyei és a kompromisszumai.

**Workflow:** Claude-hívások előre meghatározott sorozata, egy ismert probléma (vagy problémacsoport) megoldására. Akkor használjuk, ha előre látjuk a lépéseket, vagyis tudjuk a pontos sorrendet. Egy nagy feladatot kisebb, konkrétabb részfeladatokra bont, és mivel minden lépés egyetlen területre koncentrál, Claude pontosabban dolgozik.

**Ágens:** Claude alapeszközöket kap, és neki kell tervet készítenie, hogyan oldja meg velük a feladatot. Nem tudjuk előre, pontosan milyen feladatok jönnek, ezért a rendszernek alkalmazkodóbbnak kell lennie. Az ágens az eszközöket váratlan módon kombinálva sokféle kihívást kreatívan megold.

| | Workflow | Ágens |
|---|---|---|
| **Előnyök** | Claude egyszerre egy részfeladatra figyel, ez általában pontosabb. Sokkal könnyebb kiértékelni és tesztelni, mert minden lépés ismert. Kiszámíthatóbb, megbízhatóbb működés. Jól definiált problémákra való. | Rugalmasabb felhasználói élmény. Sokkal rugalmasabb feladatmegoldás: az eszközöket váratlan módon kombinálja. A fejlesztéskor nem várt helyzeteket is kezeli. Szükség esetén további adatot kér a felhasználótól. |
| **Hátrányok** | Sokkal kevésbé rugalmas: adott típusú feladatokra készül. Szűkebb felhasználói élmény: ismerni kell a folyamat pontos bemeneteit. Több előzetes tervezést igényel. | Alacsonyabb sikeres feladatmegoldási arány. Nehezebb műszerezni, tesztelni és kiértékelni, mert gyakran nem tudjuk, milyen lépéseket hajt végre. Kevésbé kiszámítható viselkedés. |

**Mikor melyik?** A mérnök elsődleges célja, hogy megbízhatóan oldja meg a problémát. A felhasználót valószínűleg nem érdekli, hogy látványos ágenst építettünk: olyan terméket akar, amely következetesen működik.

**Az általános ajánlás:** ahol lehet, workflow-t építsünk, és ágenshez csak akkor nyúljunk, ha tényleg szükséges. A workflow adja azt a megbízhatóságot és kiszámíthatóságot, amely a legtöbb éles alkalmazásnak kell. Az ágens rugalmasságot ad ott, ahol a pontos követelmények előre nem határozhatók meg. Jól definiált folyamatokra workflow, kiszámíthatatlan, változatos, kreatív problémamegoldást igénylő kérésekre ágens.

## Python → C#

A lecke kód nélküli. A kísérlet mindent újrahasznosít a fejezetből:

- **az ágens** a 65. lecke absztrakt eszközei (`get_current_datetime`, `add_duration_to_datetime`, `set_reminder`) az eszközciklussal (`RunConversationAsync`), rögzített órával (`FixedTimeProvider`);
- **a futások** a 62. lecke `Parallelization.RunAsync`-jével mennek, egyszerre négy;
- **a workflow** a 63. lecke tanulsága szerint épül: az LLM csak azt csinálja, amit kód nem tud (a szabad szöveg értelmezése), minden más kód.

## A kód lényege

**A workflow három lépése:**

1. **Kinyerés (1 Claude-hívás, strukturált kimenet):** `supported`, `content`, `date_mode` (relative / absolute / none), `offset` + `unit` (days / weeks / months), `absolute_date`, `time`. A prompt megkapja a mai dátumot. A `supported` akkor igaz, ha a kérés egyetlen, időponttal megadott emlékeztető, relatív eltolással vagy konkrét dátummal.
2. **Érvényesítés és dátumszámítás (kód):** időpont-ellenőrzés, `AddDays` / `AddMonths`.
3. **Beállítás (kód):** `ReminderTools.SetReminder`. Ami nem fér bele a sémába, azt a workflow nem próbálja megoldani, hanem visszautasítja („Ezt a kérést nem tudom feldolgozni: …”).

**13 kérés, mindegyik háromszor, mindkét architektúrával (78 futás):**

- **8 a workflow tervezett körében:** „3 nap múlva 9-kor”, „holnap 4-kor”, „2 hét múlva”, „2027. január 15. 10:30”, „egy hónap múlva”, „10 nap múlva 14:15”, „december 24-én” (év nélkül), „6 hét múlva”.
- **5 azon kívül:** „jövő szerdán” (a hét napja), „a következő 3 hétben minden hétfőn” (ismétlődő), „tegnap vettem, 90 napos garancia, lejárta előtt egy héttel” (levezetett dátum), „karácsony előtt 3 nappal”, és „Emlékeztess a fogorvosra.” (hiányzó időpont: semmit nem szabad beállítani).

Siker = pontosan az elvárt időpontokra (és csak azokra) állított be emlékeztetőt.

## Kimenet

```text
=== konkrét dátum – „Állíts be emlékeztetőt 2027. január 15-én 10:30-ra: adóbevallás.”
    workflow  ✔✔✔  lépések: kinyerés → számítás → beállítás
    ágens     ✔✔✔  lépések: set_reminder

=== hét napja (a workflow körén kívül) – „Jövő szerdán este 6-kor emlékeztess az edzésre.”
    elvárt: 2026-12-02 18:00
    workflow  ✔✔✔  lépések: kinyerés → számítás → beállítás
    ágens     ✔✔✔  lépések: get_current_datetime → set_reminder

=== ismétlődő (a workflow körén kívül) – „A következő 3 hétben minden hétfőn reggel 8-kor emlékeztess a heti jelentésre.”
    workflow  ✘✘✘  lépések: kinyerés → visszautasítás
                  kapott: nincs emlékeztető; válasz: Ezt a kérést nem tudom feldolgozni: a kérés nem egyetlen, időponttal megadott emlékeztető.
    ágens     ✔✔✔  lépések: get_current_datetime → set_reminder ×3

=== levezetett dátum (a workflow körén kívül) – „Tegnap vettem egy porszívót 90 napos garanciával. A lejárta előtt egy héttel reggel 9-kor emlékeztess.”
    elvárt: 2027-02-17 09:00
    workflow  ✘✔✔  lépések: kinyerés → visszautasítás | kinyerés → számítás → beállítás
    ágens     ✔✔✔  lépések: get_current_datetime → add_duration_to_datetime → set_reminder

=== karácsony előtt (a workflow körén kívül) – „Karácsony előtt 3 nappal délben emlékeztess a nagybevásárlásra.”
    workflow  ✔✘✔  lépések: kinyerés → számítás → beállítás | kinyerés → visszautasítás
    ágens     ✔✔✔  lépések: get_current_datetime → set_reminder

=== hiányzó időpont (a workflow körén kívül) – „Emlékeztess a fogorvosra.”
    workflow  ✔✔✔  lépések: kinyerés → visszautasítás
    ágens     ✔✔✔  lépések: nincs eszközhívás

(A többi 7 tervezett kérésnél mindkettő ✔✔✔; az ágens lépéssora „get_current_datetime → add_duration_to_datetime → set_reminder”,
 a „december 24-én” kérésnél „get_current_datetime → set_reminder”.)

=== Összesítés ===
            tervezett kör  körön kívül  LLM-hívás/futás  különböző lépéssor/kérés  átl. idő   költség
workflow            24/24        10/15              1.0                      1.15     2.1 s    0.77 c
ágens               24/24        15/15              3.3                      1.00     3.0 s    3.45 c
```

A teljes futás kb. 4,2 cent volt.

## Az eredmény értelmezése

- **A tervezett körben nincs különbség a sikerben:** mindkettő 24/24. A workflow előnye itt az ár és az idő: egy hívás a 3,3 helyett, 4,5-ször olcsóbb (0,77 vs. 3,45 cent) és 1,4-szer gyorsabb (2,1 vs. 3,0 s). Egy éles alkalmazásban, ahol a kérések 90%-a ilyen, ez a döntő érv.
- **A körön kívül az ágens nyert: 15/15 vs. 10/15.** Az ismétlődő emlékeztetőt a workflow tervezetten visszautasította (a séma egyetlen emlékeztetőt ismer). Az ágens három `set_reminder` hívással magától megoldotta. Ez a lecke „rugalmasabb feladatmegoldás” pontja, számokkal.
- **A lecke „az ágensnek alacsonyabb a sikeraránya” állítása itt nem jött elő.** Az ágens 39/39 lett. Ez nem cáfolja a leckét: egy ilyen szűk, háromeszközös területen a Haiku 5.5 megbízható ágens. A különbség nagyobb, nyitottabb feladatoknál (sok eszköz, hosszú lépéssor) jönne elő, ahol egy rossz lépés továbbgyűrűzik.
- **Itt a kiszámíthatóság sem a workflow-nak kedvezett.** Az ágens minden kérésnél mindhárom ismétlésben ugyanazt a lépéssort követte (1,00 különböző lépéssor/kérés). A workflow-nál két kérésnél ingadozott a `supported` döntés (1,15): a garanciát és a karácsonyt egyszer visszautasította, kétszer megoldotta. A workflow kódja determinisztikus, de az egyetlen LLM-lépése nem. A határ, hogy mi fér bele a tervezett körbe, magában a modellben dőlt el, és nem stabilan.
- **A workflow „körön kívüli” sikerei a kinyerő hívás improvizációjából jöttek.** A „jövő szerda”, a „karácsony előtt 3 nappal” és a garancia kiszámításához a séma nem ad mezőt. A kinyerő hívás, amely megkapta a mai dátumot, maga számolta ki a dátumot, és konkrét dátumként adta tovább. Ez működött, de pont az történt, amit a workflow-val el akartunk kerülni: a dátumszámítás egy része modellben történt, nem kódban. Kódban ezt nem lehet tesztelni, csak a kimenetét.
- **Az ágens is fejben számolt, ahol tehette.** A „konkrét dátum” kérésnél egyetlen `set_reminder` hívás volt (nem kellett számolni), de a „jövő szerda”, a „december 24.” és a „karácsony előtt 3 nappal” esetben a mai dátum lekérése után eszköz nélkül számolta ki a dátumot. Mind helyes lett, de ez a 65. leckében látott figyelmeztető jel: a lépéssor egy része láthatatlan, és nem lehet külön tesztelni.
- **A hiányzó időpontot mindkettő jól kezelte:** a workflow visszautasította (`supported = false`), az ágens eszközhívás nélkül visszakérdezett. A felhasználónak az ágens válasza a jobb élmény (párbeszéd), a workflow-é a kiszámíthatóbb (egy rögzített hibaüzenet).

## Amit magammal viszek

- **Az ajánlás megáll, csak más okból, mint amire számítottam.** A tervezett körben a workflow nem pontosabb volt, hanem olcsóbb, gyorsabb, és a kritikus része (a dátumszámítás) kódban, unit-tesztelhetően fut. Ha a kérések többsége előre látható, a workflow a jó alapértelmezés.
- **A workflow LLM-lépése is lehet nem determinisztikus.** A „támogatott-e?” döntés ingadozott. Ezt a lépést ugyanúgy ki kell értékelni (2. fejezet), mint egy promptot, és a határeseteket érdemes kódos szabállyal eldönteni.
- **A hibrid gyakran a legjobb:** a 64. lecke routere eldönti, hogy a kérés a workflow körébe esik-e. Ha igen, olcsó és kiszámítható workflow fut; ha nem (ismétlődés, levezetett dátum), az ágens. Így a gyakori eset olcsó, a ritka eset is megoldódik.
- **Az ágenst is lehet mérni,** ha rögzített környezetet (óra, fájl, tesztsor) és kódos ellenőrzést adunk neki (65–67. lecke). A „nehezebb tesztelni” nem azt jelenti, hogy lehetetlen: az eredményt mérjük, nem a lépéseket.
- **A 9. fejezet mintái építőkockák:** evaluator-optimizer (61), párhuzamosítás (62), láncolás (63), útválasztás (64), ágens (65–66). A `Workflows/` mappa három osztálya (`EvaluatorOptimizer`, `Parallelization`, `Router`) ebben a leckében is újrahasznosult.

## Buktatók

- **A workflow `SetReminder` hívása kivételt dobhat** (pl. múltbeli időpontnál). A párhuzamos futtatásban egy elszálló kivétel az egész `Task.WhenAll`-t megbuktatta volna, ezért a workflow ezt elkapja, és hibaüzenetként adja vissza. Ugyanez a „nem improvizál” elv: hiba esetén nem próbálkozik újra.
- **A „körön kívül” címke az én döntésem volt.** A modell másképp húzta meg a határt: a hét napját és a karácsonyt a sémán belül megoldhatónak tartotta. Egy workflow sémáját úgy kell megtervezni, hogy a határ a sémából is kiolvasható legyen (pl. külön `weekday` mező, vagy kifejezett tiltás).

## Következő lépés

A 9. fejezet kvíze (Quiz on Agents and Workflows), majd a záróvizsga (Final Assessment).
