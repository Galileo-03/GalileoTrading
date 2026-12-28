using System.Globalization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public sealed class DemoTradeForm : Form
{
    private readonly CTraderApi _api;
    private readonly InstrumentConfig _instrument;
    private readonly Action<string> _log;
    private readonly NumericUpDown _nudLots = new();
    private readonly TextBox _txtStopLoss = new();
    private readonly TextBox _txtTakeProfit = new();
    private readonly Label _lblQuote = new();
    private readonly Label _lblVolumeHelp = new();
    private readonly Button _btnBuy = new() { Text = "Otevřít BUY", BackColor = Color.Honeydew, AutoSize = true };
    private readonly Button _btnSell = new() { Text = "Otevřít SELL", BackColor = Color.MistyRose, AutoSize = true };
    private IDisposable? _spotSubscription;
    private decimal? _bid;
    private decimal? _ask;
    private DateTimeOffset _lastQuoteAtUtc;
    private bool _closing;
    private bool _sendingOrder;
    private bool _orderPlaced;
    private bool _volumeMetadataValid;
    private bool _orderOutcomeUnknown;

    public DemoTradeForm(CTraderApi api, InstrumentConfig instrument, Action<string> log)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));
        _log = log ?? throw new ArgumentNullException(nameof(log));

        Text = $"Demo obchod - {_instrument.Code}";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(600, 360);
        Size = new Size(700, 400);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 7,
            AutoSize = false
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        for (int row = 0; row < 6; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, row == 3 ? 54 : 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var warning = new Label
        {
            Text = "DEMO účet – příkaz se odešle až po potvrzení.",
            ForeColor = Color.DarkRed,
            Font = new Font(Font, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(warning, 0, 0);
        layout.SetColumnSpan(warning, 2);

        AddRow(layout, 1, "Instrument:", new Label
        {
            Text = $"{_instrument.Code} — {_instrument.Name}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        });
        _lblQuote.Text = "Čekám na aktuální cenu z cTraderu…";
        _lblQuote.Dock = DockStyle.Fill;
        _lblQuote.TextAlign = ContentAlignment.MiddleLeft;
        AddRow(layout, 2, "Aktuální bid / ask:", _lblQuote);

        _nudLots.ThousandsSeparator = true;
        _lblVolumeHelp.Dock = DockStyle.Fill;
        _lblVolumeHelp.TextAlign = ContentAlignment.MiddleLeft;
        InitializeVolumeControl();
        var volumePanel = new Panel { Dock = DockStyle.Fill };
        _nudLots.Width = 130;
        _nudLots.Location = new Point(0, 12);
        _lblVolumeHelp.Location = new Point(138, 0);
        _lblVolumeHelp.Size = new Size(235, 50);
        volumePanel.Controls.Add(_nudLots);
        volumePanel.Controls.Add(_lblVolumeHelp);
        AddRow(layout, 3, "Objem (loty):", volumePanel);

        _txtStopLoss.Dock = DockStyle.Left;
        _txtStopLoss.Width = 180;
        _txtStopLoss.PlaceholderText = "povinný, cena instrumentu";
        AddRow(layout, 4, "Stop Loss (cena):", _txtStopLoss);
        _txtTakeProfit.Dock = DockStyle.Left;
        _txtTakeProfit.Width = 180;
        _txtTakeProfit.PlaceholderText = "volitelné, cena instrumentu";
        AddRow(layout, 5, "Take Profit (cena):", _txtTakeProfit);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 8, 0, 0)
        };
        var cancel = new Button { Text = "Zavřít", DialogResult = DialogResult.Cancel, AutoSize = true };
        _btnBuy.Click += async (_, _) => await PlaceOrderAsync(buy: true);
        _btnSell.Click += async (_, _) => await PlaceOrderAsync(buy: false);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_btnSell);
        buttons.Controls.Add(_btnBuy);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);

        CancelButton = cancel;
        Shown += DemoTradeForm_Shown;
        FormClosing += (_, e) =>
        {
            if (_sendingOrder)
            {
                e.Cancel = true;
                return;
            }
            _closing = true;
        };
        FormClosed += DemoTradeForm_FormClosed;
    }

    private static void AddRow(TableLayoutPanel layout, int row, string label, Control value)
    {
        layout.Controls.Add(new Label
        {
            Text = label,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, row);
        layout.Controls.Add(value, 1, row);
    }

    private void InitializeVolumeControl()
    {
        if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
            _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
        {
            _nudLots.Enabled = false;
            _btnBuy.Enabled = false;
            _btnSell.Enabled = false;
            _lblVolumeHelp.Text = "Chybí nebo jsou neplatná objemová metadata z cTraderu.";
            return;
        }

        decimal minLots = _instrument.MinVolume / (decimal)_instrument.LotSize;
        decimal maxLots = _instrument.MaxVolume / (decimal)_instrument.LotSize;
        decimal stepLots = _instrument.StepVolume / (decimal)_instrument.LotSize;
        if (minLots <= 0m || maxLots < minLots || stepLots <= 0m ||
            minLots * _instrument.LotSize != _instrument.MinVolume ||
            maxLots * _instrument.LotSize != _instrument.MaxVolume ||
            stepLots * _instrument.LotSize != _instrument.StepVolume)
        {
            _nudLots.Enabled = false;
            _btnBuy.Enabled = false;
            _btnSell.Enabled = false;
            _lblVolumeHelp.Text = "Objemová metadata nelze přesně převést na loty.";
            return;
        }

        _nudLots.DecimalPlaces = Math.Max(GetDecimalPlaces(minLots),
            Math.Max(GetDecimalPlaces(maxLots), GetDecimalPlaces(stepLots)));
        _nudLots.Maximum = maxLots;
        _nudLots.Minimum = minLots;
        _nudLots.Increment = stepLots;
        _nudLots.Value = minLots;
        _volumeMetadataValid = true;
        _lblVolumeHelp.Text = $"min {minLots:G29}; max {maxLots:G29}\nkrok {stepLots:G29} lotu";
    }

    private static int GetDecimalPlaces(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;

    private async void DemoTradeForm_Shown(object? sender, EventArgs e)
    {
        try
        {
            var subscription = await _api.SubscribeSpotsAsync(_instrument.Id, ApplyQuote);
            if (_closing || IsDisposed)
            {
                subscription.Dispose();
                await _api.UnsubscribeSpotsAsync(_instrument.Id);
                return;
            }
            _spotSubscription = subscription;
        }
        catch (Exception ex)
        {
            _log($"CHYBA spot streamu {_instrument.Code}: {ex.Message}");
            if (!_closing && !IsDisposed)
            {
                _lblQuote.Text = "Cenu se nepodařilo načíst.";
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

        if (quote.Bid.HasValue) _bid = quote.Bid;
        if (quote.Ask.HasValue) _ask = quote.Ask;
        _lastQuoteAtUtc = quote.ReceivedAtUtc;
        int digits = Math.Clamp(_instrument.Digits, 0, 8);
        _lblQuote.Text = _bid.HasValue && _ask.HasValue
            ? $"{_bid.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)} / {_ask.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)}"
            : "Čekám na bid i ask…";
    }

    private async Task PlaceOrderAsync(bool buy)
    {
        if (_sendingOrder)
            return;

        try
        {
            long volume = GetVolume();
            if (!_bid.HasValue || !_ask.HasValue || DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
                throw new InvalidOperationException("Aktuální cena chybí nebo je starší než 15 sekund. Počkej na nový spot update.");
            if (!TryParsePrice(_txtStopLoss.Text, out decimal stopLoss))
                throw new InvalidOperationException("Zadej platnou cenu Stop Loss.");

            decimal? takeProfit = null;
            if (!string.IsNullOrWhiteSpace(_txtTakeProfit.Text))
            {
                if (!TryParsePrice(_txtTakeProfit.Text, out decimal parsedTakeProfit))
                    throw new InvalidOperationException("Zadaná cena Take Profit není platná.");
                takeProfit = parsedTakeProfit;
            }

            if (buy && stopLoss >= _bid.Value || !buy && stopLoss <= _ask.Value)
                throw new InvalidOperationException("Stop Loss musí být pod aktuálním bid pro BUY a nad aktuálním ask pro SELL.");
            if (takeProfit.HasValue && (buy && takeProfit.Value <= _ask.Value || !buy && takeProfit.Value >= _bid.Value))
                throw new InvalidOperationException("Take Profit musí být nad aktuálním ask pro BUY a pod aktuálním bid pro SELL.");
            int digits = Math.Clamp(_instrument.Digits, 0, 8);
            if (decimal.Round(stopLoss, digits) != stopLoss ||
                takeProfit.HasValue && decimal.Round(takeProfit.Value, digits) != takeProfit.Value)
                throw new InvalidOperationException($"SL a TP mohou mít nejvýše {digits} desetinných míst.");

            decimal lots = volume / (decimal)_instrument.LotSize;
            string side = buy ? "BUY" : "SELL";
            string priceFormat = $"N{digits}";
            string prompt = $"Odeslat MARKET {side} na DEMO účtu?\n\n" +
                $"Instrument: {_instrument.Code}\nObjem: {lots:G29} lotu ({volume:N0} API units)\n" +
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
            var receipt = await _api.PlaceMarketOrderAsync(_instrument.Id, buy, volume, stopLoss, takeProfit);
            _orderPlaced = true;
            MessageBox.Show(this,
                $"cTrader potvrdil otevření pozice.\n\nID pozice: {receipt.PositionId}\n" +
                $"Vstupní cena: {receipt.EntryPrice.ToString($"N{Math.Clamp(_instrument.Digits, 0, 8)}", CultureInfo.CurrentCulture)}\n" +
                $"Objem: {receipt.ExecutedVolume:N0} API units",
                "Demo obchod otevřen", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _log($"DEMO obchod otevřen: {_instrument.Code} {side}, pozice {receipt.PositionId}, objem {receipt.ExecutedVolume:N0}.");
        }
        catch (TimeoutException ex)
        {
            _orderOutcomeUnknown = true;
            _log($"NEOVĚŘENÝ výsledek demo příkazu {_instrument.Code}: {ex.Message}");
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
        if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
            _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
            throw new InvalidOperationException("cTrader neposkytl platná metadata minima, maxima a kroku objemu tohoto instrumentu.");

        decimal rawVolume = _nudLots.Value * _instrument.LotSize;
        if (rawVolume != decimal.Truncate(rawVolume) || rawVolume > long.MaxValue)
            throw new InvalidOperationException("Objem nelze přesně převést na jednotky cTrader API.");
        long volume = decimal.ToInt64(rawVolume);
        if (volume < _instrument.MinVolume || volume > _instrument.MaxVolume ||
            (volume - _instrument.MinVolume) % _instrument.StepVolume != 0)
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
        _btnBuy.Enabled = !sending && !_orderPlaced && !_orderOutcomeUnknown && _volumeMetadataValid;
        _btnSell.Enabled = _btnBuy.Enabled;
        _nudLots.Enabled = !sending && !_orderPlaced && !_orderOutcomeUnknown && _volumeMetadataValid;
        _txtStopLoss.Enabled = !sending;
        _txtTakeProfit.Enabled = !sending;
        UseWaitCursor = sending;
    }

    private async void DemoTradeForm_FormClosed(object? sender, FormClosedEventArgs e)
    {
        _closing = true;
        _spotSubscription?.Dispose();
        if (_spotSubscription is null)
            return;
        try
        {
            await _api.UnsubscribeSpotsAsync(_instrument.Id);
        }
        catch (Exception ex)
        {
            _log($"CHYBA odhlášení spot streamu {_instrument.Code}: {ex.Message}");
        }
    }
}
