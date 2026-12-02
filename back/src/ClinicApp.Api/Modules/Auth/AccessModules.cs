namespace ClinicApp.Api.Modules.Auth;

/// <summary>Un módulo de la aplicación: lo que un rol puede usar. <c>Group</c> agrupa los módulos en la pantalla de roles.</summary>
public record AccessModuleDto(string Id, string Label, string Group);

/// <summary>
/// Catálogo fijo de módulos (ADM-03). Los roles dan acceso a módulos, y cada controlador pide uno o varios
/// (<see cref="Common.RequireModuleAttribute"/>). Los ids son estables: se guardan en <c>access_roles.modules</c> y
/// viajan en el token.
/// </summary>
public static class AccessModules
{
    public const string Panel = "panel";
    public const string Pacientes = "pacientes";
    public const string Citas = "citas";
    public const string HistoriaClinica = "historia_clinica";

    /// <summary>MC-03 D7: ver solo sus propias citas, en todas las sedes, sin crearlas ni moverlas.</summary>
    public const string MiAgenda = "mi_agenda";

    /// <summary>MC-03 D6: con <see cref="HistoriaClinica"/>, la historia de cualquier paciente; sin él, solo la de sus pacientes.</summary>
    public const string HistoriasTodas = "historias_todas";
    public const string Tratamientos = "tratamientos";
    public const string Inventario = "inventario";
    public const string Mensajeria = "mensajeria";
    public const string Finanzas = "finanzas";
    public const string Reportes = "reportes";
    public const string Accesos = "accesos";
    public const string Administracion = "administracion";
    public const string PerfilInstitucional = "perfil_institucional";

    private const string Operacion = "Operación";
    private const string AtencionClinica = "Atención clínica";
    private const string Configuracion = "Configuración";

    /// <summary>En el orden en que se muestran.</summary>
    public static readonly IReadOnlyList<AccessModuleDto> Catalog =
    [
        new(Panel, "Panel", Operacion),
        new(Pacientes, "Pacientes", AtencionClinica),
        new(Citas, "Citas", AtencionClinica),
        new(HistoriaClinica, "Historia clínica", AtencionClinica),
        new(MiAgenda, "Mi agenda", AtencionClinica),
        new(HistoriasTodas, "Todas las historias clínicas", AtencionClinica),
        new(Tratamientos, "Tratamientos", AtencionClinica),
        new(Inventario, "Inventario", Operacion),
        new(Mensajeria, "Mensajería", Operacion),
        new(Finanzas, "Finanzas", Operacion),
        new(Reportes, "Reportes", Operacion),
        new(Accesos, "Personal y accesos", Configuracion),
        new(Administracion, "Administración", Configuracion),
        new(PerfilInstitucional, "Perfil institucional", Configuracion),
    ];

    public static readonly IReadOnlySet<string> Ids = Catalog.Select(module => module.Id).ToHashSet();

    /// <summary>
    /// Los módulos de los roles de sistema al sembrarlos: exactamente lo que permitían los tres roles fijos antes de
    /// ADM-03. También se usan para un token emitido antes de ADM-03, que no trae módulos (dura como máximo 15 minutos).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> BuiltinGrants = new Dictionary<string, string[]>
    {
        [Roles.Admin] = [.. Catalog.Select(module => module.Id)],
        [Roles.Recepcion] = [Panel, Pacientes, Citas, Tratamientos, Inventario, Mensajeria, Finanzas],
        // MC-03: el médico ve a todos los pacientes, su agenda (sin agendar) y la historia de sus pacientes.
        [Roles.Medico] = [Panel, Pacientes, HistoriaClinica, MiAgenda, Tratamientos],
        [Roles.Inventario] = [Panel, Inventario],
    };

    /// <summary>Los dos módulos que hacen falta para administrar la clínica (P7): no se puede quedar nadie sin ellos.</summary>
    public static readonly string[] Administration = [Accesos, Administracion];

    /// <summary>Ordenados como el catálogo y sin repetir.</summary>
    public static string[] Sorted(IEnumerable<string> modules)
    {
        var set = modules.ToHashSet();
        return [.. Catalog.Select(module => module.Id).Where(set.Contains)];
    }
}
