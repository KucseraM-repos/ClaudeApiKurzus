using System.Globalization;
using System.Text;
using ClaudeApiKurzus.Tools;

// 22. lecke: Tool functions – az első eszközfüggvény (aktuális dátum és idő), egyelőre modell nélkül.
// A sémát a 23. lecke írja meg, a modellhez kötést a 24-25. lecke.

Console.OutputEncoding = Encoding.UTF8;

DateTimeTools tools = DateTimeTools.CreateDefault();

Console.WriteLine("=== Rendszeróra, Europe/Budapest ===");
string[] formats = [DateTimeTools.DefaultDateFormat, "HH:mm", "dddd", "yyyy. MMMM d., dddd", "yyyy-MM-ddTHH:mm:sszzz"];
foreach (string format in formats)
    Console.WriteLine($"{format,-26} → {tools.GetCurrentDateTime(format)}");

Console.WriteLine();
Console.WriteLine("=== Hibás bemenetek: ezt az üzenetet látja majd a modell ===");
foreach (string format in new[] { "", "%Y-%m-%d %H:%M" })
{
    try
    {
        tools.GetCurrentDateTime(format);
    }
    catch (ArgumentException ex)
    {
        Console.WriteLine($"\"{format}\" → {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine("=== Rögzített idő (így lesz tesztelhető) ===");

// Ugyanaz az UTC-pillanat télen és nyáron más helyi időt ad, a TimeZoneInfo ezt kezeli.
DateTimeOffset[] instants =
[
    new(2027, 3, 27, 9, 0, 0, TimeSpan.Zero),
    new(2027, 3, 28, 9, 0, 0, TimeSpan.Zero),
];
foreach (DateTimeOffset instant in instants)
{
    DateTimeTools fixedTools = new(
        new FixedTimeProvider(instant),
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"),
        CultureInfo.GetCultureInfo("hu-HU"));
    Console.WriteLine($"UTC {instant:yyyy-MM-dd HH:mm} → {fixedTools.GetCurrentDateTime("yyyy-MM-dd HH:mm zzz, dddd")}");
}

Console.ReadLine();

/// <summary>Mindig ugyanazt az időpontot adó óra a kipróbáláshoz; teszthez a FakeTimeProvider való.</summary>
/// <param name="utcNow">A rögzített UTC-időpont.</param>
sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
