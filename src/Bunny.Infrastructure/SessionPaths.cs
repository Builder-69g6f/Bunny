namespace Bunny.Infrastructure;

public sealed class SessionPaths
{
    public SessionPaths(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new ArgumentException("An absolute sessions directory is required.", nameof(root));
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    public string GetSessionDirectory(Guid sessionId, DateTimeOffset startedAt)
    {
        if (sessionId == Guid.Empty)
            throw new ArgumentException("Session ID must not be empty.", nameof(sessionId));
        return Path.Combine(Root, $"{startedAt.UtcDateTime:yyyy-MM-dd_HH-mm-ss-fff}Z_{sessionId:N}");
    }

    public string GetArtifactPath(string sessionDirectory, string fileName)
    {
        var directory = Path.GetFullPath(sessionDirectory);
        var relative = Path.GetRelativePath(Root, directory);
        if (Path.IsPathRooted(relative) || relative is "." or ".." ||
            relative.Contains(Path.DirectorySeparatorChar) || relative.Contains(Path.AltDirectorySeparatorChar))
            throw new ArgumentException("Session directory must be a direct child of the sessions root.");
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fileName.EndsWith('.') || fileName.EndsWith(' '))
            throw new ArgumentException("Artifact name must be a plain file name.", nameof(fileName));
        return Path.Combine(directory, fileName);
    }
}
