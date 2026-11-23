using System.Globalization;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace ClaudeApiKurzus.Tools;

/// <summary>
/// Emlékeztetők beállítása (28. lecke). A kurzusban a függvény csak kiírja az emlékeztetőt; itt memóriában tároljuk,
/// hogy a futás végén ellenőrizni lehessen, mit állított be a modell.
/// </summary>
/// <param name="timeProvider">Az idő forrása; a múltbeli időpontok kiszűréséhez kell.</param>
/// <param name="timeZone">Az emlékeztetők időzónája (nálunk Europe/Budapest).</param>
public sealed class ReminderTools(TimeProvider timeProvider, TimeZoneInfo timeZone)
{
    private static readonly string[] TimestampFormats = ["yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm"];

    private readonly List<Reminder> _reminders = [];

    /// <summary>A beállított emlékeztetők, a beállítás sorrendjében.</summary>
    public IReadOnlyList<Reminder> Reminders => _reminders;

    public static ReminderTools CreateDefault() => new(TimeProvider.System, TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));

    /// <summary>A <see cref="SetReminder"/> eszköz sémája.</summary>
    public static Tool SetReminderSchema { get; } = new()
    {
        Name = "set_reminder",
        Description =
            "Emlékeztetőt állít be: a megadott időpontban értesíti a felhasználót a megadott szöveggel. " +
            "Akkor használd, ha a felhasználó azt kéri, hogy emlékeztesd valamire, vagy egy jövőbeli eseményt (időpont, határidő) jegyeztetne fel. " +
            "Az időpontot előbb pontosan ki kell számolni: relatív időpontnál kérd le a mai dátumot, a dátumszámításhoz használd az add_duration_to_datetime eszközt. " +
            "Múltbeli időpontra nem lehet emlékeztetőt beállítani. Az eredmény egy rövid visszaigazolás.",
        InputSchema = new()
        {
            Properties = new Dictionary<string, JsonElement>
            {
                ["content"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description = "Az emlékeztető szövege, ahogy a felhasználó látni fogja, például „Orvosi időpont”.",
                }),
                ["timestamp"] = JsonSerializer.SerializeToElement(new
                {
                    type = "string",
                    description = "Az értesítés időpontja budapesti helyi idő szerint, ISO 8601 formátumban, időzóna-eltolás nélkül: yyyy-MM-ddTHH:mm:ss, például 2050-06-27T09:00:00.",
                }),
            },
            Required = ["content", "timestamp"],
        },
    };

    /// <summary>Beállít egy emlékeztetőt, és visszaigazolást ad.</summary>
    /// <exception cref="ArgumentException">Üres szövegnél, hibás vagy múltbeli időpontnál; az üzenetet a modell is látja.</exception>
    public string SetReminder(string content, string timestamp)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("Az emlékeztető szövege (content) nem lehet üres.");

        if (!DateTime.TryParseExact(timestamp, TimestampFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
            throw new ArgumentException($"A timestamp ({timestamp}) nem a várt formátumú. ISO 8601 kell, időzóna nélkül, például: 2050-06-27T09:00:00.");

        DateTime now = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).DateTime;
        if (time <= now)
            throw new ArgumentException($"A timestamp ({timestamp}) a múltban van (most: {now:yyyy-MM-ddTHH:mm:ss}). Jövőbeli időpont kell.");

        _reminders.Add(new Reminder(content, time));
        return $"Emlékeztető beállítva: {time:yyyy-MM-dd HH:mm}, „{content}”.";
    }
}

/// <summary>Egy beállított emlékeztető.</summary>
/// <param name="Content">Az emlékeztető szövege.</param>
/// <param name="Time">Az értesítés időpontja, budapesti helyi idő szerint.</param>
public sealed record Reminder(string Content, DateTime Time);
