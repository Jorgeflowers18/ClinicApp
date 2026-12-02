using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>
/// La API Cloud de Meta en memoria (MSG-03): guarda cada petición y responde lo que se le pida. Las fallas son por
/// número de destino, para no afectar los mensajes de otras pruebas que comparten la base.
/// <list type="bullet">
/// <item><c>POST …/messages</c> → <c>{ messages: [{ id: "wamid.fake-…" }] }</c>, salvo una falla pedida con <see cref="FailFor"/>;</item>
/// <item><c>GET …/message_templates?name=</c> → las plantillas de <see cref="Templates"/> con ese nombre;</item>
/// <item><c>GET {phone-number-id}</c> → los datos del número.</item>
/// </list>
/// </summary>
public sealed class FakeMetaHandler : HttpMessageHandler
{
    public sealed record Request(HttpMethod Method, string Path, string Query, string? Authorization, JsonNode? Body);

    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _failures = new();

    public ConcurrentQueue<Request> Requests { get; } = new();

    /// <summary>Tokens que Meta rechaza (error 190), para probar que se comprueba la cuenta antes de guardarla (MC-04).</summary>
    public ConcurrentDictionary<string, bool> InvalidTokens { get; } = new();

    /// <summary>Plantillas que "existen" en Meta, por nombre: <c>{ name, language, status, rejected_reason, components }</c>.</summary>
    public ConcurrentDictionary<string, JsonObject> Templates { get; } = new();

    /// <summary>
    /// Desde ahora, todo envío a <paramref name="to"/> (sin <c>+</c>, como lo manda la app) responde lo que devuelva
    /// <paramref name="respond"/>, que también puede lanzar (sin conexión, tiempo agotado).
    /// </summary>
    public void FailFor(string to, Func<HttpResponseMessage> respond) => _failures[to.TrimStart('+')] = respond;

    public void Recover(string to) => _failures.TryRemove(to.TrimStart('+'), out _);

    /// <summary>Los envíos a <paramref name="to"/>, en orden.</summary>
    public List<JsonNode> SentTo(string to) => Requests
        .Where(request => request.Method == HttpMethod.Post && request.Path.EndsWith("/messages") && request.Body?["to"]?.GetValue<string>() == to.TrimStart('+'))
        .Select(request => request.Body!).ToList();

    /// <summary>Una plantilla de Meta con su texto.</summary>
    public static JsonObject Template(string name, string status, string body, string? rejectedReason = null, string language = "es") => new()
    {
        ["name"] = name,
        ["language"] = language,
        ["status"] = status,
        ["rejected_reason"] = rejectedReason ?? "NONE",
        ["components"] = new JsonArray(new JsonObject { ["type"] = "BODY", ["text"] = body }),
    };

    /// <summary>Un error de Meta: <c>{ error: { code, message } }</c>.</summary>
    public static HttpResponseMessage Error(HttpStatusCode status, int code, string message) =>
        Json(status, new JsonObject { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } });

    public static HttpResponseMessage Json(HttpStatusCode status, JsonNode body) =>
        new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var text = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var body = string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text);
        var uri = request.RequestUri!;
        Requests.Enqueue(new Request(request.Method, uri.AbsolutePath, uri.Query, request.Headers.Authorization?.ToString(), body));
        if (request.Headers.Authorization?.Parameter is { } token && InvalidTokens.ContainsKey(token))
            return Error(HttpStatusCode.Unauthorized, 190, "Invalid OAuth access token");

        if (request.Method == HttpMethod.Post && uri.AbsolutePath.EndsWith("/messages"))
        {
            var to = body?["to"]?.GetValue<string>() ?? "";
            if (_failures.TryGetValue(to, out var respond)) return respond();
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["messaging_product"] = "whatsapp",
                ["messages"] = new JsonArray(new JsonObject { ["id"] = $"wamid.fake-{Guid.NewGuid():N}" }),
            });
        }

        if (request.Method == HttpMethod.Get && uri.AbsolutePath.EndsWith("/message_templates"))
        {
            var name = System.Web.HttpUtility.ParseQueryString(uri.Query)["name"];
            var data = new JsonArray(Templates.Values.Where(template => template["name"]?.GetValue<string>() == name)
                .Select(template => template.DeepClone()).ToArray());
            return Json(HttpStatusCode.OK, new JsonObject { ["data"] = data });
        }

        if (request.Method == HttpMethod.Get)
        {
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["display_phone_number"] = "+593 99 000 0000",
                ["verified_name"] = "Clínica de prueba",
                ["quality_rating"] = "GREEN",
            });
        }

        return Json(HttpStatusCode.NotFound, new JsonObject { ["error"] = new JsonObject { ["code"] = 100, ["message"] = "Ruta desconocida" } });
    }
}
