using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Bloxstrap;
using Bloxstrap.Resources;

namespace CorestrapMac.ViewModels;

/// <summary>Progress window shown while Roblox is checked, updated and started (upstream: Fluent bootstrapper dialog).</summary>
public partial class BootstrapperViewModel : ObservableObject
{
    [ObservableProperty]
    private string _status = Strings.Bootstrapper_Status_Connecting;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private bool _isIndeterminate = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _canCancel = true;

    public string Title => string.IsNullOrWhiteSpace(App.Settings.Prop.BootstrapperTitle) ? App.ProjectName : App.Settings.Prop.BootstrapperTitle;

    public event EventHandler? CancelRequested;

    public void SetProgress(double? percent)
    {
        IsIndeterminate = percent is null;
        Progress = percent ?? 0;
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        CanCancel = false;
        Status = Strings.Bootstrapper_Status_ShuttingDown;
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }
}
