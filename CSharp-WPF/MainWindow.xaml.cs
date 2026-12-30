using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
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
    private const string DefaultThemeName = "默认皮肤";
    private const string DarkThemeName = "黑夜模式";
    private readonly AppStore _store;
    private readonly AudioScanner _scanner = new();
    private readonly PlaybackService _playback = new();
    private WaveformCacheService _waveformCache;
    private AudioSegmentExporter _segmentExporter;
    private readonly DispatcherTimer _playerTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<string, SkinDefinition> _skinPlugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _skinPluginFiles = new(StringComparer.OrdinalIgnoreCase);
    private AppData _data = new();
    private AudioItem? _selectedAudio;
    private AudioItem? _playingAudio;
    private AudioItem? _displayedAudio;
    private bool _compactColumns;
    private AudioItem? _contextMenuAudio;
    private readonly List<AudioItem> _contextMenuAudioTargets = [];
    private TagItem? _selectedTag;
    private TagItem? _tagToAssign;
    private DirectoryNode? _selectedDirectoryNode;
    private readonly Dictionary<string, int> _directoryAudioCounts = new(StringComparer.OrdinalIgnoreCase);
    private string _searchInputText = "";
    private string _searchText = "";
    private bool _favoritesOnly;
    private bool _isLoading = true;
    private bool _loadFailed;
    private bool _refreshingPage;
    private bool _isScanning;
    private string _scanStatus = "等待扫描";
    private string _newTagName = "";
    private int _filteredAudioTotalCount;
    private int _currentAudioPage = 1;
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
    private bool _previewSelectionEnabled;
    private bool _isLoopEnabled;
    private bool _settingsLoopEnabled;
    private string _selectedLoopMode = "列表循环";
    private string _settingsLanguage = "中文";
    private string _settingsTheme = DefaultThemeName;
    private string _settingsListDisplayStyle = "标准列表";
    private string _settingsCacheFolderPath = "";
    private bool _settingsShowIndex = true;
    private bool _settingsShowTitle = true;
    private bool _settingsShowDuration = true;
    private bool _settingsShowFormat = true;
    private bool _settingsShowWaveform = true;
    private bool _settingsShowFileSize;
    private bool _settingsShowStatus = true;
    private bool _settingsShowListSeparators = true;
    private bool _darkTextThemeApplied;
    private readonly Dictionary<TextBlock, System.Windows.Media.Brush> _defaultTextForegrounds = [];
    private string _settingsNewFileExtension = "";
    private string? _settingsSelectedSupportedFormat;
    private string _activeCacheRoot = "";
    private System.Windows.Point _settingsDragStartPoint;
    private double _settingsDragStartHorizontalOffset;
    private double _settingsDragStartVerticalOffset;
    private bool _isDraggingSettingsPopup;
    private const double PlayerWaveformInset = 6;
    private int _waveformRequestVersion;
    private int _playerWaveformRequestVersion;
    private const int MaxVisibleRows = 300;
    private const int MaxPreviewWaveforms = 24;

    private readonly record struct ThemePalette(
        bool IsCustomTextTheme,
        string AppBackground,
        string PanelBackground,
        string InputBackground,
        string Border,
        string GridLine,
        string PrimaryText,
        string SecondaryText,
        string Accent,
        string SelectedBackground,
        string AlternateRowBackground);

    public ObservableCollection<LibraryFolder> Libraries { get; } = [];
    public ObservableCollection<DirectoryNode> DirectoryTree { get; } = [];
    public ObservableCollection<TagItem> Tags { get; } = [];
    public ObservableCollection<AudioItem> AudioFiles { get; } = [];
    public ObservableCollection<AudioItem> FilteredAudio { get; } = [];
    public ObservableCollection<string> Languages { get; } = ["中文", "ENGLISH"];
    public ObservableCollection<string> Themes { get; } = [];
    public ObservableCollection<string> ListDisplayStyles { get; } = ["紧凑列表", "标准列表", "大波形列表"];
    public ObservableCollection<string> SettingsSupportedFormats { get; } = [];
    public MainWindow() : this(new AppStore()) { }

    internal MainWindow(AppStore store)
    {
        _store = store;
        InitializeComponent();
        SetWindowIcon();
        _waveformCache = new WaveformCacheService(null);
        _segmentExporter = new AudioSegmentExporter(null);
        RefreshSkinPlugins();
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
        _searchTimer.Tick += (_, _) => CommitSearch();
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
        set
        {
            if (SetField(ref _scanStatus, value) && !CanEditLibrary) OnPropertyChanged(nameof(EmptyHint));
        }
    }

    public string SearchInputText
    {
        get => _searchInputText;
        set
        {
            if (!SetField(ref _searchInputText, value)) return;
            _searchTimer.Stop();
            if (value.Length == 0) CommitSearch();
            else _searchTimer.Start();
        }
    }

    public bool FavoritesOnly
    {
        get => _favoritesOnly;
        set
        {
            if (SetField(ref _favoritesOnly, value)) ApplyFilter();
        }
    }

    public bool CanEditLibrary => !_isLoading && !_loadFailed && !_isScanning;
    public bool CanUseEmptyAction => _loadFailed || CanEditLibrary;
    public bool CanScan => CanEditLibrary && Libraries.Count > 0;
    public bool HasFilters => _selectedDirectoryPath is not null || SelectedTag is not null || FavoritesOnly || _searchText.Length > 0;
    public bool HasMultiplePages => TotalAudioPages > 1;
    public bool IsListEmpty => FilteredAudioTotalCount == 0;
    public string EmptyTitle => _loadFailed ? "无法读取音频库" :
        _isLoading ? "正在读取音频库" : _isScanning ? "正在扫描音频" :
        Libraries.Count == 0 ? "添加第一个音频库" : HasFilters ? "没有符合条件的音频" :
        AudioFiles.Count > 0 ? "音频暂不可用" : "音频库中没有音频";
    public string EmptyHint => !CanEditLibrary ? ScanStatus :
        Libraries.Count == 0 ? "选择存放音效的文件夹，即可查看波形和试听。" :
        FavoritesOnly && !AudioFiles.Any(a => a.IsFavorite) ? "点击文件旁的星标，就能在这里找到它。" :
        HasFilters ? "试试其他关键词，或清除筛选查看全部音频。" :
        AudioFiles.Count > 0 ? "已保留标注。请检查磁盘连接和识别格式，然后重新扫描。" :
        "请检查文件夹和设置中的识别格式，然后重新扫描。";
    public string EmptyAction => _loadFailed ? "重试读取" :
        Libraries.Count == 0 ? "添加音频库" : HasFilters ? "清除筛选" : "重新扫描";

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
            if (!SetField(ref _selectedAudio, value) || _refreshingPage) return;
            RefreshPlayerDisplay();
        }
    }

    public string ResultSummary => $"{FilteredAudioTotalCount:N0} 个音频";
    public int FilteredAudioTotalCount
    {
        get => _filteredAudioTotalCount;
        set
        {
            if (!SetField(ref _filteredAudioTotalCount, value)) return;
            OnPropertyChanged(nameof(ResultSummary));
            RefreshAudioPageDisplay();
        }
    }
    public int TotalAudioPages => Math.Max(1, (int)Math.Ceiling((double)FilteredAudioTotalCount / MaxVisibleRows));
    public string AudioPageSummary => $"{CurrentAudioPage:N0} / {TotalAudioPages:N0}";
    public bool CanGoPreviousAudioPage => CurrentAudioPage > 1;
    public bool CanGoNextAudioPage => CurrentAudioPage < TotalAudioPages;

    public int CurrentAudioPage
    {
        get => _currentAudioPage;
        set
        {
            var page = Math.Clamp(value, 1, TotalAudioPages);
            if (!SetField(ref _currentAudioPage, page)) return;
            RefreshAudioPageDisplay();
        }
    }
    public string SelectedDirectoryTitle => string.Join("  /  ", new[]
    {
        _selectedDirectoryPath is null ? "全部目录" : new DirectoryInfo(_selectedDirectoryPath).Name,
        SelectedTag?.Name,
        FavoritesOnly ? "收藏" : null
    }.Where(part => part is not null));
    public string DirectoryHint => (_selectedDirectoryPath ?? "全部目录") +
        (SelectedTag is null ? "" : $"\n标签：{SelectedTag.Name}") + (FavoritesOnly ? "\n只看收藏" : "");
    public double DirectoryLabelWidth => Math.Max(40, DirectoryTreeView.ActualWidth - 86);
    public AudioItem? PlayerDisplayAudio => _playingAudio ?? SelectedAudio;
    public string PlayerTitle => PlayerDisplayAudio?.Name ?? "未选择音频";
    public string PlayerPath => PlayerDisplayAudio?.Path ?? "请选择列表中的音频";
    public bool HasPlayerAudio => PlayerDisplayAudio is not null;
    public string PlayerTime => !HasPlayerAudio ? "0:00 / 0:00" :
        $"{AudioItem.FormatTime(PlayerPositionSeconds, PlayerDurationSeconds < 1)} / {AudioItem.FormatTime(PlayerDurationSeconds)}";
    public string WaveformHoverTimeText => !HasPlayerAudio ? "" : AudioItem.FormatTime(_waveformHoverSeconds ?? PlayerPositionSeconds, true);
    public string SelectionTimeText
    {
        get
        {
            if (_inPointSeconds is null && _outPointSeconds is null) return "I 入点  ·  O 出点";
            var start = _inPointSeconds is null ? "--" : AudioItem.FormatTime(_inPointSeconds.Value, true);
            var end = _outPointSeconds is null ? "--" : AudioItem.FormatTime(_outPointSeconds.Value, true);
            return $"{start} – {end}";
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

    public bool IsLoopEnabled
    {
        get => _isLoopEnabled;
        set
        {
            if (!SetField(ref _isLoopEnabled, value)) return;
            RefreshLoopModeDisplay();
        }
    }

    public bool SettingsLoopEnabled
    {
        get => _settingsLoopEnabled;
        set => SetField(ref _settingsLoopEnabled, value);
    }

    public string SettingsLanguage
    {
        get => _settingsLanguage;
        set => SetField(ref _settingsLanguage, value);
    }

    public string SettingsTheme
    {
        get => _settingsTheme;
        set => SetField(ref _settingsTheme, value);
    }

    public string SettingsListDisplayStyle
    {
        get => _settingsListDisplayStyle;
        set => SetField(ref _settingsListDisplayStyle, value);
    }

    public string SettingsCacheFolderPath
    {
        get => _settingsCacheFolderPath;
        set => SetField(ref _settingsCacheFolderPath, value);
    }

    public bool SettingsShowIndex
    {
        get => _settingsShowIndex;
        set => SetField(ref _settingsShowIndex, value);
    }

    public bool SettingsShowTitle
    {
        get => _settingsShowTitle;
        set => SetField(ref _settingsShowTitle, value);
    }

    public bool SettingsShowDuration
    {
        get => _settingsShowDuration;
        set => SetField(ref _settingsShowDuration, value);
    }

    public bool SettingsShowFormat
    {
        get => _settingsShowFormat;
        set => SetField(ref _settingsShowFormat, value);
    }

    public bool SettingsShowWaveform
    {
        get => _settingsShowWaveform;
        set => SetField(ref _settingsShowWaveform, value);
    }

    public bool SettingsShowFileSize
    {
        get => _settingsShowFileSize;
        set => SetField(ref _settingsShowFileSize, value);
    }

    public bool SettingsShowStatus
    {
        get => _settingsShowStatus;
        set => SetField(ref _settingsShowStatus, value);
    }

    public bool SettingsShowListSeparators
    {
        get => _settingsShowListSeparators;
        set => SetField(ref _settingsShowListSeparators, value);
    }

    public string SettingsNewFileExtension
    {
        get => _settingsNewFileExtension;
        set => SetField(ref _settingsNewFileExtension, value);
    }

    public string? SettingsSelectedSupportedFormat
    {
        get => _settingsSelectedSupportedFormat;
        set => SetField(ref _settingsSelectedSupportedFormat, value);
    }

    public string SelectedLoopMode
    {
        get => _selectedLoopMode;
        set
        {
            if (!SetField(ref _selectedLoopMode, value)) return;
            RefreshLoopModeDisplay();
        }
    }

    public Visibility IsLoopOffIconVisible => IsLoopEnabled ? Visibility.Collapsed : Visibility.Visible;
    public Visibility IsSingleLoopIconVisible => IsLoopEnabled && SelectedLoopMode == "单循环" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsListLoopIconVisible => IsLoopEnabled && SelectedLoopMode == "列表循环" ? Visibility.Visible : Visibility.Collapsed;
    public System.Windows.Media.Brush LoopButtonBackground => IsLoopEnabled ? BrushFrom("#007AFF") : BrushFrom("#F5F5F7");
    public System.Windows.Media.Brush LoopButtonForeground => IsLoopEnabled ? System.Windows.Media.Brushes.White : BrushFrom("#6E6E73");
    public System.Windows.Media.Brush LoopButtonBorderBrush => IsLoopEnabled ? BrushFrom("#007AFF") : BrushFrom("#DADAE0");
    public System.Windows.Media.Brush LoopButtonHaloBrush => IsLoopEnabled ? BrushFrom("#33FFFFFF") : BrushFrom("#FFEFF1F5");
    public System.Windows.Media.Brush LoopButtonHoverBackground => IsLoopEnabled ? BrushFrom("#1D8CFF") : BrushFrom("#ECECF1");
    public System.Windows.Media.Brush LoopButtonHoverBorderBrush => IsLoopEnabled ? BrushFrom("#1D8CFF") : BrushFrom("#C7C7CC");
    public System.Windows.Media.Brush LoopButtonPressedBackground => IsLoopEnabled ? BrushFrom("#006EDB") : BrushFrom("#DADAE0");
    public System.Windows.Media.Brush LoopButtonPressedBorderBrush => IsLoopEnabled ? BrushFrom("#006EDB") : BrushFrom("#B8B8BF");
    public string LoopButtonToolTip => !IsLoopEnabled
        ? "关闭循环，点击切换为单循环"
        : SelectedLoopMode == "单循环"
            ? "单循环，点击切换为列表循环"
            : "列表循环，点击关闭循环";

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
            if (!SetField(ref _playerDurationSeconds, value > 0 ? value : 1)) return;
            OnPropertyChanged(nameof(PlayerTime));
            UpdatePlayerProgressVisual();
            UpdatePointVisuals();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        UpdateResponsiveLayout(ActualWidth > 0 ? ActualWidth : Width);
        // Let the grid measure its viewport before applying column visibility and star widths.
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Loaded);
        await LoadIndexAsync();
    }

    private async Task LoadIndexAsync()
    {
        _isLoading = true;
        _loadFailed = false;
        ScanStatus = "正在加载索引缓存...";
        RefreshLibraryState();

        try
        {
            var loadedData = await Task.Run(_store.Load);
            LoadData(loadedData);
            ScanStatus = Libraries.Count == 0 ? "添加文件夹后自动扫描" : $"已加载 {AudioFiles.Count:N0} 条索引";
        }
        catch (Exception exception)
        {
            _loadFailed = true;
            ScanStatus = $"已暂停写入。{exception.Message}";
        }
        finally
        {
            _isLoading = false;
            RefreshLibraryState();
        }
    }

    private void LoadData(AppData loadedData)
    {
        _data = loadedData;
        _data.Settings ??= new AppSettings();
        EnsureSupportedFormats();
        Libraries.Clear();
        Tags.Clear();
        AudioFiles.Clear();

        foreach (var library in _data.Libraries) Libraries.Add(library);
        foreach (var tag in _data.Tags) Tags.Add(tag);
        foreach (var audio in _data.AudioFiles) AudioFiles.Add(audio);

        TagToAssign = Tags.FirstOrDefault();
        LoadSettingsToUi();
        ApplySavedSettingsToApp();
        RebuildDirectoryTree();
        ApplyFilter();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        SidebarColumn.MaxWidth = Math.Max(192, width - 520);

        MainContentGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        SidebarRow.Height = new GridLength(1, GridUnitType.Star);
        ContentRow.Height = new GridLength(0);
        Grid.SetColumn(SidebarPanel, 0);
        Grid.SetRow(SidebarPanel, 0);
        Grid.SetColumn(FileListPanel, 2);
        Grid.SetRow(FileListPanel, 0);
    }

    private void DirectoryTree_SizeChanged(object sender, SizeChangedEventArgs e) =>
        OnPropertyChanged(nameof(DirectoryLabelWidth));

    private void AudioGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 700;
        if (_compactColumns == compact) return;
        _compactColumns = compact;
        FavoriteColumn.Width = new DataGridLength(compact ? 44 : 56);
        IndexColumn.Width = new DataGridLength(compact ? 44 : 60);
        FileNameColumn.MinWidth = compact ? 108 : 160;
        WaveformColumn.MinWidth = compact ? 76 : 140;
        FormatColumn.Width = new DataGridLength(compact ? 48 : 80);
        DurationColumn.Width = new DataGridLength(compact ? 76 : 90);
        StatusColumn.Width = new DataGridLength(compact ? 52 : 90);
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
        var expandedPaths = CaptureExpandedDirectoryPaths();
        RebuildDirectoryAudioCounts();
        DirectoryTree.Clear();
        foreach (var library in Libraries)
        {
            DirectoryTree.Add(CreateDirectoryNode(library.Path, library.Name, 2, expandedPaths));
        }
    }

    private HashSet<string> CaptureExpandedDirectoryPaths()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in DirectoryTree)
        {
            CaptureExpandedDirectoryPaths(node, paths);
        }

        return paths;
    }

    private static void CaptureExpandedDirectoryPaths(DirectoryNode node, HashSet<string> paths)
    {
        if (node.IsExpanded) paths.Add(node.Path);
        foreach (var child in node.Children)
        {
            CaptureExpandedDirectoryPaths(child, paths);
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
            // Each ancestor counts the file once, independent of parent/child library order.
            var current = Path.GetDirectoryName(audio.Path);
            while (!string.IsNullOrWhiteSpace(current))
            {
                _directoryAudioCounts.TryGetValue(current, out var count);
                _directoryAudioCounts[current] = count + 1;
                current = Path.GetDirectoryName(current);
            }
        }
    }

    private DirectoryNode CreateDirectoryNode(string path, string fallbackName, int depth, HashSet<string> expandedPaths)
    {
        var node = new DirectoryNode
        {
            Name = string.IsNullOrWhiteSpace(fallbackName)
                ? (Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)) ?? path)
                : fallbackName,
            Path = path,
            AudioCount = CountAudioUnder(path),
            IsExpanded = expandedPaths.Contains(path)
        };

        if (depth <= 0 || !Directory.Exists(path)) return node;

        try
        {
            foreach (var child in Directory.EnumerateDirectories(path).OrderBy(Path.GetFileName).Take(80))
            {
                if (IsDirectoryExcluded(child)) continue;
                node.Children.Add(CreateDirectoryNode(child, Path.GetFileName(child), depth - 1, expandedPaths));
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

    private void ApplyFilter(bool resetPage = true)
    {
        _waveformRequestVersion++;
        var query = _searchText;
        var filtered = AudioFiles.Where(item =>
        {
            if (item.Status == "missing" || (FavoritesOnly && !item.IsFavorite)) return false;
            if (!string.IsNullOrWhiteSpace(_selectedDirectoryPath)
                && !IsUnderDirectory(item.Path, _selectedDirectoryPath))
            {
                return false;
            }

            if (IsDirectoryExcluded(item.Path)) return false;
            if (SelectedTag is not null && item.Tags.All(tag => tag.Name != SelectedTag.Name)) return false;
            if (query.Length == 0) return true;
            return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
        }).OrderBy(item => item.Name).ToList();

        FilteredAudioTotalCount = filtered.Count;
        if (resetPage)
        {
            CurrentAudioPage = 1;
        }
        else if (CurrentAudioPage > TotalAudioPages)
        {
            CurrentAudioPage = TotalAudioPages;
        }

        var startIndex = (CurrentAudioPage - 1) * MaxVisibleRows;
        var visibleItems = filtered.Skip(startIndex).Take(MaxVisibleRows).ToList();

        var selection = SelectedAudio;
        _refreshingPage = true;
        try
        {
            FilteredAudio.Clear();
            for (var index = 0; index < visibleItems.Count; index++)
            {
                var item = visibleItems[index];
                item.DisplayIndex = startIndex + index + 1;
                item.NotifyChanged();
                FilteredAudio.Add(item);
            }
            SelectedAudio = selection is not null && visibleItems.Contains(selection) ? selection : null;
        }
        finally
        {
            _refreshingPage = false;
        }
        RefreshPlayerDisplay();
        RefreshAudioPageDisplay();
        RefreshLibraryState();
    }

    private void RefreshLibraryState()
    {
        OnPropertyChanged(nameof(CanEditLibrary));
        OnPropertyChanged(nameof(CanUseEmptyAction));
        OnPropertyChanged(nameof(CanScan));
        OnPropertyChanged(nameof(HasFilters));
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(EmptyAction));
        OnPropertyChanged(nameof(SelectedDirectoryTitle));
        OnPropertyChanged(nameof(DirectoryHint));
    }

    private void RefreshAudioPageDisplay()
    {
        OnPropertyChanged(nameof(HasMultiplePages));
        OnPropertyChanged(nameof(TotalAudioPages));
        OnPropertyChanged(nameof(AudioPageSummary));
        OnPropertyChanged(nameof(CanGoPreviousAudioPage));
        OnPropertyChanged(nameof(CanGoNextAudioPage));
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
        const double waveformHeight = 46;
        var usableWidth = Math.Max(0, _playerWaveformWidth - PlayerWaveformInset * 2);
        var percent = PlayerDurationSeconds <= 0
            ? 0
            : Math.Clamp(PlayerPositionSeconds / PlayerDurationSeconds, 0, 1);
        PlayerProgressWidth = PlayerWaveformInset + usableWidth * percent;
        PlayerProgressClip = new Rect(0, 0, PlayerProgressWidth - PlayerWaveformInset, waveformHeight);
    }

    private void RefreshPlayerDisplay()
    {
        if (!ReferenceEquals(_displayedAudio, PlayerDisplayAudio))
        {
            _displayedAudio = PlayerDisplayAudio;
            _waveformHoverSeconds = null;
            IsWaveformHoverVisible = false;
            PlayerPositionSeconds = 0;
            ClearSelectionPoints();
        }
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
        OnPropertyChanged(nameof(HasPlayerAudio));
        OnPropertyChanged(nameof(WaveformHoverTimeText));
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
        if (!CanEditLibrary) return;
        if (path.Length == 0 || !Directory.Exists(path))
        {
            System.Windows.MessageBox.Show("请选择一个存在的目录。", "SFXhome");
            return;
        }

        var name = new DirectoryInfo(path).Name;
        _data.ExcludedDirectoryPaths.RemoveAll(excluded => IsSameOrUnderDirectory(excluded, path));
        ResetFilters(path);

        if (Libraries.Any(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            await ScanLibrariesAsync([Libraries.First(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase))]);
            return;
        }

        Libraries.Add(new LibraryFolder { Name = name, Path = path });
        RebuildDirectoryTree();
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
        if (!CanEditLibrary) return;
        _isScanning = true;
        RefreshLibraryState();
        ScanStatus = "扫描中...";
        var libraries = librariesToScan.ToList();
        var files = AudioFiles.ToList();
        try
        {
            var progress = new Progress<string>(path =>
            {
                if (_isScanning) ScanStatus = $"正在扫描：{Path.GetFileName(path)}";
            });
            var result = await Task.Run(() => _scanner.Scan(
                libraries, files, progress, _data.ExcludedDirectoryPaths, _data.Settings.SupportedFormats));

            AudioFiles.Clear();
            foreach (var item in files) AudioFiles.Add(item);

            RebuildDirectoryTree();
            ApplyFilter();
            SaveData();
            ScanStatus = $"新增 {result.Added} · 更新 {result.Updated} · 移出索引 {result.Removed}" +
                (result.Missing > 0 ? $" · 暂不可用 {result.Missing}（已保留）" : "") +
                (result.Errors > 0 ? $" · 读取失败 {result.Errors}" : "");
        }
        catch (Exception exception)
        {
            ScanStatus = "扫描或保存失败，请重试";
            System.Windows.MessageBox.Show($"{ScanStatus}\n{exception.Message}", "SFXhome");
        }
        finally
        {
            _isScanning = false;
            RefreshLibraryState();
        }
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

    private void RenameDirectory(DirectoryNode node)
    {
        var oldPath = node.Path;
        if (!Directory.Exists(oldPath))
        {
            System.Windows.MessageBox.Show("这个目录在硬盘上不存在，无法重命名。", "SFXhome");
            return;
        }

        var parentPath = Directory.GetParent(oldPath)?.FullName;
        if (string.IsNullOrWhiteSpace(parentPath))
        {
            System.Windows.MessageBox.Show("不能重命名磁盘根目录。", "SFXhome");
            return;
        }

        var newName = PromptForName("重命名目录", "目录名称", node.Name);
        if (newName is null) return;
        newName = newName.Trim();

        if (!ValidateFileSystemName(newName, "目录名称")) return;

        var newPath = Path.Combine(parentPath, newName);
        if (oldPath.Equals(newPath, StringComparison.OrdinalIgnoreCase)) return;
        if (Directory.Exists(newPath) || File.Exists(newPath))
        {
            System.Windows.MessageBox.Show("同一位置已经有这个名称，无法重命名。", "SFXhome");
            return;
        }

        try
        {
            Directory.Move(oldPath, newPath);
            UpdateDirectoryPathInIndex(oldPath, newPath);
            SaveData();
            RebuildDirectoryTree();
            ApplyFilter();
            ScanStatus = $"已重命名目录：{newName}";
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show($"目录重命名失败：{exception.Message}", "SFXhome");
        }
    }

    private void UpdateDirectoryPathInIndex(string oldPath, string newPath)
    {
        foreach (var library in Libraries.Where(item => IsSameOrUnderDirectory(item.Path, oldPath)))
        {
            library.Path = ReplacePathPrefix(library.Path, oldPath, newPath);
            if (library.Path.Equals(newPath, StringComparison.OrdinalIgnoreCase))
            {
                library.Name = Path.GetFileName(newPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? library.Name;
            }
        }

        foreach (var audio in AudioFiles.Where(item => IsUnderDirectory(item.Path, oldPath)))
        {
            audio.Path = ReplacePathPrefix(audio.Path, oldPath, newPath);
            audio.NotifyChanged();
        }

        for (var index = 0; index < _data.ExcludedDirectoryPaths.Count; index++)
        {
            var excludedPath = _data.ExcludedDirectoryPaths[index];
            if (IsSameOrUnderDirectory(excludedPath, oldPath))
            {
                _data.ExcludedDirectoryPaths[index] = ReplacePathPrefix(excludedPath, oldPath, newPath);
            }
        }

        if (!string.IsNullOrWhiteSpace(_selectedDirectoryPath)
            && IsSameOrUnderDirectory(_selectedDirectoryPath, oldPath))
        {
            _selectedDirectoryPath = ReplacePathPrefix(_selectedDirectoryPath, oldPath, newPath);
        }

        if (_selectedDirectoryNode is not null && IsSameOrUnderDirectory(_selectedDirectoryNode.Path, oldPath))
        {
            _selectedDirectoryNode.Path = ReplacePathPrefix(_selectedDirectoryNode.Path, oldPath, newPath);
            _selectedDirectoryNode.Name = Path.GetFileName(_selectedDirectoryNode.Path) ?? _selectedDirectoryNode.Name;
        }
    }

    private void DirectoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not DirectoryNode node) return;
        _selectedDirectoryNode = node;
        if (_selectedDirectoryPath == node.Path) return;
        _selectedDirectoryPath = node.Path;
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

    private void RenameSelectedDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDirectoryNode is null) return;
        RenameDirectory(_selectedDirectoryNode);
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

    private void Search_Click(object sender, RoutedEventArgs e)
    {
        CommitSearch();
    }

    private void SearchBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ClearSearch_Click(sender, e);
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter) return;
        CommitSearch();
        e.Handled = true;
    }

    private void CommitSearch()
    {
        _searchTimer.Stop();
        var query = SearchInputText.Trim();
        if (_searchText == query) return;
        _searchText = query;
        ApplyFilter();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchInputText = "";
        SearchBox.Focus();
    }

    private void ClearFilters_Click(object sender, RoutedEventArgs e) => ResetFilters();

    private void ResetFilters(string? folder = null)
    {
        _searchTimer.Stop();
        _searchText = "";
        SearchInputText = "";
        SetField(ref _favoritesOnly, false, nameof(FavoritesOnly));
        SetField(ref _selectedTag, null, nameof(SelectedTag));
        _selectedDirectoryPath = folder;
        _selectedDirectoryNode = null;
        foreach (var item in FindVisualChildren<TreeViewItem>(DirectoryTreeView).Where(item => item.IsSelected))
            item.IsSelected = false;
        ApplyFilter();
    }

    private async void EmptyAction_Click(object sender, RoutedEventArgs e)
    {
        if (_loadFailed) await LoadIndexAsync();
        else if (Libraries.Count == 0) ChooseFolder_Click(sender, e);
        else if (HasFilters) ResetFilters();
        else Scan_Click(sender, e);
    }

    private void Favorite_Click(object sender, RoutedEventArgs e)
    {
        if (!CanEditLibrary || sender is not FrameworkElement { DataContext: AudioItem audio }) return;
        audio.IsFavorite = !audio.IsFavorite;
        try
        {
            SaveData();
        }
        catch (Exception exception)
        {
            audio.IsFavorite = !audio.IsFavorite;
            System.Windows.MessageBox.Show($"无法保存收藏：{exception.Message}", "SFXhome");
            return;
        }
        if (FavoritesOnly) ApplyFilter(resetPage: false);
    }

    private void PreviousAudioPage_Click(object sender, RoutedEventArgs e)
    {
        if (!CanGoPreviousAudioPage) return;
        CurrentAudioPage--;
        ApplyFilter(resetPage: false);
    }

    private void NextAudioPage_Click(object sender, RoutedEventArgs e)
    {
        if (!CanGoNextAudioPage) return;
        CurrentAudioPage++;
        ApplyFilter(resetPage: false);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        LoadSettingsToUi();
        SettingsPopup.IsOpen = true;
    }

    private void CloseSettings_Click(object sender, RoutedEventArgs e)
    {
        CancelSettings();
    }

    private void ApplySettings_Click(object sender, RoutedEventArgs e)
    {
        ApplySettings();
    }

    private void CancelSettings_Click(object sender, RoutedEventArgs e)
    {
        CancelSettings();
    }

    private void ConfirmSettings_Click(object sender, RoutedEventArgs e)
    {
        ApplySettings();
        SettingsPopup.IsOpen = false;
    }

    private void ApplySettings()
    {
        SaveSettingsFromUi();
        ApplySavedSettingsToApp();
        SaveData();
    }

    private void CancelSettings()
    {
        LoadSettingsToUi();
        SettingsPopup.IsOpen = false;
    }

    private void AddSupportedFormat_Click(object sender, RoutedEventArgs e)
    {
        var extension = NormalizeExtension(SettingsNewFileExtension);
        if (extension.Length == 0)
        {
            System.Windows.MessageBox.Show("请输入文件扩展名，例如 .mp3。", "SFXhome");
            return;
        }

        if (SettingsSupportedFormats.Any(item => item.Equals(extension, StringComparison.OrdinalIgnoreCase)))
        {
            SettingsSelectedSupportedFormat = SettingsSupportedFormats.First(item => item.Equals(extension, StringComparison.OrdinalIgnoreCase));
            SettingsNewFileExtension = "";
            return;
        }

        SettingsSupportedFormats.Add(extension);
        SettingsSelectedSupportedFormat = extension;
        SettingsNewFileExtension = "";
    }

    private void RemoveSupportedFormat_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsSelectedSupportedFormat is null) return;
        if (SettingsSupportedFormats.Count <= 1)
        {
            System.Windows.MessageBox.Show("至少保留一种识别格式。", "SFXhome");
            return;
        }

        SettingsSupportedFormats.Remove(SettingsSelectedSupportedFormat);
        SettingsSelectedSupportedFormat = SettingsSupportedFormats.FirstOrDefault();
    }

    private void AddSkinFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择皮肤插件文件",
            Filter = "SFXhome 皮肤 (*.sfxskin.json;*.json)|*.sfxskin.json;*.json"
        };

        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var skin = LoadSkinFile(dialog.FileName);
            if (Themes.Contains(skin.Name))
            {
                System.Windows.MessageBox.Show("已经存在同名皮肤，请修改皮肤文件里的 Name 后再添加。", "SFXhome");
                return;
            }

            var targetPath = GetUniqueSkinPath(dialog.FileName, skin.Name);
            File.Copy(dialog.FileName, targetPath, overwrite: false);
            RefreshSkinPlugins();
            SettingsTheme = skin.Name;
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show($"无法添加皮肤文件：{exception.Message}", "SFXhome");
        }
    }

    private void DeleteSelectedSkin_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsTheme is DefaultThemeName or DarkThemeName)
        {
            System.Windows.MessageBox.Show("内置皮肤不能删除。", "SFXhome");
            return;
        }

        if (!_skinPluginFiles.TryGetValue(SettingsTheme, out var skinPath))
        {
            System.Windows.MessageBox.Show("请选择一个已上传的皮肤文件。", "SFXhome");
            return;
        }

        var result = System.Windows.MessageBox.Show(
            $"确定删除皮肤“{SettingsTheme}”吗？文件会从皮肤目录移除。",
            "SFXhome",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            File.Delete(skinPath);
            RefreshSkinPlugins();
            SettingsTheme = DefaultThemeName;
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show($"无法删除皮肤文件：{exception.Message}", "SFXhome");
        }
    }

    private void LoadSettingsToUi()
    {
        var settings = _data.Settings;
        SettingsLanguage = Languages.Contains(settings.Language) ? settings.Language : "中文";
        SettingsLoopEnabled = settings.IsLoopEnabled;
        SettingsTheme = Themes.Contains(settings.Theme) ? settings.Theme : DefaultThemeName;
        SettingsListDisplayStyle = ListDisplayStyles.Contains(settings.ListDisplayStyle) ? settings.ListDisplayStyle : "标准列表";
        SettingsCacheFolderPath = settings.CacheFolderPath ?? "";
        SettingsShowIndex = settings.ShowIndex;
        SettingsShowTitle = settings.ShowTitle;
        SettingsShowDuration = settings.ShowDuration;
        SettingsShowFormat = settings.ShowFormat;
        SettingsShowWaveform = settings.ShowWaveform;
        SettingsShowFileSize = settings.ShowFileSize;
        SettingsShowStatus = settings.ShowStatus;
        SettingsShowListSeparators = settings.ShowListSeparators;
        SettingsSupportedFormats.Clear();
        foreach (var extension in settings.SupportedFormats.Select(NormalizeExtension).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            SettingsSupportedFormats.Add(extension);
        }
        if (SettingsSupportedFormats.Count == 0) SettingsSupportedFormats.Add(".mp3");
        SettingsSelectedSupportedFormat = SettingsSupportedFormats.FirstOrDefault();
        SettingsNewFileExtension = "";
    }

    private void SaveSettingsFromUi()
    {
        _data.Settings.Language = SettingsLanguage;
        _data.Settings.IsLoopEnabled = SettingsLoopEnabled;
        _data.Settings.Theme = SettingsTheme;
        _data.Settings.ListDisplayStyle = SettingsListDisplayStyle;
        _data.Settings.CacheFolderPath = SettingsCacheFolderPath.Trim();
        _data.Settings.ShowIndex = SettingsShowIndex;
        _data.Settings.ShowTitle = SettingsShowTitle;
        _data.Settings.ShowDuration = SettingsShowDuration;
        _data.Settings.ShowFormat = SettingsShowFormat;
        _data.Settings.ShowWaveform = SettingsShowWaveform;
        _data.Settings.ShowFileSize = SettingsShowFileSize;
        _data.Settings.ShowStatus = SettingsShowStatus;
        _data.Settings.ShowListSeparators = SettingsShowListSeparators;
        _data.Settings.SupportedFormats = SettingsSupportedFormats
            .Select(NormalizeExtension)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .ToList();
        EnsureSupportedFormats();
    }

    private void ApplySavedSettingsToApp()
    {
        IsLoopEnabled = _data.Settings.IsLoopEnabled;
        RefreshCacheServices();
        ApplyListSettings();
        ApplyThemeSettings();
    }

    private void RefreshCacheServices()
    {
        var cacheRoot = CachePathService.ResolveCacheRoot(_data.Settings.CacheFolderPath);
        var cachePathChanged = !_activeCacheRoot.Equals(cacheRoot, StringComparison.OrdinalIgnoreCase);
        _waveformCache = new WaveformCacheService(cacheRoot);
        _segmentExporter = new AudioSegmentExporter(cacheRoot);

        if (!cachePathChanged) return;
        _activeCacheRoot = cacheRoot;
        ClearWaveformMemoryCache();
    }

    private void ClearWaveformMemoryCache()
    {
        foreach (var audio in AudioFiles)
        {
            audio.WaveformGeometry = null;
            audio.LargeWaveformGeometry = null;
            audio.NotifyChanged();
        }

        PlayerWaveformGeometry = null;
    }

    private void ApplyListSettings()
    {
        IndexColumn.Visibility = _data.Settings.ShowIndex ? Visibility.Visible : Visibility.Collapsed;
        FileNameColumn.Visibility = _data.Settings.ShowTitle ? Visibility.Visible : Visibility.Collapsed;
        DurationColumn.Visibility = _data.Settings.ShowDuration ? Visibility.Visible : Visibility.Collapsed;
        FormatColumn.Visibility = _data.Settings.ShowFormat ? Visibility.Visible : Visibility.Collapsed;
        WaveformColumn.Visibility = _data.Settings.ShowWaveform ? Visibility.Visible : Visibility.Collapsed;
        FileSizeColumn.Visibility = _data.Settings.ShowFileSize ? Visibility.Visible : Visibility.Collapsed;
        StatusColumn.Visibility = _data.Settings.ShowStatus ? Visibility.Visible : Visibility.Collapsed;

        AudioGrid.RowHeight = _data.Settings.ListDisplayStyle switch
        {
            "紧凑列表" => 30,
            "大波形列表" => 48,
            _ => 34
        };
        WaveformColumn.Width = new DataGridLength(
            _data.Settings.ListDisplayStyle == "大波形列表" ? 4 : 3, DataGridLengthUnitType.Star);
        AudioGrid.GridLinesVisibility = _data.Settings.ShowListSeparators
            ? DataGridGridLinesVisibility.Horizontal
            : DataGridGridLinesVisibility.None;
    }

    private void ApplyThemeSettings()
    {
        var palette = ResolveThemePalette();
        var dark = palette.IsCustomTextTheme;
        var appBackground = BrushFrom(palette.AppBackground);
        var panelBackground = BrushFrom(palette.PanelBackground);
        var inputBackground = BrushFrom(palette.InputBackground);
        var borderBrush = BrushFrom(palette.Border);
        var gridLineBrush = BrushFrom(palette.GridLine);
        var primaryText = BrushFrom(palette.PrimaryText);
        var secondaryText = BrushFrom(palette.SecondaryText);
        var accentText = BrushFrom(palette.Accent);
        var selectedBackground = BrushFrom(palette.SelectedBackground);
        var alternateRowBackground = BrushFrom(palette.AlternateRowBackground);

        Resources["PanelBrush"] = panelBackground;
        Resources["SoftBrush"] = inputBackground;
        Resources["LineBrush"] = borderBrush;
        Resources["TextBrush"] = primaryText;
        Resources["MutedBrush"] = secondaryText;
        Resources["AccentBrush"] = accentText;
        Resources["TintBrush"] = selectedBackground;
        Background = appBackground;
        RootGrid.Background = appBackground;
        TopBar.Background = appBackground;
        MainContentGrid.Background = appBackground;
        SidebarPanel.Background = panelBackground;
        SidebarPanel.BorderBrush = borderBrush;
        FileListHeaderPanel.Background = panelBackground;
        FileListHeaderPanel.BorderBrush = borderBrush;
        AudioGrid.Background = panelBackground;
        AudioGrid.BorderBrush = borderBrush;
        AudioGrid.Foreground = primaryText;
        AudioGrid.HorizontalGridLinesBrush = gridLineBrush;
        PlayerPanel.Background = panelBackground;
        PlayerPanel.BorderBrush = borderBrush;
        SettingsPanel.Background = panelBackground;
        SettingsPanel.BorderBrush = borderBrush;
        DirectoryTreeView.Background = inputBackground;
        TagList.Background = inputBackground;

        if (dark)
        {
            ApplyCustomTextTheme(RootGrid, primaryText, accentText);
            ApplyCustomTextTheme(SettingsPanel, primaryText, accentText);
            _darkTextThemeApplied = true;
        }
        else if (_darkTextThemeApplied)
        {
            RestoreDefaultTextTheme(RootGrid);
            RestoreDefaultTextTheme(SettingsPanel);
            _defaultTextForegrounds.Clear();
            _darkTextThemeApplied = false;
        }
        ApplyInputTheme(RootGrid, panelBackground, inputBackground, borderBrush, primaryText);
        ApplyInputTheme(SettingsPanel, panelBackground, inputBackground, borderBrush, primaryText);
        ApplyDataGridTheme(primaryText, secondaryText, panelBackground, alternateRowBackground, selectedBackground, borderBrush, gridLineBrush);
    }

    private ThemePalette ResolveThemePalette()
    {
        if (_data.Settings.Theme == DarkThemeName)
        {
            return new ThemePalette(
                IsCustomTextTheme: true,
                AppBackground: "#15171A",
                PanelBackground: "#202226",
                InputBackground: "#282B31",
                Border: "#3A3D44",
                GridLine: "#343740",
                PrimaryText: "#F3F4F6",
                SecondaryText: "#B8BCC6",
                Accent: "#58A6FF",
                SelectedBackground: "#173A5E",
                AlternateRowBackground: "#24272D");
        }

        if (_skinPlugins.TryGetValue(_data.Settings.Theme, out var skin))
        {
            return new ThemePalette(
                IsCustomTextTheme: true,
                AppBackground: skin.AppBackground,
                PanelBackground: skin.PanelBackground,
                InputBackground: skin.InputBackground,
                Border: skin.Border,
                GridLine: skin.GridLine,
                PrimaryText: skin.PrimaryText,
                SecondaryText: skin.SecondaryText,
                Accent: skin.Accent,
                SelectedBackground: skin.SelectedBackground,
                AlternateRowBackground: skin.AlternateRowBackground);
        }

        return new ThemePalette(
            IsCustomTextTheme: false,
            AppBackground: "#F3F5F9",
            PanelBackground: "#FFFFFF",
            InputBackground: "#F2F5FA",
            Border: "#DFE4EA",
            GridLine: "#E6EBF0",
            PrimaryText: "#182333",
            SecondaryText: "#56667B",
            Accent: "#0969D8",
            SelectedBackground: "#E7F1FF",
            AlternateRowBackground: "#FAFBFD");
    }

    private void RefreshSkinPlugins()
    {
        Directory.CreateDirectory(SkinFolder);
        _skinPlugins.Clear();
        _skinPluginFiles.Clear();
        Themes.Clear();
        Themes.Add(DefaultThemeName);
        Themes.Add(DarkThemeName);

        foreach (var path in Directory.EnumerateFiles(SkinFolder, "*.json").OrderBy(Path.GetFileName))
        {
            try
            {
                var skin = LoadSkinFile(path);
                if (skin.Name is DefaultThemeName or DarkThemeName) continue;
                if (_skinPlugins.ContainsKey(skin.Name)) continue;

                _skinPlugins[skin.Name] = skin;
                _skinPluginFiles[skin.Name] = path;
                Themes.Add(skin.Name);
            }
            catch
            {
                // Invalid skin files should not block app startup.
            }
        }
    }

    private string SkinFolder => Path.Combine(_store.DataFolder, "skins");

    private SkinDefinition LoadSkinFile(string path)
    {
        var json = File.ReadAllText(path);
        var skin = JsonSerializer.Deserialize<SkinDefinition>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("皮肤文件内容为空。");

        skin.Name = string.IsNullOrWhiteSpace(skin.Name)
            ? Path.GetFileNameWithoutExtension(path)
            : skin.Name.Trim();

        if (skin.Name is DefaultThemeName or DarkThemeName)
        {
            throw new InvalidOperationException("皮肤名称不能使用内置皮肤名称。");
        }

        FillMissingSkinColors(skin);
        ValidateSkinColors(skin);
        return skin;
    }

    private string GetUniqueSkinPath(string sourcePath, string skinName)
    {
        Directory.CreateDirectory(SkinFolder);
        var safeName = string.Concat(skinName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = Path.GetFileNameWithoutExtension(sourcePath);

        var targetPath = Path.Combine(SkinFolder, $"{safeName}.sfxskin.json");
        var index = 2;
        while (File.Exists(targetPath))
        {
            targetPath = Path.Combine(SkinFolder, $"{safeName}-{index}.sfxskin.json");
            index++;
        }

        return targetPath;
    }

    private static void FillMissingSkinColors(SkinDefinition skin)
    {
        if (string.IsNullOrWhiteSpace(skin.AppBackground)) skin.AppBackground = skin.IsDark ? "#15171A" : "#F5F5F7";
        if (string.IsNullOrWhiteSpace(skin.PanelBackground)) skin.PanelBackground = skin.IsDark ? "#202226" : "#FFFFFF";
        if (string.IsNullOrWhiteSpace(skin.InputBackground)) skin.InputBackground = skin.IsDark ? "#282B31" : "#F5F5F7";
        if (string.IsNullOrWhiteSpace(skin.Border)) skin.Border = skin.IsDark ? "#3A3D44" : "#E5E5EA";
        if (string.IsNullOrWhiteSpace(skin.GridLine)) skin.GridLine = skin.IsDark ? "#343740" : "#DADAE0";
        if (string.IsNullOrWhiteSpace(skin.PrimaryText)) skin.PrimaryText = skin.IsDark ? "#F3F4F6" : "#1D1D1F";
        if (string.IsNullOrWhiteSpace(skin.SecondaryText)) skin.SecondaryText = skin.IsDark ? "#B8BCC6" : "#86868B";
        if (string.IsNullOrWhiteSpace(skin.Accent)) skin.Accent = skin.IsDark ? "#58A6FF" : "#007AFF";
        if (string.IsNullOrWhiteSpace(skin.SelectedBackground)) skin.SelectedBackground = skin.IsDark ? "#173A5E" : "#E8F1FF";
        if (string.IsNullOrWhiteSpace(skin.AlternateRowBackground)) skin.AlternateRowBackground = skin.IsDark ? "#24272D" : "#FAFAFC";
    }

    private static void ValidateSkinColors(SkinDefinition skin)
    {
        _ = BrushFrom(skin.AppBackground);
        _ = BrushFrom(skin.PanelBackground);
        _ = BrushFrom(skin.InputBackground);
        _ = BrushFrom(skin.Border);
        _ = BrushFrom(skin.GridLine);
        _ = BrushFrom(skin.PrimaryText);
        _ = BrushFrom(skin.SecondaryText);
        _ = BrushFrom(skin.Accent);
        _ = BrushFrom(skin.SelectedBackground);
        _ = BrushFrom(skin.AlternateRowBackground);
    }

    private void ApplyCustomTextTheme(
        DependencyObject root,
        System.Windows.Media.Brush primaryText,
        System.Windows.Media.Brush accentText)
    {
        foreach (var textBlock in FindVisualChildren<TextBlock>(root))
        {
            if (textBlock.ReadLocalValue(TextBlock.ForegroundProperty) == DependencyProperty.UnsetValue ||
                DependencyPropertyHelper.GetValueSource(textBlock, TextBlock.ForegroundProperty).IsExpression) continue;
            _defaultTextForegrounds.TryAdd(textBlock, textBlock.Foreground);
            textBlock.Foreground = IsAccentBrush(textBlock.Foreground)
                ? accentText
                : primaryText;
        }
    }

    private void RestoreDefaultTextTheme(DependencyObject root)
    {
        foreach (var textBlock in FindVisualChildren<TextBlock>(root))
        {
            if (_defaultTextForegrounds.TryGetValue(textBlock, out var foreground))
            {
                textBlock.Foreground = foreground;
            }
        }
    }

    private void ApplyInputTheme(
        DependencyObject root,
        System.Windows.Media.Brush panelBackground,
        System.Windows.Media.Brush inputBackground,
        System.Windows.Media.Brush borderBrush,
        System.Windows.Media.Brush primaryText)
    {
        foreach (var textBox in FindVisualChildren<System.Windows.Controls.TextBox>(root))
        {
            textBox.Background = System.Windows.Media.Brushes.Transparent;
            textBox.Foreground = primaryText;
            textBox.BorderBrush = borderBrush;
        }

        foreach (var comboBox in FindVisualChildren<System.Windows.Controls.ComboBox>(root))
        {
            comboBox.Background = panelBackground;
            comboBox.Foreground = primaryText;
            comboBox.BorderBrush = borderBrush;
        }

        foreach (var checkBox in FindVisualChildren<System.Windows.Controls.CheckBox>(root))
        {
            checkBox.Foreground = primaryText;
        }

        foreach (var listBox in FindVisualChildren<System.Windows.Controls.ListBox>(root))
        {
            listBox.Background = inputBackground;
            listBox.Foreground = primaryText;
            listBox.BorderBrush = borderBrush;
        }

        foreach (var treeView in FindVisualChildren<System.Windows.Controls.TreeView>(root))
        {
            treeView.Background = inputBackground;
            treeView.Foreground = primaryText;
            treeView.BorderBrush = borderBrush;
        }
    }

    private void ApplyDataGridTheme(
        System.Windows.Media.Brush primaryText,
        System.Windows.Media.Brush secondaryText,
        System.Windows.Media.Brush rowBackground,
        System.Windows.Media.Brush alternateRowBackground,
        System.Windows.Media.Brush selectedBackground,
        System.Windows.Media.Brush borderBrush,
        System.Windows.Media.Brush gridLineBrush)
    {
        var headerStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, rowBackground));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, secondaryText));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, gridLineBrush));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(0, 0, 0, 1)));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.FontWeightProperty, FontWeights.SemiBold));
        headerStyle.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(8, 7, 6, 7)));
        AudioGrid.ColumnHeaderStyle = headerStyle;

        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, rowBackground));
        rowStyle.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, primaryText));
        rowStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, gridLineBrush));
        rowStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(0)));
        rowStyle.Setters.Add(new Setter(System.Windows.Controls.Control.FontSizeProperty, 13.5));
        var alternateTrigger = new Trigger { Property = ItemsControl.AlternationIndexProperty, Value = 1 };
        alternateTrigger.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, alternateRowBackground));
        rowStyle.Triggers.Add(alternateTrigger);
        var selectedTrigger = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
        selectedTrigger.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, selectedBackground));
        selectedTrigger.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, primaryText));
        rowStyle.Triggers.Add(selectedTrigger);
        AudioGrid.RowStyle = rowStyle;

        var cellStyle = new Style(typeof(DataGridCell));
        cellStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
        cellStyle.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, primaryText));
        cellStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, borderBrush));
        cellStyle.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(0)));
        AudioGrid.CellStyle = cellStyle;
        var textStyle = new Style(typeof(TextBlock));
        textStyle.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        textStyle.Setters.Add(new Setter(MarginProperty, new Thickness(8, 0, 4, 0)));
        textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        foreach (var column in AudioGrid.Columns.OfType<DataGridTextColumn>()) column.ElementStyle = textStyle;
    }

    private void EnsureSupportedFormats()
    {
        _data.Settings.SupportedFormats = _data.Settings.SupportedFormats
            .Select(NormalizeExtension)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (_data.Settings.SupportedFormats.Count == 0)
        {
            _data.Settings.SupportedFormats = [".wav", ".mp3", ".flac", ".aiff", ".aif"];
        }
    }

    private static string NormalizeExtension(string? extension)
    {
        var value = extension?.Trim().ToLowerInvariant() ?? "";
        if (value.Length == 0) return "";
        if (!value.StartsWith('.')) value = "." + value;
        return value;
    }

    private void ToggleLoopMode_Click(object sender, RoutedEventArgs e)
    {
        if (!IsLoopEnabled)
        {
            SelectedLoopMode = "单循环";
            IsLoopEnabled = true;
            return;
        }

        if (SelectedLoopMode == "单循环")
        {
            SelectedLoopMode = "列表循环";
            return;
        }

        IsLoopEnabled = false;
    }

    private void RefreshLoopModeDisplay()
    {
        OnPropertyChanged(nameof(IsLoopOffIconVisible));
        OnPropertyChanged(nameof(IsSingleLoopIconVisible));
        OnPropertyChanged(nameof(IsListLoopIconVisible));
        OnPropertyChanged(nameof(LoopButtonBackground));
        OnPropertyChanged(nameof(LoopButtonForeground));
        OnPropertyChanged(nameof(LoopButtonBorderBrush));
        OnPropertyChanged(nameof(LoopButtonHaloBrush));
        OnPropertyChanged(nameof(LoopButtonHoverBackground));
        OnPropertyChanged(nameof(LoopButtonHoverBorderBrush));
        OnPropertyChanged(nameof(LoopButtonPressedBackground));
        OnPropertyChanged(nameof(LoopButtonPressedBorderBrush));
        OnPropertyChanged(nameof(LoopButtonToolTip));
    }

    private void SettingsTitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSettingsPopup = true;
        _settingsDragStartPoint = e.GetPosition(this);
        _settingsDragStartHorizontalOffset = SettingsPopup.HorizontalOffset;
        _settingsDragStartVerticalOffset = SettingsPopup.VerticalOffset;
        SettingsTitleBar.CaptureMouse();
        e.Handled = true;
    }

    private void SettingsTitleBar_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDraggingSettingsPopup || e.LeftButton != MouseButtonState.Pressed) return;

        var currentPoint = e.GetPosition(this);
        SettingsPopup.HorizontalOffset = _settingsDragStartHorizontalOffset + currentPoint.X - _settingsDragStartPoint.X;
        SettingsPopup.VerticalOffset = _settingsDragStartVerticalOffset + currentPoint.Y - _settingsDragStartPoint.Y;
        e.Handled = true;
    }

    private void SettingsTitleBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSettingsPopup = false;
        SettingsTitleBar.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var cacheRoot = CachePathService.ResolveCacheRoot(SettingsCacheFolderPath);
        OpenPathInExplorer(cacheRoot, selectFile: false);
    }

    private void ChooseCacheFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择缓存文件夹",
            SelectedPath = Directory.Exists(SettingsCacheFolderPath)
                ? SettingsCacheFolderPath
                : CachePathService.DefaultCacheRoot,
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        SettingsCacheFolderPath = dialog.SelectedPath;
    }

    private void ClearTempCache_Click(object sender, RoutedEventArgs e)
    {
        var count = _waveformCache.ClearCache();
        ClearWaveformMemoryCache();
        System.Windows.MessageBox.Show($"已清理 {count:N0} 个波形缓存文件。", "SFXhome");
    }

    private void ClearSegmentCache_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(
                $"将清理 SFXhome 生成的拖拽片段。\n{_segmentExporter.SegmentFolder}\n\n仍引用这些临时文件的剪辑工程可能丢失素材。确定继续吗？",
                "清理片段缓存", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        var count = _segmentExporter.ClearCache();
        System.Windows.MessageBox.Show($"已清理 {count:N0} 个片段缓存文件。", "SFXhome");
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
        return PromptForName(title, "标签名称", currentName);
    }

    private string? PromptForName(string title, string label, string currentName)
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
                new TextBlock { Text = label },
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

    private static bool ValidateFileSystemName(string name, string label)
    {
        if (name.Length == 0)
        {
            System.Windows.MessageBox.Show($"{label}不能为空。", "SFXhome");
            return false;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            System.Windows.MessageBox.Show($"{label}包含 Windows 不允许使用的字符。", "SFXhome");
            return false;
        }

        if (name is "." or "..")
        {
            System.Windows.MessageBox.Show($"{label}不能使用这个名称。", "SFXhome");
            return false;
        }

        return true;
    }

    private static string ReplacePathPrefix(string path, string oldPrefix, string newPrefix)
    {
        var normalizedPath = Path.GetFullPath(path);
        var normalizedOldPrefix = Path.GetFullPath(oldPrefix)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedNewPrefix = Path.GetFullPath(newPrefix)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (normalizedPath.Equals(normalizedOldPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return normalizedNewPrefix;
        }

        var suffix = normalizedPath[normalizedOldPrefix.Length..]
            .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Path.Combine(normalizedNewPrefix, suffix);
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
        if (!CanEditLibrary)
        {
            e.Handled = true;
            return;
        }
        if (ShowMetadataHeaderMenu(e.OriginalSource as DependencyObject, e))
        {
            return;
        }

        _contextMenuAudio = null;
        _contextMenuAudioTargets.Clear();
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: AudioItem audio })
        {
            _contextMenuAudio = audio;
            SelectedAudio = audio;
            if (!AudioGrid.SelectedItems.Contains(audio))
            {
                AudioGrid.SelectedItems.Clear();
                AudioGrid.SelectedItems.Add(audio);
            }

            _contextMenuAudioTargets.AddRange(AudioGrid.SelectedItems.OfType<AudioItem>());
            if (_contextMenuAudioTargets.Count == 0)
            {
                _contextMenuAudioTargets.Add(audio);
            }

            AudioGrid.CurrentItem = audio;
            AudioGrid.ScrollIntoView(audio);
        }
        else
        {
            e.Handled = true;
            return;
        }

        PopulateTagMenus();
    }

    private bool ShowMetadataHeaderMenu(DependencyObject? source, ContextMenuEventArgs e)
    {
        var header = FindParent<System.Windows.Controls.Primitives.DataGridColumnHeader>(source);
        if (header is null) return false;

        var menu = new ContextMenu();
        menu.Items.Add(CreateMetadataMenuItem("序号", _data.Settings.ShowIndex, "index"));
        menu.Items.Add(CreateMetadataMenuItem("文件名", _data.Settings.ShowTitle, "title"));
        menu.Items.Add(CreateMetadataMenuItem("波形图", _data.Settings.ShowWaveform, "waveform"));
        menu.Items.Add(CreateMetadataMenuItem("格式", _data.Settings.ShowFormat, "format"));
        menu.Items.Add(CreateMetadataMenuItem("时长", _data.Settings.ShowDuration, "duration"));
        menu.Items.Add(CreateMetadataMenuItem("文件大小", _data.Settings.ShowFileSize, "size"));
        menu.Items.Add(CreateMetadataMenuItem("状态", _data.Settings.ShowStatus, "status"));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMetadataMenuItem("分隔线", _data.Settings.ShowListSeparators, "separators"));
        menu.PlacementTarget = header;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
        e.Handled = true;
        return true;
    }

    private MenuItem CreateMetadataMenuItem(string header, bool isChecked, string optionKey)
    {
        var item = new MenuItem
        {
            Header = header,
            IsCheckable = true,
            IsChecked = isChecked
        };

        item.Click += (_, _) => UpdateMetadataDisplayOption(optionKey, item.IsChecked);
        return item;
    }

    private void UpdateMetadataDisplayOption(string optionKey, bool isVisible)
    {
        switch (optionKey)
        {
            case "index":
                _data.Settings.ShowIndex = isVisible;
                SettingsShowIndex = isVisible;
                break;
            case "title":
                _data.Settings.ShowTitle = isVisible;
                SettingsShowTitle = isVisible;
                break;
            case "waveform":
                _data.Settings.ShowWaveform = isVisible;
                SettingsShowWaveform = isVisible;
                break;
            case "format":
                _data.Settings.ShowFormat = isVisible;
                SettingsShowFormat = isVisible;
                break;
            case "duration":
                _data.Settings.ShowDuration = isVisible;
                SettingsShowDuration = isVisible;
                break;
            case "size":
                _data.Settings.ShowFileSize = isVisible;
                SettingsShowFileSize = isVisible;
                break;
            case "status":
                _data.Settings.ShowStatus = isVisible;
                SettingsShowStatus = isVisible;
                break;
            case "separators":
                _data.Settings.ShowListSeparators = isVisible;
                SettingsShowListSeparators = isVisible;
                break;
        }

        ApplyListSettings();
        SaveData();
    }

    private void OpenAudioInExplorer_Click(object sender, RoutedEventArgs e)
    {
        var audio = _contextMenuAudio ?? SelectedAudio;
        if (audio is null) return;
        OpenPathInExplorer(audio.Path, selectFile: true);
    }

    private void RenameAudioFile_Click(object sender, RoutedEventArgs e)
    {
        var audio = _contextMenuAudio ?? SelectedAudio;
        if (audio is null) return;
        RenameAudioFile(audio);
    }

    private void RenameAudioFile(AudioItem audio)
    {
        if (!File.Exists(audio.Path))
        {
            System.Windows.MessageBox.Show("这个音频文件在硬盘上不存在，无法重命名。", "SFXhome");
            return;
        }

        var folder = Path.GetDirectoryName(audio.Path);
        if (string.IsNullOrWhiteSpace(folder))
        {
            System.Windows.MessageBox.Show("找不到这个音频所在的文件夹。", "SFXhome");
            return;
        }

        var oldFileName = Path.GetFileName(audio.Path);
        var oldExtension = Path.GetExtension(oldFileName);
        var newBaseName = PromptForName("重命名音频文件", "文件名称（不要填写格式后缀）", Path.GetFileNameWithoutExtension(oldFileName));
        if (newBaseName is null) return;

        newBaseName = newBaseName.Trim();
        if (Path.GetExtension(newBaseName).Length > 0)
        {
            System.Windows.MessageBox.Show("这里只修改文件名称，请不要填写 .mp3、.wav 这类格式后缀。", "SFXhome");
            return;
        }

        var newFileName = newBaseName + oldExtension;
        if (!ValidateFileSystemName(newFileName, "文件名称")) return;

        var newPath = Path.Combine(folder, newFileName);
        if (audio.Path.Equals(newPath, StringComparison.OrdinalIgnoreCase)) return;
        if (File.Exists(newPath) || Directory.Exists(newPath))
        {
            System.Windows.MessageBox.Show("同一位置已经有这个文件名，无法重命名。", "SFXhome");
            return;
        }

        try
        {
            if (ReferenceEquals(_playingAudio, audio))
            {
                _playback.Dispose();
                _playingAudio = null;
                _playerTimer.Stop();
            }

            File.Move(audio.Path, newPath);
            audio.Path = newPath;
            audio.Name = Path.GetFileName(newPath);
            audio.Format = Path.GetExtension(newPath).TrimStart('.').ToLowerInvariant();
            audio.WaveformGeometry = null;
            audio.LargeWaveformGeometry = null;
            audio.NotifyChanged();

            SaveData();
            RebuildDirectoryTree();
            ApplyFilter(resetPage: false);
            SelectedAudio = audio;
            ScanStatus = $"已重命名音频：{audio.Name}";
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show($"音频文件重命名失败：{exception.Message}", "SFXhome");
        }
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
        if (_contextMenuAudioTargets.Count > 0)
        {
            return _contextMenuAudioTargets.ToList();
        }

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
        var targets = GetTargetAudiosForTagging();
        if (targets.Count > 0 && targets.All(audio => audio.Tags.Any(item => item.Name == tag.Name)))
        {
            RemoveTagFromAudios(targets, tag);
            return;
        }

        AddTagToAudios(targets, tag);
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

    private void RemoveTagFromAudios(IEnumerable<AudioItem> audios, TagItem tag)
    {
        var changed = false;
        foreach (var audio in audios)
        {
            var removed = audio.Tags.RemoveAll(item => item.Name == tag.Name);
            if (removed == 0) continue;
            audio.NotifyChanged();
            changed = true;
        }

        if (!changed) return;
        SaveData();
        ApplyFilter();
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
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出标签",
            FileName = $"sfxhome-tags-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            AddExtension = true,
            DefaultExt = ".json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };

        if (dialog.ShowDialog(this) != true) return;

        var path = _store.ExportTags(_data, dialog.FileName);
        System.Windows.MessageBox.Show($"已导出到：{path}", "SFXhome");
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        StartOrResumeSelectedAudio();
    }

    private void AudioGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is null ||
            FindParent<System.Windows.Controls.Primitives.ButtonBase>(e.OriginalSource as DependencyObject) is not null) return;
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
        if (Keyboard.Modifiers != ModifierKeys.None ||
            FindParent<System.Windows.Controls.Primitives.ButtonBase>(e.OriginalSource as DependencyObject) is not null) return;
        if (FindParent<DataGridRow>(e.OriginalSource as DependencyObject) is { Item: AudioItem audio })
        {
            _dragStartPoint = e.GetPosition(null);
            SelectedAudio = audio;
        }
    }

    private void AudioGrid_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (Mouse.Captured is System.Windows.Controls.Primitives.ButtonBase) return;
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

        if (!IsLoopEnabled)
        {
            StopAfterPlaybackEnded();
            return;
        }

        if (SelectedLoopMode == "单循环")
        {
            PlayAudio(endedAudio);
            return;
        }

        var nextAudio = GetNextAudio(endedAudio, wrap: true);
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
        _playerTimer.Stop();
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
        _isDraggingWaveformSelection = PlayerDisplayAudio is not null;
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
            var dragPath = HasSelection
                ? _segmentExporter.ExportSelection(PlayerDisplayAudio.Path, _inPointSeconds!.Value, _outPointSeconds!.Value)
                : PlayerDisplayAudio.Path;
            var data = new System.Windows.DataObject();
            data.SetData(System.Windows.DataFormats.FileDrop, new[] { dragPath });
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

    private async void SaveSegment_Click(object sender, RoutedEventArgs e)
    {
        if (PlayerDisplayAudio is not { } audio || !HasSelection) return;
        var start = _inPointSeconds!.Value;
        var end = _outPointSeconds!.Value;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "另存音频片段",
            FileName = $"{audio.DisplayName}_{start:0.000}-{end:0.000}.wav",
            DefaultExt = ".wav",
            Filter = "WAV 音频 (*.wav)|*.wav",
            OverwritePrompt = false // The exporter only creates new files.
        };
        while (dialog.ShowDialog(this) == true)
        {
            var path = dialog.FileName;
            if (File.Exists(path))
            {
                System.Windows.MessageBox.Show(this, "已存在同名文件，请换一个名称。", "另存片段");
                continue;
            }
            var exporter = _segmentExporter;
            SaveSegmentButton.IsEnabled = false;
            try
            {
                await Task.Run(() => exporter.ExportSelection(audio.Path, start, end, path));
                System.Windows.MessageBox.Show(this, $"片段已保存到\n{path}", "另存片段");
            }
            catch (Exception exception)
            {
                System.Windows.MessageBox.Show(this, $"无法保存片段：{exception.Message}", "SFXhome");
            }
            finally
            {
                SaveSegmentButton.IsEnabled = true;
            }
            break;
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (SettingsPopup.IsOpen) return;
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox ||
            (e.Key == Key.Space && Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase))
        {
            return;
        }

        if (e.Key == Key.Space)
        {
            if (HasPlayerAudio && !e.IsRepeat) TogglePlayPause();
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
        if (PlayerDisplayAudio is null) return;
        _inPointSeconds = Math.Clamp(_waveformHoverSeconds ?? PlayerPositionSeconds, 0, PlayerDurationSeconds);
        if (_outPointSeconds is not null && _outPointSeconds <= _inPointSeconds) _outPointSeconds = null;
        UpdatePointVisuals();
        OnPropertyChanged(nameof(SelectionTimeText));
    }

    private void SetOutPoint()
    {
        if (PlayerDisplayAudio is null) return;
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

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;

            foreach (var descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private static bool IsAccentBrush(System.Windows.Media.Brush brush)
    {
        if (brush is not SolidColorBrush solid) return false;
        var color = solid.Color;
        return color.B > color.R && color.B > color.G;
    }

    private static System.Windows.Media.Brush BrushFrom(string color)
    {
        return (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(color)!;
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

