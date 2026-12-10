using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PowerRenameAvalonia.ViewModels;
using PowerRenameAvalonia.Views;

namespace PowerRenameAvalonia;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.UnhandledException += (_, e) => AppInfo.WriteCrashLog(e.Exception);

            var vm = new MainViewModel();

            if (desktop.Args != null && desktop.Args.Length > 0)
            {
                vm.AddPaths(desktop.Args);
            }

            desktop.MainWindow = new MainWindow
            {
                DataContext = vm,
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
