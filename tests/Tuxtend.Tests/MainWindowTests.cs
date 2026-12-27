using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace Tuxtend.Tests;

public class MainWindowTests
{
    [AvaloniaFact]
    public void LanguagePicker_UpdatesVisibleTextAndPersistsSelection()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tuxtend-tests-" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        L.SetLanguage(AppLanguage.English);

        var settings = new Settings(settingsPath);
        var window = new MainWindow(settings);
        try
        {
            window.Show();
            window.UpdateLayout();

            var picker = window.FindControl<ComboBox>("LanguageBox");
            Assert.NotNull(picker);
            Assert.Equal(4, picker!.ItemCount);
            Assert.Equal("Use a Linux PC as an extra monitor for Windows",
                window.FindControl<TextBlock>("TaglineText")!.Text);

            picker.SelectedIndex = 3;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Equal(AppLanguage.SimplifiedChinese, settings.Language);
            Assert.True(L.IsChinese);
            Assert.Equal("将此 Windows 电脑的一块屏幕内容发送到局域网中的 Linux 电脑。通常请选择通过 Virtual Display Driver 添加的虚拟显示器。",
                window.FindControl<TextBlock>("SendIntro")!.Text);
            Assert.Equal("发送屏幕", window.FindControl<TabItem>("SendTab")!.Header);
            Assert.True(File.Exists(settingsPath));
            Assert.Contains("\"Language\": \"SimplifiedChinese\"", File.ReadAllText(settingsPath));

            picker.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(AppLanguage.Turkish, settings.Language);
            Assert.True(L.Tr);
            Assert.Equal("Linux bilgisayarınızı Windows'a ek monitör yapın",
                window.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "TaglineText").Text);
        }
        finally
        {
            window.CloseToTray = false;
            window.DataContext = null;
            window.Close();
            L.SetLanguage(AppLanguage.English);
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void CloseToTray_HidesWindowAndCanBeShownAgain()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tuxtend-tests-" + Guid.NewGuid().ToString("N"));
        var settingsPath = Path.Combine(dir, "settings.json");
        Directory.CreateDirectory(dir);
        L.SetLanguage(AppLanguage.English);

        var window = new MainWindow(new Settings(settingsPath));
        try
        {
            window.Show();
            window.CloseToTray = true;

            window.Close();
            Assert.False(window.IsVisible);
            Assert.False(File.Exists(settingsPath));

            window.ShowFromTray();
            Assert.True(window.IsVisible);
        }
        finally
        {
            window.CloseToTray = false;
            window.DataContext = null;
            window.Close();
            L.SetLanguage(AppLanguage.English);
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void TrayController_LocalizesMenuAndRemovesIconOnDispose()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tuxtend-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        L.SetLanguage(AppLanguage.English);

        var window = new MainWindow(new Settings(Path.Combine(dir, "settings.json")));
        TrayController? tray = null;
        try
        {
            window.Show();
            tray = new TrayController(window, () => { });
            var icons = TrayIcon.GetIcons(Avalonia.Application.Current!);
            Assert.NotNull(icons);
            var icon = Assert.Single(icons!);
            Assert.NotNull(icon.Icon);
            var menu = icon.Menu!;
            var labels = menu.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToArray();

            Assert.Equal("Open Tuxtend", labels[0]);
            Assert.Equal("Exit", labels[^1]);
            Assert.Contains("Use a Linux PC as an extra monitor for Windows", icon.ToolTipText);
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal("Start streaming", labels[1]);
                Assert.Equal(4, menu.Items.Count);
            }

            L.SetLanguage(AppLanguage.SimplifiedChinese);
            Assert.Equal("打开 Tuxtend", ((NativeMenuItem)menu.Items[0]).Header);
            Assert.Equal("退出", ((NativeMenuItem)menu.Items[^1]).Header);
            Assert.Contains("将 Linux 电脑用作 Windows 的扩展显示器", icon.ToolTipText);
            if (OperatingSystem.IsWindows())
                Assert.Equal("开始串流", ((NativeMenuItem)menu.Items[1]).Header);
        }
        finally
        {
            tray?.Dispose();
            window.CloseToTray = false;
            window.DataContext = null;
            window.Close();
            L.SetLanguage(AppLanguage.English);
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void ViewerWindow_TitleAndKeyboardHintFollowLanguage()
    {
        L.SetLanguage(AppLanguage.English);
        var viewer = new ViewerWindow("127.0.0.1", 1, false, null);
        try
        {
            Assert.Equal("Tuxtend — Windows extra monitor", viewer.Title);

            L.SetLanguage(AppLanguage.SimplifiedChinese);
            Assert.Equal("Tuxtend — Windows 扩展显示器", viewer.Title);
            var hint = viewer.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Text == L.ViewerKeys);
            Assert.Contains("全屏时", hint.Text);
        }
        finally
        {
            viewer.DataContext = null;
            viewer.Close();
            L.SetLanguage(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void LanguageSwitch_RefreshesMonitorLabels()
    {
        if (!OperatingSystem.IsWindows()) return;

        var dir = Path.Combine(Path.GetTempPath(), "tuxtend-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        L.SetLanguage(AppLanguage.English);

        var window = new MainWindow(new Settings(Path.Combine(dir, "settings.json")));
        try
        {
            var list = window.FindControl<ListBox>("MonitorList")!;
            var before = (list.ItemsSource as IEnumerable<string> ?? []).ToArray();
            if (before.Length == 0) return;

            L.SetLanguage(AppLanguage.SimplifiedChinese);
            var after = (list.ItemsSource as IEnumerable<string> ?? []).ToArray();
            Assert.Contains(after, item => item.Contains("主显示器"));
            Assert.DoesNotContain(after, item => item.Contains("primary"));
        }
        finally
        {
            window.DataContext = null;
            window.Close();
            L.SetLanguage(AppLanguage.English);
            Directory.Delete(dir, true);
        }
    }
}
