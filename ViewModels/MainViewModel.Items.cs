using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using PowerRenameAvalonia.Services;

namespace PowerRenameAvalonia.ViewModels;

public partial class MainViewModel
{
    private readonly record struct ScanFilter(bool Files, bool Folders, bool Subfolders, bool OnlyWav)
    {
        public bool Accepts(string file)
            => Files && (!OnlyWav || Path.GetExtension(file).Equals(".wav", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>넣은 경로에서 목록에 더할 파일·폴더를 찾는다(화면과 무관한 백그라운드 작업). 이미 있는 경로는 뺀다.</summary>
    private static (List<(string Path, bool IsDir)> Items, List<string> Dirs, string? Bms, string? Error) ScanPaths(
        List<string> paths, HashSet<string> existing, ScanFilter filter, bool detectBms)
    {
        var items = new List<(string Path, bool IsDir)>();
        var dirs = new List<string>();
        var seen = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        string? bms = detectBms ? BmsSyncService.DetectBmsFile(paths) : null;
        string? error = null;

        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                if (Path.GetExtension(path).Equals(".bms", StringComparison.OrdinalIgnoreCase))
                    bms = path;
                else if (filter.Accepts(path) && seen.Add(path))
                    items.Add((path, false));
            }
            else if (Directory.Exists(path))
            {
                string dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                dirs.Add(dir);
                if (filter.Folders && seen.Add(dir))
                    items.Add((dir, true));
                try
                {
                    ScanFolder(dir, filter, seen, items);
                }
                catch (Exception ex)
                {
                    error = $"폴더 탐색 중 오류: {ex.Message}";
                }
            }
        }
        return (items, dirs, bms, error);
    }

    private static void ScanFolder(string dir, ScanFilter filter, HashSet<string> seen, List<(string Path, bool IsDir)> items)
    {
        if (filter.Files)
        {
            foreach (var file in Directory.EnumerateFiles(dir, filter.OnlyWav ? "*.wav" : "*", FileScanner.Options(filter.Subfolders)))
            {
                if (filter.Accepts(file) && seen.Add(file))
                    items.Add((file, false));
            }
        }
        if (filter.Folders && filter.Subfolders)
        {
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", FileScanner.Options(true)))
            {
                if (seen.Add(sub))
                    items.Add((sub, true));
            }
        }
    }

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        if (IsBusy || _isClosed) return;
        var pathList = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (pathList.Count == 0) return;

        var existingPaths = new HashSet<string>(AllItems.Select(x => x.FullPath), StringComparer.OrdinalIgnoreCase);
        bool includeFiles = IncludeFiles;
        bool includeFolders = IncludeFolders;
        bool includeSubfolders = IncludeSubfolders;
        bool onlyWavFiles = OnlyWavFiles;
        bool detectBms = string.IsNullOrEmpty(DetectedBmsPath);

        IsBusy = true;
        try
        {
            var (addedItems, addedDirs, detectedBms, error) = await Task.Run(() =>
                ScanPaths(pathList, existingPaths, new ScanFilter(includeFiles, includeFolders, includeSubfolders, onlyWavFiles), detectBms));

            if (_isClosed) return;
            if (!string.IsNullOrEmpty(detectedBms))
                DetectedBmsPath = detectedBms;

            foreach (var d in addedDirs)
                _sourceDirectories.Add(d);

            if (addedItems.Count > 0)
            {
                RunBatch(() =>
                {
                    foreach (var (itemPath, isDir) in addedItems)
                        AllItems.Add(new RenameItemViewModel(itemPath, isDir));
                });
            }

            if (error != null)
                StatusMessage = error;

            RefreshPreview();
            FilterList();
            SyncIsAllSelected();

            // 추가하는 동안 옵션이 바뀌었으면 방금 넣은 항목에도 지금 옵션을 적용하고, 빠진 항목은 다시 찾는다.
            if (includeFiles != IncludeFiles || includeFolders != IncludeFolders
                || includeSubfolders != IncludeSubfolders || onlyWavFiles != OnlyWavFiles)
            {
                ApplyInclusionSelectionAndRefresh();
                _rescanWhenIdle = true;
            }
        }
        finally
        {
            if (!_isClosed) IsBusy = false;
        }
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        var pathList = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        var existingPaths = new HashSet<string>(AllItems.Select(x => x.FullPath), StringComparer.OrdinalIgnoreCase);

        // BMS 파일 자동 탐지
        if (string.IsNullOrEmpty(DetectedBmsPath))
        {
            var detected = BmsSyncService.DetectBmsFile(pathList);
            if (!string.IsNullOrEmpty(detected))
            {
                DetectedBmsPath = detected;
            }
        }

        RunBatch(() =>
        {
            foreach (var path in pathList)
            {
                if (File.Exists(path))
                {
                    // .bms 파일을 직접 드롭한 경우 자동 연동
                    if (Path.GetExtension(path).Equals(".bms", StringComparison.OrdinalIgnoreCase))
                    {
                        DetectedBmsPath = path;
                        continue;
                    }

                    if (ShouldIncludeFile(path) && existingPaths.Add(path))
                        AllItems.Add(new RenameItemViewModel(path, false));
                }
                else if (Directory.Exists(path))
                {
                    string cleanDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                    _sourceDirectories.Add(cleanDir);
                    AddDirectoryContents(cleanDir, existingPaths);
                }
            }
        });

        RefreshPreview();
        FilterList();
        SyncIsAllSelected();
    }

    private void AddDirectoryContents(string dirPath, HashSet<string> existingPaths)
    {
        void Add(string itemPath, bool isDirectory)
        {
            if (existingPaths.Add(itemPath))
                AllItems.Add(new RenameItemViewModel(itemPath, isDirectory));
        }

        if (IncludeFolders) Add(dirPath, true);

        try
        {
            var scanOptions = FileScanner.Options(IncludeSubfolders);

            if (IncludeFiles)
            {
                var pattern = OnlyWavFiles ? "*.wav" : "*";
                foreach (var subFile in Directory.EnumerateFiles(dirPath, pattern, scanOptions))
                {
                    if (ShouldIncludeFile(subFile)) Add(subFile, false);
                }
            }

            if (IncludeFolders && IncludeSubfolders)
            {
                foreach (var subDir in Directory.EnumerateDirectories(dirPath, "*", FileScanner.Options(true)))
                {
                    Add(subDir, true);
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"폴더 탐색 중 오류: {ex.Message}";
        }
    }

    private int _inclusionSyncVersion;
    private int _diskWorkVersion;
    private bool _rescanWhenIdle;

    partial void OnIsBusyChanged(bool value)
    {
        if (value || !_rescanWhenIdle || _isClosed) return;
        _rescanWhenIdle = false;
        _ = SyncItemsWithInclusionOptionsAsync();
    }

    private void SyncItemsWithInclusionOptions()
    {
        if (AllItems.Count == 0 && _sourceDirectories.Count == 0)
            return;

        if (_sourceDirectories.Count > 0 && System.Threading.SynchronizationContext.Current is not null)
        {
            // 방금 뺀 항목이 탐색이 끝날 때까지 선택된 채로 남아 이름이 바뀌지 않게, 선택부터 바로 맞춘다.
            ApplyInclusionSelectionAndRefresh();
            _ = SyncItemsWithInclusionOptionsAsync();
            return;
        }

        if (_sourceDirectories.Count > 0)
        {
            var existingPaths = new HashSet<string>(AllItems.Select(x => x.FullPath), StringComparer.OrdinalIgnoreCase);
            RunBatch(() =>
            {
                foreach (var dir in _sourceDirectories)
                {
                    if (Directory.Exists(dir))
                        AddDirectoryContents(dir, existingPaths);
                }
            });
        }

        ApplyInclusionSelectionAndRefresh();
    }

    private readonly record struct InclusionOptions(bool Files, bool Folders, bool Subfolders, bool OnlyWav);

    /// <summary>원본 폴더를 훑어 아직 목록에 없는 항목을 찾는다. 한 폴더를 못 읽어도 나머지는 계속 읽는다.</summary>
    private static (List<(string Path, bool IsDir)> Items, string? Error) ScanSources(
        string[] sourceDirs, HashSet<string> existingPaths, InclusionOptions options)
    {
        var items = new List<(string Path, bool IsDir)>();
        var seen = new HashSet<string>(existingPaths, StringComparer.OrdinalIgnoreCase);
        string? error = null;

        foreach (var dir in sourceDirs)
        {
            if (!Directory.Exists(dir)) continue;
            if (options.Folders && seen.Add(dir)) items.Add((dir, true));
            try
            {
                if (options.Files)
                {
                    foreach (var file in Directory.EnumerateFiles(dir, options.OnlyWav ? "*.wav" : "*", FileScanner.Options(options.Subfolders)))
                    {
                        // "*.wav"는 .wave 같은 더 긴 확장자에도 맞을 수 있어 확장자를 다시 본다.
                        bool wanted = !options.OnlyWav || Path.GetExtension(file).Equals(".wav", StringComparison.OrdinalIgnoreCase);
                        if (wanted && seen.Add(file)) items.Add((file, false));
                    }
                }
                if (options.Folders && options.Subfolders)
                {
                    foreach (var subDir in Directory.EnumerateDirectories(dir, "*", FileScanner.Options(true)))
                    {
                        if (seen.Add(subDir)) items.Add((subDir, true));
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"폴더 탐색 중 오류: {ex.Message}";
            }
        }

        return (items, error);
    }

    private async Task SyncItemsWithInclusionOptionsAsync()
    {
        var version = ++_inclusionSyncVersion;
        var diskWorkVersion = _diskWorkVersion;
        var sourceDirs = _sourceDirectories.ToArray();
        var existingPaths = new HashSet<string>(AllItems.Select(x => x.FullPath), StringComparer.OrdinalIgnoreCase);
        var options = new InclusionOptions(IncludeFiles, IncludeFolders, IncludeSubfolders, OnlyWavFiles);

        var (addedItems, error) = await Task.Run(() => ScanSources(sourceDirs, existingPaths, options));

        if (_isClosed || version != _inclusionSyncVersion) return;

        // 탐색하는 사이 이름을 바꿨으면 찾은 경로가 이미 옛 이름이다. 버리고 다시 찾는다.
        if (IsBusy)
        {
            _rescanWhenIdle = true;
            return;
        }
        if (diskWorkVersion != _diskWorkVersion)
        {
            _ = SyncItemsWithInclusionOptionsAsync();
            return;
        }

        if (addedItems.Count > 0)
        {
            var currentPaths = new HashSet<string>(AllItems.Select(x => x.FullPath), StringComparer.OrdinalIgnoreCase);
            RunBatch(() =>
            {
                foreach (var (itemPath, isDir) in addedItems)
                {
                    if (currentPaths.Add(itemPath))
                        AllItems.Add(new RenameItemViewModel(itemPath, isDir));
                }
            });
        }

        if (error != null)
            StatusMessage = error;

        // 선택은 옵션을 바꾼 순간 이미 맞췄다. 여기서 다시 맞추면 그 사이 직접 고른 선택이 지워진다.
        RefreshPreview();
        FilterList();
        SyncIsAllSelected();
    }

    private void ApplyInclusionSelectionAndRefresh()
    {
        RunBatch(() =>
        {
            foreach (var item in AllItems)
                item.IsSelected = ShouldSelectItemByOptions(item);
        });

        RefreshPreview();
        FilterList();
        SyncIsAllSelected();
    }

    private bool ShouldSelectItemByOptions(RenameItemViewModel item)
    {
        if (item.IsDirectory)
        {
            if (!IncludeFolders) return false;
            return IncludeSubfolders || !IsStrictSubdirectoryOfSource(item.FullPath);
        }

        if (!IncludeFiles) return false;
        if (OnlyWavFiles && !item.IsWavFile) return false;
        return IncludeSubfolders || !IsStrictSubdirectoryOfSource(item.DirectoryPath);
    }

    private bool IsStrictSubdirectoryOfSource(string dirPath)
    {
        if (_sourceDirectories.Count == 0) return false;
        string clean = Path.TrimEndingDirectorySeparator(dirPath);
        if (_sourceDirectories.Contains(clean)) return false;

        foreach (var srcDir in _sourceDirectories)
        {
            if (clean.StartsWith(srcDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private bool ShouldIncludeFile(string filePath)
    {
        if (!IncludeFiles) return false;
        return !OnlyWavFiles || Path.GetExtension(filePath).Equals(".wav", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    public void SelectOnlyWavFiles()
    {
        RunBatch(() =>
        {
            foreach (var item in AllItems) item.IsSelected = item.IsWavFile;
        });
        OnSelectionChanged();
    }

    [RelayCommand]
    public void RemoveNonWavFiles()
    {
        var wavItems = new List<RenameItemViewModel>(AllItems.Count);
        int removedCount = 0;

        foreach (var item in AllItems)
        {
            if (item.IsWavFile)
                wavItems.Add(item);
            else
                removedCount++;
        }

        if (removedCount == 0)
        {
            StatusMessage = "제거할 비-WAV 항목이 없습니다.";
            return;
        }

        // 실제로 제거할 항목이 있을 때만 기존 구독을 해제한다 (조기 반환 시 체크박스 이벤트가 끊기는 회귀 방지).
        foreach (var item in AllItems)
            item.PropertyChanged -= OnItemPropertyChanged;

        RunBatch(() =>
        {
            AllItems.Clear();
            foreach (var item in wavItems) AllItems.Add(item);
        });

        RefreshPreview();
        FilterList();
        SyncIsAllSelected();
        StatusMessage = $"{removedCount}개의 비-WAV 항목을 목록에서 제거했습니다.";
    }

    [RelayCommand]
    public void RemoveItem(RenameItemViewModel item)
    {
        AllItems.Remove(item);
        RefreshPreview();
        SyncIsAllSelected();
    }

    [RelayCommand]
    public void ClearAll()
    {
        foreach (var item in AllItems)
            item.PropertyChanged -= OnItemPropertyChanged;

        RunBatch(() => AllItems.Clear());
        _sourceDirectories.Clear();
        DisplayItems = [];
        GlobalErrorMessage = null;
        OnSelectionChanged();
        StatusMessage = "목록을 비웠습니다.";
    }
}
