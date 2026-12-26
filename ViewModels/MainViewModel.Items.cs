using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using PowerRenameAvalonia.Services;

namespace PowerRenameAvalonia.ViewModels;

public partial class MainViewModel
{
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

    private void SyncItemsWithInclusionOptions()
    {
        if (AllItems.Count == 0 && _sourceDirectories.Count == 0)
            return;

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
