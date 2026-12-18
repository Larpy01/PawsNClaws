using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace PawsNClaws.Infastructure.Features.Administration;

public sealed partial class RecoverySelection
{
    private readonly string? selectionPath;

    public RecoverySelection(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        var settings = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(settings.InitialCatalog)) return;
        PrimaryDatabase = settings.InitialCatalog;
        var identity = settings.DataSource.ToUpperInvariant() + "\n" + PrimaryDatabase.ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        selectionPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PawsNClaws", "RecoverySelection", key + ".txt");
    }

    public string? PrimaryDatabase { get; }

    [GeneratedRegex(@"\APawsNClaws_Recovery_[0-9]{8}_[0-9]{6}_[a-fA-F0-9]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CopyName();

    public static bool IsCopyName(string? value) => value is not null && CopyName().IsMatch(value);

    public string? Read()
    {
        if (selectionPath is null) return null;
        try
        {
            var value = File.ReadAllText(selectionPath).Trim();
            return IsCopyName(value) ? value : throw new DatabaseRecoveryException("The saved recovery selection is invalid.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public string? ResolveConnection(string? connectionString, string? selectedDatabase)
    {
        if (selectedDatabase is null) return connectionString;
        if (!IsCopyName(selectedDatabase) || PrimaryDatabase is null)
            throw new DatabaseRecoveryException("The recovery selection is invalid.");
        return new SqlConnectionStringBuilder(connectionString) { InitialCatalog = selectedDatabase }.ConnectionString;
    }

    public void Stage(string database)
    {
        if (selectionPath is null || !IsCopyName(database))
            throw new DatabaseRecoveryException("Select a valid recovery database.");
        var directory = Path.GetDirectoryName(selectionPath)!;
        Directory.CreateDirectory(directory);
        var pendingFile = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(pendingFile, database);
            // The first confirmed switch wins. Readers never see a partial value.
            File.Move(pendingFile, selectionPath);
        }
        finally
        {
            File.Delete(pendingFile);
        }
    }
}
