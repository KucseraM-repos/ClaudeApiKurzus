using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Workflows;

// 62. lecke: Parallelization workflows – a lecke anyagválasztó példája C#-ban.
// A lecke képet küld; nálam szöveges alkatrészleírás megy, mert nincs a kurzusban letölthető alkatrészkép.
// Három megközelítés ugyanazon a hat alkatrészen, háromszor megismételve (a konzisztencia miatt):
//   A. egyetlen egyszerű prompt: „melyik anyag a legjobb?”, szempontok nélkül (a lecke „első ötlete”);
//   B. egyetlen hosszú prompt, benne mind a hat anyagcsoport szempontjaival;
//   C. párhuzamosítás: hat egyidejű, anyagcsoportonként specializált értékelés, majd egy összegző hívás dönt.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
// Megközelítésenként külön példány, hogy a tokenek is megközelítésenként látszódjanak (a ClaudeChat szálbiztos).
ClaudeChat chatA = new(client), chatB = new(client), chatC = new(client);
const int Repetitions = 3;

Dictionary<string, string> criteria = new()
{
    ["fém"] = """
        - Nagy szilárdság és szívósság, jó kifáradási és ütésállóság; teherhordó, dinamikusan terhelt alkatrészekhez.
        - Hőállóság ötvözettől függően kb. 150 °C (alumínium) és 1000 °C (hőálló acélok, nikkelötvözetek) között.
        - Sűrűség 2,7 (alumínium) – 7,8 (acél) g/cm³; tömegkritikus helyen hátrány.
        - Korrózióra hajlamos lehet (szénacél); rozsdamentes acél, alumínium vagy bevonat kell nedves közegben.
        - Megmunkálás: forgácsolás, öntés, kovácsolás, lemezalakítás; nagy sorozatban is gazdaságos, de drágább a fröccsöntött műanyagnál.
        - Felületi edzéssel kopásálló (fogaskerekek, csapágyak); jó hő- és elektromos vezető.
        """,
    ["polimer"] = """
        - Kis sűrűség (0,9–1,5 g/cm³), fröccsöntéssel nagy sorozatban nagyon olcsó és bonyolult alak is gyártható.
        - Rugalmas, pattintós kötések (snap-fit) és integrált rugós nyelvek kialakíthatók.
        - Hőállóság általában -40 és 120 °C között, műszaki műanyagoknál (PA, POM, PEEK) 150–250 °C-ig.
        - Szilárdsága és merevsége jóval kisebb a fémekénél; tartós terhelés alatt kúszik.
        - UV-, vegyszer- és vízállóság típusfüggő (pl. UV-stabilizált PA, POM, PP jól bírja a vizet).
        - Elektromos szigetelő, nem korrodál; élelmiszer-érintkezésre alkalmas típusok vannak (PE, PP).
        """,
    ["kerámia"] = """
        - Kiemelkedő hőállóság (1000–1700 °C), oxidáló és agresszív vegyi közegben is stabil.
        - Nagyon kemény és kopásálló; jó elektromos és hőszigetelő (típusfüggő).
        - Rideg: ütésre, húzó- és hajlítóterhelésre érzékeny, hirtelen törik; a hősokk veszélyes lehet.
        - Nehezen és drágán megmunkálható, a végleges alakot többnyire szinterelés előtt kell kialakítani.
        - Tipikus anyagok: alumínium-oxid, cirkónium-oxid, szilícium-karbid, szilícium-nitrid.
        """,
    ["kompozit"] = """
        - Kiváló fajlagos szilárdság és merevség (szénszál-erősítésű műanyag: kb. 1,6 g/cm³), a legkisebb tömeghez.
        - A tulajdonságok irányfüggők, a szálirány a terheléshez tervezhető; jó kifáradási viselkedés.
        - Drága anyag és munkaigényes gyártás (laminálás, autokláv); inkább kis- és közepes sorozatokhoz.
        - Ütésre érzékeny (rétegelválás, delamináció), a sérülés nehezen látható és nehezen javítható.
        - Hőállóságát a mátrixgyanta korlátozza (általában 120–200 °C).
        """,
    ["elasztomer"] = """
        - Nagy rugalmas alakváltozás, rezgéscsillapítás és -szigetelés, tömítés, ütéselnyelés.
        - Nem szerkezeti, teherhordó anyag; terhelés alatt deformálódik, ez a funkciója.
        - Hő- és közegállóság típusfüggő: NBR olajálló, EPDM időjárás- és ózonálló, szilikon -60 és 200 °C között, FKM vegyszerálló.
        - Öregszik (ózon, UV, hő), ezért élettartama korlátos, típusválasztással hosszabbítható.
        - Préseléssel, fröccsöntéssel olcsón gyártható, fémbetéttel összevulkanizálható.
        """,
    ["fa"] = """
        - Megújuló, esztétikus, meleg tapintású; szálirányban jó fajlagos szilárdság.
        - Nedvességre érzékeny: dagad, vetemedik, rothadhat; felületkezelés kell.
        - Nem hőálló, éghető; mérettűrése és homogenitása korlátos.
        - Egyes keményfák (juhar, bükk) élelmiszer-érintkezésre alkalmasak, kímélik a kések élét.
        - Kis- és közepes sorozatban gazdaságos, tömeggyártásban és pontos alkatrészekhez kevésbé.
        """,
};
string[] materials = [.. criteria.Keys];

// Az elvárt anyagcsoport a saját mérnöki becslésem; a vágódeszkánál szándékosan nincs egyértelmű válasz.
Part[] parts =
[
    new("Tömlőcsatlakozó", "Gyorscsatlakozó kerti locsolótömlőhöz. Kézzel pattintható, rugós rögzítő nyelve van. Folyamatosan víz és napfény éri, -10 és 40 °C között használják, 6 bar nyomást kell bírnia. Évi egymillió darab, darabára legfeljebb 100 Ft lehet.", "polimer"),
    new("Hőelem-védőcső", "Hőelem-védőcső egy ipari edzőkemencébe. Folyamatosan 1300 °C, oxidáló légkör, mechanikai terhelés alig éri, a hőmérséklet lassan változik.", "kerámia"),
    new("Motortartó betét", "Egy személyautó motortartójának rezgéscsillapító betétje. A motor rezgéseit kell elnyelnie és a karosszériától elszigetelnie. -30 és 100 °C között dolgozik, olajpára éri, legalább 10 évig bírnia kell.", "elasztomer"),
    new("Versenyváz", "Országúti versenykerékpár váza. A legkisebb tömeg a fő cél (1 kg alatt), nagy merevség és kifáradásállóság kell. Az ár másodlagos, kis sorozat.", "kompozit"),
    new("Váltó fogaskereke", "Fogaskerék egy teherautó sebességváltójába. Nagy nyomaték, ütésszerű terhelés és kopás éri, olajban fut, 120 °C-ig melegszik, évi százezer darab.", "fém"),
    new("Vágódeszka", "Konyhai vágódeszka otthoni használatra. Kímélje a kések élét, legyen könnyen tisztítható és tartós, és jól mutasson a konyhapulton.", null),
];

OutputConfig choiceSchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["material"] = new { type = "string", @enum = materials },
    ["reasoning"] = new { type = "string", description = "Legfeljebb két mondat." },
});
OutputConfig analysisSchema = ClaudeChat.CreateObjectOutputConfig(new Dictionary<string, object>
{
    ["suitability"] = new { type = "integer", description = "Alkalmasság 1 és 10 között (10 = ideális)." },
    ["best_option"] = new { type = "string", description = "A csoporton belül legjobb konkrét anyag." },
    ["strengths"] = ClaudeChat.StringArraySchema(),
    ["weaknesses"] = ClaudeChat.StringArraySchema(),
});

string allCriteria = string.Join("\n", criteria.Select(kv => $"<{kv.Key}>\n{kv.Value.Trim()}\n</{kv.Key}>"));
string materialList = string.Join(", ", materials);

Console.WriteLine($"62. lecke: parallelization workflow – {parts.Length} alkatrész × {Repetitions} ismétlés, megközelítések: A (egyszerű), B (hosszú prompt), C (párhuzamos)");

List<RunRecord> records = [];
for (int rep = 1; rep <= Repetitions; rep++)
{
    Console.WriteLine();
    Console.WriteLine($"=== {rep}. ismétlés ===");
    foreach (Part part in parts)
    {
        Stopwatch sw = Stopwatch.StartNew();
        Choice a = await ChooseAsync(chatA, $"""
            Melyik anyagcsoport a legjobb erre az alkatrészre: {materialList}?

            <alkatresz>{part.Description}</alkatresz>
            """);
        TimeSpan timeA = sw.Elapsed;

        sw.Restart();
        Choice b = await ChooseAsync(chatB, $"""
            Melyik anyagcsoport a legjobb erre az alkatrészre: {materialList}?
            Döntés előtt vesd össze az alkatrész követelményeit mind a hat anyagcsoport szempontjaival.

            <alkatresz>{part.Description}</alkatresz>

            <szempontok>
            {allCriteria}
            </szempontok>
            """);
        TimeSpan timeB = sw.Elapsed;

        sw.Restart();
        ParallelResult<string, Analysis> analyses = await Parallelization.RunAsync(materials, m => AnalyzeAsync(part, m));
        Choice c = await ChooseAsync(chatC, $"""
            Anyagmérnökök anyagcsoportonként külön-külön értékelték, mennyire alkalmas egy alkatrészhez az adott csoport.
            Vesd össze az értékeléseket, és válaszd ki a legjobb anyagcsoportot.

            <alkatresz>{part.Description}</alkatresz>

            {string.Join("\n", analyses.Branches.Select(br => $"<{br.Branch}>\n{JsonSerializer.Serialize(br.Result, JsonOptions.Readable)}\n</{br.Branch}>"))}
            """);
        TimeSpan timeC = sw.Elapsed;

        records.Add(new RunRecord(rep, part.Name, part.Expected, a, b, c, timeA, timeB, timeC, analyses.WallClock, analyses.SequentialTime,
            analyses.Branches.ToDictionary(br => br.Branch, br => br.Result)));

        Console.WriteLine($"  {part.Name,-18} A: {Mark(a.Material, part.Expected),-13} B: {Mark(b.Material, part.Expected),-13} C: {Mark(c.Material, part.Expected),-13}" +
                          $" | {timeA.TotalSeconds,4:0.0} s / {timeB.TotalSeconds,4:0.0} s / {timeC.TotalSeconds,4:0.0} s" +
                          $" (C ágai: {analyses.WallClock.TotalSeconds:0.0} s, egymás után {analyses.SequentialTime.TotalSeconds:0.0} s lett volna)");
        if (rep == 1)
            Console.WriteLine($"  {"",-18} C pontjai: {string.Join(", ", analyses.Branches.Select(br => $"{br.Branch} {br.Result.Suitability}"))}");
    }
}

// --- Összesítés ---
Console.WriteLine();
Console.WriteLine("=== Összesítés ===");
Console.WriteLine("Választások alkatrészenként (a 3 ismétlés):");
foreach (Part part in parts)
{
    var rows = records.Where(r => r.Part == part.Name).ToList();
    Console.WriteLine($"  {part.Name,-18} elvárt: {part.Expected ?? "nyitott",-10}" +
                      $" A: {string.Join("/", rows.Select(r => r.A.Material)),-30}" +
                      $" B: {string.Join("/", rows.Select(r => r.B.Material)),-30}" +
                      $" C: {string.Join("/", rows.Select(r => r.C.Material))}");
}

int scored = records.Count(r => r.Expected is not null);
Console.WriteLine();
Console.WriteLine($"{"",-3}{"találat",10}{"konzisztens",13}{"átlagidő",10}{"input tok.",12}{"output tok.",13}{"költség",11}");
Summary("A", r => r.A, r => r.TimeA, chatA);
Summary("B", r => r.B, r => r.TimeB, chatB);
Summary("C", r => r.C, r => r.TimeC, chatC);
Console.WriteLine($"C párhuzamos ágai átlagosan {records.Average(r => r.BranchWallClock.TotalSeconds):0.0} s alatt futottak le; egymás után {records.Average(r => r.BranchSequential.TotalSeconds):0.0} s lett volna.");

string resultsPath = Path.Combine(AppContext.BaseDirectory, "parallelization-results.json");
File.WriteAllText(resultsPath, JsonSerializer.Serialize(records, JsonOptions.Readable));
Console.WriteLine($"A futások JSON-ban: {resultsPath}");

Console.WriteLine();
Console.WriteLine("Enter a kilépéshez.");
Console.ReadLine();

// --- Segédfüggvények ---
async Task<Choice> ChooseAsync(ClaudeChat chat, string prompt)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, prompt);
    return await chat.SendJsonAsync<Choice>(messages, choiceSchema, maxTokens: 16000);
}

async Task<Analysis> AnalyzeAsync(Part part, string material)
{
    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, $"""
        Anyagmérnökként kizárólag azt értékeld, mennyire alkalmas a(z) {material} anyagcsoport az alábbi alkatrészhez.
        A többi anyagcsoporttal nem kell foglalkoznod. Légy kritikus: ha a csoport alapvetően nem való erre, adj alacsony pontot.

        <alkatresz>{part.Description}</alkatresz>

        <{material}_szempontok>
        {criteria[material].Trim()}
        </{material}_szempontok>

        Adj 1–10 közötti alkalmassági pontot, nevezd meg a csoporton belül legjobb konkrét anyagot,
        és sorolj fel 1–3 erősséget és 1–3 gyengeséget, egy-egy rövid mondatban.
        """);
    return await chatC.SendJsonAsync<Analysis>(messages, analysisSchema, maxTokens: 16000);
}

void Summary(string name, Func<RunRecord, Choice> pick, Func<RunRecord, TimeSpan> time, ClaudeChat chat)
{
    int hits = records.Count(r => r.Expected is not null && pick(r).Material == r.Expected);
    int consistent = parts.Count(p => records.Where(r => r.Part == p.Name).Select(r => pick(r).Material).Distinct().Count() == 1);
    double avgTime = records.Average(r => time(r).TotalSeconds);
    // Haiku 5.5: input 0,10, output 0,50 USD / millió token.
    decimal cost = (chat.InputTokens * 0.10m + chat.OutputTokens * 0.50m) / 1_000_000;
    Console.WriteLine($"{name,-3}{$"{hits}/{scored}",10}{$"{consistent}/{parts.Length}",13}{$"{avgTime:0.0} s",10}{chat.InputTokens,12}{chat.OutputTokens,13}{$"{cost * 100:0.00} c",11}");
}

static string Mark(string material, string? expected) =>
    expected is null ? material : material == expected ? $"{material} ✔" : $"{material} ✘";

/// <summary>Egy alkatrész leírása és a tőlem elvárt anyagcsoport (null, ha nincs egyértelmű válasz).</summary>
sealed record Part(string Name, string Description, string? Expected);

/// <summary>Egy döntés: a választott anyagcsoport és rövid indoklása.</summary>
sealed record Choice(
    [property: JsonPropertyName("material")] string Material,
    [property: JsonPropertyName("reasoning")] string Reasoning);

/// <summary>Egy párhuzamos ág kimenete: egy anyagcsoport alkalmassága.</summary>
sealed record Analysis(
    [property: JsonPropertyName("suitability")] int Suitability,
    [property: JsonPropertyName("best_option")] string BestOption,
    [property: JsonPropertyName("strengths")] string[] Strengths,
    [property: JsonPropertyName("weaknesses")] string[] Weaknesses);

/// <summary>Egy alkatrész egy ismétlésének mindhárom eredménye.</summary>
sealed record RunRecord(
    int Repetition, string Part, string? Expected, Choice A, Choice B, Choice C,
    TimeSpan TimeA, TimeSpan TimeB, TimeSpan TimeC, TimeSpan BranchWallClock, TimeSpan BranchSequential,
    Dictionary<string, Analysis> Analyses);

static class JsonOptions
{
    /// <summary>Behúzott JSON, ékezetek escape-elése nélkül.</summary>
    public static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
