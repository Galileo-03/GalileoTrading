using GalileoTrading.Services;

namespace GalileoTrading;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        ConfigStore configStore;
        HistoryDatabase historyDatabase;
        try
        {
            var pathResolver = new AppDataPathResolver();
            configStore = new ConfigStore(pathResolver);
            historyDatabase = new HistoryDatabase(pathResolver);
            Task.Run(() => historyDatabase.InitializeAsync()).GetAwaiter().GetResult();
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

        Application.Run(new MainForm(configStore, historyDatabase));
    }
}
