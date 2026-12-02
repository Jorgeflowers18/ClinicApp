using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>
/// Ayudas para las pruebas con dos clínicas (MC-01). La primera (A) es <see cref="InstitutionProfile.DemoId"/>; la
/// segunda (B), "Clínica prueba" (<c>prueba</c>), la crean las semillas de desarrollo con admin2@clinica.com /
/// admin123. medico@clinica.com es médico en A y administrador en B.
/// </summary>
public static class ClinicKit
{
    public const string SecondSlug = "prueba";

    public static async Task<Guid> SecondClinicIdAsync(this ApiFactory api)
    {
        await using var scope = api.Db();
        return await scope.Context.Institutions.Where(institution => institution.Slug == SecondSlug).Select(institution => institution.Id).SingleAsync();
    }

    /// <summary>El administrador de la segunda clínica.</summary>
    public static async Task<HttpClient> SecondAdminAsync(this ApiFactory api) =>
        api.Bearer((await api.SessionAsync("admin2@clinica.com", "admin123", null)).Str("accessToken"));

    /// <summary>
    /// Inicia sesión y, si la persona trabaja en varias clínicas, elige <paramref name="institutionId"/>. Devuelve la
    /// respuesta de la sesión (<c>{ accessToken, expiresIn, user }</c>).
    /// </summary>
    public static async Task<JsonNode> SessionAsync(this ApiFactory api, string email, string password, Guid? institutionId)
    {
        using var client = api.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.JsonAsync();
        if (body["requiresInstitution"]?.GetValue<bool>() != true) return body;

        var selected = await client.PostAsJsonAsync("/api/auth/select-institution",
            new { institutionId = institutionId ?? InstitutionProfile.DemoId, selectionToken = body.Str("selectionToken") });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        return await selected.JsonAsync();
    }

    public static HttpClient Bearer(this ApiFactory api, string token)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Un cliente sin manejo automático de cookies: la cookie es Secure y el servidor de pruebas usa http.</summary>
    public static HttpClient CookieClient(this ApiFactory api) =>
        api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    /// <summary>El valor de la cookie de renovación que trae la respuesta, o null.</summary>
    public static string? RefreshCookie(this HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values)) return null;
        var header = values.FirstOrDefault(value => value.StartsWith(AuthController.RefreshCookieName + "="));
        if (header is null) return null;
        return Uri.UnescapeDataString(header[(AuthController.RefreshCookieName.Length + 1)..header.IndexOf(';')]);
    }

    /// <summary>POST con la cookie de renovación.</summary>
    public static async Task<HttpResponseMessage> PostWithCookieAsync(this ApiFactory api, string url, string cookie, object? body = null)
    {
        using var client = api.CookieClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={cookie}");
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    /// <summary>El token del enlace de contraseña de una respuesta de <c>POST /users</c>.</summary>
    public static string PasswordToken(JsonNode? created)
    {
        var link = created!["passwordLink"].Str("url");
        return Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
    }
}
