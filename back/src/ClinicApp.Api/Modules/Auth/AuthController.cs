using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Platform;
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
/// <para>Cada sesión es de <b>una clínica</b> (MC-01): quien trabaja en varias la elige al entrar
/// (<c>POST /auth/select-institution</c>) y puede cambiarla sin volver a escribir la contraseña.</para>
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    AppDbContext db,
    TokenService tokens,
    AuthOptions options,
    IPasswordHasher<User> passwordHasher,
    IMessagingService messaging,
    MessagingSettings messagingSettings,
    TenantContext tenant,
    SurfaceContext surface,
    PlatformOptions platform,
    SecondFactorService secondFactor,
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
    public async Task<ActionResult<LoginResult>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        // PL-01: por la plataforma, solo si está encendida.
        var onPlatform = surface.IsPlatform;
        if (onPlatform && !platform.Enabled) return NotFound();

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

        // P5: una cuenta en la dirección equivocada recibe lo mismo que una contraseña equivocada, después de verificarla
        // igual (el mismo tiempo): nunca se dice que es una cuenta de plataforma. Por la plataforma, solo las activas.
        if (onPlatform ? !await PlatformAccounts.IsActiveAdminAsync(db, user.Id, cancellationToken)
                       : await PlatformAccounts.IsPlatformAccountAsync(db, user.Id, cancellationToken))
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

        // PL-02: por la plataforma, la contraseña no alcanza. Con el segundo factor configurado se pide el código; sin él,
        // se configura ahora (salvo en desarrollo con Platform:RequireSecondFactor=false). El pase dura 5 minutos.
        if (onPlatform && (user.TotpEnabledAt is not null || platform.RequireSecondFactor))
        {
            var pass = await secondFactor.IssuePassAsync(user, request.RememberMe, cancellationToken);
            return new LoginResult(null, null, null,
                RequiresSecondFactor: user.TotpEnabledAt is not null, RequiresSecondFactorSetup: user.TotpEnabledAt is null, SecondFactorToken: pass);
        }

        user.LastLoginAt = DateTime.UtcNow;

        if (onPlatform)
        {
            var platformSession = await StartPlatformSessionAsync(user, request.RememberMe, cancellationToken);
            return platformSession.Value is { } platformValue ? LoginResult.FromSession(platformValue) : platformSession.Result!;
        }

        // MC-01: con una sola clínica entra directo; con varias, todavía sin sesión, elige con el pase.
        var institutions = await SessionInstitutions.ChoicesAsync(db, user.Id, cancellationToken);
        if (institutions.Count == 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            // Si tiene fichas, todas están dadas de baja: para la persona, su cuenta está desactivada.
            var hasMembers = await db.StaffMembers.IgnoreQueryFilters().AnyAsync(member => member.UserId == user.Id, cancellationToken);
            return Problem(statusCode: StatusCodes.Status403Forbidden,
                title: hasMembers ? "Tu cuenta está desactivada" : SessionInstitutions.NoActiveInstitution,
                detail: hasMembers ? "Comunícate con el administrador de la clínica." : SessionInstitutions.NoActiveInstitutionDetail);
        }
        if (institutions.Count > 1)
        {
            await db.SaveChangesAsync(cancellationToken);
            return new LoginResult(null, null, null, RequiresInstitution: true,
                SelectionToken: tokens.CreateSelectionToken(user.Id, request.RememberMe), Institutions: institutions);
        }

        var member = await SessionInstitutions.ActiveMemberAsync(db, user.Id, institutions[0].Id, cancellationToken);
        var session = await StartSessionAsync(user, member!, request.RememberMe, cancellationToken);
        return session.Value is { } value ? LoginResult.FromSession(value) : session.Result!;
    }

    // ───────────── Segundo factor de la plataforma (PL-02) ─────────────

    /// <summary>
    /// El segundo paso del login de plataforma: con el pase del login y el código de la app o un código de respaldo, abre
    /// la sesión. <c>401</c> "El código no es válido"; a los 5 equivocados seguidos el pase deja de valer y hay que volver
    /// a poner la contraseña.
    /// </summary>
    [HttpPost("login/second-factor")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<LoginResponse>> SecondFactorLogin(SecondFactorLoginRequest request, CancellationToken cancellationToken)
    {
        if (!surface.IsPlatform || !platform.Enabled) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await secondFactor.OpenPassAsync(request.SecondFactorToken, cancellationToken) is not { } pass) return SecondFactorPassExpired();
        var user = pass.User;
        if (user.TotpEnabledAt is null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Primero configura el segundo factor",
                detail: "Escanea el código QR con la app autenticadora.");
        }

        var valid = string.IsNullOrWhiteSpace(request.RecoveryCode)
            ? secondFactor.VerifyCode(user, request.Code)
            : await secondFactor.UseRecoveryCodeAsync(user.Id, request.RecoveryCode, cancellationToken);
        if (!valid)
        {
            var message = await secondFactor.FailAsync(user, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: message);
        }

        SecondFactorService.ClosePass(user);
        user.LastLoginAt = DateTime.UtcNow;
        var session = await StartPlatformSessionAsync(user, pass.Persistent, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return session;
    }

    /// <summary>
    /// La primera vez (o después de restablecerlo): un secreto nuevo, pendiente hasta confirmarlo, con el enlace
    /// <c>otpauth://</c> para el código QR y el secreto para escribirlo a mano. Pedirlo otra vez lo reemplaza.
    /// </summary>
    [HttpPost("platform/totp/setup")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<SecondFactorSetupDto>> SecondFactorSetup(SecondFactorPassRequest request, CancellationToken cancellationToken)
    {
        if (!surface.IsPlatform || !platform.Enabled) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await secondFactor.OpenPassAsync(request.SecondFactorToken, cancellationToken) is not { } pass) return SecondFactorPassExpired();
        if (pass.User.TotpEnabledAt is not null) return SecondFactorAlreadyConfigured();

        var (otpAuthUri, secret) = secondFactor.NewPendingSecret(pass.User);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SecondFactorSetupDto(otpAuthUri, secret);
    }

    /// <summary>
    /// Confirma el secreto con un código de la app: el segundo factor queda configurado, se abre la sesión y se devuelven
    /// los 10 códigos de respaldo <b>una sola vez</b>.
    /// </summary>
    [HttpPost("platform/totp/confirm")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<SecondFactorConfirmResponse>> SecondFactorConfirm(SecondFactorConfirmRequest request, CancellationToken cancellationToken)
    {
        if (!surface.IsPlatform || !platform.Enabled) return NotFound();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await secondFactor.OpenPassAsync(request.SecondFactorToken, cancellationToken) is not { } pass) return SecondFactorPassExpired();
        var user = pass.User;
        if (user.TotpEnabledAt is not null) return SecondFactorAlreadyConfigured();
        if (user.TotpSecret is null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Primero pide el código QR");
        }
        if (!secondFactor.VerifyCode(user, request.Code))
        {
            var message = await secondFactor.FailAsync(user, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: message);
        }

        user.TotpEnabledAt = DateTime.UtcNow;
        SecondFactorService.ClosePass(user);
        user.LastLoginAt = DateTime.UtcNow;
        var codes = await secondFactor.NewRecoveryCodesAsync(user.Id, cancellationToken);
        var session = await StartPlatformSessionAsync(user, pass.Persistent, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var value = session.Value!;
        return new SecondFactorConfirmResponse(value.AccessToken, value.ExpiresIn, value.User, codes);
    }

    /// <summary>Con la sesión abierta y un código de la app: 10 códigos de respaldo nuevos; los anteriores dejan de valer.</summary>
    [HttpPost("platform/recovery-codes")]
    [RequirePlatform]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<RecoveryCodesDto>> NewRecoveryCodes(SecondFactorCodeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await CurrentPlatformUserWithCodeAsync(request.Code, cancellationToken) is not { } user) return InvalidSecondFactorCode();
        var codes = await secondFactor.NewRecoveryCodesAsync(user.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RecoveryCodesDto(codes);
    }

    /// <summary>
    /// "Cambiar de teléfono": con la sesión abierta y un código de la app, borra el segundo factor. En el próximo ingreso
    /// se configura de nuevo. Las demás sesiones de la cuenta se cierran; la actual sigue.
    /// </summary>
    [HttpPost("platform/totp/reset")]
    [RequirePlatform]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> ResetOwnSecondFactor(SecondFactorCodeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await CurrentPlatformUserWithCodeAsync(request.Code, cancellationToken) is not { } user) return InvalidSecondFactorCode();
        await secondFactor.ClearAsync(user, cancellationToken);
        var current = Request.Cookies[RefreshCookieName] is { Length: > 0 } raw ? TokenService.Hash(raw) : null;
        await db.RefreshTokens.Where(token => token.UserId == user.Id && token.RevokedAt == null && token.TokenHash != current)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, DateTime.UtcNow), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>La cuenta de la sesión de plataforma, si tiene el segundo factor y el código vale (queda usado). Guarda.</summary>
    private async Task<User?> CurrentPlatformUserWithCodeAsync(string code, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId) return null;
        await secondFactor.LockAsync(userId, cancellationToken);
        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Id == userId, cancellationToken);
        if (user?.TotpEnabledAt is null || !secondFactor.VerifyCode(user, code)) return null;
        await db.SaveChangesAsync(cancellationToken);
        return user;
    }

    private ObjectResult SecondFactorPassExpired() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: SecondFactorService.PassExpired);

    private ObjectResult SecondFactorAlreadyConfigured() =>
        Problem(statusCode: StatusCodes.Status409Conflict, title: "El segundo factor ya está configurado");

    private ObjectResult InvalidSecondFactorCode()
    {
        ModelState.AddModelError("code", SecondFactorService.InvalidCode);
        return this.ValidationError(ModelState);
    }

    /// <summary>
    /// Elige la clínica de la sesión (MC-01 § 6). Con <c>selectionToken</c>: después de un login con varias clínicas.
    /// Sin él: cambia de clínica con la sesión actual (la cookie de renovación), que se cierra. 401 si el pase no vale
    /// o venció (o no hay sesión); 403 si la persona no tiene una ficha activa en esa clínica o la clínica está
    /// desactivada.
    /// </summary>
    [HttpPost("select-institution")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<LoginResponse>> SelectInstitution(SelectInstitutionRequest request, CancellationToken cancellationToken)
    {
        Guid userId;
        bool persistent;
        RefreshToken? current = null;
        if (request.SelectionToken is { Length: > 0 } selectionToken)
        {
            if (await tokens.ReadSelectionTokenAsync(selectionToken) is not { } pass)
            {
                return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "El tiempo para elegir la clínica venció. Inicia sesión de nuevo");
            }
            (userId, persistent) = pass;
        }
        else
        {
            if (Request.Cookies[RefreshCookieName] is not { Length: > 0 } rawToken) return SessionExpired();
            var tokenHash = TokenService.Hash(rawToken);
            current = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
            if (current is null || current.RevokedAt is not null || current.ExpiresAt <= DateTime.UtcNow) return SessionExpired();
            (userId, persistent) = (current.UserId, current.Persistent);
        }

        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Id == userId && entry.Active, cancellationToken);
        if (user is null) return SessionExpired();

        var member = await SessionInstitutions.ActiveMemberAsync(db, userId, request.InstitutionId!.Value, cancellationToken);
        if (member is null)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "No tienes acceso a esa clínica",
                detail: SessionInstitutions.NoActiveInstitutionDetail);
        }

        // Cambiar de clínica cierra la sesión de la anterior (MC-01 D9).
        if (current is not null) current.RevokedAt = DateTime.UtcNow;
        return await StartSessionAsync(user, member, persistent, cancellationToken);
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

        // PL-01: una sesión de plataforma (sin clínica) solo se renueva por la plataforma encendida, y una de clínica solo
        // por la app de las clínicas. Cada dominio tiene su cookie, así que no deberían cruzarse.
        Staff.StaffMember? member = null;
        if (stored.InstitutionId is not { } institutionId)
        {
            if (!surface.IsPlatform || !platform.Enabled || !await PlatformAccounts.IsActiveAdminAsync(db, stored.UserId, cancellationToken))
            {
                return SessionExpired();
            }
        }
        else
        {
            // La sesión es de una clínica (MC-01 D9): si la clínica o la ficha se desactivaron, termina.
            member = surface.IsPlatform ? null : await SessionInstitutions.ActiveMemberAsync(db, stored.UserId, institutionId, cancellationToken);
            if (member is null)
            {
                return SessionExpired();
            }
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

        // La sesión renovada conserva el "Recordarme" y la clínica (o la plataforma) con los que se inició.
        return member is null
            ? await StartPlatformSessionAsync(stored.User, stored.Persistent, cancellationToken, replacing)
            : await StartSessionAsync(stored.User, member, stored.Persistent, cancellationToken, replacing);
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
    [AllowPlatformSession]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        var user = await FindCurrentUserAsync(cancellationToken);
        return user is null ? SessionExpired() : await ToDtoAsync(user, cancellationToken);
    }

    /// <summary>Guarda el perfil de "Mi perfil" y devuelve el usuario actualizado.</summary>
    [HttpPut("me/profile")]
    [AnyAuthenticated]
    [AllowPlatformSession]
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
        // La ficha de la clínica de la sesión (MC-01).
        var person = await db.StaffMembers.FirstOrDefaultAsync(member => member.UserId == user.Id, cancellationToken);
        if (person is null)
        {
            return SessionExpired();
        }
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
    [AllowPlatformSession]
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
    /// GET /api/auth/options (público, PL-01 § 6): lo que los dos logins necesitan saber antes de la sesión.
    /// <c>passwordRecovery</c> es <c>true</c> solo con el correo de la plataforma configurado (<c>Messaging:Email:Provider</c>):
    /// sin correo (P18), "Recuperar contraseña" no puede enviar nada y el front lo oculta.
    /// </summary>
    [HttpGet("options")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Public)]
    public AuthOptionsDto GetOptions() => new(PasswordRecoveryAvailable);

    private bool PasswordRecoveryAvailable => messagingSettings.Email.Provider.Length > 0;

    /// <summary>
    /// Envía el enlace para restablecer la contraseña al correo de la cuenta (se pide con el correo o con el
    /// nombre de usuario). Responde siempre 202, exista o no la cuenta, para no revelar qué cuentas existen.
    /// Sin correo de la plataforma (P18) responde igual, pero no crea el enlace ni encola nada.
    /// </summary>
    [HttpPost("password-recovery")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> PasswordRecovery(PasswordRecoveryRequest request, CancellationToken cancellationToken)
    {
        if (!PasswordRecoveryAvailable) return Accepted();

        var user = await FindByIdentifierAsync(request, cancellationToken);

        // Solo quien puede entrar a alguna clínica (MC-01). El correo queda en el historial de la última clínica que
        // usó, con su plantilla.
        var institutions = user is { Active: true } ? await SessionInstitutions.ChoicesAsync(db, user.Id, cancellationToken) : [];
        if (user is not null && institutions.Count > 0)
        {
            tenant.Use(institutions[0].Id);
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

        // Sirve para quien puede entrar a alguna clínica o es una cuenta de plataforma activa (PL-01).
        if (resetToken is null || resetToken.UsedAt is not null || resetToken.ExpiresAt <= now || !resetToken.User.Active
            || ((await SessionInstitutions.ChoicesAsync(db, resetToken.UserId, cancellationToken)).Count == 0
                && !await PlatformAccounts.IsActiveAdminAsync(db, resetToken.UserId, cancellationToken)))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "El enlace no es válido o ya expiró",
                detail: PasswordRecoveryAvailable
                    ? "Solicita uno nuevo desde «Recuperar contraseña»."
                    : "Pide un enlace nuevo a quien te lo envió.");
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
        // MC-01 D4: la solicitud es de la clínica de su código. Un código que no existe responde igual (202), para no
        // revelar qué clínicas usan la app, pero no se guarda. Sin código, solo si hay una sola clínica activa.
        var code = request.InstitutionCode?.Trim().ToLowerInvariant();
        var clinics = await db.Institutions.AsNoTracking()
            .Where(institution => institution.Active && (string.IsNullOrEmpty(code) || institution.Slug == code))
            .Select(institution => institution.Id).Take(2).ToListAsync(cancellationToken);
        if (clinics.Count != 1)
        {
            return Accepted();
        }
        tenant.Use(clinics[0]);

        var email = NormalizeEmail(request.Email);
        // P5: el correo de una cuenta de plataforma no puede pedir acceso a una clínica. Responde igual, pero no se guarda.
        if (await PlatformAccounts.IsPlatformEmailAsync(db, email, cancellationToken))
        {
            return Accepted();
        }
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

    /// <summary>El usuario con lo de su ficha en la clínica de la sesión, y sus clínicas (MC-01).</summary>
    private async Task<AuthUserDto> ToDtoAsync(User user, CancellationToken cancellationToken)
    {
        if (User.IsPlatformSession()) return AuthUserDto.ForPlatform(user, await RecoveryCodesLeftAsync(user, cancellationToken));
        var person = await db.StaffMembers.AsNoTracking().FirstAsync(member => member.UserId == user.Id, cancellationToken);
        return AuthUserDto.FromEntity(
            user,
            await db.ModulesForUserAsync(user.Id, cancellationToken),
            person,
            await SessionInstitutions.CurrentAsync(db, tenant.InstitutionId, cancellationToken),
            await SessionInstitutions.ChoicesAsync(db, user.Id, cancellationToken),
            await ScopeBranchesAsync(person, cancellationToken));
    }

    /// <summary>MC-03: con alcance <c>sedes</c>, sus sedes asignadas; con <c>clinica</c>, ninguna (ve todas).</summary>
    private async Task<Guid[]> ScopeBranchesAsync(Staff.StaffMember person, CancellationToken cancellationToken)
    {
        if (person.Scope != Staff.StaffScopes.Sedes) return [];
        return [.. await db.StaffBranchAssignments.Where(link => link.StaffMemberId == person.Id).Select(link => link.BranchId).ToListAsync(cancellationToken)];
    }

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
        User user, Staff.StaffMember member, bool persistent, CancellationToken cancellationToken, RefreshToken? replacing = null)
    {
        var now = DateTime.UtcNow;
        // Desde acá, todo es de la clínica de esta ficha (MC-01).
        tenant.Use(member.InstitutionId);
        if (replacing is null) member.LastSelectedAt = now;
        var rawToken = TokenService.NewOpaqueToken();
        var refreshToken = new RefreshToken
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            InstitutionId = member.InstitutionId,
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
        var (accessToken, expiresIn) = tokens.CreateAccessToken(user, member, modules, await ScopeBranchesAsync(member, cancellationToken));
        return new LoginResponse(accessToken, expiresIn, await ToDtoAsync(user, cancellationToken));
    }

    /// <summary>
    /// La sesión de plataforma (PL-01 § 3): un token de refresh sin clínica y un access token con el claim
    /// <c>platform</c>. Lo demás, como <see cref="StartSessionAsync"/>.
    /// </summary>
    private async Task<ActionResult<LoginResponse>> StartPlatformSessionAsync(
        User user, bool persistent, CancellationToken cancellationToken, RefreshToken? replacing = null)
    {
        var now = DateTime.UtcNow;
        var rawToken = TokenService.NewOpaqueToken();
        var refreshToken = new RefreshToken
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            InstitutionId = null,
            TokenHash = TokenService.Hash(rawToken),
            CreatedAt = now,
            ExpiresAt = persistent ? now.AddDays(options.RefreshTokenDays) : now.AddHours(options.SessionRefreshHours),
            Persistent = persistent,
        };
        db.RefreshTokens.Add(refreshToken);
        if (replacing is not null) replacing.ReplacedByTokenId = refreshToken.Id;
        await db.SaveChangesAsync(cancellationToken);

        SetRefreshCookie(rawToken, persistent ? refreshToken.ExpiresAt : null);
        var (accessToken, expiresIn) = tokens.CreatePlatformAccessToken(user);
        return new LoginResponse(accessToken, expiresIn, AuthUserDto.ForPlatform(user, await RecoveryCodesLeftAsync(user, cancellationToken)));
    }

    /// <summary>Los códigos de respaldo sin usar, si la cuenta tiene el segundo factor (PL-02).</summary>
    private async Task<int?> RecoveryCodesLeftAsync(User user, CancellationToken cancellationToken) =>
        user.TotpEnabledAt is null ? null : await secondFactor.RecoveryCodesLeftAsync(user.Id, cancellationToken);

    private Task RevokeAllSessionsAsync(Guid userId, CancellationToken cancellationToken) =>
        db.RevokeAllSessionsAsync(userId, cancellationToken);

    /// <summary>
    /// La cuenta de la sesión, si sigue activa y con su ficha activa en la clínica de la sesión. Con una sesión de
    /// plataforma, si sigue siendo una cuenta de plataforma activa.
    /// </summary>
    private async Task<User?> FindCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return null;
        }

        if (User.IsPlatformSession())
        {
            return await PlatformAccounts.IsActiveAdminAsync(db, userId, cancellationToken)
                ? await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
                : null;
        }

        if (!await db.StaffMembers.AnyAsync(member => member.UserId == userId && member.Status == Staff.StaffStatuses.Active, cancellationToken))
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
