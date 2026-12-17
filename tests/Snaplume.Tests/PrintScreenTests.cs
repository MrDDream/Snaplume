using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Snaplume.Core;
using Snaplume.Platform;
using Snaplume.Preferences;
using Snaplume.Workspace;

namespace Snaplume.Tests;

/// <summary>
/// With a pretend Windows: the Print Screen key taken back from the Snipping Tool in the settings, and the question
/// asked before a deletion, which Enter answers with Yes.
/// </summary>
[Collection(ApplicationState.Name)]
public class PrintScreenTests
{
    [AvaloniaFact]
    public void Print_screen_is_released_at_once_by_the_button()
    {
        using var scope = new Scope();
        scope.Calls["get_PrintScreenTakenBySystem"] = _ => true;
        int released = 0;
        scope.Calls["ReleasePrintScreen"] = _ => { released++; return true; };
        var window = scope.Show(new SettingsWindow(new AppSettings(), "PageHotkeys"));
        var button = window.FindControl<Button>("ReleasePrintScreenButton")!;
        Assert.True(window.FindControl<Border>("SnippingWarning")!.IsVisible);
        Assert.True(button.IsEffectivelyVisible);

        Click(button);
        Assert.Equal(1, released);
        Assert.False(button.IsVisible);
        Assert.Equal(Loc.T("Settings.Hotkeys.PrintScreenReleasedTitle"), window.FindControl<TextBlock>("SnippingWarningTitle")!.Text);
        Assert.Equal(Loc.T("Settings.Hotkeys.PrintScreenReleasedText"), window.FindControl<TextBlock>("SnippingWarningText")!.Text);
        // Still there to undo it.
        Assert.True(window.FindControl<Button>("KeyboardSettingsButton")!.IsEffectivelyVisible);
        Assert.Empty(window.OwnedWindows);
    }

    [AvaloniaFact]
    public void Print_screen_button_stays_when_the_system_refuses()
    {
        using var scope = new Scope();
        scope.Calls["get_PrintScreenTakenBySystem"] = _ => true;
        scope.Calls["ReleasePrintScreen"] = _ => false;
        var window = scope.Show(new SettingsWindow(new AppSettings(), "PageHotkeys"));
        var button = window.FindControl<Button>("ReleasePrintScreenButton")!;

        Click(button);
        Assert.True(button.IsVisible);
        Assert.Equal(Loc.T("Settings.Hotkeys.PrintScreenWarningTitle"), window.FindControl<TextBlock>("SnippingWarningTitle")!.Text);
        Assert.Single(window.OwnedWindows).Close();
    }

    [AvaloniaFact]
    public void Print_screen_warning_is_hidden_when_the_key_is_free()
    {
        using var scope = new Scope();
        var window = scope.Show(new SettingsWindow(new AppSettings(), "PageHotkeys"));
        Assert.False(window.FindControl<Border>("SnippingWarning")!.IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter, PhysicalKey.Enter, true)]
    [InlineData(Key.Escape, PhysicalKey.Escape, false)]
    public void Enter_confirms_a_deletion_and_escape_cancels_it(Key key, PhysicalKey physicalKey, bool expected)
    {
        using var scope = new Scope();
        var owner = scope.Show(new Window { Width = 800, Height = 600 });
        var answer = CaptureGallery.ConfirmDeletionAsync(owner, ["Capture.png"]);
        Dispatcher.UIThread.RunJobs();
        var question = Assert.Single(owner.OwnedWindows);
        question.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(answer.IsCompletedSuccessfully);
        Assert.Equal(expected, answer.Result);
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The application's themes and a pretend platform, both removed when disposed.</summary>
    private sealed class Scope : IDisposable
    {
        private static readonly FieldInfo PlatformField = typeof(AppServices).GetField("_platform", BindingFlags.Static | BindingFlags.NonPublic)!;
        private readonly object? _platform = PlatformField.GetValue(null);
        private readonly AppSettings _settings = AppServices.Settings;
        private readonly ResourceInclude _colors = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Colors.axaml") };
        private readonly ResourceInclude _icons = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Icons.axaml") };
        private readonly StyleInclude _styles = new(new Uri("avares://Snaplume/")) { Source = new Uri("avares://Snaplume/Themes/Styles.axaml") };
        private readonly List<Window> _windows = new();

        /// <summary>What the members of the platform answer, by name; the others give an empty answer.</summary>
        public Dictionary<string, Func<object?[], object?>> Calls { get; } = new();

        public Scope()
        {
            var app = Avalonia.Application.Current!;
            app.Resources.MergedDictionaries.Add(_colors);
            app.Resources.MergedDictionaries.Add(_icons);
            app.Styles.Add(_styles);
            Calls["get_Id"] = _ => "windows";
            Calls["get_Features"] = _ => PlatformFeatures.GlobalHotkeys;
            Calls["Has"] = args => ((PlatformFeatures)args[0]! & PlatformFeatures.GlobalHotkeys) == (PlatformFeatures)args[0]!;
            Calls["get_IsSupported"] = _ => true;
            AppServices.Platform = Fake<IPlatform>.Create(Calls);
        }

        public T Show<T>(T window) where T : Window
        {
            _windows.Add(window);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            return window;
        }

        public void Dispose()
        {
            foreach (var window in _windows) window.Close();
            var app = Avalonia.Application.Current!;
            AppServices.Settings = _settings;
            Workspaces.ForgetAvailability();
            PlatformField.SetValue(null, _platform);
            app.Styles.Remove(_styles);
            app.Resources.MergedDictionaries.Remove(_icons);
            app.Resources.MergedDictionaries.Remove(_colors);
        }
    }

    /// <summary>Any interface of the platform: its services are fakes too, everything else answers from the table.</summary>
    public class Fake<T> : DispatchProxy where T : class
    {
        private Dictionary<string, Func<object?[], object?>> _calls = new();

        public static T Create(Dictionary<string, Func<object?[], object?>> calls)
        {
            var fake = Create<T, Fake<T>>();
            ((Fake<T>)(object)fake)._calls = calls;
            return fake;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (_calls.TryGetValue(method!.Name, out var answer)) return answer(args ?? []);
            var type = method.ReturnType;
            if (type == typeof(void)) return null;
            if (type == typeof(Task)) return Task.CompletedTask;
            if (type.IsInterface && type.Namespace == typeof(IPlatform).Namespace)
                return typeof(Fake<>).MakeGenericType(type).GetMethod("Create", [_calls.GetType()])!.Invoke(null, [_calls]);
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
                return Array.CreateInstance(type.GetGenericArguments()[0], 0);
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var result = type.GetGenericArguments()[0];
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result)
                    .Invoke(null, [result.IsValueType ? Activator.CreateInstance(result) : null]);
            }
            return type.IsValueType ? Activator.CreateInstance(type) : type == typeof(string) ? "" : null;
        }
    }
}
