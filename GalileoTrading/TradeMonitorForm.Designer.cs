#nullable enable

namespace GalileoTrading;

partial class TradeMonitorForm
{
    private System.ComponentModel.IContainer? components = null;
    private TableLayoutPanel layoutMain = null!;
    private Label lblInstrumentInfo = null!;
    private Label lblQuoteTitle = null!;
    private Label lblQuote = null!;
    private Label lblStrategyProgress = null!;
    private Label lblVolumeTitle = null!;
    private Label lblVolumeRange = null!;
    private GroupBox grpParameters = null!;
    private TableLayoutPanel layoutParameters = null!;
    private Label lblStrategy = null!;
    private ComboBox cboStrategy = null!;
    private Label lblLookback = null!;
    private NumericUpDown nudLookback = null!;
    private Label lblEntryMove = null!;
    private NumericUpDown nudEntryMove = null!;
    private Label lblReversalMove = null!;
    private NumericUpDown nudReversalMove = null!;
    private Label lblMargin = null!;
    private NumericUpDown nudMargin = null!;
    private Label lblStopLoss = null!;
    private NumericUpDown nudStopLoss = null!;
    private Label lblTakeProfit = null!;
    private NumericUpDown nudTakeProfit = null!;
    private Label lblVolume = null!;
    private NumericUpDown nudLots = null!;
    private Label lblConcurrentTrades = null!;
    private NumericUpDown nudConcurrentTrades = null!;
    private Label lblMarginSizing = null!;
    private CheckBox chkIncludePreviousTradePeriod = null!;
    private CandleChartPanel chartLive = null!;
    private Label lblStatus = null!;
    private FlowLayoutPanel panelButtons = null!;
    private Button btnMonitor = null!;
    private Button btnClose = null!;
    private System.Windows.Forms.Timer monitorTimer = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components is not null))
            components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        layoutMain = new TableLayoutPanel();
        lblInstrumentInfo = new Label();
        lblQuoteTitle = new Label();
        lblQuote = new Label();
        lblStrategyProgress = new Label();
        lblVolumeTitle = new Label();
        lblVolumeRange = new Label();
        grpParameters = new GroupBox();
        layoutParameters = new TableLayoutPanel();
        lblStrategy = new Label();
        cboStrategy = new ComboBox();
        lblLookback = new Label();
        nudLookback = new NumericUpDown();
        lblEntryMove = new Label();
        nudEntryMove = new NumericUpDown();
        lblReversalMove = new Label();
        nudReversalMove = new NumericUpDown();
        lblMargin = new Label();
        nudMargin = new NumericUpDown();
        lblStopLoss = new Label();
        nudStopLoss = new NumericUpDown();
        lblTakeProfit = new Label();
        nudTakeProfit = new NumericUpDown();
        lblVolume = new Label();
        nudLots = new NumericUpDown();
        lblConcurrentTrades = new Label();
        nudConcurrentTrades = new NumericUpDown();
        lblMarginSizing = new Label();
        chkIncludePreviousTradePeriod = new CheckBox();
        chartLive = new CandleChartPanel();
        lblStatus = new Label();
        panelButtons = new FlowLayoutPanel();
        btnMonitor = new Button();
        btnClose = new Button();
        monitorTimer = new System.Windows.Forms.Timer(components);
        layoutMain.SuspendLayout();
        grpParameters.SuspendLayout();
        layoutParameters.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)nudLookback).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudEntryMove).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudReversalMove).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudMargin).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudStopLoss).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudTakeProfit).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudLots).BeginInit();
        ((System.ComponentModel.ISupportInitialize)nudConcurrentTrades).BeginInit();
        panelButtons.SuspendLayout();
        SuspendLayout();
        // 
        // layoutMain
        // 
        layoutMain.ColumnCount = 2;
        layoutMain.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
        layoutMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutMain.Controls.Add(lblInstrumentInfo, 0, 0);
        layoutMain.Controls.Add(lblQuote, 1, 1);
        layoutMain.Controls.Add(lblStrategyProgress, 0, 2);
        layoutMain.Controls.Add(lblVolumeRange, 1, 3);
        layoutMain.Controls.Add(grpParameters, 0, 4);
        layoutMain.Controls.Add(chartLive, 0, 5);
        layoutMain.Controls.Add(lblStatus, 0, 6);
        layoutMain.Controls.Add(panelButtons, 0, 7);
        layoutMain.Controls.Add(lblQuoteTitle, 0, 1);
        layoutMain.Controls.Add(lblVolumeTitle, 0, 3);
        layoutMain.Dock = DockStyle.Fill;
        layoutMain.Padding = new Padding(12);
        layoutMain.RowCount = 8;
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 202F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        layoutMain.SetColumnSpan(lblInstrumentInfo, 2);
        layoutMain.SetColumnSpan(lblStrategyProgress, 2);
        layoutMain.SetColumnSpan(grpParameters, 2);
        layoutMain.SetColumnSpan(chartLive, 2);
        layoutMain.SetColumnSpan(lblStatus, 2);
        layoutMain.SetColumnSpan(panelButtons, 2);
        // 
        // instrument/quote details
        // 
        lblInstrumentInfo.Dock = DockStyle.Fill;
        lblInstrumentInfo.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblInstrumentInfo.TextAlign = ContentAlignment.MiddleLeft;
        lblQuoteTitle.Dock = DockStyle.Fill;
        lblQuoteTitle.Text = "Aktuální bid / ask:";
        lblQuoteTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblQuote.Dock = DockStyle.Fill;
        lblQuote.Text = "Čekám na spot stream…";
        lblQuote.TextAlign = ContentAlignment.MiddleLeft;
        lblStrategyProgress.Dock = DockStyle.Fill;
        lblStrategyProgress.Text = "Čekám na M1 data; BUY/SELL průběh se počítá z posledního lookback okna.";
        lblStrategyProgress.TextAlign = ContentAlignment.MiddleLeft;
        lblVolumeTitle.Dock = DockStyle.Fill;
        lblVolumeTitle.Text = "Objemové limity:";
        lblVolumeTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblVolumeRange.Dock = DockStyle.Fill;
        lblVolumeRange.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // grpParameters
        // 
        grpParameters.Controls.Add(layoutParameters);
        grpParameters.Dock = DockStyle.Fill;
        grpParameters.Padding = new Padding(8);
        grpParameters.Text = "Strategie a návrh obchodu";
        // 
        // layoutParameters
        // 
        layoutParameters.ColumnCount = 4;
        layoutParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19F));
        layoutParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31F));
        layoutParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19F));
        layoutParameters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31F));
        layoutParameters.Controls.Add(lblStrategy, 0, 0);
        layoutParameters.Controls.Add(cboStrategy, 1, 0);
        layoutParameters.Controls.Add(lblLookback, 2, 0);
        layoutParameters.Controls.Add(nudLookback, 3, 0);
        layoutParameters.Controls.Add(lblEntryMove, 0, 1);
        layoutParameters.Controls.Add(nudEntryMove, 1, 1);
        layoutParameters.Controls.Add(lblReversalMove, 2, 1);
        layoutParameters.Controls.Add(nudReversalMove, 3, 1);
        layoutParameters.Controls.Add(lblMargin, 0, 2);
        layoutParameters.Controls.Add(nudMargin, 1, 2);
        layoutParameters.Controls.Add(lblStopLoss, 2, 2);
        layoutParameters.Controls.Add(nudStopLoss, 3, 2);
        layoutParameters.Controls.Add(lblTakeProfit, 0, 3);
        layoutParameters.Controls.Add(nudTakeProfit, 1, 3);
        layoutParameters.Controls.Add(lblVolume, 2, 3);
        layoutParameters.Controls.Add(nudLots, 3, 3);
        layoutParameters.Controls.Add(chkIncludePreviousTradePeriod, 0, 4);
        layoutParameters.Controls.Add(lblConcurrentTrades, 0, 5);
        layoutParameters.Controls.Add(nudConcurrentTrades, 1, 5);
        layoutParameters.Controls.Add(lblMarginSizing, 2, 5);
        layoutParameters.Dock = DockStyle.Fill;
        layoutParameters.RowCount = 6;
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.66F));
        layoutParameters.RowStyles.Add(new RowStyle(SizeType.Percent, 16.70F));
        layoutParameters.SetColumnSpan(chkIncludePreviousTradePeriod, 4);
        layoutParameters.SetColumnSpan(lblMarginSizing, 2);
        // 
        // strategy inputs
        // 
        lblStrategy.Dock = DockStyle.Fill;
        lblStrategy.Text = "Strategie:";
        lblStrategy.TextAlign = ContentAlignment.MiddleLeft;
        cboStrategy.Dock = DockStyle.Fill;
        cboStrategy.DropDownStyle = ComboBoxStyle.DropDownList;
        cboStrategy.Items.AddRange(new object[] { "Pokračování v trendu", "Vstup po obratu" });
        lblLookback.Dock = DockStyle.Fill;
        lblLookback.Text = "Lookback (min):";
        lblLookback.TextAlign = ContentAlignment.MiddleLeft;
        nudLookback.Dock = DockStyle.Fill;
        lblEntryMove.Dock = DockStyle.Fill;
        lblEntryMove.Text = "První pohyb (EUR):";
        lblEntryMove.TextAlign = ContentAlignment.MiddleLeft;
        nudEntryMove.Dock = DockStyle.Fill;
        lblReversalMove.Dock = DockStyle.Fill;
        lblReversalMove.Text = "Návrat (EUR):";
        lblReversalMove.TextAlign = ContentAlignment.MiddleLeft;
        nudReversalMove.Dock = DockStyle.Fill;
        lblMargin.Dock = DockStyle.Fill;
        lblMargin.Text = "Marže (EUR):";
        lblMargin.TextAlign = ContentAlignment.MiddleLeft;
        nudMargin.Dock = DockStyle.Fill;
        lblStopLoss.Dock = DockStyle.Fill;
        lblStopLoss.Text = "Stop Loss (EUR):";
        lblStopLoss.TextAlign = ContentAlignment.MiddleLeft;
        nudStopLoss.Dock = DockStyle.Fill;
        lblTakeProfit.Dock = DockStyle.Fill;
        lblTakeProfit.Text = "Take Profit (EUR):";
        lblTakeProfit.TextAlign = ContentAlignment.MiddleLeft;
        nudTakeProfit.Dock = DockStyle.Fill;
        lblVolume.Dock = DockStyle.Fill;
        lblVolume.Text = "Objem (loty):";
        lblVolume.TextAlign = ContentAlignment.MiddleLeft;
        nudLots.Dock = DockStyle.Fill;
        nudLots.ThousandsSeparator = true;
        chkIncludePreviousTradePeriod.AutoSize = true;
        chkIncludePreviousTradePeriod.Text = "Zahrnout předchozí obchodní období do reference";
        chkIncludePreviousTradePeriod.TextAlign = ContentAlignment.MiddleLeft;
        lblConcurrentTrades.Dock = DockStyle.Fill;
        lblConcurrentTrades.Text = "Souběžné obchody:";
        lblConcurrentTrades.TextAlign = ContentAlignment.MiddleLeft;
        nudConcurrentTrades.Dock = DockStyle.Fill;
        nudConcurrentTrades.ThousandsSeparator = true;
        lblMarginSizing.Dock = DockStyle.Fill;
        lblMarginSizing.Text = "Marže pro objem se načítá z cTraderu.";
        lblMarginSizing.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // chartLive
        // 
        chartLive.Dock = DockStyle.Fill;
        chartLive.MinimumSize = new Size(200, 180);
        // 
        // lblStatus
        // 
        lblStatus.Dock = DockStyle.Fill;
        lblStatus.Text = "Sledování není spuštěno.";
        lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // panelButtons
        // 
        panelButtons.Controls.Add(btnClose);
        panelButtons.Controls.Add(btnMonitor);
        panelButtons.Dock = DockStyle.Fill;
        panelButtons.FlowDirection = FlowDirection.RightToLeft;
        panelButtons.Padding = new Padding(0, 6, 0, 0);
        btnClose.AutoSize = true;
        btnClose.DialogResult = DialogResult.Cancel;
        btnClose.Text = "Zavřít";
        btnMonitor.AutoSize = true;
        btnMonitor.Text = "Spustit sledování";
        btnMonitor.Click += btnMonitor_Click;
        cboStrategy.SelectedIndexChanged += cboStrategy_SelectedIndexChanged;
        // 
        // monitorTimer
        // 
        monitorTimer.Interval = 1000;
        monitorTimer.Tick += monitorTimer_Tick;
        // 
        // TradeMonitorForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnClose;
        ClientSize = new Size(1100, 760);
        Controls.Add(layoutMain);
        MinimumSize = new Size(900, 650);
        Name = "TradeMonitorForm";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Sledování obchodních signálů";
        FormClosed += TradeMonitorForm_FormClosed;
        Shown += TradeMonitorForm_Shown;
        layoutMain.ResumeLayout(false);
        grpParameters.ResumeLayout(false);
        layoutParameters.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)nudLookback).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudEntryMove).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudReversalMove).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudMargin).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudStopLoss).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudTakeProfit).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudLots).EndInit();
        ((System.ComponentModel.ISupportInitialize)nudConcurrentTrades).EndInit();
        panelButtons.ResumeLayout(false);
        panelButtons.PerformLayout();
        ResumeLayout(false);
    }

    }
