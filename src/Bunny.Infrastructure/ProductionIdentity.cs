namespace Bunny.Infrastructure;
public static class ProductionIdentity
{
    public const string MutexName = @"Local\Bunny.Production.V1";
    public const string PipeName = "Bunny.Production.Settings.V1";
    public static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bunny.Production");
    public static string SessionRoot => Path.Combine(DataRoot, "Sessions");
    public static string WorkingRoot => Path.Combine(DataRoot, "Working");
}
