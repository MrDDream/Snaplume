using Avalonia;
using Avalonia.Controls;
using Snaplume.Core;

namespace Snaplume;

/// <summary>
/// Entry point. The single instance, the settings and the platform services are set up by <see cref="App"/> once
/// Avalonia runs (see App.Start); here only the errors that would escape it are logged.
/// </summary>
internal static class Program
{
    // STA on Windows: the clipboard and drag-and-drop go through OLE.
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += OnFatalException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        // Answered without starting Snaplume, nor reaching the instance already running.
        if (CommandLine.WantsHelp(args) || CommandLine.WantsVersion(args))
        {
            var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?";
            if (!CommandLine.WantsHelp(args))
            {
                Answer($"Snaplume {version}");
                return 0;
            }
            Loc.Initialize(AppSettings.PeekLanguage());
            Answer(CommandLine.HelpText(version));
            return 0;
        }
        if (CommandLine.Error(args) is not null)
        {
            Loc.Initialize(AppSettings.PeekLanguage());
            Answer(CommandLine.Error(args) + Environment.NewLine + Loc.T("Cli.Error.SeeHelp"));
            return 2;
        }
        try
        {
            // The application lives in the notification area: it quits through "Quit", never when a window closes.
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Erreur fatale", ex);
            return 1;
        }
    }

    /// <summary>
    /// Writes the answer to --help or --version on the console it was typed in. Snaplume is a window application on
    /// Windows: it borrows the console of the command prompt, or shows a message box when started without one.
    /// </summary>
    private static void Answer(string text)
    {
#if SNAPLUME_WINDOWS
        if (!AttachConsole(AttachParentProcess))
        {
            MessageBoxW(IntPtr.Zero, text, "Snaplume", MessageBoxIconInformation);
            return;
        }
        // The prompt was shown before Snaplume wrote: a new line first, so the text starts at the margin.
        Console.WriteLine();
#endif
        Console.WriteLine(text);
    }

#if SNAPLUME_WINDOWS
    private const int AttachParentProcess = -1;
    private const uint MessageBoxIconInformation = 0x40;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
#endif

    /// <summary>Also used by the visual designer.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace()
            // Linux: the window class matches StartupWMClass of the .desktop file, so the dock groups the windows
            // under the Snaplume launcher.
            .With(new X11PlatformOptions { WmClass = "Snaplume" });
#if SNAPLUME_WINDOWS
        // Without a GPU, Skia on the processor rather than ANGLE on Direct3D's software emulation (much slower).
        if (Snaplume.Platform.Windows.WindowsPlatform.PreferSoftwareRendering())
            builder = builder.With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.Software } });
#endif
        return builder;
    }

    /// <summary>Exception on another thread: the process ends, at least keep a trace.</summary>
    private static void OnFatalException(object sender, UnhandledExceptionEventArgs e) =>
        ErrorLog.Write("Erreur fatale", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        ErrorLog.Write("Tâche en échec non observée", e.Exception);
        e.SetObserved();
    }
}
