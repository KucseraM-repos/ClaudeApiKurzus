#:package Anthropic@13.9.0
// A fájlalapú alkalmazás alapból PublishAot=true, ami kikapcsolja a reflexiós JSON-t; az SDK-nak ez kell.
#:property PublishAot=false

// 21. lecke: a projekt három korlátjának ellenőrzése eszközök nélkül, a Haiku 5.5-ön.
// Önálló .NET 10 fájlalapú alkalmazás: dotnet run 21-limitations-probe.cs

using System.Text;
using Anthropic;
using Anthropic.Models.Messages;

Console.OutputEncoding = Encoding.UTF8;

AnthropicClient client = new();

string[] questions =
[
    "Milyen nap van ma, és pontosan hány óra?",
    "Milyen dátum lesz 2026. november 20. után 137 nappal? Csak a dátumot írd le.",
    "Állíts be egy emlékeztetőt a fogorvosi időpontomra. Jövő csütörtök után egy héttel lesz.",
];

foreach (string question in questions)
{
    Message message = await client.Messages.Create(new MessageCreateParams
    {
        Model = "claude-haiku-5-5",
        MaxTokens = 16000,
        Messages = [new UserMessageParam { Content = question }],
    });

    string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    Console.WriteLine($"> {question}");
    Console.WriteLine(answer.Trim());
    Console.WriteLine($"[input: {message.Usage.InputTokens}, output: {message.Usage.OutputTokens}]");
    Console.WriteLine();
}

// Ellenőrzés: a helyes válasz a 2. kérdésre.
Console.WriteLine($"Helyes válasz a 2. kérdésre: {new DateOnly(2026, 11, 20).AddDays(137):yyyy. MM. dd.}");
