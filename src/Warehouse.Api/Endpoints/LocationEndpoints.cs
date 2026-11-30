using Warehouse.Api.Data;
using Warehouse.Shared;

namespace Warehouse.Api.Endpoints;

public static class LocationEndpoints
{
    public static void MapLocationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/locations").WithTags("Ubicaciones");

        // Ubicar mercancía (crea el hueco si no existe).
        g.MapPost("/place", async (PlaceStockRequest req, LocationRepository repo, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await repo.PlaceAsync(req, ct));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // Localizar mercancía por referencia (code + barcode + description).
        g.MapGet("/search", async (string q, LocationRepository repo, CancellationToken ct) =>
            Results.Ok(await repo.SearchAsync(q, ct)));

        // Listado de huecos.
        g.MapGet("/", async (LocationRepository repo, CancellationToken ct) =>
            Results.Ok(await repo.ListLocationsAsync(ct)));

        // Contenido de un hueco por código.
        g.MapGet("/{code}/items", async (string code, LocationRepository repo, CancellationToken ct) =>
            Results.Ok(await repo.GetBinAsync(code, ct)));

        // Ajustar la cantidad de una ubicación.
        g.MapPut("/placements/{id:guid}", async (Guid id, AdjustPlacementRequest req, LocationRepository repo, CancellationToken ct) =>
            await repo.AdjustAsync(id, req.Quantity, ct) ? Results.NoContent() : Results.NotFound());

        // Sacar mercancía del hueco.
        g.MapDelete("/placements/{id:guid}", async (Guid id, LocationRepository repo, CancellationToken ct) =>
            await repo.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());
    }
}
