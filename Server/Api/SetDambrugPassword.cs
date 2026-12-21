using Service;

public static class SetDambrugPassword
{
    public static async Task<int> RunAsync(IServiceProvider services, string email)
    {
        var login = services.GetService<ILoginService>();
        if (login is null)
        {
            Console.Error.WriteLine("No Dambrug database connection is configured.");
            return 1;
        }

        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Use an interactive terminal so the password is not redirected.");
            return 1;
        }

        var account = await login.FindAsync(email);
        if (account is null)
        {
            Console.Error.WriteLine("No unique Dambrug account matches that email.");
            return 1;
        }

        Console.Write("New password (12–256 characters, input hidden): ");
        var password = ReadPassword();
        Console.Write("Repeat password: ");
        var confirmation = ReadPassword();
        if (password != confirmation)
        {
            Console.Error.WriteLine("Passwords did not match. Nothing was changed.");
            return 1;
        }

        try
        {
            if (!await login.SetPasswordAsync(account.Id, password))
            {
                Console.Error.WriteLine("Could not update the account.");
                return 1;
            }
        }
        catch (ValidationException)
        {
            Console.Error.WriteLine("The password has an invalid length. Nothing was changed.");
            return 1;
        }

        Console.WriteLine("Password set for the selected Dambrug account.");
        return 0;
    }

    private static string ReadPassword()
    {
        var password = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    return password.ToString();
                case ConsoleKey.Backspace when password.Length > 0:
                    password.Length--;
                    break;
                default:
                    if (!char.IsControl(key.KeyChar) && password.Length < 257) password.Append(key.KeyChar);
                    break;
            }
        }
    }
}
