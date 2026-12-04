using Warehouse.Api.Data;
using Warehouse.Api.Security;
using Warehouse.Shared;

namespace Warehouse.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Autenticación");

        // Login: valida credenciales y devuelve el token JWT.
        g.MapPost("/login", async (LoginRequest req, UserRepository users, JwtTokenService jwt, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
                return Results.BadRequest(new { error = "Usuario y contraseña obligatorios." });

            var user = await users.GetByUsernameAsync(req.Username, ct);
            if (user is null || !user.Active || !PasswordHasher.Verify(req.Password, user.PasswordHash))
                return Results.Json(new { error = "Usuario o contraseña incorrectos." }, statusCode: StatusCodes.Status401Unauthorized);

            var (token, _) = jwt.Issue(user);
            var info = new UserInfo(user.Id, user.Username, user.DisplayName, user.Role);
            return Results.Ok(new AuthResponse(token, info));
        }).AllowAnonymous();

        // Datos del usuario autenticado (a partir del token).
        g.MapGet("/me", (System.Security.Claims.ClaimsPrincipal principal) =>
        {
            var id = principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                     ?? principal.FindFirst("sub")?.Value;
            var name = principal.Identity?.Name ?? "";
            var roleStr = principal.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            Enum.TryParse<UserRole>(roleStr, out var role);
            return Results.Ok(new { id, name, role = role.ToString() });
        }).RequireAuthorization();
    }

    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        // Administración de usuarios: solo Admin.
        var g = app.MapGroup("/api/users").WithTags("Usuarios")
                   .RequireAuthorization(p => p.RequireRole(nameof(UserRole.Admin)));

        g.MapGet("/", async (UserRepository users, CancellationToken ct) =>
            Results.Ok(await users.ListAsync(ct)));
    }
}
