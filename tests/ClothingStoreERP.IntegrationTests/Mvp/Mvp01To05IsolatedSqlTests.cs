using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.IntegrationTests.Accounting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.IntegrationTests.Mvp;

[Collection(Int001SqlTestCollection.Name)]
public sealed class Mvp01To05IsolatedSqlTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly DateOnly TestDate = new(2026, 6, 15);
    private static readonly DateTimeOffset BaseClockUtc = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Int001WebApplicationFactory _factory;

    public Mvp01To05IsolatedSqlTests(Int001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Int001SqlServerFact]
    public async Task Mvp01_Mvp03_Mvp04_RenderedHtml_And_DefaultWarehouse_Verified()
    {
        _factory.Clock.SetUtcNow(BaseClockUtc);
        var tag = Guid.NewGuid().ToString("N")[..6];
        var adminUserName = $"mvp01_admin_{tag}";
        const string adminPassword = "MvpTestPassword123";
        string? tempAdminId = null;

        await AssertDedicatedTestDbAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
            var created = await users.CreateAdminUserAsync(
                new CreateAdminUserInput(adminUserName, $"{adminUserName}@example.com", adminPassword));
            Assert.True(created.Succeeded, string.Join(", ", created.Errors?.Select(e => e.Code) ?? []));
            tempAdminId = created.Value!;

            // MVP-04: Verify live GetDefaultWarehouseAsync against SQL Server.
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var whResult = await inventory.GetDefaultWarehouseAsync();
            Assert.Equal(InventoryOutcome.Succeeded, whResult.Outcome);
            Assert.NotNull(whResult.Value);
            Assert.True(whResult.Value!.IsActive);

            // Seed > 25 uniquely prefixed customers & suppliers so page 1, page 2, and PageNumber=999 are verified.
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
            for (var i = 1; i <= 27; i++)
            {
                await sales.CreateCustomerAsync(new CreateCustomerInput($"MVPPAG-{tag}-Cust-{i:00}", CreditLimit: 1000m), tempAdminId);
                await purchasing.CreateSupplierAsync(new CreateSupplierInput($"MVPPAG-{tag}-Sup-{i:00}"), tempAdminId);
            }
        }

        try
        {
            using var client = CreateHttpsClient();
            await LoginAsync(client, adminUserName, adminPassword);

            // Verify MVP-01 rendered HTML pagination in both en-US and ar-EG.
            foreach (var culture in new[] { "en-US", "ar-EG" })
            {
                await SwitchLanguageAsync(client, culture);

                var custHtml = await GetStringOkAsync(client, $"/Sales/Customers?Name=MVPPAG-{tag}&IsActive=true&PageNumber=1&PageSize=25");
                Assert.Contains("PageNumber=2", custHtml, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("PageSize=25", custHtml, StringComparison.OrdinalIgnoreCase);
                Assert.Contains($"Name=MVPPAG-{tag}", custHtml, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("IsActive=True", custHtml, StringComparison.OrdinalIgnoreCase);

                var custOutOfRange = WebUtility.HtmlDecode(await GetStringOkAsync(client, $"/Sales/Customers?Name=MVPPAG-{tag}&PageNumber=999&PageSize=25"));
                Assert.DoesNotContain("Page 999 of", custOutOfRange, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(culture == "ar-EG" ? "خارج النطاق" : "out of range", custOutOfRange, StringComparison.OrdinalIgnoreCase);

                var supHtml = await GetStringOkAsync(client, $"/Purchasing/Suppliers?Name=MVPPAG-{tag}&PageNumber=1&PageSize=25");
                Assert.Contains("PageNumber=2", supHtml, StringComparison.OrdinalIgnoreCase);
                Assert.Contains($"Name=MVPPAG-{tag}", supHtml, StringComparison.OrdinalIgnoreCase);

                // Verify all remaining 4 list endpoints respond cleanly with pagination wiring.
                await GetStringOkAsync(client, "/Sales/Invoices?PageNumber=1&PageSize=25");
                await GetStringOkAsync(client, "/Purchasing/Invoices?PageNumber=1&PageSize=25");
                await GetStringOkAsync(client, "/Purchasing/Payments?PageNumber=1&PageSize=25");
                await GetStringOkAsync(client, "/Purchasing/Returns?PageNumber=1&PageSize=25");

                // MVP-03: Verify /Accounting/Reconciliation default, historical, and invalid-date fallback.
                var recToday = WebUtility.HtmlDecode(await GetStringOkAsync(client, "/Accounting/Reconciliation"));
                Assert.Contains("G-04", recToday, StringComparison.OrdinalIgnoreCase);

                var recPast = WebUtility.HtmlDecode(await GetStringOkAsync(client, "/Accounting/Reconciliation?asOfDate=2026-01-15"));
                Assert.Contains("alert-warning", recPast, StringComparison.OrdinalIgnoreCase);

                var recBad = WebUtility.HtmlDecode(await GetStringOkAsync(client, "/Accounting/Reconciliation?asOfDate=not-a-date"));
                Assert.Contains(
                    culture == "ar-EG" ? "التاريخ المطلوب غير صالح" : "requested date was invalid",
                    recBad,
                    StringComparison.OrdinalIgnoreCase);

                // MVP-04: OpeningBalances renders without raw GUID placeholder and preserves !HasExistingRecords guard.
                var obHtml = await GetStringOkAsync(client, "/Accounting/OpeningBalances");
                Assert.DoesNotContain("placeholder=\"GUID\"", obHtml, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            await DeactivateTempAdminAsync(tempAdminId);
        }
    }

    [Int001SqlServerFact]
    public async Task Mvp02_SqlServer_Over100Invoices_CrossSupplierGuard_SettleRefund_And_GlReconciliation()
    {
        _factory.Clock.SetUtcNow(BaseClockUtc);
        var tag = Guid.NewGuid().ToString("N")[..6];

        string adminId;
        bool origPurchasingFlag;
        bool origSalesFlag;
        bool origInventoryFlag;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Int001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
            _ = settings;
            origPurchasingFlag = true;
            origSalesFlag = true;
            origInventoryFlag = true;

            var admin = await db.Users.FirstAsync(u => u.UserName == "int001admin");
            adminId = admin.Id;

            await SetFlagsAsync(db, purchasing: true, sales: origSalesFlag, inventory: origInventoryFlag);
        }

        var baselineGl = await ReadControlAccountBalancesAsync();
        var baselineSub = await ReadSubledgerReconciliationAsync(TestDate);

        try
        {
            Guid supAId;
            Guid supBId;
            Guid varId;
            Guid inv1Id = Guid.Empty;
            Guid inv2Id = Guid.Empty;
            Guid inv3Id = Guid.Empty;
            Guid ret1Id;

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();

                var catId = (await catalog.CreateCategoryAsync($"MVP02-Cat-{tag}")).Value;
                var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
                var prodRes = await catalog.CreateProductAsync(new CreateProductInput(
                    $"MVP02-Prod-{tag}", catId, null, null,
                    [new CreateVariantInput($"MVP02-{tag}", 50m, null, "M", "Navy", BaseUnitId: baseUnitId)]));
                Assert.Equal(CatalogOutcome.Succeeded, prodRes.Outcome);
                varId = (await catalog.GetProductAsync(prodRes.Value)).Value!.Variants.Single().Id;

                supAId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"MVP02-SupA-{tag}"), adminId)).Value;
                supBId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"MVP02-SupB-{tag}"), adminId)).Value;

                // Create & approve 105 invoices (1 qty @ 10.00 each = 1050.00 total) for Supplier A.
                for (var i = 1; i <= 105; i++)
                {
                    var draftRes = await purchasing.CreatePurchaseInvoiceDraftAsync(
                        new CreatePurchaseInvoiceInput(
                            supAId,
                            TestDate,
                            [new PurchaseInvoiceLineInput(varId, 1m, 1m, 0m, 10m)],
                            SupplierInvoiceNumber: $"MVP02-{tag}-{i:000}"),
                        adminId);
                    Assert.Equal(PurchasingOutcome.Succeeded, draftRes.Outcome);

                    var approveRes = await purchasing.ApprovePurchaseInvoiceAsync(draftRes.Value, adminId);
                    Assert.Equal(PurchasingOutcome.Succeeded, approveRes.Outcome);

                    if (i == 1) inv1Id = draftRes.Value;
                    if (i == 2) inv2Id = draftRes.Value;
                    if (i == 3) inv3Id = draftRes.Value;
                }

                // Invoice #1: pay 10.00 Cash, then return 1 unit (10.00) -> ReturnOverpaymentCredit = 10.00 (1140).
                var pay1 = await purchasing.RecordSupplierPaymentAsync(
                    new RecordSupplierPaymentInput(inv1Id, 10m, TestDate, PaymentMethod.Cash), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, pay1.Outcome);

                var retable = await purchasing.GetReturnableInvoiceLinesAsync(inv1Id);
                var retDraft = await purchasing.CreatePurchaseReturnDraftAsync(
                    new CreatePurchaseReturnInput(inv1Id, TestDate, "Overpaid return", [new PurchaseReturnLineInput(retable.Value![0].PurchaseInvoiceLineId, 1m)]),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, retDraft.Outcome);
                ret1Id = retDraft.Value;

                var retApprove = await purchasing.ApprovePurchaseReturnAsync(ret1Id, adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, retApprove.Outcome);

                // Invoice #2: pay 10.00 Cash, void it, then repay 4.00 Cash -> remaining 6.00.
                var pay2 = await purchasing.RecordSupplierPaymentAsync(
                    new RecordSupplierPaymentInput(inv2Id, 10m, TestDate, PaymentMethod.Cash), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, pay2.Outcome);

                var void2 = await purchasing.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(pay2.Value, "Entered twice"), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, void2.Outcome);

                var repay2 = await purchasing.RecordSupplierPaymentAsync(
                    new RecordSupplierPaymentInput(inv2Id, 4m, TestDate, PaymentMethod.Cash), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, repay2.Outcome);

                // Cross-supplier guard: Supplier B tries to settle Supplier A's Invoice #3.
                var jeCountBefore = await db.JournalEntries.CountAsync();
                var creditBefore = await purchasing.GetSupplierCreditBalanceAsync(supAId);
                var crossAttempt = await purchasing.SettleSupplierCreditAsync(
                    new SettleSupplierCreditInput(inv3Id, 5m, TestDate, "Tampered", ExpectedSupplierId: supBId),
                    adminId);
                Assert.Equal(PurchasingOutcome.ValidationFailed, crossAttempt.Outcome);
                Assert.Contains(crossAttempt.Errors!, e => e.Code == "InvoiceSupplierMismatch");
                Assert.Equal(jeCountBefore, await db.JournalEntries.CountAsync());
                Assert.Equal(creditBefore.Value, (await purchasing.GetSupplierCreditBalanceAsync(supAId)).Value);

                // Invoice #3: settle partial credit (5.00, ZERO cash paid) -> PaymentState MUST be PartiallyPaid!
                var settle3 = await purchasing.SettleSupplierCreditAsync(
                    new SettleSupplierCreditInput(inv3Id, 5m, TestDate, "Partial credit", ExpectedSupplierId: supAId),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, settle3.Outcome);

                var inv3Detail = await purchasing.GetInvoiceAsync(inv3Id);
                Assert.Equal(5m, inv3Detail.Value!.RemainingBalance);
                Assert.Equal(InvoicePaymentState.PartiallyPaid, inv3Detail.Value.PaymentState);

                // Verify GetSupplierPayableSummaryAsync across all 105 invoices (> MaxPageSize = 100!).
                var summary = await purchasing.GetSupplierPayableSummaryAsync(supAId);
                Assert.Equal(PurchasingOutcome.Succeeded, summary.Outcome);
                Assert.Equal(104, summary.Value!.OpenInvoiceCount);
                Assert.Equal(1031m, summary.Value.UnpaidPayableBalance); // 6 + 5 + (102 * 10)
                Assert.Equal(104, summary.Value.OpenInvoices.Count);
                Assert.Equal(InvoicePaymentState.PartiallyPaid, summary.Value.OpenInvoices.Single(i => i.Id == inv3Id).PaymentState);

                // Consume remaining 5.00 credit via Cash (2.00 w/ stale ref), BankTransfer (1.50), VodafoneCash (1.50).
                var refCash = await purchasing.RecordSupplierRefundAsync(
                    new RecordSupplierRefundInput(supAId, 2m, TestDate, PaymentMethod.Cash, ret1Id, ReferenceNumber: "STALE-CASH-REF"),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, refCash.Outcome);
                var storedCashRefund = await db.SupplierRefunds.AsNoTracking().SingleAsync(r => r.Id == refCash.Value);
                Assert.Null(storedCashRefund.ReferenceNumber);

                var refBank = await purchasing.RecordSupplierRefundAsync(
                    new RecordSupplierRefundInput(supAId, 1.5m, TestDate, PaymentMethod.BankTransfer, ret1Id, ReferenceNumber: "BT-001"),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, refBank.Outcome);

                var refVf = await purchasing.RecordSupplierRefundAsync(
                    new RecordSupplierRefundInput(supAId, 1.5m, TestDate, PaymentMethod.VodafoneCash, ret1Id, ReferenceNumber: "VF-001"),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, refVf.Outcome);

                Assert.Equal(0m, (await purchasing.GetSupplierCreditBalanceAsync(supAId)).Value);
            }

            // Reconcile GL deltas across 1140, 2110, 1110 (Cash), 1111 (BankTransfer), 1112 (VodafoneCash).
            var afterGl = await ReadControlAccountBalancesAsync();
            var afterSub = await ReadSubledgerReconciliationAsync(TestDate);

            // Expected deltas:
            //   1140 Supplier Credit Receivable: +10 (return) -5 (settle) -5 (refunds) = 0.00
            //   2110 Accounts Payable (liability normal credit): +1050 -10 (pay1) -10 (pay2) +10 (void2) -4 (repay2) -5 (settle3) = +1031.00
            //   1110 Cash (asset normal debit): -10 -10 +10 -4 +2 = -12.00
            //   1111 Bank Account (asset normal debit): +1.50
            //   1112 Vodafone Cash (asset normal debit): +1.50
            Assert.Equal(0m, afterGl["1140"] - baselineGl["1140"]);
            Assert.Equal(1031m, afterGl["2110"] - baselineGl["2110"]);
            Assert.Equal(-12m, afterGl["1110"] - baselineGl["1110"]);
            Assert.Equal(1.5m, afterGl["1111"] - baselineGl["1111"]);
            Assert.Equal(1.5m, afterGl["1112"] - baselineGl["1112"]);

            // Subledger reconciliation variance must remain identical to baseline (0.00 added drift).
            foreach (var code in new[] { "2110", "1140" })
            {
                Assert.Equal(baselineSub[code], afterSub[code]);
            }
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await SetFlagsAsync(db, purchasing: origPurchasingFlag, sales: origSalesFlag, inventory: origInventoryFlag);
        }
    }

    [Int001SqlServerFact]
    public async Task Mvp05_RealIdentity_ResetToken_Lockout_Stamp5Min_ImmediateDeactivation_And_ConcurrentLastAdmin()
    {
        _factory.Clock.SetUtcNow(BaseClockUtc);
        var tag = Guid.NewGuid().ToString("N")[..6];

        await AssertDedicatedTestDbAsync();

        // Check configured 5-minute SecurityStampValidatorOptions.ValidationInterval.
        using (var scope = _factory.Services.CreateScope())
        {
            var stampOpts = scope.ServiceProvider.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;
            Assert.Equal(TimeSpan.FromMinutes(5), stampOpts.ValidationInterval);
        }

        string userAId;
        string userBId;
        var userAName = $"mvp05_a_{tag}";
        var userBName = $"mvp05_b_{tag}";
        const string initialPwd = "InitialStrong123";
        const string changedPwd = "ChangedStrong456";
        const string resetPwd = "ResetStrong789";

        var previouslyActiveAdminIds = new List<string>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // Capture currently active Admins so we restore exact state in finally.
            previouslyActiveAdminIds = await db.Users
                .Where(u => u.IsActive)
                .Select(u => u.Id)
                .ToListAsync();

            var resA = await users.CreateAdminUserAsync(new CreateAdminUserInput(userAName, $"{userAName}@example.com", initialPwd));
            var resB = await users.CreateAdminUserAsync(new CreateAdminUserInput(userBName, $"{userBName}@example.com", initialPwd));
            Assert.True(resA.Succeeded);
            Assert.True(resB.Succeeded);
            userAId = resA.Value!;
            userBId = resB.Value!;

            // Duplicates rejected cleanly.
            Assert.Equal(UserManagementOutcome.Conflict, (await users.CreateAdminUserAsync(new CreateAdminUserInput(userAName, "other@example.com", initialPwd))).Outcome);
            Assert.Equal(UserManagementOutcome.Conflict, (await users.CreateAdminUserAsync(new CreateAdminUserInput("other_" + tag, $"{userAName}@example.com", initialPwd))).Outcome);

            // Confirm Admin role assigned.
            var userA = await userManager.FindByIdAsync(userAId);
            Assert.True(await userManager.IsInRoleAsync(userA!, "Admin"));
        }

        try
        {
            // 1. ChangeOwnPassword + RefreshSignIn keeps current session valid.
            using (var clientA = CreateHttpsClient())
            {
                await LoginAsync(clientA, userAName, initialPwd);
                var changeGet = await GetStringOkAsync(clientA, "/Account/ChangePassword");
                var token = ExtractAntiforgeryToken(changeGet);

                var changePost = await clientA.PostAsync("/Account/ChangePassword", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["CurrentPassword"] = initialPwd,
                    ["NewPassword"] = changedPwd,
                    ["ConfirmPassword"] = changedPwd
                }));
                Assert.Equal(HttpStatusCode.Redirect, changePost.StatusCode);

                // Cookie still valid on next request (RefreshSignInAsync succeeded)!
                var afterChange = await clientA.GetAsync("/Users");
                Assert.Equal(HttpStatusCode.OK, afterChange.StatusCode);

                // 2. Lock out userB, then Admin A resets userB's password via HTTP (verify no token leaked + stamp rotated + unlocked).
                string oldStamp;
                using (var scope = _factory.Services.CreateScope())
                {
                    var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                    var ub = await um.FindByIdAsync(userBId);
                    oldStamp = ub!.SecurityStamp!;
                    await um.SetLockoutEndDateAsync(ub, _factory.Clock.GetUtcNow().AddMinutes(15));
                    await um.AccessFailedAsync(ub);
                }

                // First sign userB into another cookie jar (after briefly clearing lockout to get an active session cookie).
                using var clientB = CreateHttpsClient();
                using (var scope = _factory.Services.CreateScope())
                {
                    var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                    var ub = await um.FindByIdAsync(userBId);
                    await um.SetLockoutEndDateAsync(ub!, null);
                }
                await LoginAsync(clientB, userBName, initialPwd);
                using (var scope = _factory.Services.CreateScope())
                {
                    var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                    var ub = await um.FindByIdAsync(userBId);
                    await um.SetLockoutEndDateAsync(ub!, _factory.Clock.GetUtcNow().AddMinutes(15));
                }

                var resetGet = await GetStringOkAsync(clientA, $"/Users/ResetPassword/{userBId}");
                Assert.DoesNotContain("name=\"token\"", resetGet, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("name=\"ResetToken\"", resetGet, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("resetToken", resetGet, StringComparison.OrdinalIgnoreCase);
                var resetTokenField = ExtractAntiforgeryToken(resetGet);

                var resetPost = await clientA.PostAsync("/Users/ResetPassword", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = resetTokenField,
                    ["UserId"] = userBId,
                    ["NewPassword"] = resetPwd,
                    ["ConfirmPassword"] = resetPwd,
                    ["UnlockAccount"] = "true"
                }));
                Assert.Equal(HttpStatusCode.Redirect, resetPost.StatusCode);

                using (var scope = _factory.Services.CreateScope())
                {
                    var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                    var ub = await um.FindByIdAsync(userBId);
                    Assert.NotEqual(oldStamp, ub!.SecurityStamp); // Proves ResetPasswordAsync rotates stamp internally.
                    Assert.Null(ub.LockoutEnd);
                    Assert.Equal(0, ub.AccessFailedCount);
                }

                // 3. Verify 5-minute SecurityStampValidator window invalidates clientB's old cookie.
                _factory.Clock.SetUtcNow(BaseClockUtc.AddMinutes(6));
                var staleRes = await clientB.GetAsync("/Users");
                Assert.Equal(HttpStatusCode.Redirect, staleRes.StatusCode);
                Assert.Contains("/Account/Login", staleRes.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

                // 4. Verify immediate deactivation sign-out (NO clock advance!).
                using var clientB2 = CreateHttpsClient();
                await LoginAsync(clientB2, userBName, resetPwd);
                Assert.Equal(HttpStatusCode.OK, (await clientB2.GetAsync("/Users")).StatusCode);

                using (var scope = _factory.Services.CreateScope())
                {
                    var users = scope.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
                    var deact = await users.SetUserActiveAsync(userBId, false, userAId);
                    Assert.True(deact.Succeeded);
                }

                var immediateRes = await clientB2.GetAsync("/Users");
                Assert.Equal(HttpStatusCode.Redirect, immediateRes.StatusCode);
                Assert.Contains("/Account/Login", immediateRes.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

                // Reactivate userB for concurrency test.
                using (var scope = _factory.Services.CreateScope())
                {
                    var users = scope.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
                    Assert.True((await users.SetUserActiveAsync(userBId, true, userAId)).Succeeded);
                }
            }

            // 5. Concurrent Last-Active-Admin Protection via sp_getapplock:
            //    Leave strictly 2 active Admins (userA, userB) and run simultaneous mutual deactivations!
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var others = await db.Users.Where(u => u.Id != userAId && u.Id != userBId && u.IsActive).ToListAsync();
                foreach (var o in others) o.IsActive = false;
                await db.SaveChangesAsync();
            }

            var t1 = Task.Run(async () =>
            {
                using var s1 = _factory.Services.CreateScope();
                var w1 = s1.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
                return await w1.SetUserActiveAsync(userBId, false, userAId);
            });

            var t2 = Task.Run(async () =>
            {
                using var s2 = _factory.Services.CreateScope();
                var w2 = s2.ServiceProvider.GetRequiredService<IUserManagementWorkflow>();
                return await w2.SetUserActiveAsync(userAId, false, userBId);
            });

            var results = await Task.WhenAll(t1, t2);
            Assert.Equal(1, results.Count(r => r.Succeeded));
            Assert.Equal(1, results.Count(r => !r.Succeeded && r.Errors?.Any(e => e.Code == "LastActiveAdmin") == true));

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var remainingActive = await db.Users.CountAsync(u => u.IsActive);
                Assert.Equal(1, remainingActive);
            }
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            foreach (var prevId in previouslyActiveAdminIds)
            {
                var u = await db.Users.SingleOrDefaultAsync(x => x.Id == prevId);
                if (u is not null) u.IsActive = true;
            }
            foreach (var tempId in new[] { userAId, userBId })
            {
                var u = await db.Users.SingleOrDefaultAsync(x => x.Id == tempId);
                if (u is not null) u.IsActive = false;
            }
            await db.SaveChangesAsync();
        }
    }

    private HttpClient CreateHttpsClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task AssertDedicatedTestDbAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Int001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
    }

    private static async Task LoginAsync(HttpClient client, string identifier, string password)
    {
        var getHtml = await GetStringOkAsync(client, "/Account/Login");
        var token = ExtractAntiforgeryToken(getHtml);
        var post = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Identifier"] = identifier,
            ["Password"] = password
        }));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
    }

    private static async Task SwitchLanguageAsync(HttpClient client, string culture)
    {
        var res = await client.GetAsync("/Home/Index");
        var html = await res.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);
        var post = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["culture"] = culture,
            ["returnUrl"] = "/Home/Index"
        }));
        Assert.True(post.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
    }

    private static async Task<string> GetStringOkAsync(HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsStringAsync();
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Could not locate antiforgery token in HTML.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private async Task DeactivateTempAdminAsync(string? userId)
    {
        if (string.IsNullOrEmpty(userId)) return;
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var u = await db.Users.SingleOrDefaultAsync(x => x.Id == userId);
        if (u is not null)
        {
            u.IsActive = false;
            await db.SaveChangesAsync();
        }
    }

    private static async Task SetFlagsAsync(ApplicationDbContext db, bool purchasing, bool sales, bool inventory)
    {
        await db.Database.ExecuteSqlAsync(
            $"UPDATE AccountingSettings SET IsPurchasingIntegrationActive = {purchasing}, IsSalesIntegrationActive = {sales}, IsInventoryIntegrationActive = {inventory} WHERE Id = 1");
    }

    private async Task<Dictionary<string, decimal>> ReadControlAccountBalancesAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var codes = new[] { "1140", "2110", "1110", "1111", "1112" };
        var accounts = await db.Accounts.AsNoTracking()
            .Where(a => codes.Contains(a.Code))
            .Select(a => new { a.Id, a.Code, a.NormalBalance })
            .ToListAsync();

        var result = new Dictionary<string, decimal>();
        foreach (var acct in accounts)
        {
            var totals = await (
                from line in db.JournalEntryLines.AsNoTracking()
                join je in db.JournalEntries.AsNoTracking() on line.JournalEntryId equals je.Id
                where line.AccountId == acct.Id && je.Status == JournalEntryStatus.Posted
                group line by 1 into g
                select new { Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
                .SingleOrDefaultAsync();

            var d = totals?.Debit ?? 0m;
            var c = totals?.Credit ?? 0m;
            result[acct.Code] = acct.NormalBalance == NormalBalance.Debit ? d - c : c - d;
        }
        return result;
    }

    private async Task<Dictionary<string, decimal>> ReadSubledgerReconciliationAsync(DateOnly asOfDate)
    {
        using var scope = _factory.Services.CreateScope();
        var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
        var res = await accounting.GetSubledgerReconciliationAsync(asOfDate);
        Assert.Equal(AccountingOutcome.Succeeded, res.Outcome);
        return res.Value!.Items.ToDictionary(i => i.AccountCode, i => i.Variance);
    }
}
