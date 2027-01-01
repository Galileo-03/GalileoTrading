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
    private System.Windows.Forms.Timer positionPnlRefreshTimer = null!;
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
        positionPnlRefreshTimer = new System.Windows.Forms.Timer(components);
        tabMain = new TabControl();
        tabPositions = new TabPage();
        gridPositions = new DataGridView();
        dataGridViewTextBoxColumn1 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn2 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn3 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn4 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn5 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn6 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn7 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn8 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn9 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn10 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn11 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn28 = new DataGridViewTextBoxColumn();
        panelPositionsToolbar = new Panel();
        btnRefreshPositions = new Button();
        positionPnlRefreshTimer.Interval = 2500;
        positionPnlRefreshTimer.Tick += positionPnlRefreshTimer_Tick;
        tabFavorites = new TabPage();
        chkGlobalAutoTrading = new CheckBox();
        gridFavorites = new DataGridView();
        dataGridViewTextBoxColumn12 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn13 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn14 = new DataGridViewTextBoxColumn();
        dataGridViewCheckBoxColumn1 = new DataGridViewCheckBoxColumn();
        dataGridViewCheckBoxColumn2 = new DataGridViewCheckBoxColumn();
        dataGridViewCheckBoxColumn3 = new DataGridViewCheckBoxColumn();
        dataGridViewTextBoxColumn15 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn16 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn17 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn18 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn27 = new DataGridViewTextBoxColumn();
        dataGridViewButtonColumn1 = new DataGridViewButtonColumn();
        dataGridViewButtonColumn2 = new DataGridViewButtonColumn();
        dataGridViewButtonColumn3 = new DataGridViewButtonColumn();
        dataGridViewButtonColumn4 = new DataGridViewButtonColumn();
        dataGridViewButtonColumn5 = new DataGridViewButtonColumn();
        tabInstruments = new TabPage();
        btnRefreshInstruments = new Button();
        lblInstrumentFilter = new Label();
        txtInstrumentFilter = new TextBox();
        gridInstruments = new DataGridView();
        dataGridViewTextBoxColumn19 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn20 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn21 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn22 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn23 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn24 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn25 = new DataGridViewTextBoxColumn();
        dataGridViewTextBoxColumn26 = new DataGridViewTextBoxColumn();
        dataGridViewButtonColumn6 = new DataGridViewButtonColumn();
        tabAccount = new TabPage();
        btnRefreshAccount = new Button();
        lblAccountSummary = new Label();
        tabConfiguration = new TabPage();
        layoutMain = new TableLayoutPanel();
        layoutCredentials = new TableLayoutPanel();
        lblClientId = new Label();
        txtClientId = new TextBox();
        lblClientSecret = new Label();
        txtClientSecret = new TextBox();
        lblRedirectUri = new Label();
        txtRedirectUri = new TextBox();
        panelButtons = new FlowLayoutPanel();
        btnConnect = new Button();
        btnReauthorize = new Button();
        btnSave = new Button();
        btnLoadHistory = new Button();
        lblHistoryFrom = new Label();
        dtpHistoryFrom = new DateTimePicker();
        panelStatus = new Panel();
        lblStatus = new Label();
        groupLog = new GroupBox();
        txtLog = new TextBox();
        tabMain.SuspendLayout();
        tabPositions.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridPositions).BeginInit();
        panelPositionsToolbar.SuspendLayout();
        tabFavorites.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridFavorites).BeginInit();
        tabInstruments.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridInstruments).BeginInit();
        tabAccount.SuspendLayout();
        tabConfiguration.SuspendLayout();
        layoutMain.SuspendLayout();
        layoutCredentials.SuspendLayout();
        panelButtons.SuspendLayout();
        panelStatus.SuspendLayout();
        groupLog.SuspendLayout();
        SuspendLayout();
        // 
        // tabMain
        // 
        tabMain.Controls.Add(tabPositions);
        tabMain.Controls.Add(tabFavorites);
        tabMain.Controls.Add(tabInstruments);
        tabMain.Controls.Add(tabAccount);
        tabMain.Controls.Add(tabConfiguration);
        tabMain.Dock = DockStyle.Fill;
        tabMain.Location = new Point(0, 0);
        tabMain.Name = "tabMain";
        tabMain.SelectedIndex = 0;
        tabMain.Size = new Size(1034, 721);
        tabMain.TabIndex = 0;
        // 
        // tabPositions
        // 
        tabPositions.Controls.Add(gridPositions);
        tabPositions.Controls.Add(panelPositionsToolbar);
        tabPositions.Location = new Point(4, 24);
        tabPositions.Name = "tabPositions";
        tabPositions.Size = new Size(1026, 693);
        tabPositions.TabIndex = 0;
        tabPositions.Text = "Otevřené obchody";
        // 
        // gridPositions
        // 
        gridPositions.AllowUserToAddRows = false;
        gridPositions.AllowUserToOrderColumns = true;
        gridPositions.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridPositions.Columns.AddRange(new DataGridViewColumn[] { dataGridViewTextBoxColumn1, dataGridViewTextBoxColumn2, dataGridViewTextBoxColumn3, dataGridViewTextBoxColumn4, dataGridViewTextBoxColumn5, dataGridViewTextBoxColumn6, dataGridViewTextBoxColumn28, dataGridViewTextBoxColumn7, dataGridViewTextBoxColumn8, dataGridViewTextBoxColumn9, dataGridViewTextBoxColumn10, dataGridViewTextBoxColumn11 });
        gridPositions.Dock = DockStyle.Fill;
        gridPositions.Location = new Point(0, 48);
        gridPositions.Name = "gridPositions";
        gridPositions.ReadOnly = true;
        gridPositions.Size = new Size(1026, 645);
        gridPositions.TabIndex = 0;
        // 
        // dataGridViewTextBoxColumn1
        // 
        dataGridViewTextBoxColumn1.HeaderText = "ID pozice";
        dataGridViewTextBoxColumn1.Name = "dataGridViewTextBoxColumn1";
        dataGridViewTextBoxColumn1.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn2
        // 
        dataGridViewTextBoxColumn2.HeaderText = "Instrument";
        dataGridViewTextBoxColumn2.Name = "dataGridViewTextBoxColumn2";
        dataGridViewTextBoxColumn2.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn3
        // 
        dataGridViewTextBoxColumn3.HeaderText = "Směr";
        dataGridViewTextBoxColumn3.Name = "dataGridViewTextBoxColumn3";
        dataGridViewTextBoxColumn3.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn4
        // 
        dataGridViewTextBoxColumn4.HeaderText = "Objem (loty)";
        dataGridViewTextBoxColumn4.Name = "dataGridViewTextBoxColumn4";
        dataGridViewTextBoxColumn4.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn5
        // 
        dataGridViewTextBoxColumn5.HeaderText = "Vstupní cena";
        dataGridViewTextBoxColumn5.Name = "dataGridViewTextBoxColumn5";
        dataGridViewTextBoxColumn5.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn6
        // 
        dataGridViewTextBoxColumn6.HeaderText = "Aktuální cena";
        dataGridViewTextBoxColumn6.Name = "dataGridViewTextBoxColumn6";
        dataGridViewTextBoxColumn6.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn7
        // 
        dataGridViewTextBoxColumn7.HeaderText = "Čistý nerealizovaný P/L";
        dataGridViewTextBoxColumn7.Name = "dataGridViewTextBoxColumn7";
        dataGridViewTextBoxColumn7.ReadOnly = true;
        //
        // dataGridViewTextBoxColumn28
        //
        dataGridViewTextBoxColumn28.HeaderText = "Hrubý nerealizovaný P/L";
        dataGridViewTextBoxColumn28.Name = "GrossUnrealizedPnl";
        dataGridViewTextBoxColumn28.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn8
        // 
        dataGridViewTextBoxColumn8.HeaderText = "Použitá marže";
        dataGridViewTextBoxColumn8.Name = "dataGridViewTextBoxColumn8";
        dataGridViewTextBoxColumn8.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn9
        // 
        dataGridViewTextBoxColumn9.HeaderText = "SL";
        dataGridViewTextBoxColumn9.Name = "dataGridViewTextBoxColumn9";
        dataGridViewTextBoxColumn9.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn10
        // 
        dataGridViewTextBoxColumn10.HeaderText = "TP";
        dataGridViewTextBoxColumn10.Name = "dataGridViewTextBoxColumn10";
        dataGridViewTextBoxColumn10.ReadOnly = true;
        // 
        // dataGridViewTextBoxColumn11
        // 
        dataGridViewTextBoxColumn11.HeaderText = "Otevřeno";
        dataGridViewTextBoxColumn11.Name = "dataGridViewTextBoxColumn11";
        dataGridViewTextBoxColumn11.ReadOnly = true;
        // 
        // panelPositionsToolbar
        // 
        panelPositionsToolbar.Controls.Add(btnRefreshPositions);
        panelPositionsToolbar.Dock = DockStyle.Top;
        panelPositionsToolbar.Location = new Point(0, 0);
        panelPositionsToolbar.Name = "panelPositionsToolbar";
        panelPositionsToolbar.Size = new Size(1026, 48);
        panelPositionsToolbar.TabIndex = 1;
        // 
        // btnRefreshPositions
        // 
        btnRefreshPositions.Enabled = false;
        btnRefreshPositions.Location = new Point(12, 8);
        btnRefreshPositions.Name = "btnRefreshPositions";
        btnRefreshPositions.Size = new Size(220, 32);
        btnRefreshPositions.TabIndex = 0;
        btnRefreshPositions.Text = "Načíst otevřené obchody";
        btnRefreshPositions.Click += btnRefreshPositions_Click;
        // 
        // tabFavorites
        // 
        tabFavorites.Controls.Add(chkGlobalAutoTrading);
        tabFavorites.Controls.Add(gridFavorites);
        tabFavorites.Location = new Point(4, 24);
        tabFavorites.Name = "tabFavorites";
        tabFavorites.Size = new Size(1026, 693);
        tabFavorites.TabIndex = 1;
        tabFavorites.Text = "Oblíbené";
        // 
        // chkGlobalAutoTrading
        // 
        chkGlobalAutoTrading.AutoSize = true;
        chkGlobalAutoTrading.Location = new Point(16, 16);
        chkGlobalAutoTrading.Name = "chkGlobalAutoTrading";
        chkGlobalAutoTrading.Size = new Size(275, 19);
        chkGlobalAutoTrading.TabIndex = 0;
        chkGlobalAutoTrading.Text = "Globální povolení automatického obchodování";
        chkGlobalAutoTrading.CheckedChanged += chkGlobalAutoTrading_CheckedChanged;
        // 
        // gridFavorites
        // 
        gridFavorites.AllowUserToAddRows = false;
        gridFavorites.AllowUserToOrderColumns = true;
        gridFavorites.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        gridFavorites.AutoGenerateColumns = false;
        gridFavorites.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridFavorites.Columns.AddRange(new DataGridViewColumn[] { dataGridViewTextBoxColumn27, dataGridViewTextBoxColumn12, dataGridViewTextBoxColumn13, dataGridViewTextBoxColumn14, dataGridViewCheckBoxColumn1, dataGridViewCheckBoxColumn2, dataGridViewCheckBoxColumn3, dataGridViewTextBoxColumn15, dataGridViewTextBoxColumn16, dataGridViewTextBoxColumn17, dataGridViewTextBoxColumn18, dataGridViewButtonColumn1, dataGridViewButtonColumn2, dataGridViewButtonColumn3, dataGridViewButtonColumn4, dataGridViewButtonColumn5 });
        gridFavorites.Location = new Point(16, 56);
        gridFavorites.Name = "gridFavorites";
        gridFavorites.Size = new Size(970, 586);
        gridFavorites.TabIndex = 1;
        gridFavorites.CellContentClick += gridFavorites_CellContentClick;
        gridFavorites.CellValidating += gridFavorites_CellValidating;
        gridFavorites.CellValueChanged += gridFavorites_CellValueChanged;
        gridFavorites.CurrentCellDirtyStateChanged += gridFavorites_CurrentCellDirtyStateChanged;
        // 
        // dataGridViewButtonColumn1
        // 
        dataGridViewButtonColumn1.HeaderText = "Backtest";
        dataGridViewButtonColumn1.Name = "BacktestAction";
        dataGridViewButtonColumn1.Text = "Simulace";
        dataGridViewButtonColumn1.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn1.Visible = true;
        // 
        // dataGridViewButtonColumn2
        // 
        dataGridViewButtonColumn2.HeaderText = "Demo";
        dataGridViewButtonColumn2.Name = "DemoTradeAction";
        dataGridViewButtonColumn2.Text = "Demo obchod";
        dataGridViewButtonColumn2.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn2.Visible = true;
        // 
        // dataGridViewButtonColumn3
        // 
        dataGridViewButtonColumn3.HeaderText = "Monitor";
        dataGridViewButtonColumn3.Name = "MonitorAction";
        dataGridViewButtonColumn3.Text = "Sledovat obchody";
        dataGridViewButtonColumn3.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn3.Visible = true;
        // 
        // dataGridViewButtonColumn4
        // 
        dataGridViewButtonColumn4.HeaderText = "Strategie";
        dataGridViewButtonColumn4.Name = "StrategyAction";
        dataGridViewButtonColumn4.Text = "Parametry strategie";
        dataGridViewButtonColumn4.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn4.Visible = true;
        // 
        // dataGridViewButtonColumn5
        // 
        dataGridViewButtonColumn5.HeaderText = "Odebrat";
        dataGridViewButtonColumn5.Name = "RemoveFavorite";
        dataGridViewButtonColumn5.Text = "Odebrat z oblíbených";
        dataGridViewButtonColumn5.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn5.Visible = true;
        dataGridViewTextBoxColumn27.DataPropertyName = "Id";
        dataGridViewTextBoxColumn27.HeaderText = "ID instrumentu";
        dataGridViewTextBoxColumn27.Name = "FavoriteId";
        dataGridViewTextBoxColumn27.ReadOnly = true;
        dataGridViewTextBoxColumn27.Visible = true;
        dataGridViewTextBoxColumn27.Width = 90;
        dataGridViewTextBoxColumn12.DataPropertyName = "Code";
        dataGridViewTextBoxColumn12.HeaderText = "Kód";
        dataGridViewTextBoxColumn12.Name = "FavoriteCode";
        dataGridViewTextBoxColumn12.ReadOnly = true;
        dataGridViewTextBoxColumn12.Visible = true;
        dataGridViewTextBoxColumn12.Width = 120;
        dataGridViewTextBoxColumn13.DataPropertyName = "Name";
        dataGridViewTextBoxColumn13.HeaderText = "Název instrumentu";
        dataGridViewTextBoxColumn13.Name = "FavoriteName";
        dataGridViewTextBoxColumn13.ReadOnly = true;
        dataGridViewTextBoxColumn13.Visible = true;
        dataGridViewTextBoxColumn13.Width = 170;
        dataGridViewTextBoxColumn14.DataPropertyName = "MinLots";
        dataGridViewTextBoxColumn14.HeaderText = "Min. loty";
        dataGridViewTextBoxColumn14.Name = "FavoriteMinLots";
        dataGridViewTextBoxColumn14.ReadOnly = true;
        dataGridViewTextBoxColumn14.Visible = true;
        dataGridViewCheckBoxColumn1.DataPropertyName = "Watch";
        dataGridViewCheckBoxColumn1.HeaderText = "Sledovat";
        dataGridViewCheckBoxColumn1.Name = "FavoriteWatch";
        dataGridViewCheckBoxColumn1.Visible = true;
        dataGridViewCheckBoxColumn2.DataPropertyName = "AutoTrading";
        dataGridViewCheckBoxColumn2.HeaderText = "Auto";
        dataGridViewCheckBoxColumn2.Name = "FavoriteAutoTrading";
        dataGridViewCheckBoxColumn2.Visible = true;
        dataGridViewCheckBoxColumn3.DataPropertyName = "TradeApprovalEnabled";
        dataGridViewCheckBoxColumn3.HeaderText = "Schvalovat";
        dataGridViewCheckBoxColumn3.Name = "FavoriteTradeApproval";
        dataGridViewCheckBoxColumn3.Visible = true;
        dataGridViewTextBoxColumn15.DataPropertyName = "MaxLots";
        dataGridViewTextBoxColumn15.HeaderText = "Max. loty";
        dataGridViewTextBoxColumn15.Name = "FavoriteMaxLots";
        dataGridViewTextBoxColumn15.ReadOnly = true;
        dataGridViewTextBoxColumn15.Visible = true;
        dataGridViewTextBoxColumn16.DataPropertyName = "StepLots";
        dataGridViewTextBoxColumn16.HeaderText = "Krok lotů";
        dataGridViewTextBoxColumn16.Name = "FavoriteStepLots";
        dataGridViewTextBoxColumn16.ReadOnly = true;
        dataGridViewTextBoxColumn16.Visible = true;
        dataGridViewTextBoxColumn17.DataPropertyName = "MarginEur";
        dataGridViewTextBoxColumn17.HeaderText = "Marže / obchod (EUR)";
        dataGridViewTextBoxColumn17.Name = "FavoriteMarginEur";
        dataGridViewTextBoxColumn17.Visible = true;
        dataGridViewTextBoxColumn18.DataPropertyName = "SpreadPips";
        dataGridViewTextBoxColumn18.HeaderText = "Spread (pips)";
        dataGridViewTextBoxColumn18.Name = "FavoriteSpreadPips";
        dataGridViewTextBoxColumn18.Visible = true;
        // 
        // tabInstruments
        // 
        tabInstruments.Controls.Add(btnRefreshInstruments);
        tabInstruments.Controls.Add(lblInstrumentFilter);
        tabInstruments.Controls.Add(txtInstrumentFilter);
        tabInstruments.Controls.Add(gridInstruments);
        tabInstruments.Location = new Point(4, 24);
        tabInstruments.Name = "tabInstruments";
        tabInstruments.Size = new Size(1026, 693);
        tabInstruments.TabIndex = 2;
        tabInstruments.Text = "Instrumenty";
        // 
        // btnRefreshInstruments
        // 
        btnRefreshInstruments.Location = new Point(16, 16);
        btnRefreshInstruments.Name = "btnRefreshInstruments";
        btnRefreshInstruments.Size = new Size(220, 32);
        btnRefreshInstruments.TabIndex = 0;
        btnRefreshInstruments.Text = "Načíst instrumenty z cTraderu";
        btnRefreshInstruments.Click += btnRefreshInstruments_Click;
        // 
        // lblInstrumentFilter
        // 
        lblInstrumentFilter.AutoSize = true;
        lblInstrumentFilter.Location = new Point(250, 25);
        lblInstrumentFilter.Name = "lblInstrumentFilter";
        lblInstrumentFilter.Size = new Size(53, 15);
        lblInstrumentFilter.TabIndex = 1;
        lblInstrumentFilter.Text = "Filtrovat:";
        // 
        // txtInstrumentFilter
        // 
        txtInstrumentFilter.Location = new Point(310, 21);
        txtInstrumentFilter.Name = "txtInstrumentFilter";
        txtInstrumentFilter.Size = new Size(300, 23);
        txtInstrumentFilter.TabIndex = 2;
        txtInstrumentFilter.TextChanged += txtInstrumentFilter_TextChanged;
        // 
        // gridInstruments
        // 
        gridInstruments.AllowUserToAddRows = false;
        gridInstruments.AllowUserToOrderColumns = true;
        gridInstruments.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        gridInstruments.AutoGenerateColumns = false;
        gridInstruments.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        gridInstruments.Columns.AddRange(new DataGridViewColumn[] { dataGridViewTextBoxColumn26, dataGridViewTextBoxColumn19, dataGridViewTextBoxColumn20, dataGridViewTextBoxColumn21, dataGridViewTextBoxColumn22, dataGridViewTextBoxColumn23, dataGridViewTextBoxColumn24, dataGridViewTextBoxColumn25, dataGridViewButtonColumn6 });
        gridInstruments.Location = new Point(16, 56);
        gridInstruments.Name = "gridInstruments";
        gridInstruments.Size = new Size(970, 586);
        gridInstruments.TabIndex = 3;
        gridInstruments.CellContentClick += gridInstruments_CellContentClick;
        // 
        // dataGridViewButtonColumn6
        // 
        dataGridViewButtonColumn6.HeaderText = "Oblíbené";
        dataGridViewButtonColumn6.Name = "FavoriteAction";
        dataGridViewButtonColumn6.Text = "Přidat do oblíbených";
        dataGridViewButtonColumn6.UseColumnTextForButtonValue = true;
        dataGridViewButtonColumn6.Visible = true;
        dataGridViewTextBoxColumn26.DataPropertyName = "Id";
        dataGridViewTextBoxColumn26.HeaderText = "ID instrumentu";
        dataGridViewTextBoxColumn26.Name = "InstrumentId";
        dataGridViewTextBoxColumn26.ReadOnly = true;
        dataGridViewTextBoxColumn26.Visible = true;
        dataGridViewTextBoxColumn26.Width = 90;
        dataGridViewTextBoxColumn19.DataPropertyName = "Code";
        dataGridViewTextBoxColumn19.HeaderText = "Kód";
        dataGridViewTextBoxColumn19.Name = "InstrumentCode";
        dataGridViewTextBoxColumn19.ReadOnly = true;
        dataGridViewTextBoxColumn19.Visible = true;
        dataGridViewTextBoxColumn19.Width = 120;
        dataGridViewTextBoxColumn20.DataPropertyName = "Name";
        dataGridViewTextBoxColumn20.HeaderText = "Název instrumentu";
        dataGridViewTextBoxColumn20.Name = "InstrumentName";
        dataGridViewTextBoxColumn20.ReadOnly = true;
        dataGridViewTextBoxColumn20.Visible = true;
        dataGridViewTextBoxColumn20.Width = 170;
        dataGridViewTextBoxColumn21.DataPropertyName = "Digits";
        dataGridViewTextBoxColumn21.HeaderText = "Desetinná místa";
        dataGridViewTextBoxColumn21.Name = "InstrumentDigits";
        dataGridViewTextBoxColumn21.ReadOnly = true;
        dataGridViewTextBoxColumn21.Visible = true;
        dataGridViewTextBoxColumn22.DataPropertyName = "MinLots";
        dataGridViewTextBoxColumn22.HeaderText = "Min. loty";
        dataGridViewTextBoxColumn22.Name = "InstrumentMinLots";
        dataGridViewTextBoxColumn22.ReadOnly = true;
        dataGridViewTextBoxColumn22.Visible = true;
        dataGridViewTextBoxColumn23.DataPropertyName = "MaxLots";
        dataGridViewTextBoxColumn23.HeaderText = "Max. loty";
        dataGridViewTextBoxColumn23.Name = "InstrumentMaxLots";
        dataGridViewTextBoxColumn23.ReadOnly = true;
        dataGridViewTextBoxColumn23.Visible = true;
        dataGridViewTextBoxColumn24.DataPropertyName = "StepLots";
        dataGridViewTextBoxColumn24.HeaderText = "Krok lotů";
        dataGridViewTextBoxColumn24.Name = "InstrumentStepLots";
        dataGridViewTextBoxColumn24.ReadOnly = true;
        dataGridViewTextBoxColumn24.Visible = true;
        dataGridViewTextBoxColumn25.DataPropertyName = "LotSizeUnits";
        dataGridViewTextBoxColumn25.HeaderText = "Jednotek / lot";
        dataGridViewTextBoxColumn25.Name = "InstrumentLotSizeUnits";
        dataGridViewTextBoxColumn25.ReadOnly = true;
        dataGridViewTextBoxColumn25.Visible = true;
        // 
        // tabAccount
        // 
        tabAccount.Controls.Add(btnRefreshAccount);
        tabAccount.Controls.Add(lblAccountSummary);
        tabAccount.Location = new Point(4, 24);
        tabAccount.Name = "tabAccount";
        tabAccount.Size = new Size(1026, 693);
        tabAccount.TabIndex = 3;
        tabAccount.Text = "Účet";
        // 
        // btnRefreshAccount
        // 
        btnRefreshAccount.Enabled = false;
        btnRefreshAccount.Location = new Point(16, 16);
        btnRefreshAccount.Name = "btnRefreshAccount";
        btnRefreshAccount.Size = new Size(180, 32);
        btnRefreshAccount.TabIndex = 0;
        btnRefreshAccount.Text = "Načíst údaje účtu";
        btnRefreshAccount.Click += btnRefreshAccount_Click;
        // 
        // lblAccountSummary
        // 
        lblAccountSummary.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        lblAccountSummary.Location = new Point(16, 56);
        lblAccountSummary.Name = "lblAccountSummary";
        lblAccountSummary.Padding = new Padding(12);
        lblAccountSummary.Size = new Size(970, 580);
        lblAccountSummary.TabIndex = 1;
        lblAccountSummary.Text = "Účet zatím není načten.";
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
        layoutMain.Controls.Add(groupLog, 0, 3);
        layoutMain.Dock = DockStyle.Fill;
        layoutMain.Location = new Point(12, 12);
        layoutMain.Name = "layoutMain";
        layoutMain.RowCount = 4;
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 112F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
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
        lblClientId.Location = new Point(3, 10);
        lblClientId.Name = "lblClientId";
        lblClientId.Size = new Size(52, 15);
        lblClientId.TabIndex = 0;
        lblClientId.Text = "Client ID";
        // 
        // txtClientId
        // 
        txtClientId.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtClientId.Location = new Point(148, 6);
        txtClientId.Name = "txtClientId";
        txtClientId.Size = new Size(845, 23);
        txtClientId.TabIndex = 1;
        // 
        // lblClientSecret
        // 
        lblClientSecret.Anchor = AnchorStyles.Left;
        lblClientSecret.AutoSize = true;
        lblClientSecret.Location = new Point(3, 45);
        lblClientSecret.Name = "lblClientSecret";
        lblClientSecret.Size = new Size(73, 15);
        lblClientSecret.TabIndex = 2;
        lblClientSecret.Text = "Client Secret";
        // 
        // txtClientSecret
        // 
        txtClientSecret.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtClientSecret.Location = new Point(148, 41);
        txtClientSecret.Name = "txtClientSecret";
        txtClientSecret.Size = new Size(845, 23);
        txtClientSecret.TabIndex = 3;
        txtClientSecret.UseSystemPasswordChar = true;
        // 
        // lblRedirectUri
        // 
        lblRedirectUri.Anchor = AnchorStyles.Left;
        lblRedirectUri.AutoSize = true;
        lblRedirectUri.Location = new Point(3, 80);
        lblRedirectUri.Name = "lblRedirectUri";
        lblRedirectUri.Size = new Size(71, 15);
        lblRedirectUri.TabIndex = 4;
        lblRedirectUri.Text = "Redirect URI";
        // 
        // txtRedirectUri
        // 
        txtRedirectUri.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        txtRedirectUri.Location = new Point(148, 76);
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
        // 
        // lblHistoryFrom
        // 
        lblHistoryFrom.Anchor = AnchorStyles.Left;
        lblHistoryFrom.AutoSize = true;
        lblHistoryFrom.Location = new Point(725, 15);
        lblHistoryFrom.Margin = new Padding(6, 3, 3, 3);
        lblHistoryFrom.Name = "lblHistoryFrom";
        lblHistoryFrom.Size = new Size(65, 15);
        lblHistoryFrom.TabIndex = 4;
        lblHistoryFrom.Text = "Historie od";
        // 
        // dtpHistoryFrom
        // 
        dtpHistoryFrom.Anchor = AnchorStyles.Left;
        dtpHistoryFrom.Format = DateTimePickerFormat.Short;
        dtpHistoryFrom.Location = new Point(796, 11);
        dtpHistoryFrom.Name = "dtpHistoryFrom";
        dtpHistoryFrom.Size = new Size(120, 23);
        dtpHistoryFrom.TabIndex = 5;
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
        lblStatus.Size = new Size(76, 15);
        lblStatus.TabIndex = 0;
        lblStatus.Text = "Nepřipojeno";
        // 
        // groupLog
        // 
        groupLog.Controls.Add(txtLog);
        groupLog.Dock = DockStyle.Fill;
        groupLog.Location = new Point(3, 201);
        groupLog.Name = "groupLog";
        groupLog.Padding = new Padding(8);
        groupLog.Size = new Size(996, 465);
        groupLog.TabIndex = 3;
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
        txtLog.Size = new Size(980, 433);
        txtLog.TabIndex = 0;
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
        tabPositions.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)gridPositions).EndInit();
        panelPositionsToolbar.ResumeLayout(false);
        tabFavorites.ResumeLayout(false);
        tabFavorites.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)gridFavorites).EndInit();
        tabInstruments.ResumeLayout(false);
        tabInstruments.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)gridInstruments).EndInit();
        tabAccount.ResumeLayout(false);
        tabConfiguration.ResumeLayout(false);
        layoutMain.ResumeLayout(false);
        layoutCredentials.ResumeLayout(false);
        layoutCredentials.PerformLayout();
        panelButtons.ResumeLayout(false);
        panelButtons.PerformLayout();
        panelStatus.ResumeLayout(false);
        panelStatus.PerformLayout();
        groupLog.ResumeLayout(false);
        groupLog.PerformLayout();
        ResumeLayout(false);
    }

    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn1;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn2;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn3;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn4;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn5;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn6;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn7;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn8;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn9;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn10;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn11;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn12;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn13;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn14;
    private DataGridViewCheckBoxColumn dataGridViewCheckBoxColumn1;
    private DataGridViewCheckBoxColumn dataGridViewCheckBoxColumn2;
    private DataGridViewCheckBoxColumn dataGridViewCheckBoxColumn3;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn15;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn16;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn17;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn18;
    private DataGridViewButtonColumn dataGridViewButtonColumn1;
    private DataGridViewButtonColumn dataGridViewButtonColumn2;
    private DataGridViewButtonColumn dataGridViewButtonColumn3;
    private DataGridViewButtonColumn dataGridViewButtonColumn4;
    private DataGridViewButtonColumn dataGridViewButtonColumn5;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn19;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn20;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn21;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn22;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn23;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn24;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn25;
    private DataGridViewButtonColumn dataGridViewButtonColumn6;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn26;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn27;
    private DataGridViewTextBoxColumn dataGridViewTextBoxColumn28 = null!;
}
