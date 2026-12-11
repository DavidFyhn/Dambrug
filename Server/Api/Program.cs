using DataAccess;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Service;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Services.AddHealthChecks();

var connectionString = builder.Configuration.GetConnectionString("Dambrug");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDataAccess(connectionString);
    builder.Services.AddServices();
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/db-check", async (Npgsql.NpgsqlDataSource database) =>
    {
        await using var command = database.CreateCommand("SELECT 1");
        await command.ExecuteScalarAsync();
        return Results.Ok(new { status = "Database connected" });
    });
}

// TODO: when login exists, take the dambrug id from the logged-in user instead of the URL.
app.MapGet("/api/dambrug/{dambrugId:int}/damme",
    async (int dambrugId, [FromServices] IDammeService damme, CancellationToken cancellationToken) =>
    {
        if (dambrugId <= 0)
        {
            return Results.BadRequest(new { error = "Dambrug id must be positive." });
        }

        return Results.Ok(await damme.GetForDambrugAsync(dambrugId, cancellationToken));
    });

// TODO: when login exists, check that the logged-in user owns this dambrug.
app.MapPut("/api/dambrug/{dambrugId:int}/damme/{damId:int}",
    async (int dambrugId, int damId, UpdateDamRequest request, [FromServices] IDammeService damme, CancellationToken cancellationToken) =>
    {
        if (dambrugId <= 0 || damId <= 0)
        {
            return Results.BadRequest(new { error = "Ids must be positive." });
        }

        try
        {
            var updated = await damme.UpdateAsync(dambrugId, damId, request, cancellationToken);
            return updated is null ? Results.NotFound() : Results.Ok(updated);
        }
        catch (ValidationException exception)
        {
            return Results.ValidationProblem(exception.Errors);
        }
    });

app.MapGet("/api/foder",
    async ([FromServices] IFoderService foder, CancellationToken cancellationToken) =>
        Results.Ok(await foder.GetAllAsync(cancellationToken)));

app.MapHealthChecks("/api/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(new { status = HealthResponse.Status(report.Status) })
});

app.Run();
