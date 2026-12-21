using DataAccess;
using Microsoft.AspNetCore.Identity;

namespace Service;

/// <summary>The farm account that is logged in. Never holds the password hash.</summary>
public sealed record LoginDto(int Id, string Name);

public interface ILoginService
{
    /// <summary>Returns the account if the email and password match, otherwise null.</summary>
    Task<LoginDto?> LoginAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Returns the account with this email, or null if there is not exactly one.</summary>
    Task<LoginDto?> FindAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a new password. Returns false if the account does not exist.
    /// Throws <see cref="ValidationException"/> if the password has an invalid length.
    /// </summary>
    Task<bool> SetPasswordAsync(int id, string password, CancellationToken cancellationToken = default);
}

public sealed class LoginService(IDambrugAccounts accounts, DambrugPasswords passwords) : ILoginService
{
    public async Task<LoginDto?> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var account = await accounts.FindByEmailAsync(email.Trim(), cancellationToken);
        // Verify also runs for an unknown email, so the response time does not reveal which emails exist.
        return passwords.Verify(account, password) && account is not null ? new(account.Id, account.Name) : null;
    }

    public async Task<LoginDto?> FindAsync(string email, CancellationToken cancellationToken = default) =>
        await accounts.FindByEmailAsync(email.Trim(), cancellationToken) is { } account
            ? new(account.Id, account.Name)
            : null;

    public Task<bool> SetPasswordAsync(int id, string password, CancellationToken cancellationToken = default)
    {
        if (password.Length is < 12 or > 256)
        {
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["password"] = ["Adgangskoden skal være på 12-256 tegn."]
            });
        }

        return accounts.SetPasswordHashAsync(id, passwords.Hash(password), cancellationToken);
    }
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
