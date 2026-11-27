namespace BatteryMonitor;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "Local\\BatteryMonitorSingleInstanceMutex", out bool first);
        if (!first)
        {
            PowerWindow.ActivateExisting();
            return;
        }

        ApplicationConfiguration.Initialize();
        try
        {
            using var context = new BatteryMonitorContext(Settings.Load(), args.Contains("--tray"));
            Application.Run(context);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Battery Monitor", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
