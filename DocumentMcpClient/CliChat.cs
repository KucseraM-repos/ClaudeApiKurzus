using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace DocumentMcpClient;

/// <summary>
/// A kurzus <c>core/chat.py</c> + <c>core/cli_chat.py</c> megfelelője: a beszélgetés előzménye, a lekérdezés
/// előkészítése (<c>@dokumentum</c> említések, <c>/parancs</c> promptok) és az eszközciklus az MCP eszközökkel.
/// </summary>
/// <param name="documentClient">A dokumentumszerver kliense (erőforrások, promptok).</param>
/// <param name="clients">Az összes MCP kliens; az eszközök ezekből jönnek.</param>
/// <param name="chat">A Claude-hívási réteg (a <c>ClaudeApiKurzus</c> projektből linkelve).</param>
public sealed class CliChat(McpDocumentClient documentClient, IReadOnlyList<McpDocumentClient> clients, ClaudeChat chat)
{
    private readonly List<MessageParam> _messages = [];

    /// <summary>Minden modellválasz után meghívódik: kör sorszáma, válasz.</summary>
    public Action<int, Message>? OnResponse { get; init; }

    /// <summary>Minden eszközhívás után meghívódik: kérés, eredmény, hiba-e.</summary>
    public Action<ToolUseBlock, string, bool>? OnToolResult { get; init; }

    /// <summary>Az eszközhívások haladásértesítéseinek fogadója (MCP: Advanced topics, 3. lecke); minden hívásnál átadjuk.</summary>
    public IProgress<ModelContextProtocol.ProgressNotificationValue>? Progress { get; init; }

    public Task<IList<McpClientPrompt>> ListPromptsAsync() => documentClient.ListPromptsAsync();

    /// <summary>A dokumentumok azonosítói a <c>docs://documents</c> erőforrásból (a kurzusban az automatikus kiegészítéshez).</summary>
    public async Task<List<string>> ListDocumentIdsAsync(CancellationToken cancellationToken = default) =>
        await documentClient.ReadResourceAsync<List<string>>("docs://documents", cancellationToken) ?? [];

    /// <summary>
    /// Egy felhasználói kérés teljes feldolgozása: előkészítés, majd az eszközciklus (4. fejezet), amíg Claude
    /// eszközt kér. A végső válasz szövegét adja vissza.
    /// </summary>
    public async Task<string> RunAsync(string query, CancellationToken cancellationToken = default)
    {
        await ProcessQueryAsync(query, cancellationToken);

        List<ToolUnion> tools = await ToolManager.GetAllToolsAsync(clients, cancellationToken);
        int turn = 0;
        Message final = await chat.RunConversationAsync(
            _messages,
            tools,
            toolUse => ToolManager.ExecuteToolRequestAsync(clients, toolUse, Progress, cancellationToken),
            onResponse: response => OnResponse?.Invoke(++turn, response),
            onToolResult: OnToolResult);
        return ClaudeChat.TextFromMessage(final);
    }

    private async Task ProcessQueryAsync(string query, CancellationToken cancellationToken)
    {
        if (await ProcessCommandAsync(query, cancellationToken))
            return;

        string addedResources = await ExtractResourcesAsync(query, cancellationToken);

        // A kurzus promptja szó szerint, hogy a viselkedés összevethető legyen.
        string prompt = $"""
            The user has a question:
            <query>
            {query}
            </query>

            The following context may be useful in answering their question:
            <context>
            {addedResources}
            </context>

            Note the user's query might contain references to documents like "@report.docx". The "@" is only
            included as a way of mentioning the doc. The actual name of the document would be "report.docx".
            If the document content is included in this prompt, you don't need to use an additional tool to read the document.
            Answer the user's question directly and concisely. Start with the exact information they need.
            Don't refer to or mention the provided context in any way - just use it to inform your answer.
            """;

        ClaudeChat.AddUserMessage(_messages, prompt);
    }

    // „/parancs dokumentum”: a szerver promptja (55–56. lecke) kerül az előzménybe a felhasználó szövege helyett.
    private async Task<bool> ProcessCommandAsync(string query, CancellationToken cancellationToken)
    {
        if (!query.StartsWith('/'))
            return false;

        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
            throw new ArgumentException("A parancs után meg kell adni a dokumentum azonosítóját, pl. /format report.pdf");

        IList<PromptMessage> promptMessages = await documentClient.GetPromptAsync(
            words[0][1..], new Dictionary<string, object?> { ["doc_id"] = words[1] }, cancellationToken);
        _messages.AddRange(promptMessages.Select(ToMessageParam));
        return true;
    }

    // „@dokumentum” említések: a dokumentum tartalma erőforrásként (53–54. lecke) bekerül a promptba.
    private async Task<string> ExtractResourcesAsync(string query, CancellationToken cancellationToken)
    {
        HashSet<string> mentions = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.StartsWith('@'))
            .Select(word => word[1..])
            .ToHashSet(StringComparer.Ordinal);
        if (mentions.Count == 0)
            return string.Empty;

        List<string> documentIds = await ListDocumentIdsAsync(cancellationToken);

        List<string> parts = [];
        foreach (string documentId in documentIds.Where(mentions.Contains))
        {
            string? content = await documentClient.ReadResourceAsync<string>($"docs://documents/{documentId}", cancellationToken);
            parts.Add($"\n<document id=\"{documentId}\">\n{content}\n</document>\n");
        }
        return string.Concat(parts);
    }

    private static MessageParam ToMessageParam(PromptMessage message)
    {
        string text = message.Content is TextContentBlock textBlock ? textBlock.Text : string.Empty;
        return message.Role == Role.User
            ? new UserMessageParam { Content = text }
            : new AssistantMessageParam { Content = text };
    }
}
