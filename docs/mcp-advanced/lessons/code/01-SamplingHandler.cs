using Anthropic.Models.Messages;
using ClaudeApiKurzus.Claude;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace DocumentMcpClient;

/// <summary>
/// A kurzus <c>sampling_callback</c>-jének megfelelője (MCP: Advanced topics, 1. lecke): amikor egy MCP szerver
/// szöveggenerálást kér (<c>sampling/createMessage</c>), a kliens hívja meg helyette Claude-ot, a saját API-kulcsával.
/// </summary>
/// <remarks>
/// A kurzus figyelmeztet: a callback minden kérést elfogad, és mindegyik a mi API-kulcsunkra megy. Ezért itt
/// minden kérés előtt a jóváhagyó függvény dönt (a CLI-ben a felhasználó), és egy munkamenetben legfeljebb
/// <paramref name="maxRequests"/> kérés teljesül, hogy egy idegen szerver ne tudjon korlátlanul költeni.
/// </remarks>
/// <param name="chat">A Claude-hívási réteg; a sampling tokenjei is ennek a számlálójába kerülnek.</param>
/// <param name="model">A modell neve, a válaszban visszaküldjük a szervernek (<c>CreateMessageResult.Model</c>).</param>
/// <param name="approve">Jóváhagyás: <c>true</c>, ha a kérés teljesülhet.</param>
/// <param name="maxRequests">A munkamenetben teljesíthető sampling-kérések felső korlátja.</param>
public sealed class SamplingHandler(ClaudeChat chat, string model, Func<CreateMessageRequestParams, bool> approve, int maxRequests = 10)
{
    private int _served;

    /// <summary>Eddig teljesített sampling-kérések száma.</summary>
    public int Served => Volatile.Read(ref _served);

    /// <summary>
    /// Az SDK <c>McpClientHandlers.SamplingHandler</c> aláírása. A kivétel hibaválaszként megy vissza a szervernek,
    /// ott a <c>SampleAsync</c> <see cref="McpException"/>-t dob.
    /// </summary>
    public async ValueTask<CreateMessageResult> HandleAsync(
        CreateMessageRequestParams? request,
        IProgress<ProgressNotificationValue> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Served >= maxRequests)
            throw new McpException($"Sampling request limit reached ({maxRequests} per session).");
        if (!approve(request))
            throw new McpException("User rejected sampling request");

        // A szerver üzenetei Claude üzeneteivé (a Python chat(params.messages) megfelelője). Kép- és hangtartalmat nem fogadunk.
        List<MessageParam> messages = request.Messages.Select(ToMessageParam).ToList();

        // A MaxTokenst a specifikáció szerint tiszteletben kell tartani; a gondolkodás is ebből a keretből fogy.
        ChatResponse response = await chat.SendAsync(messages, system: request.SystemPrompt, maxTokens: request.MaxTokens);
        Interlocked.Increment(ref _served);

        return new CreateMessageResult
        {
            Role = Role.Assistant,
            Model = model,
            Content = [new TextContentBlock { Text = response.Text }],
            StopReason = response.Truncated ? "maxTokens" : "endTurn",
        };
    }

    private static MessageParam ToMessageParam(SamplingMessage message)
    {
        string text = string.Concat(message.Content.Select(block => block is TextContentBlock textBlock
            ? textBlock.Text
            : throw new McpException($"Unsupported sampling content: {block.Type}")));
        return message.Role == Role.User
            ? new UserMessageParam { Content = text }
            : new AssistantMessageParam { Content = text };
    }
}
