using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClinicApp.Api.Modules.Messaging.Channels;

/// <summary>Una plantilla tal como está en Meta.</summary>
public sealed record WhatsAppTemplateInfo(string Name, string Language, string Status, string? RejectedReason, string? Body);

/// <summary>El número de WhatsApp de la clínica en Meta.</summary>
public sealed record WhatsAppPhoneInfo(string? DisplayPhoneNumber, string? VerifiedName, string? QualityRating);

/// <summary>Meta respondió con un error (o no respondió). <see cref="Code"/>: el código de Meta, o el estado HTTP.</summary>
public sealed class WhatsAppApiException(string message, string? code, HttpStatusCode? status, Exception? inner = null)
    : Exception(message, inner)
{
    public string? Code { get; } = code;
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// Cliente de la API Cloud de Meta (MSG-03, § 4.2): enviar una plantilla, leer el estado de las plantillas y los datos
/// del número, siempre con la cuenta de una clínica (MC-04). Usa el cliente HTTP con nombre <see cref="HttpClientName"/>
/// (tiempo máximo 15 s); las pruebas le cambian el manejador por uno falso.
/// </summary>
public sealed class WhatsAppClient(IHttpClientFactory httpClients, TimeProvider time)
{
    public const string HttpClientName = "whatsapp";

    /// <summary>Códigos de Meta de límite de envío: se reintentan (W5).</summary>
    private static readonly HashSet<string> RateLimitCodes = ["4", "80007", "130429", "131048", "131056", "133016"];

    /// <summary>Token inválido o vencido: se reintenta, para que alcance a corregirse sin perder el mensaje (W5).</summary>
    private const string InvalidTokenCode = "190";

    private static readonly TimeSpan PhoneInfoLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Los datos de cada número, 10 minutos (MC-04: por número, no uno solo para el servidor).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (WhatsAppPhoneInfo Info, DateTimeOffset Expires)> _phoneInfo = new();

    /// <summary>
    /// Envía la plantilla <paramref name="name"/> a <paramref name="to"/> (<c>+593…</c>) con los parámetros en orden.
    /// Devuelve el <c>wamid</c>. Si no se puede, lanza <see cref="ChannelException"/>, que dice si se reintenta (W5).
    /// </summary>
    public async Task<string> SendTemplateAsync(WhatsAppAccount account, string to, string name, string language, IReadOnlyList<string> parameters, CancellationToken cancellationToken)
    {
        var template = new JsonObject { ["name"] = name, ["language"] = new JsonObject { ["code"] = language } };
        if (parameters.Count > 0)
        {
            template["components"] = new JsonArray(new JsonObject
            {
                ["type"] = "body",
                ["parameters"] = new JsonArray(parameters.Select(value => (JsonNode)new JsonObject { ["type"] = "text", ["text"] = value }).ToArray()),
            });
        }
        var body = new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["to"] = to.TrimStart('+'),
            ["type"] = "template",
            ["template"] = template,
        };

        try
        {
            var response = await SendAsync(account, HttpMethod.Post, $"{account.PhoneNumberId}/messages", body, cancellationToken);
            return response["messages"]?[0]?["id"]?.GetValue<string>()
                ?? throw new WhatsAppApiException("Meta no devolvió el id del mensaje.", null, HttpStatusCode.OK);
        }
        catch (WhatsAppApiException exception)
        {
            throw new ChannelException(exception.Message, IsRetryable(exception), exception.Code, exception);
        }
    }

    /// <summary>Las plantillas con ese nombre en la cuenta de WhatsApp Business (una por idioma).</summary>
    public async Task<List<WhatsAppTemplateInfo>> GetTemplatesAsync(WhatsAppAccount account, string name, CancellationToken cancellationToken)
    {
        var response = await SendAsync(account, HttpMethod.Get,
            $"{account.BusinessAccountId}/message_templates?name={Uri.EscapeDataString(name)}&fields=name,language,status,rejected_reason,components",
            null, cancellationToken);
        return (response["data"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(entry => new WhatsAppTemplateInfo(
                Text(entry["name"]) ?? "",
                Text(entry["language"]) ?? "",
                Text(entry["status"]) ?? "",
                Text(entry["rejected_reason"]) is { } reason && reason != "NONE" ? reason : null,
                (entry["components"] as JsonArray ?? []).OfType<JsonObject>()
                    .FirstOrDefault(component => string.Equals(Text(component["type"]), "BODY", StringComparison.OrdinalIgnoreCase))?["text"]?.GetValue<string>()))
            .ToList();
    }

    /// <summary>El número, el nombre verificado y la calidad. Se guarda 10 minutos (W, § 4.2).</summary>
    /// <remarks>Con <paramref name="fresh"/>, sin la copia guardada: para comprobar una cuenta antes de guardarla.</remarks>
    public async Task<WhatsAppPhoneInfo> GetPhoneInfoAsync(WhatsAppAccount account, CancellationToken cancellationToken, bool fresh = false)
    {
        var key = $"{account.PhoneNumberId}:{account.AccessToken.GetHashCode()}";
        if (!fresh && _phoneInfo.TryGetValue(key, out var cached) && cached.Expires > time.GetUtcNow()) return cached.Info;
        var response = await SendAsync(account, HttpMethod.Get, $"{account.PhoneNumberId}?fields=display_phone_number,verified_name,quality_rating", null, cancellationToken);
        var info = new WhatsAppPhoneInfo(Text(response["display_phone_number"]), Text(response["verified_name"]), Text(response["quality_rating"]));
        _phoneInfo[key] = (info, time.GetUtcNow().Add(PhoneInfoLifetime));
        return info;
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool IsRetryable(WhatsAppApiException exception) =>
        exception.Status is null
        || (int)exception.Status >= 500
        || exception.Status is HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized
        || (exception.Code is { } code && (RateLimitCodes.Contains(code) || code == InvalidTokenCode));

    private async Task<JsonNode> SendAsync(WhatsAppAccount account, HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, $"{account.ApiVersion}/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
        if (body is not null) request.Content = JsonContent.Create(body);

        HttpResponseMessage response;
        try
        {
            response = await httpClients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WhatsAppApiException("Meta no respondió a tiempo.", "timeout", null, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new WhatsAppApiException($"No se pudo conectar con Meta: {exception.Message}", "network", null, exception);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            JsonNode? json = null;
            try
            {
                json = text.Length > 0 ? JsonNode.Parse(text) : null;
            }
            catch (JsonException)
            {
                // Una respuesta que no es JSON (por ejemplo, la página de error de un proxy).
            }

            if (response.IsSuccessStatusCode && json is not null) return json;

            var error = json?["error"];
            var code = error?["code"]?.ToString() ?? ((int)response.StatusCode).ToString();
            var message = Text(error?["message"]) ?? $"HTTP {(int)response.StatusCode}";
            var details = Text(error?["error_data"]?["details"]);
            throw new WhatsAppApiException(
                $"WhatsApp ({code}): {message}{(details is null ? "" : $" — {details}")}", code, response.StatusCode);
        }
    }
}
