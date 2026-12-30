using GalileoTrading.Services;

namespace GalileoTrading;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        MainForm mainForm;
        try
        {
            var pathResolver = new AppDataPathResolver();
            var configStore = new ConfigStore(pathResolver);
            var historyDatabase = new HistoryDatabase(pathResolver);
            Task.Run(() => historyDatabase.InitializeAsync()).GetAwaiter().GetResult();
            mainForm = new MainForm(configStore, historyDatabase);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Galileo Trading nemůže bezpečně inicializovat úložiště aplikace.{Environment.NewLine}{exception.Message}",
                "Inicializace aplikace se nezdařila",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        Application.Run(mainForm);
    }
}
