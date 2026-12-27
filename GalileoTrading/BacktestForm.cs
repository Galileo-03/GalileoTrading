using System.ComponentModel;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public partial class BacktestForm : Form
{
    private readonly HistoryDatabase _database;
    private readonly CTraderApi _api;
    private readonly long _accountId;
    private readonly InstrumentConfig _instrument;
    private readonly decimal _freeMarginEur;
    private readonly decimal _accountLeverage;
    private readonly bool _swapFree;
    private IReadOnlyList<CandleRow> _candles = [];
    private SplitContainer? _mainSplit;
    private SplitContainer? _bottomSplit;
    private SplitContainer? _rightSplit;
    private CandleChartPanel? _chart;
    private decimal _mainSplitRatio = 0.45m;
    private decimal _tradeSplitRatio = 0.45m;
    private decimal _chartSplitRatio = 0.35m;
    private bool _splitterRatiosReady;
    private bool _restoringSplitters;
    private bool _initializingStrategyControls;
    private int _lastSelectedStrategyIndex = -1;

    public BacktestForm(HistoryDatabase database, CTraderApi api, long accountId, InstrumentConfig instrument,
        decimal freeMarginEur, decimal accountLeverage, bool swapFree)
    {
        InitializeComponent();
        _database = database;
        _api = api;
        _accountId = accountId;
        _instrument = instrument;
        _freeMarginEur = freeMarginEur;
        _accountLeverage = accountLeverage;
        _swapFree = swapFree;

        Text = $"Simulace strategie - {_instrument.Code}";
        lblInstrument.Text = $"Instrument: {_instrument.Code} ({_instrument.Name})";
        lblFreeMargin.Text = $"Počáteční kapitál simulace: {_freeMarginEur:N2} EUR; marži na obchod lze zadat přesně (volná marže není v SDK dostupná).";
        lblStatus.Text = $"Páka účtu: 1:{_accountLeverage:N2}; lot size: {_instrument.LotSizeUnits:N2}; " +
            (_swapFree ? "účet bez swapů" : $"swap LONG {_instrument.SwapLong?.ToString("N2") ?? "n/d"} / SHORT {_instrument.SwapShort?.ToString("N2") ?? "n/d"} {_instrument.SwapCalculationType}, 3× {_instrument.SwapRollover3Days?.ToString() ?? "n/d"}");
        dtpFromDate.Value = DateTime.Today.AddYears(-1);
        ConfigureParameterControls();
        RestoreWindowSettings();
        ConfigureGrid(gridTrades);
        ConfigureGrid(gridOptimization);
        gridTrades.RowPrePaint += gridResults_RowPrePaint;
        gridOptimization.RowPrePaint += gridResults_RowPrePaint;
        ConfigureLayout();
        FormClosing += (_, _) => SaveWindowSettings();
        Shown += (_, _) =>
        {
            if (_instrument.StrategyParameters.TryGetValue("BacktestWindowMaximized", out var maximized) &&
                bool.TryParse(maximized, out var shouldMaximize) && shouldMaximize)
                WindowState = FormWindowState.Maximized;

            BeginInvoke((Action)(() =>
            {
                RestoreSplitters();
                BeginInvoke((Action)(() =>
                {
                    RestoreSplitters();
                    System.Windows.Forms.Timer restoreTimer = new() { Interval = 100 };
                    restoreTimer.Tick += (_, _) =>
                    {
                        restoreTimer.Stop();
                        restoreTimer.Dispose();
                        RestoreSplitters();
                    };
                    restoreTimer.Start();
                }));
            }));
        };
    }

    private async void btnRun_Click(object? sender, EventArgs e)
    {
        await RunSimulationAsync(optimize: false);
    }

    private async void btnOptimize_Click(object? sender, EventArgs e)
    {
        await RunSimulationAsync(optimize: true);
    }

    private async Task RunSimulationAsync(bool optimize)
    {
        try
        {
            SetBusy(true);
            lblStatus.Text = "Načítám historická M1 data...";
            var from = dtpFromDate.Value.Date.ToUniversalTime();
            var to = DateTime.UtcNow;
            var candles = await _database.LoadCandlesAsync(_accountId, _instrument.Id, "M1", from, to);
            _candles = candles;

            if (candles.Count == 0)
            {
                lblStatus.Text = "Není uložená M1 historie pro tento instrument. Nejprve načti data.";
                gridTrades.DataSource = null;
                gridOptimization.DataSource = null;
                return;
            }

            SaveParameters();
            decimal effectiveLeverage = await _api.GetEffectiveLeverageAsync(_instrument.Id);
            var parameters = new ReversalStrategyParameters
            {
                StrategyType = cboStrategyType.SelectedIndex == 1 ? "ReversalEntry" : "TrendContinuation",
                MarginPerTradeEur = nudMarginPercent.Value,
                EntryMoveEur = nudEntryMove.Value,
                ReversalMoveEur = nudReversalMove.Value,
                LookbackMinutes = (int)nudLookbackMinutes.Value,
                SpreadPips = nudSpreadPrice.Value,
                SpreadPrice = ConvertSpreadPipsToPrice(nudSpreadPrice.Value),
                EffectiveLeverage = effectiveLeverage,
                SwapLong = _instrument.SwapLong,
                SwapShort = _instrument.SwapShort,
                SwapCalculationType = _instrument.SwapCalculationType,
                SwapRollover3Days = _instrument.SwapRollover3Days,
                SwapPeriodHours = _instrument.SwapPeriodHours ?? 24,
                HasSwapPeriodMetadata = _instrument.SwapPeriodHours.HasValue && _instrument.SwapPeriodHours.Value > 0,
                SwapTimeMinutes = _instrument.SwapTimeMinutes ?? 0,
                HasSwapTimeMetadata = _instrument.SwapTimeMinutes.HasValue,
                ChargeSwapAtWeekends = _instrument.ChargeSwapAtWeekends ?? false,
                HasWeekendSwapMetadata = _instrument.ChargeSwapAtWeekends.HasValue,
                PipPosition = _instrument.PipPosition ?? 0,
                Digits = _instrument.Digits,
                SwapFree = _swapFree,
                IncludePreviousTradePeriod = chkIncludePreviousTradePeriod.Checked,
                TakeProfitEur = nudTakeProfit.Value,
                TrailingStopEur = nudTrailingStop.Value,
                ConcurrentTrades = (int)nudConcurrentTrades.Value
            };
            var backtester = new ReversalBacktester();

            if (optimize)
            {
                var optimized = backtester.Optimize(candles, _freeMarginEur, parameters, (int)nudCombinationCount.Value);
                SaveGridWidths(gridOptimization, "OptimizationColumnWidthsV2");
                gridOptimization.DataSource = new BindingList<OptimizationRow>(optimized.Select(r => new OptimizationRow
                {
                    MarginPerTradeEur = r.Parameters.MarginPerTradeEur,
                    EntryMoveEur = r.Parameters.EntryMoveEur,
                    LookbackMinutes = r.Parameters.LookbackMinutes,
                    SpreadPips = r.Parameters.SpreadPips,
                    TakeProfitEur = r.Parameters.TakeProfitEur,
                    TrailingStopEur = r.Parameters.TrailingStopEur,
                    ConcurrentTrades = r.Parameters.ConcurrentTrades,
                    NetProfitEur = r.NetProfitEur,
                    ReturnPercent = r.ReturnPercent,
                    Trades = r.TradeCount,
                    WinRatePercent = r.WinRatePercent,
                    MaximumDrawdownEur = r.MaximumDrawdownEur
                }).ToList());
                SetOptimizationColumn("MarginPerTradeEur", "Marže (EUR)");
                SetOptimizationColumn("EntryMoveEur", "Vstupní pohyb (EUR)");
                SetOptimizationColumn("LookbackMinutes", "Max. stáří ref. (min)");
                SetOptimizationColumn("SpreadPips", "Spread (pips)");
                ApplyGridFormatting(gridOptimization, ["EntryMoveEur", "TakeProfitEur", "TrailingStopEur", "NetProfitEur", "MaximumDrawdownEur"], "OptimizationColumnWidthsV2");

                var best = optimized[0];
                nudMarginPercent.Value = Math.Clamp(best.Parameters.MarginPerTradeEur, nudMarginPercent.Minimum, nudMarginPercent.Maximum);
                nudEntryMove.Value = best.Parameters.EntryMoveEur;
                nudLookbackMinutes.Value = best.Parameters.LookbackMinutes;
                nudTakeProfit.Value = best.Parameters.TakeProfitEur;
                nudTrailingStop.Value = best.Parameters.TrailingStopEur;
                nudConcurrentTrades.Value = best.Parameters.ConcurrentTrades;

                ShowResult(backtester.Run(candles, _freeMarginEur, best.Parameters));
                lblStatus.Text = BuildSimulationStatus(candles.Count, best.Parameters) +
                    $" Optimalizace: {nudCombinationCount.Value:N0} kombinací; {optimized.Count} výsledků.";
            }
            else
            {
                ShowResult(backtester.Run(candles, _freeMarginEur, parameters));
                lblStatus.Text = BuildSimulationStatus(candles.Count, parameters);
            }
        }
        catch (Exception ex)
        {
            lblStatus.Text = "Simulace se nezdařila: " + ex.Message;
            MessageBox.Show(this, ex.ToString(), "Chyba simulace", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowResult(BacktestResult result)
    {
        _chart?.SetMeasurementContext(result.Parameters, result.Parameters.MarginPerTradeEur);
        lblResult.Text =
            $"Výsledek\n" +
            $"Počet obchodů: {result.TradeCount}\n" +
            $"Ziskové obchody: {result.WinningTrades} ({result.WinRatePercent:N2} %)\n" +
            $"Čistý výsledek: {result.NetProfitEur:N2} EUR\n" +
            $"Výnos: {result.ReturnPercent:N2} %\n" +
            $"Maximální pokles včetně otevřených pozic: {result.MaximumDrawdownEur:N2} EUR\n" +
            $"Swapy celkem: {result.Trades.Sum(trade => trade.SwapEur):N2} EUR\n" +
            $"Marže na obchod: {result.Parameters.MarginPerTradeEur:N2} EUR; konzervativní páka instrumentu 1:{result.Parameters.EffectiveLeverage:N2} (účet 1:{_accountLeverage:N2})\n" +
            $"Obchody otevřené na konci historie jsou oceněny poslední cenou (mark-to-market).\n" +
            $"Konečný kapitál včetně mark-to-market: {result.FinalFreeMarginEur:N2} EUR";

        SaveGridWidths(gridTrades, "BacktestTradeColumnWidthsV2");
        gridTrades.AutoGenerateColumns = true;
        gridTrades.DataSource = new BindingList<BacktestTrade>(result.Trades.ToList());
        ConfigureTradeColumns();
        gridTrades.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        gridTrades.SelectionChanged -= gridTrades_SelectionChanged;
        gridTrades.SelectionChanged += gridTrades_SelectionChanged;
        ApplyGridFormatting(gridTrades, ["EntryEur", "SpreadEur", "MarginEur", "PositionNotionalEur", "ProfitEur", "SwapEur", "GivebackEur", "MaximumProfitEur", "MaximumLossEur", nameof(BacktestTrade.ReversalReferencePrice)], "BacktestTradeColumnWidthsV2");
        _chart?.SetData(_candles, result.Trades);
        if (gridTrades.CurrentRow?.DataBoundItem is BacktestTrade selectedTrade)
            _chart?.HighlightTrade(selectedTrade);
    }

    private void ConfigureParameterControls()
    {
        nudMarginPercent.Minimum = 0.01m; nudMarginPercent.Maximum = 100000m; nudMarginPercent.Increment = 0.01m; nudMarginPercent.DecimalPlaces = 2;
        nudMarginPercent.Value = Math.Clamp(_instrument.MarginEur > 0m ? _instrument.MarginEur : 100m,
            nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        nudEntryMove.Minimum = 0.01m; nudEntryMove.Maximum = 100000m; nudEntryMove.Increment = 0.5m; nudEntryMove.DecimalPlaces = 2; nudEntryMove.Value = 5m;
        nudReversalMove.Minimum = 0.01m; nudReversalMove.Maximum = 100000m; nudReversalMove.Increment = 0.5m; nudReversalMove.DecimalPlaces = 2; nudReversalMove.Value = 4m;
        nudLookbackMinutes.Minimum = 1m; nudLookbackMinutes.Maximum = 1440m; nudLookbackMinutes.Increment = 1m; nudLookbackMinutes.DecimalPlaces = 0; nudLookbackMinutes.Value = 15m;
        nudSpreadPrice.Minimum = 0m; nudSpreadPrice.Maximum = 100000m; nudSpreadPrice.Increment = 0.1m; nudSpreadPrice.DecimalPlaces = 1; nudSpreadPrice.Value = 0m;
        chkIncludePreviousTradePeriod.Checked = true;
        nudTakeProfit.Minimum = 0m; nudTakeProfit.Maximum = 100000m; nudTakeProfit.Increment = 1m; nudTakeProfit.DecimalPlaces = 0; nudTakeProfit.Value = 10m;
        nudTrailingStop.Minimum = 0m; nudTrailingStop.Maximum = 100000m; nudTrailingStop.Increment = 1m; nudTrailingStop.DecimalPlaces = 0; nudTrailingStop.Value = 5m;

        _initializingStrategyControls = true;
        cboStrategyType.SelectedIndex = GetSetting("StrategyType") == "ReversalEntry" ? 1 : 0;
        _initializingStrategyControls = false;
        LoadSelectedStrategyParameters();
        if (_instrument.StrategyParameters.TryGetValue("HistoryFromDate", out var dateText) &&
            DateTime.TryParse(dateText, System.Globalization.CultureInfo.InvariantCulture, out var savedDate) &&
            savedDate >= dtpFromDate.MinDate && savedDate <= dtpFromDate.MaxDate) dtpFromDate.Value = savedDate;
    }

    private void LoadSelectedStrategyParameters()
    {
        bool useReversalStrategy = cboStrategyType.SelectedIndex == 1;
        string prefix = useReversalStrategy ? "Reversal" : "Trend";
        nudMarginPercent.Value = Math.Clamp(_instrument.MarginEur > 0m ? _instrument.MarginEur : 100m,
            nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        nudEntryMove.Value = 5m;
        nudReversalMove.Value = 4m;
        nudLookbackMinutes.Value = 15m;
        nudSpreadPrice.Value = 0m;
        chkIncludePreviousTradePeriod.Checked = true;
        nudTakeProfit.Value = 10m;
        nudTrailingStop.Value = 5m;
        nudConcurrentTrades.Value = 1m;
        nudCombinationCount.Value = nudCombinationCount.Maximum;

        if (_instrument.StrategyParameters.TryGetValue($"{prefix}.MarginPerTradeEur", out var marginText) &&
            decimal.TryParse(marginText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var savedMargin) &&
            savedMargin >= nudMarginPercent.Minimum && savedMargin <= nudMarginPercent.Maximum)
            nudMarginPercent.Value = savedMargin;
        else if (!useReversalStrategy && _instrument.StrategyParameters.TryGetValue("Trend.MarginPercent", out var legacyMarginText) &&
                 decimal.TryParse(legacyMarginText, System.Globalization.NumberStyles.Number,
                     System.Globalization.CultureInfo.InvariantCulture, out var legacyPercent))
            nudMarginPercent.Value = Math.Clamp(_freeMarginEur * legacyPercent / 100m,
                nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        TryLoadParameter($"{prefix}.EntryMoveEur", useReversalStrategy ? "" : "EntryMoveEur", nudEntryMove);
        TryLoadParameter("Reversal.ReversalMoveEur", "", nudReversalMove);
        TryLoadParameter($"{prefix}.LookbackMinutes", useReversalStrategy ? "" : "LookbackMinutes", nudLookbackMinutes);
        LoadSpreadParameter(prefix);
        if (_instrument.StrategyParameters.TryGetValue($"{prefix}.IncludePreviousTradePeriod", out var includePrevious) &&
            bool.TryParse(includePrevious, out var includePreviousValue))
            chkIncludePreviousTradePeriod.Checked = includePreviousValue;
        TryLoadParameter($"{prefix}.TakeProfitEur", useReversalStrategy ? "" : "TakeProfitEur", nudTakeProfit);
        TryLoadParameter($"{prefix}.TrailingStopEur", useReversalStrategy ? "" : "TrailingStopEur", nudTrailingStop);
        TryLoadParameter($"{prefix}.ConcurrentTrades", useReversalStrategy ? "" : "ConcurrentTrades", nudConcurrentTrades);
        TryLoadParameter($"{prefix}.CombinationCount", useReversalStrategy ? "" : "CombinationCount", nudCombinationCount);
    }

    private string BuildSimulationStatus(int candleCount, ReversalStrategyParameters parameters)
    {
        var missingRequiredSwapMetadata = new List<string>();
        if (!parameters.SwapLong.HasValue) missingRequiredSwapMetadata.Add("SwapLong");
        if (!parameters.SwapShort.HasValue) missingRequiredSwapMetadata.Add("SwapShort");
        if (string.IsNullOrWhiteSpace(parameters.SwapCalculationType)) missingRequiredSwapMetadata.Add("typ výpočtu");
        var missingOptionalSwapMetadata = new List<string>();
        if (!parameters.SwapRollover3Days.HasValue) missingOptionalSwapMetadata.Add("den trojitého swapu");
        if (!parameters.HasSwapPeriodMetadata) missingOptionalSwapMetadata.Add("interval swapu");
        if (!parameters.HasSwapTimeMetadata) missingOptionalSwapMetadata.Add("čas rolloveru");
        if (!parameters.HasWeekendSwapMetadata) missingOptionalSwapMetadata.Add("účtování víkendů");

        string swapInfo = parameters.SwapFree
            ? "swap-free účet"
            : missingRequiredSwapMetadata.Count > 0
                ? $"varování: chybí povinná metadata swapu ({string.Join(", ", missingRequiredSwapMetadata)}); swap nebyl započítán"
                : $"swap LONG {parameters.SwapLong:N2} / SHORT {parameters.SwapShort:N2} {parameters.SwapCalculationType}; " +
                  $"3× {FormatSwapRolloverDay(parameters.SwapRollover3Days)}, rollover {parameters.SwapTimeMinutes} min UTC" +
                  (missingOptionalSwapMetadata.Count == 0
                      ? ""
                      : $"; varování: chybí {string.Join(", ", missingOptionalSwapMetadata)}, použity výchozí hodnoty");
        return $"Načteno svíček: {candleCount:N0}; marže na obchod {parameters.MarginPerTradeEur:N2} EUR; " +
            $"konzervativní instrumentová páka 1:{parameters.EffectiveLeverage:N2} (páka účtu 1:{_accountLeverage:N2}); {swapInfo}. " +
            "Signály používají jen dokončené předchozí svíčky a reference začíná Open první svíčky; " +
            "trailing SL sleduje M1 High/Low (při dotyku ve stejné svíčce se předpokládá nejprve příznivý a potom nepříznivý extrém). " +
            "Otevřené pozice na konci historie jsou oceněny poslední cenou.";
    }

    private static string FormatSwapRolloverDay(int? cTraderDay) => cTraderDay switch
    {
        1 => "pondělí", 2 => "úterý", 3 => "středa", 4 => "čtvrtek", 5 => "pátek",
        6 => "sobota", 7 => "neděle", _ => "nenastaven"
    };

    private void TryLoadParameter(string strategyKey, string legacyKey, NumericUpDown control)
    {
        if (!_instrument.StrategyParameters.TryGetValue(strategyKey, out var text) &&
            (string.IsNullOrEmpty(legacyKey) || !_instrument.StrategyParameters.TryGetValue(legacyKey, out text))) return;
        if (decimal.TryParse(text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var value) &&
            value >= control.Minimum && value <= control.Maximum)
            control.Value = value;
    }

    private void LoadSpreadParameter(string prefix)
    {
        if (_instrument.StrategyParameters.TryGetValue($"{prefix}.SpreadPips", out var spreadPipsText) &&
            decimal.TryParse(spreadPipsText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var spreadPips) &&
            spreadPips >= nudSpreadPrice.Minimum && spreadPips <= nudSpreadPrice.Maximum)
        {
            nudSpreadPrice.Value = spreadPips;
            return;
        }

        if (_instrument.StrategyParameters.TryGetValue($"{prefix}.SpreadPrice", out var spreadPriceText) &&
            decimal.TryParse(spreadPriceText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var spreadPrice))
        {
            if (_instrument.PipPosition.HasValue)
            {
                decimal convertedPips = spreadPrice / GetPipSize();
                nudSpreadPrice.Value = Math.Clamp(convertedPips, nudSpreadPrice.Minimum, nudSpreadPrice.Maximum);
            }
            else
            {
                lblStatus.Text = "Starší spread je uložen v ceně, ale cTrader neposkytl pozici pipu. Zadej spread ručně v pipech.";
            }
        }
    }

    private decimal ConvertSpreadPipsToPrice(decimal spreadPips) =>
        spreadPips == 0m ? 0m : spreadPips * GetPipSize();

    private decimal GetPipSize()
    {
        if (!_instrument.PipPosition.HasValue || _instrument.PipPosition.Value < 0 || _instrument.PipPosition.Value > 28)
            throw new InvalidOperationException("cTrader nevrátil platnou pozici pipu pro tento instrument; spread v pipech nelze převést.");

        decimal pipSize = 1m;
        for (int i = 0; i < _instrument.PipPosition.Value; i++)
            pipSize /= 10m;
        return pipSize;
    }

    private void SaveParameters()
    {
        bool useReversalStrategy = cboStrategyType.SelectedIndex == 1;
        SaveStrategyParameters(useReversalStrategy);
        _instrument.StrategyParameters["StrategyType"] = useReversalStrategy ? "ReversalEntry" : "TrendContinuation";
        _instrument.StrategyParameters["HistoryFromDate"] = dtpFromDate.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyName = cboStrategyType.SelectedItem?.ToString() ?? "Pokračování v trendu";
    }

    private void SaveStrategyParameters(bool useReversalStrategy)
    {
        string prefix = useReversalStrategy ? "Reversal" : "Trend";
        _instrument.StrategyParameters[$"{prefix}.MarginPerTradeEur"] = nudMarginPercent.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!useReversalStrategy)
            _instrument.StrategyParameters.Remove("Trend.MarginPercent");
        _instrument.StrategyParameters[$"{prefix}.EntryMoveEur"] = nudEntryMove.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (useReversalStrategy)
            _instrument.StrategyParameters["Reversal.ReversalMoveEur"] = nudReversalMove.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.LookbackMinutes"] = nudLookbackMinutes.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.SpreadPips"] = nudSpreadPrice.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_instrument.PipPosition.HasValue)
            _instrument.StrategyParameters.Remove($"{prefix}.SpreadPrice");
        _instrument.StrategyParameters[$"{prefix}.IncludePreviousTradePeriod"] = chkIncludePreviousTradePeriod.Checked.ToString();
        _instrument.StrategyParameters[$"{prefix}.TakeProfitEur"] = nudTakeProfit.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.TrailingStopEur"] = nudTrailingStop.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.ConcurrentTrades"] = nudConcurrentTrades.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.CombinationCount"] = nudCombinationCount.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private void ConfigureLayout()
    {
        _mainSplit = splitMain;
        _bottomSplit = splitResults;
        _rightSplit = splitOptimizationChart;
        _chart = new CandleChartPanel { Dock = DockStyle.Fill };
        panelChart.Controls.Add(_chart);
        groupParameters.Height = 430;
        panelParameterArea.AutoScroll = true;
        panelParameterArea.AutoScrollMinSize = new Size(0, groupParameters.Height);

        panelParameterArea.Resize += (_, _) =>
        {
            groupParameters.Width = Math.Max(600, panelParameterArea.ClientSize.Width - 4);
        };
        _mainSplit.Panel1MinSize = 240;
        _mainSplit.SplitterMoved += (_, _) => SaveSplitterSettings();
        _bottomSplit.SplitterMoved += (_, _) => SaveSplitterSettings();
        _rightSplit.SplitterMoved += (_, _) => SaveSplitterSettings();
        _bottomSplit.SizeChanged += (_, _) =>
        {
            if (!_restoringSplitters) ApplySplitterRatio(_bottomSplit, _tradeSplitRatio);
        };
        _rightSplit.SizeChanged += (_, _) =>
        {
            if (!_restoringSplitters) ApplySplitterRatio(_rightSplit, _chartSplitRatio);
        };
    }

    private void RestoreSplitters()
    {
        if (_mainSplit is null || _bottomSplit is null || _rightSplit is null) return;
        _mainSplitRatio = LoadSplitterRatio("BacktestTopSplitterRatioV2", "BacktestTopSplitterRatio", "BacktestTopSplitter", 0.45m);
        _tradeSplitRatio = LoadSplitterRatio("BacktestTradeSplitterRatioV2", "BacktestTradeSplitterRatio", "BacktestTradeSplitter", 0.45m);
        _chartSplitRatio = LoadSplitterRatio("BacktestChartSplitterRatioV2", "BacktestChartSplitterRatio", "BacktestChartSplitter", 0.35m);
        _splitterRatiosReady = true;
        _restoringSplitters = true;
        try
        {
            ApplySplitterRatio(_mainSplit, _mainSplitRatio);
            ApplySplitterRatio(_bottomSplit, _tradeSplitRatio);
            ApplySplitterRatio(_rightSplit, _chartSplitRatio);
            bool savedWindowWasMaximized = _instrument.StrategyParameters.TryGetValue("BacktestSplittersWindowMaximizedV2", out var savedMaximizedText) &&
                bool.TryParse(savedMaximizedText, out var savedMaximized) && savedMaximized;
            if (savedWindowWasMaximized == (WindowState == FormWindowState.Maximized))
            {
                ApplySavedSplitterDistance(_mainSplit, "BacktestTopSplitterDistanceV2");
                ApplySavedSplitterDistance(_bottomSplit, "BacktestTradeSplitterDistanceV2");
                ApplySavedSplitterDistance(_rightSplit, "BacktestChartSplitterDistanceV2");
            }
        }
        finally
        {
            _restoringSplitters = false;
        }
    }

    private decimal LoadSplitterRatio(string ratioKey, string previousRatioKey, string legacyDistanceKey, decimal fallback)
    {
        if (TryLoadRatio(ratioKey, out var ratio) || TryLoadRatio(previousRatioKey, out ratio))
            return ratio;

        if (_instrument.StrategyParameters.TryGetValue(legacyDistanceKey, out var distanceText) &&
            int.TryParse(distanceText, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var distance))
        {
            int available = legacyDistanceKey == "BacktestTradeSplitter" ? _bottomSplit!.Width - _bottomSplit.SplitterWidth :
                legacyDistanceKey == "BacktestChartSplitter" ? _rightSplit!.Height - _rightSplit.SplitterWidth :
                _mainSplit!.Height - _mainSplit.SplitterWidth;
            if (available > 0) return Math.Clamp(distance / (decimal)available, 0.1m, 0.9m);
        }
        return fallback;
    }

    private bool TryLoadRatio(string key, out decimal ratio)
    {
        ratio = 0m;
        return _instrument.StrategyParameters.TryGetValue(key, out var text) &&
            decimal.TryParse(text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out ratio) && ratio > 0m && ratio < 1m;
    }

    private void ApplySavedSplitterDistance(SplitContainer splitter, string key)
    {
        if (!_instrument.StrategyParameters.TryGetValue(key, out var text) ||
            !int.TryParse(text, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var distance))
            return;

        int available = (splitter.Orientation == Orientation.Horizontal ? splitter.Height : splitter.Width) - splitter.SplitterWidth;
        int maximum = available - splitter.Panel2MinSize;
        if (maximum >= splitter.Panel1MinSize)
            splitter.SplitterDistance = Math.Clamp(distance, splitter.Panel1MinSize, maximum);
    }

    private void ApplySplitterRatio(SplitContainer? splitter, decimal ratio)
    {
        if (!_splitterRatiosReady || splitter is null) return;
        int dimension = splitter.Orientation == Orientation.Horizontal ? splitter.Height : splitter.Width;
        int available = dimension - splitter.SplitterWidth;
        if (available <= 0) return;
        int minimum = splitter.Panel1MinSize;
        int maximum = available - splitter.Panel2MinSize;
        if (maximum < minimum) return;
        int distance = (int)Math.Round(available * ratio);
        splitter.SplitterDistance = Math.Clamp(distance, minimum, maximum);
    }

    private void SaveSplitterSettings()
    {
        if (_restoringSplitters || _mainSplit is null || _bottomSplit is null || _rightSplit is null) return;
        _mainSplitRatio = GetSplitterRatio(_mainSplit);
        _tradeSplitRatio = GetSplitterRatio(_bottomSplit);
        _chartSplitRatio = GetSplitterRatio(_rightSplit);
        _instrument.StrategyParameters["BacktestTopSplitterRatioV2"] = _mainSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestTradeSplitterRatioV2"] = _tradeSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestChartSplitterRatioV2"] = _chartSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestTopSplitterDistanceV2"] = _mainSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestTradeSplitterDistanceV2"] = _bottomSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestChartSplitterDistanceV2"] = _rightSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestSplittersWindowMaximizedV2"] =
            (WindowState == FormWindowState.Maximized).ToString();
    }

    private static decimal GetSplitterRatio(SplitContainer splitter)
    {
        int available = (splitter.Orientation == Orientation.Horizontal ? splitter.Height : splitter.Width) - splitter.SplitterWidth;
        return available <= 0 ? 0.5m : Math.Clamp(splitter.SplitterDistance / (decimal)available, 0.05m, 0.95m);
    }

    private void RestoreWindowSettings()
    {
        if (int.TryParse(GetSetting("BacktestWindowWidth"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var width) && width >= MinimumSize.Width)
            Width = width;
        if (int.TryParse(GetSetting("BacktestWindowHeight"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var height) && height >= MinimumSize.Height)
            Height = height;

        if (int.TryParse(GetSetting("BacktestWindowLeft"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var left) &&
            int.TryParse(GetSetting("BacktestWindowTop"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var top))
        {
            StartPosition = FormStartPosition.Manual;
            var savedBounds = new Rectangle(left, top, Width, Height);
            var workingArea = Screen.AllScreens.FirstOrDefault(screen => screen.WorkingArea.IntersectsWith(savedBounds))?.WorkingArea
                ?? Screen.PrimaryScreen?.WorkingArea
                ?? SystemInformation.WorkingArea;
            int visibleWidth = Math.Min(Width, workingArea.Width);
            int visibleHeight = Math.Min(Height, workingArea.Height);
            Location = new Point(
                Math.Clamp(left, workingArea.Left, workingArea.Right - visibleWidth),
                Math.Clamp(top, workingArea.Top, workingArea.Bottom - visibleHeight));
        }
    }

    private string? GetSetting(string key) =>
        _instrument.StrategyParameters.TryGetValue(key, out var value) ? value : null;

    private void SaveWindowSettings()
    {
        SaveParameters();
        SaveSplitterSettings();
        var normalBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _instrument.StrategyParameters["BacktestWindowWidth"] = normalBounds.Width.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestWindowHeight"] = normalBounds.Height.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestWindowLeft"] = normalBounds.Left.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestWindowTop"] = normalBounds.Top.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters["BacktestWindowMaximized"] = (WindowState == FormWindowState.Maximized).ToString();
        SaveGridWidths(gridTrades, "BacktestTradeColumnWidthsV2");
        SaveGridWidths(gridOptimization, "OptimizationColumnWidthsV2");
    }

    private void SaveGridWidths(DataGridView grid, string key)
    {
        if (grid.Columns.Count == 0) return;
        _instrument.StrategyParameters[key] = string.Join(";", grid.Columns.Cast<DataGridViewColumn>()
            .Select(column => $"{(string.IsNullOrWhiteSpace(column.DataPropertyName) ? column.Name : column.DataPropertyName)}={column.Width}"));
    }

    private void ApplyGridFormatting(DataGridView grid, IReadOnlyCollection<string> currencyColumns, string widthsKey)
    {
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.ValueType == typeof(decimal) || currencyColumns.Contains(column.DataPropertyName) ||
                column.DataPropertyName == nameof(BacktestTrade.DurationHours))
            {
                bool instrumentPrice = column.DataPropertyName is nameof(BacktestTrade.EntryPrice) or
                    nameof(BacktestTrade.ExitPrice) or nameof(BacktestTrade.EntryMarketPrice) or
                    nameof(BacktestTrade.ExitMarketPrice) or nameof(BacktestTrade.EntryReferencePrice) or
                    nameof(BacktestTrade.ReversalReferencePrice) or nameof(BacktestTrade.ExitReferencePrice) or
                    nameof(BacktestTrade.TrailingReferencePrice);
                int priceDigits = _instrument.Digits > 0 ? Math.Clamp(_instrument.Digits, 0, 8) : 5;
                column.DefaultCellStyle.Format = instrumentPrice ? $"N{priceDigits}" : "N2";
            }

            if (column.DataPropertyName is nameof(BacktestTrade.EntryReferenceTimeUtc) or
                nameof(BacktestTrade.ReversalReferenceTimeUtc) or nameof(BacktestTrade.TrailingPeakTimeUtc))
                column.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
            if (column.DataPropertyName == nameof(BacktestTrade.EntryReferenceTimeUtc))
            {
                column.DefaultCellStyle.ForeColor = Color.DarkOrange;
            }
            else if (column.DataPropertyName == nameof(BacktestTrade.ReversalReferenceTimeUtc))
            {
                column.DefaultCellStyle.ForeColor = Color.MediumPurple;
            }
            else if (column.DataPropertyName == nameof(BacktestTrade.TrailingPeakTimeUtc))
            {
                column.DefaultCellStyle.ForeColor = Color.DarkBlue;
            }
        }

        if (!_instrument.StrategyParameters.TryGetValue(widthsKey, out var serializedWidths)) return;
        var widthsByName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in serializedWidths.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = part.Split('=', 2);
            if (pair.Length == 2) widthsByName[pair[0]] = pair[1];
        }
        foreach (DataGridViewColumn column in grid.Columns)
        {
            string propertyName = string.IsNullOrWhiteSpace(column.DataPropertyName) ? column.Name : column.DataPropertyName;
            if ((widthsByName.TryGetValue(propertyName, out var text) || widthsByName.TryGetValue(column.Name, out text)) &&
                int.TryParse(text, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var width) && width >= column.MinimumWidth)
                column.Width = width;
        }
    }

    private void SetOptimizationColumn(string name, string headerText)
    {
        var column = gridOptimization.Columns[name]
            ?? throw new InvalidOperationException($"V optimalizační tabulce chybí sloupec '{name}'.");
        column.HeaderText = headerText;
    }

    private void ConfigureTradeColumns()
    {
        SetTradeColumn(nameof(BacktestTrade.EntryEur), "Entry move (EUR)");
        SetTradeColumn(nameof(BacktestTrade.SpreadPips), "Spread (pips)").Visible = false;
        SetTradeColumn(nameof(BacktestTrade.SpreadEur), "Spread (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.SpreadPrice), "Spread (cena)").Visible = false;
        SetTradeColumn(nameof(BacktestTrade.EntryPrice), "Vstupní cena (exekuce)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitPrice), "Výstupní cena (exekuce)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryMarketPrice), "Instrument při vstupu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitMarketPrice), "Instrument při výstupu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryReferencePrice), "Reference Entry move").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryReferenceTimeUtc), "Čas 1. reference").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ReversalReferencePrice), "Reference 2. pohybu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ReversalReferenceTimeUtc), "Čas 2. reference").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.TrailingPeakTimeUtc), "Čas maxima trailing SL").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitReferencePrice), "Exit reference").Visible = false;
        SetTradeColumn(nameof(BacktestTrade.TrailingReferencePrice), "Trailing SL reference (H/L)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.MaximumProfitEur), "Nejvyšší průběžný zisk (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.MaximumLossEur), "Nejvyšší průběžná ztráta (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.PositionNotionalEur), "Nominální expozice (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ProfitEur), "Čistý výsledek (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.SwapEur), "Swap (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EffectiveLeverage), "Konzervativní páka instrumentu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryMovePercent), "Entry move (%)");
        SetTradeColumn(nameof(BacktestTrade.EntryChangePercent), "Entry change (%)");
        SetTradeColumn(nameof(BacktestTrade.GivebackEur), "Giveback (EUR)");
        SetTradeColumn(nameof(BacktestTrade.ExitChangePercent), "Exit change (%)");

        foreach (string frozenColumn in new[] { "TradeNumber", "EntryTimeUtc", "ExitTimeUtc", "Side" })
        {
            var column = gridTrades.Columns[frozenColumn]
                ?? throw new InvalidOperationException($"V tabulce obchodů chybí sloupec '{frozenColumn}'.");
            column.Frozen = true;
        }
        gridTrades.Columns["TradeNumber"]!.DisplayIndex = 0;
        gridTrades.Columns["EntryTimeUtc"]!.DisplayIndex = 1;
        gridTrades.Columns["ExitTimeUtc"]!.DisplayIndex = 2;
        gridTrades.Columns["Side"]!.DisplayIndex = 3;
        gridTrades.Columns[nameof(BacktestTrade.EntryReferencePrice)]!.DisplayIndex = 4;
        gridTrades.Columns[nameof(BacktestTrade.EntryReferenceTimeUtc)]!.DisplayIndex = 5;
        gridTrades.Columns[nameof(BacktestTrade.ReversalReferencePrice)]!.DisplayIndex = 6;
        gridTrades.Columns[nameof(BacktestTrade.ReversalReferenceTimeUtc)]!.DisplayIndex = 7;
        gridTrades.Columns[nameof(BacktestTrade.TrailingPeakTimeUtc)]!.DisplayIndex = 8;
        gridTrades.Columns[nameof(BacktestTrade.EntryEur)]!.DisplayIndex = 9;
    }

    private DataGridViewColumn SetTradeColumn(string name, string headerText)
    {
        var column = gridTrades.Columns[name]
            ?? throw new InvalidOperationException($"V tabulce obchodů chybí sloupec '{name}'.");
        column.HeaderText = headerText;
        return column;
    }

    private void cboStrategyType_SelectedIndexChanged(object? sender, EventArgs e)
    {
        bool isTrendStrategy = cboStrategyType.SelectedIndex == 0;
        bool isSupportedStrategy = isTrendStrategy || cboStrategyType.SelectedIndex == 1;
        lblReversalMove.Visible = !isTrendStrategy;
        nudReversalMove.Visible = !isTrendStrategy;
        btnRun.Enabled = isSupportedStrategy && !UseWaitCursor;
        btnOptimize.Enabled = isTrendStrategy && !UseWaitCursor;
        if (_initializingStrategyControls)
        {
            _lastSelectedStrategyIndex = cboStrategyType.SelectedIndex;
        }
        else if (isSupportedStrategy && cboStrategyType.SelectedIndex != _lastSelectedStrategyIndex)
        {
            if (_lastSelectedStrategyIndex >= 0)
                SaveStrategyParameters(_lastSelectedStrategyIndex == 1);
            _lastSelectedStrategyIndex = cboStrategyType.SelectedIndex;
            LoadSelectedStrategyParameters();
        }
    }

    private void gridTrades_SelectionChanged(object? sender, EventArgs e)
    {
        if (gridTrades.CurrentRow?.DataBoundItem is BacktestTrade trade)
            _chart?.HighlightTrade(trade);
    }

    private static void gridResults_RowPrePaint(object? sender, DataGridViewRowPrePaintEventArgs e)
    {
        if (sender is not DataGridView grid || e.RowIndex < 0) return;
        var row = grid.Rows[e.RowIndex];
        decimal? profit = row.DataBoundItem switch
        {
            BacktestTrade trade => trade.ProfitEur,
            OptimizationRow optimization => optimization.NetProfitEur,
            _ => null
        };
        row.DefaultCellStyle.BackColor = profit > 0m ? Color.Honeydew : profit < 0m ? Color.MistyRose : Color.Empty;
        row.DefaultCellStyle.ForeColor = profit > 0m ? Color.DarkGreen : profit < 0m ? Color.DarkRed : Color.Empty;
    }

    private void SetBusy(bool busy)
    {
        bool strategySupported = cboStrategyType.SelectedIndex is 0 or 1;
        btnRun.Enabled = !busy && strategySupported;
        btnOptimize.Enabled = !busy && cboStrategyType.SelectedIndex == 0;
        UseWaitCursor = busy;
    }

    private static void ConfigureGrid(DataGridView grid)
    {
        grid.ScrollBars = ScrollBars.Both;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(grid.Font, FontStyle.Bold);
        grid.ColumnHeadersHeight = 24;
    }

    private sealed class OptimizationRow
    {
        public decimal MarginPerTradeEur { get; set; }
        public decimal EntryMoveEur { get; set; }
        public int LookbackMinutes { get; set; }
        public decimal SpreadPips { get; set; }
        public decimal TakeProfitEur { get; set; }
        public decimal TrailingStopEur { get; set; }
        public int ConcurrentTrades { get; set; }
        public decimal NetProfitEur { get; set; }
        public decimal ReturnPercent { get; set; }
        public int Trades { get; set; }
        public decimal WinRatePercent { get; set; }
        public decimal MaximumDrawdownEur { get; set; }
    }
}
