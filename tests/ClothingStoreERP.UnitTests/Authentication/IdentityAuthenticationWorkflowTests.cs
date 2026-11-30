using System.Linq.Expressions;
using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore.Query;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class IdentityAuthenticationWorkflowTests
{
    [Fact]
    public async Task SignInResolvesUsernameBeforeEmailAndIssuesNonPersistentCookieAfterEligibility()
    {
        var user = CreateUser("admin", "admin@example.test", isActive: true);
        var otherEmailMatch = CreateUser("other", "admin", isActive: true);
        var harness = CreateHarness([user, otherEmailMatch], adminUserIds: [user.Id], SignInResult.Success);

        var result = await harness.Workflow.SignInAsync("admin", "correct-password");

        Assert.Equal(AuthenticationOutcome.Succeeded, result.Outcome);
        Assert.Equal(new[] { "username", "password", "role", "cookie" }, harness.Calls);
        Assert.Same(user, harness.SignInManager.SignedInUser);
        Assert.NotNull(harness.SignInManager.AuthenticationProperties);
        Assert.False(harness.SignInManager.AuthenticationProperties.IsPersistent);
    }

    [Fact]
    public async Task SignInUsesUniqueNormalizedEmailAfterUsernameLookupFails()
    {
        var user = CreateUser("admin", "admin@example.test", isActive: true);
        var harness = CreateHarness([user], adminUserIds: [user.Id], SignInResult.Success);

        var result = await harness.Workflow.SignInAsync("ADMIN@example.test", "correct-password");

        Assert.Equal(AuthenticationOutcome.Succeeded, result.Outcome);
        Assert.Equal(new[] { "username", "password", "role", "cookie" }, harness.Calls);
        Assert.Same(user, harness.SignInManager.SignedInUser);
    }

    [Fact]
    public async Task SignInRejectsAmbiguousEmailWithoutCheckingPasswordOrIssuingCookie()
    {
        var users = new[]
        {
            CreateUser("admin-one", "shared@example.test", isActive: true),
            CreateUser("admin-two", "shared@example.test", isActive: true)
        };
        var harness = CreateHarness(users, adminUserIds: users.Select(user => user.Id).ToArray(), SignInResult.Success);

        var result = await harness.Workflow.SignInAsync("shared@example.test", "correct-password");

        Assert.Equal(AuthenticationOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { "username" }, harness.Calls);
        Assert.Null(harness.SignInManager.SignedInUser);
    }

    [Fact]
    public async Task IncorrectPasswordReturnsGenericFailureAndUsesIdentityLockoutTracking()
    {
        var user = CreateUser("admin", "admin@example.test", isActive: true);
        var harness = CreateHarness([user], adminUserIds: [user.Id], SignInResult.Failed);

        var result = await harness.Workflow.SignInAsync("admin", "wrong-password");

        Assert.Equal(AuthenticationOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { "username", "password" }, harness.Calls);
        Assert.True(harness.SignInManager.LockoutOnFailure);
        Assert.Null(harness.SignInManager.SignedInUser);
    }

    [Fact]
    public async Task IdentityPasswordCheckDoesNotIssueAuthenticationCookie()
    {
        var userManager = new PasswordOnlyUserManager();
        var httpContext = new DefaultHttpContext();
        var signInManager = new SignInManager<ApplicationUser>(
            userManager,
            new HttpContextAccessor { HttpContext = httpContext },
            new TestPrincipalFactory(),
            Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
            NullLogger<SignInManager<ApplicationUser>>.Instance,
            new AuthenticationSchemeProvider(Microsoft.Extensions.Options.Options.Create(new AuthenticationOptions())),
            new TestUserConfirmation());

        var result = await signInManager.CheckPasswordSignInAsync(
            CreateUser("admin", "admin@example.test", isActive: true),
            "correct-password",
            lockoutOnFailure: true);

        Assert.True(result.Succeeded);
        Assert.False(httpContext.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Fact]
    public async Task LockedOutIdentityResultIsGenericAndDoesNotIssueCookie()
    {
        var user = CreateUser("admin", "admin@example.test", isActive: true);
        var harness = CreateHarness([user], adminUserIds: [user.Id], SignInResult.LockedOut);

        var result = await harness.Workflow.SignInAsync("admin", "correct-password");

        Assert.Equal(AuthenticationOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { "username", "password" }, harness.Calls);
        Assert.Null(harness.SignInManager.SignedInUser);
    }

    [Fact]
    public async Task InactiveAdminIsRejectedAfterPasswordCheckWithoutCookie()
    {
        var user = CreateUser("admin", "admin@example.test", isActive: false);
        var harness = CreateHarness([user], adminUserIds: [user.Id], SignInResult.Success);

        var result = await harness.Workflow.SignInAsync("admin", "correct-password");

        Assert.Equal(AuthenticationOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { "username", "password" }, harness.Calls);
        Assert.Null(harness.SignInManager.SignedInUser);
    }

    [Fact]
    public async Task CorrectPasswordForNonAdminIsRejectedWithoutCookieOrPasswordFailure()
    {
        var user = CreateUser("employee", "employee@example.test", isActive: true);
        var harness = CreateHarness([user], adminUserIds: [], SignInResult.Success);

        var result = await harness.Workflow.SignInAsync("employee", "correct-password");

        Assert.Equal(AuthenticationOutcome.Failed, result.Outcome);
        Assert.Equal(new[] { "username", "password", "role" }, harness.Calls);
        Assert.Null(harness.SignInManager.SignedInUser);
        Assert.Equal(0, harness.SignInManager.FailedPasswordCount);
    }

    [Fact]
    public async Task SignOutDelegatesToExistingIdentitySignInManager()
    {
        var harness = CreateHarness([], adminUserIds: [], SignInResult.Success);

        await harness.Workflow.SignOutAsync();

        Assert.Equal(new[] { "sign-out" }, harness.Calls);
    }

    private static ApplicationUser CreateUser(string userName, string email, bool isActive)
        => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            IsActive = isActive
        };

    private static TestHarness CreateHarness(
        IReadOnlyList<ApplicationUser> users,
        IReadOnlyCollection<string> adminUserIds,
        SignInResult passwordResult)
    {
        var calls = new List<string>();
        var userManager = new TestUserManager(users, adminUserIds, calls);
        var signInManager = new TestSignInManager(userManager, calls, passwordResult);
        return new TestHarness(new IdentityAuthenticationWorkflow(userManager, signInManager), calls, signInManager);
    }

    private sealed record TestHarness(
        IdentityAuthenticationWorkflow Workflow,
        List<string> Calls,
        TestSignInManager SignInManager);

    private sealed class TestUserManager : UserManager<ApplicationUser>
    {
        private readonly IReadOnlyList<ApplicationUser> _users;
        private readonly IReadOnlyCollection<string> _adminUserIds;
        private readonly List<string> _calls;

        public TestUserManager(
            IReadOnlyList<ApplicationUser> users,
            IReadOnlyCollection<string> adminUserIds,
            List<string> calls)
            : base(
                new TestUserStore(),
                Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
                new PasswordHasher<ApplicationUser>(),
                Array.Empty<IUserValidator<ApplicationUser>>(),
                Array.Empty<IPasswordValidator<ApplicationUser>>(),
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                new ServiceCollection().BuildServiceProvider(),
                NullLogger<UserManager<ApplicationUser>>.Instance)
        {
            _users = users;
            _adminUserIds = adminUserIds;
            _calls = calls;
        }

        public override IQueryable<ApplicationUser> Users => new TestAsyncEnumerable<ApplicationUser>(_users);

        public override Task<ApplicationUser?> FindByNameAsync(string userName)
        {
            _calls.Add("username");
            var normalizedName = NormalizeName(userName);
            return Task.FromResult(_users.SingleOrDefault(user => user.NormalizedUserName == normalizedName));
        }

        public override Task<bool> IsInRoleAsync(ApplicationUser user, string roleName)
        {
            _calls.Add("role");
            return Task.FromResult(roleName == "Admin" && _adminUserIds.Contains(user.Id));
        }

        public override Task<string> GetUserIdAsync(ApplicationUser user)
            => Task.FromResult(user.Id);
    }

    private sealed class PasswordOnlyUserManager : UserManager<ApplicationUser>
    {
        public PasswordOnlyUserManager()
            : base(
                new TestUserStore(),
                Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
                new PasswordHasher<ApplicationUser>(),
                Array.Empty<IUserValidator<ApplicationUser>>(),
                Array.Empty<IPasswordValidator<ApplicationUser>>(),
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                new ServiceCollection().BuildServiceProvider(),
                NullLogger<UserManager<ApplicationUser>>.Instance)
        {
        }

        public override Task<bool> CheckPasswordAsync(ApplicationUser user, string password)
            => Task.FromResult(password == "correct-password");
    }

    private sealed class TestSignInManager : SignInManager<ApplicationUser>
    {
        private readonly List<string> _calls;
        private readonly SignInResult _passwordResult;

        public TestSignInManager(
            UserManager<ApplicationUser> userManager,
            List<string> calls,
            SignInResult passwordResult)
            : base(
                userManager,
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                new TestPrincipalFactory(),
                Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
                NullLogger<SignInManager<ApplicationUser>>.Instance,
                new AuthenticationSchemeProvider(Microsoft.Extensions.Options.Options.Create(new AuthenticationOptions())),
                new TestUserConfirmation())
        {
            _calls = calls;
            _passwordResult = passwordResult;
        }

        public bool LockoutOnFailure { get; private set; }
        public int FailedPasswordCount { get; private set; }
        public ApplicationUser? SignedInUser { get; private set; }
        public AuthenticationProperties? AuthenticationProperties { get; private set; }

        public override Task<SignInResult> CheckPasswordSignInAsync(
            ApplicationUser user,
            string password,
            bool lockoutOnFailure)
        {
            _calls.Add("password");
            LockoutOnFailure = lockoutOnFailure;
            if (_passwordResult == SignInResult.Failed)
            {
                FailedPasswordCount++;
            }

            return Task.FromResult(_passwordResult);
        }

        public override Task SignInAsync(
            ApplicationUser user,
            AuthenticationProperties authenticationProperties,
            string? authenticationMethod = null)
        {
            _calls.Add("cookie");
            SignedInUser = user;
            AuthenticationProperties = authenticationProperties;
            return Task.CompletedTask;
        }

        public override Task SignOutAsync()
        {
            _calls.Add("sign-out");
            return Task.CompletedTask;
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable)
            : base(enumerable)
        {
        }

        public TestAsyncEnumerable(Expression expression)
            : base(expression)
        {
        }

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
    }

    private sealed class TestAsyncQueryProvider<T> : IAsyncQueryProvider
    {
        private readonly IQueryProvider _inner;

        public TestAsyncQueryProvider(IQueryable<T> queryable)
        {
            _inner = ((IQueryable<T>)new EnumerableQuery<T>(queryable)).Provider;
        }

        public IQueryable CreateQuery(Expression expression)
        {
            var elementType = expression.Type.GetGenericArguments().Single();
            return (IQueryable)Activator.CreateInstance(typeof(TestAsyncEnumerable<>).MakeGenericType(elementType), expression)!;
        }

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
            => new TestAsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression)
            => _inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression)
            => _inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult).GetGenericArguments().Single();
            var result = typeof(IQueryProvider)
                .GetMethods()
                .Single(method => method.Name == nameof(IQueryProvider.Execute) && method.IsGenericMethod)
                .MakeGenericMethod(resultType)
                .Invoke(_inner, [expression]);
            var task = typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, [result]);
            return (TResult)task!;
        }
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;

        public ValueTask<bool> MoveNextAsync()
            => ValueTask.FromResult(inner.MoveNext());

        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestUserStore : IUserStore<ApplicationUser>
    {
        public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(IdentityResult.Success);

        public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
            => Task.FromResult<ApplicationUser?>(null);

        public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
            => Task.FromResult<ApplicationUser?>(null);

        public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.Id);

        public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.UserName);

        public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken)
        {
            user.UserName = userName;
            return Task.CompletedTask;
        }

        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken)
            => Task.FromResult(user.NormalizedUserName);

        public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken)
        {
            user.NormalizedUserName = normalizedName;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }

    private sealed class TestPrincipalFactory : IUserClaimsPrincipalFactory<ApplicationUser>
    {
        public Task<ClaimsPrincipal> CreateAsync(ApplicationUser user)
            => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity()));
    }

    private sealed class TestUserConfirmation : IUserConfirmation<ApplicationUser>
    {
        public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
            => Task.FromResult(true);
    }
}
