using System.Text;
using ClinicApp.Api.Modules.Messaging;
using Microsoft.Extensions.Configuration;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>MSG-03: teléfonos de WhatsApp (W4), firma del webhook (W11), configuración, parámetros y sincronización.</summary>
public class PhoneNumbersTests
{
    [Theory]
    [InlineData("0991234567", "+593991234567")]
    [InlineData("099 123 4567", "+593991234567")]
    [InlineData("(099) 123-4567", "+593991234567")]
    [InlineData("991234567", "+593991234567")]
    [InlineData("+593 99 123 4567", "+593991234567")]
    [InlineData("593991234567", "+593991234567")]
    [InlineData("+593 099 123 4567", "+593991234567")]
    [InlineData("+57 300 123 4567", "+573001234567")]
    [InlineData("+1 (305) 555-0100", "+13055550100")]
    [InlineData("022345678", null)]
    [InlineData("02 234 5678", null)]
    [InlineData("072345678", null)]
    [InlineData("+593 2 234 5678", null)]
    [InlineData("0991234", null)]
    [InlineData("+12345", null)]
    [InlineData("099123456a", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Solo_los_celulares_tienen_whatsapp(string? phone, string? expected) =>
        Assert.Equal(expected, PhoneNumbers.ToWhatsApp(phone));

    [Fact]
    public void La_firma_del_webhook_se_valida_con_el_secreto()
    {
        var body = Encoding.UTF8.GetBytes("""{"entry":[]}""");
        var header = WhatsAppSignature.Sign(body, "secreto");

        Assert.True(WhatsAppSignature.IsValid(body, header, "secreto"));
        Assert.False(WhatsAppSignature.IsValid(body, header, "otro"));
        Assert.False(WhatsAppSignature.IsValid(Encoding.UTF8.GetBytes("""{"entry":[1]}"""), header, "secreto"));
        Assert.False(WhatsAppSignature.IsValid(body, "sha256=zz", "secreto"));
        Assert.False(WhatsAppSignature.IsValid(body, null, "secreto"));
        Assert.False(WhatsAppSignature.IsValid(body, header, ""));
    }

    private static WhatsAppSettings WhatsApp(params (string Key, string Value)[] values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(entry => $"WhatsApp:{entry.Key}", entry => (string?)entry.Value)).Build().GetSection("WhatsApp"));

    [Fact]
    public void Cloud_sin_el_secreto_de_la_app_no_arranca_y_dice_que_falta()
    {
        var settings = WhatsApp(("Provider", "cloud"), ("ApiVersion", "v23.0"), ("PhoneNumberId", "1"), ("BusinessAccountId", "2"),
            ("AccessToken", "t"), ("VerifyToken", "v"));

        var error = Assert.Throws<InvalidOperationException>(settings.Validate);
        Assert.Contains("AppSecret (WHATSAPP_APP_SECRET)", error.Message);
        Assert.DoesNotContain("AccessToken", error.Message);
        Assert.Throws<InvalidOperationException>(WhatsApp(("Provider", "twilio")).Validate);
        WhatsApp(("Provider", "log")).Validate();
        Assert.Equal("es", WhatsApp().Language);
        Assert.False(WhatsApp().Enabled);
    }

    [Theory]
    [InlineData("María\nGonzález", "María González")]
    [InlineData("Consultorio     2", "Consultorio 2")]
    [InlineData("", "-")]
    [InlineData("  ", "-")]
    public void Los_parametros_de_whatsapp_no_llevan_saltos_ni_van_vacios(string value, string expected) =>
        Assert.Equal(expected, MessagingService.WhatsAppParameter(value));

    [Fact]
    public void Una_aprobada_con_otra_cantidad_de_variables_queda_no_coincide_y_se_desactiva()
    {
        var template = new MessageTemplate
        {
            Channel = MessageChannels.WhatsApp, Active = true, Body = "Hola {{1}}",
            Variables = [new() { Position = 1, VariableToken = "[nombre del cliente]" }, new() { Position = 2, VariableToken = "[profesional]" }],
        };

        WhatsAppTemplateSync.Apply(template, ProviderStatuses.Aprobada, null, "Hola {{1}}, con {{2}} y {{2}}.");
        Assert.Equal(ProviderStatuses.Aprobada, template.ProviderStatus);
        Assert.True(template.Active);

        WhatsAppTemplateSync.Apply(template, ProviderStatuses.Aprobada, null, "Hola {{1}}, {{2}} y {{3}}.");
        Assert.Equal(ProviderStatuses.NoCoincide, template.ProviderStatus);
        Assert.Equal("El texto de Meta tiene 3 variable(s) y en la app hay 2.", template.ProviderStatusReason);
        Assert.False(template.Active);
    }

    [Fact]
    public void Las_plantillas_iniciales_de_whatsapp_tienen_una_variable_por_cada_marcador()
    {
        foreach (var template in MessageTemplateSeed.Templates.Where(template => template.Channel == MessageChannels.WhatsApp))
        {
            var tokens = MessageTemplateSeed.WhatsAppVariables[template.Id];
            Assert.Equal(WhatsAppTemplateSync.PlaceholderCount(template.Body), tokens.Length);
            Assert.All(tokens, token => Assert.True(VariableScopes.Allows(
                MessageTemplateSeed.Variables.Single(variable => variable.Token == token).Scope, template.Type)));
            Assert.False(template.Active);
            Assert.Equal(ProviderStatuses.SinConfigurar, template.ProviderStatus);
        }
    }
}
