using System.IO;
using System.Windows;
using System.Windows.Threading;
using Envigma.Core;
using Envigma.Wpf.Services;
using Envigma.Wpf.ViewModels;

namespace Envigma.Wpf;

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
        viewModel.SetStatus(catalogProblem ?? "Values stay in Windows; Envigma reads one only when you show, copy or export it.",
            catalogProblem is null ? StatusKind.Info : StatusKind.Warning);
        window.Show();

        // "Open with Envigma" on an export file, or the file dropped on Envigma.exe.
        var file = e.Args.FirstOrDefault(arg => arg.EndsWith(ExportFile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(arg));
        if (file is not null)
            window.Dispatcher.BeginInvoke(() => window.OpenImport(file), DispatcherPriority.ApplicationIdle);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            e.Exception.Message,
            "Envigma - Unexpected error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
