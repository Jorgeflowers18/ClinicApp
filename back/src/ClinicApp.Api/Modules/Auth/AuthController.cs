using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Sesión del usuario. El access token (JWT, 15 min) viaja en el encabezado Authorization y el frontend
/// lo guarda solo en memoria. El token de refresh viaja en una cookie httpOnly (JavaScript no puede
/// leerla) y sirve para obtener un access token nuevo al recargar la página o cuando vence.
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    AppDbContext db,
    TokenService tokens,
    AuthOptions options,
    IPasswordHasher<User> passwordHasher,
    IMessagingService messaging,
    ILogger<AuthController> logger) : ControllerBase
{
    public const string RefreshCookieName = "clinicapp_refresh";

    // Si el frontend pide dos renovaciones casi a la vez (por ejemplo, dos pestañas al recargar),
    // la segunda llega con el token que la primera acaba de reemplazar. Dentro de este margen no se
    // considera robo.
    private static readonly TimeSpan RotationGracePeriod = TimeSpan.FromSeconds(30);

    // Hash de una contraseña ficticia: si el correo no existe, se verifica contra él igual, para que
    // la respuesta tarde lo mismo y no revele qué correos tienen cuenta.
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => new PasswordHasher<User>().HashPassword(new User(), Guid.NewGuid().ToString()));

    /// <summary>Inicia sesión con el correo o el nombre de usuario, y la contraseña.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await FindByIdentifierAsync(request, cancellationToken);

        if (user is null)
        {
            passwordHasher.VerifyHashedPassword(new User(), DummyPasswordHash.Value, request.Password);
            return InvalidCredentials();
        }

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return InvalidCredentials();
        }

        // Solo se dice que la cuenta está desactivada o bloqueada si la contraseña era correcta.
        if (user.Status != AccountStatuses.Active)
        {
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: user.Status == AccountStatuses.Blocked ? "Tu cuenta está bloqueada" : "Tu cuenta está desactivada",
                detail: "Comunícate con el administrador de la clínica.");
        }

        // El algoritmo de cifrado se actualizó desde que se guardó la contraseña: se vuelve a cifrar.
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        }

        user.LastLoginAt = DateTime.UtcNow;
        return await StartSessionAsync(user, request.RememberMe, cancellationToken);
    }

    /// <summary>
    /// Renueva la sesión con la cookie de refresh: devuelve un access token nuevo y reemplaza la cookie
    /// (rotación). El frontend lo llama al cargar la app y cuando el access token vence.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (Request.Cookies[RefreshCookieName] is not { Length: > 0 } rawToken)
        {
            return SessionExpired();
        }

        var tokenHash = TokenService.Hash(rawToken);
        var stored = await db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        var now = DateTime.UtcNow;

        if (stored is null || stored.ExpiresAt <= now || !stored.User.Active)
        {
            return SessionExpired();
        }

        RefreshToken? replacing = null;

        if (stored.RevokedAt is { } revokedAt)
        {
            // Cerrado por logout, por cambio de contraseña o por seguridad: la sesión terminó.
            if (stored.ReplacedByTokenId is null)
            {
                return SessionExpired();
            }

            // Reemplazado hace más de 30 s: el dueño ya usa el token nuevo, así que quien manda este
            // puede tener una cookie robada. Se cierran todas las sesiones del usuario.
            if (now - revokedAt > RotationGracePeriod)
            {
                logger.LogWarning("Reutilización de un token de refresh ya reemplazado del usuario {UserId}: se cierran todas sus sesiones.", stored.UserId);
                await RevokeAllSessionsAsync(stored.UserId, cancellationToken);
                return SessionExpired();
            }

            // Renovación casi simultánea a la anterior: se entrega otra sesión sin tocar el token viejo.
        }
        else
        {
            // Rotación normal: el token usado deja de valer y queda enlazado al nuevo.
            stored.RevokedAt = now;
            replacing = stored;
        }

        // La sesión renovada conserva el "Recordarme" con el que se inició.
        return await StartSessionAsync(stored.User, stored.Persistent, cancellationToken, replacing);
    }

    /// <summary>Cierra la sesión: invalida el token de refresh y borra la cookie.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies[RefreshCookieName] is { Length: > 0 } rawToken)
        {
            var tokenHash = TokenService.Hash(rawToken);
            await db.RefreshTokens
                .Where(t => t.TokenHash == tokenHash && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow), cancellationToken);
        }

        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>Datos del usuario de la sesión actual.</summary>
    [HttpGet("me")]
    [AnyAuthenticated]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        var user = await FindCurrentUserAsync(cancellationToken);
        return user is null ? SessionExpired() : await ToDtoAsync(user, cancellationToken);
    }

    /// <summary>Guarda el perfil de "Mi perfil" y devuelve el usuario actualizado.</summary>
    [HttpPut("me/profile")]
    [AnyAuthenticated]
    public async Task<ActionResult<AuthUserDto>> UpdateProfile(UserProfileRequest request, CancellationToken cancellationToken)
    {
        var user = await FindCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return SessionExpired();
        }

        user.Profile = request.ToEntity();
        await db.SaveChangesAsync(cancellationToken);

        return await ToDtoAsync(user, cancellationToken);
    }

    /// <summary>
    /// PUT /api/auth/me/identity: nombres, apellidos y teléfono de la propia ficha (ADM-05, F9). Con otros nombres, la
    /// cuenta y su profesional pasan a mostrarse como "Nombres Apellidos" (F2). El documento y las sedes solo los
    /// cambia quien administra el personal.
    /// </summary>
    [HttpPut("me/identity")]
    [AnyAuthenticated]
    public async Task<ActionResult<AuthUserDto>> UpdateIdentity(Staff.StaffIdentityRequest request, CancellationToken cancellationToken)
    {
        var user = await FindCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return SessionExpired();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await Staff.StaffPeople.ReconcileAsync(db, [user.Id], [], cancellationToken);
        var person = await db.StaffMembers.FirstAsync(member => member.UserId == user.Id, cancellationToken);
        var firstName = request.FirstName.Trim();
        var lastName = request.LastName.Trim();

        if (person.FirstName != firstName || person.LastName != lastName)
        {
            var name = Staff.StaffPeople.FullName(firstName, lastName);
            user.Name = name;
            if (person.ProfessionalId is { } professionalId)
            {
                var professional = await db.Professionals.FirstAsync(entry => entry.Id == professionalId, cancellationToken);
                professional.Name = name;
            }
        }
        person.FirstName = firstName;
        person.LastName = lastName;
        person.Phone = Validation.Clean(request.Phone);
        person.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await ToDtoAsync(user, cancellationToken);
    }

    /// <summary>
    /// Cambia el propio nombre de usuario desde "Mi perfil". Vacío o null lo quita. <c>409</c> si otra cuenta ya
    /// lo usa. El correo, en cambio, solo lo cambia el admin.
    /// </summary>
    [HttpPut("me/username")]
    [AnyAuthenticated]
    public async Task<ActionResult<AuthUserDto>> UpdateUsername(UsernameRequest request, CancellationToken cancellationToken)
    {
        var user = await FindCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return SessionExpired();
        }

        var username = Usernames.Normalize(request.Username);
        if (username is not null && await db.Users.AnyAsync(other => other.Username == username && other.Id != user.Id, cancellationToken))
        {
            return this.FieldConflict("username", Usernames.Taken);
        }

        user.Username = username;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (this.ToConflict(exception) is { } conflict)
        {
            return conflict;
        }

        return await ToDtoAsync(user, cancellationToken);
    }

    /// <summary>
    /// Envía el enlace para restablecer la contraseña al correo de la cuenta (se pide con el correo o con el
    /// nombre de usuario). Responde siempre 202, exista o no la cuenta, para no revelar qué cuentas existen.
    /// </summary>
    [HttpPost("password-recovery")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> PasswordRecovery(PasswordRecoveryRequest request, CancellationToken cancellationToken)
    {
        var user = await FindByIdentifierAsync(request, cancellationToken);

        if (user is { Active: true })
        {
            // Solo vale el último enlace enviado.
            var lifetime = TimeSpan.FromMinutes(options.PasswordResetMinutes);
            var link = await db.CreatePasswordLinkAsync(options, user.Id, lifetime, cancellationToken);
            // Sale por la cola del servicio de mensajería, en el momento (MSG-01, C5).
            await messaging.EnqueueAsync(
                new StaffEmailRequest(MessageTypes.RecuperacionContrasena, user.Id, link.Url, link.ExpiresAt, lifetime), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Accepted();
    }

    /// <summary>Fija la contraseña nueva con el token del enlace. Cierra todas las sesiones abiertas.</summary>
    [HttpPost("password-reset")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> PasswordReset(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        var tokenHash = TokenService.Hash(request.Token);
        var now = DateTime.UtcNow;

        var resetToken = await db.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (resetToken is null || resetToken.UsedAt is not null || resetToken.ExpiresAt <= now || !resetToken.User.Active)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "El enlace no es válido o ya expiró",
                detail: "Solicita uno nuevo desde «Recuperar contraseña».");
        }

        resetToken.UsedAt = now;
        resetToken.User.PasswordHash = passwordHasher.HashPassword(resetToken.User, request.Password);
        // Desde ahora la cuenta deja de estar "pendiente".
        resetToken.User.PasswordSetAt = now;
        await db.SaveChangesAsync(cancellationToken);

        // Si alguien tenía una sesión abierta con la contraseña anterior, se cierra.
        await RevokeAllSessionsAsync(resetToken.UserId, cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Registra una solicitud de acceso desde "Solicitar acceso". Si el correo ya tiene una solicitud abierta (que no
    /// está en <c>created</c>), la actualiza y la vuelve a <c>pending</c> en vez de crear otra. Responde siempre 202,
    /// para no revelar si el correo ya había pedido acceso o tiene cuenta.
    /// </summary>
    [HttpPost("access-requests")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> CreateAccessRequest(AccessRequestRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        try
        {
            await SaveAccessRequestAsync(email, request, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName: AccessRequestConfiguration.OpenEmailIndex,
        })
        {
            // Otro envío del mismo correo creó la solicitud abierta justo antes: se actualiza esa.
            db.ChangeTracker.Clear();
            await SaveAccessRequestAsync(email, request, cancellationToken);
        }

        return Accepted();
    }

    private async Task SaveAccessRequestAsync(string email, AccessRequestRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var firstName = Validation.Clean(request.FirstName);
        var lastName = Validation.Clean(request.LastName);
        var fullName = firstName.Length > 0 ? $"{firstName} {lastName}".Trim() : request.FullName.Trim();
        if (firstName.Length == 0) (firstName, lastName) = SplitFullName(fullName);

        var open = await db.AccessRequests.FirstOrDefaultAsync(
            entry => entry.Email == email && entry.Status != AccessRequestStatus.Created, cancellationToken);
        if (open is null)
        {
            open = new AccessRequest { Id = Guid.CreateVersion7(), Email = email, CreatedAt = now };
            db.AccessRequests.Add(open);
        }

        open.FirstName = firstName;
        open.LastName = lastName;
        open.FullName = fullName;
        open.RequestedUsername = Usernames.Normalize(request.RequestedUsername);
        open.Institution = Validation.Clean(request.Institution);
        open.Message = Validation.Clean(request.Message);
        open.Status = AccessRequestStatus.Pending;
        open.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Primera palabra como nombres y el resto como apellidos (lo mismo que hace el front con los datos viejos).</summary>
    public static (string FirstName, string LastName) SplitFullName(string fullName)
    {
        var parts = fullName.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return (parts.ElementAtOrDefault(0) ?? "", parts.ElementAtOrDefault(1) ?? "");
    }

    // ───────────── Ayudantes ─────────────

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private async Task<AuthUserDto> ToDtoAsync(User user, CancellationToken cancellationToken) =>
        AuthUserDto.FromEntity(user, await db.ModulesForUserAsync(user.Id, cancellationToken), await PersonOfAsync(user.Id, cancellationToken));

    /// <summary>La ficha del personal de la cuenta (ADM-05), o null.</summary>
    private Task<Staff.StaffMember?> PersonOfAsync(Guid userId, CancellationToken cancellationToken) =>
        db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(member => member.UserId == userId, cancellationToken);

    /// <summary>La cuenta del correo (si el identificador lleva <c>@</c>) o del nombre de usuario, o null.</summary>
    private Task<User?> FindByIdentifierAsync(AccountIdentifierRequest request, CancellationToken cancellationToken)
    {
        if (request.IsEmail)
        {
            var email = NormalizeEmail(request.Value);
            return db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        }

        var username = Usernames.Normalize(request.Value);
        return db.Users.FirstOrDefaultAsync(u => u.Username == username, cancellationToken);
    }

    /// <summary>
    /// Crea un token de refresh, lo pone en la cookie y devuelve el access token. Con <paramref name="persistent"/>
    /// ("Recordarme") la cookie tiene fecha de vencimiento; si no, es de sesión y el token vence antes.
    /// </summary>
    private async Task<ActionResult<LoginResponse>> StartSessionAsync(
        User user, bool persistent, CancellationToken cancellationToken, RefreshToken? replacing = null)
    {
        var now = DateTime.UtcNow;
        var rawToken = TokenService.NewOpaqueToken();
        var refreshToken = new RefreshToken
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            TokenHash = TokenService.Hash(rawToken),
            CreatedAt = now,
            ExpiresAt = persistent ? now.AddDays(options.RefreshTokenDays) : now.AddHours(options.SessionRefreshHours),
            Persistent = persistent,
        };
        db.RefreshTokens.Add(refreshToken);

        if (replacing is not null)
        {
            replacing.ReplacedByTokenId = refreshToken.Id;
        }

        await db.SaveChangesAsync(cancellationToken);

        SetRefreshCookie(rawToken, persistent ? refreshToken.ExpiresAt : null);
        // Los módulos se calculan en cada inicio y renovación: un cambio de roles se aplica al renovar (15 min como máximo).
        var modules = await db.ModulesForUserAsync(user.Id, cancellationToken);
        var (accessToken, expiresIn) = tokens.CreateAccessToken(user, modules);
        return new LoginResponse(accessToken, expiresIn, AuthUserDto.FromEntity(user, modules, await PersonOfAsync(user.Id, cancellationToken)));
    }

    private Task RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken) =>
        db.RevokeAllSessionsAsync(userId, cancellationToken);

    private async Task<User?> FindCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return null;
        }

        return await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.Active, cancellationToken);
    }

    // Cookie solo para /api/auth: el navegador no la manda a los demás endpoints.
    // SameSite=Strict: no viaja en peticiones que empiezan en otro sitio (protege contra CSRF).
    // Secure: solo por HTTPS (los navegadores aceptan http://localhost como excepción en desarrollo).
    private CookieOptions RefreshCookieOptions(DateTime? expires = null) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expires,
        IsEssential = true,
    };

    /// <summary>Sin <paramref name="expiresAt"/>, cookie de sesión: el navegador la borra al cerrarse.</summary>
    private void SetRefreshCookie(string token, DateTime? expiresAt) =>
        Response.Cookies.Append(RefreshCookieName, token, RefreshCookieOptions(expiresAt));

    private void DeleteRefreshCookie() =>
        Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions());

    private ObjectResult InvalidCredentials() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: InvalidCredentialsMessage);

    /// <summary>El mismo mensaje exista o no la cuenta, y se entre con el correo o con el usuario.</summary>
    public const string InvalidCredentialsMessage = "Correo, usuario o contraseña incorrectos";

    private ObjectResult SessionExpired()
    {
        DeleteRefreshCookie();
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Tu sesión expiró. Inicia sesión de nuevo");
    }
}
