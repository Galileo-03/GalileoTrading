using System.ComponentModel;

namespace GalileoTrading;

public partial class StrategyDialog : Form
{
    public string StrategyNameValue { get; private set; } = "";
    public Dictionary<string, string> Parameters { get; private set; } = new();

    public StrategyDialog(string instrumentCode, string strategyName, Dictionary<string, string> parameters)
    {
        InitializeComponent();
        Text = $"Strategie - {instrumentCode}";
        txtStrategyName.Text = strategyName;
        gridParameters.DataSource = new BindingList<StrategyParameter>(parameters
            .Select(p => new StrategyParameter { Name = p.Key, Value = p.Value })
            .ToList());
    }

    private void btnSave_Click(object? sender, EventArgs e)
    {
        StrategyNameValue = txtStrategyName.Text.Trim();
        if (string.IsNullOrWhiteSpace(StrategyNameValue))
        {
            MessageBox.Show(this, "Zadej název strategie.", "Strategie", MessageBoxButtons.OK, MessageBoxIcon.Information);
            txtStrategyName.Focus();
            return;
        }

        if (gridParameters.DataSource is not BindingList<StrategyParameter> rows)
        {
            DialogResult = DialogResult.Cancel;
            return;
        }

        Parameters = rows
            .Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value?.Trim() ?? "", StringComparer.OrdinalIgnoreCase);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void btnCancel_Click(object? sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private sealed class StrategyParameter
    {
        public string Name { get; set; } = "";
        public string Value { get; set; } = "";
    }
}
