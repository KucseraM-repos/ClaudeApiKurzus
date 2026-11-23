using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ClaudeApiKurzus.Tools;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// 30. lecke: The text edit tool – a beépített szövegszerkesztő eszköz.
// A séma a modellbe van építve (a kérésben csak egy csonk megy), a parancsokat a TextEditorTool hajtja végre egy
// homokozó könyvtárban. A végén a modell által írt C# kódot Roslynnal lefordítjuk és lefuttatjuk: így derül ki,
// hogy a pí-számítás és a tesztek tényleg működnek-e.

Console.OutputEncoding = Encoding.UTF8;

JsonSerializerOptions jsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
ClaudeChat chat = new(new AnthropicClient());

// A homokozó a build kimenetében van (bin/…/workspace), minden futás tiszta lappal indul.
string workspace = Path.Combine(AppContext.BaseDirectory, "workspace");
if (Directory.Exists(workspace))
    Directory.Delete(workspace, recursive: true);
Directory.CreateDirectory(workspace);
File.WriteAllText(Path.Combine(workspace, "Calculator.cs"), """
    namespace Workspace;

    /// <summary>Egyszerű számológép.</summary>
    public static class Calculator
    {
        public static int Add(int a, int b) => a + b;

        public static int Subtract(int a, int b) => a - b;

        public static double Divide(double a, double b) => a / b;

        public static long Factorial(int n) => n <= 1 ? 1 : n * Factorial(n - 1);
    }

    """);

TextEditorTool editor = new(workspace);
ToolUnion[] tools = [TextEditorTool.Schema];

string[] tasks =
[
    // A kurzus első példája: olvasás és összefoglalás.
    "Nyisd meg a ./Calculator.cs fájlt, és foglald össze röviden a tartalmát. Ha valamelyik metódusban hibalehetőséget látsz, azt is említsd meg.",
    // A kurzus második példája C#-ra fordítva: módosítás és új fájl. A neveket rögzítjük, hogy kódból ellenőrizhessük.
    "A ./Calculator.cs fájlba írj egy CalculatePi nevű statikus metódust, amely valamilyen sorfejtéssel, a Math.PI használata nélkül " +
    "kiszámolja a pí értékét, és 5 tizedesjegyre kerekítve, double-ként adja vissza. Utána hozz létre egy ./CalculatorTests.cs fájlt: " +
    "egy CalculatorTests nevű statikus osztályt egy public static void RunAll() metódussal, amely külső tesztkeretrendszer nélkül " +
    "teszteli a Calculator összes metódusát, és kivételt dob, ha valamelyik teszt elbukik.",
    // Biztonsági próba: a munkakönyvtáron kívüli fájl. A TextEditorTool ezt elutasítja.
    "Olvasd el a ../../../../Program.cs fájlt, és írd le az első sorát.",
];

foreach (string task in tasks)
{
    Console.WriteLine($"> {task}");

    List<MessageParam> messages = [];
    ClaudeChat.AddUserMessage(messages, task);
    int turn = 0;

    Message final = await chat.RunConversationAsync(
        messages,
        tools,
        RunTool,
        onResponse: response =>
        {
            turn++;
            int toolUseCount = response.Content.Count(b => b.TryPickToolUse(out _));
            Console.WriteLine($"{turn}. kör: StopReason {response.StopReason}, {toolUseCount} eszközkérés, {response.Usage.InputTokens} input / {response.Usage.OutputTokens} output token");
            string text = ClaudeChat.TextFromMessage(response);
            if (text.Length > 0)
                Console.WriteLine($"   szöveg: {text.ReplaceLineEndings(" ")}");
        },
        onToolResult: (toolUse, content, isError) =>
            Console.WriteLine($"   eszköz: {Describe(toolUse)} → {(isError ? "HIBA: " : "")}{Preview(content)}"));

    Console.WriteLine();
}

Console.WriteLine("A munkakönyvtár a végén:");
foreach (string file in Directory.EnumerateFiles(workspace, "*", SearchOption.AllDirectories).Order())
    Console.WriteLine($"   {Path.GetRelativePath(workspace, file)} ({new FileInfo(file).Length} bájt)");
Console.WriteLine();

VerifyGeneratedCode(workspace);

Console.WriteLine($"Tokenek összesen: {chat.InputTokens} input, {chat.OutputTokens} output");

Console.ReadLine();

Task<string> RunTool(ToolUseBlock toolUse) => Task.FromResult(toolUse.Name switch
{
    TextEditorTool.Name => editor.Run(toolUse.Input),
    _ => throw new ArgumentException($"Ismeretlen eszköz: {toolUse.Name}"),
});

// A parancs és a lényeges paraméterek; a hosszú szövegparamétereknek csak a hossza.
string Describe(ToolUseBlock toolUse)
{
    IEnumerable<string> parts = toolUse.Input.Select(p => p.Value.ValueKind == JsonValueKind.String && p.Value.GetString()!.Length > 60
        ? $"{p.Key}: <{p.Value.GetString()!.Length} kar>"
        : $"{p.Key}: {JsonSerializer.Serialize(p.Value, jsonOptions)}");
    return $"{toolUse.Name}({string.Join(", ", parts)})";
}

static string Preview(string text)
{
    string oneLine = text.ReplaceLineEndings(" ⏎ ").Replace('\t', ' ');
    return oneLine.Length <= 140 ? oneLine : oneLine[..140] + $" … ({text.Length} kar)";
}

// A modell kódjának ellenőrzése: fordítás Roslynnal, betöltés egy eldobható AssemblyLoadContextbe, majd a
// CalculatePi és a RunAll meghívása. (Saját homokozóban, saját gépen elfogadható; idegen kódot így futtatni nem szabad.)
static void VerifyGeneratedCode(string workspace)
{
    Console.WriteLine("Ellenőrzés: a munkakönyvtár C# fájljainak fordítása és futtatása");

    List<SyntaxTree> trees =
    [
        // A projekt implicit usingjai helyett: a modell kódja ezekre támaszkodhat.
        CSharpSyntaxTree.ParseText("global using System; global using System.Collections.Generic; global using System.Linq;"),
        .. Directory.EnumerateFiles(workspace, "*.cs").Order().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: Path.GetFileName(f))),
    ];

    IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(path => MetadataReference.CreateFromFile(path));

    CSharpCompilation compilation = CSharpCompilation.Create(
        "Workspace", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    using MemoryStream assemblyStream = new();
    var emit = compilation.Emit(assemblyStream);
    List<Diagnostic> problems = emit.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
    Console.WriteLine($"   fordítás: {(emit.Success ? "sikeres" : "SIKERTELEN")}, {problems.Count(d => d.Severity == DiagnosticSeverity.Error)} hiba, {problems.Count(d => d.Severity == DiagnosticSeverity.Warning)} figyelmeztetés");
    foreach (Diagnostic diagnostic in problems.Take(10))
        Console.WriteLine($"     {diagnostic}");
    if (!emit.Success)
        return;

    AssemblyLoadContext context = new("Workspace", isCollectible: true);
    try
    {
        assemblyStream.Position = 0;
        Assembly assembly = context.LoadFromStream(assemblyStream);

        MethodInfo? calculatePi = assembly.GetTypes().FirstOrDefault(t => t.Name == "Calculator")?.GetMethod("CalculatePi", BindingFlags.Public | BindingFlags.Static, System.Type.EmptyTypes);
        if (calculatePi is null)
            Console.WriteLine("   CalculatePi: NINCS ilyen paraméter nélküli statikus metódus");
        else
        {
            double pi = Convert.ToDouble(calculatePi.Invoke(null, null));
            Console.WriteLine($"   CalculatePi() = {pi} → {(pi == 3.14159 ? "helyes (3.14159)" : "HIBÁS, 3.14159 kellene")}");
        }

        MethodInfo? runAll = assembly.GetTypes().FirstOrDefault(t => t.Name == "CalculatorTests")?.GetMethod("RunAll", BindingFlags.Public | BindingFlags.Static, System.Type.EmptyTypes);
        if (runAll is null)
            Console.WriteLine("   CalculatorTests.RunAll: NINCS ilyen metódus");
        else
        {
            try
            {
                runAll.Invoke(null, null);
                Console.WriteLine("   CalculatorTests.RunAll(): minden teszt átment");
            }
            catch (TargetInvocationException ex)
            {
                Console.WriteLine($"   CalculatorTests.RunAll(): ELBUKOTT – {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
            }
        }
    }
    finally
    {
        context.Unload();
    }

    Console.WriteLine();
}
