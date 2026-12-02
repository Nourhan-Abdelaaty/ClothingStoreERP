using System.Text;

namespace ClothingStoreERP.Seed;

public sealed record SeedAdminCredentials(string Username, string Password);

public static class SeedOperatorInteraction
{
    public static void DisplayTarget(SeedConfiguration configuration, TextWriter output)
    {
        output.WriteLine($"Target SQL Server: {configuration.SqlServer}");
        output.WriteLine($"Target database: {configuration.Database}");
    }

    public static bool ConfirmTarget(TextReader input, TextWriter output)
        => Confirm(input, output, "Is this the correct database? [y/N]: ");

    public static SeedAdminCredentials? PromptForAdminCredentials(
        TextReader input,
        TextWriter output,
        Func<ConsoleKeyInfo> readKey)
    {
        output.Write("Admin username: ");
        output.Flush();
        var username = input.ReadLine();
        if (string.IsNullOrWhiteSpace(username))
        {
            output.WriteLine("A non-empty username is required.");
            return null;
        }

        var password = ReadPassword(output, "Admin password: ", readKey);
        var confirmation = ReadPassword(output, "Confirm password: ", readKey);
        if (string.IsNullOrEmpty(password) || !string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            output.WriteLine("Password confirmation failed. No changes were made.");
            return null;
        }

        return new SeedAdminCredentials(username, password);
    }

    public static bool ConfirmCreation(TextReader input, TextWriter output)
        => Confirm(input, output, "Create the initial Admin account now? [y/N]: ");

    private static bool Confirm(TextReader input, TextWriter output, string prompt)
    {
        output.Write(prompt);
        output.Flush();
        return string.Equals(input.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
    }

    private static string ReadPassword(TextWriter output, string prompt, Func<ConsoleKeyInfo> readKey)
    {
        output.Write(prompt);
        output.Flush();
        var password = new StringBuilder();

        while (true)
        {
            var key = readKey();
            if (key.Key == ConsoleKey.Enter)
            {
                output.WriteLine();
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }
}
