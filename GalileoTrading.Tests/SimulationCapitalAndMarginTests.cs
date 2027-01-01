using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class SimulationCapitalAndMarginTests
{
    [Fact]
    public async Task BacktestAccountContextLoader_UsesFreshRefreshResultRatherThanStaleSummary()
    {
        var stale = new AccountSummary
        {
            AccountId = 42,
            DepositCurrency = "EUR",
            Balance = 1000m,
            BalanceIsAvailable = true,
            UsedMargin = 900m,
            UsedMarginIsAvailable = true
        };
        var refreshed = new AccountSummary
        {
            AccountId = 42,
            DepositCurrency = "EUR",
            Balance = 1200m,
            BalanceIsAvailable = true,
            UsedMargin = 475m,
            UsedMarginIsAvailable = true
        };
        int refreshCalls = 0;

        var context = await BacktestAccountContextLoader.LoadAsync(() =>
        {
            refreshCalls++;
            return Task.FromResult<AccountSummary?>(refreshed);
        });

        Assert.Equal(1, refreshCalls);
        Assert.NotSame(stale, context?.Account);
        Assert.Same(refreshed, context?.Account);
        Assert.Equal(725m, context?.Capital.Amount);
    }

    [Fact]
    public async Task BacktestAccountContextLoader_ReturnsNoContextWhenRefreshIsUnavailable()
    {
        var context = await BacktestAccountContextLoader.LoadAsync(
            () => Task.FromResult<AccountSummary?>(null));

        Assert.Null(context);
    }

    [Fact]
    public async Task BacktestAccountContextLoader_RejectsIncompleteFreshAccountData()
    {
        var incomplete = new AccountSummary
        {
            AccountId = 42,
            DepositCurrency = "EUR",
            Balance = 1200m,
            BalanceIsAvailable = true,
            UsedMargin = 0m,
            UsedMarginIsAvailable = false
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BacktestAccountContextLoader.LoadAsync(() => Task.FromResult<AccountSummary?>(incomplete)));

        Assert.Contains("UsedMargin nelze bezpečně ověřit", exception.Message);
    }

    [Fact]
    public async Task BacktestAccountContextLoader_PropagatesRefreshApiFailure()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BacktestAccountContextLoader.LoadAsync(() =>
                Task.FromException<AccountSummary?>(new InvalidOperationException("API offline"))));

        Assert.Equal("API offline", exception.Message);
    }

    [Fact]
    public void Resolve_UsesReportedFreeMarginWhenAvailable()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 1200m,
            BalanceIsAvailable = true,
            UsedMargin = 400m,
            UsedMarginIsAvailable = true,
            FreeMargin = 650m,
            Equity = 1100m
        };

        var capital = SimulationCapitalResolver.Resolve(account);

        Assert.Equal(650m, capital.Amount);
        Assert.Equal("Skutečná FreeMargin vrácená cTraderem", capital.Source);
        Assert.False(capital.IsEstimatedFreeMargin);
        Assert.Equal(1200m, capital.Balance);
        Assert.Equal(400m, capital.UsedMargin);
        Assert.Equal(1100m, capital.Equity);
        Assert.Equal(650m, capital.ReportedFreeMargin);
    }

    [Fact]
    public void Resolve_PreservesDerivedFreeMarginAsEstimatedAndCarriesUnrealizedPnl()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 1_000m,
            BalanceIsAvailable = true,
            UsedMargin = 300m,
            UsedMarginIsAvailable = true,
            Equity = 1_125m,
            FreeMargin = 825m,
            FreeMarginIsEstimated = true,
            FreeMarginSource = "Odvozeno: Equity − UsedMargin",
            GrossUnrealizedPnl = 130m,
            NetUnrealizedPnl = 125m,
            UnrealizedPnlIsAvailable = true,
            UnrealizedPnlStatus = "Loaded",
            OpenPositionCount = 1
        };

        SimulationCapitalSelection capital = SimulationCapitalResolver.Resolve(account);

        Assert.Equal(825m, capital.Amount);
        Assert.True(capital.IsEstimatedFreeMargin);
        Assert.Null(capital.ReportedFreeMargin);
        Assert.Equal(130m, capital.GrossUnrealizedPnl);
        Assert.Equal(125m, capital.NetUnrealizedPnl);
        Assert.True(capital.UnrealizedPnlIsAvailable);
        Assert.Equal("Loaded", capital.UnrealizedPnlStatus);
    }

    [Fact]
    public void Resolve_RejectsBalanceMinusMarginWhenOpenPositionPnlIsUnavailable()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 1_000m,
            BalanceIsAvailable = true,
            UsedMargin = 300m,
            UsedMarginIsAvailable = true,
            OpenPositionCount = 1,
            UnrealizedPnlIsAvailable = false
        };

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => SimulationCapitalResolver.Resolve(account));

        Assert.Contains("Nerealizovaný P/L", exception.Message);
        Assert.Contains("ignoroval otevřený P/L", exception.Message);
    }

    [Fact]
    public void Resolve_EstimatesFreeMarginAsBalanceMinusUsedMarginWhenApiOmitsIt()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 1200m,
            BalanceIsAvailable = true,
            UsedMargin = 475m,
            UsedMarginIsAvailable = true,
            FreeMargin = null,
            Equity = null
        };

        var capital = SimulationCapitalResolver.Resolve(account);

        Assert.Equal(725m, capital.Amount);
        Assert.Contains("Balance − UsedMargin", capital.Source);
        Assert.True(capital.IsEstimatedFreeMargin);
        Assert.Null(capital.ReportedFreeMargin);
        Assert.Null(capital.Equity);
    }

    [Fact]
    public void Resolve_RejectsMissingUsedMarginInsteadOfSubstitutingBalance()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 1200m,
            BalanceIsAvailable = true,
            UsedMargin = 0m,
            UsedMarginIsAvailable = false,
            FreeMargin = null
        };

        var exception = Assert.Throws<InvalidOperationException>(() => SimulationCapitalResolver.Resolve(account));

        Assert.Contains("UsedMargin nelze bezpečně ověřit", exception.Message);
        Assert.DoesNotContain("10 000", exception.Message);
    }

    [Fact]
    public void Resolve_RejectsNonPositiveBalanceMinusUsedMarginWithArithmetic()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 300m,
            BalanceIsAvailable = true,
            UsedMargin = 350m,
            UsedMarginIsAvailable = true,
            FreeMargin = null
        };

        var exception = Assert.Throws<InvalidOperationException>(() => SimulationCapitalResolver.Resolve(account));

        Assert.Contains("Balance − UsedMargin", exception.Message);
        Assert.Contains("= -50", exception.Message);
    }

    [Fact]
    public void Resolve_RejectsNonPositiveReportedFreeMarginRatherThanFallingBack()
    {
        var account = new AccountSummary
        {
            DepositCurrency = "EUR",
            Balance = 5000m,
            BalanceIsAvailable = true,
            UsedMargin = 0m,
            UsedMarginIsAvailable = true,
            FreeMargin = 0m
        };

        var exception = Assert.Throws<InvalidOperationException>(() => SimulationCapitalResolver.Resolve(account));

        Assert.Contains("volná marže 0,00 EUR", exception.Message);
        Assert.Contains("EUR", exception.Message);
    }

    [Fact]
    public void AssessMinimumVolume_DistinguishesMissingExpectedMarginFromInsufficientCapital()
    {
        var missing = ExpectedMarginDiagnostics.AssessMinimumVolume(100, 100m, "EUR",
            [ExpectedMargin.FromProtocol(200, 1_000, 1_200, 2)]);
        var insufficient = ExpectedMarginDiagnostics.AssessMinimumVolume(100, 100m, "EUR",
            [ExpectedMargin.FromProtocol(100, 9_500, 11_000, 2)]);

        Assert.Equal(MinimumMarginAssessmentStatus.MissingExpectedMargin, missing.Status);
        Assert.Null(missing.AppliedMargin);
        Assert.Contains("nelze potvrdit", missing.Message);
        Assert.Equal(MinimumMarginAssessmentStatus.InsufficientCapital, insufficient.Status);
        Assert.Equal(110m, insufficient.AppliedMargin);
        Assert.Equal(10m, insufficient.CapitalDifference);
        Assert.Contains("BUY", insufficient.Message);
        Assert.Contains("SELL", insufficient.Message);
    }

    [Fact]
    public void AssessMinimumVolume_UsesConservativeSideMarginAndRejectsInvalidResponse()
    {
        var sellHigher = ExpectedMarginDiagnostics.AssessMinimumVolume(100, 110m, "EUR",
            [ExpectedMargin.FromProtocol(100, 10_000, 11_000, 2)]);
        var buyHigher = ExpectedMarginDiagnostics.AssessMinimumVolume(100, 110m, "EUR",
            [ExpectedMargin.FromProtocol(100, 11_000, 10_000, 2)]);
        var invalid = ExpectedMarginDiagnostics.AssessMinimumVolume(100, 110m, "EUR",
            [ExpectedMargin.FromProtocol(100, 0, 10_000, 2)]);

        Assert.Equal(MinimumMarginAssessmentStatus.Affordable, sellHigher.Status);
        Assert.Equal(110m, sellHigher.AppliedMargin);
        Assert.Equal(MinimumMarginAssessmentStatus.Affordable, buyHigher.Status);
        Assert.Equal(110m, buyHigher.AppliedMargin);
        Assert.Equal(MinimumMarginAssessmentStatus.InvalidExpectedMargin, invalid.Status);
        Assert.Contains("je neplatná", invalid.Message);
    }

    [Fact]
    public void Resolve_RejectsMissingAccountOrCurrency()
    {
        Assert.Contains("údaje obchodního účtu nejsou dostupné",
            Assert.Throws<InvalidOperationException>(() => SimulationCapitalResolver.Resolve(null)).Message,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("měnu depozitního účtu",
            Assert.Throws<InvalidOperationException>(() => SimulationCapitalResolver.Resolve(new AccountSummary())).Message);
    }
}
