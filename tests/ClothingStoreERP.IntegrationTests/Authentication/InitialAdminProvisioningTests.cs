using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public sealed class InitialAdminProvisioningTests
{
    [SqlServerFact]
    public async Task FirstProvisioningCreatesAdminAndRerunPreservesPasswordAndAccountState()
    {
        await using var provider = CreateProvider();
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var username = $"auth002-bootstrap-{Guid.NewGuid():N}";
        var password = $"weak-test-{Guid.NewGuid():N}";
        try
        {
            using var firstScope = provider.CreateScope();
            var firstProvisioner = firstScope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
            var userManager = firstScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = firstScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var dbContext = firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            Assert.DoesNotContain("20261128205347_IdentityFoundationInitial", await dbContext.Database.GetPendingMigrationsAsync());
            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));
            Assert.Null(await userManager.FindByNameAsync(username));

            var adminRoleExisted = await roleManager.RoleExistsAsync("Admin");
            cleanup.TrackCreatedUsername(username);
            if (!adminRoleExisted)
            {
                cleanup.TrackCreatedRoleName("Admin");
            }

            var firstResult = await firstProvisioner.ProvisionAsync(username, password);
            Assert.Equal(InitialAdminProvisioningOutcome.Created, firstResult.Outcome);

            var createdUser = await userManager.FindByNameAsync(username);
            Assert.NotNull(createdUser);
            Assert.True(createdUser.IsActive);
            Assert.False(string.IsNullOrWhiteSpace(createdUser.PasswordHash));
            Assert.Equal(PasswordVerificationResult.Success, firstScope.ServiceProvider
                .GetRequiredService<IPasswordHasher<ApplicationUser>>()
                .VerifyHashedPassword(createdUser, createdUser.PasswordHash!, password));
            var originalRoles = await userManager.GetRolesAsync(createdUser);
            Assert.Contains("Admin", originalRoles);
            var originalHash = createdUser.PasswordHash;

            using var rerunScope = provider.CreateScope();
            var rerunResult = await rerunScope.ServiceProvider
                .GetRequiredService<InitialAdminProvisioner>()
                .ProvisionAsync(username, $"different-test-password-{Guid.NewGuid():N}");
            Assert.Equal(InitialAdminProvisioningOutcome.NoOp, rerunResult.Outcome);

            var rerunUser = await rerunScope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>()
                .FindByNameAsync(username);
            Assert.NotNull(rerunUser);
            Assert.Equal(originalHash, rerunUser.PasswordHash);
            Assert.Equal(createdUser.IsActive, rerunUser.IsActive);
            Assert.Equal(originalRoles.OrderBy(role => role), (await rerunScope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>()
                .GetRolesAsync(rerunUser)).OrderBy(role => role));

            var ordinaryUser = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = $"auth002-ordinary-{Guid.NewGuid():N}"
            };
            cleanup.TrackUserId(ordinaryUser.Id);
            Assert.False((await userManager.CreateAsync(ordinaryUser, password)).Succeeded);

            var validOrdinaryUser = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = $"auth002-valid-{Guid.NewGuid():N}"
            };
            cleanup.TrackUserId(validOrdinaryUser.Id);
            Assert.True((await userManager.CreateAsync(validOrdinaryUser, "Aa1!Normal-Test-Password")).Succeeded);
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    [SqlServerFact]
    public async Task UsernameCollisionNeverPromotesOrChangesExistingAccount()
    {
        await using var provider = CreateProvider();
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var username = $"auth002-collision-{Guid.NewGuid():N}";
        var bootstrapPassword = $"weak-test-{Guid.NewGuid():N}";
        var existingPassword = "Aa1!Existing-Test-Password";
        try
        {
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();

            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));
            Assert.Null(await userManager.FindByNameAsync(username));

            var existingUser = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = username,
                IsActive = true
            };
            cleanup.TrackUserId(existingUser.Id);
            Assert.True((await userManager.CreateAsync(existingUser, existingPassword)).Succeeded);

            var originalHash = existingUser.PasswordHash;
            var originalStatus = existingUser.IsActive;
            var originalRoles = await userManager.GetRolesAsync(existingUser);

            var result = await provisioner.ProvisionAsync(username, bootstrapPassword);
            Assert.Equal(InitialAdminProvisioningOutcome.Conflict, result.Outcome);

            var unchangedUser = await userManager.FindByIdAsync(existingUser.Id);
            Assert.NotNull(unchangedUser);
            Assert.Equal(originalHash, unchangedUser.PasswordHash);
            Assert.Equal(originalStatus, unchangedUser.IsActive);
            Assert.Equal(originalRoles.OrderBy(role => role), (await userManager.GetRolesAsync(unchangedUser)).OrderBy(role => role));
            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    [SqlServerFact]
    public async Task ExistingAdminUnderAnotherUsernamePreventsSecondAdminAndRemainsUnchanged()
    {
        await using var provider = CreateProvider();
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var existingUsername = $"auth002-existing-admin-{Guid.NewGuid():N}";
        var configuredUsername = $"auth002-second-admin-{Guid.NewGuid():N}";
        try
        {
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));
            Assert.Null(await userManager.FindByNameAsync(existingUsername));
            Assert.Null(await userManager.FindByNameAsync(configuredUsername));

            var existingRole = await roleManager.FindByNameAsync("Admin");
            if (existingRole is null)
            {
                cleanup.TrackCreatedRoleName("Admin");
                Assert.True((await roleManager.CreateAsync(new IdentityRole("Admin"))).Succeeded);
                existingRole = await roleManager.FindByNameAsync("Admin");
            }

            Assert.NotNull(existingRole);
            var existingAdmin = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = existingUsername,
                IsActive = false
            };
            cleanup.TrackUserId(existingAdmin.Id);
            Assert.True((await userManager.CreateAsync(existingAdmin, "Aa1!Existing-Admin-Password")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(existingAdmin, "Admin")).Succeeded);

            var before = await userManager.FindByIdAsync(existingAdmin.Id);
            Assert.NotNull(before);
            var originalHash = before.PasswordHash;
            var originalRoles = await userManager.GetRolesAsync(before);
            var result = await provisioner.ProvisionAsync(configuredUsername, $"weak-test-{Guid.NewGuid():N}");

            Assert.Equal(InitialAdminProvisioningOutcome.NoOp, result.Outcome);
            Assert.Null(await userManager.FindByNameAsync(configuredUsername));
            var after = await userManager.FindByIdAsync(existingAdmin.Id);
            Assert.NotNull(after);
            Assert.Equal(existingUsername, after.UserName);
            Assert.Equal(originalHash, after.PasswordHash);
            Assert.Equal(before.IsActive, after.IsActive);
            Assert.Equal(originalRoles.OrderBy(role => role), (await userManager.GetRolesAsync(after)).OrderBy(role => role));
            Assert.Single(await userManager.GetUsersInRoleAsync("Admin"));
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    [SqlServerFact]
    public async Task ExistingAdminRoleIsReusedWithoutDuplicateAndLockIsReleasedAfterSuccess()
    {
        await using var provider = CreateProvider();
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var username = $"auth002-role-reuse-{Guid.NewGuid():N}";
        var retryUsername = $"auth002-after-success-{Guid.NewGuid():N}";
        var password = $"weak-test-{Guid.NewGuid():N}";
        try
        {
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));

            var role = await roleManager.FindByNameAsync("Admin");
            if (role is null)
            {
                cleanup.TrackCreatedRoleName("Admin");
                Assert.True((await roleManager.CreateAsync(new IdentityRole("Admin"))).Succeeded);
                role = await roleManager.FindByNameAsync("Admin");
            }

            Assert.NotNull(role);
            var roleId = role.Id;
            cleanup.TrackCreatedUsername(username);
            var created = await provisioner.ProvisionAsync(username, password);
            Assert.Equal(InitialAdminProvisioningOutcome.Created, created.Outcome);

            var roles = await roleManager.Roles.Where(candidate => candidate.Name == "Admin").ToListAsync();
            Assert.Single(roles);
            Assert.Equal(roleId, roles[0].Id);
            Assert.Equal(roleId, (await roleManager.FindByNameAsync("Admin"))!.Id);

            cleanup.TrackCreatedUsername(retryUsername);
            var subsequentAttempt = await provisioner.ProvisionAsync(retryUsername, $"another-weak-{Guid.NewGuid():N}");
            Assert.Equal(InitialAdminProvisioningOutcome.NoOp, subsequentAttempt.Outcome);
            Assert.Null(await userManager.FindByNameAsync(retryUsername));
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    [SqlServerTheory]
    [InlineData(ProvisioningFailureStage.UserCreation)]
    [InlineData(ProvisioningFailureStage.RoleAssignment)]
    public async Task IdentityFailureRollsBackPartialStateReleasesLockAndAllowsRetry(ProvisioningFailureStage failureStage)
    {
        await using var provider = CreateProvider(failureStage);
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var username = $"auth002-failure-retry-{Guid.NewGuid():N}";
        var password = $"weak-test-{Guid.NewGuid():N}";
        try
        {
            bool roleExisted;
            using (var failureScope = provider.CreateScope())
            {
                var failureUserManager = failureScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var failureRoleManager = failureScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var failureProvisioner = failureScope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
                Assert.Empty(await failureUserManager.GetUsersInRoleAsync("Admin"));
                Assert.Null(await failureUserManager.FindByNameAsync(username));

                roleExisted = await failureRoleManager.RoleExistsAsync("Admin");
                cleanup.TrackCreatedUsername(username);
                if (!roleExisted)
                {
                    cleanup.TrackCreatedRoleName("Admin");
                }

                var failed = await failureProvisioner.ProvisionAsync(username, password);
                Assert.Equal(InitialAdminProvisioningOutcome.Failure, failed.Outcome);
                Assert.Null(await failureUserManager.FindByNameAsync(username));
                Assert.Empty(await failureUserManager.GetUsersInRoleAsync("Admin"));
                Assert.Equal(roleExisted, await failureRoleManager.RoleExistsAsync("Admin"));
            }

            using (var retryScope = provider.CreateScope())
            {
                var retryUserManager = retryScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var retryProvisioner = retryScope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
                var retry = await retryProvisioner.ProvisionAsync(username, password);
                Assert.Equal(InitialAdminProvisioningOutcome.Created, retry.Outcome);
                var createdUser = await retryUserManager.FindByNameAsync(username);
                Assert.NotNull(createdUser);
                Assert.True(createdUser.IsActive);
                Assert.Contains("Admin", await retryUserManager.GetRolesAsync(createdUser));
                Assert.Single(await retryUserManager.GetUsersInRoleAsync("Admin"));
            }
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    [SqlServerFact]
    public async Task ConcurrentProvisioningAttemptsCreateExactlyOneAdmin()
    {
        await using var provider = CreateProvider();
        var cleanup = new ProvisioningTestDataCleanup(provider);
        var username = $"auth002-concurrent-{Guid.NewGuid():N}";
        var password = $"weak-test-{Guid.NewGuid():N}";
        try
        {
            using var setupScope = provider.CreateScope();
            var userManager = setupScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = setupScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            Assert.Empty(await userManager.GetUsersInRoleAsync("Admin"));
            Assert.Null(await userManager.FindByNameAsync(username));

            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                var role = new IdentityRole("Admin") { Id = Guid.NewGuid().ToString() };
                cleanup.TrackCreatedRoleId(role.Id);
                Assert.True((await roleManager.CreateAsync(role)).Succeeded);
            }

            cleanup.TrackCreatedUsername(username);
            using var ready = new CountdownEvent(2);
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var attempts = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
            {
                await using var scope = provider.CreateAsyncScope();
                var provisioner = scope.ServiceProvider.GetRequiredService<InitialAdminProvisioner>();
                ready.Signal();
                await start.Task;
                return await provisioner.ProvisionAsync(username, password);
            })).ToArray();

            var bothReady = await Task.Run(() => ready.Wait(TimeSpan.FromSeconds(15)));
            start.SetResult();
            Assert.True(bothReady, "Both provisioning attempts must reach the concurrency barrier.");

            var results = await Task.WhenAll(attempts);
            Assert.Equal(1, results.Count(result => result.Outcome == InitialAdminProvisioningOutcome.Created));
            Assert.Equal(1, results.Count(result => result.Outcome == InitialAdminProvisioningOutcome.NoOp));

            var admins = await userManager.GetUsersInRoleAsync("Admin");
            var testAdmins = admins.Where(admin => admin.UserName == username).ToArray();
            Assert.Single(testAdmins);
            Assert.Single(admins);
            Assert.True(testAdmins[0].IsActive);
            Assert.Equal(PasswordVerificationResult.Success, setupScope.ServiceProvider
                .GetRequiredService<IPasswordHasher<ApplicationUser>>()
                .VerifyHashedPassword(testAdmins[0], testAdmins[0].PasswordHash!, password));
        }
        finally
        {
            await cleanup.CleanupAsync();
        }
    }

    private ServiceProvider CreateProvider(ProvisioningFailureStage failureStage = ProvisioningFailureStage.None)
    {
        var connectionString = IdentityWebApplicationFactory.ResolveTestConnectionString();
        if (!IdentityWebApplicationFactory.IsApprovedIsolatedTestConnection(connectionString))
        {
            throw new InvalidOperationException("The configured SQL Server target is not the approved isolated Identity test database.");
        }

        var services = new ServiceCollection();
        services.AddInfrastructure(connectionString);
        services.AddSingleton(new ProvisioningFailureOnce(failureStage));
        services.AddScoped<UserManager<ApplicationUser>>(serviceProvider => new ProvisioningFailureUserManager(
            serviceProvider.GetRequiredService<IUserStore<ApplicationUser>>(),
            serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>(),
            serviceProvider.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
            serviceProvider.GetRequiredService<IEnumerable<IUserValidator<ApplicationUser>>>(),
            serviceProvider.GetRequiredService<IEnumerable<IPasswordValidator<ApplicationUser>>>(),
            serviceProvider.GetRequiredService<ILookupNormalizer>(),
            serviceProvider.GetRequiredService<IdentityErrorDescriber>(),
            serviceProvider,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<UserManager<ApplicationUser>>>(),
            serviceProvider.GetRequiredService<ProvisioningFailureOnce>()));
        return services.BuildServiceProvider();
    }

    }

    internal sealed class ProvisioningTestDataCleanup(ServiceProvider provider)
    {
        private readonly HashSet<string> _userIds = [];
        private readonly HashSet<string> _createdUsernames = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _createdRoleIds = [];
        private readonly HashSet<string> _createdRoleNames = new(StringComparer.OrdinalIgnoreCase);

        public void TrackUserId(string userId) => _userIds.Add(userId);

        public void TrackCreatedUsername(string username) => _createdUsernames.Add(username);

        public void TrackCreatedRoleId(string roleId) => _createdRoleIds.Add(roleId);

        public void TrackCreatedRoleName(string roleName) => _createdRoleNames.Add(roleName);

        public async Task CleanupAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            foreach (var username in _createdUsernames)
            {
                var user = await userManager.FindByNameAsync(username);
                if (user is not null)
                {
                    _userIds.Add(user.Id);
                }
            }

            foreach (var userId in _userIds)
            {
                var user = await userManager.FindByIdAsync(userId);
                if (user is null)
                {
                    continue;
                }

                var deleteResult = await userManager.DeleteAsync(user);
                if (!deleteResult.Succeeded)
                {
                    throw new InvalidOperationException("Could not clean up an Identity user created by this integration test.");
                }
            }

            foreach (var roleName in _createdRoleNames)
            {
                var role = await roleManager.FindByNameAsync(roleName);
                if (role is not null)
                {
                    _createdRoleIds.Add(role.Id);
                }
            }

            foreach (var roleId in _createdRoleIds)
            {
                var role = await roleManager.FindByIdAsync(roleId);
                if (role is null)
                {
                    continue;
                }

                var deleteResult = await roleManager.DeleteAsync(role);
                if (!deleteResult.Succeeded)
                {
                    throw new InvalidOperationException("Could not clean up an Identity role created by this integration test.");
                }
            }
        }
    }
