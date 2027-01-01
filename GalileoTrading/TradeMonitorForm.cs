using System.Globalization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public sealed partial class TradeMonitorForm : Form
{
    private readonly ReversalBacktester _backtester = new();
    private readonly List<CandleRow> _candles = [];
    private readonly HashSet<(DateTime EntryTimeUtc, string Side)> _seenSignals = [];
    private readonly Dictionary<long, ExpectedMargin> _expectedMargins = [];
    private CTraderApi? _api;
    private HistoryDatabase? _database;
    private InstrumentConfig? _instrument;
    private Action<string>? _log;
    private Action? _persist;
    private IDisposable? _spotSubscription;
    private IDisposable? _fxSpotSubscription;
    private CurrencyConversionSymbol? _fxConversion;
    private decimal? _liveFxRate;
    private DateTimeOffset _lastFxQuoteAtUtc;
    private TaskCompletionSource<decimal>? _fxQuoteReceived;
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
    private bool _settingLots;
    private bool _sizeLotsFromMargin = true;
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
        nudLots.ValueChanged += nudLots_ValueChanged;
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
        nudConcurrentTrades.Minimum = 1m;
        nudConcurrentTrades.Maximum = 20m;
        nudConcurrentTrades.Increment = 1m;
        nudConcurrentTrades.DecimalPlaces = 0;
        nudConcurrentTrades.Value = 1m;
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
            return;
        }

        nudLots.DecimalPlaces = Math.Max(GetDecimalPlaces(minLots),
            Math.Max(GetDecimalPlaces(maxLots), GetDecimalPlaces(stepLots)));
        nudLots.Maximum = maxLots;
        nudLots.Minimum = minLots;
        nudLots.Increment = stepLots;
        if (instrument.PreferredTradeLots is decimal preferredLots && TryGetVolume(instrument, preferredLots, out _))
        {
            nudLots.Value = preferredLots;
            _sizeLotsFromMargin = false;
        }
        else
        {
            nudLots.Value = minLots;
            _sizeLotsFromMargin = true;
        }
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
        SetNumericValue(nudConcurrentTrades, GetDecimalSetting(instrument, $"{prefix}.ConcurrentTrades", 1m));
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
        if (string.IsNullOrWhiteSpace(_instrument.BaseAssetCode))
        {
            reason = $"Instrument {_instrument.Code}: cTrader neposkytl BaseAssetCode.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(_instrument.QuoteAssetCode))
        {
            reason = $"Instrument {_instrument.Code}: cTrader neposkytl QuoteAssetCode.";
            return false;
        }
        if (!string.Equals(_instrument.QuoteAssetCode, _accountCurrency, StringComparison.OrdinalIgnoreCase))
        {
            _fxConversion = CurrencyConversionResolver.ResolveQuoteToAccount(
                _instrument.QuoteAssetCode, _accountCurrency, _api.Symbols);
            if (_fxConversion is null)
            {
                reason = $"Instrument {_instrument.Code}: chybí dostupný měnový pár pro převod {_instrument.QuoteAssetCode}/{_accountCurrency}.";
                return false;
            }
        }
        else
        {
            _fxConversion = null;
        }
        if (_instrument.ContractSizePerLot is not > 0m)
        {
            reason = $"Instrument {_instrument.Code}: chybí ověřená velikost kontraktu na lot.";
            return false;
        }
        if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
            _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
        {
            reason = $"Instrument {_instrument.Code}: chybí ověřená objemová metadata min/max/krok.";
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
            await InitializeVolumeSizingAsync(api, instrument);
            await EnsureLiveFxAsync(api);
            _strategyParameters = BuildStrategyParameters(instrument);
            chartLive.SetMeasurementContext(_strategyParameters, _strategyParameters.MarginPerTradeEur);
            DateTime toUtc = HistoricalM1DownloadService.FloorToMinuteUtc(DateTime.UtcNow);
            DateTime fromUtc = HistoricalM1DownloadService.FloorToMinuteUtc(
                toUtc.AddMinutes(-Math.Max(120, (int)nudLookback.Value + 5)));
            DateTimeOffset from = new(fromUtc);
            DateTimeOffset to = new(toUtc);
            var history = await database.LoadCandlesAsync(api.AccountId, instrument.Id, "M1",
                fromUtc, toUtc.AddTicks(-1));
            if (history.Count < 2)
            {
                history = await HistoricalM1DownloadService.DownloadAndSaveAsync(database, api.AccountId,
                    instrument.Id, instrument.Code, fromUtc, toUtc,
                    (requestFrom, requestTo, token) => api.LoadM1Async(instrument.Id, requestFrom, requestTo,
                        message => _log?.Invoke($"Sledování {instrument.Code}: {message}"), token),
                    message => _log?.Invoke(message), CancellationToken.None);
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
            grpParameters.Enabled = false;
            lblStatus.Text = $"Sleduji dokončené M1 svíčky. Strategie: {GetStrategyName()}; signál vyžaduje vaše potvrzení.";
            _log?.Invoke($"Sledování {instrument.Code} spuštěno; rozhodování pouze podle dokončených M1 svíček.");
        }
        catch
        {
            _fxSpotSubscription?.Dispose();
            _fxSpotSubscription = null;
            _monitoring = false;
            monitorTimer.Stop();
            grpParameters.Enabled = true;
            throw;
        }
        finally
        {
            UseWaitCursor = false;
            btnMonitor.Enabled = true;
        }
    }

    private async Task EnsureLiveFxAsync(CTraderApi api)
    {
        var instrument = _instrument;
        if (instrument is null)
            throw new InvalidOperationException("Instrument pro živý měnový převod není vybraný.");
        if (string.Equals(instrument.QuoteAssetCode, _accountCurrency, StringComparison.OrdinalIgnoreCase))
        {
            _liveFxRate = null;
            _lastFxQuoteAtUtc = DateTimeOffset.UtcNow;
            return;
        }

        var conversion = _fxConversion ?? throw new InvalidOperationException(
            $"Instrument {instrument.Code}: měnový převod {instrument.QuoteAssetCode}/{_accountCurrency} nebyl vyřešen.");
        _liveFxRate = null;
        _lastFxQuoteAtUtc = DateTimeOffset.MinValue;
        _fxQuoteReceived = new TaskCompletionSource<decimal>(TaskCreationOptions.RunContinuationsAsynchronously);
        _fxSpotSubscription?.Dispose();
        _fxSpotSubscription = await api.SubscribeSpotsAsync(conversion.Instrument.Id, ApplyFxQuote);
        try
        {
            await _fxQuoteReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            _fxSpotSubscription.Dispose();
            _fxSpotSubscription = null;
            throw new InvalidOperationException(
                $"Instrument {instrument.Code}: měnový převodný pár {conversion.Instrument.Code} neposkytl aktuální kurz během 10 sekund.");
        }
    }

    private void ApplyFxQuote(SpotQuote quote)
    {
        if (InvokeRequired)
        {
            BeginInvoke((Action)(() => ApplyFxQuote(quote)));
            return;
        }

        if (quote.Bid is not > 0m && quote.Ask is not > 0m)
            return;
        decimal conversionPrice = quote.Bid.HasValue && quote.Ask.HasValue
            ? (quote.Bid.Value + quote.Ask.Value) / 2m
            : quote.Bid ?? quote.Ask!.Value;
        if (conversionPrice <= 0m)
            return;

        var conversion = _fxConversion;
        if (conversion is null)
            return;
        decimal rate = conversion.Inverse ? 1m / conversionPrice : conversionPrice;
        if (rate <= 0m)
            return;

        _liveFxRate = rate;
        _lastFxQuoteAtUtc = quote.ReceivedAtUtc;
        if (_instrument is not null)
            _instrument.QuoteToAccountCurrencyRate = rate;
        if (_strategyParameters is not null)
            _strategyParameters.QuoteToAccountCurrencyRate = rate;
        _fxQuoteReceived?.TrySetResult(rate);
    }

    private async Task InitializeVolumeSizingAsync(CTraderApi api, InstrumentConfig instrument)
    {
        var volumes = BuildVolumeSamples(instrument);
        var estimates = await api.GetExpectedMarginsAsync(instrument.Id, volumes);
        _expectedMargins.Clear();
        foreach (var estimate in estimates)
        {
            if (estimate.Volume > 0 && !_expectedMargins.ContainsKey(estimate.Volume))
                _expectedMargins.Add(estimate.Volume, estimate);
        }
        if (_expectedMargins.Count == 0)
            throw new InvalidOperationException("cTrader nevrátil odhady marže pro platné objemy instrumentu.");

        if (_sizeLotsFromMargin)
        {
            decimal targetMargin = nudMargin.Value;
            var withinMargin = _expectedMargins.Values
                .Where(estimate => Math.Max(estimate.BuyMargin, estimate.SellMargin) <= targetMargin)
                .OrderByDescending(estimate => estimate.Volume)
                .FirstOrDefault();
            long selectedVolume = withinMargin?.Volume ?? _expectedMargins.Values.MinBy(estimate => estimate.Volume)!.Volume;
            if (!TrySetLotsFromVolume(instrument, selectedVolume))
                throw new InvalidOperationException("Objem vypočtený z marže nelze převést na platný počet lotů.");

            instrument.PreferredTradeLots = nudLots.Value;
            _sizeLotsFromMargin = false;
            _persist?.Invoke();
            if (withinMargin is null)
                _log?.Invoke($"Marže strategie {targetMargin:N2} EUR je pod minimální marží instrumentu; zvoleno minimum {nudLots.Value:G29} lotu.");
        }

        UpdateSizingLabel();
    }

    private static IReadOnlyList<long> BuildVolumeSamples(InstrumentConfig instrument)
    {
        long steps = (instrument.MaxVolume - instrument.MinVolume) / instrument.StepVolume;
        int intervals = (int)Math.Min(128L, steps);
        var volumes = new SortedSet<long> { instrument.MinVolume };
        for (int i = 1; i <= intervals; i++)
        {
            long stepIndex = (long)((decimal)steps * i / intervals);
            volumes.Add(instrument.MinVolume + stepIndex * instrument.StepVolume);
        }
        volumes.Add(instrument.MinVolume + steps * instrument.StepVolume);
        if (instrument.PreferredTradeLots is decimal preferredLots && TryGetVolume(instrument, preferredLots, out long preferredVolume))
            volumes.Add(preferredVolume);
        return volumes.ToArray();
    }

    private bool TrySetLotsFromVolume(InstrumentConfig instrument, long volume)
    {
        if (instrument.LotSize <= 0)
            return false;
        decimal lots = volume / (decimal)instrument.LotSize;
        if (lots < nudLots.Minimum || lots > nudLots.Maximum)
            return false;
        _settingLots = true;
        try
        {
            nudLots.Value = lots;
        }
        finally
        {
            _settingLots = false;
        }
        return true;
    }

    private void nudLots_ValueChanged(object? sender, EventArgs e)
    {
        var instrument = _instrument;
        if (_settingLots || instrument is null || !TryGetVolume(instrument, nudLots.Value, out _))
            return;

        _sizeLotsFromMargin = false;
        instrument.PreferredTradeLots = nudLots.Value;
        UpdateSizingLabel();
        _persist?.Invoke();
    }

    private void UpdateSizingLabel()
    {
        var instrument = _instrument;
        if (instrument is null || !TryGetVolume(instrument, nudLots.Value, out long selectedVolume))
        {
            lblMarginSizing.Text = "Odhad marže cTrader není dostupný.";
            return;
        }

        var nearest = _expectedMargins.Values
            .OrderBy(estimate => Math.Abs(estimate.Volume - selectedVolume))
            .FirstOrDefault();
        if (nearest is null)
        {
            lblMarginSizing.Text = "Odhad marže cTrader není dostupný.";
            return;
        }

        decimal conservativeMargin = Math.Max(nearest.BuyMargin, nearest.SellMargin);
        lblMarginSizing.Text = $"Odhad marže pro {nudLots.Value:G29} lotu: {conservativeMargin:N2} EUR (BUY/SELL; strategie {nudMargin.Value:N2} EUR)";
    }

    private ReversalStrategyParameters BuildStrategyParameters(InstrumentConfig instrument)
    {
        TryGetVolume(instrument, nudLots.Value, out long volume);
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
            Volume = volume,
            LotSize = instrument.LotSize,
            ContractSizePerLot = instrument.ContractSizePerLot ?? 0m,
            QuoteCurrency = instrument.QuoteAssetCode,
            AccountCurrency = _accountCurrency,
            QuoteToAccountCurrencyRate = _liveFxRate ?? instrument.QuoteToAccountCurrencyRate,
            SwapFree = _swapFree,
            IncludePreviousTradePeriod = chkIncludePreviousTradePeriod.Checked,
            StopLossEur = instrument.StopLossEur,
            TakeProfitEur = nudTakeProfit.Value,
            TrailingStopEur = GetDecimalSetting(instrument,
                $"{(cboStrategy.SelectedIndex == 1 ? "Reversal" : "Trend")}.TrailingStopEur", 5m),
            ConcurrentTrades = (int)nudConcurrentTrades.Value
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
            UpdateStrategyProgress(price.Value, quote.ReceivedAtUtc.UtcDateTime);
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

    private void UpdateStrategyProgress(decimal currentPrice, DateTime quoteTimeUtc)
    {
        var parameters = _strategyParameters;
        if (parameters is null || _candles.Count == 0 || currentPrice <= 0m)
            return;

        DateTime currentMinute = FloorToMinute(quoteTimeUtc);
        DateTime referenceStart = currentMinute.AddMinutes(-parameters.LookbackMinutes);
        var referenceCandles = _candles
            .Where(candle => candle.TimeUtc >= referenceStart && candle.TimeUtc < currentMinute)
            .ToArray();
        if (referenceCandles.Length == 0)
        {
            lblStrategyProgress.Text = "Čekám na dokončené M1 svíčky pro výpočet referenčního minima a maxima.";
            return;
        }

        var lowestCandle = referenceCandles.MinBy(candle => candle.Low)!;
        var highestCandle = referenceCandles.MaxBy(candle => candle.High)!;
        decimal low = lowestCandle.Low;
        decimal high = highestCandle.High;
        decimal upMove;
        decimal downMove;
        try
        {
            upMove = CalculateLiveMoveEur(currentPrice, low, parameters, isUpward: true);
            downMove = CalculateLiveMoveEur(currentPrice, high, parameters, isUpward: false);
        }
        catch (InvalidOperationException exception)
        {
            lblStrategyProgress.Text = "P/L náhled nedostupný: " + exception.Message;
            return;
        }
        decimal priceFromLow = currentPrice - low;
        decimal priceFromHigh = high - currentPrice;
        string strategy = parameters.StrategyType == "ReversalEntry" ? "Obrat" : "Trend";
        string reversalHint = parameters.StrategyType == "ReversalEntry"
            ? $" | po 1. pohybu čeká návrat {parameters.ReversalMoveEur:N2} EUR"
            : "";
        lblStrategyProgress.Text =
            $"{strategy} — živý náhled (vstup se potvrzuje po uzavření M1): " +
            $"BUY od min {low.ToString($"N{Math.Clamp(_instrument?.Digits ?? 2, 0, 8)}", CultureInfo.CurrentCulture)} " +
            $"({lowestCandle.TimeUtc.ToLocalTime():dd.MM HH:mm}; Δ ceny {priceFromLow:+0.####;-0.####;0}, potenciál {upMove:N2}/{parameters.EntryMoveEur:N2} EUR); " +
            $"SELL od max {high.ToString($"N{Math.Clamp(_instrument?.Digits ?? 2, 0, 8)}", CultureInfo.CurrentCulture)} " +
            $"({highestCandle.TimeUtc.ToLocalTime():dd.MM HH:mm}; Δ ceny {priceFromHigh:+0.####;-0.####;0}, potenciál {downMove:N2}/{parameters.EntryMoveEur:N2} EUR){reversalHint}";
    }

    private static decimal CalculateLiveMoveEur(decimal price, decimal reference,
        ReversalStrategyParameters parameters, bool isUpward)
    {
        if (price <= 0m || reference <= 0m)
            return 0m;
        string side = isUpward ? "BUY" : "SELL";
        decimal entryPrice = reference;
        decimal exitPrice = isUpward
            ? price - parameters.SpreadPrice
            : price + parameters.SpreadPrice;
        if (exitPrice <= 0m)
            return 0m;

        decimal profit = TradeEconomicsCalculator.CalculatePriceProfitEur(
            side,
            parameters.Volume,
            parameters.LotSize,
            parameters.ContractSizePerLot,
            entryPrice,
            exitPrice,
            parameters.QuoteCurrency,
            parameters.AccountCurrency,
            parameters.QuoteToAccountCurrencyRate);
        return Math.Max(0m, profit);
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
        {
            return;
        }
        if (!string.Equals(_strategyParameters.QuoteCurrency, _strategyParameters.AccountCurrency, StringComparison.OrdinalIgnoreCase) &&
            (!_liveFxRate.HasValue || DateTimeOffset.UtcNow - _lastFxQuoteAtUtc > TimeSpan.FromSeconds(15)))
        {
            lblStatus.Text = "Signál pozastaven: měnový převodný kurz není čerstvý.";
            return;
        }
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
        int maxConcurrent = (int)nudConcurrentTrades.Value;
        var activePositions = await api.LoadOpenPositionsAsync();
        int activeForInstrument = activePositions.Count(position => position.SymbolId == instrument.Id);
        if (activeForInstrument >= maxConcurrent)
        {
            lblStatus.Text = $"Signál {signal.Side} přeskočen: {activeForInstrument}/{maxConcurrent} souběžných pozic je již otevřeno.";
            _log?.Invoke($"Signál {signal.Side} pro {instrument.Code} přeskočen kvůli limitu souběžných pozic ({activeForInstrument}/{maxConcurrent}).");
            return;
        }
        if (!OpenPositionUsedMarginMapper.TrySumVerified(activePositions, out decimal activeUsedMargin))
        {
            lblStatus.Text = "Signál přeskočen: Used Margin otevřených pozic není ověřena.";
            _log?.Invoke("Signál přeskočen, protože cTrader nevrátil úplnou Used Margin všech otevřených pozic.");
            return;
        }
        decimal availableCapital = Math.Max(0m, _startingCapitalEur - activeUsedMargin);
        if (!_bid.HasValue || !_ask.HasValue ||
            DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
        {
            lblStatus.Text = "Signál přeskočen: chybí aktuální bid/ask.";
            return;
        }

        long volume = GetVolume(instrument);
        var expectedMargins = await api.GetExpectedMarginsAsync(instrument.Id, [volume]);
        var expectedMargin = expectedMargins.FirstOrDefault(margin => margin.Volume == volume)
            ?? throw new InvalidOperationException("cTrader nevrátil odhad marže pro zvolený objem.");
        decimal estimatedRequiredMargin = signal.Side == "BUY" ? expectedMargin.BuyMargin : expectedMargin.SellMargin;
        if (estimatedRequiredMargin <= 0m || estimatedRequiredMargin > availableCapital)
            throw new InvalidOperationException($"Odhadovaná marže {estimatedRequiredMargin:N2} EUR pro tento objem převyšuje dostupný kapitál po odečtení otevřených pozic ({availableCapital:N2} EUR).");
        decimal marketPrice = signal.Side == "BUY" ? _ask.Value : _bid.Value;
        decimal pricePerEur = marketPrice / (estimatedRequiredMargin * _effectiveLeverage);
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
            $"Odhad marže cTrader: {estimatedRequiredMargin:N2} EUR (strategie žádá {nudMargin.Value:N2} EUR)\n" +
            $"Dostupný kapitál po odečtení otevřených pozic: {availableCapital:N2} EUR\n" +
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

        var positionsAtConfirmation = await api.LoadOpenPositionsAsync();
        int currentInstrumentPositions = positionsAtConfirmation.Count(position => position.SymbolId == instrument.Id);
        if (currentInstrumentPositions >= maxConcurrent)
            throw new InvalidOperationException($"Počet otevřených pozic ({currentInstrumentPositions}) během potvrzování dosáhl limitu {maxConcurrent}; příkaz nebyl odeslán.");
        var confirmedMargins = await api.GetExpectedMarginsAsync(instrument.Id, [volume]);
        var confirmedMargin = confirmedMargins.FirstOrDefault(margin => margin.Volume == volume)
            ?? throw new InvalidOperationException("cTrader nevrátil aktuální odhad marže po potvrzení.");
        decimal confirmedRequiredMargin = signal.Side == "BUY" ? confirmedMargin.BuyMargin : confirmedMargin.SellMargin;
        if (!OpenPositionUsedMarginMapper.TrySumVerified(positionsAtConfirmation, out decimal confirmedUsedMargin))
            throw new InvalidOperationException("Used Margin otevřených pozic není úplná; obchodní příkaz nebyl odeslán.");
        decimal confirmedAvailableCapital = Math.Max(0m, _startingCapitalEur - confirmedUsedMargin);
        if (confirmedRequiredMargin <= 0m || confirmedRequiredMargin > confirmedAvailableCapital)
            throw new InvalidOperationException($"Aktuální odhad marže {confirmedRequiredMargin:N2} EUR překračuje dostupný kapitál po odečtení otevřených pozic ({confirmedAvailableCapital:N2} EUR); příkaz nebyl odeslán.");
        if (!_bid.HasValue || !_ask.HasValue ||
            DateTimeOffset.UtcNow - _lastQuoteAtUtc > TimeSpan.FromSeconds(15))
            throw new InvalidOperationException("Kotace při potvrzení již není aktuální. Návrh nebyl odeslán.");
        if (signal.Side == "BUY" && (stopLoss >= _bid.Value || takeProfit <= _ask.Value) ||
            signal.Side == "SELL" && (stopLoss <= _ask.Value || takeProfit >= _bid.Value))
            throw new InvalidOperationException("Cena se při potvrzování změnila a navržené SL/TP již nejsou bezpečně na správné straně trhu.");

        lblStatus.Text = "Návrh schválen; čekám na potvrzení cTraderu…";
        var receipt = await api.PlaceMarketOrderAsync(instrument.Id, signal.Side == "BUY", volume, stopLoss, takeProfit,
            maxConcurrentPositions: maxConcurrent, accountCapitalEur: _startingCapitalEur);
        lblStatus.Text = $"Demo pozice {receipt.PositionId} otevřena; sledování čeká na další signál.";
        _log?.Invoke($"DEMO pozice otevřena ze signálu: {instrument.Code} {signal.Side}, ID {receipt.PositionId}, objem {receipt.ExecutedVolume:N0}.");
        MessageBox.Show(this,
            $"cTrader potvrdil demo pozici {receipt.PositionId}.\nVstup: {receipt.EntryPrice.ToString(priceFormat, CultureInfo.CurrentCulture)}\nObjem: {receipt.ExecutedVolume:N0} API units",
            "Demo obchod otevřen", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private long GetVolume(InstrumentConfig instrument)
    {
        if (!TryGetVolume(instrument, nudLots.Value, out long volume))
            throw new InvalidOperationException("Objem neodpovídá minimu, maximu nebo kroku instrumentu.");
        return volume;
    }

    private static bool TryGetVolume(InstrumentConfig instrument, decimal lots, out long volume)
    {
        return TradeEconomicsCalculator.TryGetAlignedVolume(
            instrument.LotSize,
            instrument.MinVolume,
            instrument.MaxVolume,
            instrument.StepVolume,
            lots,
            out volume);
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
        _fxSpotSubscription?.Dispose();
        bool hadSubscription = _spotSubscription is not null;
        bool hadFxSubscription = _fxSpotSubscription is not null;
        var fxInstrumentId = _fxConversion?.Instrument.Id;
        _spotSubscription = null;
        _fxSpotSubscription = null;
        _liveFxRate = null;
        _lastFxQuoteAtUtc = DateTimeOffset.MinValue;
        if (!_closing && !IsDisposed)
        {
            btnMonitor.Text = "Spustit sledování";
            btnMonitor.Enabled = true;
            grpParameters.Enabled = true;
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
        if (hadFxSubscription && api is not null && fxInstrumentId.HasValue)
        {
            try
            {
                await api.UnsubscribeSpotsAsync(fxInstrumentId.Value);
            }
            catch (Exception ex)
            {
                _log?.Invoke($"CHYBA odhlášení měnového spot streamu: {ex.Message}");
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
        instrument.StrategyParameters[$"{prefix}.ConcurrentTrades"] = nudConcurrentTrades.Value.ToString(CultureInfo.InvariantCulture);
        instrument.StrategyParameters[$"{prefix}.IncludePreviousTradePeriod"] = chkIncludePreviousTradePeriod.Checked.ToString();
    }

    private string GetStrategyName() => cboStrategy.SelectedIndex == 1 ? "Vstup po obratu" : "Pokračování v trendu";

    private static string FormatVolumeRange(InstrumentConfig instrument)
    {
        if (instrument.LotSize <= 0 || instrument.MinVolume <= 0 ||
            instrument.MaxVolume < instrument.MinVolume || instrument.StepVolume <= 0)
            return "Objemová metadata min/max/krok nejsou dostupná.";
        long alignedMaxVolume = instrument.MinVolume +
            (instrument.MaxVolume - instrument.MinVolume) / instrument.StepVolume * instrument.StepVolume;
        return $"Min {instrument.MinVolume / (decimal)instrument.LotSize:G29} lotu | " +
            $"Max {alignedMaxVolume / (decimal)instrument.LotSize:G29} lotu | " +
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
