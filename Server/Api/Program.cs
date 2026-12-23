using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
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
// On Fly.io the requests come through Fly's proxy. Take the visitor's IP (for the login limit) and HTTPS
// from the headers it adds. Only the last entry is used, which is the one the proxy itself added.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.AddDambrugAccess();

var connectionString = builder.Configuration.GetConnectionString("Dambrug");
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddServices(connectionString);
}

await using var app = builder.Build();
if (setPassword) return await SetDambrugPassword.RunAsync(app.Services, args[1]);

app.UseForwardedHeaders();

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});

// In the Docker image the built client is in wwwroot. index.html is never cached, so a new version
// is picked up at once; the other files have a hash in their names.
var clientFiles = new StaticFileOptions
{
    OnPrepareResponse = file =>
    {
        if (file.File.Name == "index.html") file.Context.Response.Headers.CacheControl = "no-cache";
    }
};
app.UseStaticFiles(clientFiles);

app.MapDambrugAccess();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/db-check", async ([FromServices] IDatabaseStatusService? database, CancellationToken cancellationToken) =>
    {
        if (database is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        await database.CheckAsync(cancellationToken);
        return Results.Ok(new { status = "Database connected" });
    });
}

app.MapHealthChecks("/api/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) =>
        context.Response.WriteAsJsonAsync(new { status = HealthResponse.Status(report.Status) })
});

// Unknown API paths get 404; every other path is a page in the client.
app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html", clientFiles);

await app.RunAsync();
return 0;
