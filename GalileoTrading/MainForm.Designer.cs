#nullable enable

namespace GalileoTrading;

partial class MainForm
{
    private System.ComponentModel.IContainer? components = null;
    private TabControl tabMain = null!;
    private TabPage tabConfiguration = null!;
    private TabPage tabInstruments = null!;
    private TabPage tabFavorites = null!;
    private TabPage tabAccount = null!;
    private TabPage tabPositions = null!;
    private DataGridView gridInstruments = null!;
    private TextBox txtInstrumentFilter = null!;
    private Label lblInstrumentFilter = null!;
    private DataGridView gridFavorites = null!;
    private CheckBox chkGlobalAutoTrading = null!;
    private Button btnRefreshInstruments = null!;
    private Label lblAccountSummary = null!;
    private Button btnRefreshAccount = null!;
    private DataGridView gridPositions = null!;
    private Button btnRefreshPositions = null!;
    private Panel panelPositionsToolbar = null!;
    private TableLayoutPanel layoutMain = null!;
    private TableLayoutPanel layoutCredentials = null!;
    private Label lblClientId = null!;
    private Label lblClientSecret = null!;
    private Label lblRedirectUri = null!;
    private Label lblHistoryFrom = null!;
    private DateTimePicker dtpHistoryFrom = null!;
    private TextBox txtClientId = null!;
    private TextBox txtClientSecret = null!;
    private TextBox txtRedirectUri = null!;
    private FlowLayoutPanel panelButtons = null!;
    private Button btnConnect = null!;
    private Button btnReauthorize = null!;
    private Button btnSave = null!;
    private Button btnLoadHistory = null!;
    private Panel panelStatus = null!;
    private Label lblStatus = null!;
    private GroupBox groupHistory = null!;
    private DataGridView gridCandles = null!;
    private GroupBox groupLog = null!;
    private TextBox txtLog = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components is not null))
            components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        tabMain = new TabControl();
        tabConfiguration = new TabPage();
        layoutMain = new TableLayoutPanel();
        layoutCredentials = new TableLayoutPanel();
        lblClientId = new Label();
        lblClientSecret = new Label();
        lblRedirectUri = new Label();
        txtClientId = new TextBox();
        txtClientSecret = new TextBox();
        txtRedirectUri = new TextBox();
        lblHistoryFrom = new Label();
        dtpHistoryFrom = new DateTimePicker();
        panelButtons = new FlowLayoutPanel();
        btnConnect = new Button();
        btnReauthorize = new Button();
        btnSave = new Button();
        btnLoadHistory = new Button();
        panelStatus = new Panel();
        lblStatus = new Label();
        groupHistory = new GroupBox();
        gridCandles = new DataGridView();
        groupLog = new GroupBox();
        txtLog = new TextBox();
        tabMain.SuspendLayout();
        tabConfiguration.SuspendLayout();
        layoutMain.SuspendLayout();
        layoutCredentials.SuspendLayout();
        panelButtons.SuspendLayout();
        panelStatus.SuspendLayout();
        groupHistory.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridCandles).BeginInit();
        groupLog.SuspendLayout();
        SuspendLayout();
        // 
        // tabMain
        // 
        tabMain.Dock = DockStyle.Fill;
        tabMain.Location = new Point(0, 0);
        tabMain.Name = "tabMain";
        tabMain.SelectedIndex = 0;
        tabMain.Size = new Size(1034, 721);
        tabMain.TabIndex = 0;
        // 
        // tabConfiguration
        // 
        tabConfiguration.Controls.Add(layoutMain);
        tabConfiguration.Location = new Point(4, 24);
        tabConfiguration.Name = "tabConfiguration";
        tabConfiguration.Padding = new Padding(12);
        tabConfiguration.Size = new Size(1026, 693);
        tabConfiguration.TabIndex = 0;
        tabConfiguration.Text = "Konfigurace";
        tabConfiguration.UseVisualStyleBackColor = true;
        // 
        // layoutMain
        // 
        layoutMain.ColumnCount = 1;
        layoutMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutMain.Controls.Add(layoutCredentials, 0, 0);
        layoutMain.Controls.Add(panelButtons, 0, 1);
        layoutMain.Controls.Add(panelStatus, 0, 2);
        layoutMain.Controls.Add(groupHistory, 0, 3);
        layoutMain.Controls.Add(groupLog, 0, 4);
        layoutMain.Dock = DockStyle.Fill;
        layoutMain.Location = new Point(12, 12);
        layoutMain.Name = "layoutMain";
        layoutMain.RowCount = 5;
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 112F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 58F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
        layoutMain.Size = new Size(1002, 669);
        layoutMain.TabIndex = 0;
        // 
        // layoutCredentials
        // 
        layoutCredentials.ColumnCount = 2;
        layoutCredentials.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145F));
        layoutCredentials.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutCredentials.Controls.Add(lblClientId, 0, 0);
        layoutCredentials.Controls.Add(txtClientId, 1, 0);
        layoutCredentials.Controls.Add(lblClientSecret, 0, 1);
        layoutCredentials.Controls.Add(txtClientSecret, 1, 1);
        layoutCredentials.Controls.Add(lblRedirectUri, 0, 2);
        layoutCredentials.Controls.Add(txtRedirectUri, 1, 2);
        layoutCredentials.Dock = DockStyle.Fill;
        layoutCredentials.Location = new Point(3, 3);
        layoutCredentials.Name = "layoutCredentials";
        layoutCredentials.RowCount = 3;
        layoutCredentials.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3333F));
        layoutCredentials.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3333F));
        layoutCredentials.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3333F));
        layoutCredentials.Size = new Size(996, 106);
        layoutCredentials.TabIndex = 0;
        // 
        // lblClientId
        // 
        lblClientId.Anchor = AnchorStyles.Left;
        lblClientId.AutoSize = true;
        lblClientId.Location = new Point(3, 11);
        lblClientId.Name = "lblClientId";
        lblClientId.Size = new Size(53, 15);
        lblClientId.TabIndex = 0;
        lblClientId.Text = "Client ID";
        // 
        // txtClientId
        // 
        txtClientId.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtClientId.Location = new Point(148, 8);
        txtClientId.Name = "txtClientId";
        txtClientId.Size = new Size(845, 23);
        txtClientId.TabIndex = 1;
        // 
        // lblClientSecret
        // 
        lblClientSecret.Anchor = AnchorStyles.Left;
        lblClientSecret.AutoSize = true;
        lblClientSecret.Location = new Point(3, 46);
        lblClientSecret.Name = "lblClientSecret";
        lblClientSecret.Size = new Size(73, 15);
        lblClientSecret.TabIndex = 2;
        lblClientSecret.Text = "Client Secret";
        // 
        // txtClientSecret
        // 
        txtClientSecret.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtClientSecret.Location = new Point(148, 43);
        txtClientSecret.Name = "txtClientSecret";
        txtClientSecret.Size = new Size(845, 23);
        txtClientSecret.TabIndex = 3;
        txtClientSecret.UseSystemPasswordChar = true;
        // 
        // lblRedirectUri
        // 
        lblRedirectUri.Anchor = AnchorStyles.Left;
        lblRedirectUri.AutoSize = true;
        lblRedirectUri.Location = new Point(3, 82);
        lblRedirectUri.Name = "lblRedirectUri";
        lblRedirectUri.Size = new Size(71, 15);
        lblRedirectUri.TabIndex = 4;
        lblRedirectUri.Text = "Redirect URI";
        // 
        // txtRedirectUri
        // 
        txtRedirectUri.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtRedirectUri.Location = new Point(148, 78);
        txtRedirectUri.Name = "txtRedirectUri";
        txtRedirectUri.Size = new Size(845, 23);
        txtRedirectUri.TabIndex = 5;
        // 
        // panelButtons
        // 
        panelButtons.Controls.Add(btnConnect);
        panelButtons.Controls.Add(btnReauthorize);
        panelButtons.Controls.Add(btnSave);
        panelButtons.Controls.Add(btnLoadHistory);
        panelButtons.Controls.Add(lblHistoryFrom);
        panelButtons.Controls.Add(dtpHistoryFrom);
        panelButtons.Dock = DockStyle.Fill;
        panelButtons.Location = new Point(3, 115);
        panelButtons.Name = "panelButtons";
        panelButtons.Padding = new Padding(0, 4, 0, 0);
        panelButtons.Size = new Size(996, 42);
        panelButtons.TabIndex = 1;
        panelButtons.WrapContents = false;
        // 
        // btnConnect
        // 
        btnConnect.Location = new Point(3, 7);
        btnConnect.Margin = new Padding(3, 3, 8, 3);
        btnConnect.Name = "btnConnect";
        btnConnect.Size = new Size(165, 32);
        btnConnect.TabIndex = 0;
        btnConnect.Text = "Přihlásit k cTrader";
        btnConnect.UseVisualStyleBackColor = true;
        btnConnect.Click += btnConnect_Click;
        // 
        // btnReauthorize
        // 
        btnReauthorize.Location = new Point(179, 7);
        btnReauthorize.Margin = new Padding(3, 3, 8, 3);
        btnReauthorize.Name = "btnReauthorize";
        btnReauthorize.Size = new Size(145, 32);
        btnReauthorize.TabIndex = 1;
        btnReauthorize.Text = "Nová autorizace";
        btnReauthorize.UseVisualStyleBackColor = true;
        btnReauthorize.Click += btnReauthorize_Click;
        // 
        // btnSave
        // 
        btnSave.Location = new Point(335, 7);
        btnSave.Margin = new Padding(3, 3, 8, 3);
        btnSave.Name = "btnSave";
        btnSave.Size = new Size(145, 32);
        btnSave.TabIndex = 2;
        btnSave.Text = "Uložit nastavení";
        btnSave.UseVisualStyleBackColor = true;
        btnSave.Click += btnSave_Click;
        // 
        // btnLoadHistory
        // 
        btnLoadHistory.Enabled = false;
        btnLoadHistory.Location = new Point(491, 7);
        btnLoadHistory.Margin = new Padding(3, 3, 8, 3);
        btnLoadHistory.Name = "btnLoadHistory";
        btnLoadHistory.Size = new Size(220, 32);
        btnLoadHistory.TabIndex = 3;
        btnLoadHistory.Text = "Dočíst sledovanou historii";
        btnLoadHistory.UseVisualStyleBackColor = true;
        btnLoadHistory.Click += btnLoadHistory_Click;
        lblHistoryFrom.Anchor = AnchorStyles.Left;
        lblHistoryFrom.AutoSize = true;
        lblHistoryFrom.Margin = new Padding(16, 10, 4, 3);
        lblHistoryFrom.Text = "Historie od";

        dtpHistoryFrom.Anchor = AnchorStyles.Left;
        dtpHistoryFrom.Format = DateTimePickerFormat.Short;
        dtpHistoryFrom.Location = new Point(760, 7);
        dtpHistoryFrom.Name = "dtpHistoryFrom";
        dtpHistoryFrom.Size = new Size(120, 23);

        // 
        // panelStatus
        // 
        panelStatus.Controls.Add(lblStatus);
        panelStatus.Dock = DockStyle.Fill;
        panelStatus.Location = new Point(3, 163);
        panelStatus.Name = "panelStatus";
        panelStatus.Padding = new Padding(0, 5, 0, 0);
        panelStatus.Size = new Size(996, 32);
        panelStatus.TabIndex = 2;
        // 
        // lblStatus
        // 
        lblStatus.AutoSize = true;
        lblStatus.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblStatus.ForeColor = Color.Firebrick;
        lblStatus.Location = new Point(3, 5);
        lblStatus.Name = "lblStatus";
        lblStatus.Size = new Size(78, 15);
        lblStatus.TabIndex = 0;
        lblStatus.Text = "Nepřipojeno";
        // 
        // groupHistory
        // 
        groupHistory.Controls.Add(gridCandles);
        groupHistory.Dock = DockStyle.Fill;
        groupHistory.Location = new Point(3, 201);
        groupHistory.Name = "groupHistory";
        groupHistory.Padding = new Padding(8);
        groupHistory.Size = new Size(996, 266);
        groupHistory.TabIndex = 3;
        groupHistory.TabStop = false;
        groupHistory.Text = "Načtená historická data – XAUUSD / M1";
        // 
        // gridCandles
        // 
        gridCandles.AllowUserToAddRows = false;
        gridCandles.AllowUserToDeleteRows = false;
        gridCandles.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridCandles.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        gridCandles.Dock = DockStyle.Fill;
        gridCandles.Location = new Point(8, 24);
        gridCandles.Name = "gridCandles";
        gridCandles.ReadOnly = true;
        gridCandles.RowHeadersWidth = 51;
        gridCandles.Size = new Size(980, 234);
        gridCandles.TabIndex = 0;
        // 
        // groupLog
        // 
        groupLog.Controls.Add(txtLog);
        groupLog.Dock = DockStyle.Fill;
        groupLog.Location = new Point(3, 473);
        groupLog.Name = "groupLog";
        groupLog.Padding = new Padding(8);
        groupLog.Size = new Size(996, 193);
        groupLog.TabIndex = 4;
        groupLog.TabStop = false;
        groupLog.Text = "Průběh a diagnostika";
        // 
        // txtLog
        // 
        txtLog.Dock = DockStyle.Fill;
        txtLog.Font = new Font("Consolas", 9F);
        txtLog.Location = new Point(8, 24);
        txtLog.Multiline = true;
        txtLog.Name = "txtLog";
        txtLog.ReadOnly = true;
        txtLog.ScrollBars = ScrollBars.Vertical;
        txtLog.Size = new Size(980, 161);
        txtLog.TabIndex = 0;
        // Additional application tabs
        tabInstruments = new TabPage("Instrumenty");
        tabFavorites = new TabPage("Oblíbené");
        tabAccount = new TabPage("Účet");
        tabPositions = new TabPage("Otevřené obchody");

        btnRefreshInstruments = new Button();
        btnRefreshInstruments.Text = "Načíst instrumenty z cTraderu";
        btnRefreshInstruments.Location = new Point(16, 16);
        btnRefreshInstruments.Size = new Size(220, 32);
        btnRefreshInstruments.Name = "btnRefreshInstruments";
        btnRefreshInstruments.Click += btnRefreshInstruments_Click;

        lblInstrumentFilter = new Label();
        lblInstrumentFilter.Text = "Filtrovat:";
        lblInstrumentFilter.Location = new Point(250, 25);
        lblInstrumentFilter.AutoSize = true;

        txtInstrumentFilter = new TextBox();
        txtInstrumentFilter.Name = "txtInstrumentFilter";
        txtInstrumentFilter.Location = new Point(310, 21);
        txtInstrumentFilter.Size = new Size(300, 23);
        txtInstrumentFilter.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        txtInstrumentFilter.TextChanged += txtInstrumentFilter_TextChanged;

        gridInstruments = new DataGridView();
        gridInstruments.Name = "gridInstruments";
        gridInstruments.Location = new Point(16, 56);
        gridInstruments.Size = new Size(970, 586);
        gridInstruments.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        gridInstruments.AllowUserToAddRows = false;
        gridInstruments.AutoGenerateColumns = false;
        gridInstruments.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "SymbolId", HeaderText = "Symbol ID", DataPropertyName = "Id", ReadOnly = true, Width = 80 });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "SymbolCode", HeaderText = "Kód instrumentu", DataPropertyName = "Code", ReadOnly = true, Width = 125 });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "SymbolName", HeaderText = "Název", DataPropertyName = "Name", ReadOnly = true, Width = 170 });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "CatalogMinLots", HeaderText = "Min šarže", DataPropertyName = "MinLots", ReadOnly = true, Width = 75, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "CatalogMaxLots", HeaderText = "Max šarže", DataPropertyName = "MaxLots", ReadOnly = true, Width = 75, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "CatalogStepLots", HeaderText = "Krok", DataPropertyName = "StepLots", ReadOnly = true, Width = 75, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });
        gridInstruments.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Metadata", DataPropertyName = "Description", ReadOnly = true, Width = 290 });
        gridInstruments.Columns.Add(new DataGridViewButtonColumn { Name = "FavoriteAction", HeaderText = "Oblíbené", Text = "Přidat", UseColumnTextForButtonValue = true, Width = 90 });
        gridInstruments.CellContentClick += gridInstruments_CellContentClick;
        tabInstruments.Controls.Add(btnRefreshInstruments);
        tabInstruments.Controls.Add(lblInstrumentFilter);
        tabInstruments.Controls.Add(txtInstrumentFilter);
        tabInstruments.Controls.Add(gridInstruments);

        chkGlobalAutoTrading = new CheckBox();
        chkGlobalAutoTrading.AutoSize = true;
        chkGlobalAutoTrading.Text = "Globální povolení automatického obchodování";
        chkGlobalAutoTrading.Location = new Point(16, 16);
        chkGlobalAutoTrading.Name = "chkGlobalAutoTrading";
        chkGlobalAutoTrading.CheckedChanged += chkGlobalAutoTrading_CheckedChanged;

        gridFavorites = new DataGridView();
        gridFavorites.Name = "gridFavorites";
        gridFavorites.Location = new Point(16, 56);
        gridFavorites.Size = new Size(970, 586);
        gridFavorites.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        gridFavorites.AllowUserToAddRows = false;
        gridFavorites.AutoGenerateColumns = false;
        gridFavorites.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridFavorites.AllowUserToOrderColumns = true;
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteCode", HeaderText = "Kód", DataPropertyName = "Code", ReadOnly = true, Width = 85 });
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteName", HeaderText = "Název", DataPropertyName = "Name", ReadOnly = true, Width = 120 });
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteSpreadPips", HeaderText = "Spread (pips, ruční)", DataPropertyName = "SpreadPips", ReadOnly = false, Width = 110, DefaultCellStyle = new DataGridViewCellStyle { Format = "N1" } });
        gridFavorites.Columns.Add(new DataGridViewCheckBoxColumn { Name = "FavoriteWatch", HeaderText = "Sledovat", DataPropertyName = "Watch", Width = 70 });
        gridFavorites.Columns.Add(new DataGridViewCheckBoxColumn { Name = "FavoriteAuto", HeaderText = "Auto", DataPropertyName = "AutoTrading", Width = 60 });
        gridFavorites.Columns.Add(new DataGridViewCheckBoxColumn { Name = "FavoriteApproval", HeaderText = "Schvalovat", DataPropertyName = "TradeApprovalEnabled", Width = 80 });
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteMinLots", HeaderText = "Min šarže", DataPropertyName = "MinLots", ReadOnly = true, Width = 75, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteMaxLots", HeaderText = "Max šarže", DataPropertyName = "MaxLots", ReadOnly = true, Width = 75, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });
        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteStepLots", HeaderText = "Krok", DataPropertyName = "StepLots", ReadOnly = true, Width = 65, DefaultCellStyle = new DataGridViewCellStyle { Format = "0.##########", NullValue = "—" } });

        gridFavorites.Columns.Add(new DataGridViewTextBoxColumn { Name = "FavoriteStrategy", HeaderText = "Strategie", DataPropertyName = "StrategyName", ReadOnly = true, Width = 105 });
        gridFavorites.Columns.Add(new DataGridViewButtonColumn { Name = "StrategyAction", HeaderText = "Nastavení", Text = "Strategie", UseColumnTextForButtonValue = true, Width = 85 });
        gridFavorites.Columns.Add(new DataGridViewButtonColumn { Name = "BacktestAction", HeaderText = "Simulace", Text = "Simulovat", UseColumnTextForButtonValue = true, Width = 85 });
        gridFavorites.Columns.Add(new DataGridViewButtonColumn { Name = "DemoTradeAction", HeaderText = "Demo", Text = "Otevřít obchod", UseColumnTextForButtonValue = true, Width = 110 });
        gridFavorites.Columns.Add(new DataGridViewButtonColumn { Name = "MonitorAction", HeaderText = "Signály", Text = "Sledovat obchody", UseColumnTextForButtonValue = true, Width = 125 });
        gridFavorites.Columns.Add(new DataGridViewButtonColumn { Name = "RemoveFavorite", HeaderText = "Oblíbené", Text = "Odebrat", UseColumnTextForButtonValue = true, Width = 90 });
        gridFavorites.CellContentClick += gridFavorites_CellContentClick;
        gridFavorites.CellValueChanged += gridFavorites_CellValueChanged;
        gridFavorites.CellValidating += gridFavorites_CellValidating;
        gridFavorites.CurrentCellDirtyStateChanged += gridFavorites_CurrentCellDirtyStateChanged;
        tabFavorites.Controls.Add(chkGlobalAutoTrading);
        tabFavorites.Controls.Add(gridFavorites);

        btnRefreshAccount = new Button();
        btnRefreshAccount.Name = "btnRefreshAccount";
        btnRefreshAccount.Text = "Načíst údaje účtu";
        btnRefreshAccount.Location = new Point(16, 16);
        btnRefreshAccount.Size = new Size(180, 32);
        btnRefreshAccount.Enabled = false;
        btnRefreshAccount.Click += btnRefreshAccount_Click;

        lblAccountSummary = new Label();
        lblAccountSummary.AutoSize = false;
        lblAccountSummary.Location = new Point(16, 56);
        lblAccountSummary.Size = new Size(970, 580);
        lblAccountSummary.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        lblAccountSummary.Padding = new Padding(12);
        lblAccountSummary.Text = "Účet zatím není načten.";
        tabAccount.Controls.Add(btnRefreshAccount);
        tabAccount.Controls.Add(lblAccountSummary);

        gridPositions = new DataGridView();
        gridPositions.Name = "gridPositions";
        gridPositions.Dock = DockStyle.Fill;
        gridPositions.ReadOnly = true;
        gridPositions.AllowUserToAddRows = false;
        gridPositions.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridPositions.AllowUserToOrderColumns = true;
        gridPositions.Columns.Add("PositionId", "ID pozice");
        gridPositions.Columns.Add("Instrument", "Instrument");
        gridPositions.Columns.Add("Direction", "Směr");
        gridPositions.Columns.Add("Volume", "Objem (loty)");
        gridPositions.Columns.Add("EntryPrice", "Vstupní cena");
        gridPositions.Columns.Add("CurrentPrice", "Aktuální cena");
        gridPositions.Columns.Add("NetProfit", "Zisk / ztráta");
        gridPositions.Columns.Add("UsedMargin", "Použitá marže");
        gridPositions.Columns.Add("StopLoss", "SL");
        gridPositions.Columns.Add("TakeProfit", "TP");
        gridPositions.Columns.Add("OpenedAt", "Otevřeno");
        panelPositionsToolbar = new Panel();
        panelPositionsToolbar.Dock = DockStyle.Top;
        panelPositionsToolbar.Height = 48;
        btnRefreshPositions = new Button();
        btnRefreshPositions.Name = "btnRefreshPositions";
        btnRefreshPositions.Text = "Načíst otevřené obchody";
        btnRefreshPositions.Location = new Point(12, 8);
        btnRefreshPositions.Size = new Size(220, 32);
        btnRefreshPositions.Enabled = false;
        btnRefreshPositions.Click += btnRefreshPositions_Click;
        panelPositionsToolbar.Controls.Add(btnRefreshPositions);
        tabPositions.Controls.Add(gridPositions);
        tabPositions.Controls.Add(panelPositionsToolbar);
        tabMain.Controls.Add(tabPositions);
        tabMain.Controls.Add(tabFavorites);
        tabMain.Controls.Add(tabInstruments);
        tabMain.Controls.Add(tabAccount);
        tabMain.Controls.Add(tabConfiguration);

        // 
        // MainForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1034, 721);
        Controls.Add(tabMain);
        MinimumSize = new Size(850, 600);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Galileo Trading – cTrader API test";
        FormClosing += MainForm_FormClosing;
        tabMain.ResumeLayout(false);
        tabConfiguration.ResumeLayout(false);
        tabInstruments.ResumeLayout(false);
        tabFavorites.ResumeLayout(false);
        tabAccount.ResumeLayout(false);
        tabPositions.ResumeLayout(false);
        layoutMain.ResumeLayout(false);
        layoutCredentials.ResumeLayout(false);
        layoutCredentials.PerformLayout();
        panelButtons.ResumeLayout(false);
        panelStatus.ResumeLayout(false);
        panelStatus.PerformLayout();
        groupHistory.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)gridCandles).EndInit();
        groupLog.ResumeLayout(false);
        groupLog.PerformLayout();
        ResumeLayout(false);
    }
}
