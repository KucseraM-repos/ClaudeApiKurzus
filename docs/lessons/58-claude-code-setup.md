# 58 – Claude Code setup

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/claude-code-setup
- **Típus:** gyakorlati lecke, kód nélkül (kb. 1 perc): telepítés.
- **Telepítve:** Claude Code 2.1.332 (natív build), `%USERPROFILE%\.local\bin\claude.exe`
- **Állapot:** ✅ 2026-11-26 (bejelentkezve claude.ai-fiókkal, Pro előfizetés)

## Miről szól

A **Claude Code** a terminálban futó kódolási asszisztens. Az eszközei:

- **fájlműveletek:** keresés, olvasás és szerkesztés a projektben;
- **terminál:** parancsok futtatása a beszélgetésből;
- **web:** dokumentáció keresése, kódpéldák letöltése;
- **MCP szerverek:** további eszközök hozzáadása (adatbázisok, API-k, bármilyen szolgáltatás). A lecke ezt emeli ki a legerősebb lehetőségként.

macOS-en, Windowson (natívan vagy WSL-ben) és Linuxon fut.

**A telepítés két lépés:**

1. a Claude Code quickstart 1. lépése szerint telepíteni;
2. elindítani a `claude` paranccsal, és bejelentkezni. Első indításkor a parancs az Anthropic-fiókba való bejelentkezést kéri.

A Claude Code terminál nélkül is használható: a Claude asztali alkalmazás Code fülén (Pro, Max, Ultra, Team vagy Enterprise előfizetéssel). A kurzus további leckéi viszont a `claude` parancsot használják, ezért a lecke azt kéri, hogy a terminálba is telepítsük.

## Nálunk

**A kiinduló helyzet:** a kurzust eddig az asztali app Code fülén csináltuk, a `claude` parancs nem volt a gépen.

**A telepítés a quickstart Windows PowerShell-es módszerével:**

```powershell
irm https://claude.ai/install.ps1 | iex
```

A szkriptet előbb letöltöttem és átnéztem (3189 bájt), csak utána futtattam. A szkript:

- lekéri a legújabb verziószámot a `downloads.claude.ai`-ról;
- letölti a platformhoz tartozó `claude.exe`-t és a verzió manifestjét;
- **SHA256-tal ellenőrzi a binárist** a manifest alapján, eltérésnél törli és leáll;
- lefuttatja a `claude install latest`-et, amely beállítja az indítót és a shell-integrációt;
- végül törli a letöltött ideiglenes fájlt.

**Az eredmény:**

```text
√ Claude Code successfully installed!
  Version: 2.1.332
  Location: %USERPROFILE%\.local\bin\claude.exe
‼ Setup notes:
  ● Native installation exists but %USERPROFILE%\.local\bin is not in your PATH.
```

**A PATH-t kézzel kellett beállítani:** a `%USERPROFILE%\.local\bin` a felhasználói PATH végére került. Utána egy új shellben:

```text
> claude --version
2.1.332 (Claude Code)
```

**Állapotellenőrzés (`claude doctor`, rövidítve):**

```text
Running: native (2.1.332)
Platform: win32-x64
Config install method: native
API connectivity
- API (api.anthropic.com): answered HTTP 200 in 151 ms
- Sign-in (platform.claude.com): answered HTTP 200 in 177 ms
Remote Control
- Not signed in to claude.ai
```

**A bejelentkezés állapota közvetlenül a telepítés után (`claude auth status`):** `"loggedIn": false`. A bejelentkezést a felhasználónak kell elvégeznie, böngészős azonosítással:

```powershell
claude auth login
```

A bejelentkezés után (`claude auth status`, rövidítve):

```text
"loggedIn": true,
"authMethod": "claude.ai",
"subscriptionType": "pro",
"loginExpiresAt": "2026-12-23T21:27:31.800Z"
```

A bejelentkezés claude.ai-fiókkal történt, így a terminálos használat az előfizetést terheli, nem az API-kulcsot. A belépés kb. négy hétig érvényes.

## Az eredmény értelmezése

- **A telepítés ellenőrzött letöltés.** A szkript nem vakon futtat egy letöltött fájlt: a manifest SHA256 értékével veti össze. A `irm … | iex` ettől még azt jelenti, hogy egy távoli szkript fut a gépen. Ezért érdemes előbb letölteni és elolvasni, ahogy itt történt.
- **A natív telepítés a felhasználói profilba kerül** (`~\.local\bin`), rendszergazdai jog nem kell hozzá. A PATH-t viszont ezen a gépen nem állította be, csak figyelmeztetett.
- **A `claude doctor` két furcsaságot mutatott, és mindkettő abból jön, hogy a parancsot az asztali app shelljéből futtattam:**
  - „Auto-updates: disabled (set by env: DISABLE_AUTOUPDATER)”: ezt a változót az asztali app állítja be a saját folyamatainak;
  - a PATH-figyelmeztetés: az app shellje még a beállítás előtti PATH-t örökölte.
  - Egy új Windows-terminálban egyik sem jelentkezik így. A natív telepítés a dokumentáció szerint a háttérben frissül.
- **A `~\.claude` mappát az asztali app és a terminálos CLI közösen használja.** A `claude auth status` szerint a projektek és a beállítások ugyanott vannak. A bejelentkezés viszont külön: az asztali app bejelentkezése nem jelenti, hogy a CLI is be van jelentkezve.

## Amit magammal viszek

- **A Claude Code ugyanaz a motor terminálban és az asztali appban,** csak a felület más. A kurzus parancssoros példái (`claude`, `claude mcp …`) mostantól a gépen is kipróbálhatók.
- **Bármilyen `irm … | iex` vagy `curl … | bash` telepítő előtt érdemes letölteni és elolvasni a szkriptet.** Ez rövid, és kiderül belőle, honnan tölt le, mit ellenőriz és hová telepít.
- **Telepítés után a `claude doctor` gyors állapotképet ad:** verzió, telepítési mód, hálózati elérés, bejelentkezés.

## Buktatók

- **Ha az `ANTHROPIC_API_KEY` környezeti változó be van állítva** (nálunk a kurzus miatt be van), a Claude Code első indításkor megkérdezi, használja-e. Ha igen, a használat az API-kulcs számlájára megy, nem az előfizetésre. Előfizetéses használathoz ezt a kérdést el kell utasítani, és claude.ai-fiókkal kell bejelentkezni.
- **A PATH-módosítás csak az újonnan indított terminálokra hat.** A már futó terminál, és az asztali app saját shellje is, a régi PATH-t látja, ott a `claude` csak a teljes elérési úttal fut (`~\.local\bin\claude.exe`).
- **A natív telepítő ezen a gépen nem tette fel a PATH-ra a mappát,** csak kiírta, hogyan kell. A quickstart „Fix your PATH” része foglalkozik ezzel.

## Következő lépés

[59. lecke: Claude Code in action](https://academy.claude.com/courses/building-with-the-claude-api/claude-code-in-action)
