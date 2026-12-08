using System.Text.Json;

namespace Bunny.Infrastructure;

public sealed class SessionFolder
{
    private const string Marker = ".bunny-session";
    private readonly SessionPaths paths;
    private readonly Guid id;

    private SessionFolder(SessionPaths paths, Guid id, DateTimeOffset started)
    {
        this.paths = paths;
        this.id = id;
        DirectoryPath = paths.GetSessionDirectory(id, started);
    }

    public string DirectoryPath { get; }
    public string AudioPath => paths.GetArtifactPath(DirectoryPath, "audio.wav");

    public static SessionFolder Create(string root, Guid id, DateTimeOffset started)
    {
        var folder = Allocate(root, id, started);
        folder.Initialize();
        return folder;
    }

    internal static SessionFolder Allocate(string root, Guid id, DateTimeOffset started) =>
        new(new SessionPaths(root), id, started);

    internal void Initialize()
    {
        var folder = this;
        RejectReparsePoints(folder.DirectoryPath);
        Directory.CreateDirectory(folder.paths.Root);
        RejectReparsePoints(folder.paths.Root);
        if (Directory.Exists(folder.DirectoryPath) || File.Exists(folder.DirectoryPath))
            throw new IOException("A session directory already exists; refusing to overwrite it.");
        Directory.CreateDirectory(folder.DirectoryPath);
        RejectReparsePoints(folder.DirectoryPath);
        var markerCreated = false;
        try
        {
            using var marker = new FileStream(folder.Artifact(Marker), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            markerCreated = true;
            using var writer = new StreamWriter(marker);
            writer.Write(id.ToString("N"));
        }
        catch
        {
            RejectReparsePoints(folder.DirectoryPath);
            if (markerCreated)
            {
                RejectReparsePoints(folder.Artifact(Marker));
                File.Delete(folder.Artifact(Marker));
            }
            if (Directory.GetFileSystemEntries(folder.DirectoryPath).Length == 0)
                Directory.Delete(folder.DirectoryPath, recursive: false);
            throw;
        }
    }

    public void WriteMetadata<T>(T metadata)
    {
        EnsureOwned();
        var temporary = Artifact($"metadata-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, metadata, new JsonSerializerOptions { WriteIndented = true });
            RejectReparsePoints(Artifact("metadata.json"));
            File.Move(temporary, Artifact("metadata.json"), overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public void EnsureOwned()
    {
        _ = paths.GetArtifactPath(DirectoryPath, Marker);
        RejectReparsePoints(DirectoryPath);
        RejectReparsePoints(Artifact(Marker));
        if (File.ReadAllText(Artifact(Marker)) != id.ToString("N"))
            throw new IOException("Session ownership could not be verified.");
    }

    public void WriteText(string name, string text)
    {
        EnsureOwned();
        var destination = Artifact(name);
        var temporary = Artifact($"artifact-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, text, new System.Text.UTF8Encoding(false));
            RejectReparsePoints(destination);
            File.Move(temporary, destination, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public void DeleteCancelled()
    {
        RejectReparsePoints(DirectoryPath);
        if (!Directory.Exists(DirectoryPath))
            return;
        EnsureOwned();
        var entries = Directory.GetFileSystemEntries(DirectoryPath);
        foreach (var entry in entries)
        {
            RejectReparsePoints(entry);
            if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0)
                throw new IOException("Unexpected subdirectory in session; automatic deletion was refused.");
        }
        foreach (var entry in entries)
        {
            if (Path.GetFileName(entry) != Marker)
                File.Delete(entry);
        }
        EnsureOwned();
        if (Directory.GetFileSystemEntries(DirectoryPath).Length != 1)
            throw new IOException("Session contents changed during cleanup; deletion was stopped.");
        File.Delete(Artifact(Marker));
        Directory.Delete(DirectoryPath, recursive: false);
    }

    private string Artifact(string name) => paths.GetArtifactPath(DirectoryPath, name);

    internal static void RejectReparsePoints(string path)
    {
        for (var current = Path.GetFullPath(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Session storage cannot use symbolic links, junctions or reparse points.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
