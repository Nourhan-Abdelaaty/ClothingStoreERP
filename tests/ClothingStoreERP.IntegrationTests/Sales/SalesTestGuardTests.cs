namespace ClothingStoreERP.IntegrationTests.Sales;

public sealed class SalesTestGuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a valid connection string")]
    [InlineData("Server=localhost;Database=ClothingStoreERP_Dev;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=localhost;Database=ClothingStoreERP_IdentityFoundation_Test;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=prod-sql.example.com;Database=ClothingStoreERP_Sales001_Test;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=localhost;Database=ClothingStoreERP_Sales001_Test;User Id=sa;Password=Secret123!;TrustServerCertificate=True")]
    [InlineData("Server=localhost;Database=ClothingStoreERP_Sales001_Test;Integrated Security=False;TrustServerCertificate=True")]
    [InlineData("Server=(localdb)\\MSSQLLocalDB;Database=ClothingStoreERP_Sales001_Test;AttachDbFilename=C:\\Temp\\other.mdf;Integrated Security=True;TrustServerCertificate=True")]
    public void IsApprovedIsolatedTarget_RejectsUnsafeOrMissingTargets(string? connectionString)
    {
        Assert.False(Sales001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString));
    }

    [Theory]
    [InlineData("Server=localhost;Database=ClothingStoreERP_Sales001_Test;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=127.0.0.1;Database=ClothingStoreERP_Sales001_Test;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=.;Database=ClothingStoreERP_Sales001_Test;Integrated Security=True;TrustServerCertificate=True")]
    [InlineData("Server=(localdb)\\MSSQLLocalDB;Database=ClothingStoreERP_Sales001_Test;Integrated Security=True;TrustServerCertificate=True")]
    public void IsApprovedIsolatedTarget_AcceptsLocalIntegratedSecuritySalesTestDb(string connectionString)
    {
        Assert.True(Sales001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString));
    }
}
