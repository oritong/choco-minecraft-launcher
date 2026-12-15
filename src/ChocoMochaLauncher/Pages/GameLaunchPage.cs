using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private GameLaunchSession? _activeLogSession;
    private MinecraftInstance? _lastLaunchedInstance;
    private string _launchLogFilter = "全部";
    private bool _launchAutoScroll = true;
    private PageReturnState? _launchReturnState;
    private ObservableCollection<GameLogEntry>? _visibleLogItems;
    private ListBox? _launchLogList;
    private TextBlock? _launchStageTitle;
    private TextBlock? _launchStageSubtitle;
    private ProgressBar? _launchProgressBar;
    private Border? _launchStageBadgeHost;
    private Button? _launchStopButton;
    private Button? _launchRetryButton;
    private StackPanel? _launchDiagnosisHost;
    private StackPanel? _launchWarningsHost;
    private TextBlock? _launchMetaLine;
    private TextBlock? _launchLogCountText;
    private Button? _launchOpenCrashButton;

    private void InitializeLaunchIntegration()
    {
        _services.GameLauncher.SessionsChanged += OnLaunchSessionsChanged;
        _services.Accounts.Changed += OnAccountsChanged;
        Closed += (_, _) =>
        {
            _services.GameLauncher.SessionsChanged -= OnLaunchSessionsChanged;
            _services.Accounts.Changed -= OnAccountsChanged;
            DetachActiveLogSession();
        };
    }

    private void OnAccountsChanged() => Dispatcher.BeginInvoke(UpdateSidebarAccountUi);

    private void OnLaunchSessionsChanged()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_currentPage == LauncherPage.GameLaunch) RefreshGameLaunchHeaderUi();
        });
    }

    private bool ConfirmCloseWithActiveWork()
    {
        if (!_services.Settings.Launcher.ConfirmExitWithActiveWork)
            return true;

        var activeDownloads = _services.DownloadQueue.Tasks.Count(task => task.State is DownloadTaskState.Queued
            or DownloadTaskState.Resolving or DownloadTaskState.Downloading or DownloadTaskState.Verifying
            or DownloadTaskState.Extracting or DownloadTaskState.Installing or DownloadTaskState.Committing
            or DownloadTaskState.Paused);
        if (activeDownloads > 0 && !ShowChocoConfirm("下载仍在进行", $"还有 {activeDownloads} 个下载或安装任务正在运行。退出后它们会停止，临时下载文件会保留供下次重试。仍要退出吗？"))
            return false;

        var activeGames = _services.GameLauncher.ActiveSessionCount;
        if (activeGames > 0 && !ShowChocoConfirm("游戏正在运行", $"当前有 {activeGames} 个 Minecraft 实例正在启动或运行中。关闭启动器不会强制结束已打开的游戏窗口，仍要退出吗？"))
            return false;

        return true;
    }

    private async Task StartLaunchInstanceAsync(MinecraftInstance instance, bool enableDebugLogs = false)
    {
        try
        {
            if (instance.IsBroken)
            {
                ShowChocoMessage("无法启动损坏实例", instance.Error ?? "该实例的版本清单无法读取，请检查 versions 目录。");
                return;
            }

            if (_services.GameLauncher.IsInstanceRunning(instance.Key))
            {
                var running = _services.GameLauncher.GetLatestSession(instance.Key);
                if (running is not null)
                {
                    await OpenGameLaunchPageAsync(running, instance);
                    return;
                }
            }

            var auth = await ResolveOrPromptAuthAsync();
            if (auth is null) return;

            try { await _services.InstanceCatalog.SetCurrentInstanceAsync(instance); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException) { }

            var session = _services.GameLauncher.StartLaunch(instance, auth, enableDebugLogs);
            _lastLaunchedInstance = instance;
            switch (_services.Settings.Launcher.AfterLaunch)
            {
                case AfterLaunchBehavior.MinimizeLauncher:
                    ShowToast($"正在启动「{session.InstanceDisplayName}」，窗口将最小化…", BannerTone.Info);
                    await RefreshPageForLaunchStateChangeAsync(instance);
                    WindowState = WindowState.Minimized;
                    break;
                case AfterLaunchBehavior.KeepWindow:
                    ShowToast($"正在后台启动「{session.InstanceDisplayName}」…", BannerTone.Info);
                    await RefreshPageForLaunchStateChangeAsync(instance);
                    break;
                default:
                    ShowToast($"正在通过 HMCL 核心启动「{session.InstanceDisplayName}」…", BannerTone.Info);
                    await OpenGameLaunchPageAsync(session, instance);
                    break;
            }
        }
        catch (Exception exception)
        {
            ShowChocoMessage("启动失败", exception.Message);
        }
    }

    private async Task RefreshPageForLaunchStateChangeAsync(MinecraftInstance instance)
    {
        if (_currentPage is LauncherPage.Home or LauncherPage.Instances)
        {
            await NavigateAsync(_currentPage);
        }
        else if (_currentPage == LauncherPage.InstanceDetails
            && string.Equals(_instanceDetailKey, instance.Key, StringComparison.OrdinalIgnoreCase)
            && _instanceDetailTabIndex != 1)
        {
            PageHost.Content = BuildInstanceDetailsPage(instance);
        }
    }

    private async Task ExportInstanceLaunchScriptAsync(MinecraftInstance instance)
    {
        try
        {
            if (instance.IsBroken)
            {
                ShowChocoMessage("无法导出启动脚本", instance.Error ?? "该实例的版本清单无法读取。");
                return;
            }

            var auth = await ResolveOrPromptAuthAsync();
            if (auth is null) return;

            var invalid = Path.GetInvalidFileNameChars();
            var safeName = new string(instance.VersionFolderName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
            var saveDialog = new SaveFileDialog
            {
                Title = "导出 HMCL 启动脚本",
                Filter = "PowerShell 启动脚本 (*.ps1)|*.ps1|Windows 批处理脚本 (*.bat)|*.bat",
                FileName = $"launch-{safeName}.ps1",
                DefaultExt = ".ps1"
            };
            if (saveDialog.ShowDialog(this) != true) return;

            ShowToast("正在生成启动脚本…");
            await _services.GameLauncher.ExportLaunchScriptAsync(instance, auth, saveDialog.FileName);
            ShowToast($"启动脚本已导出：{Path.GetFileName(saveDialog.FileName)}", BannerTone.Success);
        }
        catch (Exception exception)
        {
            ShowChocoMessage("导出启动脚本失败", exception.Message);
        }
    }

    private async Task OpenGameLaunchPageAsync(GameLaunchSession? session = null, MinecraftInstance? instance = null)
    {
        if (_currentPage != LauncherPage.GameLaunch)
        {
            _launchReturnState = new PageReturnState(
                _currentPage,
                _instanceDetailKey,
                _downloadActiveTab,
                _instanceDetailTabIndex,
                _instanceLibraryScrollOffset,
                _gameVersionInstallSelection?.Id,
                _communityProjectDetailsKey);
        }

        if (instance is not null) _lastLaunchedInstance = instance;
        AttachActiveLogSession(session ?? _services.GameLauncher.GetLatestSession(instance?.Key));
        await NavigateAsync(LauncherPage.GameLaunch, clearDownloadTasksReturn: false);
    }

    private async Task ReturnFromGameLaunchAsync()
    {
        var back = _launchReturnState;
        _launchReturnState = null;
        if (back is null)
        {
            await NavigateAsync(LauncherPage.Home);
            return;
        }
        _instanceDetailKey = back.InstanceKey;
        _instanceDetailTabIndex = back.InstanceDetailTabIndex ?? 0;
        _instanceLibraryScrollOffset = back.ScrollOffset;
        await NavigateAsync(back.Page);
    }

    private void AttachActiveLogSession(GameLaunchSession? session)
    {
        if (ReferenceEquals(_activeLogSession, session)) return;
        DetachActiveLogSession();
        _activeLogSession = session;
        if (_activeLogSession is not null)
        {
            _activeLogSession.Updated += OnActiveSessionUpdated;
            _activeLogSession.LogAdded += OnActiveSessionLogAdded;
        }
    }

    private void DetachActiveLogSession()
    {
        if (_activeLogSession is null) return;
        _activeLogSession.Updated -= OnActiveSessionUpdated;
        _activeLogSession.LogAdded -= OnActiveSessionLogAdded;
        _activeLogSession = null;
    }

    private void OnActiveSessionUpdated(GameLaunchSession session)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_currentPage == LauncherPage.GameLaunch && ReferenceEquals(_activeLogSession, session))
                RefreshGameLaunchHeaderUi();
        });
    }

    private void OnActiveSessionLogAdded(GameLaunchSession session, GameLogEntry entry)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_currentPage != LauncherPage.GameLaunch || !ReferenceEquals(_activeLogSession, session) || _visibleLogItems is null)
                return;
            if (MatchesLogFilter(entry, _launchLogFilter))
            {
                if (_visibleLogItems.Count >= GameLaunchSession.MaxRetainedLogs)
                    _visibleLogItems.RemoveAt(0);
                _visibleLogItems.Add(entry);
                if (_launchAutoScroll && _launchLogList is not null && _visibleLogItems.Count > 0)
                    _launchLogList.ScrollIntoView(_visibleLogItems[^1]);
            }
            if (_launchLogCountText is not null)
                _launchLogCountText.Text = $"{_visibleLogItems.Count} 行";
        });
    }

    private UIElement BuildGameLaunchPage()
    {
        var session = _activeLogSession ?? _services.GameLauncher.GetLatestSession(null);
        AttachActiveLogSession(session);

        var root = new Grid { Margin = new Thickness(32, 24, 32, 24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Row 0: Header bar
        var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        header.Children.Add(ActionButton("← 返回", "SecondaryButton", async (_, _) => await ReturnFromGameLaunchAsync()));

        var titleStack = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var titleLine = new StackPanel { Orientation = Orientation.Horizontal };
        _launchStageTitle = TextSingle(session?.InstanceDisplayName ?? "尚无启动记录", 20, FontWeights.SemiBold, "BrushTextPrimary");
        titleLine.Children.Add(_launchStageTitle);
        _launchStageBadgeHost = new Border { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titleLine.Children.Add(_launchStageBadgeHost);
        titleStack.Children.Add(titleLine);
        _launchStageSubtitle = TextSingle(session?.StageMessage ?? "在首页或实例页点击「启动」后，这里会显示实时进度与日志。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0));
        titleStack.Children.Add(_launchStageSubtitle);
        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);

        var actionBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _launchStopButton = ActionButton("终止进程", "DangerButton", (_, _) =>
        {
            if (_activeLogSession is null) return;
            if (_activeLogSession.Stop()) ShowToast("已发送停止信号", BannerTone.Warning);
        }, new Thickness(0, 0, 8, 0));
        _launchRetryButton = ActionButton("重新启动", "PrimaryButton", async (_, _) =>
        {
            if (_lastLaunchedInstance is not null)
                await StartLaunchInstanceAsync(_lastLaunchedInstance);
        });
        actionBar.Children.Add(_launchStopButton);
        actionBar.Children.Add(_launchRetryButton);
        Grid.SetColumn(actionBar, 2);
        header.Children.Add(actionBar);
        root.Children.Add(header);

        if (session is null)
        {
            var empty = EmptyCard("还没有游戏启动会话", "先选择一个本地 Minecraft 实例并点击「启动」，Choco 会通过 HMCL 启动核心运行并记录日志。", "前往实例页", async (_, _) => await NavigateAsync(LauncherPage.Instances));
            Grid.SetRow(empty, 1);
            root.Children.Add(empty);
            return root;
        }

        // Row 1: Progress + metadata card
        var statusCardBody = new StackPanel();
        _launchProgressBar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100 };
        statusCardBody.Children.Add(_launchProgressBar);
        _launchMetaLine = TextSingle(string.Empty, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0));
        statusCardBody.Children.Add(_launchMetaLine);
        _launchWarningsHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        statusCardBody.Children.Add(_launchWarningsHost);
        _launchDiagnosisHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        statusCardBody.Children.Add(_launchDiagnosisHost);
        var statusCard = Card(statusCardBody, new Thickness(16), new Thickness(0, 0, 0, 12));
        Grid.SetRow(statusCard, 1);
        root.Children.Add(statusCard);

        // Row 2: Log filter & tools bar (responsive two-row fallback at narrow widths)
        var tools = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tabs = ChocoSegmentedTabs.Create(["全部", "信息", "警告", "错误"], _launchLogFilter, selected =>
        {
            _launchLogFilter = selected;
            RebuildVisibleLogs();
        });
        tools.Children.Add(tabs);

        _launchLogCountText = TextSingle("0 行", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(12, 0, 12, 0));
        _launchLogCountText.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_launchLogCountText, 1);
        tools.Children.Add(_launchLogCountText);

        var rightTools = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var autoScroll = new CheckBox { Content = "自动滚底", IsChecked = _launchAutoScroll, Foreground = (Brush)FindResource("BrushTextPrimary"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        autoScroll.Checked += (_, _) => _launchAutoScroll = true;
        autoScroll.Unchecked += (_, _) => _launchAutoScroll = false;
        rightTools.Children.Add(autoScroll);

        rightTools.Children.Add(ActionButton("复制命令", "SecondaryButton", (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_activeLogSession?.CommandLineRedacted)) { ShowToast("尚未生成启动命令"); return; }
            try { Clipboard.SetText(_activeLogSession.CommandLineRedacted); ShowToast("已复制脱敏启动命令"); }
            catch (Exception ex) { ShowToast($"复制失败：{ex.Message}", BannerTone.Danger); }
        }, new Thickness(0, 0, 8, 0)));

        rightTools.Children.Add(ActionButton("复制日志", "SecondaryButton", (_, _) =>
        {
            if (_activeLogSession is null) return;
            try { Clipboard.SetText(_activeLogSession.GetAllLogText()); ShowToast("已复制完整运行日志"); }
            catch (Exception ex) { ShowToast($"复制失败：{ex.Message}", BannerTone.Danger); }
        }, new Thickness(0, 0, 8, 0)));

        rightTools.Children.Add(ActionButton("日志文件", "SecondaryButton", (_, _) =>
        {
            var path = _activeLogSession?.LogFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { ShowToast("日志文件尚未生成"); return; }
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (Exception ex) { ShowToast($"无法打开：{ex.Message}", BannerTone.Danger); }
        }, new Thickness(0, 0, 8, 0)));

        _launchOpenCrashButton = ActionButton("崩溃报告", "SecondaryButton", (_, _) =>
        {
            var path = _activeLogSession?.CrashReportPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { ShowToast("未找到崩溃报告文件"); return; }
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (Exception ex) { ShowToast($"无法打开：{ex.Message}", BannerTone.Danger); }
        });
        rightTools.Children.Add(_launchOpenCrashButton);
        Grid.SetColumn(rightTools, 2);
        tools.Children.Add(rightTools);
        tools.SizeChanged += (_, _) =>
        {
            var compact = tools.ActualWidth < 820;
            Grid.SetRow(rightTools, compact ? 1 : 0);
            Grid.SetColumn(rightTools, compact ? 0 : 2);
            Grid.SetColumnSpan(rightTools, compact ? 3 : 1);
            rightTools.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        };
        Grid.SetRow(tools, 2);
        root.Children.Add(tools);

        // Row 3: Virtualized log console
        _visibleLogItems = [];
        _launchLogList = new ListBox
        {
            ItemsSource = _visibleLogItems,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        _launchLogList.SetValue(ScrollViewer.CanContentScrollProperty, true);
        _launchLogList.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        _launchLogList.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        _launchLogList.SetValue(VirtualizingPanel.IsVirtualizingProperty, true);
        _launchLogList.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        _launchLogList.SetValue(VirtualizingPanel.ScrollUnitProperty, ScrollUnit.Pixel);
        AutomationProperties.SetName(_launchLogList, "游戏运行日志列表");

        var itemTemplate = new DataTemplate(typeof(GameLogEntry));
        var lineFactory = new FrameworkElementFactory(typeof(TextBlock));
        lineFactory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(GameLogEntry.Text)));
        lineFactory.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        lineFactory.SetValue(TextBlock.FontFamilyProperty, Type.MonoFontFamily);
        lineFactory.SetValue(Type.RoleProperty, TypeRole.Caption);
        lineFactory.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 4));
        lineFactory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is not TextBlock tb) return;
            if (tb.Tag is not string)
            {
                tb.Tag = "bound";
                tb.DataContextChanged += (s, _) => ApplyLogLineBrush(s as TextBlock);
            }
            ApplyLogLineBrush(tb);
        }));
        itemTemplate.VisualTree = lineFactory;
        _launchLogList.ItemTemplate = itemTemplate;

        var consoleCard = new Border
        {
            Style = (Style)FindResource("CardBorder"),
            Background = (Brush)FindResource("BrushCream50"),
            Padding = new Thickness(4),
            Child = _launchLogList
        };
        Grid.SetRow(consoleCard, 3);
        root.Children.Add(consoleCard);

        RefreshGameLaunchHeaderUi();
        RebuildVisibleLogs();
        return root;
    }

    private void ApplyLogLineBrush(TextBlock? block)
    {
        if (block?.DataContext is not GameLogEntry entry) return;
        var key = entry.Level switch
        {
            GameLogLevel.Fatal or GameLogLevel.Error => "BrushDanger",
            GameLogLevel.Warn => "BrushWarning",
            GameLogLevel.Debug or GameLogLevel.Trace => "BrushTextTertiary",
            _ => "BrushTextPrimary"
        };
        block.Foreground = (Brush)FindResource(key);
    }

    private void RefreshGameLaunchHeaderUi()
    {
        var session = _activeLogSession;
        if (session is null || _launchStageSubtitle is null || _launchProgressBar is null || _launchStageBadgeHost is null)
            return;

        _launchStageSubtitle.Text = session.StageMessage;
        _launchStageBadgeHost.Child = session.Stage switch
        {
            LaunchStage.Running => BadgeControls.Success("运行中"),
            LaunchStage.Exited => BadgeControls.Success("已退出"),
            LaunchStage.Failed => BadgeControls.Danger("异常"),
            LaunchStage.Cancelled => BadgeControls.Warning("已中止"),
            _ => BadgeControls.Orange("启动中")
        };

        if (session.IsActive)
        {
            if (session.Stage == LaunchStage.Running)
            {
                _launchProgressBar.IsIndeterminate = false;
                _launchProgressBar.Value = 100;
            }
            else if (session.ProgressTotal > 0)
            {
                _launchProgressBar.IsIndeterminate = false;
                _launchProgressBar.Value = Math.Clamp(session.ProgressCurrent * 100.0 / session.ProgressTotal, 0, 100);
            }
            else
            {
                _launchProgressBar.IsIndeterminate = true;
            }
        }
        else
        {
            _launchProgressBar.IsIndeterminate = false;
            _launchProgressBar.Value = session.Stage == LaunchStage.Exited ? 100 : 0;
        }

        if (_launchStopButton is not null)
        {
            _launchStopButton.IsEnabled = session.IsActive;
            _launchStopButton.Content = session.IsProcessRunning ? "终止进程" : "取消启动";
        }
        if (_launchRetryButton is not null)
            _launchRetryButton.IsEnabled = !session.IsActive && _lastLaunchedInstance is not null;
        if (_launchOpenCrashButton is not null)
            _launchOpenCrashButton.Visibility = !string.IsNullOrWhiteSpace(session.CrashReportPath) && File.Exists(session.CrashReportPath)
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (_launchMetaLine is not null)
        {
            var parts = new List<string> { $"玩家：{session.PlayerName}" };
            if (!string.IsNullOrWhiteSpace(session.JavaSummary)) parts.Add($"Java：{session.JavaSummary}");
            if (session.AllocatedMemoryMb.HasValue) parts.Add($"内存：{session.AllocatedMemoryMb.Value} MB");
            if (session.ProcessId.HasValue) parts.Add($"PID：{session.ProcessId.Value}");
            parts.Add($"核心：HMCL");
            _launchMetaLine.Text = string.Join(" · ", parts);
        }

        if (_launchWarningsHost is not null)
        {
            _launchWarningsHost.Children.Clear();
            _launchWarningsHost.Visibility = session.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var warning in session.Warnings.Take(3))
            {
                var banner = ChocoBanner.Create(BannerTone.Warning, "启动提示", warning);
                banner.Margin = new Thickness(0, 0, 0, 4);
                _launchWarningsHost.Children.Add(banner);
            }
        }

        if (_launchDiagnosisHost is not null)
        {
            _launchDiagnosisHost.Children.Clear();
            var showCrash = session.Stage == LaunchStage.Failed;
            _launchDiagnosisHost.Visibility = showCrash ? Visibility.Visible : Visibility.Collapsed;
            if (showCrash)
            {
                if (session.Diagnoses.Count > 0)
                {
                    foreach (var diag in session.Diagnoses.Take(3))
                    {
                        var text = string.IsNullOrWhiteSpace(diag.Detail) ? diag.Suggestion : $"{diag.Suggestion}\n{diag.Detail}";
                        var banner = ChocoBanner.Create(BannerTone.Danger, $"HMCL 崩溃分析：{diag.Title}", text);
                        banner.Margin = new Thickness(0, 0, 0, 4);
                        _launchDiagnosisHost.Children.Add(banner);
                    }
                }
                else
                {
                    var detail = !string.IsNullOrWhiteSpace(session.ErrorMessage)
                        ? session.ErrorMessage
                        : "未命中常见崩溃规则，请查看下方红色错误日志或复制日志排查。";
                    _launchDiagnosisHost.Children.Add(ChocoBanner.Create(BannerTone.Danger, "启动或运行异常", detail));
                }

                if (session.CrashKeywords.Count > 0)
                {
                    _launchDiagnosisHost.Children.Add(TextSingle($"堆栈疑似相关包名：{string.Join(", ", session.CrashKeywords)}", 12, FontWeights.Medium, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
                }
            }
        }
    }

    private void RebuildVisibleLogs()
    {
        if (_visibleLogItems is null || _activeLogSession is null) return;
        _visibleLogItems.Clear();
        foreach (var entry in _activeLogSession.GetLogsSnapshot())
        {
            if (MatchesLogFilter(entry, _launchLogFilter))
                _visibleLogItems.Add(entry);
        }
        if (_launchLogCountText is not null)
            _launchLogCountText.Text = $"{_visibleLogItems.Count} 行";
        if (_launchAutoScroll && _launchLogList is not null && _visibleLogItems.Count > 0)
            _launchLogList.ScrollIntoView(_visibleLogItems[^1]);
    }

    private static bool MatchesLogFilter(GameLogEntry entry, string filter) => filter switch
    {
        "信息" => entry.Level == GameLogLevel.Info,
        "警告" => entry.Level == GameLogLevel.Warn,
        "错误" => entry.Level is GameLogLevel.Error or GameLogLevel.Fatal || entry.IsErrorStream,
        _ => true
    };
}
