using System.Net;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// La plantilla única de /api/notifications/template, lo último de /api/notifications hasta MSG-02. El historial y el
/// envío están en <see cref="MessagingTests"/>.
/// </summary>
[Collection(ApiCollection.Name)]
public class NotificationsTests(ApiFactory api)
{
    [Fact]
    public async Task Plantilla_leer_guardar_y_validar()
    {
        var reception = await api.As("recepcion");

        var original = await reception.GetJson("/api/notifications/template");
        Assert.Contains("[nombre del cliente]", original.Str("message"));

        var saved = await reception.PutJson("/api/notifications/template", new { message = $"  {original.Str("message")}  " }, HttpStatusCode.OK);
        Assert.Equal(original.Str("message"), saved.Str("message"));

        var shortMessage = await reception.PutJson("/api/notifications/template", new { message = "Hola" }, HttpStatusCode.BadRequest);
        Assert.True(shortMessage.HasError("message"));

        await (await api.As("medico")).GetJson("/api/notifications/template", HttpStatusCode.Forbidden);
    }
}
