using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// El comando del servidor para las cuentas de plataforma (PL-01 § 4.1, P6). Si el primer argumento es
/// <c>platform-admin</c>, la API ejecuta el comando contra la base y termina, sin abrir ningún puerto ni correr las
/// semillas ni las tareas en segundo plano:
/// <code>docker compose exec api dotnet ClinicApp.Api.dll platform-admin create --email valo@midominio.com --name "Nombre Apellido"</code>
/// El enlace se escribe <b>solo en la terminal</b> (la salida del comando), nunca en el log de la API: en la base queda,
/// como siempre, solo su hash. Puede correrlo quien entra al servidor por SSH, que ya puede hacer todo.
/// </summary>
public static class PlatformCommands
{
    public const string Name = "platform-admin";

    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] == Name;

    private const string Usage = """
        Uso:
          platform-admin create --email <correo> --name "<nombre>"   Crea una cuenta de plataforma y muestra su enlace
          platform-admin password-link --email <correo>              Muestra un enlace nuevo (anula los anteriores y cierra sus sesiones)
          platform-admin reset-second-factor --email <correo>        Borra su segundo factor (lo configura de nuevo al entrar) y cierra sus sesiones
          platform-admin list                                        Lista las cuentas de plataforma
        """;

    /// <summary>Ejecuta el comando. Devuelve el código de salida: 0 si salió bien, 1 si falló, 2 si el uso es incorrecto.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output)
    {
        var command = args.ElementAtOrDefault(1);
        var email = Option(args, "--email");
        var name = Option(args, "--name");

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var auth = scope.ServiceProvider.GetRequiredService<AuthOptions>();
        var platform = scope.ServiceProvider.GetRequiredService<PlatformOptions>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var cancellationToken = CancellationToken.None;

        switch (command)
        {
            case "create" when !string.IsNullOrWhiteSpace(email) && email.Contains('@') && !string.IsNullOrWhiteSpace(name):
            {
                if (platform.BaseUri is null) return Fail(output, "Falta PLATFORM_URL (Platform:BaseUrl): sin ella el enlace no tiene a dónde llevar.");
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await PlatformAccounts.LockAsync(db, cancellationToken);
                var result = await PlatformAccounts.InviteAsync(db, auth, platform, hasher, email, name, null, cancellationToken);
                if (result.Error is { } error) return Fail(output, error);
                await transaction.CommitAsync(cancellationToken);

                output.WriteLine($"Cuenta de plataforma lista: {result.User!.Email}");
                if (result.Link is { } link) PrintLink(output, link);
                else output.WriteLine("La cuenta ya tenía contraseña: ya puede entrar a la plataforma.");
                return 0;
            }
            case "password-link" when !string.IsNullOrWhiteSpace(email):
            {
                if (platform.BaseUri is null) return Fail(output, "Falta PLATFORM_URL (Platform:BaseUrl): sin ella el enlace no tiene a dónde llevar.");
                var normalized = AuthController.NormalizeEmail(email);
                var userId = await db.PlatformAdmins
                    .Where(admin => db.Users.Any(user => user.Id == admin.UserId && user.Email == normalized))
                    .Select(admin => (Guid?)admin.UserId).FirstOrDefaultAsync(cancellationToken);
                if (userId is null) return Fail(output, $"No hay una cuenta de plataforma con el correo {normalized}.");

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                var link = await PlatformAccounts.CreateLinkAsync(db, auth, platform, userId.Value, cancellationToken);
                await db.RevokeAllSessionsAsync(userId.Value, cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                output.WriteLine($"Enlace nuevo para {normalized}. Los anteriores ya no sirven y sus sesiones se cerraron.");
                PrintLink(output, link);
                return 0;
            }
            case "reset-second-factor" when !string.IsNullOrWhiteSpace(email):
            {
                var normalized = AuthController.NormalizeEmail(email);
                var userId = await db.PlatformAdmins
                    .Where(admin => db.Users.Any(user => user.Email == normalized && user.Id == admin.UserId))
                    .Select(admin => (Guid?)admin.UserId).FirstOrDefaultAsync(cancellationToken);
                if (userId is null) return Fail(output, $"No hay una cuenta de plataforma con el correo {normalized}.");

                var secondFactor = scope.ServiceProvider.GetRequiredService<SecondFactorService>();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await secondFactor.LockAsync(userId.Value, cancellationToken);
                var account = await db.Users.FirstAsync(user => user.Id == userId, cancellationToken);
                await secondFactor.ClearAsync(account, cancellationToken);
                await db.RevokeAllSessionsAsync(userId.Value, cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                output.WriteLine($"Se borró el segundo factor de {normalized} y se cerraron sus sesiones. Lo configura de nuevo la próxima vez que entre.");
                return 0;
            }
            case "list":
            {
                var admins = await (from admin in db.PlatformAdmins.AsNoTracking()
                                    join user in db.Users.AsNoTracking() on admin.UserId equals user.Id
                                    orderby user.Email
                                    select new { user.Email, user.Name, Active = admin.Active && user.Active, PasswordSet = user.PasswordSetAt != null, SecondFactor = user.TotpEnabledAt != null })
                    .ToListAsync(cancellationToken);
                if (admins.Count == 0) output.WriteLine("No hay cuentas de plataforma.");
                foreach (var admin in admins)
                {
                    output.WriteLine($"{admin.Email}  {admin.Name}  {(admin.Active ? "activa" : "desactivada")}  {(admin.PasswordSet ? "con contraseña" : "pendiente de elegir la contraseña")}  {(admin.SecondFactor ? "con segundo factor" : "sin segundo factor")}");
                }
                return 0;
            }
            default:
                output.WriteLine(Usage);
                return 2;
        }
    }

    private static void PrintLink(TextWriter output, PasswordLinkDto link)
    {
        output.WriteLine($"Enlace para elegir la contraseña (un solo uso, vence el {link.ExpiresAt:yyyy-MM-dd HH:mm} UTC):");
        output.WriteLine(link.Url);
    }

    private static int Fail(TextWriter output, string message)
    {
        output.WriteLine($"Error: {message}");
        return 1;
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
