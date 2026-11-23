using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;

// 31. lecke: The web search tool – a szerveroldali webes keresés.
// A sémán kívül semmit nem írunk: a keresést az Anthropic szervere futtatja, a válaszban pedig ott a keresőkifejezés
// (server_tool_use), a találatok (web_search_tool_result) és a hivatkozások (citations a szövegblokkokon).
// A Haiku 5.5 a web_search_20250305 változatot ismeri; a dinamikus szűrésű 20260209 csak a nagyobb modelleken van.

Console.OutputEncoding = Encoding.UTF8;

ClaudeChat chat = new(new AnthropicClient());

// A kurzus sémája: legfeljebb 5 keresés egy kérésen belül.
ToolUnion webSearch = new(new WebSearchTool20250305 { MaxUses = 5 });
// Domainkorlátozás: csak a nih.gov (PubMed) találatai számítanak.
ToolUnion nihSearch = new(new WebSearchTool20250305 { MaxUses = 5, AllowedDomains = ["nih.gov"] });

long totalSearches = 0;

// 1. Friss információ, majd egy követő kérdés ugyanabban a beszélgetésben: a keresési blokkoknak vissza kell menniük.
await AskAsync([webSearch],
    "Mi a .NET legfrissebb stabil kiadása, mikor jelent meg, és mi a három legfontosabb újdonsága? Röviden.",
    "És meddig kap támogatást ez a verzió?");

// 2. A kurzus példája: edzéstanács, csak megbízható orvosi forrásból.
await AskAsync([nihSearch],
    "Milyen gyakorlatok a leghatékonyabbak térdartrózis okozta fájdalom csökkentésére? Röviden, pontokba szedve.");

// 3. Keresés nélkül is megválaszolható kérdés: a modell maga dönti el, kell-e keresni.
await AskAsync([webSearch],
    "Mi a különbség a C# record és class között? Két mondatban.");

decimal tokenCost = chat.InputTokens * 0.10m / 1_000_000 + chat.OutputTokens * 0.50m / 1_000_000;
decimal searchCost = totalSearches * 10m / 1000;
Console.WriteLine($"Összesen: {chat.InputTokens} input / {chat.OutputTokens} output token, {totalSearches} keresés");
Console.WriteLine($"Költség: tokenek {tokenCost * 100:0.00} cent + keresések {searchCost * 100:0.00} cent (10 USD / 1000 keresés)");

Console.ReadLine();

// Egy beszélgetés: minden kérdés a korábbi előzményre épül. Kliensoldali eszköz nincs, a ciklus csak a pause_turn
// miatt kell (ha a szerver a saját keresési korlátjánál megáll, újraküldéssel folytatja).
async Task AskAsync(ToolUnion[] tools, params string[] questions)
{
    List<MessageParam> messages = [];

    foreach (string question in questions)
    {
        Console.WriteLine($"> {question}");
        ClaudeChat.AddUserMessage(messages, question);

        List<Source> sources = [];
        StringBuilder answer = new();

        Message final = await chat.RunConversationAsync(
            messages,
            tools,
            runTool: toolUse => throw new InvalidOperationException($"Váratlan kliensoldali eszközkérés: {toolUse.Name}"),
            onResponse: response =>
            {
                long searches = response.Usage.ServerToolUse?.WebSearchRequests ?? 0;
                totalSearches += searches;
                Console.WriteLine($"   válasz: StopReason {response.StopReason}, {response.Usage.InputTokens} input / {response.Usage.OutputTokens} output token, {searches} keresés");
                Console.WriteLine($"   blokkok: {string.Join(", ", response.Content.Select(BlockLabel))}");
                Render(response, answer, sources);
            });

        Console.WriteLine();
        Console.WriteLine(answer.ToString().Trim());
        if (sources.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Források:");
            foreach (Source source in sources)
                Console.WriteLine($"   [{source.Number}] {source.Title} – {source.Url}{Environment.NewLine}       „{Shorten(source.CitedText, 160)}”");
        }
        Console.WriteLine();
    }
}

// A blokkok a válasz sorrendjében: a keresés és a találatai közvetlenül a szöveg előtt állnak, amelyik rájuk épül.
void Render(Message response, StringBuilder answer, List<Source> sources)
{
    foreach (ContentBlock block in response.Content)
    {
        if (block.TryPickServerToolUse(out _))
        {
            // A server_tool_use input mezője: {"query": "..."}.
            string query = block.Json.GetProperty("input").GetProperty("query").GetString() ?? "";
            Console.WriteLine($"   keresés: „{query}”");
        }
        else if (block.TryPickWebSearchToolResult(out WebSearchToolResultBlock? result))
        {
            if (result.Content.TryPickWebSearchResultBlocks(out IReadOnlyList<WebSearchResultBlock>? hits))
            {
                Console.WriteLine($"   találatok ({hits.Count}):");
                foreach (WebSearchResultBlock hit in hits)
                    Console.WriteLine($"     - {Shorten(hit.Title, 80)} ({Host(hit.Url)}{(hit.PageAge is { } age ? ", " + age : "")})");
            }
            else if (result.Content.TryPickError(out WebSearchToolResultError? error))
                Console.WriteLine($"   keresési hiba: {error.ErrorCode}");
        }
        else if (block.TryPickText(out TextBlock? text))
        {
            answer.Append(text.Text);

            // Hivatkozás: a forrás számát a szövegrész után írjuk, ahogy egy felület is jelölné.
            foreach (TextCitation citation in text.Citations ?? [])
            {
                if (!citation.TryPickCitationsWebSearchResultLocation(out CitationsWebSearchResultLocation? location))
                    continue;
                Source? source = sources.FirstOrDefault(s => s.Url == location.Url);
                if (source is null)
                {
                    source = new Source(sources.Count + 1, location.Title ?? Host(location.Url), location.Url, location.CitedText);
                    sources.Add(source);
                }
                answer.Append($"[{source.Number}]");
            }
        }
    }
}

static string BlockLabel(ContentBlock block)
{
    string type = block.Json.GetProperty("type").GetString() ?? "?";
    return block.TryPickText(out TextBlock? text) && text.Citations is { Count: > 0 } citations
        ? $"{type}({citations.Count} hiv.)"
        : type;
}

static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri.Host : url;

static string Shorten(string text, int max)
{
    string oneLine = text.ReplaceLineEndings(" ");
    return oneLine.Length <= max ? oneLine : oneLine[..max] + "…";
}

record Source(int Number, string Title, string Url, string CitedText);
