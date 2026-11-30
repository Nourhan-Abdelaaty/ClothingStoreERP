namespace ClothingStoreERP.Application.Authentication;

public enum AuthenticationOutcome
{
    Succeeded,
    Failed
}

public sealed record AuthenticationResult(AuthenticationOutcome Outcome)
{
    public static AuthenticationResult Success { get; } = new(AuthenticationOutcome.Succeeded);
    public static AuthenticationResult Failure { get; } = new(AuthenticationOutcome.Failed);
}

public interface IAuthenticationWorkflow
{
    Task<AuthenticationResult> SignInAsync(string identifier, string password, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);
}
