using Warehouse.Api.Data;
using Warehouse.Shared;

namespace Warehouse.Api.Security;

/// <summary>
/// Crea los usuarios iniciales (uno por rol) si la tabla está vacía.
/// La contraseña por defecto se lee de la config "Seed:DefaultPassword".
/// SOLO para arrancar; cámbiala/añade usuarios reales después.
/// </summary>
public static class UserSeeder
{
    private static readonly (string Username, string DisplayName, UserRole Role)[] Defaults =
    {
        ("admin",      "Administrador",   UserRole.Admin),
        ("supervisor", "Supervisor",      UserRole.Supervisor),
        ("operario",   "Operario",        UserRole.Operario),
        ("lectura",    "Solo lectura",    UserRole.ReadOnly),
    };

    public static async Task RunAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var repo = services.GetRequiredService<UserRepository>();
        if (await repo.CountAsync() > 0) return;

        var password = config["Seed:DefaultPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("No hay 'Seed:DefaultPassword'; se omite la siembra de usuarios.");
            return;
        }

        var hash = PasswordHasher.Hash(password);
        foreach (var (username, displayName, role) in Defaults)
            await repo.InsertAsync(Guid.NewGuid(), username, displayName, role, hash);

        logger.LogInformation("Usuarios iniciales creados: {Users} (contraseña por defecto en config Seed).",
            string.Join(", ", Defaults.Select(d => d.Username)));
    }
}
