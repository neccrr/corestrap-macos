using System.Windows;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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

        var dialog = CreateAlert(title, message, icon, buttons, value => result = value);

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

    /// <summary>Builds a window laid out like a macOS alert (NSAlert): app icon on top, bold message, details, then buttons.</summary>
    internal static Window CreateAlert(string title, string message, MessageBoxImage icon, MessageBoxButton buttons, Action<MessageBoxResult> onAnswer)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 300,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        dialog.Opened += (_, _) => MacGlass.Apply(dialog, MacGlass.Backdrop.Window);

        var buttonPanel = new Grid();

        void AddButton(string text, MessageBoxResult value, bool primary = false)
        {
            var button = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = primary,
                IsCancel = value is MessageBoxResult.Cancel or MessageBoxResult.No && !primary
            };
            if (primary)
                button.Classes.Add("accent");
            button.Click += (_, _) => { onAnswer(value); dialog.Close(); };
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

        // two buttons side by side, default on the right; three stack with the default on top
        if (buttonPanel.Children.Count <= 2)
        {
            for (int i = 0; i < buttonPanel.Children.Count; i++)
            {
                buttonPanel.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                Grid.SetColumn(buttonPanel.Children[i], i);
                buttonPanel.Children[i].Margin = new Thickness(i == 0 ? 0 : 4, 0, i == buttonPanel.Children.Count - 1 ? 0 : 4, 0);
            }
        }
        else
        {
            int count = buttonPanel.Children.Count;
            for (int i = 0; i < count; i++)
            {
                buttonPanel.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(buttonPanel.Children[i], count - 1 - i);
                buttonPanel.Children[i].Margin = new Thickness(0, 0, 0, i == 0 ? 0 : 8);
            }
        }

        // first paragraph is the message text, the rest is detail (log path, error text)
        string[] parts = message.Split("\n\n", 2);

        var text = new StackPanel { Spacing = 6 };
        text.Children.Add(new SelectableTextBlock
        {
            Text = parts[0],
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        });
        if (parts.Length > 1)
        {
            var detail = new SelectableTextBlock { Text = parts[1], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontSize = 11 };
            detail.Classes.Add("description");
            text.Children.Add(detail);
        }

        var iconPanel = new Panel { Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Center };
        iconPanel.Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://Corestrap/Assets/Corestrap.png"))), Width = 64, Height = 64 });
        if (icon is MessageBoxImage.Error or MessageBoxImage.Warning)
        {
            // small caution badge on the app icon, like NSAlert's critical style
            iconPanel.Children.Add(new TextBlock
            {
                Text = "⚠️",
                FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -6, -4)
            });
        }

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(18, 36, 18, 16),
            Spacing = 14,
            Children = { iconPanel, text, buttonPanel }
        };

        return dialog;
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
