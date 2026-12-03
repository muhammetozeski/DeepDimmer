using System.Windows.Forms;
using DeepDimmer.UI;

namespace DeepDimmer;

internal static class Program
{
    const bool IsLogEnabled = true;

    /// <summary>
    /// Entry point: runs silently in the background whenever any startup parameter is passed (<c>args.Length &gt; 0</c>),
    /// or opens the Settings &amp; Control window when launched with no arguments (waking an existing instance if already running).
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        using var singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            if (args.Length == 0 && EventWaitHandle.TryOpenExisting(ShowSettingsEventName, out EventWaitHandle? wakeEvent))
            {
                using (wakeEvent)
                    wakeEvent.Set();
            }
            return;
        }

        ApplicationConfiguration.Initialize();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            LogSafely($"Unhandled UI thread exception; error={e.Exception}", isRun: IsLogEnabled);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogSafely($"Unhandled AppDomain exception; error={e.ExceptionObject}", isRun: IsLogEnabled);

        bool silentBackgroundStartup = args.Length > 0;

        OperationResult<bool> init = ApplicationServices.Initialize();
        if (!init.Succeeded)
        {
            if (!silentBackgroundStartup)
            {
                MessageBox.Show(
                    $"DeepDimmer başlatılamadı:\n{init.Error?.Message}",
                    AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            return;
        }

        Log($"DeepDimmer Main starting; argsCount={args.Length}; silentBackgroundStartup={silentBackgroundStartup}", isRun: IsLogEnabled);

        using var appContext = new DimmerApplicationContext(openSettingsOnStartup: !silentBackgroundStartup);
        Application.Run(appContext);

        GC.KeepAlive(singleInstanceMutex);
    }
}
