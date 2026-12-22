using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class AccountingSeedAndPostingSqlTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly DateOnly TestCutover = new(2026, 1, 1);
    private static readonly DateOnly TestDate = new(2026, 12, 22);
    private readonly Acc001WebApplicationFactory _factory;

    public AccountingSeedAndPostingSqlTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Acc001SqlServerFact]
    public async Task SeedEndpoint_ProvisionsAccountingFoundationIdempotentlyWithAllFlagsFalse()
    {
        var adminUserId = await EnsureSeededAdminAndWarehouseAsync();

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = true,
            HandleCookies = true
        });

        // Authorize /seed session via configured token (exact user workflow).
        var seedHtml = await client.GetStringAsync($"/seed?token={Uri.EscapeDataString(Acc001WebApplicationFactory.SeedAccessToken)}");
        Assert.Contains("accounting-setup-heading", seedHtml, StringComparison.Ordinal);

        // Extract anti-forgery token inside the /seed/accounting form (or page).
        var token = ExtractAntiforgeryToken(seedHtml);

        // First POST /seed/accounting (explicit user-initiated action).
        using (var firstPost = await client.PostAsync(
                   "/seed/accounting",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = token
                   })))
        {
            Assert.Equal(HttpStatusCode.OK, firstPost.StatusCode);
            var body = WebUtility.HtmlDecode(await firstPost.Content.ReadAsStringAsync());
            Assert.Contains("accounting-setup-heading", body, StringComparison.Ordinal);
        }

        // Repeat POST /seed/accounting => must be safe, idempotent, zero duplicates.
        using (var secondPost = await client.PostAsync(
                   "/seed/accounting",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = token
                   })))
        {
            Assert.Equal(HttpStatusCode.OK, secondPost.StatusCode);
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var accounts = await db.Accounts.AsNoTracking().ToListAsync();
        Assert.Equal(29, accounts.Count);
        Assert.False(accounts.Single(a => a.Code == "1150").IsActive);
        Assert.False(accounts.Single(a => a.Code == "2150").IsActive);

        var mappings = await db.AccountMappings.AsNoTracking().ToListAsync();
        Assert.Equal(19, mappings.Count);

        var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        Assert.False(settings.IsPurchasingIntegrationActive);
        Assert.False(settings.IsSalesIntegrationActive);
        Assert.False(settings.IsInventoryIntegrationActive);
        Assert.Equal(1, settings.FiscalYearStartMonth);
        Assert.Equal("EGP", settings.Currency);

        var periods = await db.AccountingPeriods.AsNoTracking().Where(p => p.FiscalYear == 2026).ToListAsync();
        Assert.Equal(13, periods.Count); // 1 annual + 12 monthly

        Assert.NotNull(adminUserId);
    }

    [Acc001SqlServerFact]
    public async Task PostingEngine_EnforcesBalancingIdempotencyConcurrencyRollbackPeriodsAndImmutability()
    {
        var adminUserId = await EnsureSeededBaseAsync();
        var cutover = new DateOnly(2026, 1, 1);

        using (var scope = _factory.Services.CreateScope())
        {
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
            await accounting.SetCutoverDateAsync(new SetCutoverDateInput(cutover), adminUserId);
        }

        var sharedSourceId = Guid.NewGuid();
        var tag = Guid.NewGuid().ToString("N")[..6];

        // 1. Multiple legitimate postings sharing ONE SourceDocumentId with distinct PostingKeys.
        Guid je1Id;
        string je1Number;
        using (var scope = _factory.Services.CreateScope())
        {
            var engine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            var now = _factory.Clock.GetUtcNow();

            var req1 = new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"MultiJE-1-{tag}",
                "TestModule", "TestDoc", sharedSourceId, $"TD-{tag}", "OpOne", now, adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 250m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 250m)
                ]);
            var req2 = new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"MultiJE-2-{tag}",
                "TestModule", "TestDoc", sharedSourceId, $"TD-{tag}", "OpTwo", now, adminUserId,
                [
                    new(null, AccountingMappingKeys.Cogs, 120m, 0m),
                    new(null, AccountingMappingKeys.Inventory, 0m, 120m)
                ]);

            var r1 = await engine.PostAsync(req1);
            var r2 = await engine.PostAsync(req2);
            Assert.True(r1.Succeeded);
            Assert.True(r2.Succeeded);
            Assert.NotEqual(r1.EntryNumber, r2.EntryNumber);
            je1Id = r1.JournalEntryId!.Value;
            je1Number = r1.EntryNumber!;

            // Duplicate attempt for same (SourceModule, SourceDocumentType, SourceDocumentId, PostingKey) rejected.
            var dup = await engine.PostAsync(req1);
            Assert.Equal(PostingOutcome.DuplicatePosting, dup.Outcome);

            // Before cutover date rejected.
            var preCutover = await engine.PostAsync(new JournalPostingRequest(
                new DateOnly(2025, 12, 31), JournalEntryType.Automatic, $"PreCut-{tag}",
                "TestModule", "TestDoc", Guid.NewGuid(), null, "PreCut", now, adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 10m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 10m)
                ]));
            Assert.Equal(PostingOutcome.BeforeCutoverDate, preCutover.Outcome);

            // Missing mapping key rejected.
            var missingMap = await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"MissMap-{tag}",
                "TestModule", "TestDoc", Guid.NewGuid(), null, "MissMap", now, adminUserId,
                [
                    new(null, "NON_EXISTENT_MAPPING_KEY", 10m, 0m),
                    new(null, AccountingMappingKeys.CashOnHand, 0m, 10m)
                ]));
            Assert.Equal(PostingOutcome.AccountMappingMissing, missingMap.Outcome);

            // Inactive account (1150 Input VAT Receivable) rejected.
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var inactiveVatId = await db.Accounts.Where(a => a.Code == "1150").Select(a => a.Id).SingleAsync();
            var inactivePost = await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"Inact-{tag}",
                "TestModule", "TestDoc", Guid.NewGuid(), null, "Inact", now, adminUserId,
                [
                    new(inactiveVatId, null, 10m, 0m),
                    new(null, AccountingMappingKeys.CashOnHand, 0m, 10m)
                ]));
            Assert.Equal(PostingOutcome.AccountInactiveOrNonPostable, inactivePost.Outcome);

            // Non-postable group account (1000 Assets) rejected.
            var groupId = await db.Accounts.Where(a => a.Code == "1000").Select(a => a.Id).SingleAsync();
            var groupPost = await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"Group-{tag}",
                "TestModule", "TestDoc", Guid.NewGuid(), null, "Group", now, adminUserId,
                [
                    new(groupId, null, 10m, 0m),
                    new(null, AccountingMappingKeys.CashOnHand, 0m, 10m)
                ]));
            Assert.Equal(PostingOutcome.AccountInactiveOrNonPostable, groupPost.Outcome);

            // Reversal succeeds, double reversal rejected, reversing a reversal rejected.
            var rev = await engine.ReverseAsync(new JournalReversalRequest(je1Id, TestDate, $"Rev-{tag}", now, adminUserId));
            Assert.True(rev.Succeeded);
            var revAgain = await engine.ReverseAsync(new JournalReversalRequest(je1Id, TestDate, $"RevAgain-{tag}", now, adminUserId));
            Assert.Equal(PostingOutcome.AlreadyReversed, revAgain.Outcome);
            var revOfRev = await engine.ReverseAsync(new JournalReversalRequest(rev.JournalEntryId!.Value, TestDate, $"RevOfRev-{tag}", now, adminUserId));
            Assert.NotEqual(PostingOutcome.Succeeded, revOfRev.Outcome);
        }

        // 2. Concurrent duplicate requests => exactly 1 succeeds.
        var dupSrcId = Guid.NewGuid();
        var dupTasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            using var s = _factory.Services.CreateScope();
            var engine = s.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            return await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"ConcDup-{tag}",
                "TestModule", "ConcDup", dupSrcId, null, "OnlyOnce", _factory.Clock.GetUtcNow(), adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 50m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 50m)
                ]));
        });
        var dupResults = await Task.WhenAll(dupTasks);
        Assert.Equal(1, dupResults.Count(r => r.Succeeded));
        Assert.Equal(3, dupResults.Count(r => !r.Succeeded));

        // 3. Concurrent sequence allocation => 6 unique JE-2026-NNNNNN numbers.
        var seqTasks = Enumerable.Range(0, 6).Select(async i =>
        {
            using var s = _factory.Services.CreateScope();
            var engine = s.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            return await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"ConcSeq-{tag}-{i}",
                "TestModule", "ConcSeq", Guid.NewGuid(), null, "SeqOp", _factory.Clock.GetUtcNow(), adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 10m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 10m)
                ]));
        });
        var seqResults = await Task.WhenAll(seqTasks);
        Assert.All(seqResults, r => Assert.True(r.Succeeded));
        Assert.Equal(6, seqResults.Select(r => r.EntryNumber).Distinct().Count());

        // 4. Transaction rollback leaves zero partial JE or sequence gap.
        var rolledBackSrcId = Guid.NewGuid();
        int seqBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var engine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            seqBefore = await db.JournalNumberSequences.AsNoTracking()
                .Where(s => s.FiscalYear == 2026).Select(s => s.LastNumber).SingleAsync();

            await using var tx = await db.Database.BeginTransactionAsync();
            var r = await engine.PostAsync(new JournalPostingRequest(
                TestDate, JournalEntryType.Automatic, $"Rollback-{tag}",
                "TestModule", "Rollback", rolledBackSrcId, null, "RbOp", _factory.Clock.GetUtcNow(), adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 77m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 77m)
                ]));
            Assert.True(r.Succeeded);
            await tx.RollbackAsync();
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == rolledBackSrcId));
            var seqAfter = await db.JournalNumberSequences.AsNoTracking()
                .Where(s => s.FiscalYear == 2026).Select(s => s.LastNumber).SingleAsync();
            Assert.Equal(seqBefore, seqAfter);
        }

        // 5. Posted JE immutability & AccountingPeriodAuditLog immutability.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var je = await db.JournalEntries.Include(e => e.Lines).SingleAsync(e => e.Id == je1Id);
            Assert.Throws<InvalidOperationException>(() => je.CancelDraft(_factory.Clock.GetUtcNow(), adminUserId));
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var je = await db.JournalEntries.SingleAsync(e => e.Id == je1Id);
            db.Entry(je).Property(e => e.Description).CurrentValue = "Tampered";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        // 6. Period close/reopen rules + audit log immutability.
        using (var scope = _factory.Services.CreateScope())
        {
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var periods = (await accounting.GetPeriodsAsync(2026)).Value!;
            var annual = periods.Single(p => !p.Month.HasValue);
            var feb = periods.Single(p => p.Month == 2);

            // Annual close blocked while months are open.
            var badAnnualClose = await accounting.ClosePeriodAsync(new ClosePeriodInput(annual.Id), adminUserId);
            Assert.False(badAnnualClose.Succeeded);

            // Close Feb -> posting into Feb blocked -> reopen Feb with reason -> audit logs immutable.
            Assert.True((await accounting.ClosePeriodAsync(new ClosePeriodInput(feb.Id, "Month end"), adminUserId)).Succeeded);
            var engine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            var closedPost = await engine.PostAsync(new JournalPostingRequest(
                new DateOnly(2026, 2, 15), JournalEntryType.Automatic, $"Closed-{tag}",
                "TestModule", "Closed", Guid.NewGuid(), null, "ClosedOp", _factory.Clock.GetUtcNow(), adminUserId,
                [
                    new(null, AccountingMappingKeys.CashOnHand, 5m, 0m),
                    new(null, AccountingMappingKeys.SalesRevenue, 0m, 5m)
                ]));
            Assert.Equal(PostingOutcome.PeriodClosed, closedPost.Outcome);

            Assert.True((await accounting.ReopenPeriodAsync(new ReopenPeriodInput(feb.Id, "ACC-001 test reopen"), adminUserId)).Succeeded);
            var logs = (await accounting.GetPeriodAuditLogsAsync(feb.Id)).Value!;
            Assert.Contains(logs, l => l.Action == PeriodAuditAction.Closed);
            Assert.Contains(logs, l => l.Action == PeriodAuditAction.Reopened && l.Reason == "ACC-001 test reopen");

            var trackedLog = await db.AccountingPeriodAuditLogs.FirstAsync(l => l.AccountingPeriodId == feb.Id);
            db.AccountingPeriodAuditLogs.Remove(trackedLog);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        // Manual journal draft -> edit -> post.
        using (var scope = _factory.Services.CreateScope())
        {
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cashId = await db.Accounts.Where(a => a.Code == "1110").Select(a => a.Id).SingleAsync();
            var expId = await db.Accounts.Where(a => a.Code == "5200").Select(a => a.Id).SingleAsync();

            var draft = await accounting.CreateManualJournalEntryDraftAsync(
                new CreateManualJournalEntryInput(TestDate, $"ManualDraft-{tag}",
                [
                    new(expId, 300m, 0m),
                    new(cashId, 0m, 300m)
                ]), adminUserId);
            Assert.True(draft.Succeeded, string.Join(";", draft.Errors?.Select(e => $"{e.Code}:{e.Message}") ?? []));
            var posted = await accounting.PostManualJournalEntryDraftAsync(draft.Value, adminUserId);
            Assert.True(posted.Succeeded);
            Assert.StartsWith("JE-2026-", posted.Value);
        }

        Assert.NotNull(je1Number);
    }

    [Acc001SqlServerFact]
    public async Task PurchasingIntegration_EndToEndCycleReconcilesAndRollsBackAtomically_ThenRestoresFlagsFalse()
    {
        var adminUserId = await EnsureSeededBaseAsync();
        var tag = Guid.NewGuid().ToString("N")[..6];

        // First verify integration-disabled behavior creates ZERO GL entries.
        using (var scope = _factory.Services.CreateScope())
        {
            var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
            Assert.False(settings.IsPurchasingIntegrationActive);

            var (_, variantId) = await CreateTestProductAsync(scope.ServiceProvider, tag + "off");
            var supId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"OffSup-{tag}"), adminUserId)).Value;
            var offInv = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(supId, TestDate, [new(variantId, 1m, 1m, 0m, 50m)]), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(offInv, adminUserId)).Outcome);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == offInv));
        }

        // Temporarily enable IsPurchasingIntegrationActive strictly inside this isolated test method and restore false in finally!
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE AccountingSettings SET IsPurchasingIntegrationActive = 1 WHERE Id = 1");
        }

        try
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            var (_, variantId) = await CreateTestProductAsync(scope.ServiceProvider, tag);
            var supId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"AccSup-{tag}"), adminUserId)).Value;

            // Draft invoice => ZERO GL effect.
            var invId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(
                    supId, TestDate,
                    [new(variantId, 10m, 10m, 0m, 100m)],
                    DiscountType: DiscountType.FixedAmount,
                    DiscountValue: 100m,
                    InitialPaidAmount: 400m,
                    InitialPaymentMethod: PaymentMethod.BankTransfer,
                    InitialPaymentReferenceNumber: $"BT-{tag}"),
                adminUserId)).Value;
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == invId));

            // Approve invoice => Recognition JE + Immediate 100% Allocation JE + Separate Initial Payment JE!
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(invId, adminUserId)).Outcome);

            var invJes = await db.JournalEntries.AsNoTracking()
                .Include(e => e.Lines)
                .Where(e => e.SourceModule == "Purchasing" && e.SourceDocumentType == "PurchaseInvoice" && e.SourceDocumentId == invId)
                .ToListAsync();
            Assert.Equal(2, invJes.Count);
            Assert.Contains(invJes, j => j.PostingKey == PurchasingPostingKeys.InvoiceApproval && j.DiscountPostingRole == DiscountPostingRole.Recognition);
            Assert.Contains(invJes, j => j.PostingKey == PurchasingPostingKeys.DiscountAllocation && j.DiscountPostingRole == DiscountPostingRole.Allocation);

            var initPay = await db.SupplierPayments.AsNoTracking().SingleAsync(p => p.PurchaseInvoiceId == invId);
            Assert.True(await db.JournalEntries.AsNoTracking().AnyAsync(j =>
                j.SourceModule == "Purchasing" && j.SourceDocumentType == "SupplierPayment" && j.SourceDocumentId == initPay.Id));

            // Record second payment (300 EGP) then void it => reversal on cancellation date!
            var pay2Id = (await purchasing.RecordSupplierPaymentAsync(
                new RecordSupplierPaymentInput(invId, 300m, TestDate, PaymentMethod.Cash), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.VoidSupplierPaymentAsync(
                new VoidSupplierPaymentInput(pay2Id, $"Void-{tag}"), adminUserId)).Outcome);
            var pay2Orig = await db.JournalEntries.AsNoTracking()
                .SingleAsync(j => j.SourceDocumentType == "SupplierPayment" && j.SourceDocumentId == pay2Id && !j.IsReversal);
            Assert.True(await db.JournalEntries.AsNoTracking()
                .AnyAsync(j => j.IsReversal && j.ReversalOfJournalEntryId == pay2Orig.Id));

            // Remaining payable on invId is 900 - 400 = 500.
            // Return 7 units (@100 gross, 70 discount, 630 net) => 500 reduces AP + 130 SupplierCreditEntry!
            var invDetail = (await purchasing.GetInvoiceAsync(invId)).Value!;
            var origLineId = invDetail.Lines.Single().Id;
            var ret1Id = (await purchasing.CreatePurchaseReturnDraftAsync(
                new CreatePurchaseReturnInput(invId, TestDate, $"Ret1-{tag}", [new(origLineId, 7m)]), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(ret1Id, adminUserId)).Outcome);

            var ret1Jes = await db.JournalEntries.AsNoTracking()
                .Include(e => e.Lines)
                .Where(e => e.SourceModule == "Purchasing" && e.SourceDocumentType == "PurchaseReturn" && e.SourceDocumentId == ret1Id)
                .ToListAsync();
            Assert.Equal(2, ret1Jes.Count);
            Assert.Contains(ret1Jes, j => j.PostingKey == PurchasingPostingKeys.ReturnApproval && j.DiscountPostingRole == DiscountPostingRole.Reversal);
            Assert.Contains(ret1Jes, j => j.PostingKey == PurchasingPostingKeys.ReturnDiscountAllocationReversal && j.DiscountPostingRole == DiscountPostingRole.Allocation);

            var creditBal = (await purchasing.GetSupplierCreditBalanceAsync(supId)).Value;
            Assert.Equal(130m, creditBal);

            // Refund 50 EGP in Cash (distinct from payable reduction!) + Settle 80 EGP on a new invoice.
            var refundRes = await purchasing.RecordSupplierRefundAsync(
                new RecordSupplierRefundInput(supId, 50m, TestDate, PaymentMethod.Cash, ret1Id, Notes: $"CashRef-{tag}"), adminUserId);
            Assert.Equal(PurchasingOutcome.Succeeded, refundRes.Outcome);

            var inv2Id = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(supId, TestDate, [new(variantId, 2m, 2m, 0m, 100m)]), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(inv2Id, adminUserId)).Outcome);

            var settleRes = await purchasing.SettleSupplierCreditAsync(
                new SettleSupplierCreditInput(inv2Id, 80m, TestDate, $"Settle-{tag}"), adminUserId);
            Assert.Equal(PurchasingOutcome.Succeeded, settleRes.Outcome);
            Assert.Equal(0m, (await purchasing.GetSupplierCreditBalanceAsync(supId)).Value);

            // Verify Purchase Discount Report (Recognition 100 - Reversal 70 = 30; Allocation excluded!).
            var discReport = (await accounting.GetPurchaseDiscountReportAsync(
                new PurchaseDiscountReportCriteria(TestDate, TestDate))).Value!;
            Assert.True(discReport.GrossDiscountsRecognized >= 100m);
            Assert.True(discReport.DiscountsReversedOnReturns >= 70m);
            Assert.Equal(discReport.GrossDiscountsRecognized - discReport.DiscountsReversedOnReturns, discReport.NetDiscountsRecognized);

            // Partial & multiple returns with penny residual absorption (3 x 333.33 = 999.99 gross; 100.00 discount -> 33.33, 33.33, 33.34).
            var (_, resVarId) = await CreateTestProductAsync(scope.ServiceProvider, tag + "res");
            var resInvId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(
                    supId, TestDate, [new(resVarId, 3m, 3m, 0m, 333.33m)],
                    DiscountType: DiscountType.FixedAmount, DiscountValue: 100m),
                adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(resInvId, adminUserId)).Outcome);
            var resLineId = (await purchasing.GetInvoiceAsync(resInvId)).Value!.Lines.Single().Id;

            decimal[] expectedDiscounts = [33.33m, 33.33m, 33.34m];
            decimal[] expectedNets = [300.00m, 300.00m, 299.99m];
            for (var rIdx = 0; rIdx < 3; rIdx++)
            {
                var rrId = (await purchasing.CreatePurchaseReturnDraftAsync(
                    new CreatePurchaseReturnInput(resInvId, TestDate, $"ResRet-{rIdx}-{tag}", [new(resLineId, 1m)]), adminUserId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(rrId, adminUserId)).Outcome);
                var rrLine = await db.PurchaseReturnLines.AsNoTracking().SingleAsync(l => l.PurchaseReturnId == rrId);
                Assert.Equal(expectedDiscounts[rIdx], rrLine.ProratedDiscountAmount);
                Assert.Equal(expectedNets[rIdx], rrLine.ReturnAmount);
            }

            // Mixed-cost ACC-OQ-09 example (existing 10 x 80 + new 10 x 100 less 100 discount = 90 net; return 2 => 180 net, zero PPV).
            var (_, mixVarId) = await CreateTestProductAsync(scope.ServiceProvider, tag + "mix");
            var mixInv1 = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(supId, TestDate, [new(mixVarId, 10m, 10m, 0m, 80m)]), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(mixInv1, adminUserId)).Outcome);
            var mixInv2 = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(supId, TestDate, [new(mixVarId, 10m, 10m, 0m, 100m)],
                    DiscountType: DiscountType.FixedAmount, DiscountValue: 100m), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(mixInv2, adminUserId)).Outcome);
            var mixLine2Id = (await purchasing.GetInvoiceAsync(mixInv2)).Value!.Lines.Single().Id;
            var mixRetId = (await purchasing.CreatePurchaseReturnDraftAsync(
                new CreatePurchaseReturnInput(mixInv2, TestDate, $"MixRet-{tag}", [new(mixLine2Id, 2m)]), adminUserId)).Value;
            Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(mixRetId, adminUserId)).Outcome);
            var mixRetLine = await db.PurchaseReturnLines.AsNoTracking().SingleAsync(l => l.PurchaseReturnId == mixRetId);
            Assert.Equal(200m, mixRetLine.GrossReturnAmount);
            Assert.Equal(20m, mixRetLine.ProratedDiscountAmount);
            Assert.Equal(180m, mixRetLine.ReturnAmount);

            // Atomic rollback on closed period failure when approving a Purchase Invoice!
            var march = (await accounting.GetPeriodsAsync(2026)).Value!.Single(p => p.Month == 3);
            Assert.True((await accounting.ClosePeriodAsync(new ClosePeriodInput(march.Id), adminUserId)).Succeeded);
            var rbInvId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                new CreatePurchaseInvoiceInput(supId, new DateOnly(2026, 3, 15), [new(variantId, 1m, 1m, 0m, 50m)]), adminUserId)).Value;
            var rbApprove = await purchasing.ApprovePurchaseInvoiceAsync(rbInvId, adminUserId);
            Assert.NotEqual(PurchasingOutcome.Succeeded, rbApprove.Outcome);

            db.ChangeTracker.Clear();
            Assert.Equal(PurchaseInvoiceStatus.Draft, (await db.PurchaseInvoices.AsNoTracking().SingleAsync(i => i.Id == rbInvId)).Status);
            Assert.False(await db.StockMovements.AsNoTracking().AnyAsync(m => m.PurchaseInvoiceId == rbInvId));
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(j => j.SourceDocumentId == rbInvId));
            Assert.True((await accounting.ReopenPeriodAsync(new ReopenPeriodInput(march.Id, "Restore after rollback test"), adminUserId)).Succeeded);
        }
        finally
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE AccountingSettings SET IsPurchasingIntegrationActive = 0, IsSalesIntegrationActive = 0, IsInventoryIntegrationActive = 0 WHERE Id = 1");
        }

        // Assert ALL 3 flags are strictly FALSE afterward.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
            Assert.False(settings.IsPurchasingIntegrationActive);
            Assert.False(settings.IsSalesIntegrationActive);
            Assert.False(settings.IsInventoryIntegrationActive);
        }
    }

    [Acc001SqlServerFact]
    public async Task OpeningBalances_PostsOncePreventsDuplicatesAndReconcilesAtCutover()
    {
        var adminUserId = await EnsureSeededBaseAsync();
        using var scope = _factory.Services.CreateScope();
        var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        // Set cutover date to 2026-01-01 (explicit, no backfill).
        Assert.True((await accounting.SetCutoverDateAsync(new SetCutoverDateInput(TestCutover), adminUserId)).Succeeded);

        var existingCount = await db.OpeningBalanceRecords.AsNoTracking().CountAsync();
        if (existingCount == 0)
        {
            var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
            var supRef = (await purchasing.CreateSupplierAsync(
                new CreateSupplierInput($"OB-Supplier-{Guid.NewGuid():N}"[..24]),
                adminUserId)).Value;
            var lines = new AccountingOpeningBalanceLineInput[]
            {
                new(null, AccountingMappingKeys.CashOnHand, 5000m, 0m, OpeningBalanceSubledgerType.GeneralLedger),
                new(null, AccountingMappingKeys.AccountsPayable, 0m, 2000m, OpeningBalanceSubledgerType.Supplier, supRef),
                new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 3000m, OpeningBalanceSubledgerType.GeneralLedger)
            };

            var first = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(TestCutover, "ACC-001 Cutover Opening Balances", lines),
                adminUserId);
            Assert.True(first.Succeeded, string.Join(";", first.Errors?.Select(e => $"{e.Code}:{e.Message}") ?? []));

            // Repeat attempt for same cutover / subledger reference must fail (no duplicate opening balances).
            var dup = await accounting.PostOpeningBalancesAsync(
                new PostOpeningBalancesInput(TestCutover, "Duplicate Opening Balances", lines),
                adminUserId);
            Assert.False(dup.Succeeded);
        }

        var records = (await accounting.GetOpeningBalanceRecordsAsync()).Value!;
        Assert.NotEmpty(records);
        Assert.All(records, r => Assert.Equal(TestCutover, r.CutoverDate));
    }

    [Acc001SqlServerFact]
    public async Task AllPersistedJournalEntriesBalanceAndHaveUniqueSequentialNumbers()
    {
        await EnsureSeededBaseAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var posted = await db.JournalEntries.AsNoTracking()
            .Include(e => e.Lines)
            .Where(e => e.Status == JournalEntryStatus.Posted)
            .ToListAsync();

        Assert.All(posted, je =>
        {
            Assert.False(string.IsNullOrWhiteSpace(je.EntryNumber));
            Assert.Equal(je.TotalDebit, je.TotalCredit);
            Assert.Equal(je.TotalDebit, je.Lines.Sum(l => l.Debit));
            Assert.Equal(je.TotalCredit, je.Lines.Sum(l => l.Credit));
            if (je.EntryType == JournalEntryType.Automatic)
            {
                Assert.NotNull(je.SourceDocumentId);
                Assert.False(string.IsNullOrWhiteSpace(je.PostingKey));
            }
        });

        // No duplicate EntryNumbers.
        Assert.Equal(posted.Count, posted.Select(j => j.EntryNumber).Distinct(StringComparer.Ordinal).Count());

        // Account 5110 clearing balance check: sum of debits == sum of credits across Recognition+Allocation+Reversal+AllocationRev.
        var acc5110Id = await db.Accounts.Where(a => a.Code == "5110").Select(a => a.Id).SingleAsync();
        var lines5110 = posted.SelectMany(j => j.Lines).Where(l => l.AccountId == acc5110Id).ToList();
        Assert.Equal(lines5110.Sum(l => l.Debit), lines5110.Sum(l => l.Credit));

        // Reconciliation check via AccountingUseCases.
        var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
        var recon = (await accounting.GetSubledgerReconciliationAsync(TestDate)).Value!;
        Assert.NotEmpty(recon.Items);
        var tb = (await accounting.GetTrialBalanceAsync(new TrialBalanceCriteria(TestCutover, TestDate))).Value!;
        Assert.True(tb.IsBalanced);
    }

    private async Task<string> EnsureSeededAdminAndWarehouseAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByNameAsync("acc001-admin");
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = "acc001-admin",
                Email = "acc001-admin@test.local",
                IsActive = true
            };
            var res = await userManager.CreateAsync(admin, "StrongPass123!");
            Assert.True(res.Succeeded);
            await userManager.AddToRoleAsync(admin, "Admin");
        }

        if (!await db.Warehouses.AnyAsync(w => w.IsDefault && w.IsActive))
        {
            db.Warehouses.Add(Warehouse.Create("MAIN", "Main Warehouse", isDefault: true, isActive: true));
            await db.SaveChangesAsync();
        }

        return admin.Id;
    }

    private async Task<string> EnsureSeededBaseAsync()
    {
        var adminId = await EnsureSeededAdminAndWarehouseAsync();
        using var scope = _factory.Services.CreateScope();
        var provisioner = scope.ServiceProvider.GetRequiredService<IAccountingSeedProvisioner>();
        await provisioner.ProvisionAsync(adminId);
        return adminId;
    }

    private static async Task<(Guid ProductId, Guid VariantId)> CreateTestProductAsync(IServiceProvider services, string tag)
    {
        var catalog = services.GetRequiredService<ICatalogUseCases>();
        var cat = await catalog.CreateCategoryAsync($"AccCat-{tag}");
        Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);
        var prod = await catalog.CreateProductAsync(new CreateProductInput(
            $"AccProd-{tag}", cat.Value, null, null,
            [new CreateVariantInput($"ACC-SKU-{tag}", 200m, null, "M", "Blue")]));
        Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
        var detail = (await catalog.GetProductAsync(prod.Value)).Value!;
        return (detail.Id, detail.Variants.Single().Id);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Could not locate __RequestVerificationToken in HTML.");
        return match.Groups[1].Value;
    }
}
