using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerRenameAvalonia.Models;
using PowerRenameAvalonia.Services;

namespace PowerRenameAvalonia.ViewModels;

public partial class MainViewModel
{
    private RenameOptions CurrentOptions => new(
        SearchText, ReplaceText, UseRegex, MatchAll, MatchCase, SelectedScope, SelectedFormatting);

    public void RefreshPreview()
    {
        // 정규식은 키 입력 1회당 한 번만 컴파일한다 (이전: 항목 수만큼 생성).
        var engine = RenameEngine.Create(CurrentOptions);
        string? firstError = engine.Error;

        foreach (var item in AllItems)
        {
            item.NewName = engine.Transform(item.OriginalName, item.IsDirectory, out var error);
            firstError ??= error;
        }

        GlobalErrorMessage = firstError;

        CheckConflicts();
        UpdateCounts();

        // 필터는 새 이름도 검사하므로, 필터가 켜진 상태에서 치환 규칙이 바뀌면 표시 목록도 다시 걸러야 한다.
        if (!string.IsNullOrWhiteSpace(FilterText) && !_isBatchUpdating)
            FilterList();
    }

    private sealed class DirectoryAndNameComparer : IEqualityComparer<(string Dir, string Name)>
    {
        public static readonly DirectoryAndNameComparer Instance = new();

        public bool Equals((string Dir, string Name) x, (string Dir, string Name) y)
            => string.Equals(x.Dir, y.Dir, StringComparison.OrdinalIgnoreCase)
               && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Dir, string Name) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Dir),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
    }

    private void CheckConflicts()
    {
        var stationarySet = new HashSet<(string Dir, string Name)>(DirectoryAndNameComparer.Instance);
        var targetCounts = new Dictionary<(string Dir, string Name), int>(DirectoryAndNameComparer.Instance);

        foreach (var item in AllItems)
        {
            if (item.IsSelected && item.IsModified)
            {
                var key = (item.DirectoryPath, item.NewName);
                targetCounts[key] = targetCounts.TryGetValue(key, out int count) ? count + 1 : 1;
            }
            else
            {
                stationarySet.Add((item.DirectoryPath, item.OriginalName));
            }
        }

        foreach (var item in AllItems)
        {
            bool hasConflict = false;
            if (item.IsSelected && item.IsModified)
            {
                var key = (item.DirectoryPath, item.NewName);
                hasConflict = targetCounts.GetValueOrDefault(key) > 1 || stationarySet.Contains(key);
            }

            item.HasConflict = hasConflict;
            item.Status = hasConflict ? RenameStatus.Conflict : RenameStatus.Pending;
            item.StatusMessage = hasConflict ? "중복된 대상 파일명이 존재합니다." : null;
        }
    }

    public void FilterList()
    {
        var filter = NameText.Compose(FilterText).Trim();
        DisplayItems = string.IsNullOrEmpty(filter)
            ? new ObservableCollection<RenameItemViewModel>(AllItems)
            : new ObservableCollection<RenameItemViewModel>(AllItems.Where(item =>
                NameText.Compose(item.OriginalName).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                NameText.Compose(item.NewName).Contains(filter, StringComparison.OrdinalIgnoreCase)));
    }

    private void UpdateCounts()
    {
        int original = AllItems.Count;
        int renamed = 0;
        int wav = 0;
        foreach (var item in AllItems)
        {
            if (item.IsSelected && item.IsModified) renamed++;
            if (item.IsWavFile) wav++;
        }

        if (_originalCount != original)
        {
            _originalCount = original;
            OnPropertyChanged(nameof(OriginalCount));
        }
        if (_renamedCount != renamed)
        {
            _renamedCount = renamed;
            OnPropertyChanged(nameof(RenamedCount));
        }
        if (_wavFileCount != wav)
        {
            _wavFileCount = wav;
            OnPropertyChanged(nameof(WavFileCount));
        }
    }
}
