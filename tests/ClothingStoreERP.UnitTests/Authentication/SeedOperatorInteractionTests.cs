using ClothingStoreERP.Seed;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class SeedOperatorInteractionTests
{
    [Fact]
    public void PasswordPromptsMaskCharactersAndRequireMatchingConfirmation()
    {
        const string password = "Bootstrap-secret-123";
        using var input = new StringReader("first-admin");
        using var output = new StringWriter();
        var keys = PasswordKeys(password + "\r" + password + "\r");

        var credentials = SeedOperatorInteraction.PromptForAdminCredentials(input, output, () => keys.Dequeue());

        Assert.Equal("first-admin", credentials?.Username);
        Assert.Equal(password, credentials?.Password);
        Assert.DoesNotContain(password, output.ToString());
        Assert.DoesNotContain("Bootstrap", output.ToString());
    }

    [Fact]
    public void DisplayTargetShowsOnlyServerAndDatabaseNames()
    {
        var connectionString = "Server=approved-server;Database=approved-database;Application Name=private-app";
        var configuration = new SeedConfiguration(connectionString, "approved-server", "approved-database");
        using var output = new StringWriter();

        SeedOperatorInteraction.DisplayTarget(configuration, output);

        Assert.Contains("approved-server", output.ToString());
        Assert.Contains("approved-database", output.ToString());
        Assert.DoesNotContain("private-app", output.ToString());
        Assert.DoesNotContain(connectionString, output.ToString());
    }

    [Fact]
    public void MismatchedPasswordsAreRejectedWithoutEchoingEitherValue()
    {
        const string password = "first-secret";
        const string confirmation = "second-secret";
        using var input = new StringReader("first-admin");
        using var output = new StringWriter();
        var keys = PasswordKeys(password + "\r" + confirmation + "\r");

        var credentials = SeedOperatorInteraction.PromptForAdminCredentials(input, output, () => keys.Dequeue());

        Assert.Null(credentials);
        Assert.DoesNotContain(password, output.ToString());
        Assert.DoesNotContain(confirmation, output.ToString());
        Assert.Contains("confirmation failed", output.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("y", true)]
    [InlineData("Y", true)]
    [InlineData("n", false)]
    [InlineData("", false)]
    public void TargetConfirmationRequiresExplicitYes(string answer, bool expected)
    {
        using var input = new StringReader(answer);
        using var output = new StringWriter();

        var confirmed = SeedOperatorInteraction.ConfirmTarget(input, output);

        Assert.Equal(expected, confirmed);
    }

    [Fact]
    public void FinalConfirmationCanCancelWithoutExposingCredentials()
    {
        const string password = "private-admin-password";
        using var input = new StringReader("n");
        using var output = new StringWriter();

        var confirmed = SeedOperatorInteraction.ConfirmCreation(input, output);
        var cancelled = SeedExecutionResult.Cancelled();
        var exitCode = cancelled.WriteTo(output);

        Assert.False(confirmed);
        Assert.Equal(5, exitCode);
        Assert.Contains("no changes made", output.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(password, output.ToString());
    }

    private static Queue<ConsoleKeyInfo> PasswordKeys(string value)
    {
        var keys = value.Select(character => character == '\r'
            ? new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)
            : new ConsoleKeyInfo(character, ConsoleKey.NoName, false, false, false));
        return new Queue<ConsoleKeyInfo>(keys);
    }
}
