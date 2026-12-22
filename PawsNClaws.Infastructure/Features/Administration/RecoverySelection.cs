using System.Text.Json;
using System.Text.RegularExpressions;

namespace PawsNClaws.Infastructure.Features.Administration;

public sealed record RecoverySelectionState(string Database, DateTime StagedAtUtc, Guid StagedBy);

/// <summary>Absolute path of the file that stages a switch to a recovery database.</summary>
public sealed record RecoverySelectionPath(string Value);

public static partial class RecoverySelection
{
    // [0-9] (not \d) and \z (not $) so Unicode digits and a trailing newline are rejected.
    [GeneratedRegex(@"^PawsNClaws_Recovery_[0-9]{8}_[0-9]{6}_[0-9a-f]{32}\z",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex RecoveryName();

    public static bool IsRecoveryName(string? name) =>
        name is { Length: <= 128 } && RecoveryName().IsMatch(name);

    public static string ResolvePath(string? configured, string contentRoot) =>
        Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(contentRoot, "App_Data", "recovery-selection.json")
            : configured.Trim(), contentRoot);

    public static RecoverySelectionState? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var state = JsonSerializer.Deserialize<RecoverySelectionState>(File.ReadAllText(path));
            return state is not null && IsRecoveryName(state.Database) ? state : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Removes the staged selection. Succeeds when there is none.</summary>
    public static void Clear(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    public static bool TryStage(string path, RecoverySelectionState state)
    {
        if (!IsRecoveryName(state.Database))
            throw new ArgumentException("Only a recovery database can be staged.", nameof(state));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state));
        try
        {
            File.Move(temporary, path, overwrite: false); // first writer wins
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            File.Delete(temporary);
            return false;
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}