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
        layoutMain = new TableLayoutPanel();
        lblWarning = new Label();
        lblInstrument = new Label();
        lblQuote = new Label();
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
        lblInstrumentTitle = new Label();
        lblQuoteTitle = new Label();
        lblVolumeRangeTitle = new Label();
        lblStopLossTitle = new Label();
        lblTakeProfitTitle = new Label();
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
        layoutMain.Location = new Point(0, 0);
        layoutMain.Name = "layoutMain";
        layoutMain.Padding = new Padding(16);
        layoutMain.RowCount = 7;
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        layoutMain.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layoutMain.Size = new Size(740, 410);
        layoutMain.TabIndex = 0;
        // 
        // lblWarning
        // 
        layoutMain.SetColumnSpan(lblWarning, 2);
        lblWarning.Dock = DockStyle.Fill;
        lblWarning.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblWarning.ForeColor = Color.DarkRed;
        lblWarning.Location = new Point(19, 16);
        lblWarning.Name = "lblWarning";
        lblWarning.Size = new Size(702, 42);
        lblWarning.TabIndex = 0;
        lblWarning.Text = "DEMO účet – příkaz se odešle až po výslovném potvrzení.";
        lblWarning.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblInstrument
        // 
        lblInstrument.AutoEllipsis = true;
        lblInstrument.Dock = DockStyle.Fill;
        lblInstrument.Location = new Point(179, 58);
        lblInstrument.Name = "lblInstrument";
        lblInstrument.Size = new Size(542, 38);
        lblInstrument.TabIndex = 1;
        lblInstrument.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblQuote
        // 
        lblQuote.Dock = DockStyle.Fill;
        lblQuote.Location = new Point(179, 96);
        lblQuote.Name = "lblQuote";
        lblQuote.Size = new Size(542, 38);
        lblQuote.TabIndex = 2;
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
        layoutVolume.Location = new Point(179, 137);
        layoutVolume.Name = "layoutVolume";
        layoutVolume.RowCount = 2;
        layoutVolume.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        layoutVolume.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        layoutVolume.Size = new Size(542, 76);
        layoutVolume.TabIndex = 3;
        // 
        // lblMinTitle
        // 
        lblMinTitle.Dock = DockStyle.Fill;
        lblMinTitle.Location = new Point(3, 0);
        lblMinTitle.Name = "lblMinTitle";
        lblMinTitle.Size = new Size(42, 38);
        lblMinTitle.TabIndex = 0;
        lblMinTitle.Text = "Min:";
        lblMinTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblMinLots
        // 
        lblMinLots.Dock = DockStyle.Fill;
        lblMinLots.Location = new Point(51, 0);
        lblMinLots.Name = "lblMinLots";
        lblMinLots.Size = new Size(124, 38);
        lblMinLots.TabIndex = 1;
        lblMinLots.Text = "—";
        lblMinLots.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblMaxTitle
        // 
        lblMaxTitle.Dock = DockStyle.Fill;
        lblMaxTitle.Location = new Point(181, 0);
        lblMaxTitle.Name = "lblMaxTitle";
        lblMaxTitle.Size = new Size(42, 38);
        lblMaxTitle.TabIndex = 2;
        lblMaxTitle.Text = "Max:";
        lblMaxTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblMaxLots
        // 
        lblMaxLots.Dock = DockStyle.Fill;
        lblMaxLots.Location = new Point(229, 0);
        lblMaxLots.Name = "lblMaxLots";
        lblMaxLots.Size = new Size(124, 38);
        lblMaxLots.TabIndex = 3;
        lblMaxLots.Text = "—";
        lblMaxLots.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblStepTitle
        // 
        lblStepTitle.Dock = DockStyle.Fill;
        lblStepTitle.Location = new Point(359, 0);
        lblStepTitle.Name = "lblStepTitle";
        lblStepTitle.Size = new Size(48, 38);
        lblStepTitle.TabIndex = 4;
        lblStepTitle.Text = "Krok:";
        lblStepTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblStepLots
        // 
        lblStepLots.Dock = DockStyle.Fill;
        lblStepLots.Location = new Point(413, 0);
        lblStepLots.Name = "lblStepLots";
        lblStepLots.Size = new Size(126, 38);
        lblStepLots.TabIndex = 5;
        lblStepLots.Text = "—";
        lblStepLots.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblVolumeTitle
        // 
        lblVolumeTitle.Dock = DockStyle.Fill;
        lblVolumeTitle.Location = new Point(3, 38);
        lblVolumeTitle.Name = "lblVolumeTitle";
        lblVolumeTitle.Size = new Size(42, 38);
        lblVolumeTitle.TabIndex = 6;
        lblVolumeTitle.Text = "Objem:";
        lblVolumeTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // nudLots
        // 
        layoutVolume.SetColumnSpan(nudLots, 5);
        nudLots.Dock = DockStyle.Left;
        nudLots.Location = new Point(51, 41);
        nudLots.Name = "nudLots";
        nudLots.Size = new Size(180, 23);
        nudLots.TabIndex = 7;
        nudLots.ThousandsSeparator = true;
        // 
        // txtStopLoss
        // 
        txtStopLoss.Dock = DockStyle.Left;
        txtStopLoss.Location = new Point(179, 219);
        txtStopLoss.Name = "txtStopLoss";
        txtStopLoss.PlaceholderText = "povinný, cena instrumentu";
        txtStopLoss.Size = new Size(220, 23);
        txtStopLoss.TabIndex = 4;
        // 
        // txtTakeProfit
        // 
        txtTakeProfit.Dock = DockStyle.Left;
        txtTakeProfit.Location = new Point(179, 257);
        txtTakeProfit.Name = "txtTakeProfit";
        txtTakeProfit.PlaceholderText = "volitelné, cena instrumentu";
        txtTakeProfit.Size = new Size(220, 23);
        txtTakeProfit.TabIndex = 5;
        // 
        // panelButtons
        // 
        layoutMain.SetColumnSpan(panelButtons, 2);
        panelButtons.Controls.Add(btnCancel);
        panelButtons.Controls.Add(btnSell);
        panelButtons.Controls.Add(btnBuy);
        panelButtons.Dock = DockStyle.Fill;
        panelButtons.FlowDirection = FlowDirection.RightToLeft;
        panelButtons.Location = new Point(19, 295);
        panelButtons.Name = "panelButtons";
        panelButtons.Padding = new Padding(0, 8, 0, 0);
        panelButtons.Size = new Size(702, 96);
        panelButtons.TabIndex = 6;
        // 
        // btnCancel
        // 
        btnCancel.AutoSize = true;
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Location = new Point(624, 11);
        btnCancel.Name = "btnCancel";
        btnCancel.Size = new Size(75, 25);
        btnCancel.TabIndex = 0;
        btnCancel.Text = "Zavřít";
        // 
        // btnSell
        // 
        btnSell.AutoSize = true;
        btnSell.BackColor = Color.MistyRose;
        btnSell.Location = new Point(538, 11);
        btnSell.Name = "btnSell";
        btnSell.Size = new Size(80, 25);
        btnSell.TabIndex = 1;
        btnSell.Text = "Otevřít SELL";
        btnSell.UseVisualStyleBackColor = false;
        btnSell.Click += btnSell_Click;
        // 
        // btnBuy
        // 
        btnBuy.AutoSize = true;
        btnBuy.BackColor = Color.Honeydew;
        btnBuy.Location = new Point(454, 11);
        btnBuy.Name = "btnBuy";
        btnBuy.Size = new Size(78, 25);
        btnBuy.TabIndex = 2;
        btnBuy.Text = "Otevřít BUY";
        btnBuy.UseVisualStyleBackColor = false;
        btnBuy.Click += btnBuy_Click;
        // 
        // lblInstrumentTitle
        // 
        lblInstrumentTitle.Dock = DockStyle.Fill;
        lblInstrumentTitle.Location = new Point(19, 58);
        lblInstrumentTitle.Name = "lblInstrumentTitle";
        lblInstrumentTitle.Size = new Size(154, 38);
        lblInstrumentTitle.TabIndex = 7;
        lblInstrumentTitle.Text = "Instrument:";
        lblInstrumentTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblQuoteTitle
        // 
        lblQuoteTitle.Dock = DockStyle.Fill;
        lblQuoteTitle.Location = new Point(19, 96);
        lblQuoteTitle.Name = "lblQuoteTitle";
        lblQuoteTitle.Size = new Size(154, 38);
        lblQuoteTitle.TabIndex = 8;
        lblQuoteTitle.Text = "Aktuální bid / ask:";
        lblQuoteTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblVolumeRangeTitle
        // 
        lblVolumeRangeTitle.Dock = DockStyle.Fill;
        lblVolumeRangeTitle.Location = new Point(19, 134);
        lblVolumeRangeTitle.Name = "lblVolumeRangeTitle";
        lblVolumeRangeTitle.Size = new Size(154, 82);
        lblVolumeRangeTitle.TabIndex = 9;
        lblVolumeRangeTitle.Text = "Šarže (min / max / krok):";
        lblVolumeRangeTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblStopLossTitle
        // 
        lblStopLossTitle.Dock = DockStyle.Fill;
        lblStopLossTitle.Location = new Point(19, 216);
        lblStopLossTitle.Name = "lblStopLossTitle";
        lblStopLossTitle.Size = new Size(154, 38);
        lblStopLossTitle.TabIndex = 10;
        lblStopLossTitle.Text = "Stop Loss (cena):";
        lblStopLossTitle.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // lblTakeProfitTitle
        // 
        lblTakeProfitTitle.Dock = DockStyle.Fill;
        lblTakeProfitTitle.Location = new Point(19, 254);
        lblTakeProfitTitle.Name = "lblTakeProfitTitle";
        lblTakeProfitTitle.Size = new Size(154, 38);
        lblTakeProfitTitle.TabIndex = 11;
        lblTakeProfitTitle.Text = "Take Profit (cena):";
        lblTakeProfitTitle.TextAlign = ContentAlignment.MiddleLeft;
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
        FormClosing += DemoTradeForm_FormClosing;
        FormClosed += DemoTradeForm_FormClosed;
        Shown += DemoTradeForm_Shown;
        layoutMain.ResumeLayout(false);
        layoutMain.PerformLayout();
        layoutVolume.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)nudLots).EndInit();
        panelButtons.ResumeLayout(false);
        panelButtons.PerformLayout();
        ResumeLayout(false);
    }
}
