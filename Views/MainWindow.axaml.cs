using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SpotlightWallpaperChanger.Core;

namespace SpotlightWallpaperChanger.Views;

public partial class MainWindow : Window
{
    private CancellationTokenSource? _cts;
    private bool _busy;
    private AppSettings _settings = new();

    public MainWindow()
    {
        InitializeComponent();
        N<ListBox>("NavList").SelectedIndex = 0;
        LoadThumbnails();
        InitSettingsUi();
    }

    // 用 FindControl 取控件，避免与 XAML 生成的字段重名
    private T N<T>(string name) where T : Control
        => this.FindControl<T>(name) ?? throw new InvalidOperationException($"找不到控件 {name}");

    private void SetStatus(string text) => N<TextBlock>("StatusText").Text = text;

    /// <summary>
    /// 依据当前屏幕的可用区域（含 DPI 缩放）收敛窗口尺寸并居中。
    /// 否则在缩放比例较高或分辨率较低的屏幕上，窗口会超出屏幕，
    /// 导致底部状态栏看不见。
    /// </summary>
    private void FitToScreen()
    {
        Screen? screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;

        PixelRect work = screen.WorkingArea;
        double scaling = screen.Scaling <= 0 ? 1.0 : screen.Scaling;

        double maxWidth = work.Width / scaling - 40;
        double maxHeight = work.Height / scaling - 40;

        if (maxWidth > MinWidth && Width > maxWidth) Width = maxWidth;
        if (maxHeight > MinHeight && Height > maxHeight) Height = maxHeight;

        Position = new PixelPoint(
            work.X + (int)Math.Max(0, (work.Width - Width * scaling) / 2),
            work.Y + (int)Math.Max(0, (work.Height - Height * scaling) / 2));

        AppLog.Info(
            $"[屏幕] 工作区={work.Width}×{work.Height} 缩放={scaling:0.##}；" +
            $"窗口={Width:0}×{Height:0}；客户区={ClientSize.Width:0}×{ClientSize.Height:0}");
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        FitToScreen();

        _cts = new CancellationTokenSource();

        try
        {
            await RunStartupAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            // 窗口关闭
        }
        catch (Exception ex)
        {
            SetStatus("启动流程出错：" + ex.Message);
            AppLog.Error("启动流程出错：" + ex);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        try { _cts?.Cancel(); } catch { }
        base.OnClosed(e);
    }

    /// <summary>启动流程：校准时间 -> 下载今日聚焦图片 -> 刷新缩略图。</summary>
    private async Task RunStartupAsync(CancellationToken ct)
    {
        // ---------- 1. 校准互联网时间 ----------
        SetStatus($"正在通过 {TimeSync.DefaultServer} 校准互联网时间…");
        TimeSyncResult sync = await TimeSync.SyncAsync(ct: ct).ConfigureAwait(true);

        if (sync.Success)
        {
            if (sync.SystemClockUpdated)
            {
                Clock.Reset();          // 系统时钟已经被改对了，不再叠加偏移
            }
            else
            {
                Clock.ApplyOffset(sync.Offset);  // 无权限改系统时钟，只修正程序内部时间
            }

            SetStatus(sync.Message);
            AppLog.Info("时间校准：" + sync.Message);
        }
        else
        {
            SetStatus(sync.Message + "（将使用本机时间）");
            AppLog.Warn("时间校准：" + sync.Message);
        }

        // ---------- 2. 下载今日聚焦图片 ----------
        SetStatus("正在从 Windows 聚焦获取今日图片…");
        var progress = new Progress<string>(SetStatus);

        DownloadReport report = await SpotlightService
            .EnsureTodayAsync(progress: progress, ct: ct)
            .ConfigureAwait(true);

        // ---------- 3. 刷新列表 ----------
        LoadThumbnails();

        string timePart = sync.Success
            ? (sync.SystemClockUpdated ? "时间已校准" : "时间已校准（仅本程序）")
            : "时间未校准";

        SetStatus($"{timePart}｜{report.Summary}");
    }

    // ==================== 左栏切换 ====================
    private void OnNavSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        int index = N<ListBox>("NavList").SelectedIndex;
        if (index < 0) return;

        bool showSettings = index == 1;
        N<Grid>("WallpaperPanel").IsVisible = !showSettings;
        N<ScrollViewer>("SettingsPanel").IsVisible = showSettings;

        if (showSettings)
            RefreshSettingsUi();
        else
            N<TextBlock>("SectionTitle").Text = "切换壁纸";
    }

    // ==================== 设置：开机自启动 ====================
    private void InitSettingsUi()
    {
        _settings = AppSettings.Load();

        bool exists = AutoStartService.ShortcutExists;

        if (_settings.AutoStart && !exists)
        {
            // 设置里开着但快捷方式丢了（被清理/误删）——重建
            AutoStartService.Apply(true, _settings.AutoStartMode, out _);
            exists = AutoStartService.ShortcutExists;
        }
        else if (!_settings.AutoStart && exists)
        {
            // 快捷方式还在但设置是关的——以设置为准清掉
            AutoStartService.Apply(false, _settings.AutoStartMode, out _);
            exists = false;
        }

        _settings.AutoStart = exists;
        RefreshSettingsUi();
    }

    private void RefreshSettingsUi()
    {
        N<CheckBox>("AutoStartCheck").IsChecked = _settings.AutoStart;

        bool wallpaperOnly = _settings.IsWallpaperOnly;
        N<RadioButton>("ModeShowWindow").IsChecked = !wallpaperOnly;
        N<RadioButton>("ModeWallpaperOnly").IsChecked = wallpaperOnly;

        // 二级选项从属于「开机自启动」，未启用时置灰
        N<StackPanel>("AutoStartModePanel").IsEnabled = _settings.AutoStart;

        N<TextBlock>("AutoStartHint").Text = BuildAutoStartHint();
    }

    private string BuildAutoStartHint()
    {
        string path = AutoStartService.ShortcutPath;

        if (!_settings.AutoStart)
        {
            return "当前未启用开机自启动。启用后会在下面的位置创建快捷方式：\n" + path;
        }

        string mode = _settings.IsWallpaperOnly
            ? "仅更新壁纸（不显示界面，随机换一张后立即退出）"
            : "显示主界面";

        string state = AutoStartService.ShortcutExists ? "已就绪" : "警告：快捷方式不存在";
        return $"已启用开机自启动（{state}）\n快捷方式：{path}\n自启动行为：{mode}";
    }

    private void OnAutoStartChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        bool want = N<CheckBox>("AutoStartCheck").IsChecked == true;

        bool ok = AutoStartService.Apply(want, _settings.AutoStartMode, out string message);

        if (ok)
        {
            _settings.AutoStart = want;
            _settings.Save();
        }

        SetStatus(message);
        if (!ok) AppLog.Warn(message);

        RefreshSettingsUi();
    }

    private void OnAutoStartModeChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        string mode = N<RadioButton>("ModeWallpaperOnly").IsChecked == true
            ? AppSettings.ModeWallpaperOnly
            : AppSettings.ModeShowWindow;

        if (_settings.AutoStartMode == mode) return;

        _settings.AutoStartMode = mode;
        _settings.Save();

        if (_settings.AutoStart)
        {
            // 已启用：立刻重建快捷方式，套用新的启动参数
            bool ok = AutoStartService.Apply(true, mode, out string message);
            SetStatus(message);
            if (!ok) AppLog.Warn(message);
        }
        else
        {
            SetStatus(mode == AppSettings.ModeWallpaperOnly
                ? "已选择「仅更新壁纸」，启用开机自启动后生效"
                : "已选择「显示主界面」，启用开机自启动后生效");
        }

        RefreshSettingsUi();
    }

    // ==================== 缩略图 ====================
    private void LoadThumbnails()
    {
        WrapPanel panel = N<WrapPanel>("ThumbsPanel");
        panel.Children.Clear();

        List<FileInfo> files = SpotlightService.ListWallpapers();
        N<TextBlock>("CountText").Text = files.Count == 0 ? "（暂无图片）" : $"共 {files.Count} 张";

        if (files.Count == 0)
        {
            N<TextBlock>("HintText").Text =
                "picture 文件夹里还没有图片。程序会自动下载今日聚焦图片；也可以点右上角「重新获取今日图片」。";
            return;
        }

        N<TextBlock>("HintText").Text = "点击任意一张图片，立即切换为桌面壁纸。";

        foreach (FileInfo file in files)
            panel.Children.Add(BuildCard(file));
    }

    private Control BuildCard(FileInfo file)
    {
        var image = new Image
        {
            Width = 240,
            Height = 135,
            Stretch = Stretch.UniformToFill,
        };

        try
        {
            using FileStream fs = File.OpenRead(file.FullName);
            image.Source = Bitmap.DecodeToWidth(fs, 480);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"缩略图加载失败 {file.Name}：{ex.Message}");
        }

        var caption = new TextBlock
        {
            Text = Path.GetFileNameWithoutExtension(file.Name),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Brush.Parse("#374151"),
        };

        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(image);
        stack.Children.Add(caption);

        var border = new Border
        {
            Width = 252,
            Margin = new Thickness(0, 0, 14, 14),
            Padding = new Thickness(6),
            Background = Brush.Parse("#FFFFFF"),
            BorderBrush = Brush.Parse("#E3E5E9"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = stack,
            Cursor = new Cursor(StandardCursorType.Hand),
        };

        border.PointerPressed += (_, _) => ApplyWallpaper(file);
        return border;
    }

    private void ApplyWallpaper(FileInfo file)
    {
        try
        {
            bool ok = WallpaperSetter.Set(file.FullName);
            if (ok)
            {
                SetStatus($"已切换壁纸：{file.Name}");
                AppLog.Info($"切换壁纸 → {file.Name}");
            }
            else
            {
                SetStatus($"切换壁纸失败：{file.Name}");
                AppLog.Warn($"切换壁纸失败（SystemParametersInfo 返回 0）：{file.Name}");
            }
        }
        catch (Exception ex)
        {
            SetStatus("切换壁纸失败：" + ex.Message);
            AppLog.Error($"切换壁纸异常：{ex}");
        }
    }

    // ==================== 手动重新获取 ====================
    private async void OnRefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;

        Button button = N<Button>("RefreshButton");
        button.IsEnabled = false;

        try
        {
            var progress = new Progress<string>(SetStatus);
            // 重新获取 = 用新的一批替换今日原有图片（不再无限累积）
            DownloadReport report = await SpotlightService
                .RefreshTodayAsync(progress: progress, ct: _cts?.Token ?? default)
                .ConfigureAwait(true);

            LoadThumbnails();
            SetStatus(report.Summary);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SetStatus("获取图片失败：" + ex.Message);
            AppLog.Error("手动获取图片失败：" + ex);
        }
        finally
        {
            button.IsEnabled = true;
            _busy = false;
        }
    }
}
