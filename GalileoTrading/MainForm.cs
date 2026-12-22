using System.ComponentModel;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading;

public partial class MainForm : Form
{
    private readonly ConfigStore _configStore = new();
    private readonly HistoryDatabase _database = new();
    private readonly CTraderApi _api = new();
    private AppConfig _config;

    public MainForm()
    {
        InitializeComponent();

        _config = _configStore.Load();
        txtClientId.Text = _config.ClientId;
        txtClientSecret.Text = SafeUnprotect(_config.ProtectedClientSecret);
        txtRedirectUri.Text = string.IsNullOrWhiteSpace(_config.RedirectUri)
            ? "http://127.0.0.1:43821/"
            : _config.RedirectUri;

        chkGlobalAutoTrading.Checked = _config.GlobalAutoTradingEnabled;
        gridInstruments.DataSource = new BindingList<InstrumentConfig>(_config.Instruments);
        SetConnected(false);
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
        try
        {
            SaveConfig();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Uložení nastavení se nezdařilo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            SetConnected(true);
            RefreshInstrumentGrid();
            Log("Přihlášení dokončeno. Automatické obchodování zatím není implementováno.");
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

    private async Task LoadHistoryAsync()
    {
        try
        {
            SetBusy(true);
            var symbol = _api.Symbols.FirstOrDefault(s =>
                string.Equals(s.Name, "XAUUSD", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(symbol.Name))
                symbol = _api.Symbols.FirstOrDefault(s =>
                    s.Name.Contains("XAUUSD", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(symbol.Name))
                symbol = _api.Symbols.FirstOrDefault(s =>
                    s.Name.Contains("GOLD", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(symbol.Name))
                throw new InvalidOperationException(
                    "V seznamu instrumentů demo účtu nebyl nalezen XAUUSD ani GOLD. " +
                    "Zkontroluj, zda Pepperstone tento instrument nabízí pod jiným názvem.");

            Log($"Stahuji {symbol.Name} (symbol ID {symbol.Id}), M1, poslední 3 dny...");
            var to = DateTimeOffset.UtcNow;
            var from = to.AddDays(-3);
            var candles = await _api.LoadM1Async(symbol.Id, from, to, Log);
            await _database.SaveCandlesAsync(_api.AccountId, symbol.Id, symbol.Name, candles);
            var gridRows = candles.OrderByDescending(c => c.TimeUtc).Take(300)
                .OrderBy(c => c.TimeUtc).ToList();
            gridCandles.DataSource = new BindingList<CandleRow>(gridRows);
            Log($"Hotovo: {candles.Count:N0} svíček uloženo do galileotrading.db. " +
                $"Zobrazeno posledních {gridRows.Count:N0}.");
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
        var rows = _api.Symbols.Select(symbol =>
        {
            if (existing.TryGetValue(symbol.Id, out var saved))
            {
                saved.Name = symbol.Name;
                return saved;
            }
            return new InstrumentConfig { Id = symbol.Id, Name = symbol.Name, Watch = false, AutoTrading = false };
        }).ToList();
        _config.Instruments = rows;
        gridInstruments.DataSource = new BindingList<InstrumentConfig>(rows);
        Log($"V seznamu instrumentů zobrazeno {rows.Count:N0} položek.");
    }

    private void chkGlobalAutoTrading_CheckedChanged(object? sender, EventArgs e)
    {
        _config.GlobalAutoTradingEnabled = chkGlobalAutoTrading.Checked;
        Log(chkGlobalAutoTrading.Checked
            ? "Globální automatické obchodování povoleno (funkce zatím není implementována)."
            : "Globální automatické obchodování zakázáno.");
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
        _config.GlobalAutoTradingEnabled = chkGlobalAutoTrading.Checked;
        if (gridInstruments.DataSource is BindingList<InstrumentConfig> rows)
            _config.Instruments = rows.ToList();
        _configStore.Save(_config);
    }

    private static string SafeUnprotect(string value)
    {
        try { return ConfigStore.Unprotect(value); }
        catch { return ""; }
    }

    private void SetConnected(bool connected)
    {
        lblStatus.Text = connected ? "Připojeno: " + _api.AccountDescription : "Nepřipojeno";
        lblStatus.ForeColor = connected ? Color.DarkGreen : Color.Firebrick;
        btnLoadHistory.Enabled = connected;
    }

    private void SetBusy(bool busy)
    {
        btnConnect.Enabled = !busy;
        btnReauthorize.Enabled = !busy;
        btnSave.Enabled = !busy;
        btnLoadHistory.Enabled = !busy && _api.AccountId != 0;
        UseWaitCursor = busy;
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
        _api.Dispose();
        base.OnFormClosed(e);
    }
}
