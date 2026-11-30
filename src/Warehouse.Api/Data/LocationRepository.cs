using Dapper;
using Warehouse.Shared;

namespace Warehouse.Api.Data;

/// <summary>
/// Ubicación de mercancía (put-away) y localización por referencia.
/// El hueco se crea al vuelo al ubicar; la búsqueda es libre sobre
/// product_code + barcode + description.
/// </summary>
public class LocationRepository
{
    private readonly DbConnectionFactory _factory;

    public LocationRepository(DbConnectionFactory factory) => _factory = factory;

    /// <summary>
    /// Ubica una referencia en un hueco. Crea el hueco si no existe y acumula la
    /// cantidad si esa misma referencia ya estaba en ese hueco. Devuelve la ubicación resultante.
    /// </summary>
    public async Task<PlacementView> PlaceAsync(PlaceStockRequest req, CancellationToken ct = default)
    {
        var code = req.LocationCode?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("El código de hueco es obligatorio.");
        if (string.IsNullOrWhiteSpace(req.ProductCode) && string.IsNullOrWhiteSpace(req.Barcode))
            throw new ArgumentException("Indica una referencia: código de producto o código de barras.");

        using var conn = await _factory.OpenAsync(ct);
        using var tx = conn.BeginTransaction();

        // 1) Hueco (upsert por código).
        var locationId = await conn.ExecuteScalarAsync<Guid>(
            @"insert into locations (id, code, zone)
              values (@Id, @Code, @Zone)
              on conflict (code) do update set zone = coalesce(excluded.zone, locations.zone)
              returning id;",
            new { Id = Guid.NewGuid(), Code = code, Zone = NullIfBlank(req.Zone) }, tx);

        // 2) Mercancía (upsert por hueco + referencia; acumula cantidad).
        var view = await conn.QuerySingleAsync<PlacementView>(
            @"with up as (
                insert into stock_placements
                    (id, location_id, product_code, barcode, description, quantity, unit, created_at, updated_at)
                values
                    (@Id, @LocationId, @ProductCode, @Barcode, @Description, @Quantity, @Unit, now(), now())
                on conflict (location_id, lower(coalesce(product_code, '')), lower(coalesce(barcode, '')))
                do update set
                    quantity    = stock_placements.quantity + excluded.quantity,
                    description = case when excluded.description <> '' then excluded.description else stock_placements.description end,
                    unit        = coalesce(excluded.unit, stock_placements.unit),
                    updated_at  = now()
                returning id, location_id, product_code, barcode, description, quantity, unit, updated_at
              )
              select up.id, l.code as location_code, l.zone,
                     up.product_code, up.barcode, up.description, up.quantity, up.unit, up.updated_at
              from up join locations l on l.id = up.location_id;",
            new
            {
                Id = Guid.NewGuid(),
                LocationId = locationId,
                ProductCode = NullIfBlank(req.ProductCode),
                Barcode = NullIfBlank(req.Barcode),
                Description = req.Description?.Trim() ?? "",
                Quantity = req.Quantity,
                Unit = NullIfBlank(req.Unit)
            }, tx);

        tx.Commit();
        return view;
    }

    /// <summary>Localiza mercancía por referencia (code + barcode + description, case-insensitive).</summary>
    public async Task<List<PlacementView>> SearchAsync(string query, CancellationToken ct = default)
    {
        var q = query?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(q)) return new();

        using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<PlacementView>(
            @"select sp.id, l.code as location_code, l.zone,
                     sp.product_code, sp.barcode, sp.description, sp.quantity, sp.unit, sp.updated_at
              from stock_placements sp
              join locations l on l.id = sp.location_id
              where sp.quantity > 0
                and ( sp.product_code ilike @like
                   or sp.barcode      ilike @like
                   or sp.description  ilike @like )
              order by sp.description, l.code",
            new { like = $"%{q}%" });
        return rows.ToList();
    }

    /// <summary>Listado de huecos con nº de referencias y cantidad total.</summary>
    public async Task<List<LocationSummary>> ListLocationsAsync(CancellationToken ct = default)
    {
        using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<LocationSummary>(
            @"select l.id, l.code, l.zone, l.description, l.active,
                     count(sp.id) filter (where sp.quantity > 0)::int as item_count,
                     coalesce(sum(sp.quantity) filter (where sp.quantity > 0), 0) as total_quantity
              from locations l
              left join stock_placements sp on sp.location_id = l.id
              group by l.id
              order by l.code");
        return rows.ToList();
    }

    /// <summary>Contenido de un hueco por su código.</summary>
    public async Task<List<PlacementView>> GetBinAsync(string code, CancellationToken ct = default)
    {
        using var conn = await _factory.OpenAsync(ct);
        var rows = await conn.QueryAsync<PlacementView>(
            @"select sp.id, l.code as location_code, l.zone,
                     sp.product_code, sp.barcode, sp.description, sp.quantity, sp.unit, sp.updated_at
              from stock_placements sp
              join locations l on l.id = sp.location_id
              where lower(l.code) = lower(@code)
              order by sp.description",
            new { code });
        return rows.ToList();
    }

    /// <summary>Ajusta la cantidad de una ubicación concreta. Cantidad &lt;= 0 la elimina.</summary>
    public async Task<bool> AdjustAsync(Guid placementId, decimal quantity, CancellationToken ct = default)
    {
        using var conn = await _factory.OpenAsync(ct);
        if (quantity <= 0)
            return await conn.ExecuteAsync(
                "delete from stock_placements where id = @placementId", new { placementId }) > 0;

        return await conn.ExecuteAsync(
            "update stock_placements set quantity = @quantity, updated_at = now() where id = @placementId",
            new { placementId, quantity }) > 0;
    }

    /// <summary>Elimina una ubicación concreta (saca la mercancía del hueco).</summary>
    public async Task<bool> DeleteAsync(Guid placementId, CancellationToken ct = default)
    {
        using var conn = await _factory.OpenAsync(ct);
        return await conn.ExecuteAsync(
            "delete from stock_placements where id = @placementId", new { placementId }) > 0;
    }

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
