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

    public static void AddUserMessage(List<MessageParam> messages, string text) =>
        messages.Add(new UserMessageParam { Content = text });

    public static void AddAssistantMessage(List<MessageParam> messages, string text) =>
        messages.Add(new AssistantMessageParam { Content = text });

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
