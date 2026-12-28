using System.Globalization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public sealed partial class TradeMonitorForm : Form
{
    private readonly ReversalBacktester _backtester = new();
    private readonly List<CandleRow> _candles = [];
    private readonly HashSet<(DateTime EntryTimeUtc, string Side)> _seenSignals = [];
    private CTraderApi? _api;
    private HistoryDatabase? _database;
    private InstrumentConfig? _instrument;
    private Action<string>? _log;
    private Action? _persist;
    private IDisposable? _spotSubscription;
    private ReversalStrategyParameters? _strategyParameters;
    private CandleRow? _liveCandle;
    private decimal? _bid;
    private decimal? _ask;
    private decimal _effectiveLeverage;
    private decimal _startingCapitalEur;
    private DateTime _signalBaselineTimeUtc;
    private DateTimeOffset _lastQuoteAtUtc;
    private bool _globalAutoEnabled;
    private bool _swapFree;
    private bool _monitoring;
    private bool _handlingSignal;
    private bool _evaluationRequested;
    private bool _loadingStrategySettings;
    private int _loadedStrategyIndex = -1;
    private bool _closing;

    public TradeMonitorForm()
    {
        InitializeComponent();
        ConfigureParameterControls();
    }

    public TradeMonitorForm(CTraderApi api, HistoryDatabase database, InstrumentConfig instrument,
        bool globalAutoEnabled, string accountCurrency, decimal startingCapitalEur, bool swapFree,
        Action<string> log, Action persist) : this()
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _instrument = instrument ?? throw new ArgumentNullException(nameof(instrument));
        _globalAutoEnabled = globalAutoEnabled;
        _startingCapitalEur = startingCapitalEur;
        _swapFree = swapFree;
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _persist = persist ?? throw new ArgumentNullException(nameof(persist));
        _accountCurrency = accountCurrency;

        Text = $"Sledování obchodů - {instrument.Code}";
        lblInstrumentInfo.Text = $"{instrument.Code} — {instrument.Name} | ID {instrument.Id} | přesnost {instrument.Digits} míst | velikost lotu {instrument.LotSizeUnits:N2}";
        lblVolumeRange.Text = FormatVolumeRange(instrument);
        ConfigureVolumeControl(instrument);
        LoadStrategySettings(instrument);
    }

    private string _accountCurrency = "";

    private void ConfigureParameterControls()
    {
        nudLookback.Minimum = 1m;
        nudLookback.Maximum = 1440m;
        nudLookback.DecimalPlaces = 0;
        nudLookback.Value = 15m;
        nudEntryMove.Minimum = 0.01m;
        nudEntryMove.Maximum = 100000m;
        nudEntryMove.Increment = 0.5m;
        nudEntryMove.DecimalPlaces = 2;
        nudEntryMove.Value = 5m;
        nudReversalMove.Minimum = 0.01m;
        nudReversalMove.Maximum = 100000m;
        nudReversalMove.Increment = 0.5m;
        nudReversalMove.DecimalPlaces = 2;
        nudReversalMove.Value = 4m;
        nudMargin.Minimum = 0.01m;
        nudMargin.Maximum = 100000m;
        nudMargin.Increment = 10m;
        nudMargin.DecimalPlaces = 2;
        nudMargin.Value = 100m;
        nudStopLoss.Minimum = 0.01m;
        nudStopLoss.Maximum = 100000m;
        nudStopLoss.Increment = 1m;
        nudStopLoss.DecimalPlaces = 2;
        nudStopLoss.Value = 5m;
        nudTakeProfit.Minimum = 0.01m;
        nudTakeProfit.Maximum = 100000m;
        nudTakeProfit.Increment = 1m;
        nudTakeProfit.DecimalPlaces = 2;
        nudTakeProfit.Value = 10m;
        btnMonitor.Enabled = false;
        cboStrategy.SelectedIndex = 0;
    }

    private void ConfigureVolumeControl(InstrumentConfig instrument)
    {
        if (instrument.LotSize <= 0 || instrument.MinVolume <= 0 ||
            instrument.MaxVolume < instrument.MinVolume || instrument.StepVolume <= 0)
        {
            nudLots.Enabled = false;
            return;
        }

        decimal minLots = instrument.MinVolume / (decimal)instrument.LotSize;
        decimal maxLots = instrument.MaxVolume / (decimal)instrument.LotSize;
        decimal stepLots = instrument.StepVolume / (decimal)instrument.LotSize;
        if (minLots <= 0m || maxLots < minLots || stepLots <= 0m ||
            minLots * instrument.LotSize != instrument.MinVolume ||
            maxLots * instrument.LotSize != instrument.MaxVolume ||
            stepLots * instrument.LotSize != instrument.StepVolume)
        {
            nudLots.Enabled = false;
            return;
        }

        nudLots.DecimalPlaces = Math.Max(GetDecimalPlaces(minLots),
            Math.Max(GetDecimalPlaces(maxLots), GetDecimalPlaces(stepLots)));
        nudLots.Maximum = maxLots;
        nudLots.Minimum = minLots;
        nudLots.Increment = stepLots;
        nudLots.Value = minLots;
    }

    private void LoadStrategySettings(InstrumentConfig instrument)
    {
        _loadingStrategySettings = true;
        try
        {
            string strategyType = GetSetting(instrument, "StrategyType", "TrendContinuation");
            cboStrategy.SelectedIndex = strategyType == "ReversalEntry" ? 1 : 0;
            LoadSelectedStrategySettings(instrument);
            _loadedStrategyIndex = cboStrategy.SelectedIndex;
        }
        finally
        {
            _loadingStrategySettings = false;
        }
        UpdateStrategyControlState();
    }

    private void LoadSelectedStrategySettings(InstrumentConfig instrument)
    {
        string prefix = cboStrategy.SelectedIndex == 1 ? "Reversal" : "Trend";
        decimal defaultMargin = instrument.MarginEur > 0m ? instrument.MarginEur : 100m;
        decimal margin = GetDecimalSetting(instrument, $"{prefix}.MarginPerTradeEur", defaultMargin);
        decimal marginPercent = GetDecimalSetting(instrument, $"{prefix}.MarginPercent", 0m);
        if (marginPercent > 0m)
            margin = _startingCapitalEur * marginPercent / 100m;
        SetNumericValue(nudEntryMove, GetDecimalSetting(instrument, $"{prefix}.EntryMoveEur", 5m));
        SetNumericValue(nudReversalMove, GetDecimalSetting(instrument, "Reversal.ReversalMoveEur", 4m));
        SetNumericValue(nudLookback, GetDecimalSetting(instrument, $"{prefix}.LookbackMinutes", 15m));
        SetNumericValue(nudMargin, margin);
        SetNumericValue(nudStopLoss, instrument.StopLossEur > 0m ? instrument.StopLossEur : 5m);
        SetNumericValue(nudTakeProfit, GetDecimalSetting(instrument, $"{prefix}.TakeProfitEur", instrument.TakeProfitEur > 0m ? instrument.TakeProfitEur : 10m));
        string includePrevious = GetSetting(instrument, $"{prefix}.IncludePreviousTradePeriod",
            GetSetting(instrument, "IncludePreviousTradePeriod", "true"));
        chkIncludePreviousTradePeriod.Checked = bool.TryParse(includePrevious, out bool include) && include;
    }

    private void cboStrategy_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (!_loadingStrategySettings && _instrument is not null)
        {
            if (_loadedStrategyIndex >= 0)
                SaveSelectedStrategySettings(_instrument, _loadedStrategyIndex);
            _loadingStrategySettings = true;
            try
            {
                LoadSelectedStrategySettings(_instrument);
                _loadedStrategyIndex = cboStrategy.SelectedIndex;
            }
            finally
            {
                _loadingStrategySettings = false;
            }
        }
        UpdateStrategyControlState();
    }

    private void UpdateStrategyControlState()
    {
        bool reversal = cboStrategy.SelectedIndex == 1;
        lblReversalMove.Enabled = reversal;
        nudReversalMove.Enabled = reversal;
    }

    private async void TradeMonitorForm_Shown(object? sender, EventArgs e)
    {
        if (_api is null || _instrument is null)
        {
            lblStatus.Text = "Návrhový režim – přihlaste se a otevřete sledování z oblíbených instrumentů.";
            return;
        }

        if (CanMonitor(out string reason))
        {
            await StartMonitoringFromUiAsync();
            return;
        }

        lblStatus.Text = reason;
        btnMonitor.Enabled = true;
    }

    private async void btnMonitor_Click(object? sender, EventArgs e)
    {
        if (_monitoring)
        {
            await StopMonitoringAsync();
            return;
        }

        await StartMonitoringFromUiAsync();
    }

    private async Task StartMonitoringFromUiAsync()
    {
        try
        {
            await StartMonitoringAsync();
        }
        catch (Exception ex)
        {
            lblStatus.Text = "Sledování se nepodařilo spustit.";
            _log?.Invoke($"CHYBA sledování {(_instrument?.Code ?? "instrument")}: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Sledování obchodů se nezdařilo",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool CanMonitor(out string reason)
    {
        if (_api is null || _instrument is null || _database is null)
        {
            reason = "Chybí připojení nebo instrument.";
            return false;
        }
        if (!_globalAutoEnabled || !_instrument.AutoTrading || !_instrument.TradeApprovalEnabled)
        {
            reason = "Poloautomatické sledování vyžaduje Globální povolení, Auto i Schvalovat pro tento instrument.";
            return false;
        }
        if (!_api.IsDemoAccount || _api.AccountId <= 0)
        {
            reason = "Obchodní návrhy jsou dostupné pouze pro přihlášený demo účet.";
            return false;
        }
        if (!_api.HasTradingScope || !_api.HasAccountTradingRights)
        {
            reason = "Demo účet potřebuje OAuth SCOPE_TRADE a právo FULL_ACCESS.";
            return false;
        }
        if (!string.Equals(_accountCurrency, "EUR", StringComparison.OrdinalIgnoreCase))
        {
            reason = $"Sledování v EUR nelze bezpečně použít pro účet v měně '{_accountCurrency}'.";
            return false;
        }
        if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
            _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
        {
            reason = "Chybí ověřená objemová metadata min/max/krok.";
            return false;
        }
        if (_startingCapitalEur <= 0m)
        {
            reason = "Nejsou dostupné kladné údaje o kapitálu účtu.";
            return false;
        }

        reason = "Připraveno.";
        return true;
    }

    private async Task StartMonitoringAsync()
    {
        if (_monitoring)
            return;
        if (!CanMonitor(out string reason))
            throw new InvalidOperationException(reason);

        var api = _api!;
        var database = _database!;
        var instrument = _instrument!;
        if (nudMargin.Value > _startingCapitalEur)
            throw new InvalidOperationException("Marže na obchod převyšuje dostupný kapitál účtu.");

        btnMonitor.Enabled = false;
        UseWaitCursor = true;
        try
        {
            _effectiveLeverage = await api.GetEffectiveLeverageAsync(instrument.Id);
            _strategyParameters = BuildStrategyParameters(instrument);
            DateTimeOffset to = DateTimeOffset.UtcNow;
            DateTimeOffset from = to.AddMinutes(-Math.Max(120, (int)nudLookback.Value + 5));
            var history = await database.LoadCandlesAsync(api.AccountId, instrument.Id, "M1",
                from.UtcDateTime, to.UtcDateTime);
            if (history.Count < 2)
            {
                history = await api.LoadM1Async(instrument.Id, from, to,
                    message => _log?.Invoke($"Sledování {instrument.Code}: {message}"));
                await database.SaveCandlesAsync(api.AccountId, instrument.Id, instrument.Code, history);
            }

            DateTime currentMinute = FloorToMinute(DateTime.UtcNow);
            _candles.Clear();
            _candles.AddRange(history.Where(candle => candle.TimeUtc < currentMinute)
                .OrderBy(candle => candle.TimeUtc));
            if (_candles.Count > 2000)
                _candles.RemoveRange(0, _candles.Count - 2000);
            _signalBaselineTimeUtc = _candles.Count > 0
                ? _candles[^1].TimeUtc
                : currentMinute.AddMinutes(-1);
            _seenSignals.Clear();
            _liveCandle = null;
            _bid = null;
            _ask = null;
            _lastQuoteAtUtc = DateTimeOffset.MinValue;
            chartLive.SetLiveData(_candles);

            _monitoring = true;
            var subscription = await api.SubscribeSpotsAsync(instrument.Id, ApplyQuote);
            if (_closing || IsDisposed)
            {
                subscription.Dispose();
                await api.UnsubscribeSpotsAsync(instrument.Id);
                _monitoring = false;
                return;
            }

            _spotSubscription = subscription;
            monitorTimer.Start();
            btnMonitor.Text = "Pozastavit sledování";
            lblStatus.Text = $"Sleduji dokončené M1 svíčky. Strategie: {GetStrategyName()}; signál vyžaduje vaše potvrzení.";
            _log?.Invoke($"Sledování {instrument.Code} spuštěno; rozhodování pouze podle dokončených M1 svíček.");
        }
        catch
        {
            _monitoring = false;
            monitorTimer.Stop();
            throw;
        }
        finally
        {
            UseWaitCursor = false;
            btnMonitor.Enabled = true;
        }
    }

    private ReversalStrategyParameters BuildStrategyParameters(InstrumentConfig instrument)
    {
        return new ReversalStrategyParameters
        {
            StrategyType = cboStrategy.SelectedIndex == 1 ? "ReversalEntry" : "TrendContinuation",
            MarginPerTradeEur = nudMargin.Value,
            EntryMoveEur = nudEntryMove.Value,
            ReversalMoveEur = nudReversalMove.Value,
            LookbackMinutes = (int)nudLookback.Value,
            SpreadPips = instrument.SpreadPips,
            SpreadPrice = ConvertSpreadPipsToPrice(instrument),
            EffectiveLeverage = _effectiveLeverage,
            SwapLong = instrument.SwapLong,
            SwapShort = instrument.SwapShort,
            SwapCalculationType = instrument.SwapCalculationType,
            SwapRollover3Days = instrument.SwapRollover3Days,
            SwapPeriodHours = instrument.SwapPeriodHours ?? 24,
            HasSwapPeriodMetadata = instrument.SwapPeriodHours.HasValue && instrument.SwapPeriodHours.Value > 0,
            SwapTimeMinutes = instrument.SwapTimeMinutes ?? 0,
            HasSwapTimeMetadata = instrument.SwapTimeMinutes.HasValue,
            ChargeSwapAtWeekends = instrument.ChargeSwapAtWeekends ?? false,
            HasWeekendSwapMetadata = instrument.ChargeSwapAtWeekends.HasValue,
            PipPosition = instrument.PipPosition ?? 0,
            Digits = instrument.Digits,
            SwapFree = _swapFree,
            IncludePreviousTradePeriod = chkIncludePreviousTradePeriod.Checked,
            TakeProfitEur = nudTakeProfit.Value,
            TrailingStopEur = GetDecimalSetting(instrument,
                $"{(cboStrategy.SelectedIndex == 1 ? "Reversal" : "Trend")}.TrailingStopEur", 5m),
            ConcurrentTrades = 1
        };
    }

    private static decimal ConvertSpreadPipsToPrice(InstrumentConfig instrument)
    {
        if (instrument.SpreadPips == 0m)
            return 0m;
        if (instrument.PipPosition is not int pipPosition || pipPosition < 0 || pipPosition > 28)
            throw new InvalidOperationException("Pro ručně zadaný spread chybí platná pozice pipu instrumentu.");

        decimal pipSize = 1m;
        for (int i = 0; i < pipPosition; i++)
            pipSize /= 10m;
        return instrument.SpreadPips * pipSize;
    }

    private async void ApplyQuote(SpotQuote quote)
    {
        if (IsDisposed || !IsHandleCreated || _closing)
            return;
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => ApplyQuote(quote)));
            return;
        }

        try
        {
            if (quote.Bid.HasValue) _bid = quote.Bid;
            if (quote.Ask.HasValue) _ask = quote.Ask;
            _lastQuoteAtUtc = quote.ReceivedAtUtc;
            UpdateQuoteText();
            if (!_monitoring)
                return;

            decimal? price = _bid.HasValue && _ask.HasValue
                ? (_bid.Value + _ask.Value) / 2m
                : _bid ?? _ask;
            if (!price.HasValue || price.Value <= 0m)
                return;

            DateTime minute = FloorToMinute(quote.ReceivedAtUtc.UtcDateTime);
            if (_liveCandle is null)
            {
                _liveCandle = NewLiveCandle(minute, price.Value);
                _candles.Add(_liveCandle);
            }
            else if (minute > _liveCandle.TimeUtc)
            {
                _liveCandle = NewLiveCandle(minute, price.Value);
                _candles.Add(_liveCandle);
                await EvaluateSignalsAsync();
            }
            else if (minute == _liveCandle.TimeUtc)
            {
                _liveCandle.High = Math.Max(_liveCandle.High, price.Value);
                _liveCandle.Low = Math.Min(_liveCandle.Low, price.Value);
                _liveCandle.Close = price.Value;
                _liveCandle.TickVolume++;
            }
        }
        catch (Exception ex)
        {
            _log?.Invoke($"CHYBA živého vyhodnocení {(_instrument?.Code ?? "instrument")}: {ex.Message}");
            lblStatus.Text = "Chyba vyhodnocení; sledování bylo zastaveno.";
            await StopMonitoringAsync();
            if (!_closing && !IsDisposed)
                MessageBox.Show(this, ex.Message, "Vyhodnocení obchodního signálu selhalo",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static CandleRow NewLiveCandle(DateTime minuteUtc, decimal price) => new()
    {
        TimeUtc = minuteUtc,
        Open = price,
        High = price,
        Low = price,
        Close = price,
        TickVolume = 1
    };

    private void UpdateQuoteText()
    {
        var instrument = _instrument;
        if (instrument is null || !_bid.HasValue || !_ask.HasValue)
        {
            lblQuote.Text = "Čekám na bid i ask…";
            return;
        }

        int digits = Math.Clamp(instrument.Digits, 0, 8);
        lblQuote.Text = $"{_bid.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)} / " +
            $"{_ask.Value.ToString($"N{digits}", CultureInfo.CurrentCulture)} | " +
            _lastQuoteAtUtc.ToLocalTime().ToString("HH:mm:ss");
    }

    private async Task EvaluateSignalsAsync()
    {
        if (!_monitoring || _strategyParameters is null)
            return;
        if (_handlingSignal)
        {
            _evaluationRequested = true;
            return;
        }

        _handlingSignal = true;
        try
        {
            do
            {
                _evaluationRequested = false;
                if (_candles.Count < 3)
                    return;

                var result = _backtester.Run(_candles, _startingCapitalEur, _strategyParameters);
                var candidates = result.Trades
                    .Where(trade => trade.EntryTimeUtc > _signalBaselineTimeUtc &&
                        !_seenSignals.Contains((trade.EntryTimeUtc, trade.Side)))
                    .OrderBy(trade => trade.EntryTimeUtc)
                    .ToArray();
                foreach (var signal in candidates)
                {
                    _seenSignals.Add((signal.EntryTimeUtc, signal.Side));
                    await ReviewSignalAsync(signal);
                    if (!_monitoring)
                        return;
                }
            }
            while (_evaluationRequested);
        }
        finally
        {
            _handlingSignal = false;
        }
    }

    private async Task ReviewSignalAsync(BacktestTrade signal)
    {
        var api = _api ?? throw new InvalidOperationException("cTrader není připojen.");
        var instrument = _instrument ?? throw new InvalidOperationException("Instrument není vybraný.");
        if (!_bid.HasValue || !_ask.HasValue ||
            DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
        {
            lblStatus.Text = "Signál přeskočen: chybí aktuální bid/ask.";
            return;
        }

        long volume = GetVolume(instrument);
        decimal marketPrice = signal.Side == "BUY" ? _ask.Value : _bid.Value;
        decimal pricePerEur = marketPrice / (nudMargin.Value * _effectiveLeverage);
        decimal stopDistance = nudStopLoss.Value * pricePerEur;
        decimal targetDistance = nudTakeProfit.Value * pricePerEur;
        int digits = Math.Clamp(instrument.Digits, 0, 8);
        decimal stopLoss = decimal.Round(signal.Side == "BUY" ? _bid.Value - stopDistance : _ask.Value + stopDistance, digits);
        decimal takeProfit = decimal.Round(signal.Side == "BUY" ? _ask.Value + targetDistance : _bid.Value - targetDistance, digits);
        if (stopLoss <= 0m || takeProfit <= 0m ||
            signal.Side == "BUY" && (stopLoss >= _bid.Value || takeProfit <= _ask.Value) ||
            signal.Side == "SELL" && (stopLoss <= _ask.Value || takeProfit >= _bid.Value))
        {
            lblStatus.Text = "Signál přeskočen: navržené SL/TP nelze bezpečně umístit.";
            return;
        }

        string priceFormat = $"N{digits}";
        decimal lots = volume / (decimal)instrument.LotSize;
        string prompt = $"Strategie: {GetStrategyName()}\nSignál: {signal.Side} — {signal.EntryReason}\n\n" +
            $"Instrument: {instrument.Code}\nObjem: {lots:G29} lotu ({volume:N0} API units)\n" +
            $"Bid / ask: {_bid.Value.ToString(priceFormat, CultureInfo.CurrentCulture)} / {_ask.Value.ToString(priceFormat, CultureInfo.CurrentCulture)}\n" +
            $"Orientační SL: {stopLoss.ToString(priceFormat, CultureInfo.CurrentCulture)} ({nudStopLoss.Value:N2} EUR)\n" +
            $"Orientační TP: {takeProfit.ToString(priceFormat, CultureInfo.CurrentCulture)} ({nudTakeProfit.Value:N2} EUR)\n" +
            $"Čas signálu: {signal.EntryTimeUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}\n\n" +
            "Obchod bude odeslán pouze na DEMO účtu. Chcete návrh schválit?";
        lblStatus.Text = $"Nový {signal.Side} signál {signal.EntryTimeUtc.ToLocalTime():HH:mm:ss}; čekám na rozhodnutí.";
        if (MessageBox.Show(this, prompt, "Schválení návrhu demo obchodu", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            lblStatus.Text = "Návrh odmítnut; pokračuji v čekání na další signál.";
            _log?.Invoke($"Návrh {signal.Side} pro {instrument.Code} odmítnut uživatelem.");
            return;
        }

        if (!_bid.HasValue || !_ask.HasValue ||
            DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
            throw new InvalidOperationException("Kotace při potvrzení již není aktuální. Návrh nebyl odeslán.");
        if (signal.Side == "BUY" && (stopLoss >= _bid.Value || takeProfit <= _ask.Value) ||
            signal.Side == "SELL" && (stopLoss <= _ask.Value || takeProfit >= _bid.Value))
            throw new InvalidOperationException("Cena se při potvrzování změnila a navržené SL/TP již nejsou bezpečně na správné straně trhu.");

        lblStatus.Text = "Návrh schválen; čekám na potvrzení cTraderu…";
        var receipt = await api.PlaceMarketOrderAsync(instrument.Id, signal.Side == "BUY", volume, stopLoss, takeProfit);
        lblStatus.Text = $"Demo pozice {receipt.PositionId} otevřena; sledování čeká na další signál.";
        _log?.Invoke($"DEMO pozice otevřena ze signálu: {instrument.Code} {signal.Side}, ID {receipt.PositionId}, objem {receipt.ExecutedVolume:N0}.");
        MessageBox.Show(this,
            $"cTrader potvrdil demo pozici {receipt.PositionId}.\nVstup: {receipt.EntryPrice.ToString(priceFormat, CultureInfo.CurrentCulture)}\nObjem: {receipt.ExecutedVolume:N0} API units",
            "Demo obchod otevřen", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private long GetVolume(InstrumentConfig instrument)
    {
        decimal rawVolume = nudLots.Value * instrument.LotSize;
        if (rawVolume != decimal.Truncate(rawVolume) || rawVolume > long.MaxValue)
            throw new InvalidOperationException("Objem nelze přesně převést na jednotky cTrader API.");
        long volume = decimal.ToInt64(rawVolume);
        if (volume < instrument.MinVolume || volume > instrument.MaxVolume ||
            (volume - instrument.MinVolume) % instrument.StepVolume != 0)
            throw new InvalidOperationException("Objem neodpovídá minimu, maximu nebo kroku instrumentu.");
        return volume;
    }

    private void monitorTimer_Tick(object? sender, EventArgs e)
    {
        chartLive.SetLiveData(_candles);
        if (_monitoring && DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
            lblStatus.Text = "Sleduji; poslední kotace je starší než 15 sekund, návrhy jsou pozastaveny.";
    }

    private async Task StopMonitoringAsync()
    {
        monitorTimer.Stop();
        _monitoring = false;
        _spotSubscription?.Dispose();
        bool hadSubscription = _spotSubscription is not null;
        _spotSubscription = null;
        if (!_closing && !IsDisposed)
        {
            btnMonitor.Text = "Spustit sledování";
            btnMonitor.Enabled = true;
            lblStatus.Text = "Sledování pozastaveno.";
        }

        var api = _api;
        var instrument = _instrument;
        if (hadSubscription && api is not null && instrument is not null)
        {
            try
            {
                await api.UnsubscribeSpotsAsync(instrument.Id);
            }
            catch (Exception ex)
            {
                _log?.Invoke($"CHYBA odhlášení spot streamu {instrument.Code}: {ex.Message}");
                if (!_closing && !IsDisposed)
                    MessageBox.Show(this, ex.Message, "Odhlášení spot streamu se nezdařilo",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private async void TradeMonitorForm_FormClosed(object? sender, FormClosedEventArgs e)
    {
        _closing = true;
        SaveStrategySettings();
        await StopMonitoringAsync();
    }

    private void SaveStrategySettings()
    {
        var instrument = _instrument;
        if (instrument is null)
            return;

        SaveSelectedStrategySettings(instrument, cboStrategy.SelectedIndex);
        string strategyType = cboStrategy.SelectedIndex == 1 ? "ReversalEntry" : "TrendContinuation";
        instrument.StrategyName = GetStrategyName();
        instrument.MarginEur = nudMargin.Value;
        instrument.StopLossEur = nudStopLoss.Value;
        instrument.TakeProfitEur = nudTakeProfit.Value;
        instrument.StrategyParameters["StrategyType"] = strategyType;
        _persist?.Invoke();
    }

    private void SaveSelectedStrategySettings(InstrumentConfig instrument, int strategyIndex)
    {
        string prefix = strategyIndex == 1 ? "Reversal" : "Trend";
        if (_startingCapitalEur > 0m)
        {
            instrument.StrategyParameters[$"{prefix}.MarginPercent"] =
                (nudMargin.Value / _startingCapitalEur * 100m).ToString(CultureInfo.InvariantCulture);
            instrument.StrategyParameters.Remove($"{prefix}.MarginPerTradeEur");
        }
        instrument.StrategyParameters[$"{prefix}.EntryMoveEur"] = nudEntryMove.Value.ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters["Reversal.ReversalMoveEur"] = nudReversalMove.Value.ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters[$"{prefix}.LookbackMinutes"] = nudLookback.Value.ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters[$"{prefix}.TakeProfitEur"] = nudTakeProfit.Value.ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters[$"{prefix}.TrailingStopEur"] = GetDecimalSetting(instrument, $"{prefix}.TrailingStopEur", 5m).ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters[$"{prefix}.IncludePreviousTradePeriod"] = chkIncludePreviousTradePeriod.Checked.ToString();
    }

    private string GetStrategyName() => cboStrategy.SelectedIndex == 1 ? "Vstup po obratu" : "Pokračování v trendu";

    private static string FormatVolumeRange(InstrumentConfig instrument)
    {
        if (instrument.LotSize <= 0 || instrument.MinVolume <= 0 ||
            instrument.MaxVolume < instrument.MinVolume || instrument.StepVolume <= 0)
            return "Objemová metadata min/max/krok nejsou dostupná.";
        return $"Min {instrument.MinVolume / (decimal)instrument.LotSize:G29} lotu | " +
            $"Max {instrument.MaxVolume / (decimal)instrument.LotSize:G29} lotu | " +
            $"Krok {instrument.StepVolume / (decimal)instrument.LotSize:G29} lotu";
    }

    private static DateTime FloorToMinute(DateTime valueUtc) =>
        new(valueUtc.Ticks - valueUtc.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);

    private string GetSetting(InstrumentConfig instrument, string key, string defaultValue) =>
        instrument.StrategyParameters.TryGetValue(key, out string? value) ? value : defaultValue;

    private decimal GetDecimalSetting(InstrumentConfig instrument, string key, decimal defaultValue) =>
        decimal.TryParse(GetSetting(instrument, key, defaultValue.ToString(CultureInfo.InvariantCulture)),
            NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) ? value : defaultValue;

    private static void SetNumericValue(NumericUpDown control, decimal value) =>
        control.Value = Math.Clamp(value, control.Minimum, control.Maximum);

    private static int GetDecimalPlaces(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;
}
