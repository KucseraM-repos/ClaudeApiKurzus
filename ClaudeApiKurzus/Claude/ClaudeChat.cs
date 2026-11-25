using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace ClaudeApiKurzus.Claude;

/// <summary>
/// Vékony réteg az Anthropic SDK fölött: egy hívás, a tokenhasználat összesítése, csonkaság jelzése.
/// Párhuzamos hívásokból is biztonságosan használható.
/// </summary>
public sealed class ClaudeChat(AnthropicClient client, string model = "claude-haiku-5-5")
{
    private long _inputTokens;
    private long _outputTokens;

    /// <summary>Az eddigi hívások összes input tokenje.</summary>
    public long InputTokens => Interlocked.Read(ref _inputTokens);

    /// <summary>Az eddigi hívások összes output tokenje (a gondolkodással együtt).</summary>
    public long OutputTokens => Interlocked.Read(ref _outputTokens);

    /// <summary>Elküldi a beszélgetést, és a válasz szövegét asszisztensüzenetként a listához fűzi.</summary>
    public async Task<ChatResponse> SendAsync(
        List<MessageParam> messages,
        string? system = null,
        OutputConfig? outputConfig = null,
        int maxTokens = 4000)
    {
        MessageCreateParams parameters = new()
        {
            Model = model,
            // A gondolkodás tokenjei is ebből a keretből fogynak.
            MaxTokens = maxTokens,
            Messages = messages,
        };

        if (system is not null)
            parameters = parameters with { System = system };
        if (outputConfig is not null)
            parameters = parameters with { OutputConfig = outputConfig };

        Message message = await client.Messages.Create(parameters);
        Interlocked.Add(ref _inputTokens, message.Usage.InputTokens);
        Interlocked.Add(ref _outputTokens, message.Usage.OutputTokens);

        // Ha a válasz nem normálisan ért véget, a JSON csonka vagy hiányos lehet.
        if (outputConfig is not null && message.StopReason != StopReason.EndTurn)
            throw new InvalidOperationException($"A strukturált válasz nem teljes, a leállás oka: {message.StopReason}");

        // A szöveg előtt ThinkingBlock is állhat, ezért csak a TextBlockokat fűzzük össze.
        string answer = string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        AddAssistantMessage(messages, answer);
        return new ChatResponse(answer, message.StopReason == StopReason.MaxTokens, message.Usage.OutputTokens);
    }

    /// <summary>Strukturált hívás: a választ a megadott típusra deszerializálja.</summary>
    public async Task<T> SendJsonAsync<T>(List<MessageParam> messages, OutputConfig outputConfig, int maxTokens = 4000)
    {
        ChatResponse response = await SendAsync(messages, outputConfig: outputConfig, maxTokens: maxTokens);
        return JsonSerializer.Deserialize<T>(response.Text)
            ?? throw new InvalidOperationException($"A válasz nem deszerializálható erre: {typeof(T).Name}");
    }

    /// <summary>
    /// Eszközökkel hívja a modellt, és a válasz minden blokkját (gondolkodás, szöveg, eszközkérés)
    /// asszisztensüzenetként a listához fűzi. A teljes <see cref="Message"/>-et adja vissza, mert a hívónak
    /// a <see cref="Message.StopReason"/> és a <see cref="ToolUseBlock"/>-ok is kellenek.
    /// </summary>
    /// <param name="thinking">
    /// Gondolkodási beállítás (39. lecke): <see cref="ThinkingConfigAdaptive"/> (a Haiku 5.5 alapértelmezése, opcionálisan
    /// <c>Display = Display.Summarized</c>-dal, hogy a gondolkodás összefoglalója is látszódjon) vagy
    /// <see cref="ThinkingConfigDisabled"/>. A régi <c>budget_tokens</c> a Haiku 5.5-ön 400-as hibát ad.
    /// </param>
    /// <param name="effort">A gondolkodás és a válasz mélysége (low … max); a Haiku 5.5 alapértelmezése a medium.</param>
    public async Task<Message> CreateAsync(
        List<MessageParam> messages,
        IReadOnlyList<ToolUnion>? tools = null,
        string? system = null,
        int maxTokens = 16000,
        ThinkingConfigParam? thinking = null,
        Effort? effort = null)
    {
        MessageCreateParams parameters = new()
        {
            Model = model,
            MaxTokens = maxTokens,
            Messages = messages,
        };

        if (tools is { Count: > 0 })
            parameters = parameters with { Tools = tools.ToList() };
        if (system is not null)
            parameters = parameters with { System = system };
        if (thinking is not null)
            parameters = parameters with { Thinking = thinking };
        if (effort is { } effortValue)
            parameters = parameters with { OutputConfig = new OutputConfig { Effort = effortValue } };

        Message message = await client.Messages.Create(parameters);
        Interlocked.Add(ref _inputTokens, message.Usage.InputTokens);
        Interlocked.Add(ref _outputTokens, message.Usage.OutputTokens);

        AddAssistantMessage(messages, message);
        return message;
    }

    /// <summary>
    /// Eszközhasználati ciklus (27. lecke): addig hívja a modellt, amíg az eszközt kér, a kért eszközöket lefuttatja,
    /// és az eredményeket visszaküldi. A végső (nem eszközkérő) választ adja vissza; a teljes előzmény a
    /// <paramref name="messages"/> listában marad.
    /// </summary>
    /// <param name="runTool">Egy eszközkérés végrehajtása; a kimenetet szövegként adja. A kivétel hibás eredmény lesz.</param>
    /// <param name="onResponse">Minden modellválasz után meghívódik (naplózás, megjelenítés).</param>
    /// <param name="maxTurns">Ennyi modellhívás után a ciklus kivétellel leáll, hogy egy beragadt modell ne égessen végtelen tokent.</param>
    public async Task<Message> RunConversationAsync(
        List<MessageParam> messages,
        IReadOnlyList<ToolUnion> tools,
        Func<ToolUseBlock, Task<string>> runTool,
        string? system = null,
        Action<Message>? onResponse = null,
        Action<ToolUseBlock, string, bool>? onToolResult = null,
        int maxTurns = 10)
    {
        for (int turn = 1; ; turn++)
        {
            Message response = await CreateAsync(messages, tools, system);
            onResponse?.Invoke(response);

            // A leállás oka mondja meg, kell-e eszközt futtatni; a szöveg tartalma nem számít.
            // A pause_turn (31. lecke): a szerveroldali eszközciklus (pl. webes keresés) elérte a saját korlátját.
            // Ilyenkor nincs teendőnk, csak újra el kell küldeni az előzményt, és a szerver ott folytatja.
            if (response.StopReason != StopReason.ToolUse && response.StopReason != StopReason.PauseTurn)
                return response;

            if (turn == maxTurns)
                throw new InvalidOperationException($"A modell {maxTurns} hívás után sem fejezte be a választ; a ciklus leállt.");

            if (response.StopReason == StopReason.ToolUse)
                AddUserMessage(messages, await RunToolsAsync(response, runTool, onToolResult));
        }
    }

    /// <summary>
    /// A válasz minden tool_use blokkjára pontosan egy tool_result blokkot készít, ugyanazzal az azonosítóval.
    /// Az eszköz kivételét nem dobja tovább: <c>is_error = true</c>-val a modellhez kerül, hogy javíthasson.
    /// </summary>
    public static async Task<List<ContentBlockParam>> RunToolsAsync(
        Message message,
        Func<ToolUseBlock, Task<string>> runTool,
        Action<ToolUseBlock, string, bool>? onToolResult = null)
    {
        List<ContentBlockParam> results = [];

        foreach (ContentBlock block in message.Content)
        {
            if (!block.TryPickToolUse(out ToolUseBlock? toolUse))
                continue;

            string content;
            bool isError;
            try
            {
                content = await runTool(toolUse);
                isError = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Csak az üzenet megy a modellnek, a stack trace nem: az nem segít neki, és belső részleteket fedne fel.
                content = $"Hiba: {ex.Message}";
                isError = true;
            }

            results.Add(new ToolResultBlockParam { ToolUseID = toolUse.ID, Content = content, IsError = isError });
            onToolResult?.Invoke(toolUse, content, isError);
        }

        return results;
    }

    /// <summary>
    /// A válasz szöveges blokkjait sortöréssel összefűzi; a gondolkodást és az eszközkéréseket kihagyja (26. lecke).
    /// Eszközhasználatnál egy válaszban több szövegblokk is lehet, pl. az eszközkérés előtt és után.
    /// </summary>
    public static string TextFromMessage(Message message) =>
        string.Join("\n", message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)).Trim();

    public static void AddUserMessage(List<MessageParam> messages, string text) =>
        messages.Add(new UserMessageParam { Content = text });

    /// <summary>Többblokkos felhasználói üzenet, például eszközeredmények (25. lecke).</summary>
    public static void AddUserMessage(List<MessageParam> messages, List<ContentBlockParam> blocks) =>
        messages.Add(new UserMessageParam { Content = blocks });

    public static void AddAssistantMessage(List<MessageParam> messages, string text) =>
        messages.Add(new AssistantMessageParam { Content = text });

    /// <summary>A modell teljes válaszát fűzi az előzményhez, minden blokkjával együtt.</summary>
    public static void AddAssistantMessage(List<MessageParam> messages, Message response) =>
        messages.Add(new AssistantMessageParam { Content = ToParams(response.Content) });

    /// <summary>
    /// A válasz blokkjait kérésoldali blokkokká alakítja. A Python SDK-ban a <c>response.content</c> egy az egyben
    /// visszaküldhető, a C# SDK-ban nincs <c>.ToParam()</c>, ezért típusonként kell újraépíteni.
    /// </summary>
    /// <exception cref="NotSupportedException">Ismeretlen blokktípusnál; csendben elhagyni rosszabb lenne.</exception>
    public static List<ContentBlockParam> ToParams(IReadOnlyList<ContentBlock> content)
    {
        List<ContentBlockParam> blocks = [];

        foreach (ContentBlock block in content)
        {
            // A hivatkozásos szöveget (31. lecke) nyers JSON-ból építjük újra, hogy a citations is visszamenjen.
            if (block.TryPickText(out TextBlock? text))
                blocks.Add(text.Citations is { Count: > 0 } ? TextBlockParam.FromRawUnchecked(Raw(block)) : new TextBlockParam { Text = text.Text });
            // A gondolkodást az aláírással együtt vissza kell adni, különben eszközhasználat közben az API elutasítja.
            else if (block.TryPickThinking(out ThinkingBlock? thinking))
                blocks.Add(new ThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
            else if (block.TryPickRedactedThinking(out RedactedThinkingBlock? redacted))
                blocks.Add(new RedactedThinkingBlockParam { Data = redacted.Data });
            else if (block.TryPickToolUse(out ToolUseBlock? toolUse))
                blocks.Add(new ToolUseBlockParam { ID = toolUse.ID, Name = toolUse.Name, Input = toolUse.Input });
            // Szerveroldali eszköz (webes keresés, 31. lecke): a keresés és a találatok (titkosított tartalommal)
            // változatlanul mennek vissza, különben a modell a következő körben nem hivatkozhat rájuk.
            else if (block.TryPickServerToolUse(out _))
                blocks.Add(ServerToolUseBlockParam.FromRawUnchecked(Raw(block)));
            else if (block.TryPickWebSearchToolResult(out _))
                blocks.Add(WebSearchToolResultBlockParam.FromRawUnchecked(Raw(block)));
            else
                throw new NotSupportedException($"Nem kezelt válaszblokk: {block.Json}");
        }

        return blocks;

        static IReadOnlyDictionary<string, JsonElement> Raw(ContentBlock block) =>
            block.Json.Deserialize<Dictionary<string, JsonElement>>()!;
    }

    /// <summary>Olyan objektumsémát készít, amelyben minden mező kötelező, és más mező nem lehet.</summary>
    public static OutputConfig CreateObjectOutputConfig(IReadOnlyDictionary<string, object> properties) => new()
    {
        Format = new JsonOutputFormat
        {
            Schema = new Dictionary<string, JsonElement>
            {
                ["type"] = JsonSerializer.SerializeToElement("object"),
                ["properties"] = JsonSerializer.SerializeToElement(properties),
                ["required"] = JsonSerializer.SerializeToElement(properties.Keys),
                ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
            },
        },
    };

    /// <summary>JSON-séma egy szövegtömbhöz.</summary>
    public static Dictionary<string, object> StringArraySchema() => new()
    {
        ["type"] = "array",
        ["items"] = new { type = "string" },
    };
}

/// <summary>Egy modellhívás eredménye.</summary>
/// <param name="Text">A válasz szövege (csak a TextBlockok, a gondolkodás nélkül).</param>
/// <param name="Truncated">Igaz, ha a válasz a MaxTokens korlát miatt megszakadt.</param>
/// <param name="OutputTokens">A hívás output tokenjei, a gondolkodással együtt; ebből látszik, mennyi ment el gondolkodásra.</param>
public sealed record ChatResponse(string Text, bool Truncated, long OutputTokens);
