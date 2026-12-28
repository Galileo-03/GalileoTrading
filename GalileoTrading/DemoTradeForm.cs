using System.Globalization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public sealed partial class DemoTradeForm : Form
{
    private CTraderApi? _api;
    private InstrumentConfig? _instrument;
    private Action<string>? _log;
    private Action? _persist;
    private IDisposable? _spotSubscription;
    private decimal? _bid;
    private decimal? _ask;
    private DateTimeOffset _lastQuoteAtUtc;
    private bool _closing;
    private bool _sendingOrder;
    private bool _orderPlaced;
    private bool _volumeMetadataValid;
    private bool _orderOutcomeUnknown;

    public DemoTradeForm()
    {
        InitializeComponent();
    }

    public DemoTradeForm(CTraderApi api, InstrumentConfig instrument, Action<string> log, Action persist) : this()
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _persist = persist ?? throw new ArgumentNullException(nameof(persist));
        Text = $"Demo obchod - {instrument.Code}";
        lblInstrument.Text = $"{instrument.Code} — {instrument.Name}";
        InitializeVolumeControl();
        nudLots.ValueChanged += nudLots_ValueChanged;
    }

    private async void btnBuy_Click(object? sender, EventArgs e) => await PlaceOrderAsync(buy: true);

    private async void btnSell_Click(object? sender, EventArgs e) => await PlaceOrderAsync(buy: false);

    private void DemoTradeForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_sendingOrder)
        {
            e.Cancel = true;
            return;
        }
        _closing = true;
    }

    private void InitializeVolumeControl()
    {
        var instrument = _instrument;
        if (instrument is null || instrument.LotSize <= 0 || instrument.MinVolume <= 0 ||
            instrument.MaxVolume < instrument.MinVolume || instrument.StepVolume <= 0)
        {
            nudLots.Enabled = false;
            btnBuy.Enabled = false;
            btnSell.Enabled = false;
            return;
        }

        long alignedMaxVolume = instrument.MinVolume +
            (instrument.MaxVolume - instrument.MinVolume) / instrument.StepVolume * instrument.StepVolume;
        decimal minLots = instrument.MinVolume / (decimal)instrument.LotSize;
        decimal maxLots = alignedMaxVolume / (decimal)instrument.LotSize;
        decimal stepLots = instrument.StepVolume / (decimal)instrument.LotSize;
        if (minLots <= 0m || maxLots < minLots || stepLots <= 0m ||
            minLots * instrument.LotSize != instrument.MinVolume ||
            maxLots * instrument.LotSize != alignedMaxVolume ||
            stepLots * instrument.LotSize != instrument.StepVolume)
        {
            nudLots.Enabled = false;
            btnBuy.Enabled = false;
            btnSell.Enabled = false;
            return;
        }

        nudLots.DecimalPlaces = Math.Max(GetDecimalPlaces(minLots),
            Math.Max(GetDecimalPlaces(maxLots), GetDecimalPlaces(stepLots)));
        nudLots.Maximum = maxLots;
        nudLots.Minimum = minLots;
        nudLots.Increment = stepLots;
        decimal preferredLots = instrument.PreferredTradeLots ?? minLots;
        decimal rawPreferredVolume = preferredLots * instrument.LotSize;
        nudLots.Value = rawPreferredVolume == decimal.Truncate(rawPreferredVolume) &&
            rawPreferredVolume >= instrument.MinVolume && rawPreferredVolume <= alignedMaxVolume &&
            (decimal.ToInt64(rawPreferredVolume) - instrument.MinVolume) % instrument.StepVolume == 0
                ? preferredLots
                : minLots;
        _volumeMetadataValid = true;
        lblMinLots.Text = minLots.ToString("G29", CultureInfo.CurrentCulture);
        lblMaxLots.Text = maxLots.ToString("G29", CultureInfo.CurrentCulture);
        lblStepLots.Text = stepLots.ToString("G29", CultureInfo.CurrentCulture);
    }

    private static int GetDecimalPlaces(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;

    private void nudLots_ValueChanged(object? sender, EventArgs e)
    {
        if (_instrument is null || !_volumeMetadataValid)
            return;
        _instrument.PreferredTradeLots = nudLots.Value;
        _persist?.Invoke();
    }

    private async void DemoTradeForm_Shown(object? sender, EventArgs e)
    {
        var api = _api;
        var instrument = _instrument;
        if (api is null || instrument is null)
            return;

        try
        {
            var subscription = await api.SubscribeSpotsAsync(instrument.Id, ApplyQuote);
            if (_closing || IsDisposed)
            {
                subscription.Dispose();
                await api.UnsubscribeSpotsAsync(instrument.Id);
                return;
            }
            _spotSubscription = subscription;
        }
        catch (Exception ex)
        {
            _log?.Invoke($"CHYBA spot streamu {instrument.Code}: {ex.Message}");
            if (!_closing && !IsDisposed)
            {
                lblQuote.Text = "Cenu se nepodařilo načíst.";
                MessageBox.Show(this, ex.Message, "Načtení aktuální ceny se nezdařilo",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void ApplyQuote(SpotQuote quote)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => ApplyQuote(quote)));
            return;
        }

        var instrument = _instrument;
        if (instrument is null)
            return;

        if (quote.Bid.HasValue) _bid = quote.Bid;
        if (quote.Ask.HasValue) _ask = quote.Ask;
        _lastQuoteAtUtc = quote.ReceivedAtUtc;
        int digits = Math.Clamp(instrument.Digits, 0, 8);
        lblQuote.Text = _bid.HasValue && _ask.HasValue
            ? $"{_bid.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)} / {_ask.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)}"
            : "Čekám na bid i ask…";
    }

    private async Task PlaceOrderAsync(bool buy)
    {
        var api = _api;
        var instrument = _instrument;
        if (api is null || instrument is null || _sendingOrder)
            return;

        try
        {
            long volume = GetVolume();
            if (!_bid.HasValue || !_ask.HasValue || DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
                throw new InvalidOperationException("Aktuální cena chybí nebo je starší než 15 sekund. Počkej na nový spot update.");
            if (!TryParsePrice(txtStopLoss.Text, out decimal stopLoss))
                throw new InvalidOperationException("Zadej platnou cenu Stop Loss.");

            decimal? takeProfit = null;
            if (!string.IsNullOrWhiteSpace(txtTakeProfit.Text))
            {
                if (!TryParsePrice(txtTakeProfit.Text, out decimal parsedTakeProfit))
                    throw new InvalidOperationException("Zadaná cena Take Profit není platná.");
                takeProfit = parsedTakeProfit;
            }

            if (buy && stopLoss >= _bid.Value || !buy && stopLoss <= _ask.Value)
                throw new InvalidOperationException("Stop Loss musí být pod aktuálním bid pro BUY a nad aktuálním ask pro SELL.");
            if (takeProfit.HasValue && (buy && takeProfit.Value <= _ask.Value || !buy && takeProfit.Value >= _bid.Value))
                throw new InvalidOperationException("Take Profit musí být nad aktuálním ask pro BUY a pod aktuálním bid pro SELL.");
            int digits = Math.Clamp(instrument.Digits, 0, 8);
            if (decimal.Round(stopLoss, digits) != stopLoss ||
                takeProfit.HasValue && decimal.Round(takeProfit.Value, digits) != takeProfit.Value)
                throw new InvalidOperationException($"SL a TP mohou mít nejvýše {digits} desetinných míst.");

            decimal lots = volume / (decimal)instrument.LotSize;
            string side = buy ? "BUY" : "SELL";
            string priceFormat = $"N{digits}";
            string prompt = $"Odeslat MARKET {side} na DEMO účtu?\n\n" +
                $"Instrument: {instrument.Code}\nObjem: {lots:G29} lotu ({volume:N0} API units)\n" +
                $"Aktuální bid / ask: {_bid.Value.ToString(priceFormat, CultureInfo.CurrentCulture)} / {_ask.Value.ToString(priceFormat, CultureInfo.CurrentCulture)}\n" +
                $"SL: {stopLoss.ToString(priceFormat, CultureInfo.CurrentCulture)}\n" +
                $"TP: {(takeProfit.HasValue ? takeProfit.Value.ToString(priceFormat, CultureInfo.CurrentCulture) : "nenastaven")}";
            if (MessageBox.Show(this, prompt, "Potvrzení demo obchodu", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            if (!_bid.HasValue || !_ask.HasValue || DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
                throw new InvalidOperationException("Kotace při potvrzení již není aktuální. Zkontroluj cenu a potvrď obchod znovu.");
            if (buy && stopLoss >= _bid.Value || !buy && stopLoss <= _ask.Value ||
                takeProfit.HasValue && (buy && takeProfit.Value <= _ask.Value || !buy && takeProfit.Value >= _bid.Value))
                throw new InvalidOperationException("Cena se během potvrzení změnila a úroveň SL/TP již není bezpečně na správné straně trhu.");

            SetSending(true);
            var receipt = await api.PlaceMarketOrderAsync(instrument.Id, buy, volume, stopLoss, takeProfit);
            _orderPlaced = true;
            MessageBox.Show(this,
                $"cTrader potvrdil otevření pozice.\n\nID pozice: {receipt.PositionId}\n" +
                $"Vstupní cena: {receipt.EntryPrice.ToString($"N{Math.Clamp(instrument.Digits, 0, 8)}", CultureInfo.CurrentCulture)}\n" +
                $"Objem: {receipt.ExecutedVolume:N0} API units",
                "Demo obchod otevřen", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _log?.Invoke($"DEMO obchod otevřen: {instrument.Code} {side}, pozice {receipt.PositionId}, objem {receipt.ExecutedVolume:N0}.");
        }
        catch (TimeoutException ex)
        {
            _orderOutcomeUnknown = true;
            _log?.Invoke($"NEOVĚŘENÝ výsledek demo příkazu {instrument.Code}: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Ověř stav příkazu před dalším pokusem",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.ToString(), "Otevření demo obchodu se nezdařilo",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetSending(false);
        }
    }

    private long GetVolume()
    {
        var instrument = _instrument ?? throw new InvalidOperationException("Formulář nemá nastavený instrument.");
        if (instrument.LotSize <= 0 || instrument.MinVolume <= 0 ||
            instrument.MaxVolume < instrument.MinVolume || instrument.StepVolume <= 0)
            throw new InvalidOperationException("cTrader neposkytl platná metadata minima, maxima a kroku objemu tohoto instrumentu.");

        decimal rawVolume = nudLots.Value * instrument.LotSize;
        if (rawVolume != decimal.Truncate(rawVolume) || rawVolume > long.MaxValue)
            throw new InvalidOperationException("Objem nelze přesně převést na jednotky cTrader API.");
        long volume = decimal.ToInt64(rawVolume);
        if (volume < instrument.MinVolume || volume > instrument.MaxVolume ||
            (volume - instrument.MinVolume) % instrument.StepVolume != 0)
            throw new InvalidOperationException("Objem neodpovídá rozsahu nebo kroku instrumentu.");
        return volume;
    }

    private static bool TryParsePrice(string text, out decimal price)
    {
        const NumberStyles styles = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        return decimal.TryParse(text, styles, CultureInfo.CurrentCulture, out price) ||
            decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out price);
    }

    private void SetSending(bool sending)
    {
        _sendingOrder = sending;
        btnBuy.Enabled = !sending && !_orderPlaced && !_orderOutcomeUnknown && _volumeMetadataValid;
        btnSell.Enabled = btnBuy.Enabled;
        nudLots.Enabled = !sending && !_orderPlaced && !_orderOutcomeUnknown && _volumeMetadataValid;
        txtStopLoss.Enabled = !sending;
        txtTakeProfit.Enabled = !sending;
        UseWaitCursor = sending;
    }

    private async void DemoTradeForm_FormClosed(object? sender, FormClosedEventArgs e)
    {
        _closing = true;
        if (_instrument is not null && _volumeMetadataValid)
        {
            _instrument.PreferredTradeLots = nudLots.Value;
            _persist?.Invoke();
        }
        _spotSubscription?.Dispose();
        var api = _api;
        var instrument = _instrument;
        if (_spotSubscription is null || api is null || instrument is null)
            return;
        try
        {
            await api.UnsubscribeSpotsAsync(instrument.Id);
        }
        catch (Exception ex)
        {
            _log?.Invoke($"CHYBA odhlášení spot streamu {instrument.Code}: {ex.Message}");
        }
    }
}
