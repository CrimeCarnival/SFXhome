using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SFXhome.Models;
using SFXhome.Services;

namespace SFXhome;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly AppStore _store = new();
    private readonly AudioScanner _scanner = new();
    private readonly PlaybackService _playback = new();
    private readonly WaveformCacheService _waveformCache;
    private readonly AudioSegmentExporter _segmentExporter;
    private readonly DispatcherTimer _playerTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private AppData _data = new();
    private AudioItem? _selectedAudio;
    private AudioItem? _playingAudio;
    private TagItem? _selectedTag;
    private TagItem? _tagToAssign;
    private DirectoryNode? _selectedDirectoryNode;
    private readonly Dictionary<string, int> _directoryAudioCounts = new(StringComparer.OrdinalIgnoreCase);
    private string _searchText = "";
    private string _scanStatus = "等待扫描";
    private string _newTagName = "";
    private string? _selectedDirectoryPath;
    private System.Windows.Point _dragStartPoint;
    private System.Windows.Point _waveformDragStartPoint;
    private double _playerPositionSeconds;
    private double _playerDurationSeconds = 1;
    private Geometry? _playerWaveformGeometry;
    private double _playerProgressWidth;
    private Rect _playerProgressClip = Rect.Empty;
    private double _playerWaveformWidth = 548;
    private double _volumePercent = 80;
    private double? _waveformHoverSeconds;
    private double? _inPointSeconds;
    private double? _outPointSeconds;
    private Thickness _waveformHoverMargin = new(0);
    private Thickness _waveformHoverLabelMargin = new(0);
    private Thickness _inPointMargin = new(0);
    private Thickness _outPointMargin = new(0);
    private Thickness _selectionMargin = new(0);
    private double _selectionWidth;
    private bool _isDraggingProgress;
    private bool _isDraggingWaveformSelection;
    private bool _isWaveformHoverVisible;
    private bool _previewSelectionEnabled = true;
    private string _selectedPlaybackMode = "顺序播放";
    private const double PlayerWaveformInset = 6;
    private int _waveformRequestVersion;
    private int _playerWaveformRequestVersion;
    private const int MaxVisibleRows = 300;
    private const int MaxPreviewWaveforms = 24;

    public ObservableCollection<LibraryFolder> Libraries { get; } = [];
    public ObservableCollection<DirectoryNode> DirectoryTree { get; } = [];
    public ObservableCollection<TagItem> Tags { get; } = [];
    public ObservableCollection<AudioItem> AudioFiles { get; } = [];
    public ObservableCollection<AudioItem> FilteredAudio { get; } = [];
    public ObservableCollection<string> PlaybackModes { get; } = ["单循环", "列表循环", "顺序播放"];

    public MainWindow()
    {
        InitializeComponent();
        SetWindowIcon();
        _waveformCache = new WaveformCacheService(_store.DataFolder);
        _segmentExporter = new AudioSegmentExporter(_store.DataFolder);
        DataContext = this;
        Loaded += MainWindow_Loaded;

        _playback.MediaOpened += (_, _) => RefreshPlaybackDuration();
        _playback.MediaEnded += (_, _) =>
        {
            Dispatcher.InvokeAsync(HandlePlaybackEnded, DispatcherPriority.Background);
        };
        _playback.PlaybackFailed += (_, error) =>
            System.Windows.MessageBox.Show($"无法播放这个音频：{error.Message}", "SFXhome");
        _playerTimer.Tick += (_, _) => RefreshPlaybackPosition();
    }

    private void SetWindowIcon()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "image", "icon.ico");
        if (!File.Exists(iconPath))
        {
            iconPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "image", "icon.ico");
        }

        if (!File.Exists(iconPath)) return;
        Icon = BitmapFrame.Create(new Uri(Path.GetFullPath(iconPath), UriKind.Absolute));
    }

    public string NewTagName
    {
        get => _newTagName;
        set => SetField(ref _newTagName, value);
    }

    public string ScanStatus
    {
        get => _scanStatus;
        set => SetField(ref _scanStatus, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetField(ref _searchText, value)) return;
            ApplyFilter();
        }
    }

    public TagItem? SelectedTag
    {
        get => _selectedTag;
        set
        {
            if (!SetField(ref _selectedTag, value)) return;
            ApplyFilter();
        }
    }

    public TagItem? TagToAssign
    {
        get => _tagToAssign;
        set => SetField(ref _tagToAssign, value);
    }

    public AudioItem? SelectedAudio
    {
        get => _selectedAudio;
        set
        {
            if (!SetField(ref _selectedAudio, value)) return;
            ClearSelectionPoints();
            RefreshPlayerDisplay();
        }
    }

    public string ResultSummary => $"{FilteredAudio.Count:N0} 个音频";
    public string SelectedDirectoryTitle => string.IsNullOrWhiteSpace(_selectedDirectoryPath) ? "全部目录" : _selectedDirectoryPath;
    public AudioItem? PlayerDisplayAudio => _playingAudio ?? SelectedAudio;
    public string PlayerTitle => PlayerDisplayAudio?.Name ?? "未选择音频";
    public string PlayerPath => PlayerDisplayAudio?.Path ?? "请选择列表中的音频";
    public string PlayerTime => $"{FormatTime(PlayerPositionSeconds)} / {FormatTime(PlayerDurationSeconds)}";
    public string WaveformHoverTimeText => FormatTime(_waveformHoverSeconds ?? PlayerPositionSeconds);
    public string SelectionTimeText
    {
        get
        {
            if (_inPointSeconds is null && _outPointSeconds is null) return "入点 I / 出点 O";
            var start = _inPointSeconds is null ? "--" : FormatTime(_inPointSeconds.Value);
            var end = _outPointSeconds is null ? "--" : FormatTime(_outPointSeconds.Value);
            return $"入点 {start}  出点 {end}";
        }
    }

    public bool HasInPoint => _inPointSeconds is not null;
    public bool HasOutPoint => _outPointSeconds is not null;
    public bool HasSelection => _inPointSeconds is not null && _outPointSeconds is not null && _outPointSeconds > _inPointSeconds;

    public Geometry? PlayerWaveformGeometry
    {
        get => _playerWaveformGeometry;
        set => SetField(ref _playerWaveformGeometry, value);
    }

    public double PlayerProgressWidth
    {
        get => _playerProgressWidth;
        set => SetField(ref _playerProgressWidth, value);
    }

    public Rect PlayerProgressClip
    {
        get => _playerProgressClip;
        set => SetField(ref _playerProgressClip, value);
    }

    public Thickness WaveformHoverMargin
    {
        get => _waveformHoverMargin;
        set => SetField(ref _waveformHoverMargin, value);
    }

    public Thickness WaveformHoverLabelMargin
    {
        get => _waveformHoverLabelMargin;
        set => SetField(ref _waveformHoverLabelMargin, value);
    }

    public Thickness InPointMargin
    {
        get => _inPointMargin;
        set => SetField(ref _inPointMargin, value);
    }

    public Thickness OutPointMargin
    {
        get => _outPointMargin;
        set => SetField(ref _outPointMargin, value);
    }

    public Thickness SelectionMargin
    {
        get => _selectionMargin;
        set => SetField(ref _selectionMargin, value);
    }

    public double SelectionWidth
    {
        get => _selectionWidth;
        set => SetField(ref _selectionWidth, value);
    }

    public bool IsWaveformHoverVisible
    {
        get => _isWaveformHoverVisible;
        set => SetField(ref _isWaveformHoverVisible, value);
    }

    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            if (!SetField(ref _volumePercent, value)) return;
            _playback.Volume = (float)Math.Clamp(value / 100.0, 0, 1);
        }
    }

    public string SelectedPlaybackMode
    {
        get => _selectedPlaybackMode;
        set => SetField(ref _selectedPlaybackMode, value);
    }

    public double PlayerPositionSeconds
    {
        get => _playerPositionSeconds;
        set
        {
            if (!SetField(ref _playerPositionSeconds, value)) return;
            OnPropertyChanged(nameof(PlayerTime));
            if (_waveformHoverSeconds is null) OnPropertyChanged(nameof(WaveformHoverTimeText));
            UpdatePlayerProgressVisual();
        }
    }

    public double PlayerDurationSeconds
    {
        get => _playerDurationSeconds;
        set
        {
            if (!SetField(ref _playerDurationSeconds, Math.Max(1, value))) return;
            OnPropertyChanged(nameof(PlayerTime));
            UpdatePlayerProgressVisual();
            UpdatePointVisuals();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        UpdateResponsiveLayout(ActualWidth);
        ScanStatus = "正在加载索引缓存...";

        try
        {
            var loadedData = await Task.Run(_store.Load);
            LoadData(loadedData);
            ScanStatus = loadedData.AudioFiles.Count == 0
                ? "未找到索引缓存，请添加音频库文件夹扫描。"
                : $"已加载索引缓存：{loadedData.AudioFiles.Count:N0} 个音频";
        }
        catch (Exception exception)
        {
            ScanStatus = "索引加载失败";
            System.Windows.MessageBox.Show($"索引加载失败：{exception.Message}", "SFXhome");
        }
    }

    private void LoadData(AppData loadedData)
    {
        _data = loadedData;
        Libraries.Clear();
        Tags.Clear();
        AudioFiles.Clear();

        foreach (var library in _data.Libraries) Libraries.Add(library);
        foreach (var tag in _data.Tags) Tags.Add(tag);
        foreach (var audio in _data.AudioFiles) AudioFiles.Add(audio);

        TagToAssign = Tags.FirstOrDefault();
        RebuildDirectoryTree();
        ApplyFilter();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (SidebarColumn.ActualWidth < 180)
        {
            SidebarColumn.Width = new GridLength(180);
        }

        MainContentGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        SidebarRow.Height = new GridLength(1, GridUnitType.Star);
        ContentRow.Height = new GridLength(0);
        Grid.SetColumn(SidebarPanel, 0);
        Grid.SetRow(SidebarPanel, 0);
        Grid.SetColumn(FileListPanel, 2);
        Grid.SetRow(FileListPanel, 0);
        SidebarPanel.Margin = new Thickness(0, 0, 12, 0);
    }

    private void SaveData()
    {
        _data.Libraries = Libraries.ToList();
        _data.Tags = Tags.ToList();
        _data.AudioFiles = AudioFiles.ToList();
        _store.Save(_data);
    }

    private void RebuildDirectoryTree()
    {
        RebuildDirectoryAudioCounts();
        DirectoryTree.Clear();
        foreach (var library in Libraries)
        {
            DirectoryTree.Add(CreateDirectoryNode(library.Path, library.Name, 2));
        }
    }

    private void RebuildDirectoryAudioCounts()
    {
        _directoryAudioCounts.Clear();
        foreach (var library in Libraries)
        {
            _directoryAudioCounts[library.Path] = 0;
        }

        foreach (var audio in AudioFiles.Where(item => item.Status == "available"))
        {
            var folder = Path.GetDirectoryName(audio.Path);
            if (string.IsNullOrWhiteSpace(folder)) continue;

            foreach (var library in Libraries)
            {
                if (!IsUnderDirectory(audio.Path, library.Path)) continue;

                var current = folder;
                var steps = 0;
                while (!string.IsNullOrWhiteSpace(current) && steps < 4)
                {
                    _directoryAudioCounts.TryGetValue(current, out var count);
                    _directoryAudioCounts[current] = count + 1;
                    if (current.Equals(library.Path, StringComparison.OrdinalIgnoreCase)) break;
                    current = Path.GetDirectoryName(current);
                    steps++;
                }

                break;
            }
        }
    }

    private DirectoryNode CreateDirectoryNode(string path, string fallbackName, int depth)
    {
        var node = new DirectoryNode
        {
            Name = string.IsNullOrWhiteSpace(fallbackName)
                ? (Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)) ?? path)
                : fallbackName,
            Path = path,
            AudioCount = CountAudioUnder(path)
        };

        if (depth <= 0 || !Directory.Exists(path)) return node;

        try
        {
            foreach (var child in Directory.EnumerateDirectories(path).OrderBy(Path.GetFileName).Take(80))
            {
                if (IsDirectoryExcluded(child)) continue;
                node.Children.Add(CreateDirectoryNode(child, Path.GetFileName(child), depth - 1));
            }
        }
        catch
        {
            // Some folders may be protected by Windows. Skipping them keeps the app responsive.
        }

        return node;
    }

    private int CountAudioUnder(string folder)
    {
        return _directoryAudioCounts.TryGetValue(folder, out var count) ? count : 0;
    }

    private void ApplyFilter()
    {
        _waveformRequestVersion++;
        var query = SearchText.Trim();
        var filtered = AudioFiles.Where(item =>
        {
            if (SelectedTag is null
                && !string.IsNullOrWhiteSpace(_selectedDirectoryPath)
                && !IsUnderDirectory(item.Path, _selectedDirectoryPath))
            {
                return false;
            }

            if (IsDirectoryExcluded(item.Path)) return false;
            if (SelectedTag is not null && item.Tags.All(tag => tag.Name != SelectedTag.Name)) return false;
            if (query.Length == 0) return true;
            return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
        }).OrderBy(item => item.Name).Take(MaxVisibleRows).ToList();

        FilteredAudio.Clear();
        foreach (var item in filtered) FilteredAudio.Add(item);
        OnPropertyChanged(nameof(ResultSummary));
        OnPropertyChanged(nameof(SelectedDirectoryTitle));
    }

    private static bool IsUnderDirectory(string filePath, string directoryPath)
    {
        var normalizedFile = Path.GetFullPath(filePath);
        var normalizedDirectory = Path.GetFullPath(directoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return normalizedFile.StartsWith(normalizedDirectory, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrUnderDirectory(string path, string directoryPath)
    {
        var normalizedPath = Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedDirectory = Path.GetFullPath(directoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedPath.Equals(normalizedDirectory, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(normalizedDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsDirectoryExcluded(string path)
    {
        return _data.ExcludedDirectoryPaths.Any(excluded => IsSameOrUnderDirectory(path, excluded));
    }

    private void EnsureWaveforms(AudioItem item)
    {
        if (item.WaveformGeometry is null || item.WaveformGeometry.IsEmpty())
        {
            item.WaveformGeometry = _waveformCache.GetOrCreate(item.Path, 300, 42);
        }

        if (item.LargeWaveformGeometry is null || item.LargeWaveformGeometry.IsEmpty())
        {
            item.LargeWaveformGeometry = _waveformCache.GetOrCreate(item.Path, 900, 150);
        }

        item.NotifyChanged();
    }

    private void UpdatePlayerProgressVisual()
    {
        const double waveformHeight = 38;
        var usableWidth = Math.Max(0, _playerWaveformWidth - PlayerWaveformInset * 2);
        var percent = PlayerDurationSeconds <= 0
            ? 0
            : Math.Clamp(PlayerPositionSeconds / PlayerDurationSeconds, 0, 1);
        PlayerProgressWidth = PlayerWaveformInset + usableWidth * percent;
        PlayerProgressClip = new Rect(0, 0, PlayerProgressWidth - PlayerWaveformInset, waveformHeight);
    }

    private void RefreshPlayerDisplay()
    {
        if (PlayerDisplayAudio is { } audio)
        {
            PlayerDurationSeconds = audio.DurationSeconds ?? _playback.Duration?.TotalSeconds ?? 1;
            PlayerWaveformGeometry = audio.LargeWaveformGeometry;
            QueuePlayerWaveform(audio);
        }
        else
        {
            PlayerWaveformGeometry = null;
            PlayerDurationSeconds = 1;
            PlayerPositionSeconds = 0;
        }

        UpdatePointVisuals();
        OnPropertyChanged(nameof(PlayerTitle));
        OnPropertyChanged(nameof(PlayerPath));
        OnPropertyChanged(nameof(PlayerTime));
    }

    private void QueueVisibleWaveforms()
    {
        var version = ++_waveformRequestVersion;
        var items = FilteredAudio
            .Where(item => item.WaveformGeometry is null || item.WaveformGeometry.IsEmpty())
            .Take(MaxPreviewWaveforms)
            .ToList();

        if (items.Count == 0) return;

        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            foreach (var item in items)
            {
                if (version != _waveformRequestVersion) return;
                var geometry = _waveformCache.GetOrCreate(item.Path, 300, 42);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (version != _waveformRequestVersion) return;
                    item.WaveformGeometry = geometry;
                    item.NotifyChanged();
                }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(35);
            }
        });
    }

    private void AudioGrid_LoadingRow(object sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is not AudioItem item) return;
        QueueRowWaveform(item);
    }

    private void QueueRowWaveform(AudioItem item)
    {
        if (item.WaveformGeometry is not null && !item.WaveformGeometry.IsEmpty()) return;

        var version = _waveformRequestVersion;
        _ = Task.Run(async () =>
        {
            await Task.Delay(60);
            if (version != _waveformRequestVersion) return;

            var geometry = _waveformCache.GetOrCreate(item.Path, 300, 42);
            await Dispatcher.InvokeAsync(() =>
            {
                if (version != _waveformRequestVersion) return;
                item.WaveformGeometry = geometry;
                item.NotifyChanged();
            }, DispatcherPriority.ApplicationIdle);
        });
    }

    private void QueuePlayerWaveform(AudioItem audio)
    {
        if (audio.LargeWaveformGeometry is not null && !audio.LargeWaveformGeometry.IsEmpty())
        {
            PlayerWaveformGeometry = audio.LargeWaveformGeometry;
            return;
        }

        var version = ++_playerWaveformRequestVersion;
        PlayerWaveformGeometry = null;

        _ = Task.Run(async () =>
        {
            await Task.Delay(120);
            var geometry = _waveformCache.GetOrCreate(audio.Path, 900, 150);
            await Dispatcher.InvokeAsync(() =>
            {
                if (version != _playerWaveformRequestVersion) return;
                audio.LargeWaveformGeometry = geometry;
                if (ReferenceEquals(PlayerDisplayAudio, audio))
                {
                    PlayerWaveformGeometry = geometry;
                }
                audio.NotifyChanged();
            }, DispatcherPriority.ApplicationIdle);
        });
    }

    private async Task AddLibraryAndScanAsync(string path)
    {
        if (path.Length == 0 || !Directory.Exists(path))
        {
            System.Windows.MessageBox.Show("请选择一个存在的目录。", "SFXhome");
            return;
        }

        var name = new DirectoryInfo(path).Name;
        _data.ExcludedDirectoryPaths.RemoveAll(excluded => IsSameOrUnderDirectory(excluded, path));

        if (Libraries.Any(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedDirectoryPath = path;
            await ScanLibrariesAsync([Libraries.First(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase))]);
            return;
        }

        Libraries.Add(new LibraryFolder { Name = name, Path = path });
        RebuildDirectoryTree();
        _selectedDirectoryPath = path;
        SaveData();
        await ScanLibrariesAsync([Libraries.Last()]);
    }

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog();
        dialog.Description = "选择音效库目录";
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            await AddLibraryAndScanAsync(dialog.SelectedPath);
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (Libraries.Count == 0)
        {
            System.Windows.MessageBox.Show("请先添加一个音效库目录。", "SFXhome");
            return;
        }

        await ScanLibrariesAsync(Libraries.ToList());
    }

    private async Task ScanLibrariesAsync(IEnumerable<LibraryFolder> librariesToScan)
    {
        ScanStatus = "扫描中...";
        var libraries = librariesToScan.ToList();
        var files = AudioFiles.ToList();
        var progress = new Progress<string>(path =>
        {
            var name = Path.GetFileName(path);
            ScanStatus = $"正在扫描：{name}";
        });
        var result = await Task.Run(() => _scanner.Scan(libraries, files, progress, _data.ExcludedDirectoryPaths));

        AudioFiles.Clear();
        foreach (var item in files) AudioFiles.Add(item);

        ScanStatus = $"完成：新增 {result.Added}，更新 {result.Updated}，丢失 {result.Missing}，错误 {result.Errors}";
        RebuildDirectoryTree();
        SaveData();
        ApplyFilter();
    }

    private void DeleteDirectoryFromIndex(string directoryPath)
    {
        var removedLibraries = Libraries
            .Where(item => IsSameOrUnderDirectory(item.Path, directoryPath))
            .ToList();
        foreach (var library in removedLibraries)
        {
            Libraries.Remove(library);
        }

        var removedAudios = AudioFiles
            .Where(item => IsUnderDirectory(item.Path, directoryPath))
            .ToList();
        foreach (var audio in removedAudios)
        {
            AudioFiles.Remove(audio);
        }

        if (SelectedAudio is not null && removedAudios.Contains(SelectedAudio))
        {
            SelectedAudio = null;
        }

        if (!string.IsNullOrWhiteSpace(_selectedDirectoryPath)
            && IsSameOrUnderDirectory(_selectedDirectoryPath, directoryPath))
        {
            _selectedDirectoryPath = null;
            _selectedDirectoryNode = null;
        }

        if (removedLibraries.Count == 0 && !_data.ExcludedDirectoryPaths.Any(path =>
                path.Equals(directoryPath, StringComparison.OrdinalIgnoreCase)))
        {
            _data.ExcludedDirectoryPaths.Add(directoryPath);
        }

        RebuildDirectoryTree();
        SaveData();
        ApplyFilter();
        ScanStatus = $"已从索引删除：{removedAudios.Count:N0} 个音频";
    }

    private void DirectoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not DirectoryNode node) return;
        _selectedDirectoryNode = node;
        _selectedDirectoryPath = node.Path;
        SelectedTag = null;
        ApplyFilter();
    }

    private void DirectoryTree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (FindParent<TreeViewItem>(e.OriginalSource as DependencyObject) is { DataContext: DirectoryNode node } treeItem)
        {
            _selectedDirectoryNode = node;
            treeItem.IsSelected = true;
            return;
        }

        e.Handled = true;
    }

    private void OpenDirectoryInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDirectoryNode is null) return;
        OpenPathInExplorer(_selectedDirectoryNode.Path, selectFile: false);
    }

    private async void UpdateSelectedDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDirectoryNode is null) return;
        var library = Libraries.FirstOrDefault(item =>
            item.Path.Equals(_selectedDirectoryNode.Path, StringComparison.OrdinalIgnoreCase));

        await ScanLibrariesAsync([
            library ?? new LibraryFolder
            {
                Name = _selectedDirectoryNode.Name,
                Path = _selectedDirectoryNode.Path
            }
        ]);
    }

    private void DeleteSelectedDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDirectoryNode is null) return;

        var result = System.Windows.MessageBox.Show(
            $"确定从索引中删除“{_selectedDirectoryNode.Name}”吗？\n这不会删除硬盘里的真实文件夹和音频文件。",
            "SFXhome",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        DeleteDirectoryFromIndex(_selectedDirectoryNode.Path);
    }

    private void AddTag_Click(object sender, RoutedEventArgs e)
    {
        var name = NewTagName.Trim();
        if (name.Length == 0) return;
        if (Tags.Any(tag => tag.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            System.Windows.MessageBox.Show("这个标签已经存在。", "SFXhome");
            return;
        }

        var tag = new TagItem { Name = name };
        Tags.Add(tag);
        TagToAssign = tag;
        NewTagName = "";
        SaveData();
    }

    private void ClearTagFilter_Click(object sender, RoutedEventArgs e)
    {
        SelectedTag = null;
    }

    private void TagList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is TagItem tag)
        {
            SelectedTag = tag;
            RenameTag(tag);
        }
    }

    private void TagList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (FindParent<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is TagItem tag)
        {
            SelectedTag = tag;
            return;
        }

        e.Handled = true;
    }

    private void RenameSelectedTag_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedTag is null) return;
        RenameTag(SelectedTag);
    }

    private void DeleteSelectedTag_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedTag is null) return;
        DeleteTag(SelectedTag);
    }

    private void RenameTag(TagItem tag)
    {
        var oldName = tag.Name;
        var newName = PromptForTagName("重命名标签", oldName);
        if (newName is null) return;

        newName = newName.Trim();
        if (newName.Length == 0)
        {
            System.Windows.MessageBox.Show("标签名不能为空。", "SFXhome");
            return;
        }

        if (Tags.Any(item => !ReferenceEquals(item, tag)
                             && item.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
        {
            System.Windows.MessageBox.Show("这个标签已经存在。", "SFXhome");
            return;
        }

        if (oldName.Equals(newName, StringComparison.Ordinal)) return;

        tag.Name = newName;
        foreach (var audio in AudioFiles)
        {
            var changed = false;
            foreach (var audioTag in audio.Tags.Where(item => item.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase)))
            {
                audioTag.Name = newName;
                changed = true;
            }

            if (changed) audio.NotifyChanged();
        }

        for (var index = 0; index < _data.RecentTagNames.Count; index++)
        {
            if (_data.RecentTagNames[index].Equals(oldName, StringComparison.OrdinalIgnoreCase))
            {
                _data.RecentTagNames[index] = newName;
            }
        }

        TagList.Items.Refresh();
        SaveData();
        ApplyFilter();
    }

    private void DeleteTag(TagItem tag)
    {
        var result = System.Windows.MessageBox.Show(
            $"确定删除标签“{tag.Name}”吗？\n音频文件不会被删除，只会移除这个标签。",
            "SFXhome",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        var tagName = tag.Name;
        Tags.Remove(tag);
        foreach (var audio in AudioFiles)
        {
            var removed = audio.Tags.RemoveAll(item => item.Name.Equals(tagName, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) audio.NotifyChanged();
        }

        _data.RecentTagNames.RemoveAll(name => name.Equals(tagName, StringComparison.OrdinalIgnoreCase));
        if (ReferenceEquals(SelectedTag, tag)) SelectedTag = null;
        if (ReferenceEquals(TagToAssign, tag)) TagToAssign = Tags.FirstOrDefault();
        SaveData();
        ApplyFilter();
    }

    private string? PromptForTagName(string title, string currentName)
    {
        var input = new System.Windows.Controls.TextBox
        {
            Text = currentName,
            MinWidth = 260,
            Margin = new Thickness(0, 8, 0, 12)
        };

        var okButton = new System.Windows.Controls.Button { Content = "确定", Width = 76, IsDefault = true };
        var cancelButton = new System.Windows.Controls.Button { Content = "取消", Width = 76, IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        var buttons = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Children = { okButton, cancelButton }
        };

        var panel = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = "标签名称" },
                input,
                buttons
            }
        };

        var dialog = new Window
        {
            Title = title,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            Content = panel
        };

        okButton.Click += (_, _) => dialog.DialogResult = true;
        input.SelectAll();
        input.Focus();
        return dialog.ShowDialog() == true ? input.Text : null;
    }

    private void AddSelectedTagToAudio_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedAudio is null)
        {
            System.Windows.MessageBox.Show("请先选择一个音频。", "SFXhome");
            return;
        }

        var tag = SelectedTag ?? TagToAssign;
        if (tag is null)
        {
            System.Windows.MessageBox.Show("请先在左侧标签页选择或创建一个标签。", "SFXhome");
            return;
        }

        AddTagToAudio(SelectedAudio, tag);
    }

    private void AudioGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: AudioItem audio })
        {
            SelectedAudio = audio;
            if (!AudioGrid.SelectedItems.Contains(audio))
            {
                AudioGrid.SelectedItems.Clear();
                AudioGrid.SelectedItems.Add(audio);
            }
        }

        PopulateTagMenus();
    }

    private void OpenAudioInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedAudio is null) return;
        OpenPathInExplorer(SelectedAudio.Path, selectFile: true);
    }

    private void PopulateTagMenus()
    {
        QuickTagMenuItem.Items.Clear();
        BuildTagMenuItems(QuickTagMenuItem, _data.RecentTagNames
            .Select(name => Tags.FirstOrDefault(tag => tag.Name == name))
            .Where(tag => tag is not null)
            .Cast<TagItem>()
            .Take(5));

        AddTagMenuItem.Items.Clear();
        BuildTagMenuItems(AddTagMenuItem, Tags.OrderBy(item => item.Name));
    }

    private List<AudioItem> GetTargetAudiosForTagging()
    {
        var selected = AudioGrid.SelectedItems.OfType<AudioItem>().ToList();
        if (selected.Count > 0) return selected;
        return SelectedAudio is null ? [] : [SelectedAudio];
    }

    private void BuildTagMenuItems(MenuItem menu, IEnumerable<TagItem> tags)
    {
        var targets = GetTargetAudiosForTagging();
        if (targets.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "请先选择音频", IsEnabled = false });
            return;
        }

        var tagList = tags.ToList();
        if (tagList.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "暂无标签", IsEnabled = false });
            return;
        }

        foreach (var tag in tagList)
        {
            var item = new MenuItem
            {
                Header = tag.Name,
                Tag = tag,
                IsCheckable = true,
                IsChecked = targets.All(audio => audio.Tags.Any(current => current.Name == tag.Name))
            };
            item.Click += AddTagFromMenu_Click;
            menu.Items.Add(item);
        }
    }

    private void AddTagFromMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: TagItem tag }) return;
        AddTagToAudios(GetTargetAudiosForTagging(), tag);
    }

    private void AddTagToAudios(IEnumerable<AudioItem> audios, TagItem tag)
    {
        var changed = false;
        foreach (var audio in audios)
        {
            if (audio.Tags.Any(item => item.Name == tag.Name)) continue;
            audio.Tags.Add(tag);
            audio.NotifyChanged();
            changed = true;
        }

        if (!changed) return;
        RememberRecentTag(tag);
        SaveData();
        ApplyFilter();
    }

    private void AddTagToAudio(AudioItem audio, TagItem tag)
    {
        AddTagToAudios([audio], tag);
    }

    private void RememberRecentTag(TagItem tag)
    {
        _data.RecentTagNames.RemoveAll(name => name == tag.Name);
        _data.RecentTagNames.Insert(0, tag.Name);
        if (_data.RecentTagNames.Count > 8)
        {
            _data.RecentTagNames.RemoveRange(8, _data.RecentTagNames.Count - 8);
        }
    }

    private void ExportTags_Click(object sender, RoutedEventArgs e)
    {
        SaveData();
        var path = _store.ExportTags(_data);
        System.Windows.MessageBox.Show($"已导出到：{path}", "SFXhome");
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        StartOrResumeSelectedAudio();
    }

    private void AudioGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        PlaySelectedAudio();
    }

    private void AudioGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_previewSelectionEnabled) return;
        if (e.LeftButton == MouseButtonState.Pressed) return;
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: AudioItem audio })
        {
            SelectedAudio = audio;
            return;
        }

        SelectedAudio = null;
    }

    private void AudioGrid_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_previewSelectionEnabled) return;
        if (e.LeftButton == MouseButtonState.Pressed) return;
        SelectedAudio = null;
    }

    private void TogglePreviewSelection_Click(object sender, RoutedEventArgs e)
    {
        _previewSelectionEnabled = !_previewSelectionEnabled;
        if (!_previewSelectionEnabled) SelectedAudio = null;
        ScanStatus = _previewSelectionEnabled ? "预选模式已开启" : "预选模式已关闭";
    }

    private void AudioGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: AudioItem audio })
        {
            _dragStartPoint = e.GetPosition(null);
            SelectedAudio = audio;
        }
    }

    private void AudioGrid_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is not { })
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed || SelectedAudio is null) return;
        if (!File.Exists(SelectedAudio.Path)) return;

        var position = e.GetPosition(null);
        if (Math.Abs(position.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var data = new System.Windows.DataObject();
        data.SetData(System.Windows.DataFormats.FileDrop, new[] { SelectedAudio.Path });
        System.Windows.DragDrop.DoDragDrop(this, data, System.Windows.DragDropEffects.Copy);
    }

    private void PlaySelectedAudio()
    {
        StartOrResumeSelectedAudio();
    }

    private void StartOrResumeSelectedAudio()
    {
        try
        {
            if (_playback.IsPaused && _playingAudio is not null && (_playingAudio == SelectedAudio || SelectedAudio is null))
            {
                _playback.Resume();
                _playerTimer.Start();
                return;
            }

            if (SelectedAudio is null) throw new InvalidOperationException("请先选择一个音频。");
            PlayAudio(SelectedAudio);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "SFXhome");
        }
    }

    private void PlayAudio(AudioItem audio)
    {
        EnsureWaveforms(audio);
        SelectedAudio = audio;
        _playingAudio = audio;
        PlayerPositionSeconds = 0;
        PlayerWaveformGeometry = audio.LargeWaveformGeometry;
        _playback.Play(audio);
        _playback.Volume = (float)Math.Clamp(VolumePercent / 100.0, 0, 1);
        _playerTimer.Start();
        RefreshPlayerDisplay();
        AudioGrid.ScrollIntoView(audio);
    }

    private void HandlePlaybackEnded()
    {
        var endedAudio = _playingAudio ?? SelectedAudio;
        if (endedAudio is null)
        {
            StopAfterPlaybackEnded();
            return;
        }

        if (SelectedPlaybackMode == "单循环")
        {
            PlayAudio(endedAudio);
            return;
        }

        var nextAudio = GetNextAudio(endedAudio, SelectedPlaybackMode == "列表循环");
        if (nextAudio is null)
        {
            StopAfterPlaybackEnded();
            return;
        }

        PlayAudio(nextAudio);
    }

    private AudioItem? GetNextAudio(AudioItem currentAudio, bool wrap)
    {
        if (FilteredAudio.Count == 0) return null;

        var currentIndex = FilteredAudio.IndexOf(currentAudio);
        if (currentIndex < 0)
        {
            return wrap ? FilteredAudio.FirstOrDefault() : null;
        }

        var nextIndex = currentIndex + 1;
        if (nextIndex < FilteredAudio.Count) return FilteredAudio[nextIndex];
        return wrap ? FilteredAudio.FirstOrDefault() : null;
    }

    private void StopAfterPlaybackEnded()
    {
        _playingAudio = null;
        PlayerPositionSeconds = 0;
        _playerTimer.Stop();
        RefreshPlayerDisplay();
    }

    private void TogglePlayPause()
    {
        if (_previewSelectionEnabled)
        {
            if (SelectedAudio is not null)
            {
                StartOrResumeSelectedAudio();
                return;
            }

            if (_playback.IsPlaying)
            {
                _playback.Pause();
                return;
            }

            if (_playback.IsPaused)
            {
                _playback.Resume();
                _playerTimer.Start();
            }

            return;
        }

        if (_playback.IsPlaying)
        {
            _playback.Pause();
            return;
        }

        StartOrResumeSelectedAudio();
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        _playback.Pause();
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        StopPlayback();
    }

    private void StopPlayback()
    {
        _playback.Stop();
        _playingAudio = null;
        PlayerPositionSeconds = 0;
        RefreshPlayerDisplay();
    }

    private void ProgressSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingProgress = false;
        _playback.Position = TimeSpan.FromSeconds(PlayerPositionSeconds);
    }

    private void ProgressSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingProgress = true;
    }

    private void RefreshPlaybackDuration()
    {
        if (_playback.Duration is { } duration)
        {
            PlayerDurationSeconds = duration.TotalSeconds;
        }
    }

    private void RefreshPlaybackPosition()
    {
        if (_isDraggingProgress) return;
        PlayerPositionSeconds = _playback.Position.TotalSeconds;
        RefreshPlaybackDuration();
        _playback.CheckEnded();
    }

    private void PlayerWaveform_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (PlayerDisplayAudio is null || PlayerDurationSeconds <= 0) return;
        if (sender is not FrameworkElement element || element.ActualWidth <= 0) return;

        var seconds = SecondsFromWaveformPoint(element, e.GetPosition(element).X);
        PlayerPositionSeconds = seconds;
        _playback.Position = TimeSpan.FromSeconds(seconds);
    }

    private void PlayerWaveform_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not FrameworkElement element || element.ActualWidth <= 0 || PlayerDisplayAudio is null)
        {
            IsWaveformHoverVisible = false;
            return;
        }

        var x = ClampWaveformX(e.GetPosition(element).X);
        _waveformHoverSeconds = SecondsFromWaveformPoint(element, x);
        WaveformHoverMargin = new Thickness(x, 0, 0, 0);
        IsWaveformHoverVisible = true;
        OnPropertyChanged(nameof(WaveformHoverTimeText));
    }

    private void PlayerWaveform_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _waveformHoverSeconds = null;
        IsWaveformHoverVisible = false;
        OnPropertyChanged(nameof(WaveformHoverTimeText));
    }

    private void PlayerWaveform_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _waveformDragStartPoint = e.GetPosition(null);
        _isDraggingWaveformSelection = HasSelection;
    }

    private void PlayerWaveform_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDraggingWaveformSelection || e.LeftButton != MouseButtonState.Pressed) return;
        if (PlayerDisplayAudio is null || !File.Exists(PlayerDisplayAudio.Path)) return;

        var position = e.GetPosition(null);
        if (Math.Abs(position.X - _waveformDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _waveformDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        try
        {
            var segmentPath = _segmentExporter.ExportSelection(PlayerDisplayAudio.Path, _inPointSeconds!.Value, _outPointSeconds!.Value);
            var data = new System.Windows.DataObject();
            data.SetData(System.Windows.DataFormats.FileDrop, new[] { segmentPath });
            System.Windows.DragDrop.DoDragDrop(this, data, System.Windows.DragDropEffects.Copy);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "SFXhome");
        }
        finally
        {
            _isDraggingWaveformSelection = false;
        }
    }

    private void PlayerWaveform_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 0)
        {
            _playerWaveformWidth = e.NewSize.Width;
            UpdatePlayerProgressVisual();
            UpdatePointVisuals();
        }
    }

    private void PlayerWaveform_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element || element.ActualWidth <= 0 || PlayerDisplayAudio is null) return;
        var x = ClampWaveformX(Mouse.GetPosition(element).X);
        _waveformHoverSeconds = SecondsFromWaveformPoint(element, x);
        WaveformHoverMargin = new Thickness(x, 0, 0, 0);
        IsWaveformHoverVisible = true;
        OnPropertyChanged(nameof(WaveformHoverTimeText));
    }

    private void SetInPoint_Click(object sender, RoutedEventArgs e)
    {
        SetInPoint();
    }

    private void SetOutPoint_Click(object sender, RoutedEventArgs e)
    {
        SetOutPoint();
    }

    private void ClearSelectionPoints_Click(object sender, RoutedEventArgs e)
    {
        ClearSelectionPoints();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
        {
            return;
        }

        if (e.Key == Key.Space)
        {
            TogglePlayPause();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.P)
        {
            StopPlayback();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.I)
        {
            SetInPoint();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.O)
        {
            SetOutPoint();
            e.Handled = true;
        }
    }

    private void SetInPoint()
    {
        _inPointSeconds = Math.Clamp(_waveformHoverSeconds ?? PlayerPositionSeconds, 0, PlayerDurationSeconds);
        if (_outPointSeconds is not null && _outPointSeconds <= _inPointSeconds) _outPointSeconds = null;
        UpdatePointVisuals();
        OnPropertyChanged(nameof(SelectionTimeText));
    }

    private void SetOutPoint()
    {
        _outPointSeconds = Math.Clamp(_waveformHoverSeconds ?? PlayerPositionSeconds, 0, PlayerDurationSeconds);
        if (_inPointSeconds is not null && _outPointSeconds <= _inPointSeconds)
        {
            (_inPointSeconds, _outPointSeconds) = (_outPointSeconds, _inPointSeconds);
        }

        UpdatePointVisuals();
        OnPropertyChanged(nameof(SelectionTimeText));
    }

    private void ClearSelectionPoints()
    {
        _inPointSeconds = null;
        _outPointSeconds = null;
        UpdatePointVisuals();
        OnPropertyChanged(nameof(SelectionTimeText));
    }

    private void UpdatePointVisuals()
    {
        var width = Math.Max(0, _playerWaveformWidth);
        InPointMargin = new Thickness(SecondsToWaveformX(_inPointSeconds ?? 0), 0, 0, 0);
        OutPointMargin = new Thickness(SecondsToWaveformX(_outPointSeconds ?? 0), 0, 0, 0);

        if (HasSelection)
        {
            var start = SecondsToWaveformX(_inPointSeconds!.Value);
            var end = SecondsToWaveformX(_outPointSeconds!.Value);
            SelectionMargin = new Thickness(start, 0, 0, 0);
            SelectionWidth = Math.Clamp(end - start, 0, width);
        }
        else
        {
            SelectionMargin = new Thickness(0);
            SelectionWidth = 0;
        }

        OnPropertyChanged(nameof(HasInPoint));
        OnPropertyChanged(nameof(HasOutPoint));
        OnPropertyChanged(nameof(HasSelection));
    }

    private double SecondsToWaveformX(double seconds)
    {
        if (PlayerDurationSeconds <= 0) return 0;
        var usableWidth = Math.Max(0, _playerWaveformWidth - PlayerWaveformInset * 2);
        return PlayerWaveformInset + Math.Clamp(seconds / PlayerDurationSeconds, 0, 1) * usableWidth;
    }

    private double SecondsFromWaveformPoint(FrameworkElement element, double x)
    {
        var usableWidth = Math.Max(1, element.ActualWidth - PlayerWaveformInset * 2);
        return (ClampWaveformX(x) - PlayerWaveformInset) / usableWidth * PlayerDurationSeconds;
    }

    private double ClampWaveformX(double x)
    {
        return Math.Clamp(x, PlayerWaveformInset, Math.Max(PlayerWaveformInset, _playerWaveformWidth - PlayerWaveformInset));
    }

    private static void OpenPathInExplorer(string path, bool selectFile)
    {
        try
        {
            if (selectFile)
            {
                if (!File.Exists(path))
                {
                    var parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent))
                    {
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{parent}\"") { UseShellExecute = true });
                        return;
                    }

                    System.Windows.MessageBox.Show("找不到这个音频文件。", "SFXhome");
                    return;
                }

                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return;
            }

            if (!Directory.Exists(path))
            {
                System.Windows.MessageBox.Show("找不到这个目录。", "SFXhome");
                return;
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show($"无法打开资源管理器：{exception.Message}", "SFXhome");
        }
    }

    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child is not null)
        {
            if (child is T match) return match;
            child = VisualTreeHelper.GetParent(child);
        }

        return null;
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        return TimeSpan.FromSeconds(seconds).ToString(@"m\:ss");
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        if (Dispatcher.CheckAccess())
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            if (propertyName is nameof(SelectedAudio))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayerTitle)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayerPath)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlayerTime)));
            }
            return;
        }

        Dispatcher.InvokeAsync(() => OnPropertyChanged(propertyName), DispatcherPriority.DataBind);
    }
}

