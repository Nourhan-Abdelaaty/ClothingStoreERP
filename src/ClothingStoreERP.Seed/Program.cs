using System.Data.Common;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Seed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var configuration = new ConfigurationBuilder()
    .AddEnvironmentVariables()
    .Build();

var validation = SeedConfiguration.TryLoad(configuration);
if (!validation.IsValid)
{
    var result = SeedExecutionResult.ForConfigurationError(validation.ErrorCode!);
    return result.WriteTo(Console.Error);
}

var seedConfiguration = validation.Configuration!;
var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddEnvironmentVariables();
builder.Services.AddInfrastructure(seedConfiguration.ConnectionString);

using var host = builder.Build();
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

try
{
    await host.StartAsync(cancellation.Token);
    using var scope = host.Services.CreateScope();
    var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
    var result = await provisioner.ProvisionAsync(
        seedConfiguration.Username,
        seedConfiguration.Password,
        cancellation.Token);

    var executionResult = SeedExecutionResult.FromProvisioningOutcome(result.Outcome);
    return executionResult.WriteTo(Console.Out);
}
catch (OperationCanceledException exception)
{
    var result = SeedExecutionResult.FromException(exception);
    return result.WriteTo(Console.Error);
}
catch (DbException exception)
{
    var result = SeedExecutionResult.FromException(exception);
    return result.WriteTo(Console.Error);
}
catch (InvalidOperationException exception)
{
    var result = SeedExecutionResult.FromException(exception);
    return result.WriteTo(Console.Error);
}
finally
{
    await host.StopAsync(CancellationToken.None);
}


