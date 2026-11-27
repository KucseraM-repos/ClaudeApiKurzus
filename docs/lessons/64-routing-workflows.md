# 64 – Routing workflows

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/routing-workflows
- **Típus:** elméleti lecke (kb. 5 perc), kód nélkül.
- **Saját kísérlet:** a lecke videóforgatókönyv-példája C#-ban: [`code/64-routing-workflows.cs`](code/64-routing-workflows.cs) (a `Program.cs`), [`code/64-Router.cs`](code/64-Router.cs) (az újrahasznosítható router, `Workflows/`) és az összes besorolás, forgatókönyv és bírálat JSON-ban: [`code/64-routing-results.json`](code/64-routing-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

**A probléma: az általános prompt.** Egy közösségimédia-marketing eszköz a felhasználó témájából videóforgatókönyvet ír. A „programozás” és a „szörfözés” egészen más tartalmat kíván: a programozáshoz oktató jellegű, világos magyarázatok és definíciók illenek, a szörfözéshez szórakoztató, az izgalmat és a látványt hangsúlyozó forgatókönyv. Egyetlen általános prompt mindkettőt nem tudja jól kezelni.

**A kategóriák (műfajok)** és mindegyikhez egy saját promptsablon:

- **Szórakoztató:** pörgős, kulturálisan aktuális, trendi nyelvezet.
- **Oktató:** világos, lebilincselő magyarázat hétköznapi példákkal.
- **Vígjáték:** csattanós, váratlan, okos megfigyelésekkel és jó időzítéssel.
- **Személyes vlog:** hiteles, bensőséges, beszélgetős történetmesélés.
- **Értékelés (review):** határozott, tapasztalatra épülő, erősségekkel és gyengeségekkel.
- **Történetmesélés:** magával ragadó, élénk részletekkel és érzelmi kapcsolódással.

Az oktató sablon például ezt kéri: „develop a clear, engaging script that transforms complex information into digestible insights using relatable examples and thought-provoking questions”.

**Az útválasztás két lépése:**

1. **Besorolás:** a témát Claude a megadott műfajok egyikébe sorolja. A lecke promptja:
   ```text
   Categorize the topic of a video into one of the listed categories:
   <topic>Python functions</topic>

   <categories>
   - Educational
   - Entertainment
   ...
   </categories>
   ```
   Claude azt válaszolja: „Educational”.
2. **Specializált feldolgozás:** a kategória alapján kiválasztjuk a promptsablont, és azzal készül a forgatókönyv.

**A felépítés:** a felhasználói bemenet először a **routerhez** kerül, amely egy első Claude-hívással kategóriába sorolja. A kategória alapján a bemenet **pontosan egy** feldolgozó ágba kerül, és minden ágnak saját workflow-ja, promptja vagy eszközei lehetnek. A lényeg: a bemenet nem megy az összes ágba (a 62. lecke párhuzamosításával ellentétben), így minden ág a saját esetére optimalizálható.

**Mikor érdemes?** Ha az alkalmazás sokféle, eltérő kezelést igénylő kérést kap; ha a kategóriák jól definiálhatók; ha Claude megbízhatóan be tudja sorolni a kéréseket; és ha a specializált feldolgozás haszna nagyobb, mint a router többletköltsége. Tipikus felhasználás: ügyfélszolgálati botok, tartalomgenerálók.

## Python → C#

A lecke kód nélküli. C#-ban a router egy osztályozó függvény és egy `kategória → ág` szótár (`Workflows/Router.cs`):

```csharp
Router<string, string> router = new(
    classify: ClassifyAsync,                                   // téma → kategórianév
    routes: genres.ToDictionary(g => g.Key, g => (Func<string, Task<string>>)(topic => WriteAsync(...))),
    fallback: "oktató");                                       // ismeretlen kategória esetén
RoutedResult<string> routed = await router.RouteAsync("Python-függvények");
```

- **A kategórianevek kis- és nagybetűre nem érzékenyek**, és az eredményben a szótár saját kulcsa szerepel, nem az osztályozó írásmódja.
- **Ismeretlen kategóriára** a tartalék ág fut (`UsedFallback = true`), vagy tartalék nélkül kivétel keletkezik.
- **Az ágak bármik lehetnek:** itt csak a prompt más, de lehetne más modell, eszközkészlet, vagy a 61–63. lecke egy teljes lánca vagy ciklusa.
- **A tizenkét téma egymástól független,** ezért a 62. lecke `Parallelization.RunAsync`-jával futnak, egyszerre négy: 80 s alatt, egymás után 314 s lett volna.

## A kód lényege

Tizenkét magyar videótéma, mindegyikhez egy általam elvárt műfaj, a két kétértelmű témánál kettő is elfogadható. Témánként:

1. **Router (enum):** besorolás strukturált kimenettel, ahol a kategória `enum`, háromszor a konzisztencia miatt. Az első besorolás után a `Router` lefuttatja a műfaj specializált ágát.
2. **Router (indoklás + enum):** ugyanaz, de a séma előbb egy-két mondatos indoklást kér, és csak utána a kategóriát. A JSON-t a modell sorban írja, így előbb „gondolkodik”, csak aztán választ.
3. **Sima szöveges besorolás,** ahogy a leckében: pontosan egy kategórianevet ad-e vissza, és ha nem, ki lehet-e nyerni a válaszból.
4. **Általános prompt vs. specializált ág:** ugyanaz a formai kérés (kb. 150 szó, 60 másodperces videó), az egyikben műfaji útmutatás nélkül. Vak páros bírálat **mindkét sorrendben**, és csak az egybehangzó döntés számít győzelemnek, így a bíráló esetleges sorrendi torzítása kiszűrődik.

Mindhárom besoroló változat ugyanazt a promptot kapja, benne a kategórialistával, így csak a kimenet formája különbözik.

## Kimenet

```text
Szörfözés Portugáliában (elvárt: szórakoztató)
  router (enum):            oktató/oktató/oktató ✘
  router (indoklás + enum): személyes vlog/személyes vlog/személyes vlog ✘
  sima szöveges besorolás:  „A videó témája a **személyes vlog** kategóriába sorolható. …” pontos név: ✘, kinyerve: személyes vlog ✘
  bíráló: specializált nyert (specializált=195 szó, általános=139 szó)

Amikor a GPS a tóba vezet (elvárt: vígjáték)
  router (enum):            szórakoztató/szórakoztató/szórakoztató ✘
  router (indoklás + enum): vígjáték/szórakoztató/vígjáték ✔
  sima szöveges besorolás:  „A téma a **vígjáték** kategóriájába sorolható. A GPS-hiba, …” pontos név: ✘, kinyerve: vígjáték ✔
  bíráló: specializált nyert (specializált=144 szó, általános=138 szó)

A Balaton legjobb nyári fesztiváljai (elvárt: szórakoztató)
  router (enum):            szórakoztató/szórakoztató/szórakoztató ✔
  router (indoklás + enum): szórakoztató/szórakoztató/szórakoztató ✔
  sima szöveges besorolás:  „A videó témája ("A Balaton legjobb nyári fesztiváljai") az …” pontos név: ✘, kinyerve: értékelés ✘
  bíráló: általános nyert (specializált=149 szó, általános=185 szó)

Programozók és a hétfő reggel (elvárt: vígjáték)
  router (enum):            szórakoztató/szórakoztató/szórakoztató ✘
  router (indoklás + enum): szórakoztató/vígjáték/szórakoztató ✘
  sima szöveges besorolás:  „A téma a **vígjáték** kategóriába sorolható. A programozók …” pontos név: ✘, kinyerve: vígjáték ✔
  bíráló: specializált nyert (specializált=177 szó, általános=169 szó)

(… a többi 8 témánál az enum-os router mindig jól sorolt, az indokló változat a telefonos értékelést kétszer „személyes vlog”-nak mondta; a teljes kimenet a JSON-ban van.)

=== Összesítés ===
Router (enum):            pontos 9/12, konzisztens (3× ugyanaz) 12/12, mind a 3 besorolás: 27/36
Router (indoklás + enum): pontos 10/12, konzisztens (3× ugyanaz) 9/12, mind a 3 besorolás: 28/36
Sima szöveges besorolás:  pontosan egy kategórianév 0/12, a szövegből kinyerve pontos 10/12
Páros bírálat:            specializált nyert 8, általános nyert 2, döntetlen vagy sorrendfüggő 2
A bíráló 24 döntéséből 12× az első, 12× a második változatot választotta.
Átlagos hossz: specializált 160 szó, általános 148 szó

Router (3× / téma)   :  15756 input +    501 output token, 0.18 cent
Indokló router (3×)  :  20976 input +   3744 output token, 0.40 cent
Sima szöveges router :   1364 input +   2659 output token, 0.15 cent
Specializált ág      :   2306 input +  14715 output token, 0.76 cent
Általános prompt     :   1220 input +  12047 output token, 0.61 cent
Bíráló (2× / téma)   :  40564 input +   4727 output token, 0.64 cent
Egy besorolás a specializált írás költségének kb. 8%-a.
Idő: 80 s (egymás után 314 s lett volna)
```

**Az első futás** (amelyben az enum-os router promptjában még nem volt benne a kategórialista, csak a sémában, és indokló változat sem volt): enum-os router pontos 8/12, konzisztens 9/12; a páros bírálatban a specializált 7-szer, az általános 2-szer nyert, 3 sorrendfüggő. A két futás összesen kb. 5 cent volt.

## Az eredmény értelmezése

- **A router a műfajhatároknál téved, nem a nyilvánvaló eseteknél.** A Python-függvények, a hitelkártya-kamat, az 1956-os menekülés és a robotporszívó a második futásban minden változatnál és minden ismétlésben jó helyre került. A hibák a „vígjáték vs. szórakoztató” és a „szórakoztató vs. vlog vs. oktató” határon jöttek elő (GPS a tóban, programozók hétfőn, szörfözés). A modell csak a kategóriák **nevét** látta, a lecke műfajleírásait („Comedy: sharp, unexpected content…”) nem. Szerintem ez a fő ok, de ezt a változatot nem próbáltam ki.
- **Az enum-os router konzisztensen téved.** Mindhárom ismétlésben ugyanazt mondta (12/12), a három rossz témánál is. Hívásonként kb. 14 output tokennel válaszolt, vagyis egyáltalán nem gondolkodott. A konzisztencia tehát nem jelent helyességet: egy rendszeres hibát az ismétlés nem fog ki.
- **Az „indoklás előbb” séma alig segített:** 27/36 helyett 28/36 helyes besorolás, ez ekkora mintán zaj. A GPS-témát kétszer kijavította, a programozósat csak egyszer, és közben a telefonos értékelést kétszer „személyes vlog”-ra rontotta. Kétszer annyiba került (0,40 vs. 0,18 cent), és kevésbé volt konzisztens (9/12).
- **A sima szöveges besorolás egyszer sem adott puszta kategórianevet (0/12).** Mindig mondatban, félkövér kiemeléssel és indoklással válaszolt, gyakran egy második javaslattal is („Ha inkább tanácsokat ad…, akkor az **oktató**”). A lecke naiv `if (válasz == "Educational")` megoldása itt mind a 12 esetben a tartalék ágra futott volna. Kinyerve (a félkövér rész) 10/12 lett: a két vígjáték-témát jól sorolta, a Balatont viszont „értékelés”-nek mondta („a fesztiválokat összehasonlítja, rangsorolja”). Ez a „legjobb” szó miatt védhető besorolás, és rámutat, hogy az elvárt címkék az én döntéseim.
- **A specializált ág többnyire jobb forgatókönyvet adott:** a páros bírálatban 8 győzelem a 2 ellen, és a két futás együtt 15:4. A bíráló nem részesítette előnyben egyik pozíciót sem (12:12), így a mindkét sorrendű bírálat itt nem szűrt ki torzítást, de ezt csak így lehetett megtudni.
- **A rossz ágra irányított témák is nyertek.** A szörfözés az „oktató” ágon, a GPS és a programozók a „szórakoztató” ágon írt forgatókönyve is legyőzte az általánost. A bíráló indoklásai jellemzően a szerkezetet dicsérik (időkódolt jelenetek, erős nyitás, konkrét részletek). Úgy tűnik, a haszon nagy része abból jön, hogy *bármilyen* konkrét műfaji útmutatás jobb a semminél, és kevésbé abból, hogy éppen a helyes műfaj kerül elő. A specializált forgatókönyvek kicsit hosszabbak is voltak (160 vs. 148 szó), ez kis torzítást okozhat.
- **A router olcsó:** egy besorolás a specializált írás költségének kb. 8%-a (0,005 cent témánként), és a specializált ág csak kb. 25%-kal drágább az általános promptnál. A lecke „haszon > többletköltség” feltétele itt bőven teljesül.

## Amit magammal viszek

- **Router = osztályozó + `kategória → ág` szótár + tartalék ág.** A bemenet pontosan egy ágba megy. Az ágak bármik lehetnek, akár a 61–63. lecke workflow-jai is.
- **Az osztályozó kimenete legyen strukturált (`enum`).** A szabad szöveges besorolás itt egyszer sem volt közvetlenül használható. Ha mégis szöveg jön, kell egy toleráns kinyerés és egy tartalék ág.
- **A kategóriák definícióját is meg kell adni, ne csak a nevét,** főleg ha a kategóriák átfednek (vígjáték ⊂ szórakoztató?). A rossz besorolások mind ilyen határeseteknél voltak.
- **A konzisztencia nem pontosság.** Egy gondolkodás nélküli enum-os router stabilan téved. A routert is ki kell értékelni egy címkézett tesztkészleten (2. fejezet), és a vitatott címkéket (Balaton: szórakoztató vagy értékelés?) tisztázni kell.
- **A páros LLM-bírálat mindkét sorrendben fusson,** és csak az egybehangzó döntés számítson. Itt nem volt sorrendi torzítás, de ezt is csak így lehetett megtudni.
- **A specializált prompt haszna nem feltétlenül a helyes kategóriából jön.** Mielőtt sok ágat építünk, érdemes megmérni, mennyit hoz egyetlen, jól strukturált általános prompt a sok specializált helyett.

## Buktatók

- **A helyi függvények (top-level `Program.cs`) nem terhelhetők túl:** a `ClassifyAsync(topic)` és a `ClassifyAsync(topic, withReasoning)` „already defined” hibát adott. Két külön név kellett.
- **A `Verdict` rekordnév ütközött a 61. lecke `Workflows.Verdict` típusával,** ezért a páros bírálat típusa `PairVerdict` lett.
- **A strukturált kimenetben a mezők sorrendje számít:** a `reasoning` a `category` előtt van, különben az indoklás csak utólagos magyarázat lenne.
- **Az első futás nem volt tiszta összehasonlítás,** mert az enum-os router promptjából hiányzott a kategórialista (csak a sémában volt). A második futásban mindhárom változat ugyanazt a promptot kapta.

## Következő lépés

[65. lecke: Agents and tools](https://academy.claude.com/courses/building-with-the-claude-api/agents-and-tools)
