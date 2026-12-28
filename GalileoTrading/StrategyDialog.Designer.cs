#nullable enable

namespace GalileoTrading;

partial class StrategyDialog
{
    private System.ComponentModel.IContainer? components = null;
    private Label lblStrategyName = null!;
    private TextBox txtStrategyName = null!;
    private Label lblParameters = null!;
    private DataGridView gridParameters = null!;
    private Button btnSave = null!;
    private Button btnCancel = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components is not null) components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        lblStrategyName = new Label();
        txtStrategyName = new TextBox();
        lblParameters = new Label();
        gridParameters = new DataGridView();
        btnSave = new Button();
        btnCancel = new Button();

        lblStrategyName.AutoSize = true;
        lblStrategyName.Location = new Point(16, 18);
        lblStrategyName.Text = "Název strategie";

        txtStrategyName.Location = new Point(16, 38);
        txtStrategyName.Size = new Size(450, 23);
        txtStrategyName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        lblParameters.AutoSize = true;
        lblParameters.Location = new Point(16, 76);
        lblParameters.Text = "Parametry strategie";

        gridParameters.Location = new Point(16, 96);
        gridParameters.Size = new Size(450, 260);
        gridParameters.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        gridParameters.AllowUserToAddRows = true;
        gridParameters.AutoGenerateColumns = true;
        gridParameters.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        btnSave.Text = "Uložit";
        btnSave.Location = new Point(310, 368);
        btnSave.Size = new Size(75, 32);
        btnSave.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnSave.Click += btnSave_Click;

        btnCancel.Text = "Zrušit";
        btnCancel.Location = new Point(391, 368);
        btnCancel.Size = new Size(75, 32);
        btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnCancel.Click += btnCancel_Click;

        AcceptButton = btnSave;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnCancel;
        ClientSize = new Size(482, 412);
        MinimumSize = new Size(400, 360);
        Controls.Add(lblStrategyName);
        Controls.Add(txtStrategyName);
        Controls.Add(lblParameters);
        Controls.Add(gridParameters);
        Controls.Add(btnSave);
        Controls.Add(btnCancel);
        Name = "StrategyDialog";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Nastavení strategie";
    }
}
