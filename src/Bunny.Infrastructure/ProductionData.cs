namespace Bunny.Infrastructure;
public static class ProductionData
{
    public static void DeleteInvokingUserData()
    {
        var expected = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bunny.Production"));
        if (!string.Equals(Path.GetFullPath(ProductionIdentity.DataRoot), expected, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(expected) != "Bunny.Production") throw new IOException("Unexpected production data location.");
        if (!Directory.Exists(expected)) return;
        SessionFolder.RejectReparsePoints(expected);
        var pending = new Stack<string>(); var directories = new List<string>(); var files = new List<string>(); pending.Push(expected);
        while (pending.Count != 0)
        {
            var directory = pending.Pop(); directories.Add(directory);
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                var absolute = Path.GetFullPath(entry);
                if (!absolute.StartsWith(expected + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Data cleanup escaped its root.");
                SessionFolder.RejectReparsePoints(absolute);
                if (Directory.Exists(absolute)) pending.Push(absolute); else files.Add(absolute);
            }
        }
        foreach (var file in files) { SessionFolder.RejectReparsePoints(file); File.Delete(file); }
        foreach (var directory in directories.AsEnumerable().Reverse()) { SessionFolder.RejectReparsePoints(directory); Directory.Delete(directory, false); }
    }
}
