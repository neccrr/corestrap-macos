using System.Threading.Tasks;

namespace Corestrap.Cli
{
    internal static class Program
    {
        public static Task<int> Main(string[] args) => Bloxstrap.Cli.CommandLine.RunAsync(args);
    }
}
