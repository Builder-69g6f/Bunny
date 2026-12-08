using System.Text.Json;
using Bunny.Core;
namespace Bunny.Infrastructure;

public static class PersonalShortcutOwnership
{
    // Read only the other edition's shortcut, never its credentials or backend config.
    public static bool Conflicts(bool personalRunning, string personalSettingsPath, ShortcutSettings production)
    {
        if (!personalRunning) return false;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(personalSettingsPath));
            var personal = document.RootElement.GetProperty("Shortcut").Deserialize<ShortcutSettings>()
                ?? throw new InvalidDataException("Personal shortcut is missing.");
            personal.Validate();
            return string.Equals(personal.Key, production.Key, StringComparison.OrdinalIgnoreCase) && personal.Modifiers == production.Modifiers;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            // If the running edition's shortcut cannot be determined, avoid two
            // dictation handlers acting on an unknown shared chord.
            return true;
        }
    }
}
