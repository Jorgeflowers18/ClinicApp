namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Configuración del servicio de mensajería (<c>Messaging:*</c>). Los secretos (usuario y contraseña del SMTP)
/// llegan por variables de entorno: <c>Messaging__Email__Username</c> y <c>Messaging__Email__Password</c>.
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

    /// <summary>
    /// Hay algún canal para los pacientes. Sin ninguno <b>no se registran</b> sus mensajes, para no mostrar
    /// "cliente notificado" cuando nadie le envió nada.
    /// </summary>
    public bool PatientMessagingEnabled => Email.Enabled;

    /// <summary>
    /// Falla al arrancar si un canal tiene un proveedor desconocido o le falta un dato obligatorio, con el nombre del
    /// dato (mismo criterio que <c>Auth:SigningKey</c>).
    /// </summary>
    public void Validate() => Email.Validate();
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
