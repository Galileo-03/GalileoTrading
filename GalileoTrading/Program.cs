using GalileoTrading.Services;

namespace GalileoTrading;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var singleInstance = new SingleInstanceMutex();
        if (!singleInstance.Acquired)
        {
            MessageBox.Show(
                "Galileo Trading už běží. Druhou instanci aplikace nelze současně spustit.",
                "Galileo Trading už běží",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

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

public sealed class SingleInstanceMutex : IDisposable
{
    private const string MutexName = @"Global\GalileoTrading-SingleInstance";
    private readonly Mutex _mutex;

    public SingleInstanceMutex()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool acquired);
        Acquired = acquired;
    }

    public bool Acquired { get; }

    public void Dispose()
    {
        if (Acquired)
            _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
