using System.Globalization;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;

// 45. lecke: Prompt caching in action – a gyorsítótár beépítése a hívási rétegbe (ClaudeChat):
// töréspont az utolsó eszköz másolatán és a rendszerprompton (cache: true), a leckén túl opcionálisan
// a legutolsó üzeneten is (cacheMessages: true). A 4. fejezet emlékeztetős eszközciklusán mérve.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

ClaudeChat chat = new(new AnthropicClient());
DateTimeTools dateTimeTools = DateTimeTools.CreateDefault();
ReminderTools reminderTools = ReminderTools.CreateDefault();

// A futás egyedi azonosítója az első eszköz leírásának elején: az eszközök állnak a prefix legelején, így egy korábbi
// futás gyorsítótára nem zavar bele (44. lecke). Egy valódi alkalmazásban erre nincs szükség.
string nonce = Guid.NewGuid().ToString("N")[..8];
List<ToolUnion> tools =
[
    DateTimeTools.GetCurrentDateTimeSchema with { Description = $"[run {nonce}] " + DateTimeTools.GetCurrentDateTimeSchema.Description },
    DateTimeTools.AddDurationToDateTimeSchema,
    ReminderTools.SetReminderSchema,
];

const string SystemPrompt = """
    Te egy magyar nyelvű személyi asszisztens vagy, aki időpontokat számol és emlékeztetőket állít be a felhasználónak.

    Általános szabályok:
    - Mindig magyarul, tegezve válaszolj, röviden és barátságosan. A válasz legfeljebb három mondat legyen.
    - A mai dátumot és időt nem ismered. Ha a kéréshez kell (pl. „holnap”, „3 nap múlva”, „jövő héten”), mindig kérdezd le a get_current_datetime eszközzel, soha ne becsüld meg.
    - Dátumot ne számolj fejben. Minden összeadást és kivonást az add_duration_to_datetime eszközzel végezz, mert a hónapok hossza, a szökőévek és a nyári időszámítás miatt a fejszámolás könnyen hibás.
    - Az időpontokat Europe/Budapest időzónában értelmezd. Ha a felhasználó nem ad meg időpontot, kérdezz rá, ne találj ki egyet.

    Emlékeztetők:
    - Emlékeztetőt csak akkor állíts be, ha a felhasználó kéri, vagy egyértelműen erre utal.
    - Az emlékeztető szövege legyen rövid, cselekvésre felszólító, és tartalmazza a lényeget (kit, mit, hol), pl. „Hívd fel a fogorvost”.
    - Az időbélyeget mindig yyyy-MM-ddTHH:mm:ss formában add át a set_reminder eszköznek.
    - Múltbeli időpontra ne állíts be emlékeztetőt; ilyenkor jelezd a felhasználónak, és kérdezd meg, mire gondolt.
    - A beállítás után erősítsd meg: mikor (dátum, a hét napja, időpont) és mire szól az emlékeztető.

    Dátumok megjelenítése:
    - A dátumot magyar formában írd: „2026. november 28., szombat, 9:00”.
    - Ha az időpont hétvégére vagy ünnepnapra esik, jelezd egy rövid megjegyzéssel, mert a felhasználó lehet, hogy munkanapra gondolt.
    - Relatív kifejezéseknél („3 nap múlva”) mindig írd ki a konkrét dátumot is, hogy a felhasználó ellenőrizhesse.

    Magyar ünnepnapok, amelyeket figyelembe kell venned: január 1. (újév), március 15. (nemzeti ünnep), nagypéntek, húsvéthétfő, május 1. (a munka ünnepe), pünkösdhétfő, augusztus 20. (államalapítás ünnepe), október 23. (nemzeti ünnep), november 1. (mindenszentek), december 25–26. (karácsony). Ezeken a napokon a legtöbb rendelő, hivatal és üzlet zárva van, ezért ha a felhasználó ilyen napra kér ügyintézéssel kapcsolatos emlékeztetőt, figyelmeztesd.

    Hibakezelés:
    - Ha egy eszköz hibát ad vissza, olvasd el a hibaüzenetet, javítsd a paramétereket, és próbáld újra legfeljebb kétszer.
    - Ha a hiba továbbra is fennáll, mondd el a felhasználónak egyszerű szavakkal, mi nem sikerült, technikai részletek nélkül.
    - Soha ne állítsd, hogy beállítottál egy emlékeztetőt, ha a set_reminder eszköz nem adott vissza sikeres eredményt.

    Adatvédelem:
    - Az emlékeztetők tartalmát ne ismételd meg feleslegesen, és ne kérj a feladathoz nem szükséges személyes adatot.
    - Egészségügyi, pénzügyi vagy más érzékeny témájú emlékeztetőnél is csak a felhasználó által megadott szöveget használd, ne egészítsd ki.

    Stílus:
    - Ne használj címsorokat vagy felsorolást a válaszban; egy-két természetes mondat elég.
    - Emojit ne használj. Ha valami bizonytalan, inkább kérdezz, mint hogy feltételezz.
    """;

const string Question = "Emlékeztess 3 nap múlva reggel 9-kor, hogy hívjam fel a fogorvost.";

// Ellenőrzés hálózat nélkül: a beépített eszközre (szövegszerkesztő) a JSON-os ág teszi rá a töréspontot.
string editorJson = JsonSerializer.Serialize(ClaudeChat.WithLastToolBreakpoint([TextEditorTool.Schema])[0]);
Console.WriteLine($"Beépített eszköz töréspontja (JSON-ág): {editorJson}");
Console.WriteLine();

List<(string Name, Totals Totals)> scenarios = [];
scenarios.Add(await RunAsync("1. gyorsítótár nélkül", SystemPrompt, cache: false));
scenarios.Add(await RunAsync("2. eszközök + rendszerprompt (a lecke), első futás", SystemPrompt, cache: true));
scenarios.Add(await RunAsync("3. ugyanez újra", SystemPrompt, cache: true));
scenarios.Add(await RunAsync("4. egy karakter a rendszerpromptban („Te” → „Ön”)", SystemPrompt.Replace("Te egy", "Ön egy"), cache: true));
scenarios.Add(await RunAsync("5. + töréspont a legutolsó üzeneten is", SystemPrompt, cache: true, cacheMessages: true));

Console.WriteLine("Összesítés (USD-cent; Haiku 5.5: input 0,10, írás 0,125, olvasás 0,01, output 0,50 USD / millió token)");
Console.WriteLine($"   {"",-52} {"kérés",5} {"input",7} {"írás",7} {"olvasás",8} {"output",7} {"költség",9}");
foreach ((string name, Totals t) in scenarios)
    Console.WriteLine($"   {name,-52} {t.Requests,5} {t.Input,7} {t.Write,7} {t.Read,8} {t.Output,7} {t.Cost * 100,7:0.000} c");
Console.WriteLine();
Console.WriteLine($"ClaudeChat számlálói: input {chat.InputTokens}, írás {chat.CacheWriteTokens}, olvasás {chat.CacheReadTokens}, output {chat.OutputTokens}");
Console.WriteLine("Beállított emlékeztetők:");
foreach (Reminder reminder in reminderTools.Reminders)
    Console.WriteLine($"   {reminder.Time:yyyy-MM-dd HH:mm} – {reminder.Content}");

Console.ReadLine();

async Task<(string, Totals)> RunAsync(string name, string system, bool cache, bool cacheMessages = false)
{
    Console.WriteLine(name);
    Console.WriteLine($"   {"kör",-4} {"input",6} {"írás",6} {"olvasás",8} {"output",7}  eszközök");
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, Question);
    Totals totals = new();
    int turn = 0;
    Message final = await chat.RunConversationAsync(
        messages, tools, RunTool, system,
        onResponse: response =>
        {
            Usage u = response.Usage;
            long write = u.CacheCreationInputTokens ?? 0, read = u.CacheReadInputTokens ?? 0;
            totals = totals.Add(u.InputTokens, write, read, u.OutputTokens);
            string toolNames = string.Join(", ", response.Content.Select(b => b.TryPickToolUse(out ToolUseBlock? t) ? t.Name : null).OfType<string>());
            Console.WriteLine($"   {++turn,-4} {u.InputTokens,6} {write,6} {read,8} {u.OutputTokens,7}  {toolNames}");
        },
        cache: cache,
        cacheMessages: cacheMessages);
    Console.WriteLine($"   Válasz: {ClaudeChat.TextFromMessage(final).ReplaceLineEndings(" ")}");
    Console.WriteLine();
    return (name, totals);
}

Task<string> RunTool(ToolUseBlock toolUse)
{
    IReadOnlyDictionary<string, JsonElement> input = toolUse.Input;
    return Task.FromResult(toolUse.Name switch
    {
        "get_current_datetime" => dateTimeTools.GetCurrentDateTime(GetString(input, "date_format") ?? DateTimeTools.DefaultDateFormat),
        "add_duration_to_datetime" => dateTimeTools.AddDurationToDateTime(
            RequireString(input, "datetime_str"),
            GetDouble(input, "duration") ?? 0,
            GetString(input, "unit") ?? "days",
            GetString(input, "input_format") ?? DateTimeTools.DefaultInputFormat),
        "set_reminder" => reminderTools.SetReminder(RequireString(input, "content"), RequireString(input, "timestamp")),
        _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
    });
}

static string? GetString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

static string RequireString(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    GetString(input, name) ?? throw new ArgumentException($"Hiányzó vagy nem szöveges kötelező paraméter: {name}.");

static double? GetDouble(IReadOnlyDictionary<string, JsonElement> input, string name) =>
    input.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

readonly record struct Totals(int Requests, long Input, long Write, long Read, long Output)
{
    public Totals Add(long input, long write, long read, long output) =>
        new(Requests + 1, Input + input, Write + write, Read + read, Output + output);

    public decimal Cost => (Input * 0.10m + Write * 0.125m + Read * 0.01m + Output * 0.50m) / 1_000_000;
}
