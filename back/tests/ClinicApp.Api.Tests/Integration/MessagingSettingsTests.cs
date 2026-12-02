using System.Net;
using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>MC-04: la configuración del correo y del WhatsApp de cada clínica, sus secretos y sus permisos.</summary>
[Collection(ApiCollection.Name)]
public class MessagingSettingsTests(ApiFactory api)
{
    private static object Smtp(string? password, string host = "smtp.clinica.ec", string from = "citas@clinica.ec") => new
    {
        mode = "smtp", smtpHost = host, smtpPort = 587, smtpUsername = "citas", smtpPassword = password, fromAddress = from, fromName = "", replyTo = "",
    };

    [Fact]
    public async Task Los_secretos_no_se_devuelven_se_guardan_cifrados_y_vacio_conserva_el_anterior()
    {
        var clinic = await api.NewMessagingClinicAsync();
        const string password = "Clave-SMTP-1234";

        var saved = await clinic.Admin.PutJson("/api/messaging/settings/email", Smtp(password), HttpStatusCode.OK);
        Assert.DoesNotContain(password, saved!.ToJsonString());
        Assert.True(saved["smtpPassword"]!["saved"]!.GetValue<bool>());
        Assert.Equal("…1234", saved["smtpPassword"].Str("hint"));
        Assert.True(saved["ready"]!.GetValue<bool>());

        string? stored;
        await using (var scope = api.Db(clinic.Id))
            stored = await scope.Context.InstitutionEmailSettings.Select(entry => entry.SmtpPasswordProtected).SingleAsync();
        Assert.DoesNotContain(password, stored);

        // Sin enviarla, se conserva.
        var again = await clinic.Admin.PutJson("/api/messaging/settings/email", Smtp(null, host: "smtp2.clinica.ec"), HttpStatusCode.OK);
        Assert.Equal("…1234", again!["smtpPassword"].Str("hint"));
        Assert.Equal("smtp2.clinica.ec", again.Str("smtpHost"));
        await using (var scope = api.Db(clinic.Id))
        {
            var protectedPassword = await scope.Context.InstitutionEmailSettings.Select(entry => entry.SmtpPasswordProtected).SingleAsync();
            Assert.Equal(password, scope.Services.GetRequiredService<SecretProtector>().Unprotect(protectedPassword));
        }

        // WhatsApp: ni el token ni la clave secreta vuelven; el token de verificación, solo la primera vez.
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        var first = await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret);
        var json = first!.ToJsonString();
        Assert.DoesNotContain(token, json);
        Assert.DoesNotContain(secret, json);
        Assert.False(string.IsNullOrEmpty(first.Str("verifyToken")));
        Assert.EndsWith(first["whatsApp"].Str("webhookUrl").Split('/').Last(), first["whatsApp"].Str("webhookUrl"));
        Assert.True(first["whatsApp"]!["ready"]!.GetValue<bool>());
        var second = await clinic.Admin.SaveWhatsAppAsync(phone, waba, "", "");
        Assert.Null(second!["verifyToken"]?.GetValue<string>());
        Assert.Equal(first["whatsApp"]!["accessToken"].Str("hint"), second["whatsApp"]!["accessToken"].Str("hint"));

        var read = await clinic.Admin.GetJson("/api/messaging/settings");
        Assert.DoesNotContain(token, read!.ToJsonString());
        Assert.DoesNotContain(first.Str("verifyToken"), read.ToJsonString());
        Assert.True(read["whatsApp"]!["hasVerifyToken"]!.GetValue<bool>());
        Assert.Equal("smtp", read["email"].Str("mode"));
    }

    [Fact]
    public async Task Validaciones_del_correo_y_del_whatsapp()
    {
        var clinic = await api.NewMessagingClinicAsync();

        var empty = await clinic.Admin.PutJson("/api/messaging/settings/email",
            new { mode = "smtp", smtpHost = "", smtpPort = 587, smtpUsername = "", smtpPassword = "", fromAddress = "", fromName = "", replyTo = "" },
            HttpStatusCode.BadRequest);
        foreach (var field in new[] { "smtpHost", "smtpUsername", "fromAddress", "smtpPassword" }) Assert.True(empty.HasError(field), field);
        Assert.True((await clinic.Admin.PutJson("/api/messaging/settings/email", Smtp("x", from: "no es correo"), HttpStatusCode.BadRequest)).HasError("fromAddress"));
        Assert.True((await clinic.Admin.PutJson("/api/messaging/settings/email", new { mode = "fax", smtpPort = 587 }, HttpStatusCode.BadRequest)).HasError("mode"));

        // Activo, pide todos los datos; apagado, se guarda sin ellos.
        var whatsApp = await clinic.Admin.PutJson("/api/messaging/settings/whatsapp", new { active = true }, HttpStatusCode.BadRequest);
        foreach (var field in new[] { "phoneNumberId", "businessAccountId", "accessToken", "appSecret" }) Assert.True(whatsApp.HasError(field), field);
        await clinic.Admin.PutJson("/api/messaging/settings/whatsapp", new { active = false }, HttpStatusCode.OK);

        // Meta rechaza el token: no se guarda.
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        api.Meta.InvalidTokens[token] = true;
        var rejected = await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret, HttpStatusCode.BadRequest);
        Assert.True(rejected.HasError("accessToken"));
        Assert.Equal("", (await clinic.Admin.GetJson("/api/messaging/settings"))!["whatsApp"].Str("phoneNumberId"));

        // El número de la primera clínica no se carga en otra.
        Assert.True((await clinic.Admin.SaveWhatsAppAsync("111", waba, "otro-token", secret, HttpStatusCode.Conflict)).HasError("phoneNumberId"));
    }

    [Fact]
    public async Task Sin_administracion_no_se_ve_ni_se_cambia()
    {
        var reception = await api.As("recepcion");
        await reception.GetJson("/api/messaging/settings", HttpStatusCode.Forbidden);
        await reception.PutJson("/api/messaging/settings/email", Smtp("x"), HttpStatusCode.Forbidden);
        await reception.PostJson("/api/messaging/settings/whatsapp/verify-token", null, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_token_de_verificacion_nuevo_reemplaza_al_anterior()
    {
        var clinic = await api.NewMessagingClinicAsync();
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        var saved = await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret);
        var url = new Uri(saved!["whatsApp"].Str("webhookUrl"));
        var old = saved.Str("verifyToken");

        async Task<HttpResponseMessage> VerifyAsync(string verifyToken) =>
            await api.Anonymous().GetAsync($"{url.AbsolutePath}?hub.mode=subscribe&hub.verify_token={Uri.EscapeDataString(verifyToken)}&hub.challenge=reto");

        Assert.Equal("reto", await (await VerifyAsync(old)).Content.ReadAsStringAsync());
        var renewed = await clinic.Admin.PostJson("/api/messaging/settings/whatsapp/verify-token", null, HttpStatusCode.OK);
        Assert.Equal(saved["whatsApp"].Str("webhookUrl"), renewed.Str("webhookUrl"));
        Assert.Equal(HttpStatusCode.Forbidden, (await VerifyAsync(old)).StatusCode);
        Assert.Equal("reto", await (await VerifyAsync(renewed.Str("verifyToken"))).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await api.Anonymous().GetAsync("/api/messaging/webhooks/whatsapp/no-existe?hub.mode=subscribe")).StatusCode);
    }

    [Fact]
    public async Task El_whatsapp_del_servidor_se_copio_una_vez_y_cifrado_a_la_primera_clinica()
    {
        await using var scope = api.Db();
        var rows = await scope.Context.InstitutionWhatsAppSettings.IgnoreQueryFilters().Where(entry => entry.PhoneNumberId == "111").ToListAsync();
        var row = Assert.Single(rows);
        Assert.Equal(InstitutionProfile.DemoId, row.InstitutionId);
        Assert.True(row.Active);
        Assert.Equal("222", row.BusinessAccountId);
        var secrets = scope.Services.GetRequiredService<SecretProtector>();
        Assert.DoesNotContain("test-token", row.AccessTokenProtected);
        Assert.Equal("test-token", secrets.Unprotect(row.AccessTokenProtected));
        Assert.Equal(ApiFactory.WhatsAppAppSecret, secrets.Unprotect(row.AppSecretProtected));

        // Cada clínica empieza con el correo de la plataforma.
        Assert.Equal(EmailModes.Plataforma, await scope.Context.InstitutionEmailSettings.Select(entry => entry.Mode).SingleAsync());
    }
}
