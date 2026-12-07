using System.Windows;

using Avalonia.Threading;

using Bloxstrap.UI;

using CorestrapMac.ViewModels;

namespace CorestrapMac.Services;

/// <summary>Routes the engine's status, progress and message boxes to the bootstrapper window.</summary>
public sealed class AvaloniaUserInterface : IUserInterface
{
    private readonly BootstrapperViewModel? _viewModel;

    public AvaloniaUserInterface(BootstrapperViewModel? viewModel) => _viewModel = viewModel;

    public MessageBoxResult ShowMessageBox(string message, MessageBoxImage icon, MessageBoxButton buttons, MessageBoxResult defaultResult)
    {
        var result = Dialogs.Show(message, icon, buttons);
        return result == MessageBoxResult.None ? defaultResult : result;
    }

    public void SetStatus(string message)
    {
        if (_viewModel is not null)
            Dispatcher.UIThread.Post(() => _viewModel.Status = message);
    }

    public void SetProgress(double? percent)
    {
        if (_viewModel is not null)
            Dispatcher.UIThread.Post(() => _viewModel.SetProgress(percent));
    }
}
