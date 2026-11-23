using System.Globalization;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace ClaudeApiKurzus.Tools;

/// <summary>
/// Dátum- és időeszközök a modell számára. Az időt a <see cref="TimeProvider"/> adja,
/// így tesztben rögzíthető; a kimenet mindig a megadott időzóna helyi ideje.
/// </summary>
/// <param name="timeProvider">Az idő forrása; élesben <see cref="TimeProvider.System"/>.</param>
/// <param name="timeZone">Az időzóna, amelyben a modell az időt látja (nálunk Europe/Budapest).</param>
/// <param name="culture">A formázás kultúrája; a hét napjának és a hónapnak a nevét is ez adja.</param>
public sealed class DateTimeTools(TimeProvider timeProvider, TimeZoneInfo timeZone, CultureInfo culture)
{
    /// <summary>Az alapértelmezett formátum: 2026-11-20 14:30:25.</summary>
    public const string DefaultDateFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>Budapesti idő, magyar formázással, a rendszeróra alapján.</summary>
    public static DateTimeTools CreateDefault() => new(
        TimeProvider.System,
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"),
        CultureInfo.GetCultureInfo("hu-HU"));

    /// <summary>
    /// A <see cref="GetCurrentDateTime"/> eszköz sémája a modell számára. A név és a paraméternév a wire-formátumé
    /// (snake_case), a leírás a modellnek szóló utasítás: mit csinál, mikor használja, mit ad vissza.
    /// </summary>
    public static Tool GetCurrentDateTimeSchema { get; } = new()
    {
        Name = "get_current_datetime",
        Description =
            "Visszaadja az aktuális dátumot és időt budapesti helyi idő szerint (Europe/Budapest, a nyári időszámítással együtt), a megadott formátumban. " +
            "Akkor használd, ha a válaszhoz tudni kell a mai dátumot, a pontos időt vagy a hét napját, például relatív időpontok („holnap”, „jövő csütörtök”) értelmezéséhez. " +
            "A mai dátumot magadtól nem ismered, ezért ilyenkor mindig ezt az eszközt hívd, ne becsülj. " +
            "Az eredmény egy formázott szöveg, például „2026-11-20 14:30:25”; a hét napjának és a hónapnak a neve magyarul jelenik meg.",
        InputSchema = new()
        {
            Properties = new Dictionary<string, JsonElement>
            {
                ["date_format"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description =
                        ".NET egyéni dátumformátum, nem Python strftime: a % jel nem használható. " +
                        "Példák: yyyy-MM-dd HH:mm:ss (alapértelmezett), HH:mm (óra és perc), dddd (a hét napja), " +
                        "yyyy-MM-ddTHH:mm:sszzz (ISO 8601 az időzóna-eltolással).",
                    @default = DefaultDateFormat,
                }),
            },
            // Nincs kötelező paraméter: formátum nélkül az alapértelmezettet használjuk.
            Required = [],
        },
    };

    /// <summary>
    /// Visszaadja az aktuális helyi dátumot és időt a kért formátumban.
    /// </summary>
    /// <param name="dateFormat">
    /// .NET egyéni dátumformátum (pl. <c>yyyy-MM-dd HH:mm:ss</c>, <c>HH:mm</c>, <c>dddd</c>).
    /// Nem Python-féle strftime: a <c>%Y</c> itt nem évszámot jelent.
    /// </param>
    /// <exception cref="ArgumentException">Ha a formátum üres; az üzenetet a modell is látja.</exception>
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

    /// <summary>Az <see cref="AddDurationToDateTime"/> bemenetének alapértelmezett formátuma.</summary>
    public const string DefaultInputFormat = "yyyy-MM-dd";

    /// <summary>Az <see cref="AddDurationToDateTime"/> kimenete: gépileg is olvasható dátum, mögötte a hét napja.</summary>
    public const string DurationOutputFormat = "yyyy-MM-dd HH:mm:ss, dddd";

    private static readonly string[] Units = ["seconds", "minutes", "hours", "days", "weeks", "months", "years"];

    /// <summary>Az <see cref="AddDurationToDateTime"/> eszköz sémája (28. lecke).</summary>
    public static Tool AddDurationToDateTimeSchema { get; } = new()
    {
        Name = "add_duration_to_datetime",
        Description =
            "Egy megadott dátumhoz és időhöz hozzáad egy időtartamot, és visszaadja az eredményt. " +
            "Mindig ezt használd dátumszámításhoz („103 nap múlva”, „3 hónappal később”, „2 héttel előtte”), ne fejben számolj. " +
            "A hónapok eltérő hosszát és a szökőéveket kezeli: január 31. + 1 hónap = február utolsó napja. " +
            "Az eredmény formátuma „yyyy-MM-dd HH:mm:ss, dddd”, például „2050-06-27 00:00:00, hétfő”; a hét napja magyarul jelenik meg.",
        InputSchema = new()
        {
            Properties = new Dictionary<string, JsonElement>
            {
                ["datetime_str"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description = "A kiinduló dátum és idő, az input_format szerint formázva, például 2050-01-01 vagy 2026-11-23 14:30:00.",
                }),
                ["duration"] = JsonSerializer.SerializeToElement(new
                {
                    type = "number",
                    description = "A hozzáadandó időtartam. Negatív érték a múlt felé számol. Hónapnál és évnél egész szám kell.",
                    @default = 0,
                }),
                ["unit"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description = "Az időtartam mértékegysége.",
                    @enum = Units,
                    @default = "days",
                }),
                ["input_format"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description =
                        "A datetime_str .NET egyéni dátumformátuma, nem Python strftime: a % jel nem használható. " +
                        "Példák: yyyy-MM-dd (alapértelmezett), yyyy-MM-dd HH:mm:ss.",
                    @default = DefaultInputFormat,
                }),
            },
            Required = ["datetime_str"],
        },
    };

    /// <summary>
    /// Időtartamot ad egy dátumhoz. Falióra szerint számol: a nyári időszámítás váltását nem veszi figyelembe.
    /// </summary>
    /// <exception cref="ArgumentException">Hibás bemenetnél; az üzenetet a modell is látja.</exception>
    public string AddDurationToDateTime(string dateTimeStr, double duration = 0, string unit = "days", string inputFormat = DefaultInputFormat)
    {
        if (string.IsNullOrWhiteSpace(inputFormat) || inputFormat.Contains('%'))
            throw new ArgumentException($"Az input_format ({inputFormat}) nem .NET dátumformátum. Ilyen kell, például: yyyy-MM-dd.");

        if (!DateTime.TryParseExact(dateTimeStr, inputFormat, culture, DateTimeStyles.None, out DateTime date))
            throw new ArgumentException($"A datetime_str ({dateTimeStr}) nem felel meg az input_format formátumnak ({inputFormat}).");

        if (unit is "months" or "years" && duration != Math.Truncate(duration))
            throw new ArgumentException($"Hónapnál és évnél a duration csak egész szám lehet (kapott: {duration}). Kisebb egységgel számolj, például napokkal.");

        try
        {
            DateTime result = unit switch
            {
                "seconds" => date.AddSeconds(duration),
                "minutes" => date.AddMinutes(duration),
                "hours" => date.AddHours(duration),
                "days" => date.AddDays(duration),
                "weeks" => date.AddDays(duration * 7),
                // Az AddMonths és az AddYears a hónap végére igazít (jan. 31. + 1 hónap = feb. 28/29.), a szökőnapot is kezeli.
                "months" => date.AddMonths(checked((int)duration)),
                "years" => date.AddYears(checked((int)duration)),
                _ => throw new ArgumentException($"Ismeretlen unit: {unit}. Lehetséges értékek: {string.Join(", ", Units)}."),
            };

            return result.ToString(DurationOutputFormat, culture);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            throw new ArgumentException($"Az eredmény kívül esik a kezelhető dátumtartományon (1–9999. év): {dateTimeStr} + {duration} {unit}.", ex);
        }
    }
}
