using System.Data.Common;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Seed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var environmentName = SeedConfiguration.ResolveEnvironmentName(
    Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"));
var configurationDirectory = SeedConfiguration.FindWebConfigurationDirectory(AppContext.BaseDirectory);
if (configurationDirectory is null)
{
    return SeedExecutionResult.ForConfigurationError("MissingWebConfigurationDirectory").WriteTo(Console.Error);
}

var validation = SeedConfiguration.TryLoad(environmentName, configurationDirectory);
if (!validation.IsValid)
{
    return SeedExecutionResult.ForConfigurationError(validation.ErrorCode!).WriteTo(Console.Error);
}

var seedConfiguration = validation.Configuration!;
SeedOperatorInteraction.DisplayTarget(seedConfiguration, Console.Out);
if (Console.IsInputRedirected)
{
    return new SeedExecutionResult(2, "Seed requires an interactive console for confirmations and password entry.")
        .WriteTo(Console.Error);
}

if (!SeedOperatorInteraction.ConfirmTarget(Console.In, Console.Out))
{
    return SeedExecutionResult.Cancelled().WriteTo(Console.Out);
}

var credentials = SeedOperatorInteraction.PromptForAdminCredentials(
    Console.In,
    Console.Out,
    () => Console.ReadKey(intercept: true));
if (credentials is null || !SeedOperatorInteraction.ConfirmCreation(Console.In, Console.Out))
{
    return SeedExecutionResult.Cancelled().WriteTo(Console.Out);
}

try
{
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddInfrastructure(seedConfiguration.ConnectionString);
    await using var serviceProvider = services.BuildServiceProvider();
    await using var scope = serviceProvider.CreateAsyncScope();
    var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };

    var result = await provisioner.ProvisionAsync(
        credentials.Username,
        credentials.Password,
        cancellation.Token);

    return SeedExecutionResult.FromProvisioningOutcome(result.Outcome).WriteTo(Console.Out);
}
catch (OperationCanceledException exception)
{
    return SeedExecutionResult.FromException(exception).WriteTo(Console.Error);
}
catch (DbException exception)
{
    return SeedExecutionResult.FromException(exception).WriteTo(Console.Error);
}
catch (InvalidOperationException exception)
{
    return SeedExecutionResult.FromException(exception).WriteTo(Console.Error);
}


