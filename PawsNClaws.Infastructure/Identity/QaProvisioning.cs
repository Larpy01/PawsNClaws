using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace PawsNClaws.Infastructure.Identity;

public static class QaProvisioning
{
    public const string Command = "--provision-qa-accounts";

    public static void EnsureQaDatabase(string[] args, string? connectionString, string databaseVariable)
    {
        if (args.Length != 1 || Environment.GetEnvironmentVariable("PAWSNCLAWS_QA_PROVISION") != "1")
            throw new InvalidOperationException("Run the QA provisioning command without arguments and set PAWSNCLAWS_QA_PROVISION=1.");

        var expectedDatabase = Environment.GetEnvironmentVariable(databaseVariable);
        if (string.IsNullOrWhiteSpace(expectedDatabase) || string.IsNullOrWhiteSpace(connectionString) ||
            !string.Equals(new SqlConnectionStringBuilder(connectionString).InitialCatalog,
                expectedDatabase, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The configured connection must target the QA database named by {databaseVariable}.");
    }

    public static string ReadPassword(string variable)
    {
        var password = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 16 or > 256)
            throw new InvalidOperationException($"{variable} must supply a generated password of 16 to 256 characters.");

        return password;
    }

    public static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
    }
}
