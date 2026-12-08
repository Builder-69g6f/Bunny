using System.Text.Json;
using System.Text.RegularExpressions;
using Bunny.Core;
namespace Bunny.Infrastructure;
public static class SessionHistory
{
    public static DateTimeOffset Cutoff(DateTimeOffset now, SessionRetention period) => period switch
    {
        SessionRetention.ThirtyDays => now.AddDays(-30),
        SessionRetention.ThreeMonths => now.AddMonths(-3),
        SessionRetention.SixMonths => now.AddMonths(-6),
        _ => throw new ArgumentOutOfRangeException(nameof(period))
    };
    public static int Prune(string root, DateTimeOffset cutoff, bool working = false, string? active = null)
    {
        if (!Directory.Exists(root)) return 0;
        SessionFolder.RejectReparsePoints(root);
        var count = 0;
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            if (string.Equals(directory, active, StringComparison.OrdinalIgnoreCase)) continue;
            var name = Path.GetFileName(directory);
            var match = Regex.Match(name, @"^(\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}-\d{3})Z_([a-f0-9]{32})$");
            if (!match.Success || !Guid.TryParseExact(match.Groups[2].Value, "N", out var id) ||
                !DateTimeOffset.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var started) || started >= cutoff) continue;
            try
            {
                SessionFolder.RejectReparsePoints(directory);
                var folder = SessionFolder.Allocate(root, id, started);
                folder.EnsureOwned();
                if (!working)
                {
                    SessionFolder.RejectReparsePoints(Path.Combine(directory, "metadata.json"));
                    using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "metadata.json")));
                    if (!doc.RootElement.TryGetProperty("FinishedUtc", out var finished) || !finished.TryGetDateTimeOffset(out var end) || end >= cutoff) continue;
                }
                folder.DeleteCancelled(); count++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
        }
        return count;
    }
}
