using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class AccountingIntegrationSetupTests
{
    private const string AccessToken = "InitialSetup-AccessToken-32-Bytes-Minimum";
    private const string AdminUserId = "admin-user-id-123";
    private static readonly DateTimeOffset BaseUtc = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Cutover = new(2026, 6, 1);

    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // --- 1. Domain & Configuration Invariant Tests ---

    [Fact]
    public void AccountingSettingsSetIntegrationFlagsEnforcesAllOffOrAllOnAndCutoverDate()
    {
        var settings = AccountingSettings.CreateDefault(BaseUtc, AdminUserId);

        Assert.Throws<InvalidOperationException>(() =>
            settings.SetIntegrationFlags(true, true, true, BaseUtc, AdminUserId));

        settings.SetCutoverDate(Cutover, BaseUtc, AdminUserId);

        // Reject every mixed combination.
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(true, false, false, BaseUtc, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(false, true, false, BaseUtc, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(false, false, true, BaseUtc, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(true, true, false, BaseUtc, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(true, false, true, BaseUtc, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => settings.SetIntegrationFlags(false, true, true, BaseUtc, AdminUserId));

        // All ON accepted.
        settings.SetIntegrationFlags(true, true, true, BaseUtc, AdminUserId);
        Assert.True(settings.IsPurchasingIntegrationActive);
        Assert.True(settings.IsSalesIntegrationActive);
        Assert.True(settings.IsInventoryIntegrationActive);
        Assert.Equal(AdminUserId, settings.UpdatedByUserId);

        // All OFF accepted.
        settings.SetIntegrationFlags(false, false, false, BaseUtc.AddMinutes(5), AdminUserId);
        Assert.False(settings.IsPurchasingIntegrationActive);
        Assert.False(settings.IsSalesIntegrationActive);
        Assert.False(settings.IsInventoryIntegrationActive);
    }

    [Theory]
    [InlineData(true, false, false, "CannotDisableInventoryWhileOthersActive")]
    [InlineData(false, true, false, "CannotDisableInventoryWhileOthersActive")]
    [InlineData(true, true, false, "CannotDisableInventoryWhileOthersActive")]
    [InlineData(false, false, true, "MixedIntegrationStateNotAllowed")]
    [InlineData(true, false, true, "MixedIntegrationStateNotAllowed")]
    [InlineData(false, true, true, "MixedIntegrationStateNotAllowed")]
    public void ValidateTargetConfigurationRejectsEveryMixedCombination(
        bool p,
        bool s,
        bool i,
        string expectedCode)
    {
        var error = AccountingIntegrationSetupWorkflow.ValidateTargetConfiguration(p, s, i, null, null, null);
        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void ValidateTargetConfigurationAcceptsAllOffAndAllOn(bool p, bool s, bool i)
    {
        Assert.Null(AccountingIntegrationSetupWorkflow.ValidateTargetConfiguration(p, s, i, null, null, null));
    }

    // --- 2. Readiness & Deactivation Rule Tests ---

    [Fact]
    public void EvaluateActivationBlockersDetectsEveryMissingPrerequisite()
    {
        var cleanModule = new AccountingIntegrationModuleStatusDto(
            "Purchasing", false, 0, 0, null, null, 0, [], [], true, []);

        var missingSettings = AccountingIntegrationSetupWorkflow.EvaluateActivationBlockers(
            false, false, false, false, false, false, [], [cleanModule]);
        Assert.Equal(["AccountingSettingsNotFound"], missingSettings);

        var blockers = AccountingIntegrationSetupWorkflow.EvaluateActivationBlockers(
            hasSettingsRow: true,
            hasCutoverDate: false,
            cutoverAnnualPeriodOpen: false,
            cutoverMonthlyPeriodOpen: false,
            currentAnnualPeriodOpen: false,
            currentMonthlyPeriodOpen: true,
            foundationMappingIssues: [new AccountingIntegrationMappingIssueDto("OPENING_BALANCE_EQUITY", "MappingMissing")],
            modules:
            [
                new AccountingIntegrationModuleStatusDto("Purchasing", false, 0, 2, Cutover, Cutover, 2, [], [], false, ["PurchasingDocumentsExist"]),
                new AccountingIntegrationModuleStatusDto("Sales", false, 0, 0, null, null, 0, [], [new AccountingIntegrationMappingIssueDto("COGS", "AccountInactive")], false, ["SalesMappingsInvalid"]),
                new AccountingIntegrationModuleStatusDto("Inventory", false, 0, 1, Cutover, Cutover, 1, [], [], false, ["InventoryDocumentsExist"])
            ]);

        Assert.Contains("CutoverDateRequired", blockers);
        Assert.Contains("CurrentPeriodNotOpen", blockers);
        Assert.Contains("FoundationMappingsInvalid", blockers);
        Assert.Contains("PurchasingDocumentsExist", blockers);
        Assert.Contains("SalesMappingsInvalid", blockers);
        Assert.Contains("InventoryDocumentsExist", blockers);
    }

    [Fact]
    public void EvaluateActivationBlockersReturnsEmptyWhenAllPrerequisitesPass()
    {
        var blockers = AccountingIntegrationSetupWorkflow.EvaluateActivationBlockers(
            hasSettingsRow: true,
            hasCutoverDate: true,
            cutoverAnnualPeriodOpen: true,
            cutoverMonthlyPeriodOpen: true,
            currentAnnualPeriodOpen: true,
            currentMonthlyPeriodOpen: true,
            foundationMappingIssues: [],
            modules:
            [
                new AccountingIntegrationModuleStatusDto("Purchasing", false, 0, 0, null, null, 0, [], [], true, []),
                new AccountingIntegrationModuleStatusDto("Sales", false, 0, 0, null, null, 0, [], [], true, []),
                new AccountingIntegrationModuleStatusDto("Inventory", false, 0, 0, null, null, 0, [], [], true, [])
            ]);

        Assert.Empty(blockers);
    }

    [Fact]
    public void EvaluateDeactivationBlockersBlocksOnPostedJesOrPostCutoverActivity()
    {
        var jeBlock = AccountingIntegrationSetupWorkflow.EvaluateDeactivationBlockers(
            hasSettingsRow: true,
            [
                new AccountingIntegrationModuleStatusDto("Purchasing", true, 1, 0, null, null, 0, [], [], false, [])
            ]);
        Assert.Contains("IntegrationJournalEntriesExist", jeBlock);

        var postCutoverBlock = AccountingIntegrationSetupWorkflow.EvaluateDeactivationBlockers(
            hasSettingsRow: true,
            [
                new AccountingIntegrationModuleStatusDto("Sales", true, 0, 1, Cutover, Cutover, 1, [], [], false, [])
            ]);
        Assert.Contains("PostCutoverActivityExists", postCutoverBlock);

        var allowed = AccountingIntegrationSetupWorkflow.EvaluateDeactivationBlockers(
            hasSettingsRow: true,
            [
                new AccountingIntegrationModuleStatusDto("Purchasing", true, 0, 0, null, null, 0, [], [], true, [])
            ]);
        Assert.Empty(allowed);
    }

    // --- 3. Audit Log Domain & EF Immutability Tests ---

    [Fact]
    public void AuditLogEnforcesTargetInvariantNoOpAndCutoverSnapshot()
    {
        Assert.Throws<InvalidOperationException>(() =>
            AccountingIntegrationAuditLog.Create(false, false, false, true, false, false, Cutover, "Summary", BaseUtc, AdminUserId));

        Assert.Throws<InvalidOperationException>(() =>
            AccountingIntegrationAuditLog.Create(false, false, false, false, false, false, Cutover, "Summary", BaseUtc, AdminUserId));

        Assert.Throws<InvalidOperationException>(() =>
            AccountingIntegrationAuditLog.Create(false, false, false, true, true, true, null, "Summary", BaseUtc, AdminUserId));

        var log = AccountingIntegrationAuditLog.Create(
            false, false, false,
            true, true, true,
            Cutover,
            "Activation | CutoverDate=2026-06-01",
            BaseUtc,
            AdminUserId,
            "Initial go-live");

        Assert.Equal(AccountingIntegrationAuditAction.Activated, log.Action);
        Assert.Equal(Cutover, log.CutoverDateSnapshot);
        Assert.Equal(AdminUserId, log.PerformedByUserId);
        Assert.Equal("Initial go-live", log.Reason);
    }

    [Fact]
    public void DbContextBlocksModifyingOrDeletingAccountingIntegrationAuditLog()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=NeverConnected_UnitTest;Integrated Security=True;TrustServerCertificate=True")
            .Options;

        using var db = new ApplicationDbContext(options);
        var log = AccountingIntegrationAuditLog.Create(
            false, false, false,
            true, true, true,
            Cutover,
            "Activation",
            BaseUtc,
            AdminUserId);

        db.Attach(log);
        db.Entry(log).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => db.GuardAccountingIntegrationAuditLogImmutability());

        db.Entry(log).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => db.GuardAccountingIntegrationAuditLogImmutability());
    }

    // --- 4. Seed Web Authorization, Antiforgery & Mixed-State Tests ---

    [Fact]
    public async Task AnonymousUserWithValidSeedTokenCannotSeeOrPostIntegrationControls()
    {
        using var factory = new SeedIntegrationWebFactory(role: null);
        using var client = factory.CreateHttpsClient();
        var token = await GetAntiforgeryTokenAsync(client);

        using var getResp = await client.GetAsync("/seed");
        var html = await getResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        Assert.DoesNotContain("accounting-integration-heading", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/seed/accounting-integration", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, factory.IntegrationWorkflow.ReadinessCalls);

        using var postResp = await client.PostAsync("/seed/accounting-integration", CreateIntegrationForm(token, true, true, true, confirmed: true));
        Assert.True(
            postResp.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected unauthenticated POST to be blocked, got {postResp.StatusCode}.");
        Assert.Equal(0, factory.IntegrationWorkflow.UpdateCalls);
    }

    [Fact]
    public async Task NonAdminUserWithValidSeedTokenCannotSeeOrPostIntegrationControls()
    {
        using var factory = new SeedIntegrationWebFactory(role: "Cashier");
        using var client = factory.CreateHttpsClient();
        var token = await GetAntiforgeryTokenAsync(client);

        using var getResp = await client.GetAsync("/seed");
        var html = await getResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        Assert.DoesNotContain("accounting-integration-heading", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, factory.IntegrationWorkflow.ReadinessCalls);

        using var postResp = await client.PostAsync("/seed/accounting-integration", CreateIntegrationForm(token, true, true, true, confirmed: true));
        Assert.True(
            postResp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Redirect,
            $"Expected non-Admin POST to be blocked, got {postResp.StatusCode}.");
        Assert.Equal(0, factory.IntegrationWorkflow.UpdateCalls);
    }

    [Fact]
    public async Task AdminUserWithoutSeedSessionIsRejected()
    {
        using var factory = new SeedIntegrationWebFactory(role: "Admin");
        using var client = factory.CreateHttpsClient();

        using var postResp = await client.PostAsync(
            "/seed/accounting-integration",
            CreateIntegrationForm("dummy", true, true, true, confirmed: true));

        Assert.Equal(HttpStatusCode.Unauthorized, postResp.StatusCode);
        Assert.Equal(0, factory.IntegrationWorkflow.UpdateCalls);
    }

    [Fact]
    public async Task AdminUserPostRequiresAntiforgeryToken()
    {
        using var factory = new SeedIntegrationWebFactory(role: "Admin");
        using var client = factory.CreateHttpsClient();
        await StartSetupSessionAsync(client);

        using var postResp = await client.PostAsync(
            "/seed/accounting-integration",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["IntegrationPurchasingActive"] = "true",
                ["IntegrationSalesActive"] = "true",
                ["IntegrationInventoryActive"] = "true",
                ["IntegrationConfirmed"] = "true",
                ["IntegrationRowVersionBase64"] = "AQIDBAUGBwg="
            }));

        Assert.Equal(HttpStatusCode.BadRequest, postResp.StatusCode);
        Assert.Equal(0, factory.IntegrationWorkflow.UpdateCalls);
    }

    [Fact]
    public async Task AdminUserWithValidSeedSessionCanViewAndSubmitUsingExactAuthenticatedUserId()
    {
        using var factory = new SeedIntegrationWebFactory(role: "Admin");
        using var client = factory.CreateHttpsClient();
        var token = await GetAntiforgeryTokenAsync(client);

        using var getResp = await client.GetAsync("/seed");
        var html = await getResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        Assert.Contains("accounting-integration-heading", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/seed/accounting-integration", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, factory.IntegrationWorkflow.ReadinessCalls);

        using var postResp = await client.PostAsync(
            "/seed/accounting-integration",
            CreateIntegrationForm(token, true, true, true, confirmed: true, reason: "Go-live"));

        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);
        Assert.Equal("/seed", postResp.Headers.Location?.ToString());
        Assert.Equal(1, factory.IntegrationWorkflow.UpdateCalls);
        Assert.Equal(AdminUserId, factory.IntegrationWorkflow.LastActorUserId);
        Assert.NotNull(factory.IntegrationWorkflow.LastInput);
        Assert.True(factory.IntegrationWorkflow.LastInput!.PurchasingActive);
        Assert.True(factory.IntegrationWorkflow.LastInput.SalesActive);
        Assert.True(factory.IntegrationWorkflow.LastInput.InventoryActive);
        Assert.True(factory.IntegrationWorkflow.LastInput.Confirmed);
        Assert.Equal("Go-live", factory.IntegrationWorkflow.LastInput.Reason);
    }

    [Fact]
    public async Task AdminUserDirectMixedStateHttpPostIsRejectedAndRendersError()
    {
        using var factory = new SeedIntegrationWebFactory(role: "Admin");
        using var client = factory.CreateHttpsClient();
        var token = await GetAntiforgeryTokenAsync(client);

        using var postResp = await client.PostAsync(
            "/seed/accounting-integration",
            CreateIntegrationForm(token, true, false, false, confirmed: true));
        var html = await postResp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        Assert.Equal(1, factory.IntegrationWorkflow.UpdateCalls);
        Assert.Contains("alert-danger", html, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task StartSetupSessionAsync(HttpClient client)
    {
        using var response = await client.GetAsync($"/seed?token={Uri.EscapeDataString(AccessToken)}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client)
    {
        await StartSetupSessionAsync(client);
        using var response = await client.GetAsync("/seed");
        var html = await response.Content.ReadAsStringAsync();
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "The setup form must contain an antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent CreateIntegrationForm(
        string antiforgeryToken,
        bool p,
        bool s,
        bool i,
        bool confirmed,
        string? reason = null)
    {
        var pairs = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", antiforgeryToken),
            new("IntegrationRowVersionBase64", "AQIDBAUGBwg="),
            new("IntegrationPurchasingActive", p ? "true" : "false"),
            new("IntegrationSalesActive", s ? "true" : "false"),
            new("IntegrationInventoryActive", i ? "true" : "false"),
            new("IntegrationConfirmed", confirmed ? "true" : "false")
        };

        if (reason is not null)
        {
            pairs.Add(new("IntegrationReason", reason));
        }

        return new FormUrlEncodedContent(pairs);
    }

    private sealed class TestAuthOptions : AuthenticationSchemeOptions
    {
        public string? Role { get; set; }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<TestAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<TestAuthOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (string.IsNullOrEmpty(Options.Role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, AdminUserId),
                new Claim(ClaimTypes.Name, "test-user"),
                new Claim(ClaimTypes.Role, Options.Role)
            };
            var identity = new ClaimsIdentity(claims, Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }

    private sealed class SeedIntegrationWebFactory : WebApplicationFactory<ClothingStoreERP.Web.Controllers.AccountController>
    {
        private readonly string? _role;

        public SeedIntegrationWebFactory(string? role)
        {
            _role = role;
        }

        public FakeIntegrationWorkflow IntegrationWorkflow { get; } = new();

        public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=127.0.0.1,1;Database=SetupUnitTests_NoDatabase;Integrated Security=True;TrustServerCertificate=True",
                ["InitialSetup:AccessToken"] = AccessToken
            }));

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDataProtectionProvider>();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.RemoveAll<IInitialAdminSetupWorkflow>();
                services.AddSingleton<IInitialAdminSetupWorkflow>(new FakeAdminSetupWorkflow());
                services.RemoveAll<IDefaultWarehouseSetupWorkflow>();
                services.AddSingleton<IDefaultWarehouseSetupWorkflow>(new FakeWarehouseWorkflow());
                services.RemoveAll<IAccountingSeedProvisioner>();
                services.AddSingleton<IAccountingSeedProvisioner>(new FakeAccountingSeedProvisioner());
                services.RemoveAll<IAccountingIntegrationSetupWorkflow>();
                services.AddSingleton<IAccountingIntegrationSetupWorkflow>(IntegrationWorkflow);

                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "TestScheme";
                    options.DefaultChallengeScheme = "TestScheme";
                    options.DefaultForbidScheme = "TestScheme";
                }).AddScheme<TestAuthOptions, TestAuthHandler>("TestScheme", opts => opts.Role = _role);
            });
        }
    }

    private sealed class FakeAdminSetupWorkflow : IInitialAdminSetupWorkflow
    {
        public Task<InitialAdminSetupAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InitialAdminSetupAvailability.UsersExist);
        public Task<InitialAdminProvisioningResult> ProvisionAsync(string username, string password, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.NoOp));
    }

    private sealed class FakeWarehouseWorkflow : IDefaultWarehouseSetupWorkflow
    {
        public Task<DefaultWarehouseSetupAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(DefaultWarehouseSetupAvailability.Exists);
        public Task<DefaultWarehouseProvisioningResult> ProvisionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.NoOp));
    }

    private sealed class FakeAccountingSeedProvisioner : IAccountingSeedProvisioner
    {
        public Task<AccountingSeedAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingSeedAvailability.AlreadySeeded);
        public Task<AccountingSeedResult> ProvisionAsync(string? performedByUserId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AccountingSeedResult(AccountingSeedOutcome.NoOp));
    }

    private sealed class FakeIntegrationWorkflow : IAccountingIntegrationSetupWorkflow
    {
        public int ReadinessCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public string? LastActorUserId { get; private set; }
        public UpdateAccountingIntegrationFlagsInput? LastInput { get; private set; }

        public Task<AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>> GetReadinessAsync(
            CancellationToken cancellationToken = default)
        {
            ReadinessCalls++;
            var dto = new AccountingIntegrationReadinessDto(
                HasSettingsRow: true,
                CutoverDate: Cutover,
                HasCutoverDate: true,
                CutoverAnnualPeriodOpen: true,
                CutoverMonthlyPeriodOpen: true,
                CurrentUtcDate: Cutover,
                CurrentAnnualPeriodOpen: true,
                CurrentMonthlyPeriodOpen: true,
                IsPurchasingActive: false,
                IsSalesActive: false,
                IsInventoryActive: false,
                RowVersionBase64: "AQIDBAUGBwg=",
                FoundationMappingIssues: [],
                Modules:
                [
                    new AccountingIntegrationModuleStatusDto("Purchasing", false, 0, 0, null, null, 0, [], [], true, []),
                    new AccountingIntegrationModuleStatusDto("Sales", false, 0, 0, null, null, 0, [], [], true, []),
                    new AccountingIntegrationModuleStatusDto("Inventory", false, 0, 0, null, null, 0, [], [], true, [])
                ],
                GlobalActivationBlockingCodes: [],
                GlobalDeactivationBlockingCodes: [],
                CanActivateAll: true,
                CanDeactivateAll: true,
                RecentAuditLogs: []);
            return Task.FromResult(AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>.Success(dto));
        }

        public Task<AccountingIntegrationSetupResult> UpdateFlagsAsync(
            UpdateAccountingIntegrationFlagsInput input,
            string performedByUserId,
            CancellationToken cancellationToken = default)
        {
            UpdateCalls++;
            LastInput = input;
            LastActorUserId = performedByUserId;
            var err = AccountingIntegrationSetupWorkflow.ValidateTargetConfiguration(
                input.PurchasingActive, input.SalesActive, input.InventoryActive, null, null, null);
            return Task.FromResult(err is not null
                ? AccountingIntegrationSetupResult.Validation(err)
                : AccountingIntegrationSetupResult.Success());
        }
    }
}
