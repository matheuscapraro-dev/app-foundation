using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Foundation.Search;

/// <summary>
/// O modelo que transforma texto em vetor (embeddings), para a busca por significado. Qualquer API no
/// formato da OpenAI serve (<c>POST {BaseUrl}/embeddings</c>): OpenAI, Gemini, Azure, um servidor local.
/// Sem <see cref="ApiKey"/>, a busca é só por palavras.
/// </summary>
public sealed class EmbeddingOptions
{
    public const string SectionName = "Search:Embeddings";

    /// <summary>A dimensão da coluna no banco: mudar exige recriar a coluna e recalcular tudo.</summary>
    public const int Dimensions = 768;

    public Uri BaseUrl { get; init; } = new("https://api.openai.com/v1/");

    [Required]
    public string Model { get; init; } = "text-embedding-3-small";

    public string? ApiKey { get; init; }

    /// <summary>Quantos textos por chamada à API, ao indexar.</summary>
    [Range(1, 256)]
    public int BatchSize { get; init; } = 64;

    /// <summary>Quanto de cada texto vai para o modelo; o resto ainda vale na busca por palavras.</summary>
    [Range(500, 30_000)]
    public int MaxCharacters { get; init; } = 6_000;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// Texto vira vetor de <see cref="EmbeddingOptions.Dimensions"/> posições. O de fora é uma API no formato
/// da OpenAI; as provas do app registram um de mentira antes de <c>AddFoundationSearch</c>.
/// </summary>
public interface ITextEmbedder
{
    /// <summary>O modelo, gravado com cada vetor: vetor de modelo antigo é recalculado.</summary>
    string Model { get; }

    bool IsAvailable { get; }

    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

internal sealed class OpenAiCompatibleEmbedder(IHttpClientFactory clients, IOptions<EmbeddingOptions> options) : ITextEmbedder
{
    public const string HttpClientName = "foundation-search-embeddings";

    public string Model => options.Value.Model;

    public bool IsAvailable => options.Value.IsConfigured;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.BaseUrl, "embeddings"))
        {
            Content = JsonContent.Create(new EmbeddingRequest(settings.Model, texts, EmbeddingOptions.Dimensions)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);

        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken)
            ?? throw new InvalidOperationException("A API de embeddings respondeu vazio.");

        var vectors = body.Data.OrderBy(item => item.Index).Select(item => item.Embedding).ToList();
        if (vectors.Count != texts.Count || vectors.Any(vector => vector.Length != EmbeddingOptions.Dimensions))
        {
            throw new InvalidOperationException($"A API de embeddings não devolveu {texts.Count} vetores de {EmbeddingOptions.Dimensions} posições.");
        }

        return vectors;
    }

    private sealed record EmbeddingRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input")] IReadOnlyList<string> Input,
        [property: JsonPropertyName("dimensions")] int Dimensions);

    private sealed record EmbeddingResponse([property: JsonPropertyName("data")] IReadOnlyList<EmbeddingItem> Data);

    private sealed record EmbeddingItem(
        [property: JsonPropertyName("index")] int Index,
        [property: JsonPropertyName("embedding")] float[] Embedding);
}

/// <summary>O vetor no formato de texto que o pgvector lê (<c>'[0.1,0.2,…]'::vector</c>).</summary>
internal static class VectorText
{
    public static string Format(float[] vector)
    {
        var builder = new StringBuilder(vector.Length * 10).Append('[');
        for (var i = 0; i < vector.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append(vector[i].ToString("R", CultureInfo.InvariantCulture));
        }

        return builder.Append(']').ToString();
    }
}
