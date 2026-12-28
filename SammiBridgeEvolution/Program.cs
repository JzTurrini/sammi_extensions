namespace SammiBridgeEvolution;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System); // follow the Windows light/dark theme
        Application.Run(new Form1());
    }
}