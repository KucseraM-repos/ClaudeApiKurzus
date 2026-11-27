# 63 – Chaining workflows

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/chaining-workflows
- **Típus:** elméleti lecke (kb. 3 perc), kód nélkül.
- **Saját kísérlet:** a lecke „hosszú prompt problémája” mérhető megkötésekkel, egy magyar szakcikken: [`code/63-chaining-workflows.cs`](code/63-chaining-workflows.cs) (a `Program.cs`) és az összes cikk a hibalistákkal JSON-ban: [`code/63-chaining-results.json`](code/63-chaining-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

**A láncolás (chaining)** egy nagy, összetett feladatot kisebb, egymás után következő részfeladatokra bont. Minden lépés egy dologra koncentrál, és az előző lépés eredményére épít. Elsőre magától értetődőnek tűnik, de az egyik leghasznosabb minta, főleg akkor, ha Claude egy összetett feladatot vagy hosszú promptot nem tud konzisztensen teljesíteni.

**A példa: közösségimédia-marketing eszköz,** amely automatikusan készít és tesz közzé videókat:

1. Kapcsolódó trendi témák keresése a Twitteren.
2. A legérdekesebb téma kiválasztása (Claude).
3. A téma kutatása (Claude).
4. Rövid videó forgatókönyvének megírása (Claude).
5. Videó készítése MI-avatárral és szövegfelolvasással.
6. A videó közzététele.

**Miért nem egyetlen nagy prompt?** A fókusz miatt: ha Claude egyszerre egy feladatot kap, azt jól tudja megcsinálni, nem kell egyszerre sok követelményt mérlegelnie. A láncolás előnyei:

- a nagy feladat kisebb, **nem párhuzamosítható** részekre bomlik (a 62. lecke ágaival ellentétben itt minden lépés az előzőre vár);
- a lépések között **nem LLM-es feldolgozás** is lehet (kód, API-hívás, ellenőrzés);
- Claude mindig a feladat egyetlen aspektusára figyel.

**A hosszú prompt probléma.** Egy szakcikknél sok megkötést adunk meg: ne említse, hogy MI írta; ne legyen benne emoji; kerülje a közhelyes, túl laza fogalmazást; szakmai, technikai hangnemben szóljon. Claude ennek ellenére megsérthet néhány szabályt.

**A megoldás: két lépés.**

1. Elküldjük az eredeti promptot, és elfogadjuk, hogy az első eredmény nem lesz tökéletes.
2. Egy második kérés kifejezetten a hibák javítására koncentrál: megkapja az előbb megírt cikket és célzott javítási utasításokat. A lecke példája szerint:
   1. keresd meg azokat a helyeket, ahol a szöveg MI-ként azonosítja a szerzőt, és töröld őket;
   2. keresd meg és töröld az összes emojit;
   3. a kínos fogalmazást cseréld olyanra, amilyet egy műszaki író írna.

Ez azért működik, mert a második lépésben Claude csak a javításra figyel, nem kell egyszerre tartalmat alkotnia és megkötéseket betartania.

**Mikor érdemes?** Összetett, sok követelményű feladatnál; ha Claude egy hosszú promptban rendszeresen figyelmen kívül hagy egyes megkötéseket; ha a lépések között ellenőrizni vagy feldolgozni kell a kimenetet; és ha minden lépést fókuszáltan és kezelhetően akarunk tartani.

## Python → C#

A lecke kód nélküli. A láncolás C#-ban egyszerűen egymás utáni `await`: az egyik hívás kimenete a következő promptjába kerül. Ehhez nem kellett új osztály a `Workflows/` mappába, mert egy általános „lánc” absztrakció nem adna hozzá semmit. Az érdemi rész a lépések *között* van: itt a kódos ellenőrzés.

## A kód lényege

**A feladat:** rövid magyar szakcikk öt műszaki témáról (hőszivattyú, SSD vs. HDD, git rebase, adatbázis-indexek, TLS-kézfogás), két ismétlésben, tíz megkötéssel. Minden megkötés kóddal ellenőrizhető (a 14. lecke mintájára):

| Megkötés | Ellenőrzés |
|---|---|
| Nem utal MI-szerzőre; nincs emoji, felkiáltójel, félkövér/dőlt kiemelés | regex, illetve Unicode-kategória (`OtherSymbol`) |
| Nincs felsorolás, minden folyó szöveg | sor eleji `-`, `*`, `1.` |
| 1 főcím és pontosan 3 alcím | `#` és `##` sorok száma |
| 280–350 szó | szavak száma, a `#` jelek nélkül |
| Bekezdésenként legfeljebb 3 mondat | mondathatár: `.`, `!`, `?` után nagybetű |
| 10 tiltott kifejezés („kulcsfontosságú”, „számos”, „elengedhetetlen” …) | töredékes, kisbetűs egyezés |

**Témánként három eredmény:**

- **1. lépés:** egyetlen hosszú prompt, benne az összes megkötéssel.
- **2B:** a vázlat a lecke mintájú általános javítási lépéssorral, mind a nyolc javítási lépéssel, akár hibás a vázlat, akár nem.
- **2C:** kódos feldolgozás a két lépés között. A kód ellenőrzi a vázlatot, és a második lépés csak a ténylegesen talált hibákat kapja meg, konkrétan („a 3. bekezdés 7 mondatból áll, legfeljebb 3 lehet”, „a cikk 251 szó, 280–350 kell”), azzal az utasítással, hogy minden mást hagyjon változatlanul. Hibátlan vázlatnál a 2. lépés elmarad.

## Kimenet

```text
=== 1. ismétlés ===
  Hogyan működik a hőszivattyú?                1:  1 (235 szó)   2B:  1 (268 szó)   2C:  0 (319 szó)
    Az 1. lépés hibái:
      - hossz: a cikk 235 szó; 280–350 szó kell.
    2B után megmaradt vagy új hibák:
      - hossz: a cikk 268 szó; 280–350 szó kell.
    2C után megmaradt vagy új hibák:
  Az SSD és a HDD közti különbségek            1:  0 (280 szó)   2B:  0 (280 szó)   2C:  0 (280 szó)
  Mire jó a git rebase, és mikor kerüljük?     1:  1 (251 szó)   2B:  1 (280 szó)   2C:  0 (309 szó)
  Az indexek szerepe a relációs adatbázisokban 1:  0 (295 szó)   2B:  1 (291 szó)   2C:  0 (295 szó)
  A HTTPS és a TLS-kézfogás működése           1:  3 (276 szó)   2B:  2 (284 szó)   2C:  0 (322 szó)

=== 2. ismétlés ===
  Hogyan működik a hőszivattyú?                1:  0 (294 szó)   2B:  0 (295 szó)   2C:  0 (294 szó)
  Az SSD és a HDD közti különbségek            1:  3 (272 szó)   2B:  1 (288 szó)   2C:  1 (285 szó)
  Mire jó a git rebase, és mikor kerüljük?     1:  0 (291 szó)   2B:  1 (297 szó)   2C:  0 (291 szó)
  Az indexek szerepe a relációs adatbázisokban 1:  1 (297 szó)   2B:  2 (269 szó)   2C:  0 (297 szó)
  A HTTPS és a TLS-kézfogás működése           1:  0 (296 szó)   2B:  1 (262 szó)   2C:  0 (296 szó)

=== Összesítés ===
      hibátlan cikk  összes hiba
1              5/10            9
2B             2/10           10
2C             9/10            1

Hibák típusonként (1 / 2B / 2C):
  bekezdéshossz            4 /   6 /   1
  címek                    1 /   1 /   0
  hossz                    4 /   3 /   0

1. lépés (író) :   5504 input +  43462 output token, 2.23 cent
2B (általános) :  14908 input +  43133 output token, 2.31 cent
2C (célzott)   :   7835 input +  15025 output token, 0.83 cent
2C lépés lefutott: 5/10 cikknél (hibátlan vázlatnál elmarad).
```

A teljes futás 25 Haiku 5.5-hívás volt, kb. 5,4 cent.

## Az eredmény értelmezése

- **A lecke példái nem jöttek elő.** Tíz cikkben egyszer sem volt emoji, MI-szerzőség, felkiáltójel, kiemelés, felsorolás vagy tiltott kifejezés. A Haiku 5.5 a tiltásokat betartja, így a lecke motiváló példája (emoji, „ezt egy MI írta”) egy mai modellnél már nem jellemző hiba.
- **A számolós megkötéseket viszont rendszeresen megszegte:** szószám (4×), mondat/bekezdés (4×), alcímek száma (1×). A tíz vázlatból öt volt hibátlan. A modell nem számol, hanem becsül: a 235 szavas cikk „rövid szakcikknek” elfogadhatónak tűnt neki.
- **A lecke általános javító lépése (2B) összességében rontott:** 9 hibából 10 lett, a hibátlan cikkek száma 5-ről 2-re esett. Az öt hibátlan vázlatból hármat elrontott, mert az általános utasításra („ellenőrizd…, ha kell, javítsd”) a teljes cikket átírta, és közben új hosszú bekezdést vagy rövidebb szöveget csinált (pl. a 2. ismétlés TLS-cikke 296 szóról 262-re rövidült). A valódi hibákat is csak részben javította: a TLS-cikkben a hiányzó 3. alcím és a 4 mondatos bekezdés megmaradt.
- **A célzott javítás (2C) 9/10-et ért el,** és harmadannyiba került, mint a 2B (0,83 vs. 2,31 cent). Három oka van:
  - **csak az fut le, aminek kell:** az 5 hibátlan vázlatot a kód átengedte, nem nyúlt hozzájuk;
  - **a javító pontosan tudja, mi a hiba és hol** („251 szó, 280–350 kell”), nem neki kell megkeresnie;
  - **a hibás vázlatoknál a javítás kicsi maradt:** a többi részt változatlanul hagyta.
- **A maradék egy hibánál látszik a kódos ellenőrzés korlátja.** Az SSD-cikk 7 mondatos bekezdését a 2C úgy „javította”, hogy a mondatokat három hosszú, vesszőkkel összefűzött mondattá olvasztotta. A szabály így formailag teljesült, csak az olvashatóság romlott. Egy másik bekezdés viszont 4 mondatos maradt. A szöveg tartalmi hibáját („a HDD literenként olcsóbb”, gigabájtonként helyett) egyik ellenőrzés sem vette észre, mert ez már a vázlatban is benne volt. A kód csak azt látja, amit mér.

## Amit magammal viszek

- **A láncolás = egymás utáni `await`, és a lépések közti kód adja az erejét.** A lecke „opcionálisan nem LLM-es feldolgozás” pontja a mérés szerint a legfontosabb rész: a kódos ellenőrzés mondja meg, kell-e egyáltalán második lépés, és pontosan mit kell javítani.
- **Az általános „nézd át és javítsd” lépés veszélyes.** Ha a javító nem tudja, mi a hiba, mindent átír, és új hibát csinál. Ezért: konkrét hibalista, és az utasítás, hogy a többit hagyja változatlanul.
- **Ami mérhető, azt kód mérje.** A modell a tiltásokat betartja, a számolást (szószám, mondatszám, címek száma) nem. Ezekre a megkötésekre a kód a megbízható ellenőrző, a modell csak a javító.
- **A kódos szabály kijátszható.** A mondatszám-korlátot a modell hosszabb mondatokkal teljesítette. Ahol a szabály egy minőségi célt helyettesít (olvasható, rövid bekezdések), ott a kód mellé modelles bírálat is kell (61. lecke).
- **Láncolás vs. evaluator-optimizer (61.):** itt egyetlen célzott javítási kör volt, ciklus nélkül. Az egy megmaradt hibára egy második kör (vagyis a 61. lecke ciklusa) valószínűleg megoldást adott volna. A két minta jól összerakható: lánc, amelynek az utolsó lépése egy kódos bírálóval futó ciklus.

## Buktatók

- **Az `AI|MI` regexnek kis- és nagybetűre érzékenynek kell lennie** (`(?-i:\b(AI|MI)\b)`), különben a magyar „mi” kérdőszó is egyezne, és minden cikk „MI-szerzőség” hibát kapna.
- **A magyar mondathatár-felismerés közelítés:** `.`, `!`, `?` vagy `…` után szóköz és nagybetű (ékezetes is). A „pl.” vagy a „7200 fordulat/perc.” jellegű esetek nem okoztak gondot, de egy rövidítés utáni nagybetűs név hamis mondathatárt adna.
- **A javító lépés kimenete is a modell szövege,** ezért az „Íme a javított cikk:” jellegű előszó is megsértené a szabályokat. A „Csak a javított cikket add vissza, megjegyzés nélkül” utasítás mind a 15 javításnál működött.

## Következő lépés

[64. lecke: Routing workflows](https://academy.claude.com/courses/building-with-the-claude-api/routing-workflows)
