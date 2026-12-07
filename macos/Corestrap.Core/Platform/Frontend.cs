// macOS stand-ins for the WPF message box types and upstream's UI Frontend class.
// Linked upstream sources (JsonManager, Logger, DiscordRichPresence, ...) call
// Frontend.ShowMessageBox(..., System.Windows.MessageBoxImage.X). Phase 1 has no UI toolkit,
// so these route to a replaceable IUserInterface (the CLI prints them; the launcher shows dialogs).

namespace System.Windows
{
    public enum MessageBoxImage { None = 0, Hand = 16, Stop = 16, Error = 16, Question = 32, Exclamation = 48, Warning = 48, Asterisk = 64, Information = 64 }

    public enum MessageBoxButton { OK = 0, OKCancel = 1, YesNoCancel = 3, YesNo = 4 }

    public enum MessageBoxResult { None = 0, OK = 1, Cancel = 2, Yes = 6, No = 7 }
}

namespace Bloxstrap.UI
{
    using System.Windows;

    public interface IUserInterface
    {
        MessageBoxResult ShowMessageBox(string message, MessageBoxImage icon, MessageBoxButton buttons, MessageBoxResult defaultResult);

        void SetStatus(string message);

        /// <summary>Progress from 0 to 100, or null for indeterminate.</summary>
        void SetProgress(double? percent);
    }

    /// <summary>Default UI: writes to stderr and picks the default answer for any question.</summary>
    public sealed class ConsoleUserInterface : IUserInterface
    {
        public MessageBoxResult ShowMessageBox(string message, MessageBoxImage icon, MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            Console.Error.WriteLine($"{icon}: {message}");
            return defaultResult != MessageBoxResult.None ? defaultResult : MessageBoxResult.OK;
        }

        public void SetStatus(string message) => Console.Error.WriteLine(message);

        public void SetProgress(double? percent) { }
    }

    public static class Frontend
    {
        public static IUserInterface UI { get; set; } = new ConsoleUserInterface();

        public static MessageBoxResult ShowMessageBox(string message, MessageBoxImage icon = MessageBoxImage.None, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxResult defaultResult = MessageBoxResult.None)
        {
            App.Logger.WriteLine("Frontend::ShowMessageBox", message);
            return UI.ShowMessageBox(message, icon, buttons, defaultResult);
        }

        public static void ShowExceptionDialog(Exception exception) =>
            UI.ShowMessageBox($"{App.ProjectName} ran into an error and has to close.\n\n{exception.Message}\n\nLog file: {App.Logger.FileLocation}", MessageBoxImage.Error, MessageBoxButton.OK, MessageBoxResult.OK);

        public static void ShowBalloonTip(string title, string message) =>
            UI.SetStatus($"{title}: {message}");
    }
}
