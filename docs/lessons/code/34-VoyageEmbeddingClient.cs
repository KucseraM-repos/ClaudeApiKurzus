using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace ClaudeApiKurzus.Rag;

/// <summary>
/// VoyageAI embedding-kliens (34. lecke). Az Anthropicnak nincs saját embedding-modellje, a kurzus a VoyageAI-t
/// ajánlja. C#-hoz nincs hivatalos SDK, ezért a REST API-t (<c>POST /v1/embeddings</c>) közvetlenül hívjuk.
/// </summary>
public sealed class VoyageEmbeddingClient : IDisposable
{
    /// <summary>
    /// A Voyage 4-es generáció legjobb általános és többnyelvű modellje; 200 millió ingyenes token jár hozzá.
    /// (A kurzus voyage-3-large modellje már a régebbi generáció, ingyenes keret nélkül.)
    /// </summary>
    public const string DefaultModel = "voyage-4-large";

    private readonly HttpClient _http;

    /// <summary>A beállításokból (<c>VoyageAI:ApiKey</c>) létrehozott kliens.</summary>
    public static VoyageEmbeddingClient FromConfiguration(Microsoft.Extensions.Configuration.IConfiguration configuration, Action<string>? log = null) =>
        new(configuration["VoyageAI:ApiKey"]) { Log = log };

    /// <param name="apiKey">A Voyage API-kulcs; ha üres, a <c>VOYAGE_API_KEY</c> környezeti változóból.</param>
    /// <exception cref="InvalidOperationException">Ha sehol nincs API-kulcs.</exception>
    public VoyageEmbeddingClient(string? apiKey = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            apiKey = Environment.GetEnvironmentVariable("VOYAGE_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "Nincs VoyageAI API-kulcs. Másold be az appsettings.Local.json fájl VoyageAI:ApiKey mezőjébe (vagy állítsd be a VOYAGE_API_KEY környezeti változót).");

        _http = new HttpClient { BaseAddress = new Uri("https://api.voyageai.com/v1/") };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    // 3 kérés/perc mellett 20 mp a kérések közti minimum; egy kis ráhagyással.
    private static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromSeconds(21);
    private const int MaxRetries = 5;

    /// <summary>Opcionális napló (pl. a 429 miatti várakozásokhoz); a kliens maga nem ír a konzolra.</summary>
    public Action<string>? Log { get; init; }

    /// <summary>Az eddigi hívások összes tokenje (a Voyage ez alapján számláz).</summary>
    public long TotalTokens { get; private set; }

    /// <summary>
    /// A Python-lecke <c>generate_embedding</c> függvénye: egyetlen szöveg embeddingje.
    /// </summary>
    /// <param name="inputType">„query” (kérdés) vagy „document” (keresendő szöveg); null esetén nincs előtag.</param>
    public async Task<float[]> GenerateEmbeddingAsync(string text, string model = DefaultModel, string? inputType = "query", int? outputDimension = null) =>
        (await EmbedAsync([text], model, inputType, outputDimension))[0];

    /// <summary>
    /// Több szöveg embeddingje egy kérésben (legfeljebb 1000 elem). Az eredmény sorrendje megegyezik a bemenetével.
    /// </summary>
    /// <param name="inputType">
    /// A Voyage a szöveg elé illeszt egy utasítást: „query” → „Represent the query for retrieving supporting documents: ”,
    /// „document” → „Represent the document for retrieval: ”.
    /// </param>
    /// <param name="outputDimension">256, 512, 1024 (alapértelmezett) vagy 2048 a 4-es modelleknél.</param>
    /// <exception cref="HttpRequestException">Ha a Voyage hibát ad; az üzenet a válasz <c>detail</c> mezőjét tartalmazza.</exception>
    public async Task<float[][]> EmbedAsync(
        IReadOnlyList<string> inputs,
        string model = DefaultModel,
        string? inputType = null,
        int? outputDimension = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(inputs.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(inputs.Count, 1000);

        EmbeddingRequest request = new(inputs, model, inputType, outputDimension);
        HttpResponseMessage response = await _http.PostAsJsonAsync("embeddings", request, cancellationToken);

        // Fizetési mód nélkül a Voyage percenként 3 kérést és 10 ezer tokent enged; 429-nél várunk és újrapróbáljuk.
        for (int attempt = 1; response.StatusCode == HttpStatusCode.TooManyRequests && attempt <= MaxRetries; attempt++)
        {
            TimeSpan wait = response.Headers.RetryAfter?.Delta ?? DefaultRetryDelay;
            response.Dispose();
            Log?.Invoke($"VoyageAI 429 (kéréskorlát), várakozás {wait.TotalSeconds:0} mp, {attempt}. újrapróbálás");
            await Task.Delay(wait, cancellationToken);
            response = await _http.PostAsJsonAsync("embeddings", request, cancellationToken);
        }

        using HttpResponseMessage _ = response;
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"VoyageAI hiba ({(int)response.StatusCode} {response.StatusCode}): {body}", null, response.StatusCode);
        }

        EmbeddingResponse result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken)
            ?? throw new InvalidOperationException("Üres válasz a VoyageAI-tól.");
        TotalTokens += result.Usage.TotalTokens;

        // Az index mező adja a bemeneti sorrendet; nem támaszkodunk a tömb sorrendjére.
        return result.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToArray();
    }

    public void Dispose() => _http.Dispose();

    private sealed record EmbeddingRequest(
        [property: JsonPropertyName("input")] IReadOnlyList<string> Input,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input_type"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InputType,
        [property: JsonPropertyName("output_dimension"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OutputDimension);

    private sealed record EmbeddingResponse(
        [property: JsonPropertyName("data")] List<EmbeddingData> Data,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("usage")] EmbeddingUsage Usage);

    private sealed record EmbeddingData(
        [property: JsonPropertyName("embedding")] float[] Embedding,
        [property: JsonPropertyName("index")] int Index);

    private sealed record EmbeddingUsage([property: JsonPropertyName("total_tokens")] long TotalTokens);
}
