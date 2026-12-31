using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using PowerRenameAvalonia.ViewModels;

namespace PowerRenameAvalonia.Views;

public partial class MainWindow : Window
{
    private bool _isPickerOpen;
    private bool _isClosed;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        ViewModel?.CancelPendingWork();
        base.OnClosed(e);
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private static List<string> ToLocalPaths(IEnumerable<IStorageItem>? items)
        => items?
            .Select(item => item.TryGetLocalPath())
            .OfType<string>()
            .Where(path => path.Length > 0)
            .ToList() ?? [];

    private async void AddItems(IEnumerable<IStorageItem>? items)
    {
        if (_isClosed) return;
        var paths = ToLocalPaths(items);
        if (paths.Count == 0 || ViewModel is not { } vm) return;
        try
        {
            await vm.AddPathsAsync(paths);
        }
        catch (Exception ex)
        {
            if (!_isClosed) vm.StatusMessage = $"항목 추가 오류: {ex.Message}";
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        e.DragEffects = files is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e) => AddItems(e.DataTransfer.TryGetFiles());

    private async Task RunPickerAsync(Func<MainViewModel, Task> action, string errorPrefix)
    {
        if (ViewModel is not { } vm || _isPickerOpen || !StorageProvider.CanOpen) return;

        _isPickerOpen = true;
        try
        {
            await action(vm);
        }
        catch (Exception ex)
        {
            if (!_isClosed) vm.StatusMessage = $"{errorPrefix}: {ex.Message}";
        }
        finally
        {
            _isPickerOpen = false;
        }
    }

    private async void OnAddFilesClicked(object? sender, RoutedEventArgs e)
        => await RunPickerAsync(async _ =>
        {
            AddItems(await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "이름을 바꿀 파일 선택",
                AllowMultiple = true
            }));
        }, "파일 선택 오류");

    private async void OnAddFolderClicked(object? sender, RoutedEventArgs e)
        => await RunPickerAsync(async _ =>
        {
            AddItems(await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "이름을 바꿀 폴더 선택",
                AllowMultiple = true
            }));
        }, "폴더 선택 오류");

    private async void OnSelectBmsClicked(object? sender, RoutedEventArgs e)
        => await RunPickerAsync(async vm =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "연동할 BMS 차트 파일 선택",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("BMS 차트 파일 (*.bms)") { Patterns = ["*.bms"] },
                    new FilePickerFileType("모든 파일 (*.*)") { Patterns = ["*.*"] }
                ]
            });

            var path = ToLocalPaths(files).FirstOrDefault();
            if (!_isClosed && path != null) vm.DetectedBmsPath = path;
        }, "BMS 선택 오류");
}
