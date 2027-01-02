using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public partial class BacktestForm : Form
{
    private readonly HistoryDatabase _database;
    private readonly CTraderApi _api;
    private readonly long _accountId;
    private readonly InstrumentConfig _instrument;
    private readonly AppConfig _appConfig;
    private readonly decimal _freeMarginEur;
    private readonly decimal _accountLeverage;
    private string _accountCurrency;
    private readonly SimulationCapitalSelection _capitalSelection;
    private readonly Action<string>? _diagnosticLog;
    private readonly Action _persistConfiguration;
    private readonly bool _swapFree;
    private IReadOnlyList<CandleRow> _candles = [];
    private SplitContainer? _mainSplit;
    private SplitContainer? _bottomSplit;
    private SplitContainer? _rightSplit;
    private SplitContainer? _parameterStatusSplit;
    private CandleChartPanel? _chart;
    private readonly Button _btnApplyOptimization = new() { Text = "Použít vybranou kombinaci", Enabled = false, AutoSize = true };
    private readonly Button _btnExportTrades = new() { Text = "Export obchodů CSV", Enabled = false, AutoSize = true };
    private readonly Button _btnExportDeals = new() { Text = "Exportovat diagnostiku financí/dealů (read-only)", AutoSize = true };
    private readonly Button _btnSnapshotAudit = new()
    {
        Text = "Audit snapshotů (read-only)",
        AccessibleDescription = "Exportuje audit uložených finančních snapshotů pouze ze SQLite; nepřipojuje se k cTraderu."
    };
    private decimal _mainSplitRatio = 0.45m;
    private decimal _tradeSplitRatio = 0.45m;
    private decimal _chartSplitRatio = 0.35m;
    private decimal _parameterStatusSplitRatio = 0.5m;
    private bool _splitterRatiosReady;
    private bool _splitterSettingsLoaded;
    private bool _restoringSplitters;
    private bool _initializingStrategyControls;
    private int _lastSelectedStrategyIndex = -1;
    private IReadOnlyList<LotMarginOption> _lotMarginOptions = [];
    private BacktestFinancialSnapshot? _financialSnapshot;
    private HistoricalM1VerificationSnapshot? _historyVerification;
    private CancellationTokenSource? _simulationCancellation;
    private CancellationTokenSource? _dealExportCancellation;
    private CancellationTokenSource? _historyDiagnosticsCancellation;
    private bool _snapshotAuditInProgress;
    private readonly List<ExpectedMargin> _expectedMarginResults = [];
    private InstrumentLeverageProfile? _currentLeverageProfile;
    private int _expectedMarginRequestCount;

    public BacktestForm(HistoryDatabase database, CTraderApi api, long accountId, InstrumentConfig instrument,
        AppConfig appConfig, decimal freeMarginEur, decimal accountLeverage, string accountCurrency, bool swapFree,
        Action persistConfiguration, SimulationCapitalSelection? capitalSelection = null,
        Action<string>? diagnosticLog = null)
    {
        InitializeComponent();
        KeyPreview = true;
        KeyDown += BacktestForm_KeyDown;
        _database = database;
        _api = api;
        _accountId = accountId;
        _instrument = instrument;
        _appConfig = appConfig ?? throw new ArgumentNullException(nameof(appConfig));
        _freeMarginEur = freeMarginEur;
        _accountLeverage = accountLeverage;
        _accountCurrency = accountCurrency;
        _capitalSelection = capitalSelection ?? new SimulationCapitalSelection(freeMarginEur, accountCurrency,
            "Explicitní kapitál předaný volajícím bez snapshotu účtu", false,
            null, false, null, false, "Údaje účtu nebyly předány", null, null);
        if (_capitalSelection.Amount != freeMarginEur)
            throw new ArgumentException("Předaný kapitál neodpovídá záznamu jeho zdroje.", nameof(capitalSelection));
        _diagnosticLog = diagnosticLog;
        _swapFree = swapFree;
        _persistConfiguration = persistConfiguration ?? throw new ArgumentNullException(nameof(persistConfiguration));

        Text = $"Simulace strategie - {_instrument.Code}";
        lblInstrument.Text = $"Instrument: {_instrument.Code} ({_instrument.Name}); ruční spread {_instrument.SpreadPips:N1} pips";
        lblFreeMargin.Text = $"Kapitál simulace: {_freeMarginEur:N2} {_capitalSelection.Currency} ({_capitalSelection.Source}). " +
            $"Balance {_capitalSelection.Balance?.ToString("N2") ?? "n/d"}; Equity {_capitalSelection.Equity?.ToString("N2") ?? "n/d"}; " +
            $"Gross/Net Unrealized P/L {(_capitalSelection.UnrealizedPnlIsAvailable ? $"{_capitalSelection.GrossUnrealizedPnl?.ToString("N2") ?? "n/d"}/{_capitalSelection.NetUnrealizedPnl?.ToString("N2") ?? "n/d"}" : "neověřeno")}; " +
            $"UsedMargin {(_capitalSelection.UsedMarginIsAvailable ? _capitalSelection.UsedMargin?.ToString("N2") ?? "n/d" : "neověřeno")}; " +
            $"šarže {_instrument.MinLots?.ToString("G29") ?? "n/d"}–{_instrument.MaxLots?.ToString("G29") ?? "n/d"} lotů, krok {_instrument.StepLots?.ToString("G29") ?? "n/d"}.";
        lblStatus.Text = $"Páka účtu: 1:{_accountLeverage:N2}; lot size: {_instrument.LotSizeUnits:N2}; " +
            (_swapFree ? "účet bez swapů" : $"swap LONG {_instrument.SwapLong?.ToString("N2") ?? "n/d"} / SHORT {_instrument.SwapShort?.ToString("N2") ?? "n/d"} {_instrument.SwapCalculationType}, 3× {_instrument.SwapRollover3Days?.ToString() ?? "n/d"}");
        dtpFromDate.Value = DateTime.Today.AddYears(-1);
        dtpToDate.Value = DateTime.Today.AddDays(-1);
        ConfigureParameterControls();
        RestoreWindowSettings();
        ConfigureGrid(gridTrades);
        ConfigureGrid(gridOptimization);
        gridTrades.RowPrePaint += gridResults_RowPrePaint;
        gridTrades.CellFormatting += gridTrades_CellFormatting;
        gridOptimization.RowPrePaint += gridResults_RowPrePaint;
        ConfigureLayout();
        FormClosing += BacktestForm_FormClosing;
        Shown += (_, _) =>
        {
            if (bool.TryParse(GetSetting("BacktestWindowMaximized"), out var shouldMaximize) && shouldMaximize)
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

    private async void btnHistoryDiagnostics_Click(object? sender, EventArgs e)
    {
        if (_simulationCancellation is not null || _dealExportCancellation is not null || _snapshotAuditInProgress)
            return;
        if (_historyDiagnosticsCancellation is not null)
        {
            _historyDiagnosticsCancellation.Cancel();
            return;
        }

        var cancellation = new CancellationTokenSource();
        _historyDiagnosticsCancellation = cancellation;
        btnHistoryDiagnostics.Text = "Zrušit diagnostiku M1";
        btnHistoryDiagnostics.Enabled = true;
        btnRun.Enabled = false;
        btnOptimize.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await RunHistoryDiagnosticsAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!IsDisposed && !Disposing)
                lblStatus.Text = "Diagnostika M1 zrušena; úspěšně uložená data zůstávají zachována.";
        }
        catch (Exception exception) when (!IsDisposed && !Disposing)
        {
            lblStatus.Text = "Diagnostika M1 selhala: " + exception.Message;
            MessageBox.Show(this, exception.ToString(), "Chyba diagnostiky M1",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (ReferenceEquals(_historyDiagnosticsCancellation, cancellation))
                _historyDiagnosticsCancellation = null;
            if (!IsDisposed && !Disposing)
            {
                btnHistoryDiagnostics.Text = "Diagnostika / oprava M1";
                SetBusy(false);
            }
            cancellation.Dispose();
        }
    }

    private async void btnExportDealHistory_Click(object? sender, EventArgs e)
    {
        if (_simulationCancellation is not null || _historyDiagnosticsCancellation is not null || _snapshotAuditInProgress)
            return;
        if (_dealExportCancellation is not null)
        {
            _dealExportCancellation.Cancel();
            return;
        }

        DateTime fromLocal = DateTime.SpecifyKind(dtpFromDate.Value.Date, DateTimeKind.Local);
        DateTime toLocalExclusive = DateTime.SpecifyKind(dtpToDate.Value.Date.AddDays(1), DateTimeKind.Local);
        DateTimeOffset fromUtc = new DateTimeOffset(fromLocal).ToUniversalTime();
        DateTimeOffset toUtcExclusive = new DateTimeOffset(toLocalExclusive).ToUniversalTime();
        if (toUtcExclusive <= fromUtc)
        {
            MessageBox.Show(this, "Koncové datum dealů musí být stejné nebo pozdější než počáteční datum.",
                "Neplatný interval", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var cancellation = new CancellationTokenSource();
        _dealExportCancellation = cancellation;
        var exporter = new CTraderFinancialDiagnosticsExporter();
        string? directory = null;
        DateTimeOffset startedAtUtc = DateTimeOffset.UtcNow;
        Guid runId = Guid.NewGuid();
        CTraderInstrumentFinancialMetadataSnapshot? metadata = null;
        CTraderDealHistorySnapshot? history = null;
        FinancialConditionSnapshotPersistenceStatus? snapshotPersistence = null;
        _btnExportDeals.Text = "Zrušit diagnostiku financí/dealů";
        btnRun.Enabled = false;
        btnOptimize.Enabled = false;
        btnHistoryDiagnostics.Enabled = false;
        try
        {
            if (!_api.IsConnected || !_api.IsDemoAccount || _api.AccountId != _accountId)
                throw new InvalidOperationException("Diagnostika vyžaduje aktuálně připojený a autorizovaný demo účet se shodným AccountId.");

            directory = exporter.CreateRunDirectory(_instrument.Code);
            lblStatus.Text = "Načítám read-only metadata instrumentu a historii demo dealů cTrader...";
            metadata = await _api.LoadInstrumentFinancialMetadataAsync(
                _accountId, _instrument.Id, _instrument.Code, cancellation.Token);
            snapshotPersistence = await PersistFinancialConditionSnapshotAsync(metadata);
            history = await _api.LoadDemoDealHistoryAsync(
                _accountId, _instrument.Id, _instrument.Code, fromUtc, toUtcExclusive, cancellation.Token);
            string status = history.Status == "Loaded" ? "Loaded" : "CompletedWithWarnings";
            CTraderFinancialDiagnosticsRunSnapshot snapshot = CTraderFinancialDiagnosticsMapper.CreateRun(
                runId, _accountId, _instrument.Id, _instrument.Code, startedAtUtc, DateTimeOffset.UtcNow,
                fromUtc, toUtcExclusive, status, history.Error, metadata, history, _instrument.Name,
                snapshotPersistence);
            exporter.Write(directory, snapshot);
            if (!IsDisposed)
            {
                lblStatus.Text = snapshot.Status == "Loaded"
                    ? $"Diagnostika finančních metadat a demo dealů dokončena: {directory}"
                    : $"Diagnostika dokončena s upozorněním ({snapshot.Status}): {snapshot.Error} {directory}";
                MessageBox.Show(this,
                $"Read-only běh {snapshot.RunId}; exportováno {history.IncludedDealCount} dealů ({history.MatchingDealCount} potvrzeno pro symbol, {history.UnverifiedSymbolAssociationCount} bez SymbolId) z {history.ApiResponseDealCount} záznamů API.\n" +
                    $"Stav běhu: {snapshot.Status}; stav historie: {history.Status}{(snapshot.Error is null ? "" : $"\n{snapshot.Error}")}\n{directory}",
                    "Diagnostika financí a dealů", MessageBoxButtons.OK,
                    snapshot.Status == "Loaded" ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            string? diagnosticWriteError = directory is null ? null : TryWriteFinancialDiagnosticsFailure(
                exporter, directory, runId, fromUtc, toUtcExclusive, startedAtUtc, metadata, history,
                "Cancelled", "Diagnostiku zrušil uživatel.", snapshotPersistence);
            if (!IsDisposed)
            {
                lblStatus.Text = directory is null ? "Diagnostika financí/dealů zrušena." : $"Diagnostika zrušena; neúplný běh: {directory}";
                if (diagnosticWriteError is not null)
                    MessageBox.Show(this, $"Export byl zrušen, ale diagnostický soubor se nepodařilo zapsat: {diagnosticWriteError}",
                        "Chyba zápisu diagnostiky", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        catch (Exception exception)
        {
            string failureStatus = exception switch
            {
                CTraderApiResponseException => "ApiError",
                TimeoutException => "Timeout",
                _ => "Failed"
            };
            string? diagnosticWriteError = directory is null ? null : TryWriteFinancialDiagnosticsFailure(
                exporter, directory, runId, fromUtc, toUtcExclusive, startedAtUtc, metadata, history,
                failureStatus, exception.Message, snapshotPersistence);
            if (!IsDisposed)
            {
                lblStatus.Text = directory is null ? $"Diagnostika financí/dealů selhala ({failureStatus})." : $"Diagnostika selhala ({failureStatus}); chyba je v exportu: {directory}";
                MessageBox.Show(this, $"Read-only diagnostika financí/dealů selhala: {exception.Message}" +
                    (directory is null ? "" : $"\nDiagnostika: {directory}") +
                    (diagnosticWriteError is null ? "" : $"\nZápis diagnostiky také selhal: {diagnosticWriteError}"),
                    "Chyba diagnostiky", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _dealExportCancellation = null;
            cancellation.Dispose();
            if (!IsDisposed)
            {
                _btnExportDeals.Text = "Exportovat diagnostiku financí/dealů (read-only)";
                SetBusy(false);
            }
        }
    }

    private async void btnExportSnapshotAudit_Click(object? sender, EventArgs e)
    {
        if (_simulationCancellation is not null || _dealExportCancellation is not null ||
            _historyDiagnosticsCancellation is not null || _snapshotAuditInProgress)
            return;

        using var dialog = new FolderBrowserDialog
        {
            Description = "Vyber adresář pro read-only export historie finančních snapshotů.",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        _snapshotAuditInProgress = true;
        SetBusy(true);
        try
        {
            lblStatus.Text = "Čtu historii finančních snapshotů ze SQLite v režimu pouze pro čtení...";
            FinancialConditionSnapshotAuditDatabaseData databaseData =
                await HistoryDatabase.ReadFinancialConditionSnapshotAuditDataAsync(_database.DatabasePath);
            FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
                databaseData, DateTimeOffset.UtcNow);
            string exportDirectory = Path.Combine(dialog.SelectedPath,
                $"snapshot-audit-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}");
            new FinancialConditionSnapshotAuditExporter().Write(exportDirectory, report);
            lblStatus.Text = $"Read-only audit finančních snapshotů dokončen: {exportDirectory}";
            _diagnosticLog?.Invoke($"Read-only audit snapshotů: {report.InstrumentCount} instrumentů, " +
                $"{report.SnapshotCount} snapshotů, {report.TotalObservationCount} pozorování; " +
                $"chyby konzistence {report.InvalidValueCount + report.InconsistentRawAndDecodedValueCount}. " +
                "Historická účinnost podmínek není známa.");
            MessageBox.Show(this,
                $"Audit dokončen bez připojení k cTraderu. Exportováno {report.InstrumentCount} instrumentů, " +
                $"{report.SnapshotCount} snapshotů a {report.TotalObservationCount} pozorování.\n" +
                $"Databáze: {_database.DatabasePath}\nExport: {exportDirectory}",
                "Audit historie finančních snapshotů", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            _diagnosticLog?.Invoke("Read-only audit finančních snapshotů selhal: " + exception.Message);
            if (!IsDisposed && !Disposing)
            {
                lblStatus.Text = "Audit historie finančních snapshotů selhal.";
                MessageBox.Show(this, exception.Message, "Chyba auditu snapshotů",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _snapshotAuditInProgress = false;
            if (!IsDisposed && !Disposing)
                SetBusy(false);
        }
    }

    private async Task<FinancialConditionSnapshotPersistenceStatus> PersistFinancialConditionSnapshotAsync(
        CTraderInstrumentFinancialMetadataSnapshot snapshot)
    {
        FinancialConditionSnapshotSaveResult saveResult;
        try
        {
            saveResult = await _database.SaveInstrumentFinancialConditionSnapshotsAsync([snapshot]);
        }
        catch (Exception exception)
        {
            _diagnosticLog?.Invoke("Upozornění: finanční metadata nebyla uložena do SQLite; diagnostika pokračuje. " +
                exception.Message);
            return new FinancialConditionSnapshotPersistenceStatus
            {
                Succeeded = false,
                Error = exception.Message
            };
        }

        try
        {
            InstrumentFinancialConditionSnapshotHistorySummary history =
                await _database.GetInstrumentFinancialConditionSnapshotHistorySummaryAsync(snapshot.AccountId, snapshot.SymbolId);
            var status = new FinancialConditionSnapshotPersistenceStatus
            {
                Succeeded = true,
                NewSnapshotCount = saveResult.NewSnapshotCount,
                ReobservedSnapshotCount = saveResult.ReobservedSnapshotCount,
                HistorySnapshotCount = history.SnapshotCount,
                LatestCapturedAtUtc = history.LatestCapturedAtUtc,
                LastObservedAtUtc = history.LastObservedAtUtc
            };
            _diagnosticLog?.Invoke($"Finanční snapshot {snapshot.InstrumentCode}: " +
                $"uložení OK; historie {history.SnapshotCount} verze/verzí, naposledy zachyceno " +
                $"{history.LatestCapturedAtUtc:O}, pozorováno {history.LastObservedAtUtc:O}.");
            return status;
        }
        catch (Exception exception)
        {
            _diagnosticLog?.Invoke("Finanční snapshot byl uložen, ale souhrn historie se nepodařilo načíst: " +
                exception.Message);
            return new FinancialConditionSnapshotPersistenceStatus
            {
                Succeeded = true,
                NewSnapshotCount = saveResult.NewSnapshotCount,
                ReobservedSnapshotCount = saveResult.ReobservedSnapshotCount,
                Error = "Snapshot uložen; čtení souhrnu historie selhalo: " + exception.Message
            };
        }
    }

    private string? TryWriteFinancialDiagnosticsFailure(
        CTraderFinancialDiagnosticsExporter exporter,
        string directory,
        Guid runId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        DateTimeOffset startedAtUtc,
        CTraderInstrumentFinancialMetadataSnapshot? metadata,
        CTraderDealHistorySnapshot? history,
        string status,
        string error,
        FinancialConditionSnapshotPersistenceStatus? snapshotPersistence)
    {
        try
        {
            DateTimeOffset completedAtUtc = DateTimeOffset.UtcNow;
            history ??= new CTraderDealHistorySnapshot
            {
                Status = status,
                AccountId = _accountId,
                SymbolId = _instrument.Id,
                InstrumentCode = _instrument.Code,
                AccountCurrency = _accountCurrency,
                RequestedFromUtc = fromUtc,
                RequestedToUtcExclusive = toUtcExclusive,
                StartedAtUtc = startedAtUtc,
                CompletedAtUtc = completedAtUtc,
                Error = error,
                Deals = []
            };
            CTraderFinancialDiagnosticsRunSnapshot snapshot = CTraderFinancialDiagnosticsMapper.CreateRun(
                runId, _accountId, _instrument.Id, _instrument.Code, startedAtUtc, completedAtUtc,
                fromUtc, toUtcExclusive, status, error, metadata, history, _instrument.Name,
                snapshotPersistence);
            exporter.Write(directory, snapshot);
            return null;
        }
        catch (Exception writeException)
        {
            return writeException.Message;
        }
    }

    private async Task RunSimulationAsync(bool optimize)
    {
        if (_simulationCancellation is not null || _historyDiagnosticsCancellation is not null || _dealExportCancellation is not null)
            return;

        var cancellation = new CancellationTokenSource();
        _simulationCancellation = cancellation;
        CancellationToken cancellationToken = cancellation.Token;
        var totalTimer = Stopwatch.StartNew();
        var phaseTimings = new Dictionary<string, TimeSpan>(StringComparer.Ordinal);
        HistoricalFxCacheLoadResult? fxCacheDiagnostics = null;
        int sqliteM1ReadCount = 0;
        int sqliteM1CandleCount = 0;
        int historicalM1ApiRequestCount = 0;
        _historyVerification = null;
        string runOutcome = "dokončeno";
        _expectedMarginResults.Clear();
        _expectedMarginRequestCount = 0;
        try
        {
            SetBusy(true);
            lblStatus.Text = "Načítám historická M1 data...";
            var fromDate = dtpFromDate.Value.Date;
            var toDate = dtpToDate.Value.Date;
            if (toDate < fromDate)
                throw new InvalidOperationException("Datum simulace do nesmí být před datem od.");
            var from = fromDate.ToUniversalTime();
            DateTime toExclusive = toDate.AddDays(1).ToUniversalTime();
            DateTime to = toExclusive.AddTicks(-1);

            SaveParameters();
            bool wasApiConnected = _api.IsConnected;
            lblStatus.Text = wasApiConnected
                ? "Připravuji simulaci..."
                : "Obnovuji spojení s cTraderem...";
            await _api.EnsureConnectedAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (!wasApiConnected)
            {
                _appConfig.ProtectedRefreshToken = ConfigStore.Protect(_api.GetRefreshTokenFromLastConnection());
                _persistConfiguration();
            }

            RefreshInstrumentMetadataFromApi();
            TradingCalendarSnapshot? tradingCalendar = _instrument.FinancialMetadata?.TradingCalendar;
            BacktestM1HistoryLoadResult historyLoad = await new BacktestM1HistoryLoader().LoadFromSqliteAsync(
                _database, _accountId, _instrument.Id, from, toExclusive, tradingCalendar, cancellationToken);
            phaseTimings["SQLite instrument M1 query"] = historyLoad.CandleReadElapsed;
            phaseTimings["SQLite instrument coverage query"] = historyLoad.CoverageReadElapsed;
            phaseTimings["M1 integrita v paměti"] = historyLoad.IntegrityCheckElapsed;
            sqliteM1ReadCount = historyLoad.SqliteCandleReadCount;
            sqliteM1CandleCount = historyLoad.Candles.Count;
            historicalM1ApiRequestCount = historyLoad.HistoricalApiRequestCount;
            IReadOnlyList<CandleRow> candles = historyLoad.Candles;
            _candles = candles;
            _historyVerification = historyLoad.Verification;
            if (candles.Count == 0)
                throw new InvalidOperationException(
                    BuildHistoryAvailabilityMessage(from, toExclusive, _historyVerification));
            if (_historyVerification.Status == M1HistoryCompletenessStatus.Incomplete)
            {
                DialogResult decision = MessageBox.Show(this,
                    BuildHistoryAvailabilityMessage(from, toExclusive, _historyVerification) +
                    "\n\nPokračovat pouze se svíčkami již uloženými v SQLite? Pro doplnění použijte Konfigurace → Dočíst sledovanou historii.",
                    "Neúplná historie M1", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (decision != DialogResult.Yes)
                {
                    runOutcome = "zastaveno kvůli neúplné lokální historii";
                    lblStatus.Text = "Simulace zastavena. " + BuildHistoryAvailabilityMessage(from, toExclusive,
                        _historyVerification);
                    return;
                }
            }
            if (_instrument.SpreadPips <= 0m)
                throw new InvalidOperationException(
                    $"Instrument {_instrument.Code}: chybí kladný explicitně nastavený modelový spread. Backtest nepoužije nulový spread jako implicitní náhradu; nastav spread v konfiguraci instrumentu.");
            _accountCurrency = _api.AccountCurrency;
            string accountCurrency = _accountCurrency;
            if (string.IsNullOrWhiteSpace(accountCurrency))
                throw new InvalidOperationException($"Instrument {_instrument.Code}: chybí měna depozitního účtu z cTraderu.");
            if (!accountCurrency.Equals("EUR", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Instrument {_instrument.Code}: marže a kapitál backtestu jsou v EUR, ale cTrader vrací účetní měnu {accountCurrency}; převod kapitálu pro sizing není implementován.");
            if (string.IsNullOrWhiteSpace(_instrument.BaseAssetCode))
                throw new InvalidOperationException($"Instrument {_instrument.Code}: cTrader neposkytl BaseAssetCode.");
            if (string.IsNullOrWhiteSpace(_instrument.QuoteAssetCode))
                throw new InvalidOperationException($"Instrument {_instrument.Code}: cTrader neposkytl QuoteAssetCode.");
            if (_instrument.ContractSizePerLot is not > 0m)
                throw new InvalidOperationException($"Instrument {_instrument.Code}: cTrader neposkytl platný LotSize pro ověřenou velikost kontraktu na lot.");
            if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
                _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
                throw new InvalidOperationException($"Instrument {_instrument.Code}: chybí platná objemová metadata LotSize/MinVolume/MaxVolume/StepVolume.");

            TimeSpan historicalFxMaximumAge = TimeSpan.FromDays(7);
            var historicalFx = await LoadHistoricalCurrencyRatesAsync(
                _instrument.QuoteAssetCode, accountCurrency, from, to, candles,
                historicalFxMaximumAge, cancellationToken);
            phaseTimings["zajištění FX historie + kontrola kurzu"] = historicalFx.PreparationElapsed;
            HistoricalCurrencyRateSeries? historicalCurrencyRates = historicalFx.Rates;
            fxCacheDiagnostics = historicalFx.CacheDiagnostics;
            historicalM1ApiRequestCount += fxCacheDiagnostics?.NetworkRequestCount ?? 0;
            cancellationToken.ThrowIfCancellationRequested();
            decimal requestedMarginEur = _freeMarginEur * nudMarginPercent.Value / 100m;
            var sizingTimer = Stopwatch.StartNew();
            InstrumentLeverageProfile leverageProfile = await _api.GetInstrumentLeverageProfileAsync(_instrument.Id);
            _currentLeverageProfile = leverageProfile;
            cancellationToken.ThrowIfCancellationRequested();
            _lotMarginOptions = await LoadLotMarginOptionsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var selectedSizing = await SelectLotMarginAsync(requestedMarginEur, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            UpdateLotSizingHeader(requestedMarginEur, nudMarginPercent.Value, selectedSizing);
            sizingTimer.Stop();
            phaseTimings["sizing + ExpectedMargin"] = sizingTimer.Elapsed;
            decimal effectiveLeverage = leverageProfile.EffectiveConservativeLeverage;
            cancellationToken.ThrowIfCancellationRequested();
            var parameters = new ReversalStrategyParameters
            {
                StrategyType = cboStrategyType.SelectedIndex == 1 ? "ReversalEntry" : "TrendContinuation",
                MarginPerTradeEur = selectedSizing.MarginEur,
                ExpectedBuyMarginEur = selectedSizing.BuyMarginEur,
                ExpectedSellMarginEur = selectedSizing.SellMarginEur,
                ExpectedMarginVolume = selectedSizing.Volume,
                ExpectedMarginRawBuy = selectedSizing.RawBuyMargin,
                ExpectedMarginRawSell = selectedSizing.RawSellMargin,
                ExpectedMarginMoneyDigits = selectedSizing.MoneyDigits,
                EntryMoveEur = nudEntryMove.Value,
                ReversalMoveEur = nudReversalMove.Value,
                LookbackMinutes = (int)nudLookbackMinutes.Value,
                SpreadPips = _instrument.SpreadPips,
                SpreadPrice = ConvertSpreadPipsToPrice(_instrument.SpreadPips),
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
                Volume = selectedSizing.Volume,
                LotSize = _instrument.LotSize,
                MinVolume = _instrument.MinVolume,
                MaxVolume = _instrument.MaxVolume,
                StepVolume = _instrument.StepVolume,
                ContractSizePerLot = _instrument.ContractSizePerLot.Value,
                InstrumentCode = _instrument.Code,
                QuoteCurrency = _instrument.QuoteAssetCode,
                AccountCurrency = accountCurrency,
                HistoricalCurrencyRates = historicalCurrencyRates,
                HistoricalCurrencyRateMaximumAge = historicalFxMaximumAge,
                InstrumentMetadataFromCTrader = _instrument.FinancialMetadata is
                    { RawLotSizeProtocol: > 0, MeasurementUnits: { Length: > 0 } },
                CommissionStatus = GetCommissionStatus(_instrument.FinancialMetadata),
                PnlConversionFeeStatus = GetPnlConversionFeeStatus(_instrument.FinancialMetadata,
                    _instrument.QuoteAssetCode, accountCurrency),
                PipPosition = _instrument.PipPosition ?? 0,
                Digits = _instrument.Digits,
                SwapFree = _swapFree,
                IncludePreviousTradePeriod = chkIncludePreviousTradePeriod.Checked,
                StopLossEur = _instrument.StopLossEur,
                TakeProfitEur = nudTakeProfit.Value,
                TrailingStopEur = nudTrailingStop.Value,
                ConcurrentTrades = (int)nudConcurrentTrades.Value
            };
            var backtester = new ReversalBacktester();

            if (optimize)
            {
                decimal[] optimizationMarginTargets =
                [
                    Math.Max(0.01m, requestedMarginEur * 0.5m),
                    requestedMarginEur,
                    Math.Min(_freeMarginEur, requestedMarginEur * 1.5m)
                ];
                optimizationMarginTargets = optimizationMarginTargets.Distinct().ToArray();
                var optimizationSizingOptions = new List<LotMarginOption>();
                var optimizationSizingTimer = Stopwatch.StartNew();
                foreach (decimal target in optimizationMarginTargets)
                {
                    optimizationSizingOptions.Add(await SelectLotMarginAsync(target, cancellationToken));
                    cancellationToken.ThrowIfCancellationRequested();
                }
                optimizationSizingTimer.Stop();
                phaseTimings["sizing + ExpectedMargin"] += optimizationSizingTimer.Elapsed;

                var validSizingOptions = optimizationSizingOptions
                    .Select(option => new BacktestSizingOption(option.MarginEur, option.Volume))
                    .Distinct()
                    .ToArray();
                var optimizationTimer = Stopwatch.StartNew();
                var optimized = await Task.Run(() => backtester.Optimize(candles, _freeMarginEur, parameters,
                    (int)nudCombinationCount.Value, validSizingOptions, requestedMarginEur, cancellationToken),
                    cancellationToken);
                optimizationTimer.Stop();
                phaseTimings["optimalizace"] = optimizationTimer.Elapsed;
                SaveGridWidths(gridOptimization, "OptimizationColumnWidthsV2");
                gridOptimization.DataSource = new BindingList<OptimizationRow>([.. optimized.Select(r => new OptimizationRow
                {
                    Parameters = r.Parameters,
                    MarginPercent = r.Parameters.MarginPerTradeEur / _freeMarginEur * 100m,
                    MarginEur = r.Parameters.MarginPerTradeEur,
                    Lots = r.Parameters.Volume / (decimal)_instrument.LotSize,
                    EntryMoveEur = r.Parameters.EntryMoveEur,
                    ReversalMoveEur = r.Parameters.ReversalMoveEur,
                    LookbackMinutes = r.Parameters.LookbackMinutes,
                    IncludePreviousTradePeriod = r.Parameters.IncludePreviousTradePeriod,
                    TakeProfitEur = r.Parameters.TakeProfitEur,
                    TrailingStopEur = r.Parameters.TrailingStopEur,
                    ConcurrentTrades = r.Parameters.ConcurrentTrades,
                    NetProfitEur = r.NetProfitEur,
                    ReturnPercent = r.ReturnPercent,
                    Trades = r.TradeCount,
                    WinRatePercent = r.WinRatePercent,
                    MaximumDrawdownEur = r.MaximumDrawdownEur
                })]);
                SetOptimizationColumn(nameof(OptimizationRow.MarginPercent), "Marže (% kapitálu)");
                SetOptimizationColumn(nameof(OptimizationRow.MarginEur), "Odhad marže cTrader (EUR)");
                SetOptimizationColumn(nameof(OptimizationRow.Lots), "Šarže (loty)");
                gridOptimization.Columns[nameof(OptimizationRow.Lots)]!.DefaultCellStyle.Format = "0.##########";
                SetOptimizationColumn("EntryMoveEur", "První pohyb (EUR)");
                SetOptimizationColumn(nameof(OptimizationRow.ReversalMoveEur), "Druhý pohyb (EUR)");
                gridOptimization.Columns[nameof(OptimizationRow.ReversalMoveEur)]!.Visible = parameters.StrategyType == "ReversalEntry";
                SetOptimizationColumn("LookbackMinutes", "Max. stáří ref. (min)");
                SetOptimizationColumn(nameof(OptimizationRow.IncludePreviousTradePeriod), "Zahrnout předchozí období");
                ApplyGridFormatting(gridOptimization, [nameof(OptimizationRow.MarginEur), "EntryMoveEur", "TakeProfitEur", "TrailingStopEur", "NetProfitEur", "MaximumDrawdownEur"], "OptimizationColumnWidthsV2");
                gridOptimization.SelectionChanged -= gridOptimization_SelectionChanged;
                gridOptimization.SelectionChanged += gridOptimization_SelectionChanged;
                _btnApplyOptimization.Enabled = gridOptimization.Rows.Count > 0;
                lblStatus.Text = $"Optimalizace dokončena: otestováno {optimized.Count:N0} kombinací (limit {nudCombinationCount.Value:N0}); zobrazeny jsou všechny výsledky.";

                var best = optimized[0];
                nudMarginPercent.Value = Math.Clamp(best.Parameters.MarginPerTradeEur / _freeMarginEur * 100m,
                    nudMarginPercent.Minimum, nudMarginPercent.Maximum);
                nudEntryMove.Value = best.Parameters.EntryMoveEur;
                nudReversalMove.Value = best.Parameters.ReversalMoveEur;
                nudLookbackMinutes.Value = best.Parameters.LookbackMinutes;
                nudTakeProfit.Value = best.Parameters.TakeProfitEur;
                nudTrailingStop.Value = best.Parameters.TrailingStopEur;
                nudConcurrentTrades.Value = best.Parameters.ConcurrentTrades;
                UpdateLotSizingHeader(best.Parameters.MarginPerTradeEur,
                    best.Parameters.MarginPerTradeEur / _freeMarginEur * 100m,
                    GetSizingForVolume(best.Parameters.Volume));

                var bestRunTimer = Stopwatch.StartNew();
                var bestResult = await Task.Run(() => backtester.Run(candles, _freeMarginEur,
                    best.Parameters, cancellationToken), cancellationToken);
                bestRunTimer.Stop();
                phaseTimings["závěrečný backtest"] = bestRunTimer.Elapsed;
                bestResult.HistoricalM1Verification = _historyVerification;
                ShowResult(bestResult, leverageProfile);
                string marginScenarios = string.Join("; ", optimizationMarginTargets.Zip(optimizationSizingOptions,
                    (target, option) => $"cíl {target:N2} EUR → {option.Lots:G29} lot / {option.MarginEur:N2} EUR"));
                lblResult.Text = $"Optimalizace: otestováno {optimized.Count:N0} kombinací; zobrazeno {optimized.Count:N0} výsledků.\n" +
                    $"Testované úrovně marže: {marginScenarios}\n\n" + lblResult.Text;
                lblStatus.Text = BuildSimulationStatus(candles.Count, best.Parameters) +
                    $" Otestováno {optimized.Count:N0} kombinací; výsledky jsou seřazeny podle výnosu.";
            }
            else
            {
                var backtestTimer = Stopwatch.StartNew();
                var result = await Task.Run(() => backtester.Run(candles, _freeMarginEur,
                    parameters, cancellationToken), cancellationToken);
                backtestTimer.Stop();
                phaseTimings["vlastní backtest"] = backtestTimer.Elapsed;
                result.HistoricalM1Verification = _historyVerification;
                ShowResult(result, leverageProfile);
                lblStatus.Text = BuildSimulationStatus(candles.Count, parameters);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            runOutcome = "zrušeno";
        }
        catch (Exception ex) when (IsDisposed || Disposing)
        {
            runOutcome = "chyba při zavření okna";
            System.Diagnostics.Debug.WriteLine(ex);
        }
        catch (Exception ex)
        {
            runOutcome = "chyba: " + ex.Message;
            lblStatus.Text = "Simulace se nezdařila: " + ex.Message;
            MessageBox.Show(this, ex.ToString(), "Chyba simulace", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            totalTimer.Stop();
            phaseTimings["celkem"] = totalTimer.Elapsed;
            _diagnosticLog?.Invoke(BuildPhaseTimingSummary(phaseTimings, fxCacheDiagnostics,
                _expectedMarginRequestCount, runOutcome, sqliteM1ReadCount,
                historicalM1ApiRequestCount, sqliteM1CandleCount));
            if (ReferenceEquals(_simulationCancellation, cancellation))
                _simulationCancellation = null;
            if (!IsDisposed && !Disposing)
                SetBusy(false);
            cancellation.Dispose();
        }
    }

    private Task<string> CaptureApiComparisonAsync(
        HistoricalM1DiagnosticsExporter diagnosticsExporter,
        HistoricalM1DiagnosticsRun diagnosticsRun,
        CancellationToken cancellationToken,
        HistoricalM1VerificationSnapshot? verificationAfter = null)
    {
        InstrumentCatalogItem? apiSymbol = _api.Symbols.FirstOrDefault(symbol => symbol.Id == _instrument.Id);
        return diagnosticsExporter.CaptureCurrentApiComparisonAsync(
            _database,
            diagnosticsRun,
            _api.AccountId,
            apiSymbol?.Id ?? 0,
            apiSymbol?.Code ?? "",
            _api.IsConnected && _api.IsDemoAccount,
            (requestFrom, requestTo, token, metrics) => _api.LoadM1Async(
                _instrument.Id,
                requestFrom,
                requestTo,
                message =>
                {
                    if (!IsDisposed && !Disposing)
                        lblStatus.Text = message;
                },
                token,
                metrics),
            cancellationToken,
            verificationAfter);
    }

    private async Task RunHistoryDiagnosticsAsync(CancellationToken cancellationToken)
    {
        DateTime fromDate = dtpFromDate.Value.Date;
        DateTime toDate = dtpToDate.Value.Date;
        if (toDate < fromDate)
            throw new InvalidOperationException("Datum simulace do nesmí být před datem od.");
        DateTime fromUtc = fromDate.ToUniversalTime();
        DateTime toUtcExclusive = toDate.AddDays(1).ToUniversalTime();

        bool wasApiConnected = _api.IsConnected;
        await _api.EnsureConnectedAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (!wasApiConnected)
        {
            _appConfig.ProtectedRefreshToken = ConfigStore.Protect(_api.GetRefreshTokenFromLastConnection());
            _persistConfiguration();
        }
        RefreshInstrumentMetadataFromApi();

        var exporter = new HistoricalM1DiagnosticsExporter();
        HistoricalM1DiagnosticsRun diagnosticsRun = await exporter.CaptureBeforeAsync(
            _database, _accountId, _instrument.Id, _instrument.Code, _instrument.Name,
            fromUtc, toUtcExclusive, _instrument.FinancialMetadata?.TradingCalendar, cancellationToken);
        HistoricalM1IntegrityLoadResult historyIntegrity;
        try
        {
            historyIntegrity = await new HistoricalM1IntegrityService().CheckAndRepairAsync(
                _database,
                _accountId,
                _instrument.Id,
                _instrument.Code,
                fromUtc,
                toUtcExclusive,
                _instrument.FinancialMetadata?.TradingCalendar,
                (requestFrom, requestTo, token) => _api.LoadM1Async(
                    _instrument.Id,
                    requestFrom,
                    requestTo,
                    message =>
                    {
                        if (!IsDisposed && !Disposing)
                            lblStatus.Text = message;
                    },
                    token),
                cancellationToken);
        }
        catch (Exception checkException)
        {
            Exception? exportException = null;
            try
            {
                await exporter.CaptureAfterAsync(_database, diagnosticsRun,
                    "CheckAndRepairAsync selhalo: " + checkException.Message, CancellationToken.None);
            }
            catch (Exception exception)
            {
                exportException = exception;
            }
            try
            {
                await CaptureApiComparisonAsync(exporter, diagnosticsRun, cancellationToken);
            }
            catch (Exception exception)
            {
                exportException = exportException is null
                    ? exception
                    : new AggregateException(exportException, exception);
            }
            if (exportException is not null)
            {
                throw new AggregateException("Kontrola historie selhala a její diagnostický export se také nezdařil.",
                    checkException, exportException);
            }
            throw;
        }

        await exporter.CaptureAfterAsync(_database, diagnosticsRun,
            $"CheckAndRepairAsync dokončeno: {historyIntegrity.Verification.StatusText}. " +
            historyIntegrity.Verification.Diagnostic, CancellationToken.None);
        string apiComparisonStatus = await CaptureApiComparisonAsync(
            exporter, diagnosticsRun, cancellationToken, historyIntegrity.Verification);
        _diagnosticLog?.Invoke($"M1 cTrader comparison: {apiComparisonStatus}; diagnostics: {diagnosticsRun.DirectoryPath}");
        lblStatus.Text = $"Diagnostika M1: {historyIntegrity.Verification.StatusText}; porovnání cTraderu {apiComparisonStatus}; " +
            $"export: {diagnosticsRun.DirectoryPath}";
    }

    private string BuildHistoryAvailabilityMessage(
        DateTime fromUtc,
        DateTime toUtcExclusive,
        HistoricalM1VerificationSnapshot verification)
    {
        string observedRange = verification.FirstCandleUtc is DateTime first &&
            verification.LastCandleUtc is DateTime last
                ? $"pozorované M1 řádky {first:O} až {last:O} UTC ({verification.LoadedCandleCount:N0} svíček)"
                : "v požadovaném intervalu nejsou v SQLite žádné M1 řádky";
        return $"Instrument {_instrument.Code}; požadováno [{fromUtc:O}, {toUtcExclusive:O}) UTC; " +
            $"{observedRange}; ověření {verification.StatusText}: {verification.Diagnostic} " +
            "Běžná simulace historii nestahuje; případné doplnění spusťte na záložce Konfigurace tlačítkem „Dočíst sledovanou historii“.";
    }

    private string BuildHistoryAvailabilitySummary()
    {
        if (_historyVerification is null)
            return "Ověření rozsahu M1 není k dispozici.";
        return BuildHistoryAvailabilityMessage(_historyVerification.FromUtc,
            _historyVerification.ToUtcExclusive, _historyVerification);
    }

    private void RefreshInstrumentMetadataFromApi()
    {
        var metadata = _api.Symbols.FirstOrDefault(symbol => symbol.Id == _instrument.Id)
            ?? throw new InvalidOperationException($"Instrument {_instrument.Code} (ID {_instrument.Id}) není v aktuálním cTrader katalogu.");

        _instrument.Code = metadata.Code;
        _instrument.Name = metadata.Name;
        _instrument.Description = metadata.Description;
        _instrument.Digits = metadata.Digits;
        _instrument.PipPosition = metadata.PipPosition;
        _instrument.LotSizeUnits = metadata.LotSizeUnits;
        _instrument.BaseAssetCode = metadata.BaseAssetCode;
        _instrument.QuoteAssetCode = metadata.QuoteAssetCode;
        _instrument.ContractSizePerLot = metadata.ContractSizePerLot;
        _instrument.QuoteToAccountCurrencyRate = null;
        _instrument.MinVolume = metadata.MinVolume;
        _instrument.MaxVolume = metadata.MaxVolume;
        _instrument.StepVolume = metadata.StepVolume;
        _instrument.LotSize = metadata.LotSize;
        _instrument.FinancialMetadata = metadata.FinancialMetadata;
        if (metadata.SwapLong.HasValue) _instrument.SwapLong = metadata.SwapLong;
        if (metadata.SwapShort.HasValue) _instrument.SwapShort = metadata.SwapShort;
        if (!string.IsNullOrWhiteSpace(metadata.SwapCalculationType)) _instrument.SwapCalculationType = metadata.SwapCalculationType;
        if (metadata.SwapRollover3Days.HasValue) _instrument.SwapRollover3Days = metadata.SwapRollover3Days;
        if (metadata.SwapPeriodHours.HasValue) _instrument.SwapPeriodHours = metadata.SwapPeriodHours;
        if (metadata.SwapTimeMinutes.HasValue) _instrument.SwapTimeMinutes = metadata.SwapTimeMinutes;
        if (metadata.ChargeSwapAtWeekends.HasValue) _instrument.ChargeSwapAtWeekends = metadata.ChargeSwapAtWeekends;
        _persistConfiguration();
    }

    private async Task<(HistoricalCurrencyRateSeries? Rates, HistoricalFxCacheLoadResult? CacheDiagnostics,
        TimeSpan PreparationElapsed)> LoadHistoricalCurrencyRatesAsync(
        string quoteCurrency, string accountCurrency, DateTime fromUtc, DateTime toUtc,
        IReadOnlyList<CandleRow> simulationCandles, TimeSpan maximumRateAge,
        CancellationToken cancellationToken)
    {
        if (quoteCurrency.Equals(accountCurrency, StringComparison.OrdinalIgnoreCase))
            return (null, null, TimeSpan.Zero);

        var conversionSymbol = CurrencyConversionResolver.ResolveQuoteToAccount(
            quoteCurrency, accountCurrency, _api.Symbols);
        if (conversionSymbol is null)
            throw new InvalidOperationException(
                $"Instrument {_instrument.Code}: v cTrader katalogu chybí přímý nebo obrácený měnový pár {quoteCurrency}/{accountCurrency} podle asset ID.");

        var preparationTimer = Stopwatch.StartNew();
        (DateTime requiredFromUtc, DateTime requiredToUtcExclusive) = HistoricalFxHistoryCache.GetRequiredRange(
            new DateTimeOffset(fromUtc), new DateTimeOffset(toUtc));
        string conversionDirection = conversionSymbol.Inverse ? "obrácená" : "přímá";
        lblStatus.Text = $"FX {conversionSymbol.Instrument.Code} (SymbolId {conversionSymbol.Instrument.Id}, {conversionDirection}), " +
            $"požadovaný rozsah [{requiredFromUtc:O}, {requiredToUtcExclusive:O}) UTC; načítám cache a chybějící historii...";
        var cacheResult = await HistoricalFxHistoryCache.LoadAsync(_database, _accountId,
            conversionSymbol.Instrument.Id, conversionSymbol.Instrument.Code,
            new DateTimeOffset(fromUtc), new DateTimeOffset(toUtc),
            (requestFrom, requestToExclusive, token, metrics) => _api.LoadM1Async(
                conversionSymbol.Instrument.Id,
                requestFrom,
                requestToExclusive,
                message =>
                {
                    if (!token.IsCancellationRequested && !IsDisposed && !Disposing)
                        lblStatus.Text = $"FX {conversionSymbol.Instrument.Code} (SymbolId {conversionSymbol.Instrument.Id}): " +
                            $"{message} Dokončené API požadavky {metrics.RequestCount:N0}.";
                },
                token,
                metrics),
            message =>
            {
                if (!cancellationToken.IsCancellationRequested && !IsDisposed && !Disposing)
                    lblStatus.Text = message;
            }, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        HistoricalCurrencyRateSeries? rates = cacheResult.Candles.Count == 0
            ? null
            : new HistoricalCurrencyRateSeries(
                conversionSymbol.Instrument.BaseAssetCode,
                conversionSymbol.Instrument.QuoteAssetCode,
                cacheResult.Candles.Select(candle => new HistoricalFxRate(candle.TimeUtc, candle.Close)),
                conversionSymbol.Instrument.Id,
                conversionSymbol.Instrument.Code,
                conversionSymbol.Inverse);
        HistoricalFxRateAvailabilityFailure? failure = HistoricalFxRateAvailabilityValidator.FindFirstUnavailable(
            rates, quoteCurrency, accountCurrency, simulationCandles.Select(candle => candle.TimeUtc), maximumRateAge);
        if (failure is not null)
            throw new InvalidOperationException(HistoricalFxRateAvailabilityValidator.FormatDiagnostic(
                _instrument.Code, quoteCurrency, accountCurrency, conversionSymbol, cacheResult, failure));

        preparationTimer.Stop();
        HistoricalFxRate? firstRate = rates?.Rates.FirstOrDefault();
        HistoricalFxRate? lastRate = rates?.Rates.LastOrDefault();
        string summary = $"FX {conversionSymbol.Instrument.Code} (SymbolId {conversionSymbol.Instrument.Id}, {conversionDirection}); " +
            $"rozsah [{cacheResult.RequestedFromUtc:O}, {cacheResult.RequestedToUtcExclusive:O}) UTC; " +
            $"cache {cacheResult.CachedCandleCount:N0}, nově staženo {cacheResult.DownloadedCandleCount:N0}, " +
            $"API požadavky {cacheResult.NetworkRequestCount:N0}, po doplnění {cacheResult.Candles.Count:N0}; " +
            $"první svíčka {firstRate?.TimeUtc.ToString("O") ?? "n/d"} / dostupná {firstRate?.AvailableAtUtc.ToString("O") ?? "n/d"}; " +
            $"poslední svíčka {lastRate?.TimeUtc.ToString("O") ?? "n/d"} / dostupná {lastRate?.AvailableAtUtc.ToString("O") ?? "n/d"}; " +
            $"příprava {preparationTimer.Elapsed.TotalSeconds:N1} s.";
        lblStatus.Text = summary;
        _diagnosticLog?.Invoke(summary);
        return (rates, cacheResult, preparationTimer.Elapsed);
    }

    private async Task<IReadOnlyList<LotMarginOption>> LoadLotMarginOptionsAsync(CancellationToken cancellationToken)
    {
        if (_instrument.LotSize <= 0 || _instrument.MinVolume <= 0 ||
            _instrument.MaxVolume < _instrument.MinVolume || _instrument.StepVolume <= 0)
            throw new InvalidOperationException("Pro simulaci chybí objemová metadata šarže min/max/krok.");

        long alignedMaxVolume = _instrument.MinVolume +
            (_instrument.MaxVolume - _instrument.MinVolume) / _instrument.StepVolume * _instrument.StepVolume;
        long steps = (alignedMaxVolume - _instrument.MinVolume) / _instrument.StepVolume;
        int intervals = (int)Math.Min(128L, steps);
        var volumes = new SortedSet<long> { _instrument.MinVolume, alignedMaxVolume };
        for (int i = 1; i <= intervals; i++)
        {
            long stepIndex = (long)((decimal)steps * i / intervals);
            volumes.Add(_instrument.MinVolume + stepIndex * _instrument.StepVolume);
        }

        _expectedMarginRequestCount++;
        var estimates = await _api.GetExpectedMarginsAsync(_instrument.Id, volumes.ToArray());
        _expectedMarginResults.AddRange(estimates);
        cancellationToken.ThrowIfCancellationRequested();
        var options = estimates
            .Where(estimate => estimate.Volume >= _instrument.MinVolume && estimate.Volume <= alignedMaxVolume &&
                (estimate.Volume - _instrument.MinVolume) % _instrument.StepVolume == 0)
            .Select(estimate => new LotMarginOption(estimate.Volume,
                estimate.Volume / (decimal)_instrument.LotSize,
                estimate.BuyMargin, estimate.SellMargin, estimate.RawBuyMargin,
                estimate.RawSellMargin, estimate.MoneyDigits))
            .Where(option => option.MarginEur > 0m)
            .GroupBy(option => option.Volume)
            .Select(group => group.First())
            .OrderBy(option => option.Volume)
            .ToArray();
        if (options.Length == 0 || !options.Any(option => option.Volume == _instrument.MinVolume))
        {
            var assessment = ExpectedMarginDiagnostics.AssessMinimumVolume(
                _instrument.MinVolume, _freeMarginEur, _accountCurrency, estimates);
            throw new InvalidOperationException(FormatSizingDiagnostic(assessment.Message));
        }
        return options;
    }

    private async Task<LotMarginOption> SelectLotMarginAsync(
        decimal requestedMarginEur, CancellationToken cancellationToken)
    {
        var options = _lotMarginOptions.ToList();
        long alignedMaxVolume = _instrument.MinVolume +
            (_instrument.MaxVolume - _instrument.MinVolume) / _instrument.StepVolume * _instrument.StepVolume;
        long stepCount = (alignedMaxVolume - _instrument.MinVolume) / _instrument.StepVolume;
        if (stepCount > 128)
        {
            var lower = options.Where(option => option.MarginEur <= requestedMarginEur)
                .OrderBy(option => option.Volume).LastOrDefault();
            var upper = options.Where(option => option.MarginEur > requestedMarginEur &&
                    (lower is null || option.Volume > lower.Volume))
                .OrderBy(option => option.Volume).FirstOrDefault();
            if (lower is not null && upper is not null && upper.MarginEur > lower.MarginEur)
            {
                decimal fraction = Math.Clamp((requestedMarginEur - lower.MarginEur) /
                    (upper.MarginEur - lower.MarginEur), 0m, 1m);
                decimal estimatedVolume = lower.Volume + (upper.Volume - lower.Volume) * fraction;
                decimal estimatedStep = (estimatedVolume - _instrument.MinVolume) / _instrument.StepVolume;
                long floorStep = (long)decimal.Floor(estimatedStep);
                var candidateVolumes = Enumerable.Range(-1, 4)
                    .Select(offset => floorStep + offset)
                    .Where(step => step >= 0 && step <= stepCount)
                    .Select(step => _instrument.MinVolume + step * _instrument.StepVolume)
                    .Where(volume => options.All(option => option.Volume != volume))
                    .Distinct()
                    .ToArray();
                if (candidateVolumes.Length > 0)
                {
                    _expectedMarginRequestCount++;
                    var refinedEstimates = await _api.GetExpectedMarginsAsync(_instrument.Id, candidateVolumes);
                    _expectedMarginResults.AddRange(refinedEstimates);
                    cancellationToken.ThrowIfCancellationRequested();
                    options.AddRange(refinedEstimates
                        .Where(estimate => estimate.Volume >= _instrument.MinVolume && estimate.Volume <= alignedMaxVolume &&
                            (estimate.Volume - _instrument.MinVolume) % _instrument.StepVolume == 0)
                        .Select(estimate => new LotMarginOption(
                            estimate.Volume, estimate.Volume / (decimal)_instrument.LotSize,
                            estimate.BuyMargin, estimate.SellMargin, estimate.RawBuyMargin,
                            estimate.RawSellMargin, estimate.MoneyDigits))
                        .Where(option => option.MarginEur > 0m));
                }
            }
        }

        _lotMarginOptions = options
            .Where(option => option.MarginEur > 0m)
            .GroupBy(option => option.Volume)
            .Select(group => group.First())
            .OrderBy(option => option.Volume)
            .ToArray();

        var affordableOptions = _lotMarginOptions.Where(option => option.MarginEur <= _freeMarginEur).ToArray();
        if (affordableOptions.Length == 0)
        {
            var assessment = ExpectedMarginDiagnostics.AssessMinimumVolume(
                _instrument.MinVolume, _freeMarginEur, _accountCurrency, _expectedMarginResults);
            throw new InvalidOperationException(FormatSizingDiagnostic(assessment.Message));
        }
        return affordableOptions
            .Where(option => option.MarginEur <= requestedMarginEur)
            .OrderByDescending(option => option.MarginEur)
            .ThenByDescending(option => option.Volume)
            .FirstOrDefault() ?? affordableOptions.OrderBy(option => option.Volume).First();
    }

    private LotMarginOption GetSizingForVolume(long volume) => _lotMarginOptions
        .FirstOrDefault(option => option.Volume == volume)
        ?? throw new InvalidOperationException($"Pro API objem {volume} nebyla nalezena odpovídající marže BUY/SELL.");

    private void UpdateLotSizingHeader(decimal requestedMarginEur, decimal percent, LotMarginOption selected)
    {
        string minLots = _instrument.MinLots?.ToString("G29", System.Globalization.CultureInfo.CurrentCulture) ?? "n/d";
        string maxLots = _instrument.MaxLots?.ToString("G29", System.Globalization.CultureInfo.CurrentCulture) ?? "n/d";
        string stepLots = _instrument.StepLots?.ToString("G29", System.Globalization.CultureInfo.CurrentCulture) ?? "n/d";
        lblFreeMargin.Text =
            $"Kapitál simulace: {_freeMarginEur:N2} {_capitalSelection.Currency} ({_capitalSelection.Source}); cíl marže {requestedMarginEur:N2} ({percent:N2} %)\n" +
            $"Šarže: {selected.Lots:G29} lot (min {minLots} – max {maxLots}, krok {stepLots}); cTrader BUY/SELL: {selected.BuyMarginEur:N2}/{selected.SellMarginEur:N2} {_accountCurrency} (použito {selected.MarginEur:N2})";
    }

    private string FormatSizingDiagnostic(string reason)
    {
        var minimumEstimate = _expectedMarginResults.FirstOrDefault(estimate => estimate.Volume == _instrument.MinVolume);
        string estimates = _expectedMarginResults.Count == 0
            ? "žádná ExpectedMargin odpověď"
            : string.Join("; ", _expectedMarginResults.Select(estimate =>
                $"vol={estimate.Volume} ({estimate.Volume / (decimal)Math.Max(1, _instrument.LotSize):G29} lot), BUY={estimate.BuyMargin:N2}, SELL={estimate.SellMargin:N2} {_accountCurrency}, raw={estimate.RawBuyMargin?.ToString() ?? "n/d"}/{estimate.RawSellMargin?.ToString() ?? "n/d"}, MoneyDigits={estimate.MoneyDigits?.ToString() ?? "n/d"}"));
        var validMargins = _expectedMarginResults
            .Where(estimate => estimate.BuyMargin > 0m && estimate.SellMargin > 0m)
            .Select(estimate => Math.Max(estimate.BuyMargin, estimate.SellMargin))
            .ToArray();
        string tiers = _currentLeverageProfile is null
            ? "n/d"
            : string.Join("; ", _currentLeverageProfile.Tiers.Select(tier =>
                $"max USD volume raw={tier.MaxUsdVolumeCents}, leverage raw={tier.RawLeverageCents} ({tier.Leverage:N2})"));
        string minimumBuySell = minimumEstimate is null
            ? "ExpectedMargin pro minimum: nevrácena"
            : $"minimum BUY/SELL={minimumEstimate.BuyMargin:N2}/{minimumEstimate.SellMargin:N2} {_accountCurrency}; raw={minimumEstimate.RawBuyMargin?.ToString() ?? "n/d"}/{minimumEstimate.RawSellMargin?.ToString() ?? "n/d"}; MoneyDigits={minimumEstimate.MoneyDigits?.ToString() ?? "n/d"}";
        string marginBounds = validMargins.Length == 0
            ? "nejnižší platná marže: n/d"
            : $"nejnižší platná konzervativní marže mezi vrácenými objemy: {validMargins.Min():N2} {_accountCurrency}";
        string difference = minimumEstimate is not null &&
            Math.Max(minimumEstimate.BuyMargin, minimumEstimate.SellMargin) > _freeMarginEur
            ? $"; rozdíl proti kapitálu: {Math.Max(minimumEstimate.BuyMargin, minimumEstimate.SellMargin) - _freeMarginEur:N2} {_accountCurrency}"
            : "";
        return reason + Environment.NewLine +
            $"Instrument: Code={_instrument.Code}, Name={_instrument.Name}, SymbolId={_instrument.Id}; účetní měna={_accountCurrency}." + Environment.NewLine +
            $"Kapitál: {_freeMarginEur:N2} {_capitalSelection.Currency}; zdroj={_capitalSelection.Source}; Balance={_capitalSelection.Balance?.ToString("N2") ?? "n/d"}; " +
            $"UsedMargin={(_capitalSelection.UsedMarginIsAvailable ? _capitalSelection.UsedMargin?.ToString("N2") ?? "n/d" : "neověřeno")} ({_capitalSelection.UsedMarginSource}); " +
            $"FreeMargin={_capitalSelection.ReportedFreeMargin?.ToString("N2") ?? "n/d"}; Equity={_capitalSelection.Equity?.ToString("N2") ?? "n/d"}; odhad={_capitalSelection.IsEstimatedFreeMargin}." + Environment.NewLine +
            $"LotSize raw={_instrument.FinancialMetadata?.RawLotSizeProtocol?.ToString() ?? _instrument.LotSize.ToString()}; " +
            $"ContractSizePerLot={_instrument.ContractSizePerLot?.ToString("G29") ?? "n/d"}; MeasurementUnits={_instrument.FinancialMetadata?.MeasurementUnits ?? "n/d"}; " +
            $"Min/Max/Step API volume={_instrument.MinVolume}/{_instrument.MaxVolume}/{_instrument.StepVolume}; " +
            $"minimum={_instrument.MinVolume} API units / {(_instrument.LotSize > 0 ? (_instrument.MinVolume / (decimal)_instrument.LotSize).ToString("G29") : "n/d")} lotu." + Environment.NewLine +
            $"{minimumBuySell}{difference}; {marginBounds}; ExpectedMargin requesty={_expectedMarginRequestCount}; " +
            $"vrácené objemy a marže: {estimates}." + Environment.NewLine +
            $"Páka účtu={_accountLeverage:N2}; konzervativní efektivní páka={_currentLeverageProfile?.EffectiveConservativeLeverage.ToString("N2") ?? "n/d"}; tiers: {tiers}.";
    }

    private void BacktestForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void ShowResult(BacktestResult result, InstrumentLeverageProfile leverageProfile)
    {
        _chart?.SetMeasurementContext(result.Parameters, result.Parameters.MarginPerTradeEur);
        result.SimulationCapitalSource = _capitalSelection.Source;
        result.SimulationCapitalIsEstimated = _capitalSelection.IsEstimatedFreeMargin;
        result.AccountBalance = _capitalSelection.Balance;
        result.AccountBalanceIsAvailable = _capitalSelection.BalanceIsAvailable;
        result.AccountUsedMargin = _capitalSelection.UsedMarginIsAvailable ? _capitalSelection.UsedMargin : null;
        result.AccountUsedMarginIsAvailable = _capitalSelection.UsedMarginIsAvailable;
        result.AccountUsedMarginSource = _capitalSelection.UsedMarginSource;
        result.AccountEquity = _capitalSelection.Equity;
        result.AccountFreeMargin = _capitalSelection.ReportedFreeMargin;
        result.AccountEquitySource = _capitalSelection.EquitySource;
        result.AccountGrossUnrealizedPnl = _capitalSelection.GrossUnrealizedPnl;
        result.AccountNetUnrealizedPnl = _capitalSelection.NetUnrealizedPnl;
        result.AccountUnrealizedPnlIsAvailable = _capitalSelection.UnrealizedPnlIsAvailable;
        result.AccountUnrealizedPnlStatus = _capitalSelection.UnrealizedPnlStatus;
        var parameters = result.Parameters;
        var sizing = GetSizingForVolume(parameters.Volume);
        parameters.MarginPerTradeEur = sizing.MarginEur;
        parameters.ExpectedBuyMarginEur = sizing.BuyMarginEur;
        parameters.ExpectedSellMarginEur = sizing.SellMarginEur;
        parameters.ExpectedMarginVolume = sizing.Volume;
        parameters.ExpectedMarginRawBuy = sizing.RawBuyMargin;
        parameters.ExpectedMarginRawSell = sizing.RawSellMargin;
        parameters.ExpectedMarginMoneyDigits = sizing.MoneyDigits;
        parameters.CommissionStatus = GetCommissionStatus(_instrument.FinancialMetadata);
        parameters.PnlConversionFeeStatus = GetPnlConversionFeeStatus(_instrument.FinancialMetadata,
            _instrument.QuoteAssetCode, _accountCurrency);
        parameters.InstrumentMetadataFromCTrader = _instrument.FinancialMetadata is
            { RawLotSizeProtocol: > 0, MeasurementUnits: { Length: > 0 } };
        string strategyName = parameters.StrategyType == "ReversalEntry" ? "Vstup po obratu" : "Pokračování v trendu";
        string reversalParameter = parameters.StrategyType == "ReversalEntry"
            ? $"; druhý pohyb {parameters.ReversalMoveEur:N2} EUR"
            : "";
        string profitFactor = result.ProfitFactor.HasValue
            ? result.ProfitFactor.Value.ToString("N2")
            : "n/a (bez ztrát)";
        lblResult.Text =
            $"Obchody {result.TradeCount}: +{result.WinningTrades} ({result.WinRatePercent:N1} %), −{result.LosingTrades}, ={result.BreakevenTrades}; stejná M1 {result.SameMinuteExitCount} ({result.SameMinuteExitPercent:N1} %, SL/TP/trail {result.SameMinuteStopLossExitCount}/{result.SameMinuteTakeProfitExitCount}/{result.SameMinuteTrailingStopExitCount}; intra-minutový čas neznámý)\n" +
            $"Zisky {result.TotalWinningProfitEur:N2} EUR (avg/med {result.AverageWinningProfitEur:N2}/{result.MedianWinningProfitEur:N2}); ztráty {result.TotalLosingProfitEur:N2} (avg/med {result.AverageLosingProfitEur:N2}/{result.MedianLosingProfitEur:N2}); PF {profitFactor}\n" +
            $"Výstupy TP {result.TakeProfitExitCount}, trailing {result.TrailingStopExitCount}, SL {result.StopLossExitCount}, konec historie {result.EndOfHistoryExitCount}; současně SL+TP {result.SameCandleStopLossAndTakeProfitCount}\n" +
            $"Doba: 1 min {result.OneMinuteDurationTradeCount}, 2–5 {result.TwoToFiveMinuteDurationTradeCount}, 6–15 {result.SixToFifteenMinuteDurationTradeCount}, >15 {result.OverFifteenMinuteDurationTradeCount}; SL překročeno na vstupním Open {result.StopLossAlreadyCrossedAtEntryOpenCount}\n" +
            $"Čistý P/L {result.NetProfitEur:N2} EUR ({result.ReturnPercent:N2} %), max. drawdown {result.MaximumDrawdownEur:N2}, swap {result.Trades.Sum(trade => trade.SwapEur):N2}; " +
            $"kapitál {result.StartingFreeMarginEur:N2} {_capitalSelection.Currency} ({result.SimulationCapitalSource}{(result.SimulationCapitalIsEstimated ? "; odhad volné marže" : "")}), konečný stav simulace {result.FinalFreeMarginEur:N2} {_capitalSelection.Currency}\n" +
            $">TP 2×/5×/10× {result.ProfitsOverTwoTimesTakeProfitCount}/{result.ProfitsOverFiveTimesTakeProfitCount}/{result.ProfitsOverTenTimesTakeProfitCount}; >SL 2×/5× {result.LossesOverTwoTimesStopLossCount}/{result.LossesOverFiveTimesStopLossCount}; gap {result.GapExitCount}, více úrovní {result.MultipleExitLevelsHitCount}\n" +
            $"Expozice odchylka >±{result.ExposureMismatchThresholdPercent:N0}% {result.MaterialExposureMismatchCount}, FX dokončená svíčka {result.TradesUsingCompletedHistoricalFxCount}, metadata neověřena {result.TradesWithUnverifiedMetadataCount}\n" +
            $"{FormatLargestTrade("Největší zisk", result.LargestWinningTrade)}\n{FormatLargestTrade("Největší ztráta", result.LargestLosingTrade)}\n" +
            $"Marže {parameters.MarginPerTradeEur:N2} EUR, {sizing.Lots:G29} lot, páka 1:{parameters.EffectiveLeverage:N2}; {strategyName}, pohyb {parameters.EntryMoveEur:N2} EUR{reversalParameter}; " +
            $"SL(config) {parameters.StopLossEur:N2}, TP {parameters.TakeProfitEur:N2}, trailing {parameters.TrailingStopEur:N2} EUR; spread {_instrument.SpreadPips:N2} pips ({result.SpreadModel})\n" +
            $"FX: {result.FxStatus}; {result.PricePrecisionStatus}; {result.AmbiguousM1Rule}; {result.SwapStatus}; " +
            $"M1 historie: {_historyVerification?.StatusText ?? "Unverifiable"} — {_historyVerification?.Diagnostic ?? "Ověření nebylo provedeno."}\n" +
            $"{result.CommissionStatus} {result.PnlConversionFeeStatus} {result.ExposureValidationStatus}";

        SaveGridWidths(gridTrades, "BacktestTradeColumnWidthsV2");
        gridTrades.AutoGenerateColumns = true;
        var trades = result.Trades.ToList();
        decimal cumulativeProfit = 0m;
        foreach (var trade in trades)
        {
            trade.ExpectedBuyMarginEur = sizing.BuyMarginEur;
            trade.ExpectedSellMarginEur = sizing.SellMarginEur;
            trade.ExpectedMarginVolume = sizing.Volume;
            trade.ExpectedMarginRawBuy = sizing.RawBuyMargin;
            trade.ExpectedMarginRawSell = sizing.RawSellMargin;
            trade.ExpectedMarginMoneyDigits = sizing.MoneyDigits;
            trade.MeasurementUnits = _instrument.FinancialMetadata?.MeasurementUnits ?? "";
            trade.RawLotSizeProtocol = _instrument.FinancialMetadata?.RawLotSizeProtocol;
            cumulativeProfit += trade.ProfitEur;
            trade.CumulativeProfitEur = cumulativeProfit;
        }
        result.FinancialSnapshot = BuildFinancialSnapshot(result, sizing, leverageProfile);
        _financialSnapshot = result.FinancialSnapshot;
        foreach (BacktestTrade trade in trades)
        {
            trade.CommissionStatus = result.CommissionStatus;
            trade.PnlConversionFeeStatus = result.PnlConversionFeeStatus;
            trade.OtherFeesStatus = "Další brokerové náklady nejsou zahrnuty ani ověřeny.";
        }
        _btnExportTrades.Text = "Export obchodů CSV + JSON";
        gridTrades.DataSource = new BindingList<BacktestTrade>(trades);
        _btnExportTrades.Enabled = trades.Count > 0;
        ConfigureTradeColumns();
        gridTrades.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        gridTrades.SelectionChanged -= gridTrades_SelectionChanged;
        gridTrades.SelectionChanged += gridTrades_SelectionChanged;
        ApplyGridFormatting(gridTrades, ["EntryEur", "SpreadEur", "MarginEur", "PositionNotionalEur", "ProfitEur", "SwapEur", "GivebackEur", "MaximumProfitEur", "MaximumLossEur", nameof(BacktestTrade.ReversalReferencePrice)], "BacktestTradeColumnWidthsV2");
        _chart?.SetData(_candles, result.Trades);
        if (gridTrades.CurrentRow?.DataBoundItem is BacktestTrade selectedTrade)
            _chart?.HighlightTrade(selectedTrade);
    }

    private BacktestFinancialSnapshot BuildFinancialSnapshot(BacktestResult result,
        LotMarginOption sizing, InstrumentLeverageProfile leverageProfile)
    {
        InstrumentFinancialMetadata? metadata = _instrument.FinancialMetadata;
        var parameters = result.Parameters;
        return new BacktestFinancialSnapshot
        {
            CapturedAtUtc = DateTimeOffset.UtcNow,
            AccountName = string.IsNullOrWhiteSpace(_api.AccountBrokerName)
                ? "cTrader DEMO account"
                : $"{_api.AccountBrokerName} DEMO account",
            AccountNameSource = "Broker/environment label; cTrader Open API does not expose a separate display name here. Trader login is intentionally excluded.",
            AccountId = _api.AccountId,
            AccountCurrency = _accountCurrency,
            SimulationCapital = _capitalSelection.Amount,
            SimulationCapitalCurrency = _capitalSelection.Currency,
            SimulationCapitalSource = _capitalSelection.Source,
            SimulationCapitalIsEstimatedFreeMargin = _capitalSelection.IsEstimatedFreeMargin,
            AccountBalance = _capitalSelection.Balance,
            AccountBalanceIsAvailable = _capitalSelection.BalanceIsAvailable,
            AccountUsedMargin = _capitalSelection.UsedMarginIsAvailable ? _capitalSelection.UsedMargin : null,
            AccountUsedMarginIsAvailable = _capitalSelection.UsedMarginIsAvailable,
            AccountUsedMarginSource = _capitalSelection.UsedMarginSource,
            AccountEquity = _capitalSelection.Equity,
            AccountFreeMargin = _capitalSelection.ReportedFreeMargin,
            AccountEquitySource = _capitalSelection.EquitySource,
            AccountGrossUnrealizedPnl = _capitalSelection.GrossUnrealizedPnl,
            AccountNetUnrealizedPnl = _capitalSelection.NetUnrealizedPnl,
            AccountUnrealizedPnlIsAvailable = _capitalSelection.UnrealizedPnlIsAvailable,
            AccountUnrealizedPnlStatus = _capitalSelection.UnrealizedPnlStatus,
            MarginCurrency = _accountCurrency,
            MarginCurrencySource = "ExpectedMarginRes carries no separate currency field; this is the authenticated account deposit currency.",
            SymbolId = _instrument.Id,
            SymbolCode = _instrument.Code,
            SymbolName = _instrument.Name,
            BaseAssetCode = _instrument.BaseAssetCode,
            QuoteAssetCode = _instrument.QuoteAssetCode,
            InstrumentMetadata = metadata,
            HistoricalM1Verification = result.HistoricalM1Verification,
            SimulationFromUtc = _historyVerification?.FromUtc,
            SimulationToUtcExclusive = _historyVerification?.ToUtcExclusive,
            M1CandleCount = _candles.Count,
            FirstM1CandleUtc = _candles.Count == 0 ? null : _candles[0].TimeUtc,
            LastM1CandleUtc = _candles.Count == 0 ? null : _candles[^1].TimeUtc,
            StrategyType = parameters.StrategyType,
            EntryMoveEur = parameters.EntryMoveEur,
            ReversalMoveEur = parameters.ReversalMoveEur,
            LookbackMinutes = parameters.LookbackMinutes,
            IncludePreviousTradePeriod = parameters.IncludePreviousTradePeriod,
            ConcurrentTrades = parameters.ConcurrentTrades,
            TradeCount = result.TradeCount,
            BuyTradeCount = result.Trades.Count(trade => trade.Side == "BUY"),
            SellTradeCount = result.Trades.Count(trade => trade.Side == "SELL"),
            ExitReasonCounts = result.Trades.GroupBy(trade => trade.ExitReason)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
            GrossPriceProfitEur = result.Trades.Sum(trade => trade.GrossPriceProfitEur),
            GrossProfitEur = result.Trades.Sum(trade => trade.GrossProfitEur),
            SpreadCostEur = result.Trades.Sum(trade => trade.SpreadEur),
            SwapEur = result.Trades.Sum(trade => trade.SwapEur),
            CommissionOpenEur = null,
            CommissionCloseEur = null,
            CommissionTotalEur = null,
            PnlConversionFeeEur = null,
            OtherFeesEur = null,
            CommissionOpenStatus = "Není vypočteno: chybí doložené chování minima a účtování za fill/realizaci.",
            CommissionCloseStatus = "Není vypočteno: chybí doložené chování minima a účtování za fill/částečné uzavření.",
            OtherFeesStatus = "Další poplatky brokera nejsou modelovány ani ověřeny.",
            NetProfitEur = result.NetProfitEur,
            MaximumDrawdownEur = result.MaximumDrawdownEur,
            HistoricalFxRateCount = parameters.HistoricalCurrencyRates?.Rates.Count ?? 0,
            FirstHistoricalFxRateUtc = parameters.HistoricalCurrencyRates?.Rates.FirstOrDefault()?.TimeUtc,
            LastHistoricalFxRateUtc = parameters.HistoricalCurrencyRates?.Rates.LastOrDefault()?.TimeUtc,
            HistoricalFxStatus = parameters.HistoricalCurrencyRates is null
                ? $"Historický FX převod není potřeba ({_instrument.QuoteAssetCode}/{_accountCurrency})."
                : $"Načteno {parameters.HistoricalCurrencyRates.Rates.Count:N0} historických M1 kurzů z {parameters.HistoricalCurrencyRates.SourceSymbolCode ?? "neznámého páru"}; " +
                  $"pár {(parameters.HistoricalCurrencyRates.SourceIsInverse ? "obrácený" : "přímý")}, AvailableAtUtc = TimeUtc + 1 minuta.",
            ApiVolume = sizing.Volume,
            RawLotSizeProtocol = metadata?.RawLotSizeProtocol,
            Lots = sizing.Lots,
            ContractSizePerLot = _instrument.ContractSizePerLot,
            ContractUnits = sizing.Lots * (_instrument.ContractSizePerLot
                ?? throw new InvalidOperationException("Snapshot nelze vytvořit bez contract size instrumentu.")),
            BuyMarginEur = sizing.BuyMarginEur,
            SellMarginEur = sizing.SellMarginEur,
            AppliedSizingMarginEur = sizing.MarginEur,
            MarginResponseVolume = sizing.Volume,
            MarginRawBuy = sizing.RawBuyMargin,
            MarginRawSell = sizing.RawSellMargin,
            MarginMoneyDigits = sizing.MoneyDigits,
            AccountLeverage = leverageProfile.AccountLeverage,
            EffectiveConservativeLeverage = leverageProfile.EffectiveConservativeLeverage,
            EffectiveLeverageDerivation = "min(account leverage, lowest positive leverage tier); cTrader returned USD-volume thresholds and all tier values are retained. The API expected margin remains the sizing authority.",
            LeverageId = leverageProfile.LeverageId,
            DynamicLeverageTiers = leverageProfile.Tiers,
            HistoricalFxSourceSymbolId = parameters.HistoricalCurrencyRates?.SourceSymbolId,
            HistoricalFxSourceSymbolCode = parameters.HistoricalCurrencyRates?.SourceSymbolCode,
            HistoricalFxSourceWasInverse = parameters.HistoricalCurrencyRates?.SourceIsInverse ?? false,
            TradeExposures = result.Trades.Select(trade => new BacktestTradeExposureSnapshot
            {
                TradeNumber = trade.TradeNumber,
                EntryTimeUtc = trade.EntryTimeUtc,
                Side = trade.Side,
                EntryMarketPrice = trade.EntryMarketPrice,
                EntryPrice = trade.EntryPrice,
                QuoteToAccountCurrencyRate = trade.EntryQuoteToAccountCurrencyRate ?? 1m,
                FxSourceCandleStartUtc = trade.EntryFxSourceTimeUtc,
                FxAvailableAtUtc = trade.EntryFxAvailableAtUtc,
                FxSourceClose = trade.EntryFxSourceClose,
                FxSourceSymbolId = trade.EntryFxSourceSymbolId,
                FxSourceSymbolCode = trade.EntryFxSourceSymbolCode,
                FxSourceWasInverse = trade.EntryFxSourceIsInverse,
                PositionNotionalEur = trade.PositionNotionalEur,
                MarginLeverageNotionalEstimateEur = trade.MarginLeverageNotionalEstimateEur,
                ExposureDifferencePercent = trade.ExposureDifferencePercent
            }).ToArray(),
            SpreadPips = parameters.SpreadPips,
            SpreadPrice = parameters.SpreadPrice,
            StopLossEur = parameters.StopLossEur,
            TakeProfitEur = parameters.TakeProfitEur,
            TrailingStopEur = parameters.TrailingStopEur,
            SpreadModel = result.SpreadModel,
            CommissionStatus = result.CommissionStatus,
            PnlConversionFeeStatus = result.PnlConversionFeeStatus,
            Costs = new BacktestCostInclusionSnapshot
            {
                SpreadIncluded = true,
                SwapIncluded = _swapFree || result.SwapStatus == "Swapy: model cTrader metadat a rollover pravidel.",
                TradingCommissionIncluded = result.CommissionsIncluded,
                PnlConversionFeeIncluded = result.PnlConversionFeeIncluded,
                OtherBrokerFeesIncluded = false,
                ExclusionReason = "NetProfit zahrnuje cenový výsledek, modelový spread a swap podle jeho statusu. Komise, P/L conversion fee a další poplatky nejsou simulovány; sazby metadat nejsou náhradou za doložené fillové/uzavírací účtování."
            }
        };
    }

    private static string GetCommissionStatus(InstrumentFinancialMetadata? metadata)
    {
        if (metadata?.CommissionTypeValue.HasValue == true && metadata.PreciseTradingCommissionRateRaw.HasValue)
            return $"cTrader poskytl metadata komise: typ {metadata.CommissionType}, sazba {metadata.TradingCommissionRate} {metadata.TradingCommissionRateUnit}; komise není odečtena do ověření minima a účtování za fill.";
        return "cTrader neposkytl úplný typ/sazbu komise; komise není odečtena a výsledek je neúplný.";
    }

    private static string GetPnlConversionFeeStatus(InstrumentFinancialMetadata? metadata,
        string quoteCurrency, string accountCurrency)
    {
        if (quoteCurrency.Equals(accountCurrency, StringComparison.OrdinalIgnoreCase))
            return "Měna kotace a účtu se shodují; pravidlo cTrader P/L conversion fee se neuplatní.";
        if (metadata?.PnlConversionFeeRateRaw == 0)
            return "Metadata P/L conversion fee raw 0 se dekódují na sazbu 0 %; backtest poplatek nesimuluje a skutečné zaúčtování nebylo ověřeno proti close dealu.";
        if (metadata?.PnlConversionFeeRateRaw is int rawRate)
            return $"cTrader P/L conversion fee metadata={rawRate} (dekódováno {metadata.PnlConversionFeePercent}%); poplatek není odečten do ověření účtování na obchodu.";
        return "Měna kotace a účtu se liší, ale cTrader neposkytl metadata P/L conversion fee; poplatek není odečten a výsledek je neúplný.";
    }

    private static string FormatLargestTrade(string caption, BacktestTrade? trade)
    {
        if (trade is null)
            return $"{caption}: n/a";

        string entryFx = trade.EntryFxSourceTimeUtc.HasValue
            ? $"{trade.EntryQuoteToAccountCurrencyRate:N6} ({trade.EntryFxSourceSymbolCode ?? "FX source n/a"}{(trade.EntryFxSourceIsInverse ? " inverted" : " direct")}, M1 {trade.EntryFxSourceTimeUtc:O}, dostupný {trade.EntryFxAvailableAtUtc:O})"
            : $"{trade.EntryQuoteToAccountCurrencyRate?.ToString("N6") ?? "1"} (bez FX převodu)";
        string exitFx = trade.ExitFxSourceTimeUtc.HasValue
            ? $"{trade.QuoteToAccountCurrencyRate:N6} (M1 {trade.ExitFxSourceTimeUtc:O}, dostupný {trade.ExitFxAvailableAtUtc:O})"
            : $"{trade.QuoteToAccountCurrencyRate?.ToString("N6") ?? "1"} (bez FX převodu)";
        return $"{caption}: #{trade.TradeNumber} {trade.InstrumentCode} {trade.Side}; " +
            $"{trade.EntryTimeUtc:O} → {trade.ExitTimeUtc:O}, {trade.ExitReason}; " +
            $"objem {trade.Volume} / {trade.Lots:G29} lot × contract {trade.ContractSizePerLot:G29}; " +
            $"notional {trade.PositionNotionalEur:N2} EUR (marže {trade.MarginEur:N2} × páka {trade.EffectiveLeverage:N2} = {trade.MarginLeverageNotionalEstimateEur:N2}); " +
            $"entry {trade.EntryMarketPrice:G29}/{trade.EntryPrice:G29}, exit {trade.ExitMarketPrice:G29}/{trade.ExitPrice:G29}; " +
            $"FX entry {entryFx}, exit {exitFx}; " +
            $"hrubý {trade.GrossPriceProfitEur:N2} − spread {trade.SpreadEur:N2} + swap {trade.SwapEur:N2} = čistý {trade.ProfitEur:N2} EUR.";
    }

    private void btnExportTrades_Click(object? sender, EventArgs e)
    {
        if (gridTrades.DataSource is not BindingList<BacktestTrade> trades || trades.Count == 0)
        {
            MessageBox.Show(this, "Nejsou k dispozici obchody pro export.", "Export obchodů",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_financialSnapshot is null)
        {
            MessageBox.Show(this, "Pro tuto simulaci chybí finanční snapshot; export nelze bezpečně vytvořit.",
                "Export obchodů", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = "csv",
            Filter = "CSV UTF-8 (*.csv)|*.csv",
            InitialDirectory = GetBacktestExportDirectory(),
            FileName = $"backtest-{SanitizeFileName(_instrument.Code)}-{_historyVerification?.FromUtc:yyyyMMdd}-{_historyVerification?.ToUtcExclusive.AddTicks(-1):yyyyMMdd}.csv",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string jsonPath = Path.ChangeExtension(dialog.FileName, ".json");
            if (File.Exists(jsonPath) && MessageBox.Show(this,
                $"Soubor JSON již existuje. Přepsat oba soubory?\n{jsonPath}", "Potvrdit přepsání",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            var properties = typeof(BacktestTrade).GetProperties()
                .OrderBy(property => property.MetadataToken)
                .ToArray();
            var csv = new StringBuilder();
            csv.AppendLine(string.Join(",", properties.Select(property => EscapeCsv(property.Name))));
            foreach (BacktestTrade trade in trades)
            {
                csv.AppendLine(string.Join(",", properties.Select(property =>
                    EscapeCsv(FormatCsvValue(property.GetValue(trade))))));
            }
            File.WriteAllText(dialog.FileName, csv.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            string json = JsonSerializer.Serialize(_financialSnapshot, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Converters = { new JsonStringEnumConverter() }
            });
            File.WriteAllText(jsonPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            MessageBox.Show(this, $"Exportováno {trades.Count} obchodů:\nCSV: {dialog.FileName}\nJSON: {jsonPath}",
                "Export obchodů", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Export obchodů se nezdařil: {exception.Message}",
                "Chyba exportu", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string FormatCsvValue(object? value) => value switch
    {
        null => "",
        DateTime dateTime => dateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture) ?? "",
        _ => value.ToString() ?? ""
    };

    private static string EscapeCsv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

    private static string GetBacktestExportDirectory()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GalileoTrading.sln")))
            {
                string outputDirectory = Path.Combine(directory.FullName, "TestResults", "Backtests");
                Directory.CreateDirectory(outputDirectory);
                return outputDirectory;
            }
        }

        string fallbackDirectory = Path.Combine(AppContext.BaseDirectory, "TestResults", "Backtests");
        Directory.CreateDirectory(fallbackDirectory);
        return fallbackDirectory;
    }

    private static string SanitizeFileName(string value)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(character => invalidCharacters.Contains(character) ? '_' : character));
    }

    private void ConfigureParameterControls()
    {
        nudMarginPercent.Minimum = 0.01m; nudMarginPercent.Maximum = 100m; nudMarginPercent.Increment = 0.25m; nudMarginPercent.DecimalPlaces = 2;
        nudMarginPercent.Value = Math.Clamp((_instrument.MarginEur > 0m ? _instrument.MarginEur : 100m) / _freeMarginEur * 100m,
            nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        nudEntryMove.Minimum = 0.01m; nudEntryMove.Maximum = 100000m; nudEntryMove.Increment = 0.5m; nudEntryMove.DecimalPlaces = 2; nudEntryMove.Value = 5m;
        nudReversalMove.Minimum = 0.01m; nudReversalMove.Maximum = 100000m; nudReversalMove.Increment = 0.5m; nudReversalMove.DecimalPlaces = 2; nudReversalMove.Value = 4m;
        nudLookbackMinutes.Minimum = 1m; nudLookbackMinutes.Maximum = 1440m; nudLookbackMinutes.Increment = 1m; nudLookbackMinutes.DecimalPlaces = 0; nudLookbackMinutes.Value = 15m;
        chkIncludePreviousTradePeriod.Checked = true;
        nudTakeProfit.Minimum = 0m; nudTakeProfit.Maximum = 100000m; nudTakeProfit.Increment = 1m; nudTakeProfit.DecimalPlaces = 0; nudTakeProfit.Value = 10m;
        nudTrailingStop.Minimum = 0m; nudTrailingStop.Maximum = 100000m; nudTrailingStop.Increment = 1m; nudTrailingStop.DecimalPlaces = 0; nudTrailingStop.Value = 5m;
        dtpToDate.MaxDate = DateTime.Today;
        dtpFromDate.MaxDate = DateTime.Today;

        _initializingStrategyControls = true;
        cboStrategyType.SelectedIndex = GetSetting("StrategyType") == "ReversalEntry" ? 1 : 0;
        _initializingStrategyControls = false;
        LoadSelectedStrategyParameters();
        if (_instrument.StrategyParameters.TryGetValue("HistoryFromDate", out var dateText) &&
            DateTime.TryParse(dateText, System.Globalization.CultureInfo.InvariantCulture, out var savedDate) &&
            savedDate >= dtpFromDate.MinDate && savedDate <= dtpFromDate.MaxDate) dtpFromDate.Value = savedDate;
        if (_instrument.StrategyParameters.TryGetValue("HistoryToDate", out var toDateText) &&
            DateTime.TryParse(toDateText, System.Globalization.CultureInfo.InvariantCulture, out var savedToDate) &&
            savedToDate >= dtpToDate.MinDate && savedToDate <= dtpToDate.MaxDate) dtpToDate.Value = savedToDate;
    }

    private void LoadSelectedStrategyParameters()
    {
        bool useReversalStrategy = cboStrategyType.SelectedIndex == 1;
        string prefix = useReversalStrategy ? "Reversal" : "Trend";
        decimal defaultMarginPercent = (_instrument.MarginEur > 0m ? _instrument.MarginEur : 100m) / _freeMarginEur * 100m;
        nudMarginPercent.Value = Math.Clamp(defaultMarginPercent, nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        nudEntryMove.Value = 5m;
        nudReversalMove.Value = 4m;
        nudLookbackMinutes.Value = 15m;
        chkIncludePreviousTradePeriod.Checked = true;
        nudTakeProfit.Value = Math.Clamp(_instrument.TakeProfitEur, nudTakeProfit.Minimum, nudTakeProfit.Maximum);
        nudTrailingStop.Value = 5m;
        nudConcurrentTrades.Value = 1m;
        nudCombinationCount.Value = nudCombinationCount.Maximum;

        if (_instrument.StrategyParameters.TryGetValue($"{prefix}.MarginPercent", out var percentText) &&
            decimal.TryParse(percentText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var savedPercent) &&
            savedPercent >= nudMarginPercent.Minimum && savedPercent <= nudMarginPercent.Maximum)
            nudMarginPercent.Value = savedPercent;
        else if (_instrument.StrategyParameters.TryGetValue($"{prefix}.MarginPerTradeEur", out var marginText) &&
                 decimal.TryParse(marginText, System.Globalization.NumberStyles.Number,
                     System.Globalization.CultureInfo.InvariantCulture, out var savedMargin) && savedMargin > 0m)
            nudMarginPercent.Value = Math.Clamp(savedMargin / _freeMarginEur * 100m,
                nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        TryLoadParameter($"{prefix}.EntryMoveEur", useReversalStrategy ? "" : "EntryMoveEur", nudEntryMove);
        TryLoadParameter("Reversal.ReversalMoveEur", "", nudReversalMove);
        TryLoadParameter($"{prefix}.LookbackMinutes", useReversalStrategy ? "" : "LookbackMinutes", nudLookbackMinutes);
        MigrateLegacySpread();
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
        return $"Načteno svíček: {candleCount:N0}; marže na obchod {parameters.MarginPerTradeEur:N2} EUR " +
            $"({parameters.MarginPerTradeEur / _freeMarginEur * 100m:N2} % kapitálu simulace {_freeMarginEur:N2} {_capitalSelection.Currency}, {_capitalSelection.Source}); spread {_instrument.SpreadPips:N1} pips; " +
            $"konzervativní instrumentová páka 1:{parameters.EffectiveLeverage:N2} (páka účtu 1:{_accountLeverage:N2}); {swapInfo}. " +
            "Signály používají jen dokončené předchozí svíčky a reference začíná Open první svíčky; " +
            "ochranné úrovně aktivní před M1 svíčkou se kontrolují pro její Open/High/Low; trailing aktivovaný novým extrémem platí až od další svíčky " +
            "a při současném zásahu ochranných úrovní se vybírá horší proveditelný výsledek; gap se plní na Open. " +
            "Otevřené pozice na konci historie jsou oceněny poslední cenou. " + BuildHistoryAvailabilitySummary();
    }

    private static string BuildPhaseTimingSummary(
        IReadOnlyDictionary<string, TimeSpan> phases,
        HistoricalFxCacheLoadResult? fx,
        int expectedMarginRequests,
        string outcome,
        int sqliteM1ReadCount,
        int historicalM1ApiRequestCount,
        int loadedCandleCount)
    {
        string phaseSummary = string.Join("; ", phases.Select(phase =>
            $"{phase.Key}={phase.Value.TotalMilliseconds:N0} ms"));
        string fxSummary = fx is null
            ? "FX bez historického převodu"
            : $"FX SQLite M1 načtení=1; cache {fx.CachedCandleCount:N0} svíček/{fx.CacheReadElapsed.TotalMilliseconds:N0} ms; " +
              $"download {fx.DownloadedCandleCount:N0} svíček/{fx.NetworkRequestCount:N0} požadavků/{fx.DownloadElapsed.TotalMilliseconds:N0} ms; " +
              $"API čekání {fx.ApiRequestElapsed.TotalMilliseconds:N0} ms; throttle {fx.ThrottleElapsed.TotalMilliseconds:N0} ms; " +
              $"SQLite zápis {fx.CacheWriteElapsed.TotalMilliseconds:N0} ms; nepokryté FX coverage={fx.UncoveredIntervals.Count:N0}";
        return $"Backtest timing ({outcome}): {phaseSummary}; {fxSummary}; " +
            $"primární SQLite M1 načtení={sqliteM1ReadCount:N0}, svíčky={loadedCandleCount:N0}, historické API požadavky={historicalM1ApiRequestCount:N0}, diagnostický export=ne; " +
            $"ExpectedMargin požadavky={expectedMarginRequests:N0}.";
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

    private void MigrateLegacySpread()
    {
        if (_instrument.SpreadPips > 0m) return;
        foreach (string prefix in new[] { "Trend", "Reversal" })
        {
            if (_instrument.StrategyParameters.TryGetValue($"{prefix}.SpreadPips", out var pipsText) &&
                decimal.TryParse(pipsText, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var spreadPips) && spreadPips > 0m)
            {
                _instrument.SpreadPips = spreadPips;
                return;
            }
            if (_instrument.PipPosition.HasValue &&
                _instrument.StrategyParameters.TryGetValue($"{prefix}.SpreadPrice", out var priceText) &&
                decimal.TryParse(priceText, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var spreadPrice) && spreadPrice > 0m)
            {
                _instrument.SpreadPips = spreadPrice / GetPipSize();
                return;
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
        _instrument.StrategyParameters["HistoryToDate"] = dtpToDate.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyName = cboStrategyType.SelectedItem?.ToString() ?? "Pokračování v trendu";
    }

    private void SaveStrategyParameters(bool useReversalStrategy)
    {
        string prefix = useReversalStrategy ? "Reversal" : "Trend";
        _instrument.StrategyParameters[$"{prefix}.MarginPercent"] = nudMarginPercent.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters.Remove($"{prefix}.MarginPerTradeEur");
        _instrument.StrategyParameters[$"{prefix}.EntryMoveEur"] = nudEntryMove.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (useReversalStrategy)
            _instrument.StrategyParameters["Reversal.ReversalMoveEur"] = nudReversalMove.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters[$"{prefix}.LookbackMinutes"] = nudLookbackMinutes.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _instrument.StrategyParameters.Remove($"{prefix}.SpreadPips");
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
        ConfigureParameterStatusSplitter();
        _chart = new CandleChartPanel { Dock = DockStyle.Fill };
        panelChart.Controls.Add(_chart);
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
        _parameterStatusSplit!.SplitterMoved += (_, _) => SaveSplitterSettings();
        _parameterStatusSplit.SizeChanged += (_, _) =>
        {
            if (!_restoringSplitters) ApplySplitterRatio(_parameterStatusSplit, _parameterStatusSplitRatio);
        };
    }

    private void ConfigureParameterStatusSplitter()
    {
        tableTopArea.Controls.Clear();
        tableTopArea.ColumnStyles.Clear();
        tableTopArea.RowStyles.Clear();
        tableTopArea.ColumnCount = 1;
        tableTopArea.RowCount = 2;
        tableTopArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        tableTopArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        tableTopArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));

        _parameterStatusSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };
        _parameterStatusSplit.Panel1.Controls.Add(panelParameterArea);
        _parameterStatusSplit.Panel2.Controls.Add(tableStatus);
        tableTopArea.Controls.Add(_parameterStatusSplit, 0, 0);
        tableTopArea.Controls.Add(panelActions, 0, 1);
        tableTopArea.SetColumnSpan(panelActions, 1);
        _btnApplyOptimization.Click += (_, _) => ApplySelectedOptimization();
        _btnExportTrades.Click += btnExportTrades_Click;
        _btnExportDeals.Click += btnExportDealHistory_Click;
        _btnSnapshotAudit.Click += btnExportSnapshotAudit_Click;
        panelActions.Controls.Add(_btnApplyOptimization);
        panelActions.Controls.Add(_btnExportTrades);
        panelActions.Controls.Add(_btnExportDeals);
        panelActions.Controls.Add(_btnSnapshotAudit);
    }

    private void RestoreSplitters()
    {
        if (_mainSplit is null || _bottomSplit is null || _rightSplit is null || _parameterStatusSplit is null) return;
        _mainSplitRatio = LoadSplitterRatio("BacktestTopSplitterRatioV2", "BacktestTopSplitterRatio", "BacktestTopSplitter", 0.45m);
        _tradeSplitRatio = LoadSplitterRatio("BacktestTradeSplitterRatioV2", "BacktestTradeSplitterRatio", "BacktestTradeSplitter", 0.45m);
        _chartSplitRatio = LoadSplitterRatio("BacktestChartSplitterRatioV2", "BacktestChartSplitterRatio", "BacktestChartSplitter", 0.35m);
        _parameterStatusSplitRatio = LoadSplitterRatio("BacktestParameterStatusSplitterRatioV1", "", "", 0.5m);
        if (_parameterStatusSplit.Width - _parameterStatusSplit.SplitterWidth >= 806)
        {
            _parameterStatusSplit.Panel1MinSize = 480;
            _parameterStatusSplit.Panel2MinSize = 320;
        }
        _splitterRatiosReady = true;
        _restoringSplitters = true;
        try
        {
            ApplySplitterRatio(_mainSplit, _mainSplitRatio);
            ApplySplitterRatio(_bottomSplit, _tradeSplitRatio);
            ApplySplitterRatio(_rightSplit, _chartSplitRatio);
            ApplySplitterRatio(_parameterStatusSplit, _parameterStatusSplitRatio);
            bool savedWindowWasMaximized = (_appConfig.GridColumnWidths.TryGetValue("BacktestSplittersWindowMaximizedV2", out var savedMaximizedText) ||
                _instrument.StrategyParameters.TryGetValue("BacktestSplittersWindowMaximizedV2", out savedMaximizedText)) &&
                bool.TryParse(savedMaximizedText, out var savedMaximized) && savedMaximized;
            if (savedWindowWasMaximized == (WindowState == FormWindowState.Maximized))
            {
                ApplySavedSplitterDistance(_mainSplit, "BacktestTopSplitterDistanceV2");
                ApplySavedSplitterDistance(_bottomSplit, "BacktestTradeSplitterDistanceV2");
                ApplySavedSplitterDistance(_rightSplit, "BacktestChartSplitterDistanceV2");
                ApplySavedSplitterDistance(_parameterStatusSplit!, "BacktestParameterStatusSplitterDistanceV1");
            }
        }
        finally
        {
            _restoringSplitters = false;
        }
        _splitterSettingsLoaded = true;
    }

    private decimal LoadSplitterRatio(string ratioKey, string previousRatioKey, string legacyDistanceKey, decimal fallback)
    {
        if (TryLoadRatio(ratioKey, out var ratio) || TryLoadRatio(previousRatioKey, out ratio))
            return ratio;

        if ((_appConfig.GridColumnWidths.TryGetValue(legacyDistanceKey, out var distanceText) ||
             _instrument.StrategyParameters.TryGetValue(legacyDistanceKey, out distanceText)) &&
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
        return (_appConfig.GridColumnWidths.TryGetValue(key, out var text) ||
                _instrument.StrategyParameters.TryGetValue(key, out text)) &&
            decimal.TryParse(text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out ratio) && ratio > 0m && ratio < 1m;
    }

    private void ApplySavedSplitterDistance(SplitContainer splitter, string key)
    {
        if ((!_appConfig.GridColumnWidths.TryGetValue(key, out var text) &&
             !_instrument.StrategyParameters.TryGetValue(key, out text)) ||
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
        if (!_splitterSettingsLoaded || _restoringSplitters || _mainSplit is null || _bottomSplit is null || _rightSplit is null || _parameterStatusSplit is null) return;
        _mainSplitRatio = GetSplitterRatio(_mainSplit);
        _tradeSplitRatio = GetSplitterRatio(_bottomSplit);
        _chartSplitRatio = GetSplitterRatio(_rightSplit);
        _parameterStatusSplitRatio = GetSplitterRatio(_parameterStatusSplit);
        _appConfig.GridColumnWidths["BacktestTopSplitterRatioV2"] = _mainSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestTradeSplitterRatioV2"] = _tradeSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestChartSplitterRatioV2"] = _chartSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestTopSplitterDistanceV2"] = _mainSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestTradeSplitterDistanceV2"] = _bottomSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestChartSplitterDistanceV2"] = _rightSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestParameterStatusSplitterRatioV1"] = _parameterStatusSplitRatio.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestParameterStatusSplitterDistanceV1"] = _parameterStatusSplit.SplitterDistance.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestSplittersWindowMaximizedV2"] =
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
        _appConfig.GridColumnWidths.TryGetValue(key, out var value)
            ? value
            : _instrument.StrategyParameters.TryGetValue(key, out value) ? value : null;

    private void BacktestForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        try
        {
            SaveWindowSettings();
            _persistConfiguration();
        }
        catch (Exception ex)
        {
            e.Cancel = true;
            MessageBox.Show(this, ex.Message, "Uložení nastavení simulace se nezdařilo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _simulationCancellation?.Cancel();
        _dealExportCancellation?.Cancel();
        _historyDiagnosticsCancellation?.Cancel();
    }

    private void SaveWindowSettings()
    {
        SaveParameters();
        SaveSplitterSettings();
        var normalBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _appConfig.GridColumnWidths["BacktestWindowWidth"] = normalBounds.Width.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestWindowHeight"] = normalBounds.Height.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestWindowLeft"] = normalBounds.Left.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestWindowTop"] = normalBounds.Top.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _appConfig.GridColumnWidths["BacktestWindowMaximized"] = (WindowState == FormWindowState.Maximized).ToString();
        _appConfig.GridColumnHeaderHeights["BacktestTradeColumnWidthsV2"] = gridTrades.ColumnHeadersHeight;
        _appConfig.GridColumnHeaderHeights["OptimizationColumnWidthsV2"] = gridOptimization.ColumnHeadersHeight;
        SaveGridWidths(gridTrades, "BacktestTradeColumnWidthsV2");
        SaveGridWidths(gridOptimization, "OptimizationColumnWidthsV2");
    }

    private void SaveGridWidths(DataGridView grid, string key)
    {
        if (grid.Columns.Count == 0) return;
        _appConfig.GridColumnWidths[key] = string.Join(";", grid.Columns.Cast<DataGridViewColumn>()
            .Select(column => $"{(string.IsNullOrWhiteSpace(column.DataPropertyName) ? column.Name : column.DataPropertyName)}={column.Width},{column.DisplayIndex}"));
    }

    private void ApplyGridFormatting(DataGridView grid, IReadOnlyCollection<string> currencyColumns, string widthsKey)
    {
        if (_appConfig.GridColumnHeaderHeights.TryGetValue(widthsKey, out int headerHeight) && headerHeight > 0)
            grid.ColumnHeadersHeight = headerHeight;
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.ValueType == typeof(decimal) || currencyColumns.Contains(column.DataPropertyName) ||
                column.DataPropertyName == nameof(BacktestTrade.DurationHours))
            {
                bool instrumentPrice = column.DataPropertyName is nameof(BacktestTrade.EntryPrice) or
                    nameof(BacktestTrade.ExitPrice) or nameof(BacktestTrade.EntryMarketPrice) or
                    nameof(BacktestTrade.ExitMarketPrice) or nameof(BacktestTrade.EntryReferencePrice) or
                    nameof(BacktestTrade.ReversalReferencePrice) or nameof(BacktestTrade.TrailingPeakPrice) or
                    nameof(BacktestTrade.ExitReferencePrice) or nameof(BacktestTrade.TrailingReferencePrice);
                int priceDigits = _instrument.Digits > 0 ? Math.Clamp(_instrument.Digits, 0, 8) : 5;
                column.DefaultCellStyle.Format = instrumentPrice ? $"N{priceDigits}" : "N2";
            }

            if (column.DataPropertyName is nameof(BacktestTrade.EntryTimeUtc) or nameof(BacktestTrade.ExitTimeUtc) or
                nameof(BacktestTrade.EntryReferenceTimeUtc) or nameof(BacktestTrade.ReversalReferenceTimeUtc) or
                nameof(BacktestTrade.TrailingPeakTimeUtc))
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

        if (!_appConfig.GridColumnWidths.TryGetValue(widthsKey, out var serializedWidths) &&
            !_instrument.StrategyParameters.TryGetValue(widthsKey, out serializedWidths))
            return;

        var settingsByName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string part in serializedWidths.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = part.Split('=', 2);
            if (pair.Length == 2) settingsByName[pair[0]] = pair[1];
        }
        foreach (DataGridViewColumn column in grid.Columns)
        {
            string propertyName = string.IsNullOrWhiteSpace(column.DataPropertyName) ? column.Name : column.DataPropertyName;
            if ((settingsByName.TryGetValue(propertyName, out var text) || settingsByName.TryGetValue(column.Name, out text)))
            {
                string[] values = text.Split(',', 2);
                if (int.TryParse(values[0], System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var width) && width >= column.MinimumWidth)
                    column.Width = width;
                if (values.Length == 2 && int.TryParse(values[1], System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var displayIndex))
                    column.DisplayIndex = Math.Clamp(displayIndex, 0, grid.Columns.Count - 1);
            }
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
        SetTradeColumn(nameof(BacktestTrade.InstrumentCode), "Instrument");
        SetTradeColumn(nameof(BacktestTrade.EntryTimeUtc), "Vstup M1 (UTC)");
        SetTradeColumn(nameof(BacktestTrade.ExitTimeUtc), "Výstupní M1 (UTC)");
        SetTradeColumn(nameof(BacktestTrade.QuoteCurrency), "Quote currency");
        SetTradeColumn(nameof(BacktestTrade.AccountCurrency), "Account currency");
        SetTradeColumn(nameof(BacktestTrade.EntryQuoteToAccountCurrencyRate), "FX kurz při vstupu");
        SetTradeColumn(nameof(BacktestTrade.QuoteToAccountCurrencyRate), "FX kurz při výstupu");
        SetTradeColumn(nameof(BacktestTrade.EntryFxSourceTimeUtc), "Vstupní FX M1 start (UTC)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryFxAvailableAtUtc), "Vstupní FX dostupný od (UTC)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryFxSourceClose), "Vstupní FX Close").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitFxSourceTimeUtc), "Výstupní FX M1 start (UTC)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitFxAvailableAtUtc), "Výstupní FX dostupný od (UTC)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitFxSourceClose), "Výstupní FX Close").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.FxRateUsedFromCompletedPriorCandle), "FX z dokončené svíčky").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.Volume), "Objem (API jednotky)");
        SetTradeColumn(nameof(BacktestTrade.Lots), "Objem (loty)");
        SetTradeColumn(nameof(BacktestTrade.LotSize), "Velikost lotu");
        SetTradeColumn(nameof(BacktestTrade.ContractSizePerLot), "Contract size / lot");
        SetTradeColumn(nameof(BacktestTrade.EntryReferenceTimeUtc), "Čas 1. reference (lokální)");
        SetTradeColumn(nameof(BacktestTrade.ReversalReferenceTimeUtc), "Čas 2. reference (lokální)");
        SetTradeColumn(nameof(BacktestTrade.TrailingPeakTimeUtc), "Čas maxima SL (lokální)");
        SetTradeColumn(nameof(BacktestTrade.EntryEur), "Entry move (EUR)");
        SetTradeColumn(nameof(BacktestTrade.SpreadPips), "Spread (pips)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.SpreadEur), "Spread (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.SpreadPrice), "Spread (cena)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryPrice), "Vstupní cena (exekuce)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitPrice), "Výstupní cena (exekuce)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryMarketPrice), "Instrument při vstupu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitMarketPrice), "Instrument při výstupu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryCandleOpen), "Vstupní svíčka Open");
        SetTradeColumn(nameof(BacktestTrade.EntryCandleHigh), "Vstupní svíčka High");
        SetTradeColumn(nameof(BacktestTrade.EntryCandleLow), "Vstupní svíčka Low");
        SetTradeColumn(nameof(BacktestTrade.EntryCandleClose), "Vstupní svíčka Close");
        SetTradeColumn(nameof(BacktestTrade.InitialStopLossEur), "Počáteční SL (EUR)");
        SetTradeColumn(nameof(BacktestTrade.InitialStopLossLevelMarketPrice), "Počáteční SL úroveň (cena)");
        SetTradeColumn(nameof(BacktestTrade.StopLossAlreadyCrossedAtEntryOpen), "SL už zasažen na vstupním Open");
        SetTradeColumn(nameof(BacktestTrade.TakeProfitEur), "TP (EUR)");
        SetTradeColumn(nameof(BacktestTrade.TakeProfitLevelMarketPrice), "TP úroveň (cena)");
        SetTradeColumn(nameof(BacktestTrade.TrailingStopEur), "Trailing (EUR)");
        SetTradeColumn(nameof(BacktestTrade.TrailingStopLevelMarketPrice), "Trailing úroveň (cena)");
        SetTradeColumn(nameof(BacktestTrade.ExitLevelMarketPrice), "Zasažená úroveň (cena)");
        SetTradeColumn(nameof(BacktestTrade.TriggeredExitReasons), "Současně zasažené výstupy");
        SetTradeColumn(nameof(BacktestTrade.StopLossAndTakeProfitBothHit), "SL i TP v jedné svíčce");
        SetTradeColumn(nameof(BacktestTrade.MultipleExitLevelsHit), "Více zasažených úrovní").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.IsGapExit), "Gapový výstup").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.GapPriceDifference), "Gap: Open − úroveň").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryReferencePrice), "Reference Entry move").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryReferenceTimeUtc), "Čas 1. reference").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ReversalReferencePrice), "Reference 2. pohybu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ReversalReferenceTimeUtc), "Čas 2. reference").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.TrailingPeakTimeUtc), "Čas maxima trailing SL").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.TrailingPeakPrice), "Cena maxima trailing SL").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ExitReferencePrice), "Exit reference").Visible = false;
        SetTradeColumn(nameof(BacktestTrade.TrailingReferencePrice), "Trailing SL reference (H/L)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.MaximumProfitEur), "Nejvyšší průběžný zisk (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.MaximumLossEur), "Nejvyšší průběžná ztráta (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.PositionNotionalEur), "Nominální expozice (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.GrossProfitEur), "P/L po spreadu před swapem (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.GrossPriceProfitEur), "Cenový P/L z OHLC před spreadem (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.ProfitEur), "Čistý zisk (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.CumulativeProfitEur), "Kumulovaný zisk (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.SwapEur), "Swap (EUR)").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EffectiveLeverage), "Konzervativní páka instrumentu").Visible = true;
        SetTradeColumn(nameof(BacktestTrade.EntryMovePercent), "Entry move (%)");
        SetTradeColumn(nameof(BacktestTrade.EntryChangePercent), "Entry change (%)");
        SetTradeColumn(nameof(BacktestTrade.GivebackEur), "Giveback (EUR)");
        SetTradeColumn(nameof(BacktestTrade.ExitChangePercent), "Exit change (%)");
        SetTradeColumn(nameof(BacktestTrade.DurationMinutes), "Délka (min)");
        SetTradeColumn(nameof(BacktestTrade.ExitReason), "Důvod výstupu");

        foreach (string frozenColumn in new[] { "TradeNumber", "EntryTimeUtc", "ExitTimeUtc", "Side" })
        {
            var column = gridTrades.Columns[frozenColumn]
                ?? throw new InvalidOperationException($"V tabulce obchodů chybí sloupec '{frozenColumn}'.");
            column.Frozen = true;
        }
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
        btnOptimize.Enabled = isSupportedStrategy && !UseWaitCursor;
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

    private static void gridTrades_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.Value is DateTime utcTime)
            e.Value = utcTime.ToLocalTime();
    }

    private void gridOptimization_SelectionChanged(object? sender, EventArgs e)
    {
        _btnApplyOptimization.Enabled = gridOptimization.CurrentRow?.DataBoundItem is OptimizationRow;
    }

    private void ApplySelectedOptimization()
    {
        if (gridOptimization.CurrentRow?.DataBoundItem is not OptimizationRow row)
            return;

        ReversalStrategyParameters parameters = row.Parameters;
        _initializingStrategyControls = true;
        cboStrategyType.SelectedIndex = parameters.StrategyType == "ReversalEntry" ? 1 : 0;
        nudMarginPercent.Value = Math.Clamp(parameters.MarginPerTradeEur / _freeMarginEur * 100m,
            nudMarginPercent.Minimum, nudMarginPercent.Maximum);
        nudEntryMove.Value = Math.Clamp(parameters.EntryMoveEur, nudEntryMove.Minimum, nudEntryMove.Maximum);
        nudReversalMove.Value = Math.Clamp(parameters.ReversalMoveEur, nudReversalMove.Minimum, nudReversalMove.Maximum);
        nudLookbackMinutes.Value = Math.Clamp(parameters.LookbackMinutes, (int)nudLookbackMinutes.Minimum, (int)nudLookbackMinutes.Maximum);
        nudTakeProfit.Value = Math.Clamp(parameters.TakeProfitEur, nudTakeProfit.Minimum, nudTakeProfit.Maximum);
        nudTrailingStop.Value = Math.Clamp(parameters.TrailingStopEur, nudTrailingStop.Minimum, nudTrailingStop.Maximum);
        nudConcurrentTrades.Value = Math.Clamp(parameters.ConcurrentTrades, (int)nudConcurrentTrades.Minimum, (int)nudConcurrentTrades.Maximum);
        _initializingStrategyControls = false;
        _lastSelectedStrategyIndex = cboStrategyType.SelectedIndex;
        SaveParameters();
        lblStatus.Text = "Vybraná kombinace byla nastavena do parametrů simulace. Spusťte simulaci pro její ověření.";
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
        btnOptimize.Enabled = !busy && strategySupported;
        btnHistoryDiagnostics.Enabled = !busy;
        _btnSnapshotAudit.Enabled = !busy && !_snapshotAuditInProgress;
        UseWaitCursor = busy;
    }

    private static void ConfigureGrid(DataGridView grid)
    {
        grid.ScrollBars = ScrollBars.Both;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.AllowUserToOrderColumns = true;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(grid.Font, FontStyle.Bold);
        grid.ColumnHeadersHeight = 24;
    }

    private sealed record LotMarginOption(long Volume, decimal Lots, decimal BuyMarginEur,
        decimal SellMarginEur, long? RawBuyMargin, long? RawSellMargin, uint? MoneyDigits)
    {
        public decimal MarginEur => Math.Max(BuyMarginEur, SellMarginEur);
    }

    private sealed class OptimizationRow
    {
        [Browsable(false)]
        public ReversalStrategyParameters Parameters { get; set; } = new();
        public decimal MarginPercent { get; set; }
        public decimal MarginEur { get; set; }
        public decimal Lots { get; set; }
        public decimal EntryMoveEur { get; set; }
        public decimal ReversalMoveEur { get; set; }
        public int LookbackMinutes { get; set; }
        public bool IncludePreviousTradePeriod { get; set; }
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
