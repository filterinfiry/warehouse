namespace Warehouse.Shared;

/// <summary>Roles de usuario. Los permisos concretos de cada uno se definen en <see cref="Permissions"/>.</summary>
public enum UserRole
{
    Admin = 0,       // Administrador: ve y hace todo
    Supervisor = 1,  // Supervisor: operativo ampliado
    Operario = 2,    // Operario / mozo de almacén
    ReadOnly = 3     // Solo lectura
}

public static class Roles
{
    /// <summary>Nombre legible (español) del rol.</summary>
    public static string Name(UserRole role) => role switch
    {
        UserRole.Admin => "Administrador",
        UserRole.Supervisor => "Supervisor",
        UserRole.Operario => "Operario",
        UserRole.ReadOnly => "Solo lectura",
        _ => role.ToString()
    };
}

// --- Contratos de autenticación -----------------------------------------

public record LoginRequest(string Username, string Password);

/// <summary>Respuesta del login: token JWT + datos del usuario.</summary>
public record AuthResponse(string Token, UserInfo User);

/// <summary>Datos públicos del usuario que maneja el cliente.</summary>
public record UserInfo(Guid Id, string Username, string DisplayName, UserRole Role);

/// <summary>Usuario para el listado de administración.</summary>
public record UserSummary(Guid Id, string Username, string DisplayName, UserRole Role, bool Active, DateTimeOffset CreatedAt);

// --- Permisos ------------------------------------------------------------

/// <summary>
/// Mapa central de permisos: qué "secciones" ve cada rol.
/// AJUSTAR AQUÍ cuando se definan los permisos finales de cada rol.
/// Lo usan tanto la navegación del cliente como (más adelante) la API.
/// </summary>
public static class Permissions
{
    // Secciones de la aplicación. Añade nuevas aquí.
    public const string Home = "home";
    public const string Orders = "orders";
    public const string Locations = "locations";
    public const string Users = "users";      // Administración de usuarios (solo Admin)

    private static readonly HashSet<string> Everything =
        new() { Home, Orders, Locations, Users };

    private static readonly HashSet<string> Operational =
        new() { Home, Orders, Locations };

    /// <summary>Secciones visibles para un rol. Punto único a tocar para el reparto de permisos.</summary>
    public static IReadOnlySet<string> SectionsFor(UserRole role) => role switch
    {
        UserRole.Admin => Everything,
        UserRole.Supervisor => Operational,
        UserRole.Operario => Operational,
        UserRole.ReadOnly => Operational,
        _ => new HashSet<string>()
    };

    public static bool CanSee(UserRole role, string section) => SectionsFor(role).Contains(section);
}
