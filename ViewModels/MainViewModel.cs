using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PowerRenameAvalonia.Models;
using PowerRenameAvalonia.Services;

namespace PowerRenameAvalonia.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _replaceText = string.Empty;

    [ObservableProperty]
    private bool _useRegex = false;

    [ObservableProperty]
    private bool _matchAll = true;

    [ObservableProperty]
    private bool _matchCase = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedScopeIndex))]
    private RenameScope _selectedScope = RenameScope.NameAndExtension;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsLowercaseFormatting),
        nameof(IsUppercaseFormatting),
        nameof(IsTitleCaseFormatting),
        nameof(IsSentenceCaseFormatting))]
    private TextFormatting _selectedFormatting = TextFormatting.None;

    [ObservableProperty]
    private bool _includeFiles = true;

    [ObservableProperty]
    private bool _includeFolders = false; // 기본값: 폴더 이름 변경은 제외(안전)

    [ObservableProperty]
    private bool _includeSubfolders = true; // 기본값: 하위 폴더 재귀 탐색 활성화

    [ObservableProperty]
    private bool _onlyWavFiles = true; // 기본값: WAV 파일 전용 모드

    [ObservableProperty]
    private bool _syncWithBms = true; // BMS 파일 동기화 옵션

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetectedBms), nameof(DetectedBmsName))]
    private string? _detectedBmsPath;

    [ObservableProperty]
    private string _filterText = string.Empty;

    private bool _isAllSelected = true;
    private bool _suppressAllSelectedChanged;

    [ObservableProperty]
    private string? _globalErrorMessage;

    [ObservableProperty]
    private string _statusMessage = "파일 또는 폴더를 드래그 앤 드롭하거나 추가하세요.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyRenameCommand), nameof(UndoRenameCommand))]
    private bool _isBusy;

    public ObservableCollection<RenameItemViewModel> AllItems { get; } = [];

    /// <summary>
    /// 필터 결과. 항목을 하나씩 Clear/Add 하면 목록 컨트롤에 N개의 변경 이벤트가 가므로
    /// 필터가 바뀔 때마다 컬렉션 자체를 교체해 이벤트를 1회로 줄인다.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<RenameItemViewModel> _displayItems = [];

    private readonly Stack<UndoEntry> _undoHistory = new();
    private readonly HashSet<string> _sourceDirectories = new(StringComparer.OrdinalIgnoreCase);

    // 대량 추가/선택 변경 중에는 항목별 재계산을 막고 끝에서 한 번만 수행한다.
    private bool _isBatchUpdating;
    private int _originalCount;
    private int _renamedCount;
    private int _wavFileCount;

    private sealed record UndoEntry(List<RenamedPath> Files, List<BmsBackup> BmsFiles);

    public int OriginalCount => _originalCount;
    public int RenamedCount => _renamedCount;
    public int WavFileCount => _wavFileCount;
    public bool CanUndo => _undoHistory.Count > 0;

    public bool IsAllSelected
    {
        get => _isAllSelected;
        set
        {
            if (SetProperty(ref _isAllSelected, value) && !_suppressAllSelectedChanged)
                SetAllSelected(value);
        }
    }

    public int SelectedScopeIndex
    {
        get => (int)SelectedScope;
        set
        {
            if (Enum.IsDefined(typeof(RenameScope), value))
                SelectedScope = (RenameScope)value;
        }
    }

    public bool IsLowercaseFormatting => SelectedFormatting == TextFormatting.Lowercase;
    public bool IsUppercaseFormatting => SelectedFormatting == TextFormatting.Uppercase;
    public bool IsTitleCaseFormatting => SelectedFormatting == TextFormatting.TitleCase;
    public bool IsSentenceCaseFormatting => SelectedFormatting == TextFormatting.SentenceCase;

    public bool HasDetectedBms => !string.IsNullOrEmpty(DetectedBmsPath) && File.Exists(DetectedBmsPath);
    public string DetectedBmsName => string.IsNullOrEmpty(DetectedBmsPath) ? "없음" : Path.GetFileName(DetectedBmsPath);

    public MainViewModel()
    {
        AllItems.CollectionChanged += OnAllItemsChanged;
    }

    private CancellationTokenSource? _previewDebounceCts;
    private CancellationTokenSource? _filterDebounceCts;
    private bool _isClosed;

    public void CancelPendingWork()
    {
        _isClosed = true;
        CancelAndDispose(ref _previewDebounceCts);
        CancelAndDispose(ref _filterDebounceCts);
    }

    private static void CancelAndDispose(ref CancellationTokenSource? field)
    {
        var prev = System.Threading.Interlocked.Exchange(ref field, null);
        if (prev is null) return;
        try { prev.Cancel(); } catch (ObjectDisposedException) { }
        prev.Dispose();
    }

    private async void DebouncePreview()
    {
        CancelAndDispose(ref _previewDebounceCts);
        if (_isClosed) return;
        if (AllItems.Count < 100 || System.Threading.SynchronizationContext.Current is null)
        {
            RefreshPreview();
            return;
        }

        var cts = new CancellationTokenSource();
        _previewDebounceCts = cts;
        try
        {
            await System.Threading.Tasks.Task.Delay(100, cts.Token);
            if (!_isClosed && ReferenceEquals(_previewDebounceCts, cts))
                RefreshPreview();
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (ReferenceEquals(_previewDebounceCts, cts))
                _previewDebounceCts = null;
            cts.Dispose();
        }
    }

    /// <summary>입력 직후에 실행하면 미리보기가 아직 앞 글자 기준이다. 이름을 바꾸기 전에 지금 입력으로 맞춘다.</summary>
    private void FlushPendingPreview()
    {
        if (_previewDebounceCts is null) return;
        CancelAndDispose(ref _previewDebounceCts);
        RefreshPreview();
    }

    private async void DebounceFilter()
    {
        CancelAndDispose(ref _filterDebounceCts);
        if (_isClosed) return;
        if (AllItems.Count < 100 || System.Threading.SynchronizationContext.Current is null)
        {
            FilterList();
            return;
        }

        var cts = new CancellationTokenSource();
        _filterDebounceCts = cts;
        try
        {
            await System.Threading.Tasks.Task.Delay(100, cts.Token);
            if (!_isClosed && ReferenceEquals(_filterDebounceCts, cts))
                FilterList();
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (ReferenceEquals(_filterDebounceCts, cts))
                _filterDebounceCts = null;
            cts.Dispose();
        }
    }

    partial void OnSearchTextChanged(string value) => DebouncePreview();
    partial void OnReplaceTextChanged(string value) => DebouncePreview();
    partial void OnUseRegexChanged(bool value) => RefreshPreview();
    partial void OnMatchAllChanged(bool value) => RefreshPreview();
    partial void OnMatchCaseChanged(bool value) => RefreshPreview();
    partial void OnSelectedScopeChanged(RenameScope value) => RefreshPreview();
    partial void OnSelectedFormattingChanged(TextFormatting value) => RefreshPreview();
    partial void OnFilterTextChanged(string value) => DebounceFilter();

    partial void OnIncludeFilesChanged(bool value) => SyncItemsWithInclusionOptions();
    partial void OnIncludeFoldersChanged(bool value) => SyncItemsWithInclusionOptions();
    partial void OnIncludeSubfoldersChanged(bool value) => SyncItemsWithInclusionOptions();
    partial void OnOnlyWavFilesChanged(bool value) => SyncItemsWithInclusionOptions();

    private void OnAllItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
            foreach (RenameItemViewModel item in e.NewItems) item.PropertyChanged += OnItemPropertyChanged;
        if (e.OldItems != null)
            foreach (RenameItemViewModel item in e.OldItems) item.PropertyChanged -= OnItemPropertyChanged;

        if (_isBatchUpdating) return;

        // 단건 삭제는 목록 스크롤 위치가 유지되도록 표시 목록에서만 빼고, 그 외에는 다시 필터링한다.
        if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems != null)
        {
            foreach (RenameItemViewModel item in e.OldItems) DisplayItems.Remove(item);
        }
        else
        {
            FilterList();
        }
        UpdateCounts();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_isBatchUpdating && e.PropertyName == nameof(RenameItemViewModel.IsSelected))
            OnSelectionChanged();
    }

    // 선택 해제로 충돌이 풀릴 수 있으므로 선택이 바뀌면 충돌 표시도 다시 계산한다.
    private void OnSelectionChanged()
    {
        CheckConflicts();
        UpdateCounts();
        SyncIsAllSelected();
    }

    private void SyncIsAllSelected()
    {
        bool allSelected = AllItems.Count > 0 && AllItems.All(x => x.IsSelected);
        if (_isAllSelected == allSelected) return;

        _suppressAllSelectedChanged = true;
        try { IsAllSelected = allSelected; }
        finally { _suppressAllSelectedChanged = false; }
    }

    private void SetAllSelected(bool value)
    {
        RunBatch(() =>
        {
            foreach (var item in AllItems) item.IsSelected = value;
        });
        OnSelectionChanged();
    }

    private void RunBatch(Action action)
    {
        bool wasBatching = _isBatchUpdating;
        _isBatchUpdating = true;
        try { action(); }
        finally { _isBatchUpdating = wasBatching; }
    }

    [RelayCommand]
    public void SetFormatting(string formatName)
    {
        if (Enum.TryParse<TextFormatting>(formatName, out var formatting))
        {
            SelectedFormatting = SelectedFormatting == formatting ? TextFormatting.None : formatting;
        }
    }

    [RelayCommand]
    public void ClearFormatting()
    {
        SelectedFormatting = TextFormatting.None;
    }

    [RelayCommand]
    public void ClearBms()
    {
        DetectedBmsPath = null;
    }

    [RelayCommand]
    public void SelectAll() => SetAllSelected(true);

    [RelayCommand]
    public void DeselectAll() => SetAllSelected(false);
}
