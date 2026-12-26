using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Web.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class InitialSetupWebWorkflowTests
{
    private const string AccessToken = "InitialSetup-AccessToken-32-Bytes-Minimum";
    private const string SubmittedPassword = "Sensitive-Admin-Password-123";
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public async Task EmptyUsersStateShowsTheAccessibleFormAfterQueryTokenExchange()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available);
        using var client = CreateClient(factory);

        using var exchange = await client.GetAsync($"/seed?token={Uri.EscapeDataString(AccessToken)}");
        var sessionCookie = exchange.Headers.GetValues("Set-Cookie").Single();
        Assert.Equal(HttpStatusCode.Redirect, exchange.StatusCode);
        Assert.Equal("/seed", exchange.Headers.Location?.ToString());
        Assert.DoesNotContain(AccessToken, exchange.Headers.Location?.ToString() ?? string.Empty);
        Assert.DoesNotContain(AccessToken, await exchange.Content.ReadAsStringAsync());
        Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=1800", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(AccessToken, sessionCookie);
        Assert.Equal("no-store, no-cache", exchange.Headers.CacheControl?.ToString());
        Assert.Equal("no-referrer", exchange.Headers.GetValues("Referrer-Policy").Single());

        using var response = await client.GetAsync("/seed");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Username\"", html);
        Assert.Contains("name=\"Password\"", html);
        Assert.Contains("name=\"ConfirmPassword\"", html);
        Assert.Contains("إنشاء حساب المسؤول", WebUtility.HtmlDecode(html));
        Assert.Equal(2, Regex.Matches(html, "type=\"password\"", RegexOptions.IgnoreCase).Count);
        Assert.Equal("no-store, no-cache", response.Headers.CacheControl?.ToString());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.DoesNotContain(AccessToken, html);
        Assert.DoesNotContain(AccessToken, string.Join(Environment.NewLine, factory.LogProvider.Messages));
        Assert.Equal(1, factory.Workflow.AvailabilityChecks);
    }

    [Fact]
    public async Task ExistingUsersHideTheFormAndShowTheRequiredMessage()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.UsersExist);
        using var client = CreateClient(factory);
        await StartSetupSessionAsync(client);

        using var response = await client.GetAsync("/seed");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("الإعداد الأولي غير متاح. يوجد مستخدمون بالفعل في النظام.", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("name=\"Username\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);
    }

    [Fact]
    public async Task DatabaseStatusFailureShowsTheDedicatedSafeMessage()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Failure);
        using var client = CreateClient(factory);
        await StartSetupSessionAsync(client);

        using var response = await client.GetAsync("/seed");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("تعذر التحقق من حالة الإعداد الأولي", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("الإعداد الأولي غير متاح. يوجد مستخدمون بالفعل في النظام.", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("name=\"Username\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);
    }

    [Fact]
    public async Task ProvisioningConflictDuringPostHidesTheForm()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available)
        {
            Workflow = { ProvisioningResult = new(InitialAdminProvisioningOutcome.Conflict) }
        };
        using var client = CreateClient(factory);
        var token = await GetAntiforgeryTokenAsync(client);

        using var response = await client.PostAsync("/seed", CreateForm(token, SubmittedPassword));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("الإعداد الأولي غير متاح. يوجد مستخدمون بالفعل في النظام.", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("name=\"Username\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, factory.Workflow.ProvisioningCalls);
        Assert.DoesNotContain(SubmittedPassword, html);
    }

    [Fact]
    public async Task QueryTokenMustBeValidAndMissingTokensHaveNoBasicChallenge()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available);
        using var client = CreateClient(factory);

        using var missing = await client.GetAsync("/seed");
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Empty(missing.Headers.WwwAuthenticate);

        using var invalid = await client.GetAsync("/seed?token=wrong-token");
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Empty(invalid.Headers.WwwAuthenticate);
        Assert.DoesNotContain(AccessToken, await invalid.Content.ReadAsStringAsync());
        Assert.Equal(0, factory.Workflow.AvailabilityChecks);

        using var insecureClient = factory.CreateHttpClient();
        using var insecureResponse = await insecureClient.GetAsync($"/seed?token={Uri.EscapeDataString(AccessToken)}");
        Assert.Equal(HttpStatusCode.BadRequest, insecureResponse.StatusCode);
        Assert.DoesNotContain("Location", insecureResponse.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, factory.Workflow.AvailabilityChecks);
    }

    [Fact]
    public async Task TemporarySetupSessionExpiresAndSubsequentRequestsAreRejected()
    {
        using var factory = new SetupFactory(
            InitialAdminSetupAvailability.Available,
            sessionTimeout: TimeSpan.FromMilliseconds(25));
        using var client = CreateClient(factory);

        await StartSetupSessionAsync(client);
        await Task.Delay(TimeSpan.FromMilliseconds(150));

        using var expired = await client.GetAsync("/seed");

        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Empty(expired.Headers.WwwAuthenticate);
        Assert.Equal(0, factory.Workflow.AvailabilityChecks);
    }

    [Fact]
    public async Task PostRequiresTemporarySetupSessionAndAntiforgeryToken()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available);
        using var client = CreateClient(factory);
        var form = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("Username", "first-admin"),
            new KeyValuePair<string, string>("Password", SubmittedPassword),
            new KeyValuePair<string, string>("ConfirmPassword", SubmittedPassword)
        ]);

        using var noSession = await client.PostAsync("/seed", form);
        Assert.Equal(HttpStatusCode.Unauthorized, noSession.StatusCode);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);

        using var tokenOnPost = await client.PostAsync($"/seed?token={Uri.EscapeDataString(AccessToken)}", form);
        Assert.Equal(HttpStatusCode.Unauthorized, tokenOnPost.StatusCode);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);

        await StartSetupSessionAsync(client);
        using var noAntiforgery = await client.PostAsync("/seed", form);
        Assert.Equal(HttpStatusCode.BadRequest, noAntiforgery.StatusCode);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);
    }

    [Fact]
    public async Task InvalidPasswordConfirmationDoesNotProvisionOrEchoEitherPassword()
    {
        const string confirmation = "Different-Password-456";
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available);
        using var client = CreateClient(factory);
        var token = await GetAntiforgeryTokenAsync(client);

        using var response = await client.PostAsync("/seed", CreateForm(token, confirmation));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("كلمة المرور وتأكيدها غير متطابقين", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain(SubmittedPassword, html);
        Assert.DoesNotContain(confirmation, html);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);
    }

    [Fact]
    public async Task PostWithoutAntiforgeryTokenIsRejectedBeforeProvisioning()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available);
        using var client = CreateClient(factory);
        await StartSetupSessionAsync(client);

        using var response = await client.PostAsync("/seed", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("Username", "first-admin"),
            new KeyValuePair<string, string>("Password", SubmittedPassword),
            new KeyValuePair<string, string>("ConfirmPassword", SubmittedPassword)
        ]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, factory.Workflow.ProvisioningCalls);
    }

    [Fact]
    public async Task ProvisioningSuccessRedirectsToLoginWithSafeMessage()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available)
        {
            Workflow = { ProvisioningResult = new(InitialAdminProvisioningOutcome.Created) }
        };
        using var client = CreateClient(factory);
        var token = await GetAntiforgeryTokenAsync(client);

        using var response = await client.PostAsync("/seed", CreateForm(token, SubmittedPassword));
        var redirect = response.Headers.Location?.ToString();
        using var loginResponse = await client.GetAsync("/Account/Login");
        var loginHtml = await loginResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", redirect);
        Assert.Contains("تم إنشاء حساب المسؤول", WebUtility.HtmlDecode(loginHtml));
        Assert.DoesNotContain(SubmittedPassword, loginHtml);
        Assert.DoesNotContain(SubmittedPassword, string.Join(Environment.NewLine, factory.LogProvider.Messages));
        Assert.Equal(SubmittedPassword, factory.Workflow.LastPassword);
    }

    [Fact]
    public async Task FailureResponseAndLogsDoNotContainPlaintextPasswordOrSensitiveDiagnostics()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.Available)
        {
            Workflow = { ProvisioningResult = new(InitialAdminProvisioningOutcome.Failure) }
        };
        using var client = CreateClient(factory);
        var token = await GetAntiforgeryTokenAsync(client);

        using var response = await client.PostAsync("/seed", CreateForm(token, SubmittedPassword));
        var html = await response.Content.ReadAsStringAsync();
        var logs = string.Join(Environment.NewLine, factory.LogProvider.Messages);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("تعذر إتمام الإعداد الأولي", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain(SubmittedPassword, html);
        Assert.DoesNotContain(SubmittedPassword, logs);
        Assert.DoesNotContain("Exception", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ViewModelValidatesRequiredFieldsAndPasswordConfirmation()
    {
        var invalid = Validate(new InitialSetupViewModel
        {
            Username = "admin",
            Password = SubmittedPassword,
            ConfirmPassword = "different"
        });

        Assert.Contains(invalid, result => result.MemberNames.Contains(nameof(InitialSetupViewModel.ConfirmPassword)));
        Assert.DoesNotContain(SubmittedPassword, string.Join(' ', invalid.Select(result => result.ErrorMessage)));

        var missing = Validate(new InitialSetupViewModel());
        Assert.Contains(missing, result => result.MemberNames.Contains(nameof(InitialSetupViewModel.Username)));
        Assert.Contains(missing, result => result.MemberNames.Contains(nameof(InitialSetupViewModel.Password)));
        Assert.Contains(missing, result => result.MemberNames.Contains(nameof(InitialSetupViewModel.ConfirmPassword)));
    }

    private static List<ValidationResult> Validate(InitialSetupViewModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    private static HttpClient CreateClient(SetupFactory factory)
        => factory.CreateHttpsClient();

    private static async Task StartSetupSessionAsync(HttpClient client)
    {
        using var response = await client.GetAsync($"/seed?token={Uri.EscapeDataString(AccessToken)}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/seed", response.Headers.Location?.ToString());
    }

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client)
    {
        await StartSetupSessionAsync(client);
        using var response = await client.GetAsync("/seed");
        var html = await response.Content.ReadAsStringAsync();
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "The setup form must contain the MVC antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent CreateForm(string token, string confirmation)
        => new(
        [
            new KeyValuePair<string, string>("__RequestVerificationToken", token),
            new KeyValuePair<string, string>("Username", "first-admin"),
            new KeyValuePair<string, string>("Password", SubmittedPassword),
            new KeyValuePair<string, string>("ConfirmPassword", confirmation)
        ]);

    private sealed class SetupFactory : WebApplicationFactory<ClothingStoreERP.Web.Controllers.AccountController>
    {
        private readonly string? _accessToken;
        private readonly TimeSpan? _sessionTimeout;

        public SetupFactory(
            InitialAdminSetupAvailability availability,
            string? accessToken = AccessToken,
            TimeSpan? sessionTimeout = null)
        {
            _accessToken = accessToken;
            _sessionTimeout = sessionTimeout;
            Workflow = new SetupWorkflow { Availability = availability };
        }

        public SetupWorkflow Workflow { get; set; }
        public FakeWarehouseWorkflow WarehouseWorkflow { get; set; } = new();
        public RecordingLoggerProvider LogProvider { get; } = new();

        public HttpClient CreateHttpsClient()
            => CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });

        public HttpClient CreateHttpClient()
            => CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("http://localhost")
            });

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Server=127.0.0.1,1;Database=SetupUnitTests_NoDatabase;Integrated Security=True;TrustServerCertificate=True",
                    ["InitialSetup:AccessToken"] = _accessToken
                }));
            builder.ConfigureLogging(logging => logging.AddProvider(LogProvider));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDataProtectionProvider>();
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.RemoveAll<IInitialAdminSetupWorkflow>();
                services.AddSingleton<IInitialAdminSetupWorkflow>(Workflow);
                services.RemoveAll<IDefaultWarehouseSetupWorkflow>();
                services.AddSingleton<IDefaultWarehouseSetupWorkflow>(WarehouseWorkflow);
                if (_sessionTimeout is not null)
                {
                    services.PostConfigure<Microsoft.AspNetCore.Builder.SessionOptions>(options =>
                    {
                        options.IdleTimeout = _sessionTimeout.Value;
                        options.Cookie.MaxAge = _sessionTimeout.Value;
                    });
                }
            });
        }
    }

    private sealed class SetupWorkflow : IInitialAdminSetupWorkflow
    {
        public InitialAdminSetupAvailability Availability { get; set; }
        public InitialAdminProvisioningResult ProvisioningResult { get; set; } =
            new(InitialAdminProvisioningOutcome.Failure);
        public int AvailabilityChecks { get; private set; }
        public int ProvisioningCalls { get; private set; }
        public string? LastPassword { get; private set; }

        public Task<InitialAdminSetupAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
        {
            AvailabilityChecks++;
            return Task.FromResult(Availability);
        }

        public Task<InitialAdminProvisioningResult> ProvisionAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default)
        {
            ProvisioningCalls++;
            LastPassword = password;
            return Task.FromResult(ProvisioningResult);
        }
    }

    private sealed class FakeWarehouseWorkflow : IDefaultWarehouseSetupWorkflow
    {
        public DefaultWarehouseSetupAvailability Availability { get; set; } = DefaultWarehouseSetupAvailability.Available;
        public DefaultWarehouseProvisioningResult ProvisioningResult { get; set; } =
            new(DefaultWarehouseProvisioningOutcome.Created);
        public int AvailabilityChecks { get; private set; }
        public int ProvisioningCalls { get; private set; }

        public Task<DefaultWarehouseSetupAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
        {
            AvailabilityChecks++;
            return Task.FromResult(Availability);
        }

        public Task<DefaultWarehouseProvisioningResult> ProvisionAsync(CancellationToken cancellationToken = default)
        {
            ProvisioningCalls++;
            return Task.FromResult(ProvisioningResult);
        }
    }

    [Fact]
    public async Task SeedPageShowsDefaultWarehouseSectionEvenWhenUsersExist()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.UsersExist)
        {
            WarehouseWorkflow = { Availability = DefaultWarehouseSetupAvailability.Available }
        };
        using var client = CreateClient(factory);
        await StartSetupSessionAsync(client);

        using var response = await client.GetAsync("/seed");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("المخزن الافتراضي للمخزون", html);
        Assert.Contains("/seed/warehouse", html);
        Assert.Contains("تهيئة المخزن الافتراضي", html);
        Assert.Equal(1, factory.WarehouseWorkflow.AvailabilityChecks);
        Assert.Equal(0, factory.WarehouseWorkflow.ProvisioningCalls);
    }

    [Theory]
    [InlineData(DefaultWarehouseProvisioningOutcome.Created, "تم إنشاء المخزن الافتراضي «المخزن الرئيسي» (MAIN) بنجاح.", false)]
    [InlineData(DefaultWarehouseProvisioningOutcome.NoOp, "تمت تهيئة المخزن الافتراضي وهو نشط بالفعل.", false)]
    [InlineData(DefaultWarehouseProvisioningOutcome.Failure, "تعذر تهيئة المخزن الافتراضي. يرجى المحاولة مرة أخرى.", true)]
    public async Task PostSeedWarehouseHandlesProvisioningOutcomes(
        DefaultWarehouseProvisioningOutcome outcome,
        string expectedMessage,
        bool shouldKeepButton)
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.UsersExist)
        {
            WarehouseWorkflow =
            {
                Availability = DefaultWarehouseSetupAvailability.Available,
                ProvisioningResult = new(outcome)
            }
        };
        using var client = CreateClient(factory);
        var token = await GetAntiforgeryTokenAsync(client);

        using var response = await client.PostAsync(
            "/seed/warehouse",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            }));
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expectedMessage, html);
        Assert.Equal(shouldKeepButton, html.Contains("action=\"/seed/warehouse\"", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, factory.WarehouseWorkflow.ProvisioningCalls);
    }

    [Fact]
    public async Task PostSeedWarehouseRequiresAntiforgeryToken()
    {
        using var factory = new SetupFactory(InitialAdminSetupAvailability.UsersExist);
        using var client = CreateClient(factory);
        await StartSetupSessionAsync(client);

        using var response = await client.PostAsync(
            "/seed/warehouse",
            new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, factory.WarehouseWorkflow.ProvisioningCalls);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

        public void Dispose()
        {
        }

        private void Add(string message)
        {
            lock (_messages)
            {
                _messages.Add(message);
            }
        }

        private sealed class RecordingLogger(RecordingLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                provider.Add(formatter(state, exception));
                if (exception is not null)
                {
                    provider.Add(exception.ToString());
                }
            }
        }
    }
}
