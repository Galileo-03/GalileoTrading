using GalileoTrading.Models;

namespace GalileoTrading.Services;

public enum MinimumMarginAssessmentStatus
{
    MissingExpectedMargin,
    InvalidExpectedMargin,
    InsufficientCapital,
    Affordable
}

public sealed record MinimumMarginAssessment(
    MinimumMarginAssessmentStatus Status,
    ExpectedMargin? ExpectedMargin,
    decimal? AppliedMargin,
    decimal? CapitalDifference,
    string Message);

public static class ExpectedMarginDiagnostics
{
    public static MinimumMarginAssessment AssessMinimumVolume(
        long minimumVolume,
        decimal availableCapital,
        string accountCurrency,
        IEnumerable<ExpectedMargin> estimates)
    {
        ArgumentNullException.ThrowIfNull(estimates);
        if (minimumVolume <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumVolume));
        if (availableCapital < 0m)
            throw new ArgumentOutOfRangeException(nameof(availableCapital));
        if (string.IsNullOrWhiteSpace(accountCurrency))
            throw new ArgumentException("Měna účtu není dostupná.", nameof(accountCurrency));

        ExpectedMargin? estimate = estimates.FirstOrDefault(item => item.Volume == minimumVolume);
        if (estimate is null)
            return new MinimumMarginAssessment(MinimumMarginAssessmentStatus.MissingExpectedMargin,
                null, null, null,
                $"cTrader nevrátil ExpectedMargin pro minimální API objem {minimumVolume}; dostatečnost kapitálu nelze potvrdit.");

        decimal appliedMargin = Math.Max(estimate.BuyMargin, estimate.SellMargin);
        if (estimate.BuyMargin <= 0m || estimate.SellMargin <= 0m)
            return new MinimumMarginAssessment(MinimumMarginAssessmentStatus.InvalidExpectedMargin,
                estimate, appliedMargin, null,
                $"ExpectedMargin pro minimální objem {minimumVolume} je neplatná (BUY {estimate.BuyMargin:N2}, SELL {estimate.SellMargin:N2} {accountCurrency}).");

        if (appliedMargin > availableCapital)
        {
            decimal difference = appliedMargin - availableCapital;
            return new MinimumMarginAssessment(MinimumMarginAssessmentStatus.InsufficientCapital,
                estimate, appliedMargin, difference,
                $"Minimální platná šarže ({minimumVolume} API units) vyžaduje konzervativní marži {appliedMargin:N2} {accountCurrency} " +
                $"(BUY {estimate.BuyMargin:N2}, SELL {estimate.SellMargin:N2}), ale kapitál simulace je {availableCapital:N2} {accountCurrency}; chybí {difference:N2} {accountCurrency}.");
        }

        return new MinimumMarginAssessment(MinimumMarginAssessmentStatus.Affordable,
            estimate, appliedMargin, 0m,
            $"Minimální objem {minimumVolume} je dostupný při konzervativní marži {appliedMargin:N2} {accountCurrency}.");
    }
}
