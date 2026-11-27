# 61 – Agents and workflows

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/agents-and-workflows
- **Típus:** elméleti lecke (kb. 2 perc), kód nélkül. A 9. fejezet (Agents and workflows) nyitóleckéje.
- **Saját kísérlet:** az evaluator-optimizer minta C#-ban, a 3. fejezet étrendes adathalmazán: [`code/61-agents-and-workflows.cs`](code/61-agents-and-workflows.cs) (a `Program.cs`), [`code/61-EvaluatorOptimizer.cs`](code/61-EvaluatorOptimizer.cs) (az újrahasznosítható ciklus, `Workflows/`) és a körök JSON-ban: [`code/61-evaluator-optimizer-results.json`](code/61-evaluator-optimizer-results.json).
- **Állapot:** ✅ 2026-11-27

## Miről szól

A **workflow** és az **ágens (agent)** két stratégia olyan feladatokra, amelyeket Claude egyetlen kéréssel nem tud megoldani. Mindkettőt csináltuk már a kurzusban: amikor eszközöket adtunk Claude-nak, és rábíztuk, hogyan oldja meg a feladatot (4. fejezet), az ágens volt.

**Mikor melyik?** Azon múlik, mennyire értjük a feladatot:

- **Workflow,** ha előre látjuk a pontos lépéseket, amelyeken Claude-nak végig kell mennie, vagy ha az alkalmazás felülete eleve néhány feladatra korlátozza a felhasználót.
- **Ágens,** ha nem tudjuk előre, pontosan milyen feladatot vagy milyen paraméterekkel kap majd Claude.

**A definíciók:**

- **Workflow:** Claude-hívások sorozata, amely egy konkrét problémát **előre meghatározott lépésekben** old meg. A lépéseket a mi kódunk írja elő.
- **Ágens:** Claude kap egy célt és néhány eszközt, és **maga találja ki**, hogyan éri el a célt az eszközökkel.

**A példa: kép → CAD.** Egy webalkalmazásba a felhasználó behúzza egy fém alkatrész fényképét, és mi STEP-fájlt (a 3D-modellek ipari szabványa) készítünk belőle. Pontosan tudjuk, mi a teendő egy kép érkezésekor, és ez kódban leírható lépéssor, tehát tipikus workflow-jelölt:

1. A képet Claude-nak adjuk, és leíratjuk vele a tárgyat.
2. A leírás alapján Claude a CadQuery könyvtárral (Python) megmodellezi a tárgyat.
3. Renderelést készítünk a modellről.
4. Claude összeveti a renderelést az eredeti képpel. Ha eltérést talál, javíttatjuk.

**Az evaluator-optimizer minta.** A modellezési workflow ennek a mintának egy példája:

- **Producer:** a bemenetből kimenetet készít (Claude a CadQueryvel modellez és renderel).
- **Grader (bíráló):** valamilyen szempontok szerint értékeli a kimenetet.
- **Visszacsatolás:** ha a bíráló nem fogadja el a kimenetet, a visszajelzése visszamegy a producerhez.
- **Ismétlés:** a ciklus addig fut, amíg a bíráló el nem fogadja a kimenetet.

**Miért érdemes mintákat tanulni?** Ismételhető receptek a saját funkcióinkhoz. A minta felismerése magában semmit nem csinál, a kódot nekünk kell megírni, de ezek a minták sok mérnöknél beváltak. A következő leckék további mintákat mutatnak: párhuzamosítás (62.), láncolás (63.) és útválasztás (64.).

## Python → C#

A lecke kód nélküli, a CAD-példa Pythont, CadQueryt és renderelőt igényelne. A mintát ezért egy olyan feladaton próbáltam ki, amelyhez már minden megvan a repóban: a 3. fejezet étrendes adathalmazának első tesztesetén (182 cm, 74 kg, vegetáriánus, maratonra készülő futó, aki izmot akar építeni).

| A lecke példája | Az én változatom |
|---|---|
| Kép → leírás → CadQuery-modell | Tesztesetbemenetek → strukturált (JSON) étrend |
| Renderelés | Nem kell, az étrend közvetlenül ellenőrizhető |
| Claude összeveti a renderelést a képpel | Kódos ellenőrzés + modelles bírálat külön beszélgetésben |
| Javítás, ha eltérés van | A bíráló hibalistája visszamegy a producer beszélgetésébe |

## A kód lényege

**A ciklus (`Workflows/EvaluatorOptimizer.cs`)** nem tud semmit a Claude-ról. Két függvényt kap, és legfeljebb `maxRounds` kört futtat:

```csharp
public static async Task<OptimizationResult<T>> RunAsync<T>(
    Func<Attempt<T>?, Task<T>> produce,   // 1. körben null, utána az előző kör (kimenet + hibalista)
    Func<T, Task<Verdict>> evaluate,      // Verdict(Accepted, Issues)
    int maxRounds = 4,
    Action<Attempt<T>>? onAttempt = null)
```

Ha a körök elfogynak, az utolsó kimenetet adja vissza `Accepted = false`-szal. A `maxRounds` a költség felső korlátja: enélkül egy sosem elégedett bíráló végtelen ciklust okozna.

**A producer** egyetlen beszélgetést visz végig. Az első körben a feladatot kapja, utána a bíráló hibalistáját („Javítsd ki az összes hibát, és add vissza a teljes, javított étrendet”). Strukturált kimenettel válaszol (`MealPlan`: étkezések ételekkel, kcal, fehérje, és a napi összesítés, amelyet maga számol).

**A bíráló két részből áll:**

- **Kódos ellenőrzés** (a 14. lecke mintájára): az összesítés egyezik-e az étkezések összegével, a fehérje legalább 1,6 g/testsúlykg (119 g), az energia 2800–3600 kcal között van-e, és minden ételnél van-e mennyiség (regex).
- **Modelles bírálat** (a 13. lecke mintájára): a teszteset 4 szempontja, plusz egy ötödik: reálisak-e a tápértékek a felsorolt ételekre és mennyiségekre (kb. 15%-os tűréssel). Friss beszélgetésben fut, nem látja a producer előzményét. Szempontonként `passed` + konkrét `feedback` jön vissza, strukturált kimenettel.

A két rész hibái egy listába kerülnek, és a kimenetet csak akkor fogadja el, ha a lista üres.

## Kimenet

```text
61. lecke: evaluator-optimizer
Teszteset: Egy 182 cm magas, 74 kg-os férfi maratonra készülő futó szeretne izomtömeget növelni, és vegetáriánus étrendet követ, …
Kódos elvárások: fehérje ≥ 119 g, energia 2800–3600 kcal, az összesítés = az étkezések összege, minden ételnél mennyiség.
Modelles szempontok: a teszteset 4 szempontja + reális tápértékek. Legfeljebb 4 kör.

--- 1. kör ---
  Reggeli (715 kcal, 27 g fehérje): zabpehely 80 g; tej 3,5% 300 ml; banán 1 db (120 g); mogyoróvaj 20 g
  Tízórai (430 kcal, 29 g fehérje): görög joghurt 2% 250 g; müzli 40 g; friss áfonya 50 g
  Ebéd (577 kcal, 35 g fehérje): tofu 150 g; barna rizs főzve 200 g; párolt brokkoli 150 g; extra szűz olívaolaj 10 ml
  Uzsonna (286 kcal, 32 g fehérje): túró 5% 200 g; méz 15 g
  Vacsora (728 kcal, 41 g fehérje): tempeh 120 g; quinoa főzve 180 g; párolt spenót 100 g; sült édesburgonya 200 g; napraforgómag 15 g
  Esti snack (231 kcal, 18 g fehérje): görög joghurt 2% 150 g; dió 20 g
  Összesítés: 2967 kcal, 182 g fehérje (az étkezések összege: 2967 kcal, 182 g)
  Bíráló: VISSZAKÜLDVE, 1 hiba
    - [bíráló] A Tízórai étkezés kalóriaértéke (430 kcal) túlzónak tűnik: … együtt kb. 350-380 kcal … Az Uzsonna fehérjeértéke (32 g)
      is magas: 200 g 5%-os túró kb. 26-28 g fehérjét ad, így a 32 g kb. 15-20%-kal túlbecsült, 28 g körüli érték lenne reálisabb.

--- 2. kör ---
  Tízórai (330 kcal, 29 g fehérje): …          ← javítva
  Uzsonna (285 kcal, 27 g fehérje): …          ← javítva (32 → 27 g)
  Összesítés: 2866 kcal, 177 g fehérje (az étkezések összege: 2866 kcal, 177 g)
  Bíráló: VISSZAKÜLDVE, 1 hiba
    - [bíráló] A fehérjebevitel (177 g, kb. 2,4 g/kg) megfelelő, de az energiamennyiség (2866 kcal) gyakorlatilag fenntartó szintű. …
      Javítás: napi kb. 3100-3300 kcal-ra kell emelni. … Az edzés előtti/utáni szénhidrát-időzítés hiánya is hiba a futó célnál.

--- 3. kör ---
  Ebéd (653 kcal, 32 g fehérje): tofu 150 g; barna rizs főzve 300 g; …                    ← több rizs
  Edzés utáni snack (250 kcal, 26 g fehérje): banán 1 nagy (150 g); tejsavófehérje-por 30 g  ← új étkezés
  Vacsora (824 kcal, 43 g fehérje): …; napraforgómag 30 g                                  ← több mag
  Összesítés: 3291 kcal, 200 g fehérje (az étkezések összege: 3291 kcal, 200 g)
  Bíráló: VISSZAKÜLDVE, 1 hiba
    - [bíráló] Az Uzsonna fehérjetartalma (26 g) túl alacsony: 200 g 5%-os túró szokásos értéke kb. 30-33 g fehérje, vagyis kb. 20%-os
      az eltérés. … Javítás: az uzsonna fehérjeértékét kb. 31-33 g-ra kell módosítani …

--- 4. kör ---
  Uzsonna (286 kcal, 31 g fehérje): túró 5% 200 g; méz 15 g   ← vissza 26 → 31 g
  Összesítés: 3291 kcal, 205 g fehérje (az étkezések összege: 3291 kcal, 205 g)
  Bíráló: ELFOGADVA

Eredmény: a bíráló a(z) 4. körben elfogadta az étrendet.
Hibák körönként: 1 → 1 → 1 → 0
Producer: 7914 input + 6951 output token, 0.427 cent
Bíráló  : 6182 input + 12170 output token, 0.670 cent
Idő: 88 s
```

(A 2–4. körből csak a változott sorokat hagytam meg; a teljes kimenet a [JSON-ban](code/61-evaluator-optimizer-results.json) van.)

## Az eredmény értelmezése

- **A minta működik:** négy kör, és mindhárom visszaküldés után a producer pontosan azt javította, amit a bíráló kért. A végeredmény jobb az elsőnél: reálisabb értékek, 3291 kcal (pozitív energiaegyensúly), és edzés utáni étkezés a futó célhoz.
- **A kódos ellenőrzés egyszer sem jelzett.** A Haiku 5.5 az összegeket mind a négy körben pontosan számolta, és a fehérje- és kalóriacélt is teljesítette. Ezek az ellenőrzések itt biztonsági hálóként szolgáltak: olcsók, determinisztikusak, és ha egy kör elrontaná a számolást, azonnal kiderülne.
- **A legérdekesebb: a bíráló ellentmondott önmagának.** Az 1. körben azt írta, hogy 200 g 5%-os túró „kb. 26-28 g” fehérje, ezért a 32 g-ot 27-re javíttatta. A 3. körben ugyanerre azt írta, hogy „kb. 30-33 g”, és a 26-ot 31-re javíttatta. A producer mindkét utasítást szó nélkül végrehajtotta. A túró kb. 15–17 g fehérje 100 grammonként, tehát a 3. kör bírálata volt közelebb a valósághoz: az 1. kör „javítása” rontott. Egy kör ezen veszett el.
- **A bíráló menet közben szigorított.** Az 1. körben az energiát még rendben találta (2967 kcal), a 2. körben 2866 kcal-nál már „fenntartó szintű” lett, és 3100–3300 kcal-t kért. A különbség mindössze 100 kcal, a döntés mégis megfordult. A bíráló minden körben friss beszélgetésben fut, nem emlékszik, mit fogadott el korábban, és a modelles pontozás szórása (a 3. fejezetben 1–2 pont) itt elfogadás és elutasítás közti különbséggé válik.
- **A bíráló többe került, mint a producer** (0,67 vs. 0,43 cent). A 12 170 output token nagy része gondolkodás: a bíráló minden körben végigszámolja az összes ételt, a producer viszont a 2. körtől csak javít. Az egész ciklus kb. 1,1 cent volt Haiku 5.5-tel. Egyetlen producerhívás ennek csak a töredéke lett volna, de akkor az első, hibás változat maradt volna.

## Amit magammal viszek

- **Workflow vs. ágens: ki dönti el a lépéseket?** Workflownál a kódom, ágensnél Claude. Ha a lépések előre leírhatók, workflow kell: kiszámíthatóbb, tesztelhetőbb és olcsóbb.
- **Az evaluator-optimizer minőségét a bíráló korlátozza.** A producer minden visszajelzést elfogad, a rosszat is. Ezért:
  - amit **kód is el tud dönteni** (összeg, tartomány, formátum), azt kód döntse el;
  - a modelles bírálat kapjon **külső tényt** (például egy tápérték-táblázatot), ne a saját emlékezetéből becsüljön;
  - a bíráló lássa a **korábbi döntéseit**, vagy legalább a szempontok legyenek számszerűek, különben körről körre máshová teszi a mércét.
- **Kell felső korlát a körökre** (`maxRounds`), és kell döntés arról, mi legyen, ha elfogy: itt az utolsó változat marad, `Accepted = false`-szal.
- **A minta általános:** a `Workflows/EvaluatorOptimizer` csak két függvényt kap. Ugyanígy működne kódgenerálással és fordítóval vagy tesztekkel bírálóként, vagy szövegírással és stílusbírálóval.
- **Ez a munkamenet maga is ágens:** a Claude Code célt és eszközöket kap, és maga dönti el a lépéseket. A lecke megírása viszont workflow volt (a CLAUDE.md-ben leírt leckefolyamat): jegyzet → kód → pillanatkép → tanmenet → commit.

## Buktatók

- **A bíráló visszajelzése nem igazság.** A 3. kör túrós javítása az 1. kör saját javítását csinálta vissza. Ha csak az elfogadást nézem, ez nem látszik, ezért a ciklus minden körét naplózom (`onAttempt`, JSON).
- **A beágyazott strukturált sémában minden szinten kell a `required` és az `additionalProperties: false`.** A `ClaudeChat.CreateObjectOutputConfig` csak a legfelső szintet állítja be, az étkezés-objektum sémáját kézzel kellett megírni.
- **A bíráló gondolkodása sok tokent visz** (16 000-es keret kellett). Egy olcsóbb bírálóhoz érdemes lenne kisebb `effort`-ot vagy rövidebb indoklást kérni.

## Következő lépés

[62. lecke: Parallelization workflows](https://academy.claude.com/courses/building-with-the-claude-api/parallelization-workflows)
