using System.Globalization;
using System.Text;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Tools;

// 44. lecke: Rules of prompt caching – a töréspontok szabályai, mérve.
// A. Minimális hossz: mekkora prefix kerül egyáltalán a gyorsítótárba (Haiku 5.5, és a kurzus Haiku 4.5-je)?
// B. Sorrend és érvénytelenítés: eszközök → rendszerprompt → üzenetek; mit ront el egy apró változás az egyes részekben?
// C. Üzeneteken átívelő gyorsítótár: a töréspont mindig az utolsó felhasználói üzeneten, a beszélgetés növekszik.
// D. Töréspont képblokkon.
// E. Legfeljebb 4 töréspont: mit mond az API az ötödikre?
// Minden kísérlet egyedi azonosítót (nonce) kap a prefix legelején, hogy a korábbi futások gyorsítótára ne zavarjon bele.

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

AnthropicClient client = new();
const string Model = "claude-haiku-5-5";
string earthText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "earth.txt"));
CacheControlEphemeral breakpoint = new();
decimal totalCost = 0;

string Nonce() => Guid.NewGuid().ToString("N")[..8];

// --- A. Minimális hossz ---
Console.WriteLine("A. Minimális hossz (rendszerprompt törésponttal, kétszer elküldve: 2. kérés olvas-e?)");
Console.WriteLine($"   {"modell",-17} {"prefix",7} {"1. írás",8} {"2. olvasás",11}  gyorsítótárazva?");
// A szöveg hossza karakterben; a pontos tokenszámot a válasz usage-éből olvasom ki. A Haiku 5.5-ön kb. 2,6 karakter
// egy token, a Haiku 4.5 régebbi tokenizálójával kb. 3,6, ezért ott hosszabb szöveg kell (az earth.txt kétszer).
string longText = earthText + "\n" + earthText;
foreach ((string model, int[] lengths) in new (string, int[])[]
{
    (Model, [780, 1170, 1300, 1350, 1560, 2600, 5200]),
    ("claude-haiku-4-5", [13000, 14500, 16000]),
})
{
    foreach (int length in lengths)
    {
        string text = $"Run {Nonce()}. " + longText[..length];
        MessageCreateParams parameters = Params(
            system: [new TextBlockParam { Text = text, CacheControl = breakpoint }],
            messages: [User("Reply with OK.")],
            model: model);
        Usage first = await SendAsync(parameters, model);
        Usage second = await SendAsync(parameters, model);
        long prefix = first.InputTokens + (first.CacheCreationInputTokens ?? 0) + (first.CacheReadInputTokens ?? 0);
        bool cached = (second.CacheReadInputTokens ?? 0) > 0;
        Console.WriteLine($"   {model,-17} {prefix,7} {first.CacheCreationInputTokens ?? 0,8} {second.CacheReadInputTokens ?? 0,11}  {(cached ? "igen" : "nem")}");
    }
}
Console.WriteLine();

// --- B. Sorrend és érvénytelenítés ---
Console.WriteLine("B. Sorrend és érvénytelenítés (töréspont az utolsó eszközön, a rendszerprompton és a dokumentum-üzeneten)");
string bNonce = Nonce();
string systemPrompt = "You are a careful science tutor. Answer questions about the provided article in two sentences. " + earthText[..3000];
string documentText = earthText;

Console.WriteLine($"   {"kérés",-48} {"input",6} {"írás",6} {"olvasás",8}");
await RunB("1. alap", tools: Tools(bNonce), system: systemPrompt, document: documentText, question: "What is Earth's mean radius?");
await RunB("2. ugyanaz még egyszer", tools: Tools(bNonce), system: systemPrompt, document: documentText, question: "What is Earth's mean radius?");
await RunB("3. más kérdés (a töréspont után)", tools: Tools(bNonce), system: systemPrompt, document: documentText, question: "How old is Earth?");
await RunB("4. „Please” a dokumentum elé (üzenet változik)", tools: Tools(bNonce), system: systemPrompt, document: "Please read this. " + documentText, question: "How old is Earth?");
await RunB("5. egy szó a rendszerpromptban (careful → precise)", tools: Tools(bNonce), system: systemPrompt.Replace("careful", "precise"), document: documentText, question: "How old is Earth?");
await RunB("6. egy szó az első eszköz leírásában", tools: Tools(bNonce, changed: true), system: systemPrompt, document: documentText, question: "How old is Earth?");
await RunB("7. vissza az eredetihez", tools: Tools(bNonce), system: systemPrompt, document: documentText, question: "How old is Earth?");
Console.WriteLine();

// --- C. Üzeneteken átívelő gyorsítótár ---
Console.WriteLine("C. Beszélgetés: a töréspont mindig csak az utolsó felhasználói üzeneten");
string cNonce = Nonce();
string[] userTurns =
[
    $"Run {cNonce}. Here is an article:\n\n{earthText}\n\nSummarize it in three sentences.",
    "Now list the three most surprising facts from it.",
    "Which of those facts would a ten-year-old find most interesting, and why?",
    "Write a one-sentence quiz question about that fact.",
];
List<string> assistantTurns = [];
Console.WriteLine($"   {"kör",-4} {"input",6} {"írás",6} {"olvasás",8}");
for (int turn = 0; turn < userTurns.Length; turn++)
{
    List<MessageParam> messages = [];
    for (int i = 0; i <= turn; i++)
    {
        bool last = i == turn;
        messages.Add(new UserMessageParam
        {
            Content = new List<ContentBlockParam> { new TextBlockParam { Text = userTurns[i], CacheControl = last ? breakpoint : null } },
        });
        if (!last)
            messages.Add(new AssistantMessageParam { Content = assistantTurns[i] });
    }
    (Usage usage, string answer) = await SendWithTextAsync(Params(system: null, messages: messages, maxTokens: 400));
    assistantTurns.Add(answer);
    Console.WriteLine($"   {turn + 1,-4} {usage.InputTokens,6} {usage.CacheCreationInputTokens ?? 0,6} {usage.CacheReadInputTokens ?? 0,8}");
}
Console.WriteLine();

// --- D. Töréspont képblokkon ---
Console.WriteLine("D. Töréspont képblokkon (prop1.png, kétszer)");
string imageBase64 = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "images", "prop1.png")));
for (int i = 1; i <= 2; i++)
{
    MessageCreateParams parameters = Params(system: null, messages:
    [
        new UserMessageParam
        {
            Content = new List<ContentBlockParam>
            {
                new ImageBlockParam { Source = new Base64ImageSource { Data = imageBase64, MediaType = MediaType.ImagePng }, CacheControl = breakpoint },
                new TextBlockParam { Text = "How many buildings do you see? Reply with a number." },
            },
        },
    ]);
    Usage usage = await SendAsync(parameters);
    Console.WriteLine($"   {i}. kérés: input {usage.InputTokens}, írás {usage.CacheCreationInputTokens ?? 0}, olvasás {usage.CacheReadInputTokens ?? 0}");
}
Console.WriteLine();

// --- E. Öt töréspont ---
Console.WriteLine("E. Öt töréspont egy kérésben");
try
{
    List<ContentBlockParam> blocks = Enumerable.Range(1, 5)
        .Select(i => (ContentBlockParam)new TextBlockParam { Text = $"Part {i}: " + earthText[..600], CacheControl = breakpoint })
        .ToList();
    await SendAsync(Params(system: null, messages: [new UserMessageParam { Content = blocks }]));
    Console.WriteLine("   Nem volt hiba.");
}
catch (AnthropicApiException exception)
{
    Console.WriteLine($"   {exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")}");
}
Console.WriteLine();

Console.WriteLine($"A teljes futás költsége: {totalCost * 100:0.00} cent");
Console.ReadLine();

// ---------------------------------------------------------------------------------------------

async Task RunB(string label, List<ToolUnion> tools, string system, string document, string question)
{
    MessageCreateParams parameters = Params(
        system: [new TextBlockParam { Text = system, CacheControl = breakpoint }],
        messages:
        [
            new UserMessageParam
            {
                Content = new List<ContentBlockParam>
                {
                    new TextBlockParam { Text = document, CacheControl = breakpoint },
                    new TextBlockParam { Text = question },
                },
            },
        ]) with { Tools = tools };
    Usage usage = await SendAsync(parameters);
    Console.WriteLine($"   {label,-48} {usage.InputTokens,6} {usage.CacheCreationInputTokens ?? 0,6} {usage.CacheReadInputTokens ?? 0,8}");
}

// A 4. fejezet három eszközsémája; a nonce az első eszköz leírásának elejére kerül, a töréspont az utolsó eszközre.
static List<ToolUnion> Tools(string nonce, bool changed = false)
{
    Tool first = DateTimeTools.GetCurrentDateTimeSchema;
    string description = $"[run {nonce}] " + first.Description;
    if (changed)
        description = description.Replace("aktuális", "jelenlegi");
    return
    [
        first with { Description = description },
        DateTimeTools.AddDurationToDateTimeSchema,
        ReminderTools.SetReminderSchema with { CacheControl = new CacheControlEphemeral() },
    ];
}

static UserMessageParam User(string text) => new() { Content = text };

static MessageCreateParams Params(List<TextBlockParam>? system, List<MessageParam> messages, string model = Model, int maxTokens = 20)
{
    MessageCreateParams parameters = new()
    {
        Model = model,
        MaxTokens = maxTokens,
        Messages = messages,
        // Gondolkodás nélkül: a gondolkodási beállítás változása maga is érvényteleníti az üzenetek gyorsítótárát.
        Thinking = new ThinkingConfigDisabled(),
    };
    return system is null ? parameters : parameters with { System = system };
}

async Task<Usage> SendAsync(MessageCreateParams parameters, string model = Model) => (await SendWithTextAsync(parameters, model)).Usage;

async Task<(Usage Usage, string Text)> SendWithTextAsync(MessageCreateParams parameters, string model = Model)
{
    Message message = await client.Messages.Create(parameters);
    Usage u = message.Usage;
    // USD / millió token. Haiku 5.5: 0,10 / írás 0,125 / olvasás 0,01 / output 0,50; Haiku 4.5: 1 / 1,25 / 0,10 / 5.
    decimal scale = model == "claude-haiku-4-5" ? 10m : 1m;
    totalCost += scale * (u.InputTokens * 0.10m + (u.CacheCreationInputTokens ?? 0) * 0.125m + (u.CacheReadInputTokens ?? 0) * 0.01m + u.OutputTokens * 0.50m) / 1_000_000;
    string text = string.Concat(message.Content.Select(block => block.TryPickText(out TextBlock? t) ? t.Text : ""));
    return (u, text);
}
