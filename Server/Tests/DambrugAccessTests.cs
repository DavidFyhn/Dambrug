using System.Net;
using System.Net.Http.Json;
using DataAccess;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Service;

public sealed class DambrugAccessTests
{
    private const string Password = "an isolated test password";

    [Fact]
    public async Task Browser_session_limits_pond_reads_and_writes_to_the_signed_in_farm()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddDambrugAccess();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton<DambrugPasswords>();
        builder.Services.AddSingleton<IDambrugAccounts, Accounts>();
        builder.Services.AddSingleton<ILoginService, LoginService>();
        builder.Services.AddSingleton<IDammeService, Ponds>();
        await using var app = builder.Build();
        app.MapDambrugAccess();
        await app.StartAsync();

        using var farmOne = NewClient(app.Urls.Single());
        using var farmTwo = NewClient(app.Urls.Single());
        using var signedOut = await farmOne.GetAsync("/api/damme");
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);

        var emptyPond = new UpdateDamRequest("New pond", "active", 0, 0, null, 0, null, null, null);
        using var signedOutCreate = await farmOne.PostAsJsonAsync("/api/damme", emptyPond);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOutCreate.StatusCode);

        using var unverifiedLogin = await farmOne.PostAsJsonAsync("/api/auth/login",
            new { email = "one@example.test", password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, unverifiedLogin.StatusCode);

        using var wrongPassword = await SendWithToken(farmOne, HttpMethod.Post, "/api/auth/login",
            new { email = "one@example.test", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        using var loginOne = await SendWithToken(farmOne, HttpMethod.Post, "/api/auth/login",
            new { email = " ONE@example.test ", password = Password });
        Assert.Equal(HttpStatusCode.OK, loginOne.StatusCode);
        Assert.Contains(loginOne.Headers.GetValues("Set-Cookie"),
            value => value.Contains("Dambrug.Session=") && value.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        using var session = await farmOne.GetAsync("/api/auth/session");
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);

        using var loginTwo = await SendWithToken(farmTwo, HttpMethod.Post, "/api/auth/login",
            new { email = "two@example.test", password = Password });
        Assert.Equal(HttpStatusCode.OK, loginTwo.StatusCode);
        Assert.Equal(101, Assert.Single((await farmOne.GetFromJsonAsync<DamDto[]>("/api/damme"))!).Id);
        Assert.Equal(202, Assert.Single((await farmTwo.GetFromJsonAsync<DamDto[]>("/api/damme"))!).Id);

        using var unverifiedCreate = await farmOne.PostAsJsonAsync("/api/damme", emptyPond);
        Assert.Equal(HttpStatusCode.BadRequest, unverifiedCreate.StatusCode);
        using var created = await SendWithToken(farmOne, HttpMethod.Post, "/api/damme", emptyPond);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdPond = Assert.IsType<DamDto>(await created.Content.ReadFromJsonAsync<DamDto>());
        Assert.Contains((await farmOne.GetFromJsonAsync<DamDto[]>("/api/damme"))!, pond => pond.Id == createdPond.Id);
        Assert.DoesNotContain((await farmTwo.GetFromJsonAsync<DamDto[]>("/api/damme"))!, pond => pond.Id == createdPond.Id);

        var update = new UpdateDamRequest("Updated pond", "active", 0, 0, null, 0, null, null, null);
        using var unverifiedUpdate = await farmOne.PutAsJsonAsync("/api/damme/101", update);
        Assert.Equal(HttpStatusCode.BadRequest, unverifiedUpdate.StatusCode);
        using var nonOwnedPond = await SendWithToken(farmOne, HttpMethod.Put, "/api/damme/202", update);
        Assert.Equal(HttpStatusCode.NotFound, nonOwnedPond.StatusCode);
        using var ownPond = await SendWithToken(farmOne, HttpMethod.Put, "/api/damme/101", update);
        Assert.Equal(HttpStatusCode.OK, ownPond.StatusCode);

        using var logout = await SendWithToken(farmOne, HttpMethod.Post, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var afterLogout = await farmOne.GetAsync("/api/damme");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
        Assert.Equal(202, Assert.Single((await farmTwo.GetFromJsonAsync<DamDto[]>("/api/damme"))!).Id);
    }

    [Fact]
    public void Passwords_are_hashed_and_placeholders_do_not_authenticate()
    {
        var passwords = new DambrugPasswords();
        var account = new DambrugAccount(1, "Farm One", "one@example.test", passwords.Hash(Password));
        Assert.NotEqual(Password, account.PasswordHash);
        Assert.True(passwords.Verify(account, Password));
        Assert.False(passwords.Verify(account, "wrong"));
        Assert.False(passwords.Verify(account with { PasswordHash = "placeholder" }, "placeholder"));
        Assert.False(passwords.Verify(null, Password));
    }

    private static HttpClient NewClient(string url) => new(new HttpClientHandler
    {
        CookieContainer = new CookieContainer(),
        AllowAutoRedirect = false,
        UseProxy = false
    }) { BaseAddress = new Uri(url) };

    private static async Task<HttpResponseMessage> SendWithToken(HttpClient client, HttpMethod method,
        string path, object? body = null)
    {
        var csrf = await client.GetFromJsonAsync<Token>("/api/auth/csrf");
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-CSRF-Token", csrf!.Value);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    public sealed record Token([property: System.Text.Json.Serialization.JsonPropertyName("token")] string Value);

    private sealed class Accounts(DambrugPasswords passwords) : IDambrugAccounts
    {
        private readonly string hash = passwords.Hash(Password);

        public Task<DambrugAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult<DambrugAccount?>(email.ToLowerInvariant() switch
            {
                "one@example.test" => new(1, "Farm One", email, hash),
                "two@example.test" => new(2, "Farm Two", email, hash),
                _ => null
            });

        public Task<bool> SetPasswordHashAsync(int id, string hash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Ponds : IDammeService
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, DamDto> created = new();

        public Task<List<DamDto>> GetForDambrugAsync(int dambrugId, CancellationToken cancellationToken = default) =>
            Task.FromResult<List<DamDto>>(created.TryGetValue(dambrugId, out var pond)
                ? [Pond(dambrugId * 101, "Pond"), pond]
                : [Pond(dambrugId * 101, "Pond")]);

        public Task<DamDto> CreateAsync(int dambrugId, UpdateDamRequest request, CancellationToken cancellationToken = default)
        {
            var pond = Pond(dambrugId * 101 + 1, request.Tank);
            created[dambrugId] = pond;
            return Task.FromResult(pond);
        }

        public Task<DamDto?> UpdateAsync(int dambrugId, int damId, UpdateDamRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(damId == dambrugId * 101 ? Pond(damId, request.Tank) : null);

        public Task<DamDto?> TilfoejFiskAsync(int dambrugId, int damId, TilfoejFiskRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(damId == dambrugId * 101 ? Pond(damId, "Pond") : null);

        public Task<List<HaendelseDto>?> GetHistorikAsync(int dambrugId, int damId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<List<HaendelseDto>?>(damId == dambrugId * 101 ? [] : null);

        public Task<DamDto?> FjernFiskAsync(int dambrugId, int damId, FjernFiskRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(damId == dambrugId * 101 ? Pond(damId, "Pond") : null);

        public Task<FlytResultat?> FlytFiskAsync(int dambrugId, int fraDamId, FlytFiskRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(fraDamId == dambrugId * 101 ? new FlytResultat(Pond(fraDamId, "Pond"), Pond(fraDamId + 1, "Other")) : null);

        public Task<List<DamDto>> SaetFoderOgTempAsync(int dambrugId, FoderOgTempRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<DamDto> { Pond(dambrugId * 101, "Pond") });

        public Task<bool> SletAsync(int dambrugId, int damId, CancellationToken cancellationToken = default) =>
            Task.FromResult(damId == dambrugId * 101);

        public Task<ProevevejningResultat?> ProevevejningAsync(int dambrugId, int damId, ProevevejningRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(damId == dambrugId * 101
                ? new ProevevejningResultat(Pond(damId, "Pond"), 50m, 50m, 0m, 1m, 1m, null, null, null, null, null, "OK")
                : null);

        private static DamDto Pond(int id, string? name) =>
            new(id, name, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
    }
}
