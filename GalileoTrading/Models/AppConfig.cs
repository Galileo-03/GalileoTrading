namespace GalileoTrading.Models;

public sealed class AppConfig
{
    public string ClientId { get; set; } = "";
    public string ProtectedClientSecret { get; set; } = "";
    public string RedirectUri { get; set; } = "http://127.0.0.1:43821/";
    public string ProtectedRefreshToken { get; set; } = "";
    public bool GlobalAutoTradingEnabled { get; set; }
    public List<InstrumentConfig> Instruments { get; set; } = new();
}

public sealed class CandleRow
{
    public DateTime TimeUtc { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public long TickVolume { get; set; }
}

public sealed class InstrumentConfig
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public bool Watch { get; set; }
    public bool AutoTrading { get; set; }
    public decimal MarginEur { get; set; } = 100m;
    public decimal StopLossEur { get; set; } = 5m;
    public decimal TakeProfitEur { get; set; } = 10m;
}
