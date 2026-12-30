using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NAudio.Wave;
using SFXhome;
using SFXhome.Models;
using SFXhome.Services;

internal static class WindowChecks
{
    internal static void Run(DirectoryInfo temp, Action<bool, string> check)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var store = new AppStore(Path.Combine(temp.FullName, "index"));
        var library = temp.CreateSubdirectory("城市环境与拟音素材");
        var other = temp.CreateSubdirectory("自然环境");
        var tag = new TagItem { Name = "外景" };
        var data = new AppData
        {
            Libraries = [new() { Name = library.Name, Path = library.FullName }, new() { Name = other.Name, Path = other.FullName }],
            Tags = [tag]
        };
        var empty = OpenWindow(store, 1280, 820);
        check(empty.IsListEmpty && empty.EmptyAction == "添加音频库", "首用可直接添加文件夹");
        Capture(empty, "empty.png");
        empty.Close();

        var nested = library.CreateSubdirectory("a/b/c/d/深层");
        var sample = Path.Combine(nested.FullName, "雨声.wav");
        File.Copy(Path.Combine(temp.FullName, "FX", "雨", "雨声.wav"), sample);
        var nestedData = new AppData
        {
            Libraries = [new() { Name = nested.Name, Path = nested.FullName }, data.Libraries[0]],
            AudioFiles = [new() { Path = sample, Name = "雨声.wav" }]
        };
        store.Save(nestedData);
        MainWindow retry;
        using (File.Open(Path.Combine(store.DataFolder, "sfxhome-data.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            retry = OpenWindow(store, 1280, 820);
            check(!retry.CanEditLibrary && retry.EmptyAction == "重试读取", "锁定索引时显示重试并禁止编辑");
        }
        Click(retry.EmptyActionButton);
        for (int i = 0; i < 100 && !retry.CanEditLibrary; i++) Pump(50);
        check(retry.CanEditLibrary && retry.FilteredAudioTotalCount == 1 && retry.DirectoryTree.Count == 2
            && retry.DirectoryTree.All(d => d.AudioCount == 1), "重试恢复索引，先加深层子库仍正确计数");
        retry.Close();

        for (int i = 0; i < 302; i++)
        {
            var name = i switch
            {
                0 => "01 街道小雨.wav", 1 => "02 屋檐雨滴.wav", 2 => "03 雨后鸟鸣.wav",
                3 => "04 地铁进站.wav", 4 => "05 行人脚步.wav", 5 => "06 商场自动门.wav",
                _ => $"城市环境 {i:000}.wav"
            };
            var path = Path.Combine(i == 2 ? other.FullName : library.FullName, name);
            if (i < 18) WriteTestNoise(path, i);
            else File.Copy(Path.Combine(temp.FullName, "FX", "雨", "雨声.wav"), path);
            data.AudioFiles.Add(new AudioItem
            {
                Name = name, Path = path, Format = "wav", DurationSeconds = 0.5,
                Tags = i == 1 ? [] : [tag], IsFavorite = i is 1 or 2 or 5
            });
        }
        store.Save(data);
        var window = OpenWindow(store, 1280, 820);
        check(window.FilteredAudio.Count == 300 && window.TotalAudioPages == 2, "超过 300 项后分页");
        var row = (DataGridRow)window.AudioGrid.ItemContainerGenerator.ContainerFromIndex(0);
        var star = Find<Button>(row)!;
        Click(star);
        check(store.Load().AudioFiles[0].IsFavorite, "点击星标保存收藏");
        window.SelectedAudio = window.FilteredAudio[0];
        Pump(450);
        var wideScroll = Find<ScrollViewer>(window.AudioGrid)!;
        check(wideScroll.HorizontalOffset == 0 && window.AudioGrid.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth) >= window.AudioGrid.ActualWidth - 22,
            "标准窗口列宽填满列表并完整显示收藏");
        check(window.PlayerDurationSeconds == 0.5 && window.PlayerTime.EndsWith("0:00.500"), "播放栏按真实时长定位短音效");
        check(window.PlayerWaveformGeometry is not null, "已生成选中音频波形");
        Capture(window, "library.png");
        var menu = window.PlayerWaveformHost.ContextMenu!;
        window.PlayerPositionSeconds = 0.1;
        ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.PlayerPositionSeconds = 0.4;
        ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.AudioGrid.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
        check(window.SelectedAudio is not null && window.HasSelection, "默认移出列表保留选中项和入出点");
        Pump(50);
        check(window.SaveSegmentButton.Visibility == Visibility.Visible, "有效选区显示另存入口");
        Capture(window, "segment.png");
        window.SearchBox.Text = "街道";
        Pump(350);
        check(window.FilteredAudio.Count == 1 && window.HasSelection, "过滤后同一音频保留选区");
        Click(window.ClearFiltersButton);
        window.SelectedAudio = window.FilteredAudio[1];
        check(!window.HasSelection, "切换音频清除旧选区");
        Click(window.NextPageButton);
        check(window.CurrentAudioPage == 2 && window.FilteredAudio.Count == 2, "下一页显示余下两项");
        window.SearchBox.Text = "雨";
        Pump(350);
        check(window.CurrentAudioPage == 1 && window.FilteredAudio.Count == 3, "输入关键词自动搜索并回到第一页");
        window.SelectedTag = window.Tags[0];
        window.FavoritesFilter.IsChecked = true;
        var first = (TreeViewItem)window.DirectoryTreeView.ItemContainerGenerator.ContainerFromIndex(0);
        first.IsSelected = true;
        Pump(50);
        check(window.FilteredAudio.Count == 1 && window.FilteredAudio[0].Name == "01 街道小雨.wav", "目录、标签、收藏、关键词取交集");
        Click(Find<Button>((DataGridRow)window.AudioGrid.ItemContainerGenerator.ContainerFromIndex(0))!);
        check(window.IsListEmpty && !store.Load().AudioFiles[0].IsFavorite, "只看收藏时取消星标即时移出");
        Click(window.EmptyActionButton);
        check(!window.HasFilters && window.FilteredAudioTotalCount == 302 && !first.IsSelected, "空结果一键重置全部条件");
        window.Close();

        var saved = store.Load();
        saved.Settings.Theme = "黑夜模式";
        saved.Tags[0].Name = new string('长', 40);
        foreach (var item in saved.AudioFiles)
            foreach (var t in item.Tags) t.Name = saved.Tags[0].Name;
        store.Save(saved);
        var small = OpenWindow(store, 704, 520);
        small.SelectedTag = small.Tags[0];
        Pump(180);
        var next = small.NextPageButton;
        var scroll = Find<ScrollViewer>(small.AudioGrid)!;
        check(scroll.HorizontalOffset == 0 && scroll.ScrollableWidth < 1, "窄窗默认七列无需横向滚动");
        check(small.HasMultiplePages && next.ActualHeight >= 28 &&
            next.TranslatePoint(new Point(next.ActualWidth, 0), small.RootGrid).X <= small.RootGrid.ActualWidth &&
            small.ScopeTitle.ActualWidth > 0, "窄窗长标签保留翻页按钮和范围");
        Capture(small, "compact-dark.png");
        small.Close();
    }

    // Short deterministic noise bursts exercise the real waveform renderer without playing audio.
    private static void WriteTestNoise(string path, int seed)
    {
        using var writer = new WaveFileWriter(path, new WaveFormat(8000, 16, 1));
        var random = new Random(seed);
        var samples = new float[4000];
        double level = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            if (i == 50 || random.Next(600) == 0) level = 0.5 + random.NextDouble() * 0.5;
            samples[i] = (float)(level * (2 * random.NextDouble() - 1));
            level *= 0.993 + seed % 6 * 0.001;
        }
        writer.WriteSamples(samples, 0, samples.Length);
    }

    private static MainWindow OpenWindow(AppStore store, int width, int height)
    {
        var window = new MainWindow(store) { Width = width, Height = height };
        var root = window.RootGrid;
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        for (int i = 0; i < 100 && !window.CanUseEmptyAction; i++) Pump(50);
        if (!window.CanUseEmptyAction) throw new TimeoutException($"加载测试索引超时 {window.ScanStatus}");
        root.UpdateLayout();
        Pump(160);
        return window;
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (Find<T>(child) is { } nested) return nested;
        }
        return null;
    }

    private static void Capture(MainWindow window, string name)
    {
        var root = window.RootGrid;
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(AppContext.BaseDirectory, name));
        encoder.Save(stream);
    }
}
