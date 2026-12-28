#nullable enable

namespace GalileoTrading;

partial class DemoTradeForm
{
    private System.ComponentModel.IContainer? components = null;
    private TableLayoutPanel layoutMain = null!;
    private Label lblWarning = null!;
    private Label lblInstrumentTitle = null!;
    private Label lblInstrument = null!;
    private Label lblQuoteTitle = null!;
    private Label lblQuote = null!;
    private Label lblVolumeRangeTitle = null!;
    private Label lblStopLossTitle = null!;
    private Label lblTakeProfitTitle = null!;
    private TableLayoutPanel layoutVolume = null!;
    private Label lblMinTitle = null!;
    private Label lblMinLots = null!;
    private Label lblMaxTitle = null!;
    private Label lblMaxLots = null!;
    private Label lblStepTitle = null!;
    private Label lblStepLots = null!;
    private Label lblVolumeTitle = null!;
    private NumericUpDown nudLots = null!;
    private TextBox txtStopLoss = null!;
    private TextBox txtTakeProfit = null!;
    private FlowLayoutPanel panelButtons = null!;
    private Button btnCancel = null!;
    private Button btnSell = null!;
    private Button btnBuy = null!;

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
        lblWarning = new Label();
        lblInstrumentTitle = new Label();
        lblInstrument = new Label();
        lblQuoteTitle = new Label();
        lblQuote = new Label();
        lblVolumeRangeTitle = new Label();
        lblStopLossTitle = new Label();
        lblTakeProfitTitle = new Label();
        layoutVolume = new TableLayoutPanel();
        lblMinTitle = new Label();
        lblMinLots = new Label();
        lblMaxTitle = new Label();
        lblMaxLots = new Label();
        lblStepTitle = new Label();
        lblStepLots = new Label();
        lblVolumeTitle = new Label();
        nudLots = new NumericUpDown();
        txtStopLoss = new TextBox();
        txtTakeProfit = new TextBox();
        panelButtons = new FlowLayoutPanel();
        btnCancel = new Button();
        btnSell = new Button();
        btnBuy = new Button();
        layoutMain.SuspendLayout();
        layoutVolume.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)nudLots).BeginInit();
        panelButtons.SuspendLayout();
        SuspendLayout();
        // 
        // layoutMain
        // 
        layoutMain.ColumnCount = 2;
        layoutMain.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
        layoutMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutMain.Controls.Add(lblWarning, 0, 0);
        layoutMain.Controls.Add(lblInstrument, 1, 1);
        layoutMain.Controls.Add(lblQuote, 1, 2);
        layoutMain.Controls.Add(layoutVolume, 1, 3);
        layoutMain.Controls.Add(txtStopLoss, 1, 4);
        layoutMain.Controls.Add(txtTakeProfit, 1, 5);
        layoutMain.Controls.Add(panelButtons, 0, 6);
        layoutMain.Controls.Add(lblInstrumentTitle, 0, 1);
        layoutMain.Controls.Add(lblQuoteTitle, 0, 2);
        layoutMain.Controls.Add(lblVolumeRangeTitle, 0, 3);
        layoutMain.Controls.Add(lblStopLossTitle, 0, 4);
        layoutMain.Controls.Add(lblTakeProfitTitle, 0, 5);
        layoutMain.Dock = DockStyle.Fill;
        layoutMain.Padding = new Padding(16);
        layoutMain.RowCount = 7;
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layoutMain.SetColumnSpan(lblWarning, 2);
        layoutMain.SetColumnSpan(panelButtons, 2);
        // 
        // lblWarning
        // 
        lblWarning.Dock = DockStyle.Fill;
        lblWarning.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblWarning.ForeColor = Color.DarkRed;
        lblWarning.Text = "DEMO účet – příkaz se odešle až po výslovném potvrzení.";
        lblWarning.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // label captions
        // 
        lblInstrumentTitle.Dock = DockStyle.Fill;
        lblInstrumentTitle.Text = "Instrument:";
        lblInstrumentTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblQuoteTitle.Dock = DockStyle.Fill;
        lblQuoteTitle.Text = "Aktuální bid / ask:";
        lblQuoteTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblVolumeRangeTitle.Dock = DockStyle.Fill;
        lblVolumeRangeTitle.Text = "Šarže (min / max / krok):";
        lblVolumeRangeTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblStopLossTitle.Dock = DockStyle.Fill;
        lblStopLossTitle.Text = "Stop Loss (cena):";
        lblStopLossTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblTakeProfitTitle.Dock = DockStyle.Fill;
        lblTakeProfitTitle.Text = "Take Profit (cena):";
        lblTakeProfitTitle.TextAlign = ContentAlignment.MiddleLeft;
        // lblInstrument
        // 
        lblInstrument.AutoEllipsis = true;
        lblInstrument.Dock = DockStyle.Fill;
        lblInstrument.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblQuote
        // 
        lblQuote.Dock = DockStyle.Fill;
        lblQuote.Text = "Čekám na aktuální cenu z cTraderu…";
        lblQuote.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // layoutVolume
        // 
        layoutVolume.ColumnCount = 6;
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 9F));
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 9F));
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 10F));
        layoutVolume.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
        layoutVolume.Controls.Add(lblMinTitle, 0, 0);
        layoutVolume.Controls.Add(lblMinLots, 1, 0);
        layoutVolume.Controls.Add(lblMaxTitle, 2, 0);
        layoutVolume.Controls.Add(lblMaxLots, 3, 0);
        layoutVolume.Controls.Add(lblStepTitle, 4, 0);
        layoutVolume.Controls.Add(lblStepLots, 5, 0);
        layoutVolume.Controls.Add(lblVolumeTitle, 0, 1);
        layoutVolume.Controls.Add(nudLots, 1, 1);
        layoutVolume.Dock = DockStyle.Fill;
        layoutVolume.RowCount = 2;
        layoutVolume.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        layoutVolume.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        layoutVolume.SetColumnSpan(nudLots, 5);
        layoutVolume.SetColumnSpan(lblVolumeTitle, 1);
        // 
        // volume labels and input
        // 
        lblMinTitle.Dock = DockStyle.Fill;
        lblMinTitle.Text = "Min:";
        lblMinTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblMinLots.Dock = DockStyle.Fill;
        lblMinLots.Text = "—";
        lblMinLots.TextAlign = ContentAlignment.MiddleLeft;
        lblMaxTitle.Dock = DockStyle.Fill;
        lblMaxTitle.Text = "Max:";
        lblMaxTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblMaxLots.Dock = DockStyle.Fill;
        lblMaxLots.Text = "—";
        lblMaxLots.TextAlign = ContentAlignment.MiddleLeft;
        lblStepTitle.Dock = DockStyle.Fill;
        lblStepTitle.Text = "Krok:";
        lblStepTitle.TextAlign = ContentAlignment.MiddleLeft;
        lblStepLots.Dock = DockStyle.Fill;
        lblStepLots.Text = "—";
        lblStepLots.TextAlign = ContentAlignment.MiddleLeft;
        lblVolumeTitle.Dock = DockStyle.Fill;
        lblVolumeTitle.Text = "Objem:";
        lblVolumeTitle.TextAlign = ContentAlignment.MiddleLeft;
        nudLots.Dock = DockStyle.Left;
        nudLots.Width = 180;
        nudLots.ThousandsSeparator = true;
        // 
        // txtStopLoss
        // 
        txtStopLoss.Dock = DockStyle.Left;
        txtStopLoss.PlaceholderText = "povinný, cena instrumentu";
        txtStopLoss.Width = 220;
        // 
        // txtTakeProfit
        // 
        txtTakeProfit.Dock = DockStyle.Left;
        txtTakeProfit.PlaceholderText = "volitelné, cena instrumentu";
        txtTakeProfit.Width = 220;
        // 
        // panelButtons
        // 
        panelButtons.Controls.Add(btnCancel);
        panelButtons.Controls.Add(btnSell);
        panelButtons.Controls.Add(btnBuy);
        panelButtons.Dock = DockStyle.Fill;
        panelButtons.FlowDirection = FlowDirection.RightToLeft;
        panelButtons.Padding = new Padding(0, 8, 0, 0);
        // 
        // buttons
        // 
        btnCancel.AutoSize = true;
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Text = "Zavřít";
        btnSell.AutoSize = true;
        btnSell.BackColor = Color.MistyRose;
        btnSell.Text = "Otevřít SELL";
        btnSell.Click += btnSell_Click;
        btnBuy.AutoSize = true;
        btnBuy.BackColor = Color.Honeydew;
        btnBuy.Text = "Otevřít BUY";
        btnBuy.Click += btnBuy_Click;
        // 
        // DemoTradeForm
        // 
        AcceptButton = btnBuy;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnCancel;
        ClientSize = new Size(740, 410);
        Controls.Add(layoutMain);
        MinimumSize = new Size(680, 440);
        Name = "DemoTradeForm";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Demo obchod";
        FormClosed += DemoTradeForm_FormClosed;
        FormClosing += DemoTradeForm_FormClosing;
        Shown += DemoTradeForm_Shown;
        layoutMain.ResumeLayout(false);
        layoutVolume.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)nudLots).EndInit();
        panelButtons.ResumeLayout(false);
        panelButtons.PerformLayout();
        ResumeLayout(false);
    }
}
