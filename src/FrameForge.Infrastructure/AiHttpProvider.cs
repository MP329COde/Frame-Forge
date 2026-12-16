using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

/// <summary>HTTP adapter for OpenAI-compatible and Anthropic Messages APIs. The key never leaves the Authorization header.</summary>
public sealed class AiHttpProvider : IAiProvider
{
    public const int MaxResponseBytes = 262_144;
    private const int MaxOutputTokens = 1024;
    private readonly AiProviderDefinition provider;
    private readonly Uri endpoint;
    private readonly string model;
    private readonly string? apiKey;
    private readonly HttpClient http;

    public AiHttpProvider(AiProviderDefinition provider, Uri endpoint, string model, string? apiKey, HttpClient http)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        this.http = http ?? throw new ArgumentNullException(nameof(http));
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200 || model.Any(char.IsControl))
        {
            throw new ArgumentException("Nom de modèle invalide.", nameof(model));
        }

        this.model = model.Trim();
        this.apiKey = string.IsNullOrEmpty(apiKey) ? null : apiKey;
    }

    public static HttpClient CreateHttpClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    })
    { Timeout = TimeSpan.FromSeconds(120) };

    public async Task<string> CompleteAsync(AiRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var anthropic = provider.Protocol == AiProtocol.AnthropicMessages;
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, anthropic ? "messages" : "chat/completions"));
        ApplyAuth(message, anthropic);
        message.Content = new StringContent(BuildBody(request, anthropic), Encoding.UTF8, "application/json");
        return await SendAsync(message, anthropic ? ReadAnthropic : ReadOpenAi, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "models"));
        ApplyAuth(message, provider.Protocol == AiProtocol.AnthropicMessages);
        var json = await SendAsync(message, static body => body, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var data = document.RootElement.GetProperty("data");
            return data.EnumerateArray()
                .Select(item => item.GetProperty("id").GetString())
                .OfType<string>()
                .Where(id => id.Length is > 0 and <= 200)
                .Take(200)
                .ToArray();
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new AiResponseException("Liste de modèles illisible.");
        }
    }

    private void ApplyAuth(HttpRequestMessage message, bool anthropic)
    {
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (apiKey is null)
        {
            return;
        }

        if (anthropic)
        {
            message.Headers.Add("x-api-key", apiKey);
            message.Headers.Add("anthropic-version", "2023-06-01");
        }
        else
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }

    private string BuildBody(AiRequest request, bool anthropic)
    {
        var body = anthropic
            ? (object)new
            {
                model,
                max_tokens = MaxOutputTokens,
                system = request.SystemPrompt,
                messages = new[] { new { role = "user", content = request.UserText } }
            }
            : new
            {
                model,
                max_tokens = MaxOutputTokens,
                temperature = 0,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = request.SystemPrompt },
                    new { role = "user", content = request.UserText }
                }
            };
        return JsonSerializer.Serialize(body);
    }

    private async Task<string> SendAsync(HttpRequestMessage message, Func<string, string> read, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new AiResponseException("Service d'IA injoignable. Vérifiez qu'il est démarré et que le point de terminaison est correct.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiResponseException("Délai dépassé en attendant le service d'IA.");
        }

        using (response)
        {
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                throw new AiResponseException("Redirection refusée : le service a tenté de rediriger la requête.");
            }

            var text = await ReadBoundedAsync(response, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                    ? " Clé refusée."
                    : "";
                throw new AiResponseException($"Le service d'IA a répondu {(int)response.StatusCode}.{detail}");
            }

            return read(text);
        }
    }

    private static async Task<string> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new AiResponseException("Réponse rejetée : trop volumineuse.");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static string ReadOpenAi(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
            return document.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()
                ?? throw new AiResponseException("Réponse vide du modèle.");
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiResponseException("Réponse du service d'IA illisible.");
        }
    }

    private static string ReadAnthropic(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 32 });
            var text = new StringBuilder();
            foreach (var block in document.RootElement.GetProperty("content").EnumerateArray())
            {
                if (block.GetProperty("type").GetString() == "text")
                {
                    text.Append(block.GetProperty("text").GetString());
                }
            }

            return text.Length > 0 ? text.ToString() : throw new AiResponseException("Réponse vide du modèle.");
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new AiResponseException("Réponse du service d'IA illisible.");
        }
    }
}
