# 59 – Claude Code in action

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/claude-code-in-action
- **Típus:** gyakorlati lecke (kb. 6 perc). A videó mintafájljai a leckéhez nem elérhetők.
- **Kipróbálva:** `/init` a terminálos Claude Code-dal (2.1.332) ebben a repóban.
- **Eredmény:** [`CLAUDE.md`](../../CLAUDE.md) a repó gyökerében. A generált változat kiegészítve a munkaszabályainkkal.
- **Állapot:** ✅ 2026-11-26

## Miről szól

A Claude Code nemcsak kódot ír: a projekt minden szakaszában dolgozik velünk, mint egy újabb mérnök a csapatban, a kezdeti beállítástól a telepítésig és a támogatásig.

**Az `/init` parancs.** Egy projektben ez az első lépés. Claude átnézi a teljes kódbázist: a szerkezetet, a függőségeket, a kódstílust és az architektúrát. Amit megtud, azt egy **`CLAUDE.md`** fájlba írja, és ez a fájl minden későbbi beszélgetésbe automatikusan bekerül kontextusként.

**A `CLAUDE.md` három szinten létezhet:**

- **Project:** a projektben dolgozó összes mérnöké, a git-be kerül;
- **Local:** saját jegyzetek, nem kerül a git-be;
- **User:** az összes projektünkre érvényes.

Az `/init` után kérhetünk kiegészítést, például: `Add "Always use descriptive variable names" to CLAUDE.md`. A `/memory` paranccsal magunk is megnyithatjuk a fájlt.

**A javasolt munkafolyamat.** Claude akkor dolgozik a legjobban, ha erőnk megsokszorozójaként használjuk: minél több kontextust és szerkezetet adunk, annál jobb az eredmény.

1. **Kontextus:** előbb olvastassuk el vele a feladathoz tartozó fájlokat. Ezekből látja a kódolási mintáinkat és a meglévő funkciókat.
2. **Terv:** kérjünk tervet, és mondjuk meg kifejezetten, hogy még ne írjon kódot.
3. **Megvalósítás:** ha jó a terv, valósítsa meg.

**A tesztvezérelt (TDD) változat:** kontextus → Claude kitalálja a teszteseteket → megírja a legfontosabbakat → addig írja és javítja a kódot, amíg minden teszt át nem megy. Ez gyakran robusztusabb kódot ad, mert Claude-nak világos sikerkritériuma van.

**A gyakorlati példa:** egy `document_path_to_markdown` MCP eszköz hozzáadása. A lépések:

1. „Read the math.py and document.py files”;
2. egy részletes terv (függvény, validálás, fájltípus a kiterjesztésből, a meglévő `binary_document_to_markdown` felhasználása, dokumentáció, regisztráció az MCP szerverben, tesztek);
3. „Implement the plan”.

Claude megírja a függvényt, frissíti a fájlokat, megírja és lefuttatja a teszteket.

**További parancsok:**

- `/clear`: törli a beszélgetés előzményét, és újraindítja a kontextust;
- `/init`: átnézi a kódbázist, és megírja a `CLAUDE.md`-t;
- `/memory`: megnyitja a `CLAUDE.md` fájlokat szerkesztésre.

Claude a rutinfeladatokat is el tudja végezni: git commit, tesztek futtatása, függőségek kezelése.

## Nálunk

A mintafájlok hiányában a repónkon próbáltam ki az `/init`-et, a terminálos `claude`-dal, nem interaktív (print) módban:

```powershell
claude -p "/init" --permission-mode acceptEdits --output-format json
```

- **`-p` (print mód):** egyetlen feladat, utána kilép; a kimenet a konzolra megy.
- **`--permission-mode acceptEdits`:** fájlt írhat engedélykérés nélkül. Más parancsot print módban nem tud jóváhagyatni, így azokat nem futtatja.
- **`--output-format json`:** a végén egy JSON-összesítő jön, benne a körök száma, az idő és a tokenhasználat.

**Tiszta környezettel futtattam.** Az asztali app shellje több tucat `CLAUDE_*` és `ANTHROPIC_*` változót örököl (munkamenet-azonosító, üzenetküldő socket, `ANTHROPIC_BASE_URL` és a többi). Ezekkel a gyerek-`claude` az app munkamenetéhez kötődne. Indítás előtt töröltem őket a folyamat környezetéből, így a futás olyan volt, mintha egy új terminálból indult volna, a saját claude.ai-bejelentkezésével.

## Kimenet

**Az összesítő (`--output-format json`, rövidítve):**

```text
subtype        : success
num_turns      : 17
duration_ms    : 54999
total_cost_usd : 0.6033   (listaáron számolt érték, lásd lent)
model          : claude-opus-5-5
input_tokens                : 16
cache_creation_input_tokens : 52545   (1 órás cache)
cache_read_input_tokens     : 378908
output_tokens               : 5357    (ebből 495 thinking)
```

**Claude záró üzenete (magyar összefoglalóban):** megírta a `CLAUDE.md`-t, de nem commitolta. Tartalma:

- mi a repó, és hogy a `docs/README.md` a központ;
- a nyelvi konvenció;
- a build- és futtatási parancsok, három buktatóval;
- a titkok helye;
- az architektúra;
- az API/SDK furcsaságai;
- a leckénkénti munkafolyamat.

Angolul írta, mert Claude-nak szól, de felajánlotta a fordítást. Más ágensek (Cursor, Copilot, Codex, Gemini) konfigurációs fájljait nem találta.

**A generált [`CLAUDE.md`](../../CLAUDE.md) fejezetei:**

- What this repo is;
- Commands;
- Secrets and configuration;
- Architecture;
- Known API/SDK quirks;
- Per-lesson workflow.

Ehhez kézzel hozzáadtam egy **Working rules** részt.

## Az eredmény értelmezése

- **A generált `CLAUDE.md` meglepően pontos, és nem csak a kód szerkezetét írja le.** Ellenőriztem pár állítást, mind stimmelt:
  - a `Program.cs` végén `Console.ReadLine()` van, ezért nem interaktív futásnál bemenetet kell adni neki;
  - a csproj `PathMap`-je a Smart App Control régi kerülőútja, és a SAC 2026-11-23 óta ki van kapcsolva;
  - a kliens `--no-build`-del indítja a szervert, tehát előbb buildelni kell.
  - Ezeket a `docs/README.md`-ből és a kódból rakta össze: a 17 kör nagy része olvasás volt.
- **Leírja a csapdákat is:**
  - a `ClaudeChat.cs` linkelt fájlként két projektben fordul, így a módosítása mindkettőt érinti;
  - egy új válaszblokk-típust fel kell venni a `ToParams`-ba, különben `NotSupportedException` jön;
  - egy új adatfájlhoz csproj-bejegyzés kell.
  - Pont ezek azok, amelyeket egy új munkamenet nehezen találna ki magától.
- **Ami hiányzott, az a kódban nincs benne:** a munkaszabályok, amelyekben a beszélgetésekben állapodtunk meg. Ezek:
  - a PowerShell a kulcs miatt;
  - a kulcsellenőrzés commit előtt;
  - a commit-trailer;
  - a letöltések jóváhagyása.
  - Ezeket a lecke ajánlása szerint utólag adtam hozzá. A kulcsellenőrzés mintáját szándékosan nem írtam bele szó szerint, különben a `CLAUDE.md` minden módosítása kiváltaná a saját ellenőrzését.
- **A modell Opus 5.5 volt,** a terminálos Claude Code alapértelmezése ezzel a fiókkal, nem a kurzus kódjának Haiku 5.5-je.
- **A `total_cost_usd` (0,60 USD) listaáron számolt érték.** claude.ai Pro bejelentkezéssel ez nem kerül külön pénzbe, a Pro keretéből fogy. API-kulccsal ennyi lett volna a számla.
- **A tokenek 88%-a cache-olvasás** (378 908 a 431 469 bemeneti tokenből). A Claude Code a 6. fejezet prompt cachingjét erősen használja: minden kör újraküldi a teljes előzményt, és ennek a nagy része a cache-ből jön.
- **A három `CLAUDE.md` szint közül nálunk a Project jött létre.** User szintű `~\.claude\CLAUDE.md` nincs. Az asztali app ehelyett egy projektenkénti automatikus memóriát használ (`~\.claude\projects\…\memory\`). Ebből tudja a munkamenet például a leckénkénti commit szabályát.

## A munkafolyamat, ahogy a kurzus során csináltuk

A „kontextus → terv → megvalósítás” lépések a kurzus elejétől így mentek, csak kimondatlanul:

| Lecke-lépés | Megfelelője nálunk |
|---|---|
| Kontextus | A lecke elolvasása a böngészőben, az érintett C# fájlok és az SDK XML-dokumentációjának átnézése (például az 53. leckében a `McpServerResourceAttribute`) |
| Terv | A terv a feladatlistában. A döntéseket (letöltés, költséges futás, PATH, gyakorlat választása) rákérdezéssel hagyattuk jóvá |
| Megvalósítás | Kód → build → futtatás → a kimenet alapján javítás (például az 53. leckében a `doc_id` kötés, az 52.-ben a `'`) |
| Ellenőrzés a teszt helyett | Ellenőrző szkriptek (`50-mcpcheck.cs`, `53-resourcecheck.cs`, `55-promptcheck.cs`) és a futás kimenetének összevetése a várt értékekkel |

A TDD-változat nálunk nem jelent meg, mert nincs tesztprojekt. Az ellenőrző szkriptek félúton vannak: világos sikerkritériumot adnak, de nem futnak automatikusan.

## Amit magammal viszek

- **Egy új repóban az `/init` az első lépés,** és utána érdemes kézzel kiegészíteni azzal, ami nem a kódban van: megállapodásokkal, tiltásokkal, munkamenettel.
- **A `CLAUDE.md` a csapat közös tudása is.** Egy új munkamenet vagy egy új kolléga ugyanabból indul.
- **Előbb terv, aztán kód.** A kifejezett „még ne írj kódot” kérés olcsóbb, mint egy rossz irányba elkészült megoldást visszabontani.
- **A print mód (`claude -p`) szkriptelhető,** a JSON-összesítővel együtt. Ez a 9. fejezet ágenseinél és munkafolyamatainál is jól jöhet.

## Buktatók

- **Az asztali app shelljéből indított `claude` örökli az app környezeti változóit.** Tiszta környezet nélkül a gyerekfolyamat az app munkamenetéhez kötődhet. Ezt kerültem el a változók törlésével. Egy saját terminálból indítva ez nem kérdés.
- **A PowerShell `Get-ChildItem env: | … | Remove-Item` egy változónál „nem található” hibát írt.** A törlés közben a felsorolás változott. A futást nem zavarta, de egy szkriptben előbb érdemes listába gyűjteni a neveket, és csak utána törölni.
- **A generált `CLAUDE.md` angol,** a repó többi dokumentációja magyar. Mivel Claude-nak szól, így hagytam.

## Következő lépés

[60. lecke: Adding MCP servers to Claude Code](https://academy.claude.com/courses/building-with-the-claude-api/enhancements-with-mcp-servers)
