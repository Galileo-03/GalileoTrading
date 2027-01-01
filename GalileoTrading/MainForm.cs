using System.ComponentModel;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public partial class MainForm : Form
{
    private const int PositionPnlRefreshIntervalMilliseconds = 2500;
    private readonly ConfigStore _configStore = null!;
    private readonly HistoryDatabase _database = null!;
    private readonly CTraderApi _api = null!;
    private AppConfig _config = null!;
    private bool _runtimeInitialized;
    private bool _refreshingAccount;
    private AccountSummary? _accountSummary;
    private IReadOnlyList<InstrumentCatalogItem> _catalogItems = [];
    private IReadOnlyList<OpenPosition> _openPositions = [];
    private readonly Dictionary<long, (SpotQuote Quote, int ConnectionGeneration)> _positionQuotes = [];
    private readonly Dictionary<long, IDisposable> _positionSpotSubscriptions = [];
    private readonly NonOverlappingRefreshGate _positionPnlRefreshGate = new();
    private readonly PositionPnlRefreshScheduler _positionPnlRefreshScheduler =
        new(TimeSpan.FromMilliseconds(2500));
    private readonly PositionPnlRefreshDiagnostics _positionPnlRefreshDiagnostics = new();
    private readonly PositionRefreshSession _positionRefreshSession = new();
    private long _positionSnapshotVersion;
    private int _connectionGeneration => _positionRefreshSession.Generation;
    private bool _refreshingPositions;
    private bool _positionSnapshotRefreshRequested;
    private bool _positionSnapshotShowErrorsRequested;
    private string? _lastPositionPnlIssue;
    private bool _isClosing;
    private bool _gridLayoutInitialized;
    private bool _applyingGridLayout;
    private bool _mainWindowSettingsReady;
    private bool _gridLayoutSaveWarningShown;

    public MainForm()
    {
        InitializeComponent();
    }

    public MainForm(ConfigStore configStore, HistoryDatabase database) : this()
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _api = new CTraderApi();
        _api.PositionPnlApiRequestCompleted += Api_PositionPnlApiRequestCompleted;
        InitializeRuntime();
    }

    private void InitializeRuntime()
    {
        _config = _configStore.Load();
        txtClientId.Text = _config.ClientId;
        txtClientSecret.Text = SafeUnprotect(_config.ProtectedClientSecret);
        txtRedirectUri.Text = string.IsNullOrWhiteSpace(_config.RedirectUri)
            ? "http://127.0.0.1:43821/"
            : _config.RedirectUri;
        dtpHistoryFrom.Value = _config.HistoryFromUtc.ToLocalTime();

        chkGlobalAutoTrading.Checked = _config.GlobalAutoTradingEnabled;
        gridInstruments.DataSource = new BindingList<InstrumentCatalogItem>([]);
        RefreshFavoritesGrid();
        ConfigureGrid(gridInstruments);
        ConfigureGrid(gridFavorites);
        ConfigureGrid(gridPositions);
        RestoreMainWindowSettings();
        RestoreGridLayout(gridInstruments, "gridInstruments");
        RestoreGridLayout(gridFavorites, "gridFavorites");
        RestoreGridLayout(gridPositions, "gridPositions");
        _gridLayoutInitialized = true;
        foreach (var grid in new[] { gridInstruments, gridFavorites, gridPositions })
        {
            grid.ColumnWidthChanged += Grid_ColumnLayoutChanged;
            grid.ColumnDisplayIndexChanged += Grid_ColumnLayoutChanged;
            grid.ColumnHeadersHeightChanged += Grid_ColumnHeadersHeightChanged;
        }
        _api.ConnectionLost += Api_ConnectionLost;
        _api.ConnectionRestored += Api_ConnectionRestored;
        SetConnected(false);
        Load += MainForm_Load;
        Shown += MainForm_Shown;
        _runtimeInitialized = true;
    }

    private void Api_ConnectionLost(Exception exception)
    {
        if (IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)(() => Api_ConnectionLost(exception))); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }

        SetConnected(false);
        Log($"Spojení cTrader Open API bylo ukončeno: {exception.Message}. Při další simulaci se aplikace pokusí o obnovení.");
    }

    private async void Api_ConnectionRestored()
    {
        if (IsDisposed || Disposing)
            return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)Api_ConnectionRestored); }
            catch (InvalidOperationException) when (IsDisposed || Disposing) { }
            return;
        }

        SetConnected(true);
        try
        {
            _config.ProtectedRefreshToken = ConfigStore.Protect(_api.GetRefreshTokenFromLastConnection());
            SaveConfig();
        }
        catch (Exception exception)
        {
            Log("Nepodařilo se uložit obnovený refresh token: " + exception.Message);
        }
        Log("Spojení cTrader Open API obnoveno.");
        StartPositionUpdateSession();
        await PersistLoadedFinancialConditionSnapshotsAsync();
        await RefreshPositionsAsync(showErrors: false);
    }

    private void MainForm_Shown(object? sender, EventArgs e)
    {
        if (_config.MainWindowMaximized)
            WindowState = FormWindowState.Maximized;
        _mainWindowSettingsReady = true;
    }

    private async void MainForm_Load(object? sender, EventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_config.ClientId) &&
            !string.IsNullOrWhiteSpace(_config.ProtectedClientSecret) &&
            !string.IsNullOrWhiteSpace(_config.ProtectedRefreshToken))
        {
            await ConnectAsync(forceOAuth: false);
        }
        else
        {
            Log("Po startu čekám na ruční přihlášení k cTraderu.");
        }
    }

    private async void btnConnect_Click(object? sender, EventArgs e)
    {
        await ConnectAsync(forceOAuth: false);
    }

    private async void btnReauthorize_Click(object? sender, EventArgs e)
    {
        await ConnectAsync(forceOAuth: true);
    }

    private void btnSave_Click(object? sender, EventArgs e)
    {
        try
        {
            SaveConfig();
            Log("Nastavení uloženo.");
        }
        catch (Exception ex)
        {
            ShowError("Uložení nastavení se nezdařilo", ex);
        }
    }

    private async void btnLoadHistory_Click(object? sender, EventArgs e)
    {
        await LoadHistoryAsync();
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_runtimeInitialized)
            return;
        while (true)
        {
            try
            {
                SaveMainWindowSettings();
                SaveConfig();
                return;
            }
            catch (Exception ex)
            {
                DialogResult result = MessageBox.Show(this,
                    $"Nastavení se nepodařilo uložit.{Environment.NewLine}{Environment.NewLine}{ex.Message}{Environment.NewLine}{Environment.NewLine}Opakovat uložení?",
                    "Uložení nastavení se nezdařilo",
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Warning);
                if (result != DialogResult.Retry)
                {
                    e.Cancel = true;
                    return;
                }
            }
        }
    }

    private async Task ConnectAsync(bool forceOAuth)
    {
        try
        {
            SetBusy(true);
            SaveConfig();
            string secret = txtClientSecret.Text.Trim();
            string? refresh = forceOAuth ? null : SafeUnprotect(_config.ProtectedRefreshToken);
            await _api.ConnectAsync(txtClientId.Text.Trim(), secret, txtRedirectUri.Text.Trim(), refresh, Log, forceOAuth);
            _config.ProtectedRefreshToken = ConfigStore.Protect(_api.GetRefreshTokenFromLastConnection());
            SaveConfig();
            AccountSummary? accountSummary = await RefreshAccountAsync();
            if (string.IsNullOrWhiteSpace(_api.AccountCurrency))
                throw new InvalidOperationException("cTrader neposkytl měnu depozitního účtu; katalog instrumentů nebyl aktualizován.");
            SetConnected(true);
            if (_positionRefreshSession.Cancellation is null)
                StartPositionUpdateSession();
            RefreshInstrumentGrid();
            await PersistLoadedFinancialConditionSnapshotsAsync();
            if (accountSummary is null)
                await RefreshPositionsAsync();
            await BackfillWatchedHistoryAsync();
            Log("Přihlášení dokončeno. Poloautomatické návrhy vyžadují Globální povolení, Auto a Schvalovat.");

        }
        catch (Exception ex)
        {
            SetConnected(false);
            Log("CHYBA: " + ex.Message);
            ShowError("Přihlášení k cTraderu se nezdařilo", ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task PersistLoadedFinancialConditionSnapshotsAsync()
    {
        try
        {
            FinancialConditionSnapshotBatch batch = _api.CreateLoadedFinancialConditionSnapshotBatch();
            foreach (string error in batch.Errors)
                Log("Upozornění finanční metadata: " + error);
            if (batch.Snapshots.Count == 0)
                throw new InvalidDataException("cTrader neposkytl žádný úplný finanční snapshot instrumentu.");

            FinancialConditionSnapshotSaveResult result =
                await _database.SaveInstrumentFinancialConditionSnapshotsAsync(batch.Snapshots);
            int skippedInstrumentCount = Math.Max(0, batch.ExpectedInstrumentCount - batch.Snapshots.Count);
            Log($"SQLite finanční podmínky: {batch.Snapshots.Count:N0}/{batch.ExpectedInstrumentCount:N0} instrumentů načteno, " +
                $"vynecháno {skippedInstrumentCount:N0} (diagnostické důvody {batch.Errors.Count:N0}); " +
                $"nové verze {result.NewSnapshotCount:N0}, opakovaná pozorování {result.ReobservedSnapshotCount:N0}; " +
                $"zachycení {batch.CapturedAtUtc:O}. Historická účinnost podmínek není z API známa.");
        }
        catch (Exception exception)
        {
            Log("Upozornění: finanční metadata cTraderu nebyla uložena do SQLite; připojení pokračuje beze změny. " +
                exception.Message);
        }
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            SetBusy(true);
            await BackfillWatchedHistoryAsync();
        }
        catch (Exception ex)
        {
            Log("CHYBA HISTORIE: " + ex.Message);
            ShowError("Načtení historie se nezdařilo", ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RefreshInstrumentGrid()
    {
        var existing = _config.Instruments.ToDictionary(x => x.Id);
        foreach (var instrument in _api.Symbols)
        {
            if (!existing.TryGetValue(instrument.Id, out var saved))
                continue;
            saved.Code = instrument.Code;
            saved.Name = instrument.Name;
            saved.Description = instrument.Description;
            saved.Digits = instrument.Digits;
            saved.PipPosition = instrument.PipPosition;
            saved.LotSizeUnits = instrument.LotSizeUnits;
            saved.BaseAssetCode = instrument.BaseAssetCode;
            saved.QuoteAssetCode = instrument.QuoteAssetCode;
            saved.ContractSizePerLot = instrument.ContractSizePerLot;
            saved.QuoteToAccountCurrencyRate = instrument.QuoteToAccountCurrencyRate;
            saved.MinVolume = instrument.MinVolume;
            saved.MaxVolume = instrument.MaxVolume;
            saved.StepVolume = instrument.StepVolume;
            saved.LotSize = instrument.LotSize;
            saved.FinancialMetadata = instrument.FinancialMetadata;
            if (!string.IsNullOrWhiteSpace(instrument.Name) && !string.Equals(instrument.Name, instrument.Code, StringComparison.OrdinalIgnoreCase))
                saved.Name = instrument.Name;
            else if (!string.IsNullOrWhiteSpace(instrument.Description) && !string.Equals(instrument.Description, instrument.Code, StringComparison.OrdinalIgnoreCase))
                saved.Name = instrument.Description;
            if (instrument.SwapLong.HasValue) saved.SwapLong = instrument.SwapLong;
            if (instrument.SwapShort.HasValue) saved.SwapShort = instrument.SwapShort;
            if (!string.IsNullOrWhiteSpace(instrument.SwapCalculationType)) saved.SwapCalculationType = instrument.SwapCalculationType;
            if (instrument.SwapRollover3Days.HasValue) saved.SwapRollover3Days = instrument.SwapRollover3Days;
            if (instrument.SwapPeriodHours.HasValue) saved.SwapPeriodHours = instrument.SwapPeriodHours;
            if (instrument.SwapTimeMinutes.HasValue) saved.SwapTimeMinutes = instrument.SwapTimeMinutes;
            if (instrument.ChargeSwapAtWeekends.HasValue) saved.ChargeSwapAtWeekends = instrument.ChargeSwapAtWeekends;
        }

        SaveConfig();
        _catalogItems = _api.Symbols.ToArray();
        ApplyInstrumentFilter();
        RefreshFavoritesGrid();
        Log($"V seznamu instrumentů zobrazeno {_catalogItems.Count:N0} položek.");
    }

    private void ApplyInstrumentFilter()
    {
        string filter = txtInstrumentFilter.Text.Trim();
        IEnumerable<InstrumentCatalogItem> items = _catalogItems;
        if (!string.IsNullOrWhiteSpace(filter))
        {
            items = items.Where(i =>
                i.Code.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                i.Description.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }
        bool wasApplyingLayout = _applyingGridLayout;
        _applyingGridLayout = true;
        try
        {
            gridInstruments.DataSource = new BindingList<InstrumentCatalogItem>(items.ToList());
            if (_gridLayoutInitialized)
                RestoreGridLayout(gridInstruments, "gridInstruments");
        }
        finally
        {
            _applyingGridLayout = wasApplyingLayout;
        }
    }

    private void txtInstrumentFilter_TextChanged(object? sender, EventArgs e)
    {
        ApplyInstrumentFilter();
    }

    private void gridInstruments_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || gridInstruments.Columns[e.ColumnIndex].Name != "FavoriteAction")
            return;

        if (gridInstruments.Rows[e.RowIndex].DataBoundItem is not InstrumentCatalogItem item)
            return;

        var existing = _config.Instruments.FirstOrDefault(i => i.Id == item.Id);
        if (existing is null)
        {
            existing = new InstrumentConfig
            {
                Id = item.Id,
                Code = item.Code,
                Name = item.Name,
                Description = item.Description,
                Digits = item.Digits,
                PipPosition = item.PipPosition,
                LotSizeUnits = item.LotSizeUnits,
                BaseAssetCode = item.BaseAssetCode,
                QuoteAssetCode = item.QuoteAssetCode,
                ContractSizePerLot = item.ContractSizePerLot,
                QuoteToAccountCurrencyRate = item.QuoteToAccountCurrencyRate,
                MinVolume = item.MinVolume,
                MaxVolume = item.MaxVolume,
                StepVolume = item.StepVolume,
                LotSize = item.LotSize,
                FinancialMetadata = item.FinancialMetadata,
                SwapLong = item.SwapLong,
                SwapShort = item.SwapShort,
                SwapCalculationType = item.SwapCalculationType,
                SwapRollover3Days = item.SwapRollover3Days,
                SwapPeriodHours = item.SwapPeriodHours,
                SwapTimeMinutes = item.SwapTimeMinutes,
                ChargeSwapAtWeekends = item.ChargeSwapAtWeekends,
                Favorite = true
            };
            _config.Instruments.Add(existing);
        }
        else
        {
            existing.Favorite = true;
            existing.Code = item.Code;
            existing.Name = item.Name;
            existing.Description = item.Description;
            existing.Digits = item.Digits;
            existing.PipPosition = item.PipPosition;
            existing.LotSizeUnits = item.LotSizeUnits;
            existing.BaseAssetCode = item.BaseAssetCode;
            existing.QuoteAssetCode = item.QuoteAssetCode;
            existing.ContractSizePerLot = item.ContractSizePerLot;
            existing.QuoteToAccountCurrencyRate = item.QuoteToAccountCurrencyRate;
            existing.MinVolume = item.MinVolume;
            existing.MaxVolume = item.MaxVolume;
            existing.StepVolume = item.StepVolume;
            existing.LotSize = item.LotSize;
            existing.FinancialMetadata = item.FinancialMetadata;
            if (!string.IsNullOrWhiteSpace(item.Name) && !string.Equals(item.Name, item.Code, StringComparison.OrdinalIgnoreCase))
                existing.Name = item.Name;
            else if (!string.IsNullOrWhiteSpace(item.Description) && !string.Equals(item.Description, item.Code, StringComparison.OrdinalIgnoreCase))
                existing.Name = item.Description;
            if (item.SwapLong.HasValue) existing.SwapLong = item.SwapLong;
            if (item.SwapShort.HasValue) existing.SwapShort = item.SwapShort;
            if (!string.IsNullOrWhiteSpace(item.SwapCalculationType)) existing.SwapCalculationType = item.SwapCalculationType;
            if (item.SwapRollover3Days.HasValue) existing.SwapRollover3Days = item.SwapRollover3Days;
            if (item.SwapPeriodHours.HasValue) existing.SwapPeriodHours = item.SwapPeriodHours;
            if (item.SwapTimeMinutes.HasValue) existing.SwapTimeMinutes = item.SwapTimeMinutes;
            if (item.ChargeSwapAtWeekends.HasValue) existing.ChargeSwapAtWeekends = item.ChargeSwapAtWeekends;
        }

        SaveConfig();
        RefreshFavoritesGrid();
        Log($"Instrument {item.Code} přidán do oblíbených.");
    }

    private void RefreshFavoritesGrid()
    {
        var favorites = _config.Instruments.Where(i => i.Favorite).ToList();
        bool wasApplyingLayout = _applyingGridLayout;
        _applyingGridLayout = true;
        try
        {
            gridFavorites.DataSource = new BindingList<InstrumentConfig>(favorites);
            SetColumnToolTip(gridFavorites, nameof(InstrumentConfig.SpreadPips),
                "cTrader nevrací pevný spread v metadatech instrumentu. Zadej ručně typický spread v pipech; historický spread se nemění v čase.");
            SetColumnToolTip(gridFavorites, nameof(InstrumentConfig.MinLots), "Minimum šarže převedené z objemových metadat cTraderu.");
            SetColumnToolTip(gridFavorites, nameof(InstrumentConfig.MaxLots), "Maximum šarže převedené z objemových metadat cTraderu.");
            SetColumnToolTip(gridFavorites, nameof(InstrumentConfig.StepLots), "Krok šarže převedený z objemových metadat cTraderu.");
            SetColumnToolTip(gridFavorites, nameof(InstrumentConfig.MarginEur), "Požadovaná marže na jeden obchod v EUR. cTrader ExpectedMargin ji převede na konkrétní objem.");
            if (_gridLayoutInitialized)
                RestoreGridLayout(gridFavorites, "gridFavorites");
            gridFavorites.Refresh();
        }
        finally
        {
            _applyingGridLayout = wasApplyingLayout;
        }
    }

    private static void SetColumnToolTip(DataGridView grid, string propertyName, string toolTip)
    {
        DataGridViewColumn? column = grid.Columns
            .Cast<DataGridViewColumn>()
            .FirstOrDefault(candidate =>
                string.Equals(candidate.DataPropertyName, propertyName, StringComparison.Ordinal) ||
                string.Equals(candidate.Name, propertyName, StringComparison.Ordinal));
        if (column is not null)
            column.ToolTipText = toolTip;
    }

    private async void gridFavorites_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || gridFavorites.Rows[e.RowIndex].DataBoundItem is not InstrumentConfig item)
            return;

        string columnName = gridFavorites.Columns[e.ColumnIndex].Name;
        if (columnName == "RemoveFavorite")
        {
            item.Favorite = false;
            item.Watch = false;
            item.AutoTrading = false;
            item.TradeApprovalEnabled = false;
            SaveConfig();
            RefreshFavoritesGrid();
            Log($"Instrument {item.Code} odebrán z oblíbených; historická nastavení byla zachována.");
        }
        else if (columnName == "BacktestAction")
        {
            if (_refreshingAccount)
            {
                MessageBox.Show(this, "Probíhá načítání aktuálního stavu účtu. Simulaci spusť až po jeho dokončení.",
                    "Načítání účtu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_api.AccountId == 0)
            {
                MessageBox.Show(this, "Nejprve se přihlas k cTraderu.", "Simulace", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            long accountId = _api.AccountId;
            BacktestAccountContext? accountContext;
            try
            {
                accountContext = await BacktestAccountContextLoader.LoadAsync(RefreshAccountAsync);
                if (accountContext is null)
                    return;
                if (_api.AccountId != accountId || accountContext.Account.AccountId != accountId)
                    throw new InvalidOperationException("Účet cTrader se během načítání změnil; simulace nebyla spuštěna.");
            }
            catch (InvalidOperationException exception)
            {
                MessageBox.Show(this, exception.Message, "Kapitál simulace není dostupný",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Log("Simulaci nelze spustit: " + exception.Message);
                return;
            }
            AccountSummary currentAccount = accountContext.Account;
            SimulationCapitalSelection capital = accountContext.Capital;
            using var dialog = new BacktestForm(_database, _api, currentAccount.AccountId, item, _config,
                capital.Amount, currentAccount.Leverage, currentAccount.DepositCurrency,
                currentAccount.SwapFree, SaveConfig, capital, Log);
            dialog.ShowDialog(this);
            SaveConfig();
        }
        else if (columnName == "DemoTradeAction")
        {
            if (_api.AccountId == 0)
            {
                MessageBox.Show(this, "Nejprve se přihlas k demo účtu cTrader.", "Demo obchod", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new DemoTradeForm(_api, item, Log, SaveConfig);
            dialog.ShowDialog(this);
            await RefreshPositionsAsync();
        }
        else if (columnName == "MonitorAction")
        {
            if (_api.AccountId == 0 || _accountSummary is null)
            {
                MessageBox.Show(this, "Nejprve se přihlas k demo účtu a načti jeho údaje.", "Sledování obchodů",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            decimal capital = _accountSummary.Balance;
            using var dialog = new TradeMonitorForm(_api, _database, item,
                _config.GlobalAutoTradingEnabled, _accountSummary.DepositCurrency, capital,
                _accountSummary.SwapFree, Log, SaveConfig);
            dialog.ShowDialog(this);
            RefreshFavoritesGrid();
            await RefreshPositionsAsync();
        }
        else if (columnName == "StrategyAction")
        {
            using var dialog = new StrategyDialog(item.Code, item.StrategyName, item.StrategyParameters);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                item.StrategyName = dialog.StrategyNameValue;
                item.StrategyParameters = dialog.Parameters;
                SaveConfig();
                RefreshFavoritesGrid();
                Log($"Strategie '{item.StrategyName}' nastavena pro {item.Code}; sledování vyžaduje globální povolení, Auto a Schvalovat.");
            }
        }
    }

    private void gridFavorites_CellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
    {
        if (e.RowIndex < 0 || gridFavorites.Columns[e.ColumnIndex].Name != "FavoriteSpreadPips") return;
        if (decimal.TryParse(Convert.ToString(e.FormattedValue), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var spreadPips) && spreadPips >= 0m)
        {
            gridFavorites.Rows[e.RowIndex].ErrorText = "";
            return;
        }

        e.Cancel = true;
        gridFavorites.Rows[e.RowIndex].ErrorText = "Spread musí být nezáporné číslo v pipech.";
    }

    private void gridFavorites_CurrentCellDirtyStateChanged(object? sender, EventArgs e)
    {
        if (gridFavorites.IsCurrentCellDirty)
            gridFavorites.CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    private void gridFavorites_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex >= 0)
            SaveConfig();
    }

    private async void btnRefreshAccount_Click(object? sender, EventArgs e)
    {
        await RefreshAccountAsync();
    }

    private async void btnRefreshPositions_Click(object? sender, EventArgs e)
    {
        await RefreshPositionsAsync();
    }

    private async Task RefreshPositionsAsync(bool showErrors = true)
    {
        if (_isClosing)
            return;
        if (_api.IsConnected && _positionRefreshSession.Cancellation is null)
            StartPositionUpdateSession();

        _positionSnapshotVersion++;
        if (_refreshingPositions)
        {
            _positionSnapshotRefreshRequested = true;
            _positionSnapshotShowErrorsRequested |= showErrors;
            return;
        }

        _refreshingPositions = true;
        btnRefreshPositions.Enabled = false;
        bool showErrorsForNextRequest = showErrors;
        try
        {
            while (!_isClosing)
            {
                _positionSnapshotRefreshRequested = false;
                showErrorsForNextRequest |= _positionSnapshotShowErrorsRequested;
                _positionSnapshotShowErrorsRequested = false;
                var sessionCancellation = _positionRefreshSession.Cancellation;
                CancellationToken cancellationToken = sessionCancellation?.Token ?? CancellationToken.None;
                int connectionGeneration = _connectionGeneration;
                if (!_api.IsConnected || _api.AccountId == 0)
                    break;

                try
                {
                    IReadOnlyList<OpenPosition> positions = await _api.LoadOpenPositionsAsync(
                        showErrorsForNextRequest ? Log : null, cancellationToken);
                    if (_isClosing)
                        break;
                    if (connectionGeneration != _connectionGeneration || cancellationToken.IsCancellationRequested || !_api.IsConnected)
                    {
                        _positionSnapshotRefreshRequested = _api.IsConnected;
                        continue;
                    }

                    ApplyPositionSnapshot(positions);
                    if (positions.All(position => position.UnrealizedPnlIsAvailable))
                        _positionPnlRefreshScheduler.MarkSatisfied();
                    await RefreshPositionSpotSubscriptionsAsync(positions, connectionGeneration, cancellationToken);
                    if (connectionGeneration == _connectionGeneration && !cancellationToken.IsCancellationRequested && _api.IsConnected)
                    {
                        positionPnlRefreshTimer.Start();
                        Log($"Načteno otevřených pozic: {positions.Count}.");
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    _positionSnapshotRefreshRequested = _api.IsConnected && !_isClosing;
                }
                catch (Exception ex)
                {
                    if (connectionGeneration == _connectionGeneration && !_isClosing)
                        MarkPositionPnlUnavailable("P/L nelze ověřit: načtení otevřených pozic selhalo.");
                    Log("CHYBA otevřených pozic: " + ex.Message);
                    if (showErrorsForNextRequest)
                        ShowError("Načtení otevřených obchodů se nezdařilo", ex);
                }

                if (!_positionSnapshotRefreshRequested)
                    break;
                showErrorsForNextRequest = _positionSnapshotShowErrorsRequested;
            }
        }
        finally
        {
            _refreshingPositions = false;
            _positionSnapshotShowErrorsRequested = false;
            btnRefreshPositions.Enabled = _api.IsConnected && btnConnect.Enabled;
            await TryStartPendingPositionPnlRefreshAsync();
        }
    }

    private async void positionPnlRefreshTimer_Tick(object? sender, EventArgs e)
    {
        positionPnlRefreshTimer.Interval = PositionPnlRefreshIntervalMilliseconds;
        _positionPnlRefreshDiagnostics.RecordTimerTick(DateTimeOffset.UtcNow);
        await RefreshPositionPnlAsync();
        TryLogPositionPnlDiagnostics();
    }

    private async Task RefreshPositionPnlAsync()
    {
        if (_isClosing || !_api.IsConnected || _api.AccountId == 0)
            return;

        if (_positionPnlRefreshScheduler.Request())
            _positionPnlRefreshDiagnostics.RecordCoalescedTick();
        await TryStartPendingPositionPnlRefreshAsync();
    }

    private async Task TryStartPendingPositionPnlRefreshAsync()
    {
        if (!_positionPnlRefreshScheduler.HasPending || _isClosing || !_api.IsConnected || _api.AccountId == 0)
            return;

        if (_refreshingAccount || _refreshingPositions)
        {
            _positionPnlRefreshDiagnostics.RecordDeferred(_refreshingAccount
                ? PositionPnlRefreshBlockReason.AccountRefresh
                : PositionPnlRefreshBlockReason.PositionsRefresh);
            return;
        }

        if (!_positionPnlRefreshGate.TryEnter())
        {
            _positionPnlRefreshDiagnostics.RecordDeferred(PositionPnlRefreshBlockReason.RequestInProgress);
            return;
        }

        DateTimeOffset requestStartUtc = DateTimeOffset.UtcNow;
        if (!_positionPnlRefreshScheduler.TryStart(requestStartUtc))
        {
            _positionPnlRefreshGate.Exit();
            if (_positionPnlRefreshScheduler.HasPending)
            {
                _positionPnlRefreshDiagnostics.RecordDeferred(PositionPnlRefreshBlockReason.MinimumInterval);
                SchedulePendingPositionPnlRefresh();
            }
            return;
        }

        var sessionCancellation = _positionRefreshSession.Cancellation;
        if (sessionCancellation is null)
        {
            _positionPnlRefreshScheduler.Request();
            _positionPnlRefreshGate.Exit();
            SchedulePendingPositionPnlRefresh();
            return;
        }

        int connectionGeneration = _connectionGeneration;
        long snapshotVersion = _positionSnapshotVersion;
        OpenPosition[] requestedPositions = _openPositions.ToArray();
        try
        {
            PositionUnrealizedPnlMapping mapping = await _api.LoadOpenPositionUnrealizedPnlAsync(
                requestedPositions, sessionCancellation.Token);
            if (!IsCurrentPositionPnlRequest(connectionGeneration, snapshotVersion, sessionCancellation))
                return;

            ApplyPositionPnlMapping(mapping);
            if (!mapping.IsAvailable)
            {
                LogPositionPnlIssue(mapping.Status);
                if (mapping.MissingPositionCount > 0 || mapping.DuplicatePositionIdCount > 0 ||
                    mapping.UnexpectedPositionIdCount > 0)
                    await RefreshPositionsAsync(showErrors: false);
                return;
            }

            _lastPositionPnlIssue = null;
        }
        catch (OperationCanceledException) when (
            sessionCancellation.IsCancellationRequested || connectionGeneration != _connectionGeneration)
        {
        }
        catch (Exception ex)
        {
            if (!IsCurrentPositionPnlRequest(connectionGeneration, snapshotVersion, sessionCancellation))
                return;

            PositionUnrealizedPnlMapping unavailable = CTraderPositionUnrealizedPnlMapper.Unavailable(
                requestedPositions, "Nerealizovaný P/L není dostupný: " + ex.Message);
            ApplyPositionPnlMapping(unavailable);
            LogPositionPnlIssue(unavailable.Status);
        }
        finally
        {
            _positionPnlRefreshGate.Exit();
            SchedulePendingPositionPnlRefresh();
        }
    }

    private void SchedulePendingPositionPnlRefresh()
    {
        if (!_positionPnlRefreshScheduler.HasPending || _isClosing || !_api.IsConnected ||
            _refreshingAccount || _refreshingPositions || _positionRefreshSession.Cancellation is null)
            return;

        TimeSpan delay = _positionPnlRefreshScheduler.GetDelayUntilNextRequest(DateTimeOffset.UtcNow);
        int delayMilliseconds = delay <= TimeSpan.Zero
            ? 1
            : Math.Clamp((int)Math.Ceiling(delay.TotalMilliseconds), 1, PositionPnlRefreshIntervalMilliseconds);
        positionPnlRefreshTimer.Stop();
        positionPnlRefreshTimer.Interval = delayMilliseconds;
        positionPnlRefreshTimer.Start();
    }

    private void Api_PositionPnlApiRequestCompleted(PositionPnlApiTiming timing)
    {
        if (timing.RequestSentAtUtc.HasValue)
            _positionPnlRefreshScheduler.RecordApiRequestSentAt(timing.RequestSentAtUtc.Value);
        _positionPnlRefreshDiagnostics.RecordApiRequest(timing);
        TryLogPositionPnlDiagnostics();
    }

    private void TryLogPositionPnlDiagnostics()
    {
        if (_positionPnlRefreshDiagnostics.TryCreateSummary(DateTimeOffset.UtcNow, out string summary))
            Log(summary);
    }

    private bool IsCurrentPositionPnlRequest(
        int connectionGeneration,
        long snapshotVersion,
        CancellationTokenSource sessionCancellation) =>
        !_isClosing && _positionRefreshSession.IsCurrent(connectionGeneration, sessionCancellation) &&
        connectionGeneration == _connectionGeneration && snapshotVersion == _positionSnapshotVersion &&
        _api.IsConnected;

    private void ApplyPositionSnapshot(IReadOnlyList<OpenPosition> positions)
    {
        OpenPosition[] orderedPositions = positions
            .OrderBy(position => position.SymbolCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(position => position.PositionId)
            .ToArray();
        long[] previousIds = _openPositions.Select(position => position.PositionId).Order().ToArray();
        long[] currentIds = orderedPositions.Select(position => position.PositionId).Order().ToArray();
        bool positionSetChanged = !previousIds.SequenceEqual(currentIds);
        _openPositions = orderedPositions;

        if (positionSetChanged)
            RebuildPositionRows(orderedPositions);
        else
            UpdatePositionRows(orderedPositions);
    }

    private void RebuildPositionRows(IReadOnlyList<OpenPosition> positions)
    {
        long? selectedPositionId = GetGridPositionId(gridPositions.CurrentRow);
        long? firstVisiblePositionId = null;
        int firstVisibleIndex = gridPositions.FirstDisplayedScrollingRowIndex;
        if (firstVisibleIndex >= 0 && firstVisibleIndex < gridPositions.Rows.Count)
            firstVisiblePositionId = GetGridPositionId(gridPositions.Rows[firstVisibleIndex]);

        gridPositions.Rows.Clear();
        foreach (OpenPosition position in positions)
            AddPositionRow(position);

        if (selectedPositionId.HasValue)
        {
            DataGridViewRow? selectedRow = FindPositionRow(selectedPositionId.Value);
            if (selectedRow is not null)
            {
                selectedRow.Selected = true;
                gridPositions.CurrentCell = selectedRow.Cells[0];
            }
        }

        if (firstVisiblePositionId.HasValue)
        {
            DataGridViewRow? firstVisibleRow = FindPositionRow(firstVisiblePositionId.Value);
            if (firstVisibleRow is not null && firstVisibleRow.Index < gridPositions.Rows.Count)
                gridPositions.FirstDisplayedScrollingRowIndex = firstVisibleRow.Index;
        }
    }

    private void AddPositionRow(OpenPosition position)
    {
        int rowIndex = gridPositions.Rows.Add(CreatePositionRowValues(position));
        UpdatePositionRowToolTips(gridPositions.Rows[rowIndex], position);
    }

    private object[] CreatePositionRowValues(OpenPosition position)
    {
        InstrumentCatalogItem? symbol = _api.Symbols.FirstOrDefault(item => item.Id == position.SymbolId);
        decimal lots = symbol?.LotSize > 0 ? position.Volume / (decimal)symbol.LotSize : 0m;
        int digits = Math.Clamp(symbol?.Digits ?? 2, 0, 28);
        string currency = _accountSummary?.DepositCurrency ?? "";
        return
        [
            position.PositionId,
            position.SymbolCode,
            position.Side,
            symbol?.LotSize > 0 ? lots.ToString("G29", System.Globalization.CultureInfo.CurrentCulture) : $"{position.Volume:N0} units",
            position.EntryPrice.ToString($"N{digits}", System.Globalization.CultureInfo.CurrentCulture),
            FormatPositionQuote(position, digits),
            FormatPositionPnl(position.GrossUnrealizedPnl, position.UnrealizedPnlIsAvailable, currency),
            FormatPositionPnl(position.NetUnrealizedPnl, position.UnrealizedPnlIsAvailable, currency),
            FormatPositionUsedMargin(position, currency),
            position.StopLoss?.ToString($"N{digits}", System.Globalization.CultureInfo.CurrentCulture) ?? "—",
            position.TakeProfit?.ToString($"N{digits}", System.Globalization.CultureInfo.CurrentCulture) ?? "—",
            position.OpenedAtUtc == DateTimeOffset.MinValue
                ? "—"
                : position.OpenedAtUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture)
        ];
    }

    private void UpdatePositionRows(IReadOnlyList<OpenPosition> positions)
    {
        foreach (OpenPosition position in positions)
        {
            DataGridViewRow? row = FindPositionRow(position.PositionId);
            if (row is null)
                continue;
            object[] values = CreatePositionRowValues(position);
            for (int index = 0; index < values.Length; index++)
                row.Cells[index].Value = values[index];
            UpdatePositionRowToolTips(row, position);
        }
    }

    private static long? GetGridPositionId(DataGridViewRow? row) =>
        row?.Cells[0].Value is long positionId ? positionId : null;

    private DataGridViewRow? FindPositionRow(long positionId) => gridPositions.Rows
        .Cast<DataGridViewRow>()
        .FirstOrDefault(row => GetGridPositionId(row) == positionId);

    private void UpdatePositionRowToolTips(DataGridViewRow row, OpenPosition position)
    {
        row.Cells[dataGridViewTextBoxColumn6.Index].ToolTipText = PositionQuoteToolTip(position.SymbolId);
        string pnlToolTip = PositionPnlToolTip(position);
        row.Cells[dataGridViewTextBoxColumn28.Index].ToolTipText = pnlToolTip;
        row.Cells[dataGridViewTextBoxColumn7.Index].ToolTipText = pnlToolTip;
        row.Cells[dataGridViewTextBoxColumn8.Index].ToolTipText = position.UsedMarginIsAvailable
            ? $"Used Margin MoneyDigits={position.UsedMarginMoneyDigits?.ToString() ?? "n/a"}."
            : position.UsedMarginUnavailableReason ?? "Used Margin není dostupná.";
    }

    private string FormatPositionQuote(OpenPosition position, int digits)
    {
        if (!_positionQuotes.TryGetValue(position.SymbolId, out var quote))
            return OpenPositionQuoteFormatter.MissingPriceText;
        if (quote.ConnectionGeneration != _connectionGeneration)
            return "Kotace zastaralá";
        return OpenPositionQuoteFormatter.CreateUpdates(position.SymbolId, [position], quote.Quote, digits)[0].PriceText;
    }

    private static string FormatPositionPnl(decimal? pnl, bool isAvailable, string currency) =>
        isAvailable && pnl.HasValue
            ? $"{pnl.Value:N2} {currency}"
            : "N/A";

    private static string FormatPositionUsedMargin(OpenPosition position, string currency) =>
        position.UsedMarginIsAvailable && position.UsedMargin.HasValue
            ? $"{position.UsedMargin.Value:N2} {currency}"
            : "N/A";

    private string PositionQuoteToolTip(long symbolId) => _positionQuotes.TryGetValue(symbolId, out var quote)
        ? $"Poslední kotace: {quote.Quote.ReceivedAtUtc.ToUniversalTime():yyyy-MM-dd HH:mm:ss.fff} UTC."
        : "Kotace zatím nebyla přijata.";

    private static string PositionPnlToolTip(OpenPosition position)
    {
        string lastSuccess = position.UnrealizedPnlUpdatedAtUtc.HasValue
            ? $"Poslední úspěšná aktualizace: {position.UnrealizedPnlUpdatedAtUtc.Value.ToUniversalTime():yyyy-MM-dd HH:mm:ss.fff} UTC."
            : "Úspěšná aktualizace zatím neproběhla.";
        return position.UnrealizedPnlIsAvailable
            ? lastSuccess
            : $"{position.UnrealizedPnlUnavailableReason ?? "P/L není dostupný."} {lastSuccess}";
    }

    private void ApplyPositionPnlMapping(PositionUnrealizedPnlMapping mapping)
    {
        _openPositions = mapping.Positions;
        UpdatePositionPnlCells(mapping.Positions);
    }

    private void MarkPositionPnlUnavailable(string reason)
    {
        if (_openPositions.Count == 0)
            return;
        PositionUnrealizedPnlMapping unavailable = CTraderPositionUnrealizedPnlMapper.Unavailable(_openPositions, reason);
        ApplyPositionPnlMapping(unavailable);
    }

    private void UpdatePositionPnlCells(IReadOnlyList<OpenPosition> positions)
    {
        foreach (OpenPosition position in positions)
        {
            DataGridViewRow? row = FindPositionRow(position.PositionId);
            if (row is null)
                continue;
            string currency = _accountSummary?.DepositCurrency ?? "";
            row.Cells[dataGridViewTextBoxColumn28.Index].Value =
                FormatPositionPnl(position.GrossUnrealizedPnl, position.UnrealizedPnlIsAvailable, currency);
            row.Cells[dataGridViewTextBoxColumn7.Index].Value =
                FormatPositionPnl(position.NetUnrealizedPnl, position.UnrealizedPnlIsAvailable, currency);
            string toolTip = PositionPnlToolTip(position);
            row.Cells[dataGridViewTextBoxColumn28.Index].ToolTipText = toolTip;
            row.Cells[dataGridViewTextBoxColumn7.Index].ToolTipText = toolTip;
        }
    }

    private void LogPositionPnlIssue(string issue)
    {
        if (string.Equals(issue, _lastPositionPnlIssue, StringComparison.Ordinal))
            return;
        _lastPositionPnlIssue = issue;
        Log("Nerealizovaný P/L není dostupný: " + issue);
    }

    private async Task RefreshPositionSpotSubscriptionsAsync(
        IReadOnlyList<OpenPosition> positions,
        int connectionGeneration,
        CancellationToken cancellationToken)
    {
        var desiredSymbols = positions.Select(position => position.SymbolId).ToHashSet();
        foreach (long symbolId in _positionSpotSubscriptions.Keys.Where(id => !desiredSymbols.Contains(id)).ToArray())
        {
            _positionSpotSubscriptions[symbolId].Dispose();
            _positionSpotSubscriptions.Remove(symbolId);
            _positionQuotes.Remove(symbolId);
            try
            {
                await _api.UnsubscribeSpotsAsync(symbolId);
            }
            catch (Exception ex)
            {
                Log($"CHYBA odhlášení kotace pro otevřené pozice {symbolId}: {ex.Message}");
            }
        }

        foreach (long symbolId in desiredSymbols.Where(id => !_positionSpotSubscriptions.ContainsKey(id)))
        {
            if (connectionGeneration != _connectionGeneration || cancellationToken.IsCancellationRequested || !_api.IsConnected)
                return;
            try
            {
                IDisposable subscription = await _api.SubscribeSpotsAsync(
                    symbolId, quote => ApplyPositionQuote(symbolId, quote, connectionGeneration));
                if (connectionGeneration != _connectionGeneration || cancellationToken.IsCancellationRequested || !_api.IsConnected)
                {
                    subscription.Dispose();
                    return;
                }
                _positionSpotSubscriptions.Add(symbolId, subscription);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log($"CHYBA načtení aktuální ceny otevřené pozice {symbolId}: {ex.Message}");
            }
        }
    }

    private void ApplyPositionQuote(long symbolId, SpotQuote quote, int connectionGeneration)
    {
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke((Action)(() => ApplyPositionQuote(symbolId, quote, connectionGeneration)));
            }
            catch (InvalidOperationException) when (IsDisposed || Disposing)
            {
            }
            return;
        }

        if (connectionGeneration != _connectionGeneration || !_api.IsConnected ||
            !_openPositions.Any(position => position.SymbolId == symbolId))
            return;

        _positionQuotes[symbolId] = (quote, connectionGeneration);
        int digits = Math.Clamp(_api.Symbols.FirstOrDefault(item => item.Id == symbolId)?.Digits ?? 2, 0, 28);
        IReadOnlyList<OpenPositionQuoteUpdate> updates = OpenPositionQuoteFormatter.CreateUpdates(
            symbolId, _openPositions, quote, digits);
        foreach (OpenPositionQuoteUpdate update in updates)
        {
            DataGridViewRow? row = FindPositionRow(update.PositionId);
            if (row is null)
                continue;
            DataGridViewCell priceCell = row.Cells[dataGridViewTextBoxColumn6.Index];
            priceCell.Value = update.PriceText;
            priceCell.ToolTipText = PositionQuoteToolTip(symbolId);
        }
    }

    private async Task BackfillWatchedHistoryAsync()
    {
        var watched = _config.Instruments.Where(i => i.Favorite && i.Watch).ToList();
        if (watched.Count == 0)
        {
            Log("Žádný oblíbený sledovaný instrument není nastaven; historické data nebyla stahována.");
            return;
        }

        DateTime toUtc = HistoricalM1DownloadService.FloorToMinuteUtc(DateTime.UtcNow);
        var configuredFrom = _config.HistoryFromUtc;
        foreach (var instrument in watched)
        {
            try
            {
                var latest = await _database.GetLatestCandleUtcAsync(_api.AccountId, instrument.Id, "M1");
                DateTime fromUtc = HistoricalM1DownloadService.FloorToMinuteUtc(latest.HasValue
                    ? latest.Value.AddMinutes(1)
                    : configuredFrom);

                if (fromUtc >= toUtc)
                {
                    Log($"Historie {instrument.Code}: lokální databáze je aktuální.");
                    continue;
                }

                var candles = await HistoricalM1DownloadService.DownloadAndSaveAsync(
                    _database, _api.AccountId, instrument.Id, instrument.Code, fromUtc, toUtc,
                    (requestFrom, requestTo, token) => _api.LoadM1Async(instrument.Id, requestFrom,
                        requestTo, Log, token), Log, CancellationToken.None);
                Log($"Historie {instrument.Code}: doplněno {candles.Count:N0} M1 svíček.");
            }
            catch (Exception ex)
            {
                Log($"CHYBA HISTORIE {instrument.Code}: {ex.Message}");
            }
        }
    }

    private async Task<AccountSummary?> RefreshAccountAsync()
    {
        if (_refreshingAccount)
            return null;

        if (_api.IsConnected && _positionRefreshSession.Cancellation is null)
            StartPositionUpdateSession();
        int connectionGeneration = _connectionGeneration;
        long snapshotVersion = _positionSnapshotVersion;
        _refreshingAccount = true;
        try
        {
            SetBusy(true);
            var summary = await _api.LoadAccountSummaryAsync(Log);
            _accountSummary = summary;
            string marginLevel = summary.MarginLevelPercent.HasValue
                ? $"{summary.MarginLevelPercent.Value:N2} % ({summary.MarginLevelSource})"
                : summary.MarginLevelSource;
            string currency = string.IsNullOrWhiteSpace(summary.DepositCurrency)
                ? "měna účtu nebyla vrácena API"
                : summary.DepositCurrency;

            lblAccountSummary.Text =
                $"Obchodní účet\n" +
                $"Account ID: {summary.AccountId}\n" +
                $"Login: {summary.TraderLogin}\n" +
                $"Prostředí: {summary.Environment}\n" +
                $"Broker: {(string.IsNullOrWhiteSpace(summary.BrokerName) ? "Nepodáno" : summary.BrokerName)}\n" +
                $"Typ účtu: {(string.IsNullOrWhiteSpace(summary.AccountType) ? "Nepodáno" : summary.AccountType)}\n" +
                $"Měna účtu: {currency}\n" +
                $"Pákový poměr: {(summary.Leverage > 0m ? $"1:{summary.Leverage:N0}" : "Nepodáno")}\n\n" +
                $"Aktuální stav (balance): {(summary.BalanceIsAvailable ? $"{summary.Balance:N2} {currency}" : "Není dostupný v této verzi SDK")}\n" +
                $"Vlastní kapitál (equity): {(summary.Equity.HasValue ? $"{summary.Equity.Value:N2} {currency} ({summary.EquitySource})" : summary.EquitySource)}\n" +
                $"Použitá marže: {(summary.UsedMarginIsAvailable ? $"{summary.UsedMargin:N2} {currency} ({summary.UsedMarginSource})" : "Nelze bezpečně určit z pozic/příkazů")}\n" +
                $"Volná marže: {(summary.FreeMargin.HasValue ? $"{summary.FreeMargin.Value:N2} {currency} ({summary.FreeMarginSource})" : summary.FreeMarginSource)}\n" +
                $"Úroveň marže: {marginLevel}\n\n" +
                $"Hrubý nerealizovaný P/L: {(summary.UnrealizedPnlIsAvailable && summary.GrossUnrealizedPnl.HasValue ? $"{summary.GrossUnrealizedPnl.Value:N2} {currency}" : summary.UnrealizedPnlStatus)}\n" +
                $"Čistý nerealizovaný P/L: {(summary.UnrealizedPnlIsAvailable && summary.NetUnrealizedPnl.HasValue ? $"{summary.NetUnrealizedPnl.Value:N2} {currency}" : summary.UnrealizedPnlStatus)}\n" +
                $"Bonus brokera: {summary.ManagerBonus:N2} {currency}\n" +
                $"IB bonus: {summary.IbBonus:N2} {currency}\n" +
                $"Nevyplatitelný bonus: {summary.NonWithdrawableBonus:N2} {currency}\n\n" +
                $"Načteno: {summary.UpdatedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm:ss}";
            if (_api.IsConnected && summary.AccountId == _api.AccountId &&
                connectionGeneration == _connectionGeneration && snapshotVersion == _positionSnapshotVersion)
            {
                _positionSnapshotVersion++;
                IReadOnlyList<OpenPosition> positions = summary.OpenPositionsWithUnrealizedPnl;
                ApplyPositionSnapshot(positions);
                if (summary.UnrealizedPnlIsAvailable)
                    _positionPnlRefreshScheduler.MarkSatisfied();
                CancellationToken cancellationToken =
                    _positionRefreshSession.Cancellation?.Token ?? CancellationToken.None;
                await RefreshPositionSpotSubscriptionsAsync(positions, connectionGeneration, cancellationToken);
                if (_api.IsConnected && connectionGeneration == _connectionGeneration)
                    positionPnlRefreshTimer.Start();
            }
            return summary;
        }
        catch (Exception ex)
        {
            lblAccountSummary.Text = "Údaje účtu se nepodařilo načíst.";
            Log("CHYBA ÚČTU: " + ex.Message);
            ShowError("Načtení informací o účtu se nezdařilo", ex);
            return null;
        }
        finally
        {
            _refreshingAccount = false;
            SetBusy(false);
            await TryStartPendingPositionPnlRefreshAsync();
        }
    }

    private void chkGlobalAutoTrading_CheckedChanged(object? sender, EventArgs e)
    {
        _config.GlobalAutoTradingEnabled = chkGlobalAutoTrading.Checked;
        SaveConfig();
        Log(chkGlobalAutoTrading.Checked
            ? "Globální povolení zapnuto; poloautomatické návrhy vyžadují také Auto a Schvalovat u instrumentu."
            : "Globální povolení automatického obchodování vypnuto.");
    }

    private void btnRefreshInstruments_Click(object? sender, EventArgs e)
    {
        if (_api.AccountId == 0)
        {
            MessageBox.Show(this, "Nejprve se přihlas k cTraderu.", "Instrumenty", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        RefreshInstrumentGrid();
        SaveConfig();
    }

    private void SaveConfig()
    {
        _config.ClientId = txtClientId.Text.Trim();
        _config.ProtectedClientSecret = ConfigStore.Protect(txtClientSecret.Text.Trim());
        _config.RedirectUri = txtRedirectUri.Text.Trim();
        _config.HistoryFromUtc = dtpHistoryFrom.Value.ToUniversalTime();
        _config.GlobalAutoTradingEnabled = chkGlobalAutoTrading.Checked;
        SaveMainWindowSettings();
        if (_gridLayoutInitialized)
        {
            SaveGridWidths(gridInstruments, "gridInstruments");
            SaveGridWidths(gridFavorites, "gridFavorites");
            SaveGridWidths(gridPositions, "gridPositions");
            SaveGridHeaderHeight(gridInstruments, "gridInstruments");
            SaveGridHeaderHeight(gridFavorites, "gridFavorites");
            SaveGridHeaderHeight(gridPositions, "gridPositions");
        }
        if (gridInstruments.DataSource is BindingList<InstrumentConfig> rows)
            _config.Instruments = rows.ToList();
        _configStore.Save(_config);
    }

    private static string SafeUnprotect(string value)
    {
        try { return ConfigStore.Unprotect(value); }
        catch { return ""; }
    }

    private void SaveMainWindowSettings()
    {
        if (!_mainWindowSettingsReady)
            return;
        var normalBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _config.MainWindowWidth = normalBounds.Width;
        _config.MainWindowHeight = normalBounds.Height;
        _config.MainWindowLeft = normalBounds.Left;
        _config.MainWindowTop = normalBounds.Top;
        _config.MainWindowMaximized = WindowState == FormWindowState.Maximized;
    }

    private void RestoreMainWindowSettings()
    {
        if (_config.MainWindowWidth >= MinimumSize.Width)
            Width = _config.MainWindowWidth;
        if (_config.MainWindowHeight >= MinimumSize.Height)
            Height = _config.MainWindowHeight;
        if (_config.MainWindowLeft != 0 || _config.MainWindowTop != 0)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(_config.MainWindowLeft, _config.MainWindowTop);
        }
    }

    private void SaveGridWidths(DataGridView grid, string key)
    {
        if (!_gridLayoutInitialized || _applyingGridLayout || grid.Columns.Count == 0)
            return;
        _config.GridColumnWidths[key] = string.Join(";", grid.Columns.Cast<DataGridViewColumn>()
            .Select(column => $"{column.Name}={column.Width}"));
        _config.GridColumnDisplayOrders[key] = string.Join(";", grid.Columns.Cast<DataGridViewColumn>()
            .Select(column => $"{column.Name}={column.DisplayIndex}"));
    }

    private void SaveGridHeaderHeight(DataGridView grid, string key)
    {
        if (!_gridLayoutInitialized || _applyingGridLayout)
            return;
        _config.GridColumnHeaderHeights[key] = grid.ColumnHeadersHeight;
    }

    private void ApplyGridDisplayOrder(DataGridView grid, string key)
    {
        if (!_config.GridColumnDisplayOrders.TryGetValue(key, out string? serialized) ||
            string.IsNullOrWhiteSpace(serialized))
            return;

        var displayOrders = serialized.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2 && int.TryParse(part[1], out _))
            .Select(part => (Name: part[0], Index: int.Parse(part[1], System.Globalization.CultureInfo.InvariantCulture)))
            .OrderBy(item => item.Index);
        foreach (var item in displayOrders)
        {
            if (grid.Columns.Contains(item.Name) && item.Index >= 0 && item.Index < grid.Columns.Count)
                grid.Columns[item.Name]!.DisplayIndex = item.Index;
        }
    }

    private void Grid_ColumnLayoutChanged(object? sender, DataGridViewColumnEventArgs e)
    {
        if (_gridLayoutInitialized && !_applyingGridLayout)
            SaveGridLayoutSafely();
    }

    private void Grid_ColumnHeadersHeightChanged(object? sender, EventArgs e)
    {
        if (_gridLayoutInitialized && !_applyingGridLayout && sender is DataGridView grid)
        {
            SaveGridHeaderHeight(grid, grid.Name);
            SaveGridLayoutSafely();
        }
    }

    private void SaveGridLayoutSafely()
    {
        try
        {
            SaveConfig();
            _gridLayoutSaveWarningShown = false;
        }
        catch (Exception exception)
        {
            if (_gridLayoutSaveWarningShown)
                return;

            _gridLayoutSaveWarningShown = true;
            ShowError("Uložení rozložení tabulky se nezdařilo", exception);
        }
    }

    private void RestoreGridLayout(DataGridView grid, string key)
    {
        bool wasApplyingLayout = _applyingGridLayout;
        _applyingGridLayout = true;
        try
        {
            ApplyGridWidths(grid, key);
            ApplyGridDisplayOrder(grid, key);
            if (_config.GridColumnHeaderHeights.TryGetValue(key, out int headerHeight) && headerHeight > 0)
                grid.ColumnHeadersHeight = headerHeight;
        }
        finally
        {
            _applyingGridLayout = wasApplyingLayout;
        }
    }

    private void ApplyGridWidths(DataGridView grid, string key)
    {
        if (!_config.GridColumnWidths.TryGetValue(key, out var serialized) || string.IsNullOrWhiteSpace(serialized)) return;
        var widths = serialized.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2)
            .ToDictionary(part => part[0], part => part[1], StringComparer.Ordinal);
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (widths.TryGetValue(column.Name, out var widthText) &&
                int.TryParse(widthText, out var width) && width >= column.MinimumWidth)
                column.Width = width;
        }
    }

    private static void ConfigureGrid(DataGridView grid)
    {
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.ScrollBars = ScrollBars.Both;
        grid.ColumnHeadersVisible = true;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.Gainsboro;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(grid.Font, FontStyle.Bold);
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
        grid.ColumnHeadersHeight = 24;
    }

    private void SetConnected(bool connected)
    {
        if (!connected)
            StopPositionUpdateSession("Účet cTrader není připojen.", updateRows: !_isClosing);
        lblStatus.Text = connected ? "Připojeno: " + _api.AccountDescription : "Nepřipojeno";
        lblStatus.ForeColor = connected ? Color.DarkGreen : Color.Firebrick;
        btnLoadHistory.Enabled = connected;
        btnRefreshAccount.Enabled = connected;
        btnRefreshPositions.Enabled = connected && !_refreshingPositions;
    }

    private void SetBusy(bool busy)
    {
        btnConnect.Enabled = !busy;
        btnReauthorize.Enabled = !busy;
        btnSave.Enabled = !busy;
        btnLoadHistory.Enabled = !busy && _api.IsConnected;
        btnRefreshAccount.Enabled = !busy && _api.IsConnected;
        btnRefreshPositions.Enabled = !busy && _api.IsConnected && !_refreshingPositions;
        UseWaitCursor = busy;
    }

    private void StartPositionUpdateSession()
    {
        if (_isClosing || !_api.IsConnected)
            return;

        positionPnlRefreshTimer.Stop();
        _positionPnlRefreshScheduler.Stop();
        _positionRefreshSession.Start();
        _positionSnapshotVersion++;
        _positionSnapshotRefreshRequested = false;
        _positionSnapshotShowErrorsRequested = false;
        _lastPositionPnlIssue = null;
    }

    private void StopPositionUpdateSession(string reason, bool updateRows)
    {
        positionPnlRefreshTimer.Stop();
        _positionSnapshotVersion++;
        _positionSnapshotRefreshRequested = false;
        _positionSnapshotShowErrorsRequested = false;
        _positionPnlRefreshScheduler.Stop();
        _positionRefreshSession.Stop();

        foreach (IDisposable subscription in _positionSpotSubscriptions.Values)
            subscription.Dispose();
        _positionSpotSubscriptions.Clear();

        if (!updateRows || _openPositions.Count == 0)
            return;

        IReadOnlyList<OpenPosition> withoutPnl = CTraderPositionUnrealizedPnlMapper
            .Unavailable(_openPositions, reason).Positions;
        _openPositions = withoutPnl.Select(position => position with
        {
            UsedMargin = null,
            UsedMarginIsAvailable = false,
            UsedMarginUnavailableReason = reason
        }).ToArray();
        UpdatePositionRows(_openPositions);
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(message));
            return;
        }

        txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private void ShowError(string caption, Exception exception)
    {
        MessageBox.Show(this, exception.ToString(), caption,
            MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (!_runtimeInitialized)
        {
            base.OnFormClosed(e);
            return;
        }

        _isClosing = true;
        StopPositionUpdateSession("Aplikace byla zavřena.", updateRows: false);
        _positionQuotes.Clear();
        _api.Dispose();
        base.OnFormClosed(e);
    }
}
