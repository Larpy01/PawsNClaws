using Microsoft.Data.SqlClient;
using PawsNClaws.Infastructure.Features.Administration;

namespace PawsNClaws.IntegrationTests;

public sealed class ShopDatabaseTests
{
    private const string Shop = "Server=localhost;Database=PawsNClaws_LocalDB;Trusted_Connection=True;TrustServerCertificate=True;";
    private const string Copy = "PawsNClaws_Recovery_20261217_185548_cb184c25b39d45a2afbe74be577bc10c";
    private const string OtherCopy = "PawsNClaws_Recovery_20261220_192415_8e6ff7bf2883470aa03a05b582f57127";

    private static string Catalog(ShopDatabase shop) => new SqlConnectionStringBuilder(shop.ConnectionString).InitialCatalog;

    [Fact]
    public void Uses_the_configured_database_by_default()
    {
        var shop = new ShopDatabase(Shop);

        Assert.Equal("PawsNClaws_LocalDB", shop.ConfiguredDatabase);
        Assert.Equal("PawsNClaws_LocalDB", shop.ActiveDatabase);
        Assert.False(shop.InRecoveryMode);
    }

    [Fact]
    public void Starts_on_a_recovery_copy_named_by_a_staged_selection()
    {
        var shop = new ShopDatabase(Shop, Copy);

        Assert.True(shop.InRecoveryMode);
        Assert.Equal(Copy, shop.ActiveDatabase);
        Assert.Equal(Copy, Catalog(shop));
        Assert.Equal("PawsNClaws_LocalDB", shop.ConfiguredDatabase);
    }

    [Theory]
    [InlineData("master")]
    [InlineData("PawsNClaws_LocalDB")]
    [InlineData("")]
    public void Ignores_a_staged_name_that_is_not_a_recovery_copy(string staged)
    {
        var shop = new ShopDatabase(Shop, staged);

        Assert.False(shop.InRecoveryMode);
        Assert.Equal("PawsNClaws_LocalDB", Catalog(shop));
    }

    [Fact]
    public void Switches_to_a_copy_and_back_without_a_restart()
    {
        var shop = new ShopDatabase(Shop);

        shop.UseRecovery(Copy);
        Assert.True(shop.InRecoveryMode);
        Assert.Equal(Copy, Catalog(shop));

        shop.UseRecovery(OtherCopy);
        Assert.Equal(OtherCopy, shop.ActiveDatabase);

        shop.UseConfigured();
        Assert.False(shop.InRecoveryMode);
        Assert.Equal("PawsNClaws_LocalDB", Catalog(shop));
    }

    [Fact]
    public void Refuses_to_use_a_database_that_is_not_a_recovery_copy()
    {
        var shop = new ShopDatabase(Shop);

        Assert.Throws<ArgumentException>(() => shop.UseRecovery("master"));
        Assert.Throws<ArgumentException>(() => shop.UseRecovery("PawsNClaws_LocalDB"));
        Assert.False(shop.InRecoveryMode);
    }

    [Fact]
    public void Keeps_every_other_connection_setting_when_switching()
    {
        var shop = new ShopDatabase(Shop);
        shop.UseRecovery(Copy);

        var settings = new SqlConnectionStringBuilder(shop.ConnectionString);

        Assert.Equal("localhost", settings.DataSource);
        Assert.True(settings.IntegratedSecurity);
        Assert.True(settings.TrustServerCertificate);
    }

    [Fact]
    public void Clearing_a_selection_file_succeeds_even_when_there_is_none()
    {
        var path = Path.Combine(Path.GetTempPath(), "shop-db-" + Guid.NewGuid().ToString("N"), "selection.json");

        RecoverySelection.Clear(path);

        Assert.True(RecoverySelection.TryStage(path, new RecoverySelectionState(Copy, DateTime.UtcNow, Guid.NewGuid())));
        RecoverySelection.Clear(path);
        Assert.Null(RecoverySelection.Read(path));
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }
}
