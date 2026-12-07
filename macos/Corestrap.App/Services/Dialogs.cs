using System.Windows;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using Bloxstrap.Resources;

namespace CorestrapMac.Services;

/// <summary>Message boxes and file pickers (upstream: Frontend.ShowMessageBox / OpenFileDialog).</summary>
public static class Dialogs
{
    private static Window? ActiveWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?
            .Windows.LastOrDefault(w => w.IsActive) ??
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.LastOrDefault();

    public static async Task<MessageBoxResult> ShowAsync(string title, string message, MessageBoxImage icon = MessageBoxImage.Information, MessageBoxButton buttons = MessageBoxButton.OK)
    {
        Dispatcher.UIThread.VerifyAccess();

        var result = buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel ? MessageBoxResult.No
            : buttons == MessageBoxButton.OKCancel ? MessageBoxResult.Cancel
            : MessageBoxResult.OK;

        var dialog = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };

        var buttonPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };

        void AddButton(string text, MessageBoxResult value, bool primary = false)
        {
            var button = new Button { Content = text, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = primary };
            if (primary)
                button.Classes.Add("accent");
            button.Click += (_, _) => { result = value; dialog.Close(); };
            buttonPanel.Children.Add(button);
        }

        switch (buttons)
        {
            case MessageBoxButton.YesNo:
                AddButton(Strings.Common_No, MessageBoxResult.No);
                AddButton(Strings.Common_Yes, MessageBoxResult.Yes, true);
                break;
            case MessageBoxButton.YesNoCancel:
                AddButton(Strings.Common_Cancel, MessageBoxResult.Cancel);
                AddButton(Strings.Common_No, MessageBoxResult.No);
                AddButton(Strings.Common_Yes, MessageBoxResult.Yes, true);
                break;
            case MessageBoxButton.OKCancel:
                AddButton(Strings.Common_Cancel, MessageBoxResult.Cancel);
                AddButton(Strings.Common_OK, MessageBoxResult.OK, true);
                break;
            default:
                AddButton(Strings.Common_OK, MessageBoxResult.OK, true);
                break;
        }

        string glyph = icon switch
        {
            MessageBoxImage.Error => "⛔",
            MessageBoxImage.Warning => "⚠️",
            MessageBoxImage.Question => "❓",
            _ => "ℹ️"
        };

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = glyph, FontSize = 26, VerticalAlignment = VerticalAlignment.Top },
                        new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                buttonPanel
            }
        };

        if (ActiveWindow is { IsVisible: true } owner && owner != dialog)
            await dialog.ShowDialog(owner);
        else
        {
            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            dialog.Activate();
            await closed.Task;
        }

        return result;
    }

    /// <summary>Show a message box from any thread and wait for the answer.</summary>
    public static MessageBoxResult Show(string message, MessageBoxImage icon, MessageBoxButton buttons)
    {
        string title = icon switch
        {
            MessageBoxImage.Error => Bloxstrap.App.ProjectName,
            MessageBoxImage.Warning => Strings.Common_Warning,
            _ => Bloxstrap.App.ProjectName
        };

        if (Dispatcher.UIThread.CheckAccess())
        {
            // can't block the UI thread; show it and take the safe default
            _ = ShowAsync(title, message, icon, buttons);
            return buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.None;
        }

        return Dispatcher.UIThread.InvokeAsync(() => ShowAsync(title, message, icon, buttons)).GetAwaiter().GetResult();
    }

    public static async Task<string?> PickFileAsync(string title)
    {
        if (ActiveWindow?.StorageProvider is not { } storage)
            return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Documents)
        });

        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
