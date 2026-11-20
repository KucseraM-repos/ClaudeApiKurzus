# 02 – Getting an API key

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/getting-an-api-key
- **Típus:** gyakorlati beállítás, kód nélkül (kb. 1 perc)
- **Állapot:** ✅ 2026-11-16

## Miről szól

API-kulcs létrehozása a Claude Console-ban (https://platform.claude.com):

1. Ellenőrizni kell, hogy van-e kredit a fiókon. Az API-használat **külön számlázódik** a Claude-előfizetéstől (Pro/Max).
2. Az API keys oldalon létre kell hozni egy kulcsot: név, lejárat (a lecke 30 napot javasol) és munkaterület (Default).
3. A teljes kulcsot a Console **csak egyszer** mutatja meg, ezért azonnal el kell menteni.

## Python → C#

| | Python-kurzus | Én (.NET) |
|---|---|---|
| Kulcs tárolása | `.env` fájl a notebook mellett, `.gitignore`-ban | Felhasználói környezeti változó |
| Betöltés | `load_dotenv()` | Nem kell semmi: az `AnthropicClient` magától olvassa az `ANTHROPIC_API_KEY` változót |

Beállítás (a kulcsot én írom be, sehova máshova nem kerül):

```bash
setx ANTHROPIC_API_KEY "a-kulcsom"
```

## Amit magammal viszek

- **A `setx` csak az utána indított folyamatokra hat.** A Visual Studiót és a terminált újra kell indítani, különben a program nem látja a kulcsot. A változókat ugyanis a folyamat indításkor örökli a szülőjétől.
- **A kulcs nem kerül a projektbe**, se `appsettings.json`-ba, se kódba, így gitbe sem kerülhet. Éles ASP.NET Core alkalmazásban a helye: fejlesztéskor `dotnet user-secrets`, élesben környezeti változó vagy Docker secret.
- **A kulcsnak lejárata van.** Ha egyszer csak `401 Unauthorized` jön, először azt érdemes megnézni, nem járt-e le. Új kulcs után újra le kell futtatni a `setx`-et.
