# 22 – Tool functions

- **Lecke:** https://academy.claude.com/courses/building-with-the-claude-api/tool-functions
- **Típus:** kódos lecke (kb. 7 perc), modellhívás nélkül.
- **Alkalmazás:** [`ClaudeApiKurzus`](../..) (console, .NET 10)
- **Az eszköz:** [`Tools/DateTimeTools.cs`](../../ClaudeApiKurzus/Tools/DateTimeTools.cs), pillanatkép: [`code/22-DateTimeTools.cs`](code/22-DateTimeTools.cs)
- **A lecke kódja:** [`code/22-tool-functions.cs`](code/22-tool-functions.cs)
- **Állapot:** ✅ 2026-11-20

## Miről szól

Az **eszközfüggvény** egy sima függvény, amit a mi kódunk futtat le, amikor a modell úgy dönt, hogy extra adatra van szüksége. Ha a felhasználó azt kérdezi, hány óra van, a modell az időt lekérő eszközt kéri.

Bevált gyakorlatok:

- **Beszédes nevek:** a függvény és a paraméterek neve is mondja meg, mire valók.
- **Bemenet-validálás:** ha egy kötelező paraméter üres vagy érvénytelen, dobjunk hibát.
- **Érthető hibaüzenet:** a modell látja a hibaüzenetet, és javított paraméterrel újrapróbálkozhat. Egy „A hely nem lehet üres” üzenet után valószínűleg kitölti a helyet.

Az első eszköz a Python-kurzusban:

```python
def get_current_datetime(date_format="%Y-%m-%d %H:%M:%S"):
    if not date_format:
        raise ValueError("date_format cannot be empty")
    return datetime.now().strftime(date_format)
```

A következő lépés a JSON-séma (23. lecke), utána a modellhez kötés.

## Python → C#

| Python-lecke | Nálam | Miért |
|---|---|---|
| Szabad függvény | `DateTimeTools` osztály, a függőségei konstruktorban | DI-barát, és a 28. leckében ide jön a dátumhoz adás is |
| `datetime.now()` | `TimeProvider.GetUtcNow()` | Tesztben rögzíthető idő (a 21. lecke terve) |
| Helyi idő a gép beállítása szerint | `TimeZoneInfo.ConvertTime(..., Europe/Budapest)` | A szerver időzónájától független, és kezeli a nyári időszámítást |
| `strftime` formátum (`%Y-%m-%d`) | .NET egyéni formátum (`yyyy-MM-dd`) | A .NET a `%`-ot másképp értelmezi, lásd lent |
| Csak üres formátumot ellenőriz | Üres, strftime-szerű (`%`) és érvénytelen formátumot is | A `%` csendben rossz eredményt adna, az a legrosszabb hiba |
| `ValueError` | `ArgumentException`, magyar üzenettel, a `date_format` névvel | A modell ezt a nevet fogja ismerni a sémából |
| Angol kimenet | `hu-HU` kultúra: „péntek”, „november” | A modell a „jövő csütörtököt” a mai nap nevéből értelmezi |

## A kód lényege

```csharp
public sealed class DateTimeTools(TimeProvider timeProvider, TimeZoneInfo timeZone, CultureInfo culture)
{
    public const string DefaultDateFormat = "yyyy-MM-dd HH:mm:ss";

    public string GetCurrentDateTime(string dateFormat = DefaultDateFormat)
    {
        if (string.IsNullOrWhiteSpace(dateFormat))
            throw new ArgumentException("A date_format nem lehet üres. Adj meg egy .NET dátumformátumot, például: yyyy-MM-dd HH:mm:ss.");

        // A strftime-ra jellemző % jel .NET-ben mást jelent, és csendben rossz kimenetet adna.
        if (dateFormat.Contains('%'))
            throw new ArgumentException($"A date_format ({dateFormat}) Python strftime formátumnak tűnik. .NET egyéni formátum kell, például: yyyy-MM-dd HH:mm:ss.");

        DateTimeOffset now = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone);

        try
        {
            return now.ToString(dateFormat, culture);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException($"Érvénytelen date_format: {dateFormat}. {ex.Message}", ex);
        }
    }
}
```

## Kimenet

```
=== Rendszeróra, Europe/Budapest ===
yyyy-MM-dd HH:mm:ss        → 2026-11-20 20:12:00
HH:mm                      → 20:12
dddd                       → péntek
yyyy. MMMM d., dddd        → 2026. november 20., péntek
yyyy-MM-ddTHH:mm:sszzz     → 2026-11-20T20:12:00+01:00

=== Hibás bemenetek: ezt az üzenetet látja majd a modell ===
"" → A date_format nem lehet üres. Adj meg egy .NET dátumformátumot, például: yyyy-MM-dd HH:mm:ss.
"%Y-%m-%d %H:%M" → A date_format (%Y-%m-%d %H:%M) Python strftime formátumnak tűnik. [...]

=== Rögzített idő (így lesz tesztelhető) ===
UTC 2027-03-27 09:00 → 2027-03-27 10:00 +01:00, szombat
UTC 2027-03-28 09:00 → 2027-03-28 11:00 +02:00, vasárnap
```

## Az eredmény értelmezése

- **A strftime-formátum .NET-ben csendben elromlik.** Validálás nélkül a `%Y-%m-%d %H:%M` hiba nélkül ezt adja: `Y-11-20 20:11`. Az évszám helyén egy `Y` betű áll, a többi rész jónak tűnik. A modell a Python-világból jól ismeri a strftime-ot, ezért ez valós kockázat. A hibaüzenet megmondja neki, mit küldjön helyette.
- **Az óraátállítást a `TimeZoneInfo` kezeli.** Ugyanaz az UTC 09:00 március 27-én helyi idő szerint 10:00 (+01:00), 28-án 11:00 (+02:00). A `TimeProvider` miatt ezt rögzített idővel is ki lehet próbálni, a rendszeróra nélkül.
- **A hibaüzenet a modellnek szól.** Az `ArgumentException` alapból a C#-os paraméternevet (`Parameter 'dateFormat'`) írja az üzenet végére. A modell viszont a sémából a `date_format` nevet fogja ismerni, ezért a paraméternevet kihagytam, és az üzenetben a `date_format` szerepel.

## Amit magammal viszek

- **Az eszköz hibaüzenete a prompt része.** Úgy kell megírni, mint egy utasítást: mi a hiba, és mi lenne a helyes érték. A modell ebből javít.
- **A csendes hiba rosszabb a kivételnél.** A validálás legfontosabb célja nem az üres string, hanem az, ami hiba nélkül rossz eredményt adna.
- **A platform különbségei az eszköz szerződésébe tartoznak.** Ha az eszköz .NET-formátumot vár, azt a sémában és a hibaüzenetben is ki kell mondani (23. lecke).
- **Az idő absztrakciója már az első eszköznél megéri.** A `TimeProvider` és az időzóna nélkül az eszköz eredménye a szerver órájától és beállításától függene, és nem lehetne tesztelni.

## Buktatók

- **`ArgumentException` paraméternévvel:** a modellnek félrevezető `(Parameter 'dateFormat')` kerülne az üzenetbe. Javítva, lásd fent.
- **Smart App Control:** ezúttal nem tiltott le semmit.

## Következő lépés

[23. lecke: Tool schemas](https://academy.claude.com/courses/building-with-the-claude-api/tool-schemas).
