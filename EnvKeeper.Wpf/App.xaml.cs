using System.IO;
using System.Windows;
using System.Windows.Threading;
using EnvKeeper.Core;
using EnvKeeper.Wpf.Services;
using EnvKeeper.Wpf.ViewModels;

namespace EnvKeeper.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Surface any unexpected failure instead of silently crashing.
        DispatcherUnhandledException += OnUnhandledException;

        var catalog = VariableCatalog.Load(VariableCatalog.DefaultPath, out var catalogProblem);
        var viewModel = new MainViewModel(new VariableManager(new RegistryVariableStore(), catalog), new ClipboardGuard());
        var window = new MainWindow(viewModel);
        MainWindow = window;

        viewModel.Refresh();
        viewModel.SetStatus(catalogProblem ?? "Values stay in Windows; EnvKeeper reads one only when you show, copy or export it.",
            catalogProblem is null ? StatusKind.Info : StatusKind.Warning);
        window.Show();

        // "Open with EnvKeeper" on an export file, or the file dropped on EnvKeeper.exe.
        var file = e.Args.FirstOrDefault(arg => arg.EndsWith(ExportFile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(arg));
        if (file is not null)
            window.Dispatcher.BeginInvoke(() => window.OpenImport(file), DispatcherPriority.ApplicationIdle);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            e.Exception.Message,
            "EnvKeeper - Unexpected error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
