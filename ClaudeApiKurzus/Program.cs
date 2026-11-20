using System.ComponentModel;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClaudeApiKurzus.Tools;
using Microsoft.Extensions.AI;

// 23. lecke: Tool schemas – a get_current_datetime eszköz JSON-sémája, egyelőre modellhívás nélkül.
// Összehasonlításként a Microsoft.Extensions.AI is generál sémát a függvény szignatúrájából.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new()
{
    WriteIndented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

Console.WriteLine("=== Kézzel írt séma (Anthropic.Models.Messages.Tool), ahogy a dróton megy ===");
Console.WriteLine(JsonSerializer.Serialize(DateTimeTools.GetCurrentDateTimeSchema, jsonOptions));

Console.WriteLine();
Console.WriteLine("=== Generált séma (Microsoft.Extensions.AI, AIFunctionFactory) ===");

DateTimeTools tools = DateTimeTools.CreateDefault();
AIFunction generated = AIFunctionFactory.Create(
    ([Description(".NET egyéni dátumformátum, nem Python strftime.")] string date_format = DateTimeTools.DefaultDateFormat)
        => tools.GetCurrentDateTime(date_format),
    name: "get_current_datetime",
    description: "Visszaadja az aktuális dátumot és időt budapesti helyi idő szerint.");

Console.WriteLine(JsonSerializer.Serialize(generated.JsonSchema, jsonOptions));

Console.ReadLine();
