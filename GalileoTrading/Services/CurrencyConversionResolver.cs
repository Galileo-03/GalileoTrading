using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record CurrencyConversionSymbol(InstrumentCatalogItem Instrument, bool Inverse);

public static class CurrencyConversionResolver
{
    public static CurrencyConversionSymbol? ResolveQuoteToAccount(
        string quoteCurrency,
        string accountCurrency,
        IEnumerable<InstrumentCatalogItem> symbols)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        if (string.IsNullOrWhiteSpace(quoteCurrency) || string.IsNullOrWhiteSpace(accountCurrency))
            throw new ArgumentException("Měna kotace i měna účtu musí být dostupné.");

        string source = quoteCurrency.Trim();
        string target = accountCurrency.Trim();
        if (source.Equals(target, StringComparison.OrdinalIgnoreCase))
            return null;

        var availableSymbols = symbols.Where(symbol =>
                !string.IsNullOrWhiteSpace(symbol.BaseAssetCode) &&
                !string.IsNullOrWhiteSpace(symbol.QuoteAssetCode))
            .OrderBy(symbol => symbol.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(symbol => symbol.Id)
            .ToArray();

        var direct = availableSymbols.FirstOrDefault(symbol =>
            symbol.BaseAssetCode.Equals(source, StringComparison.OrdinalIgnoreCase) &&
            symbol.QuoteAssetCode.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (direct is not null)
            return new CurrencyConversionSymbol(direct, Inverse: false);

        var inverse = availableSymbols.FirstOrDefault(symbol =>
            symbol.BaseAssetCode.Equals(target, StringComparison.OrdinalIgnoreCase) &&
            symbol.QuoteAssetCode.Equals(source, StringComparison.OrdinalIgnoreCase));
        return inverse is null ? null : new CurrencyConversionSymbol(inverse, Inverse: true);
    }
}
