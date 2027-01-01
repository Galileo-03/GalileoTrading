using System.Globalization;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record OpenPositionQuoteUpdate(long PositionId, string PriceText, DateTimeOffset ReceivedAtUtc);

public static class OpenPositionQuoteFormatter
{
    public const string MissingPriceText = "Čekám na kotaci";

    public static IReadOnlyList<OpenPositionQuoteUpdate> CreateUpdates(
        long symbolId,
        IReadOnlyList<OpenPosition> positions,
        SpotQuote quote,
        int priceDigits,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(quote);
        if (priceDigits is < 0 or > 28)
            throw new ArgumentOutOfRangeException(nameof(priceDigits));

        culture ??= CultureInfo.CurrentCulture;
        return positions
            .Where(position => position.SymbolId == symbolId)
            .Select(position =>
            {
                decimal? closingPrice = position.Side.ToUpperInvariant() switch
                {
                    "BUY" => quote.Bid,
                    "SELL" => quote.Ask,
                    _ => throw new InvalidDataException($"Neznámá strana pozice {position.PositionId}: '{position.Side}'.")
                };
                string formattedPrice = closingPrice.HasValue
                    ? closingPrice.Value.ToString($"N{priceDigits}", culture)
                    : MissingPriceText;
                return new OpenPositionQuoteUpdate(position.PositionId, formattedPrice, quote.ReceivedAtUtc);
            })
            .ToArray();
    }
}
