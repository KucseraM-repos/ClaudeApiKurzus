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
}
