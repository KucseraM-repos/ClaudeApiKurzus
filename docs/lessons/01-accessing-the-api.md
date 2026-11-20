# 01 – Accessing the API

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/accessing-the-api
- **Típus:** elméleti, kód nélkül (kb. 3 perc)
- **Állapot:** ✅ 2026-11-16

## Miről szól

Egy kérés teljes útja attól, hogy a felhasználó beír egy üzenetet, addig, hogy megjelenik a válasz:

1. A felhasználó a kliensben (böngésző, mobil) beír valamit.
2. A kliens **a saját szerverünknek** küldi el, nem közvetlenül az Anthropicnak.
3. A szerver az API-kulccsal együtt továbbítja a kérést a Claude API-nak.
4. A modell tokenekre bontja a szöveget, feldolgozza, és tokenenként generálja a választ.
5. A generálás leáll, ha a modell befejezte, elérte a `max_tokens` korlátot, vagy egy megadott stop szekvenciához ért.
6. A válasz visszamegy a szerveren át a kliensnek.

A kérés kötelező részei: API-kulcs, modell, üzenetek, `max_tokens`. A válasz fontos mezői: maga az üzenet, a `usage` (tokenszámok) és a `stop_reason` (miért állt le).

## Python → C#

| Fogalom | Python | C# (`Anthropic` SDK) |
|---|---|---|
| Válasz tartalma | `message.content` | `message.Content` (blokkok listája) |
| Tokenhasználat | `message.usage` | `message.Usage.InputTokens` / `.OutputTokens` |
| Leállás oka | `message.stop_reason` | `message.StopReason` |

A C# SDK a JSON-mezőket PascalCase tulajdonságokként adja vissza (`stop_reason` → `StopReason`).

## Amit magammal viszek

- **Az API-kulcs mindig a szerveren marad.** Blazor WebAssemblyben, Angularban vagy MAUI-ban soha nem hívom közvetlenül az API-t, mert a kliensből a kulcs kiolvasható. Mindig egy saját ASP.NET Core backend hívja a Claude-ot (Blazor Serveren ez magától így van).
- **A `StopReason` értékét érdemes mindig megnézni.** Ha `max_tokens` a leállás oka, a válasz csonka, és ezt kezelni kell, nem csendben továbbadni.
- **A `Usage` a költség forrása.** Ha logolom (Serilog, strukturált property-kkel), később pontosan látom, melyik hívás mennyibe került.
