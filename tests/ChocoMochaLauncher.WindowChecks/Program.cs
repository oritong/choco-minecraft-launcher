using System.Runtime.InteropServices;
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ChocoMochaLauncher;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;

namespace ChocoMochaLauncher.WindowChecks;

internal static class Program
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int NativeFrameStyles = 0x00C00000 | 0x00040000 | 0x00080000 | 0x00020000 | 0x00010000;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExLayered = 0x00080000;
    private const int WsExNoActivate = 0x08000000;
    private const uint LwaAlpha = 0x00000002;
    private const int DwmwaCloak = 13;
    private const int WmActivate = 0x0006;
    private const int WmMouseActivate = 0x0021;
    private const int WmWindowPosChanging = 0x0046;
    private const int WmSysCommand = 0x0112;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HwndBottom = new(1);

    [STAThread]
    private static int Main(string[] args)
    {
        var visible = args.Contains("--visible", StringComparer.OrdinalIgnoreCase)
            || string.Equals(Environment.GetEnvironmentVariable("CML_WINDOWCHECK_VISIBLE"), "1", StringComparison.Ordinal);
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow();
        app.MainWindow = window;
        var exitCode = 0;
        var backgroundGuard = !visible ? AttachBackgroundWindowGuard(window) : null;
        window.Loaded += async (_, _) =>
        {
            try
            {
                await CheckWindowAsync(window, backgroundGuard);
                CheckSharedControlStyles();
                CheckSharedComponentFactories();
                await CheckDownloadQueuePauseAsync();
                await Check34ContractsAsync(window);
                await CheckSettingsLayoutAsync(window);
                await CheckSettingsAnchorsAndStatesAsync(window);
                await CheckAppearanceSwitchingAsync(window);
                await Check35ContractsAsync(window);
                await CheckLaunchAndAccountsUiAsync(window);
                await CheckMediumPriorityUiAsync(window);
                await CheckOffscreenLayoutAsync();
                Console.WriteLine("PASS: native frame transitions, settings column/Java text bounds at 1024 and 1280, download-page regressions, 3.5 portable default source, nine bundled icons and install hero changes.");
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                exitCode = 1;
            }
            finally
            {
                window.Close();
                app.Shutdown(exitCode);
            }
        };
        app.Run(window);
        return exitCode;
    }

    private static Func<bool> AttachBackgroundWindowGuard(MainWindow window)
    {
        var lastExternalForeground = GetForegroundWindow();
        var handle = IntPtr.Zero;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;

        window.SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;

            var exStyle = GetWindowLong(handle, GwlExStyle);
            SetWindowLong(handle, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate | WsExTransparent | WsExLayered);
            SetLayeredWindowAttributes(handle, 0, 0, LwaAlpha);
            var cloak = 1;
            _ = DwmSetWindowAttribute(handle, DwmwaCloak, ref cloak, sizeof(int));
            SetWindowPos(handle, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

            HwndSource.FromHwnd(handle)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg == WmMouseActivate)
                {
                    handled = true;
                    return new IntPtr(3); // MA_NOACTIVATE
                }
                if (msg == WmSysCommand)
                {
                    var fg = GetForegroundWindow();
                    if (fg != IntPtr.Zero && fg != hwnd) lastExternalForeground = fg;
                }
                else if (msg == WmWindowPosChanging && lParam != IntPtr.Zero)
                {
                    var pos = Marshal.PtrToStructure<WindowPos>(lParam);
                    pos.flags |= SwpNoActivate | SwpNoZOrder;
                    Marshal.StructureToPtr(pos, lParam, false);
                }
                else if (msg == WmActivate && (wParam.ToInt64() & 0xFFFF) != 0)
                {
                    if (GetForegroundWindow() == hwnd && lastExternalForeground != IntPtr.Zero && lastExternalForeground != hwnd)
                        SetForegroundWindow(lastExternalForeground);
                }
                return IntPtr.Zero;
            });
        };

        return () => handle != IntPtr.Zero && GetForegroundWindow() != handle;
    }

    private static async Task CheckDownloadQueuePauseAsync()
    {
        var queue = new DownloadQueue();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var continueToReport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = queue.Enqueue("pause check", async context =>
        {
            entered.TrySetResult();
            await continueToReport.Task.ConfigureAwait(false);
            context.Report(50, 100, "test");
            completed.TrySetResult();
        });

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Require(queue.Pause(id), "An active download task could not be paused.");
        Require(queue.Get(id)?.State == DownloadTaskState.Paused, "Pausing a download did not expose the paused state.");
        continueToReport.TrySetResult();
        Require(queue.Resume(id), "A paused download task could not be resumed.");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var stateDeadline = DateTime.UtcNow.AddSeconds(2);
        while (queue.Get(id)?.State != DownloadTaskState.Completed && DateTime.UtcNow < stateDeadline)
        {
            await Task.Delay(10);
        }
        var finalState = queue.Get(id)?.State;
        Require(finalState == DownloadTaskState.Completed, $"A resumed download task did not complete (actual state: {finalState}).");
    }

    private static async Task CheckWindowAsync(MainWindow window, Func<bool>? checkNotForeground = null)
    {
        await SettleAsync(window);
        if (checkNotForeground is not null)
            Require(checkNotForeground(), "Background WindowChecks stole foreground focus on startup.");
        var handle = new WindowInteropHelper(window).Handle;
        var styles = GetWindowLong(handle, GwlStyle);
        Require((styles & NativeFrameStyles) == NativeFrameStyles,
            $"Native caption/frame/system command styles missing: 0x{styles:X8}.");
        Require(!window.AllowsTransparency, "Layered transparency prevents native window transitions.");
        CheckAppIcon(window, handle);
        Console.WriteLine($"Native styles: 0x{styles:X8}; system minimize animation: {SystemParameters.MinimizeAnimation}.");
        CheckMinimumTrackSize(window, handle);

        var account = Descendants(window).OfType<Button>()
            .Single(button => button.ToolTip as string == "账户状态：未登录");
        var maximize = (Button)window.FindName("MaximizeButton");
        var minimize = Descendants(window).OfType<Button>().Single(button => button.ToolTip as string == "最小化");
        var normalBounds = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);

        // Exercise actual caption handlers, not only the WPF WindowState setter.
        Click(maximize);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Maximized, "Maximize button did not maximize.");
        CheckAccountWorkArea(window, account);

        Click(minimize);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Minimized, "Maximized window did not minimize.");
        // Windows' taskbar activation uses this native restore path too.
        SystemCommands.RestoreWindow(window);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Maximized, "Minimized maximized window lost its maximized state on restore.");
        CheckAccountWorkArea(window, account);

        Click(maximize);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Normal, "Restore button did not restore.");
        var restoredBounds = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
        Require(Near(normalBounds.Left, restoredBounds.Left) && Near(normalBounds.Top, restoredBounds.Top)
            && Near(normalBounds.Width, restoredBounds.Width) && Near(normalBounds.Height, restoredBounds.Height),
            $"Restore bounds changed from {normalBounds} to {restoredBounds}.");

        Click(minimize);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Minimized, "Normal window did not minimize.");
        SystemCommands.RestoreWindow(window);
        await SettleAsync(window);
        Require(window.WindowState == WindowState.Normal, "Minimized normal window did not restore to normal.");

        // Smallest supported size also has to leave the account card inside the client area.
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        await SettleAsync(window);
        var accountBottom = account.TransformToAncestor(window).Transform(new Point(0, account.ActualHeight)).Y;
        Require(accountBottom <= window.ActualHeight && account.ActualHeight > 0, "Account is clipped at minimum window size.");

        // Repeat after resizing: work-area bounds must not depend on previous window dimensions.
        Click(maximize);
        await SettleAsync(window);
        CheckAccountWorkArea(window, account);
        if (checkNotForeground is not null)
            Require(checkNotForeground(), "Background WindowChecks stole foreground focus during window state transitions.");
        await CheckDownloadCenterStructureAsync(window);
        Check33Contracts(window);
    }

    private static void CheckSharedControlStyles()
    {
        var expected = new[]
        {
            (typeof(TextBox), FrameworkElement.HeightProperty, 40d),
            (typeof(PasswordBox), FrameworkElement.HeightProperty, 40d),
            (typeof(ProgressBar), FrameworkElement.HeightProperty, 6d)
        };

        foreach (var (controlType, property, expectedValue) in expected)
        {
            var style = Application.Current.TryFindResource(controlType) as Style
                ?? throw new InvalidOperationException($"No implicit style registered for {controlType.Name}.");
            Require(ResolvedSetter(style, property) is double value && Near(value, expectedValue),
                $"Implicit {controlType.Name} style does not set {property.Name} to {expectedValue}.");
            Require(ResolvedSetter(style, Control.TemplateProperty) is ControlTemplate,
                $"Implicit {controlType.Name} style does not provide a control template.");
        }

        var buttonStyle = Application.Current.TryFindResource(typeof(Button)) as Style
            ?? throw new InvalidOperationException("No implicit style registered for Button.");
        Require(ResolvedSetter(buttonStyle, Control.TemplateProperty) is ControlTemplate,
            "Implicit Button style does not provide a control template.");
        Require(ResolvedSetter(buttonStyle, Control.PaddingProperty) is Thickness buttonPadding
            && buttonPadding == new Thickness(12, 0, 12, 0),
            "Implicit Button style does not use the shared horizontal padding.");

        var expanderStyle = Application.Current.TryFindResource(typeof(Expander)) as Style
            ?? throw new InvalidOperationException("No implicit style registered for Expander.");
        Require(ResolvedSetter(expanderStyle, Control.TemplateProperty) is ControlTemplate,
            "Implicit Expander style does not provide a control template.");
        Require(Application.Current.TryFindResource("BrushSuccessSoft") is Brush
            && Application.Current.TryFindResource("BrushWarningSoft") is Brush
            && Application.Current.TryFindResource("BrushInfoSoft") is Brush,
            "Semantic soft brushes are missing from the application token dictionary.");

        var passwordBox = new PasswordBox
        {
            Tag = "密码",
            Style = Application.Current.TryFindResource(typeof(PasswordBox)) as Style
                ?? throw new InvalidOperationException("No implicit PasswordBox style registered.")
        };
        passwordBox.ApplyTemplate();
        var passwordPlaceholder = passwordBox.Template?.FindName("PlaceholderText", passwordBox) as TextBlock
            ?? throw new InvalidOperationException("PasswordBox template has no placeholder element.");
        Require(PasswordBoxPlaceholder.GetIsEmpty(passwordBox) && passwordPlaceholder.Visibility == Visibility.Visible,
            "PasswordBox placeholder was not visible while empty.");
        passwordBox.Password = "secret";
        passwordBox.Dispatcher.Invoke(passwordBox.UpdateLayout, DispatcherPriority.DataBind);
        Require(!PasswordBoxPlaceholder.GetIsEmpty(passwordBox) && passwordPlaceholder.Visibility == Visibility.Collapsed,
            "PasswordBox placeholder remained visible after entering a password.");

        var fillWidth = new ProgressBarFillWidthConverter().Convert(
            new object[] { 200d, 0d, 1d, 0.25d },
            typeof(double),
            null!,
            System.Globalization.CultureInfo.InvariantCulture);
        Require(fillWidth is double width && Near(width, 50),
            $"ProgressBar fill converter returned {fillWidth} for 25% progress.");
    }

    private static void CheckSharedComponentFactories()
    {
        var iconButton = ChocoIconButton.Create(new System.Windows.Shapes.Path(), "Refresh", (_, _) => { });
        Require(iconButton.Width == 32 && iconButton.Height == 32 && AutomationProperties.GetName(iconButton) == "Refresh",
            "ChocoIconButton does not expose its stable size and accessible name.");

        var tabs = ChocoSegmentedTabs.Create(["One", "Two"], "One", _ => { });
        Require(tabs.Height == 40 && tabs.Child is StackPanel { Children.Count: 2 },
            "ChocoSegmentedTabs does not use a fixed 40px shell with all items.");
        var tabRow = (StackPanel)tabs.Child;
        Require(((Button)tabRow.Children[0]).Height == 32 && ((Button)tabRow.Children[0]).Tag as string == "Selected",
            "ChocoSegmentedTabs does not use fixed 32px items or mark the selected item.");

        var banner = ChocoBanner.Create(BannerTone.Warning, "Warning", "Details");
        Require(banner.Child is Grid && banner.CornerRadius == new CornerRadius(8) && banner.BorderThickness.Left == 3,
            "ChocoBanner does not use the shared semantic banner shell.");

        var badge = Badge.Neutral("Ready");
        Require(badge.Height == 20 && badge.Child is StackPanel,
            "Badge factory does not produce the fixed 20px badge.");
    }

    private static object? ResolvedSetter(Style? style, DependencyProperty property)
    {
        for (var current = style; current is not null; current = current.BasedOn)
        {
            var setter = current.Setters.OfType<Setter>().FirstOrDefault(item => item.Property == property);
            if (setter is not null)
            {
                return setter.Value;
            }
        }

        return null;
    }

    private static async Task CheckDownloadCenterStructureAsync(MainWindow window)
    {
        var pageHost = window.FindName("PageHost") as ContentControl
            ?? throw new InvalidOperationException("Cannot find the main page host.");
        var downloadsBuilder = typeof(MainWindow).GetMethod("BuildDownloadsPage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the download page builder.");
        pageHost.Content = (UIElement)downloadsBuilder.Invoke(window, null)!;
        window.UpdateLayout();
        var expectedTabs = new[] { "游戏", "模组", "整合包", "资源包", "光影包", "数据包" };
        var tabLabels = Descendants(pageHost).OfType<Button>().Select(button => button.Content as string)
            .Where(label => label is not null && expectedTabs.Contains(label, StringComparer.Ordinal)).Cast<string>().ToArray();
        Require(tabLabels.SequenceEqual(expectedTabs), $"Download tabs were {string.Join(" | ", tabLabels)}.");
        Require(!Descendants(pageHost).OfType<TextBlock>().Any(block => block.Text.Contains("安装到当前实例", StringComparison.Ordinal)),
            "The download page still shows the current-instance install banner.");

        var pageField = typeof(MainWindow).GetField("_currentPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        pageField.SetValue(window, Enum.Parse(pageField.FieldType, "Downloads"));
        var version = new MinecraftVersionEntry("1.21.1", "release", DateTimeOffset.Parse("2024-08-08T00:00:00Z"), new Uri("https://example.invalid/version.json"), null, false);
        typeof(MainWindow).GetMethod("OpenGameVersionInstall", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [version]);
        await SettleAsync(window);
        var pageTitle = window.FindName("PageTitle") as TextBlock;
        var downloadsNavigation = window.FindName("NavDownloads") as Button;
        Require(pageTitle?.Text == "安装游戏" && downloadsNavigation?.Tag as string == "Selected", "Selecting a game version did not open the download install route.");
        var loaders = Descendants(pageHost).OfType<RadioButton>().Where(radio => radio.GroupName == "GameLoader").Select(radio => ((StackPanel)radio.Content).Children.OfType<TextBlock>().First().Text).ToArray();
        Require(loaders.SequenceEqual(new[] { "原版", "Forge", "NeoForge", "Fabric", "Quilt", "LiteLoader" }),
            $"Game install loader choices were {string.Join(" | ", loaders)}.");
        Require(!Descendants(pageHost).OfType<TextBlock>().Any(block => block.Text.Contains("暂不可安装", StringComparison.Ordinal)),
            "OptiFine section still claims installation is unavailable.");
        Require(!Descendants(pageHost).OfType<TextBlock>().Any(block => block.Text.Contains("安装到当前实例", StringComparison.Ordinal)),
            "The game install page shows an install-to-current-instance label.");

        await (Task)typeof(MainWindow).GetMethod("OpenDownloadTasksPageAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        await SettleAsync(window);
        Require(pageTitle?.Text == "下载任务", "The download-task button did not open its independent page.");
        await (Task)typeof(MainWindow).GetMethod("ReturnFromDownloadTasksAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        await SettleAsync(window);
        Require(pageTitle?.Text == "安装游戏", "Returning from download tasks lost the game-install page state.");
    }

    private static void Check33Contracts(MainWindow window)
    {
        var scrollPage = typeof(MainWindow).GetMethod("ScrollPage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the page scroll builder.");
        var viewer = (ScrollViewer)scrollPage.Invoke(window, [new Border()])!;
        Require(!viewer.CanContentScroll, "Page scroll viewer still uses logical item scrolling.");
        Require(viewer.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled, "Page scroll viewer allows horizontal scrolling.");

        var nameBuilder = typeof(MainWindow).GetMethod("BuildGameInstallName", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find automatic install-name builder.");
        var version = new MinecraftVersionEntry("1.20.1", "release", DateTimeOffset.UtcNow, new Uri("https://example.invalid/version.json"), null, false);
        var forgeName = (string)nameBuilder.Invoke(null, [version, "Forge", null])!;
        Require(forgeName == "1.20.1 Forge", $"Automatic Forge name was {forgeName}.");

        var folder = new GameFolder { Path = Path.Combine(Path.GetTempPath(), "Choco Game"), DisplayName = string.Empty };
        Require(folder.ToString() == "Choco Game", "GameFolder.ToString() leaked the record/object representation.");
        var setting = new SettingOption<string>("自动", "auto");
        Require(setting.ToString() == "自动", "SettingOption.ToString() leaked the record/object representation.");
    }

    private static async Task Check34ContractsAsync(MainWindow window)
    {
        await CheckBlockIconsAsync();
        CheckStickyDownloadTabs(window);
        CheckVersionRowHitTarget(window);
        CheckComboTemplateInvariant(window);
        CheckDownloadRenderGeneration(window);
        await CheckCommunityRowIconInsideViewport(window);
    }

    private static async Task CheckSettingsLayoutAsync(MainWindow window)
    {
        var pageHost = (ContentControl)window.FindName("PageHost");
        var builder = typeof(MainWindow).GetMethod("BuildSettingsPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        typeof(MainWindow).GetField("_javaInitialScanStarted", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true);
        var manager = ((App)Application.Current).JavaManager;
        var entriesField = manager.GetType().GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalEntries = entriesField.GetValue(manager);
        var originalSize = new Size(window.Width, window.Height);
        var originalState = window.WindowState;
        var fixtureRoot = Path.Combine(Path.GetTempPath(), "ChocoSettingsLayout-" + Guid.NewGuid().ToString("N"));
        try
        {
            var entries = new List<JavaEntry>();
            foreach (var major in new[] { 25, 21, 17, 11, 8 })
            {
                var folder = Path.Combine(fixtureRoot, "Programs", "Eclipse Adoptium", $"jdk-{major}.0.9-windows-x64-with-a-long-installation-folder-name", "bin");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "java.exe"), "layout-only fixture; never executed");
                entries.Add(new JavaEntry
                {
                    Installation = new JavaInstallation(folder, new Version(major, 0, 9), JavaBrand.EclipseTemurin, MachineArchitecture.X64, true, false),
                    Source = major == 17 ? JavaSource.ManualAdded : JavaSource.AutoScanned,
                    IsEnabled = major != 11
                });
            }
            entriesField.SetValue(manager, entries);
            SystemCommands.RestoreWindow(window);
            await SettleAsync(window);
            var navigate = typeof(MainWindow).GetMethod("NavigateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var settingsPage = Enum.Parse(navigate.GetParameters()[0].ParameterType, "Settings");
            await (Task)navigate.Invoke(window, [settingsPage, true])!;
            foreach (var size in new[] { new Size(1024, 640), new Size(1280, 800) })
            {
                window.Width = size.Width;
                window.Height = size.Height;
                await SettleAsync(window);
                Require(window.WindowState == WindowState.Normal && Near(window.ActualWidth, size.Width) && Near(window.ActualHeight, size.Height),
                    $"Settings layout fixture did not reach its requested {size}: actual {window.ActualWidth:F1} × {window.ActualHeight:F1}, {window.WindowState}.");
                pageHost.Content = (UIElement)builder.Invoke(window, null)!;
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                foreach (var section in Enum.GetValues<SettingsSection>())
                {
                    var anchor = Descendants(pageHost).OfType<Button>().Single(button => Equals(button.Tag, section));
                    Click(anchor);
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    var root = (Grid)pageHost.Content;
                    var viewer = root.Children.OfType<ScrollViewer>().Single();
                    var navigation = root.Children.OfType<StackPanel>().Single();
                    var navigationRight = navigation.TransformToAncestor(root).Transform(new Point(navigation.ActualWidth, 0)).X;
                    var contentLeft = viewer.TransformToAncestor(root).Transform(new Point()).X;
                    Require(contentLeft >= navigationRight + 31,
                        $"Settings {section} at {size.Width}px overlaps its navigation: content left {contentLeft:F1}, navigation right {navigationRight:F1}.");
                    Require(viewer.ActualWidth >= root.ActualWidth - navigationRight - 33,
                        $"Settings {section} did not fill the right column at {size.Width}px.");
                    Require(viewer.ExtentWidth <= viewer.ViewportWidth + 1,
                        $"Settings {section} overflows horizontally at {size.Width}px.");
                    var sectionContent = (FrameworkElement)((ContentControl)viewer.Content).Content;
                    Require(sectionContent.ActualWidth >= viewer.ViewportWidth - 65,
                        $"Settings {section} content does not stretch across the right viewport.");
                    Require(Near(root.ColumnDefinitions[0].ActualWidth, size.Width < 1100 ? 168 : 200),
                        $"Settings navigation did not use its responsive width at {size.Width}px.");
                    foreach (var control in Descendants(sectionContent).OfType<Control>()
                        .Where(control => control.IsVisible && control.ActualWidth > 0
                            && control is ButtonBase or ComboBox or TextBox or PasswordBox))
                    {
                        var bounds = control.TransformToAncestor(sectionContent).TransformBounds(new Rect(control.RenderSize));
                        Require(bounds.Left >= -1 && bounds.Right <= sectionContent.ActualWidth + 1,
                            $"Settings {section} clips {control.GetType().Name} horizontally at {size.Width}px: {bounds}, content width {sectionContent.ActualWidth:F1}.");
                    }
                    if (section == SettingsSection.Download)
                        Require(!Descendants(sectionContent).OfType<TextBlock>().Any(text => text.Text == "功能状态"),
                            "The download section still contains the About section.");
                    if (section == SettingsSection.About)
                        Require(Descendants(sectionContent).OfType<TextBlock>().Single(text => text.Text == "加载器安装").ActualWidth >= 100,
                            "Long status descriptions squeezed the About label into a narrow column.");
                    if (section == SettingsSection.Java)
                    {
                        foreach (var radio in Descendants(sectionContent).OfType<RadioButton>())
                        {
                            var text = (StackPanel)radio.Content;
                            var right = text.TransformToAncestor(radio).Transform(new Point(text.ActualWidth, 0)).X;
                            Require(right <= radio.ActualWidth + 1,
                                $"Java label/path escapes its radio text column at {size.Width}px: right {right:F1}, available {radio.ActualWidth:F1}.");
                            Require(text.ActualWidth >= 120, $"Java text column is unreadably narrow at {size.Width}px ({text.ActualWidth:F1}px).");
                        }
                    }
                    var captureDirectory = Environment.GetEnvironmentVariable("CML_WINDOWCHECK_CAPTURE_DIR");
                    if (!string.IsNullOrWhiteSpace(captureDirectory))
                    {
                        Directory.CreateDirectory(captureDirectory);
                        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(window);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using (var file = File.Create(Path.Combine(captureDirectory, $"settings-{(int)size.Width}-{section}.png"))) encoder.Save(file);
                        if (viewer.ScrollableHeight > 0)
                        {
                            viewer.ScrollToEnd();
                            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                            var bottom = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                            bottom.Render(window);
                            var bottomEncoder = new PngBitmapEncoder();
                            bottomEncoder.Frames.Add(BitmapFrame.Create(bottom));
                            using var file = File.Create(Path.Combine(captureDirectory, $"settings-{(int)size.Width}-{section}-bottom.png"));
                            bottomEncoder.Save(file);
                        }
                    }
                }
            }
        }
        finally
        {
            entriesField.SetValue(manager, originalEntries);
            window.Width = originalSize.Width;
            window.Height = originalSize.Height;
            window.WindowState = originalState;
            if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, true);
        }
    }

    private static async Task CheckSettingsAnchorsAndStatesAsync(MainWindow window)
    {
        var pageHost = window.FindName("PageHost") as ContentControl
            ?? throw new InvalidOperationException("Cannot find the main page host.");
        var scanStarted = typeof(MainWindow).GetField("_javaInitialScanStarted", BindingFlags.Instance | BindingFlags.NonPublic)!;
        scanStarted.SetValue(window, true);
        var vsCodeScanStarted = typeof(MainWindow).GetField("_vsCodeInitialScanStarted", BindingFlags.Instance | BindingFlags.NonPublic)!;
        vsCodeScanStarted.SetValue(window, true);
        var builder = typeof(MainWindow).GetMethod("BuildSettingsPage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the settings page builder.");
        pageHost.Content = (UIElement)builder.Invoke(window, null)!;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);

        var sections = new[] { "General", "Appearance", "Java", "Download", "Launcher", "About" };
        var labels = new[] { "通用", "外观", "Java", "下载", "启动器", "关于" };
        foreach (var (sectionName, label) in sections.Zip(labels))
        {
            var section = Enum.Parse<SettingsSection>(sectionName);
            var button = Descendants(pageHost).OfType<Button>().SingleOrDefault(item => item.Tag is SettingsSection value && value == section)
                ?? throw new InvalidOperationException($"Missing settings anchor: {label}.");
            Require(button.Height == 36 && button.Background is not null && button.Focusable
                && AutomationProperties.GetName(button) == label,
                $"Settings anchor {label} misses its fixed height, hit target, or accessible name.");
            Click(button);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(Equals(button.Tag, section), $"Settings anchor {label} changed its section identity.");
            var expectedContent = section switch
            {
                SettingsSection.General => "Visual Studio Code",
                SettingsSection.Launcher => "默认版本隔离",
                SettingsSection.Appearance => "窗口材质",
                SettingsSection.Java => "已发现",
                SettingsSection.Download => "文件下载源",
                SettingsSection.About => "非官方产品",
                _ => string.Empty
            };
            if (section == SettingsSection.General)
            {
                var autoDetectButton = Descendants(pageHost).OfType<Button>()
                    .SingleOrDefault(item => AutomationProperties.GetName(item) == "自动检测 VS Code")
                    ?? throw new InvalidOperationException("General settings section is missing the VS Code auto-detect button.");
                var manualButton = Descendants(pageHost).OfType<Button>()
                    .SingleOrDefault(item => AutomationProperties.GetName(item) == "手动指定 VS Code 路径")
                    ?? throw new InvalidOperationException("General settings section is missing the VS Code manual browse button.");
                Require(manualButton.IsVisible && autoDetectButton.IsVisible,
                    "VS Code action buttons in General settings are not visible.");
                Click(autoDetectButton);
                var deadline = DateTime.UtcNow.AddSeconds(10);
                var vsCodeLocator = ((App)Application.Current).VsCodeLocator;
                var vsCodeInProgressField = typeof(MainWindow).GetField("_vsCodeScanInProgress", BindingFlags.Instance | BindingFlags.NonPublic)!;
                while ((vsCodeLocator.IsScanning || (bool)vsCodeInProgressField.GetValue(window)! || vsCodeLocator.GetSnapshot().LastCheckedUtc is null) && DateTime.UtcNow < deadline)
                {
                    await Task.Delay(100);
                }
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Require(vsCodeLocator.GetSnapshot().LastCheckedUtc is not null,
                    "Clicking the VS Code auto-detect button did not complete detection.");
                Console.WriteLine($"VS Code detected: {vsCodeLocator.GetSnapshot().Active?.ExecutablePath ?? "<none>"} ({vsCodeLocator.GetSnapshot().Active?.SourceDisplayName ?? "未检测到"}).");
                var refreshedAutoDetect = Descendants(pageHost).OfType<Button>()
                    .Single(item => AutomationProperties.GetName(item) == "自动检测 VS Code");
                Require(refreshedAutoDetect.IsEnabled, "VS Code auto-detect button remained disabled after detection completed.");
            }
            if (section == SettingsSection.Java)
            {
                Require(Descendants(pageHost).OfType<TextBlock>().Any(text => text.Text.Contains("全局：", StringComparison.Ordinal)),
                    "The Java anchor did not render the Java summary.");
            }
            else
            {
                Require(Descendants(pageHost).OfType<TextBlock>().Any(text => text.Text.Contains(expectedContent, StringComparison.Ordinal)),
                    $"The {label} anchor did not render its assigned content.");
            }
            var settingsScrollers = Descendants(pageHost).OfType<ScrollViewer>()
                .Where(viewer => ReferenceEquals(viewer.Style, Application.Current.FindResource("ChocoPageScrollViewer"))).ToArray();
            Require(settingsScrollers.Length == 1,
                $"The settings anchor {label} did not keep exactly one right-side page scroller (found {settingsScrollers.Length}).");
        }

        var settingsScroll = Descendants(pageHost).OfType<ScrollViewer>()
            .Single(viewer => ReferenceEquals(viewer.Style, Application.Current.FindResource("ChocoPageScrollViewer")));
        var settingsContent = settingsScroll.Content as ContentControl
            ?? throw new InvalidOperationException("The right settings scroll viewer lost its content host.");
        var longSection = new StackPanel();
        for (var index = 0; index < 12; index++) longSection.Children.Add(new Border { Height = 100 });
        settingsContent.Content = longSection;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        settingsScroll.ScrollToEnd();
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        Require(settingsScroll.VerticalOffset > 0, "The settings scroll reset fixture did not create a scrollable section.");
        var launcherAnchor = Descendants(pageHost).OfType<Button>().Single(item => item.Tag is SettingsSection value && value == SettingsSection.Launcher);
        Click(launcherAnchor);
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        Require(settingsScroll.VerticalOffset == 0, "Selecting a settings anchor did not reset the right-side scroll position.");

        var errorBuilder = typeof(MainWindow).GetMethod("BuildInstanceLoadErrorPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var errorPage = (ScrollViewer)errorBuilder.Invoke(window, ["fixture error"])!;
        var errorContent = (StackPanel)errorPage.Content;
        var errorBanner = errorContent.Children.OfType<Border>().FirstOrDefault(border => border.BorderThickness.Left == 3 && border.Child is Grid);
        Require(errorBanner?.Child is Grid errorGrid && errorGrid.Children.OfType<Button>().Any(button => button.Content as string == "重试"),
            "The instance error state does not expose a danger banner with a retry action.");

        var loadingBuilder = typeof(MainWindow).GetMethod("BuildInstanceLoadingPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var parameters = new object?[] { null };
        var loadingPage = (UIElement)loadingBuilder.Invoke(window, parameters)!;
        Require(parameters[0] is StackPanel { Visibility: Visibility.Collapsed, Children.Count: 3 } skeletons
            && skeletons.Children.OfType<Border>().All(row => row.HasAnimatedProperties),
            "The instance loading state does not have three delayed, animated skeleton rows.");

        var toast = window.FindName("Toast") as Border ?? throw new InvalidOperationException("Toast control not found.");
        var toastMethod = typeof(MainWindow).GetMethod("ShowToast", BindingFlags.Instance | BindingFlags.NonPublic)!;
        toastMethod.Invoke(window, ["toast danger", BannerTone.Danger]);
        Require(toast.BorderBrush == Application.Current.FindResource("BrushDanger") && toast.Visibility == Visibility.Visible,
            "Danger toast did not display the semantic danger color.");
        var close = Descendants(toast).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "关闭提示");
        Click(close);
        Require(toast.Visibility == Visibility.Collapsed, "Toast close button did not dismiss the toast.");
        _ = loadingPage;
    }

    private static async Task CheckAppearanceSwitchingAsync(MainWindow window)
    {
        var applyMethod = typeof(MainWindow).GetMethod("ApplyAppearanceCore", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find ApplyAppearanceCore.");
        var activeField = typeof(MainWindow).GetField("_activeAppearance", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find _activeAppearance.");
        var original = ((AppearanceSettings)activeField.GetValue(window)!).Clone();
        var handle = new WindowInteropHelper(window).Handle;
        try
        {
            var requiredKeys = new[]
            {
                "BrushCream50", "BrushCanvasOverlay", "BrushCardBorder", "BrushHeroBorder",
                "BrushPopupSurface", "BrushTextPrimary", "BrushTextSecondary", "BrushOrange700",
                "BrushDangerFill", "BrushCaptionForeground", "SidebarGradient", "HeroGradient"
            };
            var matrix = new[]
            {
                (LauncherThemeMode.Light, SurfaceMaterial.Acrylic),
                (LauncherThemeMode.Dark, SurfaceMaterial.Acrylic),
                (LauncherThemeMode.Dark, SurfaceMaterial.Mica),
                (LauncherThemeMode.Light, SurfaceMaterial.Mica),
                (LauncherThemeMode.Dark, SurfaceMaterial.Solid),
                (LauncherThemeMode.Light, SurfaceMaterial.Solid)
            };
            foreach (var (theme, material) in matrix)
            {
                var next = new AppearanceSettings { Theme = theme, Material = material, GlassOpacity = 0.78, ShowAmbientGlow = true };
                applyMethod.Invoke(window, [next, false, false]);
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Require(!window.AllowsTransparency, $"AllowsTransparency became true under {theme}/{material}.");
                var styles = GetWindowLong(handle, GwlStyle);
                Require((styles & NativeFrameStyles) == NativeFrameStyles,
                    $"Native frame styles dropped under {theme}/{material}: 0x{styles:X8}.");
                foreach (var key in requiredKeys)
                {
                    Require(Application.Current.TryFindResource(key) is Brush,
                        $"Missing brush token '{key}' under {theme}/{material}.");
                }
            }

            var toggleButton = window.FindName("ThemeToggleButton") as Button
                ?? throw new InvalidOperationException("ThemeToggleButton was not found in MainWindow.");
            var beforeDark = ThemeManager.Current.IsDark;
            Click(toggleButton);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(ThemeManager.Current.IsDark != beforeDark, "ThemeToggleButton did not flip light/dark theme.");
        }
        finally
        {
            applyMethod.Invoke(window, [original, false, false]);
            await ((App)Application.Current).Settings.SaveAppearanceAsync(original);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        }
    }

    private static async Task Check35ContractsAsync(MainWindow window)
    {
        await CheckDefaultFolderAsync(window);
        await CheckAllBundledIconsAsync();
        CheckInstallHeroAssets(window);
    }

    private static async Task CheckDefaultFolderAsync(MainWindow window)
    {
        var catalog = ((App)Application.Current).InstanceCatalog;
        var defaultFolder = await catalog.EnsureDefaultGameFolderAsync();
        Require(defaultFolder.DisplayName == InstanceCatalog.DefaultGameFolderDisplayName,
            $"Default source label was {defaultFolder.DisplayName}.");
        Require(defaultFolder.Path == LauncherPaths.DefaultGameFolderPath,
            $"Default source path was {defaultFolder.Path}; expected {LauncherPaths.DefaultGameFolderPath}.");
        Require(catalog.GetGameFolders().First().Id == defaultFolder.Id, "Default source was not pinned first.");

        var testFolderPath = Path.Combine(Path.GetTempPath(), "CmlWindowCheckSource", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testFolderPath);
        try
        {
            var testFolder = await catalog.EnsureGameFolderAsync(testFolderPath);
            var folders = catalog.GetGameFolders();
            Require(folders[0].Id == defaultFolder.Id && folders.Any(folder => folder.Id == testFolder.Id),
                "Default source did not stay first after another source was added.");
            var renameBlocked = false;
            try { await catalog.RenameFolderAsync(defaultFolder.Id, "custom"); }
            catch (InvalidOperationException) { renameBlocked = true; }
            Require(renameBlocked, "Default source rename was not blocked by the service.");
            var removeBlocked = false;
            try { await catalog.RemoveFolderAsync(defaultFolder.Id); }
            catch (InvalidOperationException) { removeBlocked = true; }
            Require(removeBlocked, "Default source removal was not blocked by the service.");

            var builder = typeof(MainWindow).GetMethod("BuildInstanceLibraryPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var instances = await catalog.LoadAsync();
            var pageHost = (ContentControl)window.FindName("PageHost");
            pageHost.Content = (UIElement)builder.Invoke(window, [instances])!;
            window.UpdateLayout();
            var defaultButton = Descendants(pageHost).OfType<Button>().Single(button =>
                button.ToolTip as string == LauncherPaths.DefaultGameFolderPath);
            var headers = defaultButton.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray();
            Require(!headers.Contains("重命名来源") && !headers.Contains("移出实例库"),
                "Default source context menu still exposes rename/removal.");
            Require(headers.Contains("重新扫描") && headers.Contains("在资源管理器中打开"),
                "Default source context menu is missing scan/open actions.");
        }
        finally
        {
            await catalog.RemoveFolderAsync(catalog.GetGameFolders().Single(folder => folder.Path == testFolderPath).Id);
            if (Directory.Exists(testFolderPath)) Directory.Delete(testFolderPath, recursive: true);
        }
    }

    private static async Task CheckAllBundledIconsAsync()
    {
        var dimensions = new Dictionary<string, (int Width, int Height)>(StringComparer.Ordinal)
        {
            ["Grass.png"] = (64, 64), ["CommandBlock.png"] = (64, 64), ["CobbleStone.png"] = (64, 64), ["GoldBlock.png"] = (64, 64),
            ["Anvil.png"] = (64, 64), ["NeoForge.png"] = (64, 64), ["Fabric.png"] = (48, 48), ["GrassPath.png"] = (64, 64), ["Egg.png"] = (48, 48)
        };
        foreach (var (name, expected) in dimensions)
        {
            var uri = new Uri($"pack://application:,,,/ChocoMochaLauncher;component/Assets/Blocks/{name}", UriKind.Absolute);
            var resource = Application.GetResourceStream(uri)?.Stream ?? throw new InvalidOperationException($"Missing bundled block icon: {name}.");
            using (resource)
            {
                var frame = BitmapDecoder.Create(resource, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                Require(frame.PixelWidth == expected.Width && frame.PixelHeight == expected.Height,
                    $"Block icon {name} was {frame.PixelWidth}x{frame.PixelHeight}, expected {expected.Width}x{expected.Height}.");
                var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
                var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                converted.CopyPixels(pixels, frame.PixelWidth * 4, 0);
                Require(Enumerable.Range(0, pixels.Length / 4).Any(index => pixels[index * 4 + 3] > 0),
                    $"Block icon {name} has no visible pixels.");
            }
        }
        Require(InstanceIconAssets.AssetForLoader("forge") == "Anvil.png", "Forge icon mapping is incorrect.");
        Require(InstanceIconAssets.AssetForLoader("neoforge") == "NeoForge.png", "NeoForge icon mapping is incorrect.");
        Require(InstanceIconAssets.AssetForLoader("quilt") == "Fabric.png", "Quilt should reuse the Fabric icon.");
        Require(InstanceIconAssets.AssetForLoader("liteloader") == "Egg.png", "LiteLoader icon mapping is incorrect.");
        Require(InstanceIconAssets.AssetForLoader("optifine") == "GrassPath.png", "OptiFine icon mapping is incorrect.");
        await Task.CompletedTask;
    }

    private static void CheckInstallHeroAssets(MainWindow window)
    {
        var selection = typeof(MainWindow).GetField("_gameVersionInstallSelection", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var loader = typeof(MainWindow).GetField("_gameVersionInstallLoader", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var optiFine = typeof(MainWindow).GetField("_gameVersionInstallOptiFine", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var builder = typeof(MainWindow).GetMethod("BuildGameVersionInstallPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var version = new MinecraftVersionEntry("1.21.1", "release", DateTimeOffset.UtcNow, new Uri("https://example.invalid/version.json"), null, false);
        selection.SetValue(window, version);
        loader.SetValue(window, "NeoForge");
        optiFine.SetValue(window, false);
        var root = (UIElement)builder.Invoke(window, null)!;
        ((ContentControl)window.FindName("PageHost")).Content = root;
        window.UpdateLayout();
        Require(HeroAsset(root) == "NeoForge.png", $"NeoForge hero was {HeroAsset(root)}.");

        loader.SetValue(window, null);
        optiFine.SetValue(window, false);
        root = (UIElement)builder.Invoke(window, null)!;
        ((ContentControl)window.FindName("PageHost")).Content = root;
        window.UpdateLayout();
        Require(HeroAsset(root) == "Grass.png", $"Vanilla hero was {HeroAsset(root)}.");
        var checkbox = Descendants(root).OfType<CheckBox>().Single();
        checkbox.IsChecked = true;
        Require(HeroAsset(root) == "GrassPath.png", $"OptiFine toggle did not change the hero to GrassPath.png: {HeroAsset(root)}.");

        loader.SetValue(window, "Forge");
        optiFine.SetValue(window, true);
        root = (UIElement)builder.Invoke(window, null)!;
        ((ContentControl)window.FindName("PageHost")).Content = root;
        window.UpdateLayout();
        Require(HeroAsset(root) == "Anvil.png", $"Forge + OptiFine hero was {HeroAsset(root)}.");
    }

    private static string? HeroAsset(UIElement root)
    {
        var hero = Descendants(root).OfType<Image>().Single(image => image.Width == 48 && image.Height == 48);
        return (hero.Source as BitmapImage)?.UriSource?.Segments.LastOrDefault();
    }

    private static async Task CheckBlockIconsAsync()
    {
        var names = new[] { "Grass", "CommandBlock", "CobbleStone", "GoldBlock" };
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var uri = new Uri($"pack://application:,,,/ChocoMochaLauncher;component/Assets/Blocks/{name}.png", UriKind.Absolute);
            var resource = Application.GetResourceStream(uri)?.Stream
                ?? throw new InvalidOperationException($"Missing bundled block icon: {name}.");
            using (resource)
            {
                var frame = BitmapDecoder.Create(resource, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                Require(frame.PixelWidth == 64 && frame.PixelHeight == 64, $"Block icon {name} is not 64x64.");
                var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
                converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
                var opaque = 0;
                for (var index = 3; index < pixels.Length; index += 4)
                    if (pixels[index] > 0) opaque++;
                Require(opaque > 1200, $"Block icon {name} has too few visible pixels ({opaque}).");
                hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
            }
        }
        Require(hashes.Count == names.Length, "Bundled block icons are not visually distinct.");
        await Task.CompletedTask;
    }

    private static void CheckStickyDownloadTabs(MainWindow window)
    {
        var pageHost = window.FindName("PageHost") as ContentControl
            ?? throw new InvalidOperationException("Cannot find the main page host.");
        var builder = typeof(MainWindow).GetMethod("BuildDownloadsPage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the download page builder.");
        var root = builder.Invoke(window, null) as Grid
            ?? throw new InvalidOperationException("Download page root is not a Grid.");
        pageHost.Content = root;
        window.UpdateLayout();
        Require(root.RowDefinitions.Count == 2, "Download page does not reserve a fixed tab row.");
        var tabs = root.Children.OfType<UniformGrid>().SingleOrDefault();
        var viewer = root.Children.OfType<ScrollViewer>().SingleOrDefault();
        if (tabs is null || viewer is null)
            throw new InvalidOperationException("Download tabs and content are not separate root children.");
        Require(!Descendants(viewer).Contains(tabs), "Download tabs are still inside the scrolling content.");
    }

    private static void CheckVersionRowHitTarget(MainWindow window)
    {
        var builder = typeof(MainWindow).GetMethod("BuildGameVersionRow", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the game-version row builder.");
        var version = new MinecraftVersionEntry("1.21.1", "release", DateTimeOffset.UtcNow,
            new Uri("https://example.invalid/version.json"), null, false);
        var row = builder.Invoke(window, [version, false]) as Border
            ?? throw new InvalidOperationException("Game-version row is not wrapped by a hit-testable Border.");
        Require(row.Background is not null && row.Focusable, "Game-version row does not expose a hit-testable focusable surface.");
    }

    private static void CheckComboTemplateInvariant(MainWindow window)
    {
        var pageHost = window.FindName("PageHost") as ContentControl
            ?? throw new InvalidOperationException("Cannot find the main page host.");
        var builder = typeof(MainWindow).GetMethod("BuildSettingsPage", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find the settings page builder.");
        pageHost.Content = (UIElement)builder.Invoke(window, null)!;
        window.UpdateLayout();
        Require(!Descendants(pageHost).OfType<ComboBox>().Any(combo => combo.ItemTemplate is not null && !string.IsNullOrEmpty(combo.DisplayMemberPath)),
            "A ComboBox still sets DisplayMemberPath together with ItemTemplate.");
    }

    private static void CheckDownloadRenderGeneration(MainWindow window)
    {
        var generationField = typeof(MainWindow).GetField("_downloadTabRenderGeneration", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find download render generation state.");
        var activeTabField = typeof(MainWindow).GetField("_downloadActiveTab", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find active download tab state.");
        var guard = typeof(MainWindow).GetMethod("IsCurrentDownloadRender", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Cannot find download render guard.");
        generationField.SetValue(window, 7);
        activeTabField.SetValue(window, "模组");
        Require((bool)guard.Invoke(window, [7, "模组"])!, "Current download render was rejected.");
        Require(!(bool)guard.Invoke(window, [6, "整合包"])!, "Stale download render was accepted.");
    }

    /// <summary>
    /// 离屏布局检查：社区结果行的文字必须收缩到 Star 列宽，而不是按整段文本撑宽。
    /// 撑宽会把结果卡片推出视口，右侧被裁、左侧 50px 图标被挤出可见区（用户反馈「模组图片只显示一半」）。
    /// </summary>
    private static async Task CheckLaunchAndAccountsUiAsync(MainWindow window)
    {
        var app = (App)Application.Current;
        var pageHost = (ContentControl)window.FindName("PageHost");
        var originalSize = new Size(window.Width, window.Height);
        var originalState = window.WindowState;
        var createdId = (string?)null;
        var msCreatedId = (string?)null;
        try
        {
            SystemCommands.RestoreWindow(window);
            window.Width = 1024;
            window.Height = 640;
            await SettleAsync(window);

            // Accounts page renders offline creation form + Microsoft OAuth card without horizontal overflow.
            var buildAccounts = typeof(MainWindow).GetMethod("BuildAccountsPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var accPage = (ScrollViewer)buildAccounts.Invoke(window, null)!;
            pageHost.Content = accPage;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(accPage.ExtentWidth <= accPage.ViewportWidth + 1,
                $"Accounts page overflows horizontally at 1024px: {accPage.ExtentWidth:F1} > {accPage.ViewportWidth:F1}.");
            var accTexts = Descendants(accPage).OfType<TextBlock>().Select(t => t.Text).ToList();
            Require(accTexts.Any(t => t.Contains("添加离线账户", StringComparison.Ordinal)),
                "Accounts page is missing offline account creation section.");
            Require(accTexts.Any(t => t.Contains("b54ceced-a716-4a8e-8005-e8a3e862de0f", StringComparison.Ordinal)),
                "Accounts page is missing configured Microsoft Application ID.");
            Require(Descendants(accPage).OfType<Button>().Any(b => (b.Content as string)?.Contains("登录 / 测试链路", StringComparison.Ordinal) == true && b.IsEnabled),
                "Accounts page Microsoft OAuth login/test button is missing or disabled.");

            // Adding a Microsoft account row also renders cleanly without horizontal overflow at 1024px.
            var msAdded = await app.Accounts.AddOrUpdateMicrosoftAccountAsync(
                new MicrosoftMinecraftProfile("1122334455664777888899aabbccddee", "WindowCheckMsa"),
                new MicrosoftTokenResult("dummy-ms", "dummy-refresh", 3600),
                "dummy-mc",
                DateTimeOffset.UtcNow.AddHours(1),
                setActive: false);
            msCreatedId = msAdded.Id;
            var accPageWithMs = (ScrollViewer)buildAccounts.Invoke(window, null)!;
            pageHost.Content = accPageWithMs;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(accPageWithMs.ExtentWidth <= accPageWithMs.ViewportWidth + 1,
                $"Accounts page with Microsoft account overflows horizontally at 1024px: {accPageWithMs.ExtentWidth:F1} > {accPageWithMs.ViewportWidth:F1}.");
            await app.Accounts.RemoveAccountAsync(msAdded.Id);
            msCreatedId = null;

            // Adding an offline account updates both sidebar card and header avatar, removing restores defaults.
            var updateSidebar = typeof(MainWindow).GetMethod("UpdateSidebarAccountUi", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var added = await app.Accounts.AddOfflineAccountAsync("WindowCheckUser");
            createdId = added.Id;
            updateSidebar.Invoke(window, null);
            var sidebarBtn = (Button)window.FindName("SidebarAccountButton");
            var headerBtn = (Button)window.FindName("HeaderAccountButton");
            var headerAvatarText = (TextBlock)window.FindName("HeaderAvatarText");
            Require((sidebarBtn.ToolTip as string)?.Contains("WindowCheckUser", StringComparison.Ordinal) == true,
                "Sidebar account card did not reflect active offline account.");
            Require(headerAvatarText.Text == "W" && (headerBtn.ToolTip as string)?.Contains("WindowCheckUser", StringComparison.Ordinal) == true,
                "Header avatar did not sync with active offline account.");

            // GameLaunch page renders cleanly at 1024x640 (empty + active session layout).
            var buildLaunch = typeof(MainWindow).GetMethod("BuildGameLaunchPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var emptyLaunch = (FrameworkElement)buildLaunch.Invoke(window, null)!;
            pageHost.Content = emptyLaunch;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(Descendants(emptyLaunch).OfType<TextBlock>().Any(t => t.Text.Contains("还没有游戏启动会话", StringComparison.Ordinal)),
                "GameLaunch empty state text missing.");

            var dummySession = new GameLaunchSession("k", "测试实例 1.20.1", "1.20.1", Path.GetTempPath(), "WindowCheckUser");
            var sessionField = typeof(MainWindow).GetField("_activeLogSession", BindingFlags.Instance | BindingFlags.NonPublic)!;
            sessionField.SetValue(window, dummySession);
            var activeLaunch = (FrameworkElement)buildLaunch.Invoke(window, null)!;
            pageHost.Content = activeLaunch;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            foreach (var control in Descendants(activeLaunch).OfType<Control>()
                .Where(c => c.IsVisible && c.ActualWidth > 0 && c is ButtonBase))
            {
                var bounds = control.TransformToAncestor(activeLaunch).TransformBounds(new Rect(control.RenderSize));
                Require(bounds.Left >= -1 && bounds.Right <= activeLaunch.ActualWidth + 1,
                    $"GameLaunch page clips button horizontally at 1024px: {bounds} vs width {activeLaunch.ActualWidth:F1}.");
            }
            sessionField.SetValue(window, null);
        }
        finally
        {
            if (msCreatedId is not null)
            {
                await app.Accounts.RemoveAccountAsync(msCreatedId);
            }
            if (createdId is not null)
            {
                await app.Accounts.RemoveAccountAsync(createdId);
                typeof(MainWindow).GetMethod("UpdateSidebarAccountUi", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            }
            window.Width = originalSize.Width;
            window.Height = originalSize.Height;
            window.WindowState = originalState;
        }
    }

    private static async Task CheckMediumPriorityUiAsync(MainWindow window)
    {
        var pageHost = (ContentControl)window.FindName("PageHost");
        var originalSize = new Size(window.Width, window.Height);
        var originalState = window.WindowState;
        var tempRoot = Path.Combine(Path.GetTempPath(), "CmlWindowChecks", Guid.NewGuid().ToString("N"));
        var modsDir = Path.Combine(tempRoot, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(modsDir);
        await File.WriteAllTextAsync(Path.Combine(tempRoot, "versions", "1.20.1", "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        byte[] minimalZip = [0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        for (var i = 0; i < 120; i++)
            await File.WriteAllBytesAsync(Path.Combine(modsDir, $"demo-{i:000}.jar"), minimalZip);
        var synthetic = new MinecraftInstance(
            Guid.NewGuid(),
            "默认目录",
            "1.20.1",
            Path.Combine(tempRoot, "versions", "1.20.1"),
            "1.20.1",
            "1.20.1",
            "Fabric",
            "0.16.10",
            false,
            null,
            DateTimeOffset.UtcNow);

        try
        {
            SystemCommands.RestoreWindow(window);
            window.Width = 1024;
            window.Height = 640;
            await SettleAsync(window);

            // 1. Verify Quick Launch button exists on HomePage card and InstanceRows row without clipping
            var buildCard = typeof(MainWindow).GetMethod("BuildInstanceCard", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var card = (Border)buildCard.Invoke(window, [synthetic, 240.0])!;
            pageHost.Content = card;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var cardLaunchBtn = Descendants(card).OfType<Button>().SingleOrDefault(b => AutomationProperties.GetName(b) == "启动 1.20.1")
                ?? throw new InvalidOperationException("Home instance card is missing the quick launch button.");
            Require(cardLaunchBtn.IsEnabled && cardLaunchBtn.IsVisible, "Home card quick launch button should be enabled and visible.");

            var buildRow = typeof(MainWindow).GetMethod("BuildInstanceRow", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var row = (Border)buildRow.Invoke(window, [synthetic, new Action(() => { })])!;
            pageHost.Content = row;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var rowLaunchBtn = Descendants(row).OfType<Button>().SingleOrDefault(b => AutomationProperties.GetName(b) == "启动 1.20.1")
                ?? throw new InvalidOperationException("Instance row is missing the quick launch button.");
            Require(rowLaunchBtn.IsEnabled && rowLaunchBtn.IsVisible, "Instance row quick launch button should be enabled and visible.");

            // 2. Verify InstanceDetailsPage includes the 资源管理 tab, stretches to fill height, enforces MinThumbLength >= 36, and has no horizontal overflow at 1024px
            var buildDetails = typeof(MainWindow).GetMethod("BuildInstanceDetailsPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var detailsRoot = (FrameworkElement)buildDetails.Invoke(window, [synthetic])!;
            pageHost.Content = detailsRoot;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var tabControl = Descendants(detailsRoot).OfType<TabControl>().SingleOrDefault()
                ?? throw new InvalidOperationException("InstanceDetailsPage is missing its TabControl.");
            var resourceTab = tabControl.Items.OfType<TabItem>().SingleOrDefault(t => Equals(t.Header, "资源管理"))
                ?? throw new InvalidOperationException("InstanceDetailsPage is missing the 资源管理 tab.");
            tabControl.SelectedItem = resourceTab;
            await SettleAsync(window);
            var listBox = Descendants(detailsRoot).OfType<ListBox>().FirstOrDefault(lb => AutomationProperties.GetName(lb) == "实例资源列表")
                ?? throw new InvalidOperationException("InstanceDetailsPage 资源管理 tab did not render its virtualized resource ListBox.");
            var listScroller = Descendants(listBox).OfType<ScrollViewer>().FirstOrDefault()
                ?? throw new InvalidOperationException("Resource ListBox internal ScrollViewer was not found.");
            Require(listScroller.ExtentWidth <= listScroller.ViewportWidth + 1,
                $"InstanceDetailsPage 资源管理 tab overflows horizontally at 1024px: {listScroller.ExtentWidth:F1} > {listScroller.ViewportWidth:F1}.");
            var verticalScrollBar = Descendants(listScroller).OfType<ScrollBar>().FirstOrDefault(sb => sb.Orientation == Orientation.Vertical && sb.IsVisible)
                ?? throw new InvalidOperationException("Expected visible vertical ScrollBar for 120 mods.");
            var track = Descendants(verticalScrollBar).OfType<ChocoTrack>().SingleOrDefault()
                ?? throw new InvalidOperationException("ScrollBar did not use ChocoTrack.");
            Require(track.Thumb is not null && track.Thumb.IsVisible && track.Thumb.ActualHeight >= 35.5,
                $"ScrollBar Thumb invalid (vis={track.Thumb?.IsVisible}, h={track.Thumb?.ActualHeight:F1}); expected visible >= 36px minimum length.");
            var sbVisual = new DrawingVisual();
            using (var dc = sbVisual.RenderOpen())
            {
                dc.DrawRectangle(new VisualBrush(verticalScrollBar), null, new Rect(0, 0, verticalScrollBar.ActualWidth, verticalScrollBar.ActualHeight));
            }
            var sbBitmap = new RenderTargetBitmap(
                Math.Max(1, (int)Math.Ceiling(verticalScrollBar.ActualWidth)),
                Math.Max(1, (int)Math.Ceiling(verticalScrollBar.ActualHeight)),
                96, 96, PixelFormats.Pbgra32);
            sbBitmap.Render(sbVisual);
            var sbPixels = new byte[sbBitmap.PixelWidth * sbBitmap.PixelHeight * 4];
            sbBitmap.CopyPixels(sbPixels, sbBitmap.PixelWidth * 4, 0);
            var visibleThumbPixels = 0;
            for (var p = 3; p < sbPixels.Length; p += 4)
                if (sbPixels[p] > 0) visibleThumbPixels++;
            Require(visibleThumbPixels > 50,
                $"ScrollBar Thumb drew only {visibleThumbPixels} non-transparent pixels; thumb is invisible.");
            Require(Descendants(detailsRoot).OfType<TextBox>().Any(tb => AutomationProperties.GetName(tb) == "搜索实例资源"),
                "InstanceDetailsPage 资源管理 tab is missing the resource search box.");

            // Verify quick-action icons on Overview tab are distinct (no duplicate Path geometries)
            tabControl.SelectedIndex = 0;
            await SettleAsync(window);
            var quickGeometries = Descendants(detailsRoot).OfType<Button>()
                .Where(b => ReferenceEquals(b.Style, Application.Current.FindResource("QuickActionButton")))
                .Select(b => Descendants(b).OfType<System.Windows.Shapes.Path>().FirstOrDefault()?.Data?.ToString() ?? string.Empty)
                .ToArray();
            Require(quickGeometries.Length >= 10 && quickGeometries.Distinct(StringComparer.Ordinal).Count() == quickGeometries.Length,
                $"QuickAction buttons contain duplicate or missing icon geometries ({quickGeometries.Distinct().Count()}/{quickGeometries.Length}).");

            // 3. Verify Launcher Settings section exposes all configured controls
            var buildSettings = typeof(MainWindow).GetMethod("BuildSettingsPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
            pageHost.Content = (UIElement)buildSettings.Invoke(window, null)!;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var launcherAnchor = Descendants(pageHost).OfType<Button>().Single(b => b.Tag is SettingsSection s && s == SettingsSection.Launcher);
            Click(launcherAnchor);
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Require(Descendants(pageHost).OfType<ComboBox>().Count() == 4,
                $"Launcher settings should have 4 ComboBoxes, found {Descendants(pageHost).OfType<ComboBox>().Count()}.");
            Require(Descendants(pageHost).OfType<TextBox>().Any(tb => AutomationProperties.GetName(tb) == "默认分配内存 MB"),
                "Launcher settings is missing the custom default memory input.");
            Require(Descendants(pageHost).OfType<CheckBox>().Any(cb => AutomationProperties.GetName(cb) == "退出前确认未完成任务"),
                "Launcher settings is missing the confirm-exit checkbox.");
        }
        finally
        {
            window.Width = originalSize.Width;
            window.Height = originalSize.Height;
            window.WindowState = originalState;
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task CheckOffscreenLayoutAsync()
    {
        var text = new TextBlock
        {
            Text = "ClothConfigApiFabricForgeNeoForgeCommunityResourceLongProductNameWithoutAnyBreakOpportunity",
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        // 单行结果行：VerticalAlignment=Center 且 Height 固定，模拟社区资源行里的标题/简介。
        text.VerticalAlignment = VerticalAlignment.Center;
        var host = new Border { Width = 600, Height = 63, Child = row };
        host.Measure(new Size(600, 63));
        host.Arrange(new Rect(0, 0, 600, 63));
        host.UpdateLayout();
        Require(text.ActualWidth < 600, $"Result title occupied {text.ActualWidth:F1}px; expected the 542px star column.");
        await Task.CompletedTask;
    }

    private static async Task CheckCommunityRowIconInsideViewport(MainWindow window)
    {
        var pageHost = window.FindName("PageHost") as ContentControl
            ?? throw new InvalidOperationException("Cannot find the main page host.");
        var pageBuilder = typeof(MainWindow).GetMethod("BuildDownloadsPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var rowBuilder = typeof(MainWindow).GetMethod("BuildCommunityProjectRow", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var resultsField = typeof(MainWindow).GetField("_downloadResults", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var root = (Grid)pageBuilder.Invoke(window, null)!;
        pageHost.Content = root;
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var results = (Panel)resultsField.GetValue(window)!;
        results.Children.Clear();

        // 故意把标题写成很长的中文名加不可断词的长 token，模拟真实社区资源名把结果卡片撑宽的情形。
        var project = new CommunityProjectCard(
            "window-check-row", CommunityResourceType.Mod,
            "ClothConfigApiFabricForgeNeoForgeCommunityResourceLongProductNameWithoutAnyBreakOpportunity",
            "超长的中文模组名称用来测试结果行布局是否会把图标挤出可视区域",
            "Config Screen API for Minecraft",
            "https://cdn.modrinth.com/data/example/icon.png",
            "example", ["支持库"], ["fabric", "neoforge"], ["1.20.1"], 569_000_000, DateTimeOffset.UtcNow,
            CommunitySource.All,
            new Dictionary<CommunitySource, string> { [CommunitySource.CurseForge] = "9", [CommunitySource.Modrinth] = "9" },
            new Dictionary<CommunitySource, string> { [CommunitySource.CurseForge] = "cloth-config", [CommunitySource.Modrinth] = "cloth-config" });
        for (var index = 0; index < 6; index++) results.Children.Add((UIElement)rowBuilder.Invoke(window, [project])!);
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        var viewer = Descendants(root).OfType<ScrollViewer>().FirstOrDefault()
            ?? throw new InvalidOperationException("Download results are not hosted by a ScrollViewer.");
        Require(viewer.ExtentWidth <= viewer.ViewportWidth + 1,
            $"Download result cards overflow horizontally: extent {viewer.ExtentWidth:F1}px vs viewport {viewer.ViewportWidth:F1}px.");

        // 每行图标由一个 50×50 的 Grid 承载（PixelMark 占位 + 真实社区图标），检查四个边缘都在视口内。
        var iconSlots = Descendants(viewer).OfType<Grid>()
            .Where(element => Near(element.ActualWidth, 50) && Near(element.ActualHeight, 50)
                && element.Children.OfType<Image>().Any(image => Near(image.Width, 50)))
            .ToArray();
        Require(iconSlots.Length == 6, $"Expected 6 community row icon slots, found {iconSlots.Length}.");
        foreach (var slot in iconSlots)
        {
            var border = slot.Parent as Border ?? throw new InvalidOperationException("Community icon slot has no border host.");
            Require(Grid.GetRowSpan(border) == 4,
                "Community row icon must span all four content rows; otherwise the 50px icon is clipped by the 16px title row.");
        }
        var viewerLeft = viewer.PointToScreen(new Point(0, 0)).X;
        var viewerRight = viewer.PointToScreen(new Point(viewer.ViewportWidth, 0)).X;
        foreach (var slot in iconSlots)
        {
            var left = slot.PointToScreen(new Point(0, 0)).X;
            var right = slot.PointToScreen(new Point(slot.ActualWidth, 0)).X;
            Require(left >= viewerLeft - 1 && right <= viewerRight + 1,
                $"Community row icon is clipped by the results viewport: icon {left:F1}-{right:F1}px, viewport {viewerLeft:F1}-{viewerRight:F1}px.");
        }
        results.Children.Clear();
    }

    private static void CheckAccountWorkArea(Window window, FrameworkElement account)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(handle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        Require(GetMonitorInfo(monitor, ref info), "Cannot read current monitor work area.");
        var topLeft = account.PointToScreen(new Point(0, 0));
        var bottomRight = account.PointToScreen(new Point(account.ActualWidth, account.ActualHeight));
        Require(topLeft.X >= info.Work.Left - 1 && topLeft.Y >= info.Work.Top - 1
            && bottomRight.X <= info.Work.Right + 1 && bottomRight.Y <= info.Work.Bottom + 1,
            $"Account screen bounds {topLeft}–{bottomRight} exceed work area {info.Work.Left},{info.Work.Top}–{info.Work.Right},{info.Work.Bottom}.");
        Console.WriteLine($"Account screen bottom: {bottomRight.Y:F1}px; work-area bottom: {info.Work.Bottom}px.");
    }

    private static void CheckAppIcon(Window window, IntPtr handle)
    {
        Require(window.Icon is not null, "MainWindow.Icon is not configured.");
        var iconUri = new Uri("pack://application:,,,/ChocoMochaLauncher;component/Assets/AppIcon.ico", UriKind.Absolute);
        var streamInfo = Application.GetResourceStream(iconUri)
            ?? throw new InvalidOperationException("Bundled application icon resource Assets/AppIcon.ico is missing.");
        using var stream = streamInfo.Stream;
        var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frameSizes = decoder.Frames
            .Select(frame => (frame.PixelWidth, frame.PixelHeight))
            .ToHashSet();
        int[] requiredSizes = [16, 24, 32, 48, 64, 128, 256];
        foreach (var size in requiredSizes)
        {
            Require(frameSizes.Contains((size, size)),
                $"Assets/AppIcon.ico is missing required {size}x{size} frame.");
        }

        // Verify the icon has opaque interior pixels and transparent outer corner pixels.
        var largest = decoder.Frames.OrderByDescending(frame => frame.PixelWidth).First();
        var stride = largest.PixelWidth * 4;
        var pixels = new byte[stride * largest.PixelHeight];
        var converted = new FormatConvertedBitmap(largest, PixelFormats.Bgra32, null, 0);
        converted.CopyPixels(pixels, stride, 0);
        Require(pixels[3] == 0, "Top-left corner of 256x256 AppIcon.ico should be transparent outside the rounded tile.");
        var centerOffset = (largest.PixelHeight / 2) * stride + (largest.PixelWidth / 2) * 4;
        Require(pixels[centerOffset + 3] == 255, "Center pixel of 256x256 AppIcon.ico should be opaque.");

        // Also validate one DIB-encoded small frame (32x32) decodes with valid alpha.
        var smallFrame = decoder.Frames.First(frame => frame.PixelWidth == 32 && frame.PixelHeight == 32);
        var smallStride = 32 * 4;
        var smallPixels = new byte[smallStride * 32];
        new FormatConvertedBitmap(smallFrame, PixelFormats.Bgra32, null, 0).CopyPixels(smallPixels, smallStride, 0);
        Require(smallPixels[3] == 0 && smallPixels[(16 * smallStride) + (16 * 4) + 3] == 255,
            "32x32 DIB frame in AppIcon.ico failed alpha round-trip.");

        const int wmGetIcon = 0x007F;
        var smallHandle = SendMessage(handle, wmGetIcon, IntPtr.Zero, IntPtr.Zero);
        var bigHandle = SendMessage(handle, wmGetIcon, (IntPtr)1, IntPtr.Zero);
        Require(smallHandle != IntPtr.Zero && bigHandle != IntPtr.Zero,
            $"Native window icon handles were not assigned (small=0x{smallHandle:X}, big=0x{bigHandle:X}).");
    }

    private static void CheckMinimumTrackSize(Window window, IntPtr handle)
    {
        var buffer = Marshal.AllocHGlobal(Marshal.SizeOf<MinMaxInfo>());
        try
        {
            Marshal.StructureToPtr(new MinMaxInfo(), buffer, false);
            SendMessage(handle, 0x0024, IntPtr.Zero, buffer);
            var limits = Marshal.PtrToStructure<MinMaxInfo>(buffer);
            var dpi = VisualTreeHelper.GetDpi(window);
            Require(limits.MinTrackSize.X >= Math.Ceiling(window.MinWidth * dpi.DpiScaleX)
                && limits.MinTrackSize.Y >= Math.Ceiling(window.MinHeight * dpi.DpiScaleY),
                $"Native minimum track size {limits.MinTrackSize.X}×{limits.MinTrackSize.Y} does not respect WPF minimum size.");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static async Task SettleAsync(Window window)
    {
        // Native commands are posted; allow command dispatch, native animation, then layout.
        await Task.Delay(400);
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    private static bool Near(double first, double second) => Math.Abs(first - second) <= 1;

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor; public NativeRect Work; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr handle, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
