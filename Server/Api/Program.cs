using DataAccess;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Service;

var setPassword = args.Length > 0 && args[0] == "set-password";
if (setPassword && (args.Length != 2 || string.IsNullOrWhiteSpace(args[1])))
{
    Console.Error.WriteLine("Usage: dotnet run --project Server/Api -- set-password EMAIL");
    return 1;
}

var builder = WebApplication.CreateBuilder(setPassword ? [] : args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Services.AddHealthChecks();
builder.AddDambrugAccess();

var connectionString = builder.Configuration.GetConnectionString("Dambrug");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDataAccess(connectionString);
    builder.Services.AddServices();
}

await using var app = builder.Build();
if (setPassword) return await SetDambrugPassword.RunAsync(app.Services, args[1]);

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});

app.MapDambrugAccess();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/db-check", async ([FromServices] Npgsql.NpgsqlDataSource? database) =>
    {
        if (database is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        await using var command = database.CreateCommand("SELECT 1");
        await command.ExecuteScalarAsync();
        return Results.Ok(new { status = "Database connected" });
    });
}

app.MapHealthChecks("/api/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(new { status = HealthResponse.Status(report.Status) })
});

await app.RunAsync();
return 0;
