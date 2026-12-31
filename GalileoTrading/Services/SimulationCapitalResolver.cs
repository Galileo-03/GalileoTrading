using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record BacktestAccountContext(AccountSummary Account, SimulationCapitalSelection Capital);

public static class BacktestAccountContextLoader
{
    public static async Task<BacktestAccountContext?> LoadAsync(
        Func<Task<AccountSummary?>> refreshCurrentAccountAsync)
    {
        ArgumentNullException.ThrowIfNull(refreshCurrentAccountAsync);
        AccountSummary? account = await refreshCurrentAccountAsync();
        return account is null
            ? null
            : new BacktestAccountContext(account, SimulationCapitalResolver.Resolve(account));
    }
}

public static class SimulationCapitalResolver
{
    public static SimulationCapitalSelection Resolve(AccountSummary? account)
    {
        if (account is null)
            throw new InvalidOperationException("Údaje obchodního účtu nejsou dostupné; kapitál simulace nelze bezpečně určit.");
        if (string.IsNullOrWhiteSpace(account.DepositCurrency))
            throw new InvalidOperationException("cTrader neposkytl měnu depozitního účtu; kapitál simulace nelze určit.");

        if (account.FreeMargin.HasValue)
        {
            if (account.FreeMargin.Value <= 0m)
                throw new InvalidOperationException(
                    $"cTrader vrátil skutečnou volnou marži {account.FreeMargin.Value:N2} {account.DepositCurrency}; simulace vyžaduje kladný kapitál.");

            return new SimulationCapitalSelection(account.FreeMargin.Value, account.DepositCurrency,
                "Skutečná FreeMargin vrácená cTraderem", false,
                account.BalanceIsAvailable ? account.Balance : null, account.BalanceIsAvailable,
                account.UsedMarginIsAvailable ? account.UsedMargin : null,
                account.UsedMarginIsAvailable, account.UsedMarginSource,
                account.Equity, account.FreeMargin);
        }

        if (!account.BalanceIsAvailable || account.Balance <= 0m)
            throw new InvalidOperationException(
                $"cTrader neposkytl kladný Balance ({account.Balance:N2} {account.DepositCurrency}) a FreeMargin není dostupná.");
        if (!account.UsedMarginIsAvailable || account.UsedMargin < 0m)
            throw new InvalidOperationException(
                $"FreeMargin není dostupná a UsedMargin nelze bezpečně ověřit (hodnota {account.UsedMargin:N2} {account.DepositCurrency}); Balance nelze použít jako náhradu volné marže.");

        decimal estimatedFreeMargin = account.Balance - account.UsedMargin;
        if (estimatedFreeMargin <= 0m)
            throw new InvalidOperationException(
                $"Odhad volné marže Balance − UsedMargin = {account.Balance:N2} − {account.UsedMargin:N2} = {estimatedFreeMargin:N2} {account.DepositCurrency}; simulace vyžaduje kladný kapitál.");

        return new SimulationCapitalSelection(estimatedFreeMargin, account.DepositCurrency,
            "Odhadovaná FreeMargin = Balance − UsedMargin (cTrader FreeMargin neposkytl)", true,
            account.Balance, account.BalanceIsAvailable, account.UsedMargin, account.UsedMarginIsAvailable,
            account.UsedMarginSource,
            account.Equity, account.FreeMargin);
    }
}