using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using DataAccess;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Service;

public static class DambrugAccess
{
    private const string Cookie = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string LoginLimit = "dambrug-login";

    public static void AddDambrugAccess(this WebApplicationBuilder builder)
    {
        var securePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        builder.Services.AddAuthentication(Cookie).AddCookie(options =>
        {
            options.Cookie.Name = "Dambrug.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        builder.Services.AddAuthorizationBuilder().AddPolicy("DambrugAccount", policy =>
            policy.RequireAuthenticatedUser().RequireAssertion(context => FarmId(context.User) is not null));
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-Token";
            options.Cookie.Name = "Dambrug.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
        });
        builder.Services.AddSingleton<DambrugPasswords>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginLimit, context =>
                RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });
    }

    public static void MapDambrugAccess(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        var auth = app.MapGroup("/api/auth");
        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
            Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
        auth.MapPost("/login", LoginAsync)
            .AddEndpointFilter(RequireCsrfAsync)
            .WithMetadata(new RequestSizeLimitAttribute(4096))
            .RequireRateLimiting(LoginLimit);
        auth.MapGet("/session", (HttpContext context) => Results.Ok(new { name = context.User.Identity!.Name }))
            .RequireAuthorization("DambrugAccount");
        auth.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(Cookie);
            return Results.NoContent();
        }).AddEndpointFilter(RequireCsrfAsync).RequireAuthorization("DambrugAccount");

        var ponds = app.MapGroup("/api/damme").RequireAuthorization("DambrugAccount");
        ponds.MapGet("", async (HttpContext context, [FromServices] IDammeService? damme,
            CancellationToken cancellationToken) =>
        {
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            return Results.Ok(await damme.GetForDambrugAsync(FarmId(context.User)!.Value, cancellationToken));
        });
        ponds.MapPost("", async (UpdateDamRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var created = await damme.CreateAsync(FarmId(context.User)!.Value, request, cancellationToken);
                return Results.Created((string?)null, created);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapPost("/foder-temperatur", async (FoderOgTempRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                return Results.Ok(await damme.SaetFoderOgTempAsync(FarmId(context.User)!.Value, request, cancellationToken));
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapDelete("/{damId:int}", async (int damId, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                return await damme.SletAsync(FarmId(context.User)!.Value, damId, cancellationToken)
                    ? Results.NoContent()
                    : Results.NotFound();
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapGet("/{damId:int}/fodringer", async (int damId, HttpContext context,
            [FromServices] IFodringService? fodringer, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var rows = await fodringer.GetForDamAsync(FarmId(context.User)!.Value, damId, cancellationToken);
            return rows is null ? Results.NotFound() : Results.Ok(rows);
        });

        ponds.MapPut("/{damId:int}", async (int damId, UpdateDamRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var updated = await damme.UpdateAsync(FarmId(context.User)!.Value, damId, request, cancellationToken);
                return updated is null ? Results.NotFound() : Results.Ok(updated);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapPost("/{damId:int}/fisk", async (int damId, TilfoejFiskRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var updated = await damme.TilfoejFiskAsync(FarmId(context.User)!.Value, damId, request, cancellationToken);
                return updated is null ? Results.NotFound() : Results.Ok(updated);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapPost("/{damId:int}/fjern", async (int damId, FjernFiskRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var updated = await damme.FjernFiskAsync(FarmId(context.User)!.Value, damId, request, cancellationToken);
                return updated is null ? Results.NotFound() : Results.Ok(updated);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapPost("/{damId:int}/proevevejning", async (int damId, ProevevejningRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var resultat = await damme.ProevevejningAsync(FarmId(context.User)!.Value, damId, request, cancellationToken);
                return resultat is null ? Results.NotFound() : Results.Ok(resultat);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapPost("/{damId:int}/flyt", async (int damId, FlytFiskRequest request, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var moved = await damme.FlytFiskAsync(FarmId(context.User)!.Value, damId, request, cancellationToken);
                return moved is null ? Results.NotFound() : Results.Ok(moved);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        ponds.MapGet("/{damId:int}/haendelser", async (int damId, HttpContext context,
            [FromServices] IDammeService? damme, CancellationToken cancellationToken) =>
        {
            if (damId <= 0) return Results.BadRequest(new { error = "Dam id must be positive." });
            if (damme is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            var historik = await damme.GetHistorikAsync(FarmId(context.User)!.Value, damId, cancellationToken);
            return historik is null ? Results.NotFound() : Results.Ok(historik);
        });

        app.MapGet("/api/fiskearter", async ([FromServices] IFiskeartService? arter, CancellationToken cancellationToken) =>
            arter is null ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
                : Results.Ok(await arter.GetAllAsync(cancellationToken)))
            .RequireAuthorization("DambrugAccount");

        app.MapGet("/api/foder", async ([FromServices] IFoderService? foder, CancellationToken cancellationToken) =>
            foder is null ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
                : Results.Ok(await foder.GetAllAsync(cancellationToken)))
            .RequireAuthorization("DambrugAccount");

        var fodringsark = app.MapGroup("/api/fodringsark").RequireAuthorization("DambrugAccount");
        fodringsark.MapGet("", async (HttpContext context, [FromServices] IFodringsarkService? ark,
            CancellationToken cancellationToken) =>
        {
            if (ark is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var sheet = await ark.GetAsync(FarmId(context.User)!.Value, cancellationToken);
            return sheet is null ? Results.NotFound() : Results.Ok(sheet);
        });
        var fodring = app.MapGroup("/api/fodring").RequireAuthorization("DambrugAccount");
        fodring.MapGet("", async (DateOnly? foersteDag, HttpContext context, [FromServices] IFodringService? fodringer,
            CancellationToken cancellationToken) =>
        {
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            var dag = await fodringer.GetAsync(FarmId(context.User)!.Value, foersteDag, cancellationToken);
            return dag is null ? Results.NotFound() : Results.Ok(dag);
        });
        fodring.MapGet("/sedler", async (DateOnly? dato, HttpContext context, [FromServices] IFodringService? fodringer,
            CancellationToken cancellationToken) =>
        {
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var seddel = await fodringer.GetTidligereAsync(FarmId(context.User)!.Value, dato, cancellationToken);
                return seddel is null ? Results.NotFound() : Results.Ok(seddel);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        });
        fodring.MapPost("/dag", async (RegistrerDagRequest request, HttpContext context,
            [FromServices] IFodringService? fodringer, CancellationToken cancellationToken) =>
        {
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var naeste = await fodringer.RegistrerDagAsync(FarmId(context.User)!.Value, request, cancellationToken);
                return naeste is null ? Results.NotFound() : Results.Ok(naeste);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);
        fodring.MapPost("/til", async (RegistrerTilRequest request, HttpContext context,
            [FromServices] IFodringService? fodringer, CancellationToken cancellationToken) =>
        {
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var resultat = await fodringer.RegistrerTilAsync(FarmId(context.User)!.Value, request, cancellationToken);
                return resultat is null ? Results.NotFound() : Results.Ok(resultat);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        fodring.MapPost("/fortryd", async (HttpContext context, [FromServices] IFodringService? fodringer,
            CancellationToken cancellationToken) =>
        {
            if (fodringer is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                var dag = await fodringer.FortrydAsync(FarmId(context.User)!.Value, cancellationToken);
                return dag is null ? Results.NotFound() : Results.Ok(dag);
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        fodringsark.MapPut("/fodringer", async (FodringerPrDagRequest request, HttpContext context,
            [FromServices] IFodringsarkService? ark, CancellationToken cancellationToken) =>
        {
            if (ark is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                return await ark.SetFodringerPrDagAsync(FarmId(context.User)!.Value, request, cancellationToken)
                    ? Results.NoContent()
                    : Results.NotFound();
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);

        fodringsark.MapPut("/dage", async (FodringsarkDageRequest request, HttpContext context,
            [FromServices] IFodringsarkService? ark, CancellationToken cancellationToken) =>
        {
            if (ark is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                return await ark.SetDageAsync(FarmId(context.User)!.Value, request, cancellationToken)
                    ? Results.NoContent()
                    : Results.NotFound();
            }
            catch (Service.ValidationException exception)
            {
                return Results.ValidationProblem(exception.Errors);
            }
        }).AddEndpointFilter(RequireCsrfAsync);
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, HttpContext context,
        [FromServices] IDambrugAccounts? accounts, DambrugPasswords passwords, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        if (email is not { Length: > 0 and <= 254 } || request.Password is not { Length: > 0 and <= 256 } password)
            return Results.BadRequest();
        if (accounts is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        var account = await accounts.FindByEmailAsync(email, cancellationToken);
        if (!passwords.Verify(account, password) || account is null) return Results.Unauthorized();

        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, account.Name)
        ], Cookie);
        await context.SignInAsync(Cookie, new ClaimsPrincipal(identity));
        return Results.Ok(new { name = account.Name });
    }

    private static int? FarmId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.None,
            CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    private static async ValueTask<object?> RequireCsrfAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
            return Results.BadRequest(new { error = "Missing or invalid request token." });

        return await next(context);
    }

    public sealed record LoginRequest(string? Email, string? Password);
}

public sealed class DambrugPasswords
{
    private readonly PasswordHasher<object> hasher = new();
    private readonly object user = new();
    private readonly string dummyHash;

    public DambrugPasswords() => dummyHash = hasher.HashPassword(user, Guid.NewGuid().ToString());

    public string Hash(string password) => hasher.HashPassword(user, password);

    public bool Verify(DambrugAccount? account, string password)
    {
        if (account is not null)
        {
            try
            {
                // A placeholder or a legacy format requires an explicit password reset.
                if (account.PasswordHash.StartsWith("AQAAAA", StringComparison.Ordinal))
                    return hasher.VerifyHashedPassword(user, account.PasswordHash, password) != PasswordVerificationResult.Failed;
            }
            catch (FormatException) { }
        }

        _ = hasher.VerifyHashedPassword(user, dummyHash, password);
        return false;
    }
}
