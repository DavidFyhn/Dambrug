using DataAccess;
using Service;

public sealed class LoginServiceTests
{
    private const string Password = "an isolated test password";
    private readonly DambrugPasswords passwords = new();
    private readonly FakeAccounts accounts;
    private readonly LoginService service;

    public LoginServiceTests()
    {
        accounts = new(new(1, "Farm One", "one@example.test", passwords.Hash(Password)));
        service = new(accounts, passwords);
    }

    [Fact]
    public async Task Login_returns_the_account_when_email_and_password_match() =>
        Assert.Equal(new LoginDto(1, "Farm One"), await service.LoginAsync(" one@example.test ", Password));

    [Theory]
    [InlineData("one@example.test", "wrong")]
    [InlineData("unknown@example.test", Password)]
    public async Task Login_returns_null_for_a_wrong_password_or_unknown_email(string email, string password) =>
        Assert.Null(await service.LoginAsync(email, password));

    [Theory]
    [InlineData(11)]
    [InlineData(257)]
    public async Task A_password_with_an_invalid_length_is_not_saved(int length)
    {
        await Assert.ThrowsAsync<ValidationException>(() => service.SetPasswordAsync(1, new string('a', length)));
        Assert.Null(accounts.SavedHash);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(256)]
    public async Task A_new_password_is_saved_as_a_hash(int length)
    {
        var password = new string('a', length);
        Assert.True(await service.SetPasswordAsync(1, password));
        Assert.NotEqual(password, accounts.SavedHash);
        Assert.True(passwords.Verify(new(1, "Farm One", "one@example.test", accounts.SavedHash!), password));
    }

    private sealed class FakeAccounts(DambrugAccount account) : IDambrugAccounts
    {
        public string? SavedHash { get; private set; }

        public Task<DambrugAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(email == account.Email ? account : null);

        public Task<bool> SetPasswordHashAsync(int id, string hash, CancellationToken cancellationToken)
        {
            SavedHash = hash;
            return Task.FromResult(id == account.Id);
        }
    }
}
