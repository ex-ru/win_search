using System.IO;
using System.Threading;
using System.Windows;
using WAI.App;
using Xunit;

namespace WAI.Tests;

[Collection("WPF search window")]
public sealed class SettingsWindowTests
{
    [Fact]
    public void Save_applies_once() => Run((settings, open) =>
    {
        int applied = 0;
        var window = open(() => applied++);
        Click(window, "BtnSave");

        Assert.False(window.IsVisible);
        Assert.Equal(1, applied);
        Assert.True(File.Exists(Settings.Path));
    });

    [Fact]
    public void Closing_with_the_cross_applies_once() => Run((settings, open) =>
    {
        int applied = 0;
        var window = open(() => applied++);
        SelectFolderAndRemove(window);
        window.Close();

        Assert.Equal(1, applied);
        Assert.Equal([@"C:\two"], settings.Folders);
    });

    [Fact]
    public void Cancel_keeps_the_folders_and_the_language() => Run((settings, open) =>
    {
        int applied = 0;
        var window = open(() => applied++);
        SelectFolderAndRemove(window);
        Click(window, "BtnLangEn");
        Assert.Equal("en", Loc.CurrentLanguage);
        Click(window, "BtnCancel");

        Assert.False(window.IsVisible);
        Assert.Equal(0, applied);
        Assert.Equal([@"C:\one", @"C:\two"], settings.Folders);
        Assert.Equal("ru", settings.Language);
        Assert.Equal("ru", Loc.CurrentLanguage);
        Assert.False(File.Exists(Settings.Path));
    });

    [Fact]
    public void Cancel_returns_to_what_was_last_applied() => Run((settings, open) =>
    {
        var window = open(() => { });
        SelectFolderAndRemove(window);
        Click(window, "BtnApply");
        SelectFolderAndRemove(window);
        Click(window, "BtnCancel");

        Assert.Equal([@"C:\two"], settings.Folders);
    });

    [Fact]
    public void A_rejected_value_keeps_the_window_open() => Run((settings, open) =>
    {
        int applied = 0, warnings = 0;
        var window = open(() => applied++);
        window.Notify = (_, _) => warnings++;
        window.UpdateSource.Text = @"relative\folder";

        window.Close();
        Assert.True(window.IsVisible);
        Click(window, "BtnSave");
        Assert.True(window.IsVisible);
        Assert.Equal(2, warnings);
        Assert.Equal(0, applied);

        Click(window, "BtnCancel");
        Assert.False(window.IsVisible);
    });

    private static void SelectFolderAndRemove(SettingsWindow window)
    {
        window.Folders.SelectedIndex = 0;
        window.Folders.UpdateLayout();
        typeof(SettingsWindow).GetMethod("OnRemove", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, [window, new RoutedEventArgs()]);
    }

    private static void Click(SettingsWindow window, string name) =>
        ((System.Windows.Controls.Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));

    private static void Run(Action<Settings, Func<Action, SettingsWindow>> test)
    {
        string? previousHome = Environment.GetEnvironmentVariable("WAI_HOME");
        string previousLanguage = Loc.CurrentLanguage;
        string home = Path.Combine(Path.GetTempPath(), "wai_settings_window_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("WAI_HOME", home);
        Exception? failure = null;
        try
        {
            var thread = new Thread(() =>
            {
                try
                {
                    var settings = new Settings { Folders = [@"C:\one", @"C:\two"], Language = "ru" };
                    test(settings, apply =>
                    {
                        var window = new SettingsWindow(settings, onApplyCallback: apply)
                        {
                            ShowInTaskbar = false, ShowActivated = false,
                            WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = -4000,
                        };
                        window.Show();
                        return window;
                    });
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true, Name = "WAI settings window test STA" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The settings window test did not finish.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("WAI_HOME", previousHome);
            Loc.CurrentLanguage = previousLanguage;
            Directory.Delete(home, recursive: true);
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
