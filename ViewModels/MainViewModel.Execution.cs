using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using PowerRenameAvalonia.Models;
using PowerRenameAvalonia.Services;

namespace PowerRenameAvalonia.ViewModels;

public partial class MainViewModel
{
    private sealed record MovePlan(RenameItemViewModel Item, string OldPath, string NewPath, bool IsDirectory, int Depth);

    private bool CanExecuteDiskOperation() => !IsBusy;

    private static int CountDirectorySeparators(ReadOnlySpan<char> path)
    {
        int count = 0;
        char sep = Path.DirectorySeparatorChar;
        char altSep = Path.AltDirectorySeparatorChar;
        foreach (char c in path)
        {
            if (c == sep || c == altSep) count++;
        }
        return count;
    }

    [RelayCommand(CanExecute = nameof(CanExecuteDiskOperation))]
    public async Task ApplyRenameAsync()
    {
        if (IsBusy) return;
        FlushPendingPreview();

        // 하위 경로부터 처리해야 상위 폴더 이름이 먼저 바뀌어 경로가 깨지는 일을 막는다.
        var plans = new List<MovePlan>();
        foreach (var x in AllItems)
        {
            if (x.IsSelected && x.IsModified && !x.HasConflict)
                plans.Add(new MovePlan(x, x.FullPath, x.TargetPath, x.IsDirectory, CountDirectorySeparators(x.FullPath)));
        }

        if (plans.Count == 0)
        {
            StatusMessage = "이름을 바꿀 선택된 항목이 없습니다.";
            return;
        }

        plans.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));

        _diskWorkVersion++;
        IsBusy = true;
        try
        {
            string? bmsPath = SyncWithBms && HasDetectedBms ? DetectedBmsPath : null;
            StatusMessage = $"{plans.Count}개 항목 이름 변경 중...";

            var batchInput = new List<RenamedPath>(plans.Count);
            foreach (var p in plans)
                batchInput.Add(new RenamedPath(p.OldPath, p.NewPath, p.IsDirectory));

            // 디스크 I/O는 UI 스레드 밖에서 수행한다 (수천 개 WAV에서 창이 멈추지 않도록).
            var (results, bmsChanged, bmsSyncCount, bmsError) = await Task.Run(() =>
            {
                var batchResults = FileRenamer.MoveBatch(batchInput);

                // BMS에는 디스크에서 실제로 성공한 변경만 반영한다.
                int synced = 0;
                List<BmsBackup> changed = [];
                string? syncError = null;
                var succeeded = new List<RenamedPath>(batchResults.Count);
                foreach (var r in batchResults)
                {
                    if (r.Error == null) succeeded.Add(r.Plan);
                }
                if (bmsPath != null && succeeded.Count > 0)
                {
                    // 같은 폴더의 난이도별 채보가 효과음을 함께 쓰므로 모두 맞춘다.
                    (synced, changed) = BmsSyncService.SyncBmsFiles(BmsSyncService.FilesBeside(bmsPath), succeeded, out syncError);
                }

                return (batchResults, changed, synced, syncError);
            });

            if (_isClosed) return;

            var history = new List<RenamedPath>();
            var failures = new List<(MovePlan Plan, string Error)>();
            for (int i = 0; i < plans.Count; i++)
            {
                var plan = plans[i];
                var error = results[i].Error;
                if (error == null)
                {
                    plan.Item.MarkMovedTo(plan.NewPath);
                    if (plan.IsDirectory) RebaseChildren(plan.OldPath, plan.NewPath);
                    history.Add(results[i].Plan);
                }
                else
                {
                    failures.Add((plan, error));
                }
            }

            if (history.Count > 0)
            {
                _undoHistory.Push(new UndoEntry(history, bmsChanged));
                OnPropertyChanged(nameof(CanUndo));
            }

            RefreshPreview();

            // RefreshPreview가 상태를 초기화하므로 실패 표시는 그 뒤에 남긴다.
            foreach (var (plan, error) in failures)
            {
                plan.Item.Status = RenameStatus.Error;
                plan.Item.StatusMessage = error;
            }

            string bmsMsg = bmsPath != null ? $" (BMS 동기화: {(bmsChanged.Count > 1 ? $"채보 {bmsChanged.Count}개, " : "")}{bmsSyncCount}개 행 갱신)" : "";
            StatusMessage = $"완료: {history.Count}개 변경 성공{bmsMsg}"
                + (failures.Count > 0 ? $", {failures.Count}개 실패 (첫 오류: {failures[0].Error})" : "")
                + (bmsError != null ? $" [BMS 오류: {bmsError}]" : "");
        }
        finally
        {
            if (!_isClosed) IsBusy = false;
        }
    }

    /// <summary>폴더 이름이 바뀐 뒤, 그 아래에 있던 목록 항목들의 경로를 새 폴더 기준으로 고친다.</summary>
    private void RebaseChildren(string oldDir, string newDir)
    {
        string oldClean = Path.TrimEndingDirectorySeparator(oldDir);
        string newClean = Path.TrimEndingDirectorySeparator(newDir);
        string oldPrefix = oldClean + Path.DirectorySeparatorChar;

        foreach (var item in AllItems)
        {
            if (item.FullPath.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
            {
                item.FullPath = Path.Combine(newClean, item.FullPath[oldPrefix.Length..]);
                item.DirectoryPath = Path.GetDirectoryName(item.FullPath) ?? item.DirectoryPath;
            }
        }

        if (_sourceDirectories.Remove(oldClean))
            _sourceDirectories.Add(newClean);

        var nestedSources = _sourceDirectories
            .Where(s => s.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var s in nestedSources)
        {
            _sourceDirectories.Remove(s);
            _sourceDirectories.Add(Path.Combine(newClean, s[oldPrefix.Length..]));
        }
    }

    [RelayCommand(CanExecute = nameof(CanExecuteDiskOperation))]
    public async Task UndoRenameAsync()
    {
        if (IsBusy || _undoHistory.Count == 0) return;

        _diskWorkVersion++;
        IsBusy = true;
        try
        {
            var entry = _undoHistory.Pop();
            OnPropertyChanged(nameof(CanUndo));

            // 적용 순서의 역순으로 되돌린다 (상위 폴더 → 하위 항목).
            var undoPlans = new List<RenamedPath>(entry.Files.Count);
            for (int i = entry.Files.Count - 1; i >= 0; i--)
            {
                var r = entry.Files[i];
                undoPlans.Add(new RenamedPath(r.NewPath, r.OldPath, r.IsDirectory));
            }

            var (restored, failCount, bmsRestored, bmsRestoreError) = await Task.Run(() =>
            {
                var batchResults = FileRenamer.MoveBatch(undoPlans);
                var ok = new List<RenamedPath>(batchResults.Count);
                int failed = 0;
                for (int i = 0; i < batchResults.Count; i++)
                {
                    if (batchResults[i].Error == null)
                    {
                        var plan = undoPlans[i];
                        ok.Add(new RenamedPath(plan.NewPath, plan.OldPath, plan.IsDirectory));
                    }
                    else
                    {
                        failed++;
                    }
                }

                // BMS는 동기화 직전의 원본 바이트로 원자적 복구 (인코딩·BOM 보존, 중간 실패 시 손상 방지)
                bool restoredBms = false;
                string? restoreErr = null;
                foreach (var bms in entry.BmsFiles)
                {
                    if (!File.Exists(bms.Path)) continue;
                    string tempPath = bms.Path + ".tmp";
                    try
                    {
                        File.WriteAllBytes(tempPath, bms.Original);
                        File.Move(tempPath, bms.Path, overwrite: true);
                        restoredBms = true;
                    }
                    catch (Exception ex)
                    {
                        try { File.Delete(tempPath); } catch { /* 정리 실패는 무시 */ }
                        restoreErr = ex.Message;
                    }
                }

                return (ok, failed, restoredBms, restoreErr);
            });

            if (_isClosed) return;

            // 폴더 복구는 하위 항목 경로를 연쇄적으로 바꾸므로 그때는 매번 직접 찾고,
            // 파일만 있는 일반적인 경우에는 사전 조회로 O(n) 에 처리한다.
            bool hasDirectories = restored.Any(r => r.IsDirectory);
            var byPath = hasDirectories ? null : AllItems
                .GroupBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            RenameItemViewModel? Find(string path) => byPath != null
                ? byPath.GetValueOrDefault(path)
                : AllItems.FirstOrDefault(x => x.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase));

            foreach (var rename in restored)
            {
                if (Find(rename.NewPath) is { } item)
                {
                    item.MarkMovedTo(rename.OldPath);
                    if (rename.IsDirectory) RebaseChildren(rename.NewPath, rename.OldPath);
                }
            }

            string bmsMsg = bmsRestored ? " 및 BMS 파일" : "";
            StatusMessage = $"실행 취소 완료: {restored.Count}개 파일{bmsMsg} 복구됨"
                + (failCount > 0 ? $", {failCount}개 실패" : "")
                + (bmsRestoreError != null ? $" [BMS 복구 실패: {bmsRestoreError}]" : "");
            RefreshPreview();
        }
        finally
        {
            if (!_isClosed) IsBusy = false;
        }
    }
}
