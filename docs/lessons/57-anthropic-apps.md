# 57 – Anthropic apps: Claude Code and computer use

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/anthropic-apps
- **Típus:** elméleti, kód nélkül (kb. 2 perc). A 8. fejezet (Anthropic apps) nyitóleckéje.
- **Állapot:** ✅ 2026-11-26

## Miről szól

A fejezet két, az Anthropic által épített alkalmazást mutat be: a **Claude Code**-ot és a **Computer Use**-t. Önmagukban is hasznos eszközök, de a lecke főleg azért veszi őket elő, mert jó példái az **AI-ágenseknek**. Ha értjük, hogyan működnek, megvan az alap a saját ágenseinkhez (9. fejezet).

**A terv három lépés:**

1. **Claude Code:** ágensként működő kódolási asszisztens, amely a terminálban fut;
2. **Computer Use:** eszközkészlet, amellyel Claude asztali alkalmazásokat kezel;
3. **Ágensek:** mitől sikeresek ezek az alkalmazások ágensként.

**Claude Code.** Claude a parancssorban, készen arra, hogy:

- fájlokat szerkesszen és hibákat javítson;
- programozási kérdésekre válaszoljon;
- segítsen a fejlesztési munkafolyamatokban.

A kurzus végigmegy a telepítésen, aztán egy kis mintaprojekten mutatja meg, hogyan dolgozik.

**Computer Use.** Eszközök gyűjteménye, amelyekkel Claude egy teljes asztali környezetet kezel:

- weboldalakat nyit meg és böngészik;
- asztali alkalmazásokat használ;
- grafikus felületen navigál.

Ez sokkal több, mint amit a szöveges interakció lehetővé tesz.

**Miért fontosak az ágensek szempontjából?** Mindkettő ugyanazokat az elveket mutatja:

- eszközök integrálása és használata;
- többlépéses feladatvégrehajtás;
- interakció a környezettel;
- önálló problémamegoldás.

## A mi helyzetünk

- **Az egész kurzust Claude Code-dal csinálom,** a Claude asztali alkalmazás Code fülén. A terminálos változat ugyanaz a motor más felülettel. A 4. fejezet eszközciklusa itt nagyban látszik: fájlolvasás, szerkesztés, parancsfuttatás, újratervezés a kimenet alapján, sok egymás utáni körben.
- **A lecke négy ágenselve a kurzus menetében is megjelent:**
  - **eszközök:** fájlkezelés, PowerShell, git, böngésző;
  - **több lépés:** egy lecke olvasása, kódolása, futtatása, jegyzetelése és commitja;
  - **környezet:** a fordító és a futás kimenete alapján javít (például az 53. leckében a `doc_id` kötés hibája);
  - **önállóság:** a kérdező lépések (letöltés, költséges futás) kivételével.
- **A Computer Use elve is jelen van ebben a munkamenetben.** A leckéket egy beépített böngészőben olvasom, az 51. leckében az MCP Inspector felületén kattintottam, gépeltem és képernyőképet készítettem. Ez böngészőre korlátozott változat, nem a teljes asztal. Az elv ugyanaz: Claude a képernyő és az oldalszerkezet alapján dönt a következő lépésről.
- **A tananyagjegyzékben a 8. fejezet a Claude Code-ról szól** (58–60. lecke: setup, in action, MCP szerverek hozzáadása). Külön Computer Use lecke nem szerepel benne, a 9. fejezet az ágensekről és a munkafolyamatokról szól.
- **A Claude Code már telepítve van és fut,** így az 58. lecke (setup) nálunk főleg összevetés lesz: mit ír a kurzus, és mi van a gépen.

## Amit magammal viszek

- **A Claude Code és a Computer Use alatt ugyanaz az eszközhasználat (tool use) van,** amit a 4. fejezetben megírtunk. A különbség az eszközök számában, a környezetben és abban, hogy a ciklus hosszan, önállóan fut.
- **Ágens = eszközök + több lépés + a környezet visszajelzése + önállóság.** Ez a négy szempont lesz a mérce a 9. fejezetben, amikor munkafolyamat (workflow) és ágens között kell választani.

## Következő lépés

[58. lecke: Claude Code setup](https://academy.claude.com/courses/building-with-the-claude-api/claude-code-setup)
