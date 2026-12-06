using System;
using System.Windows;
using Bloxstrap.UI;

namespace Corestrap.Cli
{
    /// <summary>
    /// Line protocol for the Corestrap.app launcher, which shows the progress window:
    ///   @status &lt;text&gt;
    ///   @progress &lt;0-100&gt; | @progress -
    ///   @message &lt;Error|Warning|Information&gt; &lt;text, newlines escaped as \n&gt;
    /// Everything else on stdout is ignored by the launcher.
    /// </summary>
    internal sealed class MachineUserInterface : IUserInterface
    {
        private static readonly object _gate = new();

        private static void Emit(string line)
        {
            lock (_gate)
            {
                Console.Out.WriteLine(line);
                Console.Out.Flush();
            }
        }

        private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");

        public MessageBoxResult ShowMessageBox(string message, MessageBoxImage icon, MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            string kind = icon switch
            {
                MessageBoxImage.Error => "Error",
                MessageBoxImage.Warning => "Warning",
                _ => "Information"
            };

            Emit($"@message {kind} {Escape(message)}");

            return defaultResult != MessageBoxResult.None ? defaultResult : MessageBoxResult.OK;
        }

        public void SetStatus(string message) => Emit($"@status {Escape(message)}");

        public void SetProgress(double? percent) => Emit(percent is double p ? $"@progress {p:0}" : "@progress -");
    }
}
