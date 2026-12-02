namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Configuración del servicio de mensajería del <b>servidor</b> (<c>Messaging:*</c>). Desde MC-04, el WhatsApp y el
/// correo a los pacientes son de cada clínica (en la base, <see cref="ChannelSettingsProvider"/>); aquí queda:
/// <list type="bullet">
/// <item>el despachador y los reintentos;</item>
/// <item>el <b>correo de la plataforma</b> (<c>Messaging:Email:*</c>), para el personal (D4) y las clínicas que lo eligen (D5);</item>
/// <item>el modo <c>log</c> de desarrollo (D10): con él, ningún mensaje sale de verdad, de ninguna clínica;</item>
/// <item>la versión de la Graph API y el idioma por defecto;</item>
/// <item>el WhatsApp de antes de MC-04 (<c>Messaging:WhatsApp:PhoneNumberId</c>, <c>AccessToken</c>…): solo para
/// copiarlo una vez a la clínica existente (D7) y para la URL del webhook sin clave.</item>
/// </list>
/// Los secretos llegan por variables de entorno: <c>Messaging__Email__Username</c> y <c>Messaging__Email__Password</c>
/// (SMTP de la plataforma).
/// </summary>
public sealed class MessagingSettings
{
    public MessagingSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("Messaging");
        RunDispatcher = section.GetValue<bool?>("RunDispatcher") ?? true;
        ReminderHoursBefore = section.GetValue<int?>("ReminderHoursBefore") ?? 24;
        DispatchIntervalSeconds = Math.Max(1, section.GetValue<int?>("DispatchIntervalSeconds") ?? 10);
        var delays = section.GetSection("RetryDelaysMinutes").Get<int[]>();
        RetryDelaysMinutes = delays is { Length: > 0 } ? delays : [1, 5];
        Email = new EmailSettings(section.GetSection("Email"));
        WhatsApp = new WhatsAppSettings(section.GetSection("WhatsApp"));
    }

    /// <summary>
    /// <c>false</c> apaga el despachador en este proceso (MSG-00, A2): los mensajes se siguen guardando, y los envía
    /// otro proceso contra la misma base.
    /// </summary>
    public bool RunDispatcher { get; }

    public int ReminderHoursBefore { get; }

    public int DispatchIntervalSeconds { get; }

    /// <summary>Espera antes de cada reintento: 1 y 5 minutos. Intentos en total: uno más que esperas (3).</summary>
    public int[] RetryDelaysMinutes { get; }

    public int MaxAttempts => RetryDelaysMinutes.Length + 1;

    public EmailSettings Email { get; }

    public WhatsAppSettings WhatsApp { get; }

    /// <summary>
    /// Falla al arrancar si un canal tiene un proveedor desconocido o le falta un dato obligatorio, con el nombre del
    /// dato (mismo criterio que <c>Auth:SigningKey</c>).
    /// </summary>
    public void Validate()
    {
        Email.Validate();
        WhatsApp.Validate();
    }
}

public sealed class EmailSettings
{
    public const string Log = "log";
    public const string Smtp = "smtp";

    public EmailSettings(IConfigurationSection section)
    {
        Provider = section["Provider"]?.Trim().ToLowerInvariant() ?? "";
        Host = section["Host"]?.Trim() ?? "";
        Port = section.GetValue<int?>("Port") ?? 587;
        Username = section["Username"] ?? "";
        Password = section["Password"] ?? "";
        FromAddress = section["FromAddress"]?.Trim() ?? "";
        FromName = section["FromName"]?.Trim() ?? "";
    }

    /// <summary><c>""</c> (apagado), <c>log</c> (desarrollo: escribe en el log) o <c>smtp</c>.</summary>
    public string Provider { get; }
    public string Host { get; }
    public int Port { get; }
    public string Username { get; }
    public string Password { get; }
    public string FromAddress { get; }
    public string FromName { get; }

    public bool Enabled => Provider.Length > 0;

    public void Validate()
    {
        if (Provider is not ("" or Log or Smtp))
            throw new InvalidOperationException($"Messaging:Email:Provider \"{Provider}\" no existe. Valores: vacío, \"log\" o \"smtp\".");
        if (Provider != Smtp) return;

        var missing = new List<string>();
        if (Host.Length == 0) missing.Add("Messaging:Email:Host");
        if (FromAddress.Length == 0) missing.Add("Messaging:Email:FromAddress");
        if (string.IsNullOrWhiteSpace(Username)) missing.Add("Messaging:Email:Username (SMTP_USERNAME)");
        if (string.IsNullOrWhiteSpace(Password)) missing.Add("Messaging:Email:Password (SMTP_PASSWORD)");
        if (missing.Count > 0)
            throw new InvalidOperationException($"El correo está configurado con \"smtp\", pero falta: {string.Join(", ", missing)}.");
    }
}

/// <summary>
/// WhatsApp por la API Cloud de Meta (MSG-03, W1). Desde MC-04, <c>Provider</c> es el modo del servidor: <c>log</c>
/// (desarrollo: ningún WhatsApp sale, de ninguna clínica) o cualquier otro valor (<c>cloud</c> o vacío): cada clínica
/// envía con su propia cuenta si la configuró. Los demás datos solo se usan para la copia única de D7 y para la URL del
/// webhook sin clave.
/// </summary>
public sealed class WhatsAppSettings
{
    public const string Log = "log";
    public const string Cloud = "cloud";
    public const string DefaultGraphUrl = "https://graph.facebook.com/";
    public const string DefaultApiVersion = "v25.0";

    public WhatsAppSettings(IConfigurationSection section)
    {
        Provider = section["Provider"]?.Trim().ToLowerInvariant() ?? "";
        ApiVersion = section["ApiVersion"]?.Trim() is { Length: > 0 } version ? version : DefaultApiVersion;
        PhoneNumberId = section["PhoneNumberId"]?.Trim() ?? "";
        BusinessAccountId = section["BusinessAccountId"]?.Trim() ?? "";
        AccessToken = section["AccessToken"]?.Trim() ?? "";
        AppSecret = section["AppSecret"]?.Trim() ?? "";
        VerifyToken = section["VerifyToken"]?.Trim() ?? "";
        Language = section["Language"]?.Trim() is { Length: > 0 } language ? language : "es";
        GraphUrl = section["GraphUrl"]?.Trim() is { Length: > 0 } url ? url.TrimEnd('/') + "/" : DefaultGraphUrl;
    }

    public string Provider { get; }

    /// <summary>Versión de la Graph API por defecto para las clínicas (<c>v25.0</c>): va en la configuración.</summary>
    public string ApiVersion { get; }
    public string PhoneNumberId { get; }
    public string BusinessAccountId { get; }

    /// <summary>Token permanente de un usuario del sistema de Meta. Secreto.</summary>
    public string AccessToken { get; }

    /// <summary>Valida la firma del webhook (<c>X-Hub-Signature-256</c>). Secreto.</summary>
    public string AppSecret { get; }

    /// <summary>El que se pega en Meta al suscribir el webhook. Secreto.</summary>
    public string VerifyToken { get; }

    /// <summary>Idioma por defecto de las plantillas en Meta.</summary>
    public string Language { get; }

    /// <summary>Dirección de la Graph API (las pruebas no la cambian: usan un cliente HTTP falso).</summary>
    public string GraphUrl { get; }

    /// <summary>Modo de desarrollo (D10): ningún WhatsApp sale de verdad.</summary>
    public bool IsLog => Provider == Log;

    /// <summary>Hay un WhatsApp de antes de MC-04 para copiar a la clínica existente (D7).</summary>
    public bool HasLegacyAccount => PhoneNumberId.Length > 0 && BusinessAccountId.Length > 0 && AccessToken.Length > 0;

    public void Validate()
    {
        if (Provider is not ("" or Log or Cloud))
            throw new InvalidOperationException($"Messaging:WhatsApp:Provider \"{Provider}\" no existe. Valores: vacío, \"log\" o \"cloud\".");
    }
}
