namespace HardwareHub;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        StartupCard.Start(forSetup: false);
        try { XamlGeneratedProgram.XamlGeneratedMain(); }
        finally { StartupCard.Dismiss(); }
    }
}
