namespace ClinicApp.Api.Modules.Messaging;

public sealed record MessageText(string Subject, string Body);

/// <summary>
/// Textos de los correos al personal (MSG-01, C10). Llevan el enlace para elegir la contraseña, así que no son
/// editables. MSG-02 los pasa a <c>message_templates</c> como plantillas de solo lectura.
/// </summary>
public static class StaffMessages
{
    public static readonly MessageText RecuperacionContrasena = new(
        "Restablecer tu contraseña de ClinicApp",
        "Hola, [nombre del usuario]:\n\nPara elegir una contraseña nueva, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no lo pediste, ignora este correo.");

    public static readonly MessageText Invitacion = new(
        "Tu acceso a ClinicApp",
        "Hola, [nombre del usuario]:\n\nTe dieron acceso a ClinicApp en [nombre de la clínica]. Para elegir tu contraseña, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no esperabas este correo, ignóralo.");

    public static MessageText For(string type) => type switch
    {
        MessageTypes.RecuperacionContrasena => RecuperacionContrasena,
        MessageTypes.Invitacion => Invitacion,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No es un correo del personal."),
    };
}

/// <summary>
/// Textos fijos de los avisos de citas mientras haya una sola plantilla (MSG-01, C19): el asunto de cada tipo y el
/// aviso de cambio de horario. MSG-02 los pasa a <c>message_templates</c>.
/// </summary>
public static class AppointmentTexts
{
    public const string Reprogramacion =
        "Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. " +
        "Ahora: [fecha de la cita] a las [hora de la cita] con [profesional].";

    public static string SubjectFor(string type) => type switch
    {
        MessageTypes.Confirmacion => "Tu cita en [nombre de la clínica]",
        MessageTypes.Recordatorio => "Recordatorio de tu cita",
        MessageTypes.Reprogramacion => "Tu cita cambió de horario",
        MessageTypes.Cancelacion => "Tu cita fue cancelada",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No es un aviso de cita."),
    };
}
