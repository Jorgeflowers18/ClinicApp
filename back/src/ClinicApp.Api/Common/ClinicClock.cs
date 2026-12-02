using System.Collections.Concurrent;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;

namespace ClinicApp.Api.Common;

/// <summary>
/// Fecha y hora "de la clínica". El servidor trabaja en UTC, pero las reglas como "no puede ser futura"
/// o "las citas de hoy" dependen del día en la zona horaria de la clínica.
/// <para>MC-01 D5: es por petición y usa la zona de la clínica de la sesión (<c>institutions.time_zone</c>), guardada en
/// memoria 5 minutos (<see cref="InstitutionTimeZones"/>). Sin clínica (login, endpoints públicos), la de
/// <c>Clinic:DefaultTimeZone</c>. Las tareas en segundo plano fijan la clínica en <see cref="TenantContext"/> antes de
/// pedirlo, o usan <see cref="For"/>.</para>
/// </summary>
public class ClinicClock
{
    public const string DefaultTimeZone = "America/Guayaquil";

    private readonly TimeProvider _time;
    private readonly Func<string> _zoneId;
    private string? _resolvedId;
    private TimeZoneInfo? _zone;

    public ClinicClock(TenantContext tenant, InstitutionTimeZones zones, TimeProvider time)
    {
        _time = time;
        _zoneId = () => tenant.HasInstitution ? zones.Get(tenant.InstitutionId) : zones.Default;
    }

    public ClinicClock(string timeZoneId, TimeProvider time)
    {
        _time = time;
        _zoneId = () => timeZoneId;
        _ = Zone; // valida el nombre ya
    }

    /// <summary>Un reloj con una zona fija (tareas en segundo plano y pruebas).</summary>
    public static ClinicClock For(string timeZoneId, TimeProvider time) => new(timeZoneId, time);

    /// <summary>Zona horaria de la clínica.</summary>
    public TimeZoneInfo Zone
    {
        get
        {
            var id = _zoneId();
            if (_zone is null || _resolvedId != id)
            {
                _zone = Find(id);
                _resolvedId = id;
            }
            return _zone;
        }
    }

    /// <summary>Nombre IANA de la zona ("America/Guayaquil"), el que entiende PostgreSQL en AT TIME ZONE.</summary>
    public string ZoneId => _zoneId();

    /// <summary>Momento actual en UTC.</summary>
    public DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    /// <summary>Fecha y hora actual en la clínica.</summary>
    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, Zone);

    /// <summary>El día de hoy en la clínica.</summary>
    public DateOnly Today => DateOnly.FromDateTime(LocalNow);

    /// <summary>Convierte una fecha y hora de la clínica (lo que escribe el usuario) a UTC.</summary>
    public DateTime ToUtc(DateOnly date, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), Zone);

    /// <summary>Convierte un instante UTC a la hora de la clínica.</summary>
    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>Día de la clínica en que cae un instante UTC.</summary>
    public DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(ToLocal(utc));

    /// <summary>
    /// Rango UTC <c>[from 00:00, to + 1 día 00:00)</c> para filtrar "del día from al día to, inclusive"
    /// en hora de la clínica.
    /// </summary>
    public (DateTime Start, DateTime End) UtcRange(DateOnly from, DateOnly to) =>
        (ToUtc(from, TimeOnly.MinValue), ToUtc(to.AddDays(1), TimeOnly.MinValue));

    /// <summary>La zona IANA, o un error claro si el servidor no la conoce.</summary>
    public static TimeZoneInfo Find(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new InvalidOperationException(
                $"La zona horaria '{timeZoneId}' no existe. Usa un nombre IANA, por ejemplo {DefaultTimeZone}.", exception);
        }
    }
}

/// <summary>
/// La zona horaria de cada clínica, en memoria 5 minutos (MC-01 D5). Al guardar el perfil se borra la de esa clínica
/// (<see cref="Invalidate"/>), así el cambio se aplica enseguida en este proceso.
/// </summary>
public sealed class InstitutionTimeZones(IServiceScopeFactory scopes, IConfiguration configuration)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<Guid, (string Zone, DateTime Expires)> _zones = new();

    /// <summary>
    /// La zona para lo que no tiene clínica y para las clínicas nuevas sin zona: <c>Clinic:DefaultTimeZone</c> (o el
    /// <c>Clinic:TimeZone</c> de antes de MC-01).
    /// </summary>
    public string Default { get; } = configuration["Clinic:DefaultTimeZone"] ?? configuration["Clinic:TimeZone"] ?? ClinicClock.DefaultTimeZone;

    public string Get(Guid institutionId)
    {
        if (_zones.TryGetValue(institutionId, out var cached) && cached.Expires > DateTime.UtcNow) return cached.Zone;

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var zone = db.Institutions.Where(institution => institution.Id == institutionId).Select(institution => institution.TimeZone).FirstOrDefault() ?? Default;
        _zones[institutionId] = (zone, DateTime.UtcNow.Add(Lifetime));
        return zone;
    }

    public void Invalidate(Guid institutionId) => _zones.TryRemove(institutionId, out _);
}
