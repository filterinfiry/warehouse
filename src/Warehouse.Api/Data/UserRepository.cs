using Dapper;
using Warehouse.Shared;

namespace Warehouse.Api.Data;

/// <summary>Entidad de usuario tal y como vive en la BD (incluye el hash).</summary>
public sealed class UserEntity
{
    public Guid Id { get; init; }
    public string Username { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public UserRole Role { get; init; }
    public string PasswordHash { get; init; } = "";
    public bool Active { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public class UserRepository
{
    private readonly DbConnectionFactory _db;
    public UserRepository(DbConnectionFactory db) => _db = db;

    public async Task<UserEntity?> GetByUsernameAsync(string username, CancellationToken ct = default)
    {
        using var conn = await _db.OpenAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<UserEntity>(
            """
            select id, username, display_name, role, password_hash, active, created_at
            from users where lower(username) = lower(@username)
            """, new { username });
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        using var conn = await _db.OpenAsync(ct);
        return await conn.ExecuteScalarAsync<int>("select count(*) from users");
    }

    public async Task InsertAsync(Guid id, string username, string displayName, UserRole role,
        string passwordHash, bool active = true, CancellationToken ct = default)
    {
        using var conn = await _db.OpenAsync(ct);
        await conn.ExecuteAsync(
            """
            insert into users (id, username, display_name, role, password_hash, active)
            values (@id, @username, @displayName, @role, @passwordHash, @active)
            """,
            new { id, username, displayName, role = (int)role, passwordHash, active });
    }

    public async Task<List<UserSummary>> ListAsync(CancellationToken ct = default)
    {
        using var conn = await _db.OpenAsync(ct);
        // Materializamos en UserEntity (clase con setters: Dapper mapea bien int->enum y timestamptz)
        // y proyectamos a UserSummary, evitando el gotcha de records posicionales.
        var rows = await conn.QueryAsync<UserEntity>(
            """
            select id, username, display_name, role, password_hash, active, created_at
            from users order by role, lower(username)
            """);
        return rows.Select(u => new UserSummary(u.Id, u.Username, u.DisplayName, u.Role, u.Active, u.CreatedAt))
                   .ToList();
    }
}
