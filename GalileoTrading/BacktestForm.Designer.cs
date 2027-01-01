#nullable enable

namespace GalileoTrading;

partial class BacktestForm
{
    private System.ComponentModel.IContainer? components = null;
    private Label lblInstrument = null!;
    private Label lblFreeMargin = null!;
    private DateTimePicker dtpFromDate = null!;
    private DateTimePicker dtpToDate = null!;
    private Label lblFromYear = null!;
    private Label lblToDate = null!;
    private NumericUpDown nudMarginPercent = null!;
    private NumericUpDown nudEntryMove = null!;
    private NumericUpDown nudReversalMove = null!;
    private NumericUpDown nudLookbackMinutes = null!;
    private CheckBox chkIncludePreviousTradePeriod = null!;
    private NumericUpDown nudTakeProfit = null!;
    private NumericUpDown nudTrailingStop = null!;
    private NumericUpDown nudConcurrentTrades = null!;
    private NumericUpDown nudCombinationCount = null!;
    private GroupBox groupParameters = null!;
    private Panel panelParameterArea = null!;
    private TableLayoutPanel tableParameters = null!;
    private TableLayoutPanel tableTopArea = null!;
    private TableLayoutPanel tableStatus = null!;
    private Label lblStrategyType = null!;
    private ComboBox cboStrategyType = null!;
    private FlowLayoutPanel panelActions = null!;
    private Label lblMarginPercent = null!;
    private Label lblEntryMove = null!;
    private Label lblReversalMove = null!;
    private Label lblLookbackMinutes = null!;
    private Label lblIncludePreviousTradePeriod = null!;
    private Label lblTakeProfit = null!;
    private Label lblTrailingStop = null!;
    private Label lblConcurrentTrades = null!;
    private Label lblCombinationCount = null!;
    private Button btnRun = null!;
    private Button btnOptimize = null!;
    private Button btnHistoryDiagnostics = null!;
    private Label lblStatus = null!;
    private Label lblResult = null!;
    private DataGridView gridTrades = null!;
    private DataGridView gridOptimization = null!;
    private SplitContainer splitMain = null!;
    private SplitContainer splitResults = null!;
    private SplitContainer splitOptimizationChart = null!;
    private Panel panelChart = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components is not null) components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        lblInstrument = new Label();
        lblFreeMargin = new Label();
        lblFromYear = new Label();
        lblToDate = new Label();
        dtpFromDate = new DateTimePicker();
        dtpToDate = new DateTimePicker();
        nudMarginPercent = new NumericUpDown();
        nudEntryMove = new NumericUpDown();
        nudReversalMove = new NumericUpDown();
        nudLookbackMinutes = new NumericUpDown();
        chkIncludePreviousTradePeriod = new CheckBox();
        nudTakeProfit = new NumericUpDown();
        nudTrailingStop = new NumericUpDown();
        nudConcurrentTrades = new NumericUpDown();
        nudCombinationCount = new NumericUpDown();
        groupParameters = new GroupBox();
        tableParameters = new TableLayoutPanel();
        lblStrategyType = new Label();
        cboStrategyType = new ComboBox();
        lblMarginPercent = new Label();
        lblEntryMove = new Label();
        lblReversalMove = new Label();
        lblLookbackMinutes = new Label();
        lblTakeProfit = new Label();
        lblTrailingStop = new Label();
        lblConcurrentTrades = new Label();
        lblIncludePreviousTradePeriod = new Label();
        tableTopArea = new TableLayoutPanel();
        panelParameterArea = new Panel();
        tableStatus = new TableLayoutPanel();
        lblStatus = new Label();
        lblResult = new Label();
        panelActions = new FlowLayoutPanel();
        btnRun = new Button();
        btnOptimize = new Button();
        btnHistoryDiagnostics = new Button();
        lblCombinationCount = new Label();
        gridTrades = new DataGridView();
        gridOptimization = new DataGridView();
        splitMain = new SplitContainer();
        splitResults = new SplitContainer();
        splitOptimizationChart = new SplitContainer();
        panelChart = new Panel();
        ((System.ComponentModel.ISupportInitialize)nudMarginPercent).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudEntryMove).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudReversalMove).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudLookbackMinutes).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudTakeProfit).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudTrailingStop).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudConcurrentTrades).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudCombinationCount).BeginInit();
        groupParameters.SuspendLayout();
        tableParameters.SuspendLayout();
        tableTopArea.SuspendLayout();
        panelParameterArea.SuspendLayout();
        tableStatus.SuspendLayout();
        panelActions.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridTrades).BeginInit();
        ((System.ComponentModel.ISupportInitialize)gridOptimization).BeginInit();
        ((System.ComponentModel.ISupportInitialize)splitMain).BeginInit();
        splitMain.Panel1.SuspendLayout();
        splitMain.Panel2.SuspendLayout();
        splitMain.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)splitResults).BeginInit();
        splitResults.Panel1.SuspendLayout();
        splitResults.Panel2.SuspendLayout();
        splitResults.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)splitOptimizationChart).BeginInit();
        splitOptimizationChart.Panel1.SuspendLayout();
        splitOptimizationChart.Panel2.SuspendLayout();
        splitOptimizationChart.SuspendLayout();
        SuspendLayout();
        // 
        // lblInstrument
        // 
        tableParameters.SetColumnSpan(lblInstrument, 4);
        lblInstrument.Dock = DockStyle.Fill;
        lblInstrument.Location = new Point(11, 8);
        lblInstrument.Name = "lblInstrument";
        lblInstrument.Size = new Size(683, 26);
        lblInstrument.TabIndex = 0;
        lblInstrument.Text = "Instrument";
        lblInstrument.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblFreeMargin
        // 
        tableParameters.SetColumnSpan(lblFreeMargin, 4);
        lblFreeMargin.Dock = DockStyle.Fill;
        lblFreeMargin.Location = new Point(11, 34);
        lblFreeMargin.Name = "lblFreeMargin";
        lblFreeMargin.Size = new Size(683, 50);
        lblFreeMargin.TabIndex = 1;
        lblFreeMargin.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblFromYear
        // 
        lblFromYear.Dock = DockStyle.Fill;
        lblFromYear.Location = new Point(354, 84);
        lblFromYear.Name = "lblFromYear";
        lblFromYear.Size = new Size(200, 32);
        lblFromYear.TabIndex = 2;
        lblFromYear.Text = "Simulace od dne";
        lblFromYear.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblToDate
        // 
        lblToDate.Dock = DockStyle.Fill;
        lblToDate.Location = new Point(11, 116);
        lblToDate.Name = "lblToDate";
        lblToDate.Size = new Size(200, 32);
        lblToDate.TabIndex = 12;
        lblToDate.Text = "Simulace do dne";
        lblToDate.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // dtpFromDate
        // 
        dtpFromDate.Dock = DockStyle.Fill;
        dtpFromDate.Format = DateTimePickerFormat.Short;
        dtpFromDate.Location = new Point(560, 87);
        dtpFromDate.Name = "dtpFromDate";
        dtpFromDate.Size = new Size(134, 23);
        dtpFromDate.TabIndex = 3;
        // 
        // dtpToDate
        // 
        dtpToDate.Dock = DockStyle.Fill;
        dtpToDate.Format = DateTimePickerFormat.Short;
        dtpToDate.Location = new Point(217, 119);
        dtpToDate.Name = "dtpToDate";
        dtpToDate.Size = new Size(131, 23);
        dtpToDate.TabIndex = 12;
        // 
        // nudMarginPercent
        // 
        nudMarginPercent.Dock = DockStyle.Fill;
        nudMarginPercent.Location = new Point(560, 119);
        nudMarginPercent.Name = "nudMarginPercent";
        nudMarginPercent.Size = new Size(134, 23);
        nudMarginPercent.TabIndex = 4;
        // 
        // nudEntryMove
        // 
        nudEntryMove.Dock = DockStyle.Fill;
        nudEntryMove.Location = new Point(217, 151);
        nudEntryMove.Name = "nudEntryMove";
        nudEntryMove.Size = new Size(131, 23);
        nudEntryMove.TabIndex = 5;
        // 
        // nudReversalMove
        // 
        nudReversalMove.Dock = DockStyle.Fill;
        nudReversalMove.Location = new Point(560, 151);
        nudReversalMove.Name = "nudReversalMove";
        nudReversalMove.Size = new Size(134, 23);
        nudReversalMove.TabIndex = 6;
        // 
        // nudLookbackMinutes
        // 
        nudLookbackMinutes.Dock = DockStyle.Fill;
        nudLookbackMinutes.Location = new Point(217, 183);
        nudLookbackMinutes.Name = "nudLookbackMinutes";
        nudLookbackMinutes.Size = new Size(131, 23);
        nudLookbackMinutes.TabIndex = 7;
        // 
        // chkIncludePreviousTradePeriod
        // 
        chkIncludePreviousTradePeriod.AutoSize = true;
        tableParameters.SetColumnSpan(chkIncludePreviousTradePeriod, 3);
        chkIncludePreviousTradePeriod.Location = new Point(217, 247);
        chkIncludePreviousTradePeriod.Name = "chkIncludePreviousTradePeriod";
        chkIncludePreviousTradePeriod.Size = new Size(48, 19);
        chkIncludePreviousTradePeriod.TabIndex = 11;
        chkIncludePreviousTradePeriod.Text = "Ano";
        chkIncludePreviousTradePeriod.UseVisualStyleBackColor = true;
        // 
        // nudTakeProfit
        // 
        nudTakeProfit.Dock = DockStyle.Fill;
        nudTakeProfit.Location = new Point(560, 183);
        nudTakeProfit.Name = "nudTakeProfit";
        nudTakeProfit.Size = new Size(134, 23);
        nudTakeProfit.TabIndex = 8;
        // 
        // nudTrailingStop
        // 
        nudTrailingStop.Dock = DockStyle.Fill;
        nudTrailingStop.Location = new Point(217, 215);
        nudTrailingStop.Name = "nudTrailingStop";
        nudTrailingStop.Size = new Size(131, 23);
        nudTrailingStop.TabIndex = 9;
        // 
        // nudConcurrentTrades
        // 
        nudConcurrentTrades.Dock = DockStyle.Fill;
        nudConcurrentTrades.Location = new Point(560, 215);
        nudConcurrentTrades.Maximum = new decimal(new int[] { 10, 0, 0, 0 });
        nudConcurrentTrades.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
        nudConcurrentTrades.Name = "nudConcurrentTrades";
        nudConcurrentTrades.Size = new Size(134, 23);
        nudConcurrentTrades.TabIndex = 10;
        nudConcurrentTrades.Value = new decimal(new int[] { 1, 0, 0, 0 });
        // 
        // nudCombinationCount
        // 
        nudCombinationCount.Increment = new decimal(new int[] { 10, 0, 0, 0 });
        nudCombinationCount.Location = new Point(720, 7);
        nudCombinationCount.Margin = new Padding(3, 7, 3, 0);
        nudCombinationCount.Maximum = new decimal(new int[] { 2187, 0, 0, 0 });
        nudCombinationCount.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
        nudCombinationCount.Name = "nudCombinationCount";
        nudCombinationCount.Size = new Size(100, 23);
        nudCombinationCount.TabIndex = 10;
        nudCombinationCount.Value = new decimal(new int[] { 2187, 0, 0, 0 });
        // 
        // groupParameters
        // 
        groupParameters.Controls.Add(tableParameters);
        groupParameters.Dock = DockStyle.Top;
        groupParameters.Location = new Point(0, 0);
        groupParameters.Name = "groupParameters";
        groupParameters.Size = new Size(711, 306);
        groupParameters.TabIndex = 11;
        groupParameters.TabStop = false;
        groupParameters.Text = "Parametry simulace";
        // 
        // tableParameters
        // 
        tableParameters.ColumnCount = 4;
        tableParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
        tableParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        tableParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
        tableParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        tableParameters.Controls.Add(lblInstrument, 0, 0);
        tableParameters.Controls.Add(lblFreeMargin, 0, 1);
        tableParameters.Controls.Add(lblStrategyType, 0, 2);
        tableParameters.Controls.Add(cboStrategyType, 1, 2);
        tableParameters.Controls.Add(lblFromYear, 2, 2);
        tableParameters.Controls.Add(dtpFromDate, 3, 2);
        tableParameters.Controls.Add(lblToDate, 0, 3);
        tableParameters.Controls.Add(dtpToDate, 1, 3);
        tableParameters.Controls.Add(lblMarginPercent, 2, 3);
        tableParameters.Controls.Add(nudMarginPercent, 3, 3);
        tableParameters.Controls.Add(lblEntryMove, 0, 4);
        tableParameters.Controls.Add(nudEntryMove, 1, 4);
        tableParameters.Controls.Add(lblReversalMove, 2, 4);
        tableParameters.Controls.Add(nudReversalMove, 3, 4);
        tableParameters.Controls.Add(lblLookbackMinutes, 0, 5);
        tableParameters.Controls.Add(nudLookbackMinutes, 1, 5);
        tableParameters.Controls.Add(lblTakeProfit, 2, 5);
        tableParameters.Controls.Add(nudTakeProfit, 3, 5);
        tableParameters.Controls.Add(lblTrailingStop, 0, 6);
        tableParameters.Controls.Add(nudTrailingStop, 1, 6);
        tableParameters.Controls.Add(lblConcurrentTrades, 2, 6);
        tableParameters.Controls.Add(nudConcurrentTrades, 3, 6);
        tableParameters.Controls.Add(lblIncludePreviousTradePeriod, 0, 7);
        tableParameters.Controls.Add(chkIncludePreviousTradePeriod, 1, 7);
        tableParameters.Dock = DockStyle.Fill;
        tableParameters.Location = new Point(3, 19);
        tableParameters.Name = "tableParameters";
        tableParameters.Padding = new Padding(8);
        tableParameters.RowCount = 8;
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        tableParameters.Size = new Size(705, 284);
        tableParameters.TabIndex = 0;
        // 
        // lblStrategyType
        // 
        lblStrategyType.Dock = DockStyle.Fill;
        lblStrategyType.Location = new Point(11, 84);
        lblStrategyType.Name = "lblStrategyType";
        lblStrategyType.Size = new Size(200, 32);
        lblStrategyType.TabIndex = 2;
        lblStrategyType.Text = "Typ strategie";
        lblStrategyType.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // cboStrategyType
        // 
        cboStrategyType.Dock = DockStyle.Fill;
        cboStrategyType.DropDownStyle = ComboBoxStyle.DropDownList;
        cboStrategyType.Items.AddRange(new object[] { "Pokračování v trendu", "Vstup po obratu" });
        cboStrategyType.Location = new Point(217, 87);
        cboStrategyType.Name = "cboStrategyType";
        cboStrategyType.Size = new Size(131, 23);
        cboStrategyType.TabIndex = 3;
        cboStrategyType.SelectedIndexChanged += cboStrategyType_SelectedIndexChanged;
        // 
        // lblMarginPercent
        // 
        lblMarginPercent.Dock = DockStyle.Fill;
        lblMarginPercent.Location = new Point(354, 116);
        lblMarginPercent.Name = "lblMarginPercent";
        lblMarginPercent.Size = new Size(200, 32);
        lblMarginPercent.TabIndex = 4;
        lblMarginPercent.Text = "Marže na obchod (% kapitálu simulace)";
        lblMarginPercent.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblEntryMove
        // 
        lblEntryMove.Dock = DockStyle.Fill;
        lblEntryMove.Location = new Point(11, 148);
        lblEntryMove.Name = "lblEntryMove";
        lblEntryMove.Size = new Size(200, 32);
        lblEntryMove.TabIndex = 5;
        lblEntryMove.Text = "První pohyb pro vstup (odhad EUR)";
        lblEntryMove.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblReversalMove
        // 
        lblReversalMove.Dock = DockStyle.Fill;
        lblReversalMove.Location = new Point(354, 148);
        lblReversalMove.Name = "lblReversalMove";
        lblReversalMove.Size = new Size(200, 32);
        lblReversalMove.TabIndex = 6;
        lblReversalMove.Text = "Druhý pohyb pro vstup (EUR)";
        lblReversalMove.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblLookbackMinutes
        // 
        lblLookbackMinutes.Dock = DockStyle.Fill;
        lblLookbackMinutes.Location = new Point(11, 180);
        lblLookbackMinutes.Name = "lblLookbackMinutes";
        lblLookbackMinutes.Size = new Size(200, 32);
        lblLookbackMinutes.TabIndex = 7;
        lblLookbackMinutes.Text = "Max. stáří reference (min)";
        lblLookbackMinutes.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblTakeProfit
        // 
        lblTakeProfit.Dock = DockStyle.Fill;
        lblTakeProfit.Location = new Point(354, 180);
        lblTakeProfit.Name = "lblTakeProfit";
        lblTakeProfit.Size = new Size(200, 32);
        lblTakeProfit.TabIndex = 8;
        lblTakeProfit.Text = "Take Profit EUR (0 = vypnuto)";
        lblTakeProfit.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblTrailingStop
        // 
        lblTrailingStop.Dock = DockStyle.Fill;
        lblTrailingStop.Location = new Point(11, 212);
        lblTrailingStop.Name = "lblTrailingStop";
        lblTrailingStop.Size = new Size(200, 32);
        lblTrailingStop.TabIndex = 9;
        lblTrailingStop.Text = "Trailing SL EUR (kladná vzdálenost; 0 = vypnuto)";
        lblTrailingStop.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblConcurrentTrades
        // 
        lblConcurrentTrades.Dock = DockStyle.Fill;
        lblConcurrentTrades.Location = new Point(354, 212);
        lblConcurrentTrades.Name = "lblConcurrentTrades";
        lblConcurrentTrades.Size = new Size(200, 32);
        lblConcurrentTrades.TabIndex = 10;
        lblConcurrentTrades.Text = "Počet souběžných obchodů";
        lblConcurrentTrades.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblIncludePreviousTradePeriod
        // 
        lblIncludePreviousTradePeriod.Dock = DockStyle.Fill;
        lblIncludePreviousTradePeriod.Location = new Point(11, 244);
        lblIncludePreviousTradePeriod.Name = "lblIncludePreviousTradePeriod";
        lblIncludePreviousTradePeriod.Size = new Size(200, 32);
        lblIncludePreviousTradePeriod.TabIndex = 11;
        lblIncludePreviousTradePeriod.Text = "Předchozí obchod v referenci";
        lblIncludePreviousTradePeriod.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // tableTopArea
        // 
        tableTopArea.ColumnCount = 2;
        tableTopArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        tableTopArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        tableTopArea.Controls.Add(panelParameterArea, 0, 0);
        tableTopArea.Controls.Add(tableStatus, 1, 0);
        tableTopArea.Controls.Add(panelActions, 0, 1);
        tableTopArea.Dock = DockStyle.Fill;
        tableTopArea.Location = new Point(0, 0);
        tableTopArea.Name = "tableTopArea";
        tableTopArea.RowCount = 2;
        tableTopArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        tableTopArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        tableTopArea.Size = new Size(1468, 321);
        tableTopArea.TabIndex = 20;
        // 
        // panelParameterArea
        // 
        panelParameterArea.AutoScroll = true;
        panelParameterArea.Controls.Add(groupParameters);
        panelParameterArea.Dock = DockStyle.Fill;
        panelParameterArea.Location = new Point(3, 3);
        panelParameterArea.Name = "panelParameterArea";
        panelParameterArea.Size = new Size(728, 267);
        panelParameterArea.TabIndex = 15;
        // 
        // tableStatus
        // 
        tableStatus.ColumnCount = 1;
        tableStatus.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        tableStatus.Controls.Add(lblStatus, 0, 0);
        tableStatus.Controls.Add(lblResult, 0, 1);
        tableStatus.Dock = DockStyle.Fill;
        tableStatus.Location = new Point(737, 3);
        tableStatus.Name = "tableStatus";
        tableStatus.RowCount = 2;
        tableStatus.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
        tableStatus.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        tableStatus.Size = new Size(728, 267);
        tableStatus.TabIndex = 16;
        // 
        // lblStatus
        // 
        lblStatus.Dock = DockStyle.Fill;
        lblStatus.Location = new Point(8, 8);
        lblStatus.Margin = new Padding(8);
        lblStatus.Name = "lblStatus";
        lblStatus.Size = new Size(712, 48);
        lblStatus.TabIndex = 11;
        lblStatus.Text = "Připraveno. M1 simulace používá ceny Close a není to ticková přesnost.";
        // 
        // lblResult
        // 
        lblResult.Dock = DockStyle.Fill;
        lblResult.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblResult.Location = new Point(8, 72);
        lblResult.Margin = new Padding(8);
        lblResult.Name = "lblResult";
        lblResult.Size = new Size(712, 187);
        lblResult.TabIndex = 12;
        // 
        // panelActions
        // 
        tableTopArea.SetColumnSpan(panelActions, 2);
        panelActions.Controls.Add(btnRun);
        panelActions.Controls.Add(btnOptimize);
        panelActions.Controls.Add(btnHistoryDiagnostics);
        panelActions.Controls.Add(lblCombinationCount);
        panelActions.Controls.Add(nudCombinationCount);
        panelActions.Dock = DockStyle.Fill;
        panelActions.Location = new Point(3, 276);
        panelActions.Name = "panelActions";
        panelActions.Size = new Size(1462, 42);
        panelActions.TabIndex = 12;
        panelActions.WrapContents = false;
        // 
        // btnRun
        // 
        btnRun.Location = new Point(3, 3);
        btnRun.Margin = new Padding(3, 3, 3, 0);
        btnRun.Name = "btnRun";
        btnRun.Size = new Size(150, 32);
        btnRun.TabIndex = 9;
        btnRun.Text = "Spustit simulaci";
        btnRun.Click += btnRun_Click;
        // 
        // btnOptimize
        // 
        btnOptimize.Location = new Point(159, 3);
        btnOptimize.Margin = new Padding(3, 3, 3, 0);
        btnOptimize.Name = "btnOptimize";
        btnOptimize.Size = new Size(190, 32);
        btnOptimize.TabIndex = 10;
        btnOptimize.Text = "Optimalizovat parametry";
        btnOptimize.Click += btnOptimize_Click;
        // 
        // btnHistoryDiagnostics
        // 
        btnHistoryDiagnostics.Location = new Point(355, 3);
        btnHistoryDiagnostics.Margin = new Padding(3, 3, 3, 0);
        btnHistoryDiagnostics.Name = "btnHistoryDiagnostics";
        btnHistoryDiagnostics.Size = new Size(190, 32);
        btnHistoryDiagnostics.TabIndex = 11;
        btnHistoryDiagnostics.Text = "Diagnostika / oprava M1";
        btnHistoryDiagnostics.Click += btnHistoryDiagnostics_Click;
        // 
        // lblCombinationCount
        // 
        lblCombinationCount.AutoSize = true;
        lblCombinationCount.Location = new Point(551, 10);
        lblCombinationCount.Margin = new Padding(3, 10, 3, 0);
        lblCombinationCount.Name = "lblCombinationCount";
        lblCombinationCount.Size = new Size(163, 15);
        lblCombinationCount.TabIndex = 11;
        lblCombinationCount.Text = "Limit kombinací optimalizace";
        // 
        // gridTrades
        // 
        gridTrades.AllowUserToAddRows = false;
        gridTrades.Dock = DockStyle.Fill;
        gridTrades.Location = new Point(0, 0);
        gridTrades.Name = "gridTrades";
        gridTrades.ReadOnly = true;
        gridTrades.Size = new Size(695, 507);
        gridTrades.TabIndex = 13;
        // 
        // gridOptimization
        // 
        gridOptimization.AllowUserToAddRows = false;
        gridOptimization.Dock = DockStyle.Fill;
        gridOptimization.Location = new Point(0, 0);
        gridOptimization.Name = "gridOptimization";
        gridOptimization.ReadOnly = true;
        gridOptimization.Size = new Size(767, 251);
        gridOptimization.TabIndex = 14;
        // 
        // splitMain
        // 
        splitMain.Dock = DockStyle.Fill;
        splitMain.FixedPanel = FixedPanel.Panel1;
        splitMain.Location = new Point(0, 0);
        splitMain.Name = "splitMain";
        splitMain.Orientation = Orientation.Horizontal;
        // 
        // splitMain.Panel1
        // 
        splitMain.Panel1.Controls.Add(tableTopArea);
        splitMain.Panel1MinSize = 240;
        // 
        // splitMain.Panel2
        // 
        splitMain.Panel2.Controls.Add(splitResults);
        splitMain.Size = new Size(1468, 834);
        splitMain.SplitterDistance = 321;
        splitMain.SplitterWidth = 6;
        splitMain.TabIndex = 19;
        // 
        // splitResults
        // 
        splitResults.Dock = DockStyle.Fill;
        splitResults.Location = new Point(0, 0);
        splitResults.Name = "splitResults";
        // 
        // splitResults.Panel1
        // 
        splitResults.Panel1.Controls.Add(gridTrades);
        // 
        // splitResults.Panel2
        // 
        splitResults.Panel2.Controls.Add(splitOptimizationChart);
        splitResults.Size = new Size(1468, 507);
        splitResults.SplitterDistance = 695;
        splitResults.SplitterWidth = 6;
        splitResults.TabIndex = 18;
        // 
        // splitOptimizationChart
        // 
        splitOptimizationChart.Dock = DockStyle.Fill;
        splitOptimizationChart.Location = new Point(0, 0);
        splitOptimizationChart.Name = "splitOptimizationChart";
        splitOptimizationChart.Orientation = Orientation.Horizontal;
        // 
        // splitOptimizationChart.Panel1
        // 
        splitOptimizationChart.Panel1.Controls.Add(gridOptimization);
        // 
        // splitOptimizationChart.Panel2
        // 
        splitOptimizationChart.Panel2.Controls.Add(panelChart);
        splitOptimizationChart.Size = new Size(767, 507);
        splitOptimizationChart.SplitterDistance = 251;
        splitOptimizationChart.SplitterWidth = 6;
        splitOptimizationChart.TabIndex = 17;
        // 
        // panelChart
        // 
        panelChart.Dock = DockStyle.Fill;
        panelChart.Location = new Point(0, 0);
        panelChart.Name = "panelChart";
        panelChart.Size = new Size(767, 250);
        panelChart.TabIndex = 16;
        // 
        // BacktestForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1468, 834);
        Controls.Add(splitMain);
        MinimumSize = new Size(900, 600);
        Name = "BacktestForm";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Simulace strategie";
        ((System.ComponentModel.ISupportInitialize)nudMarginPercent).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudEntryMove).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudReversalMove).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudLookbackMinutes).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudTakeProfit).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudTrailingStop).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudConcurrentTrades).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudCombinationCount).EndInit();
        groupParameters.ResumeLayout(false);
        tableParameters.ResumeLayout(false);
        tableParameters.PerformLayout();
        tableTopArea.ResumeLayout(false);
        panelParameterArea.ResumeLayout(false);
        tableStatus.ResumeLayout(false);
        panelActions.ResumeLayout(false);
        panelActions.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)gridTrades).EndInit();
        ((System.ComponentModel.ISupportInitialize)gridOptimization).EndInit();
        splitMain.Panel1.ResumeLayout(false);
        splitMain.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)splitMain).EndInit();
        splitMain.ResumeLayout(false);
        splitResults.Panel1.ResumeLayout(false);
        splitResults.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)splitResults).EndInit();
        splitResults.ResumeLayout(false);
        splitOptimizationChart.Panel1.ResumeLayout(false);
        splitOptimizationChart.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)splitOptimizationChart).EndInit();
        splitOptimizationChart.ResumeLayout(false);
        ResumeLayout(false);
    }
}
