using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlashSale.Infrastructure.Data;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FlashSaleDbContext>
{
    public FlashSaleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<FlashSaleDbContext>();
        optionsBuilder.UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=FlashSaleDb;Trusted_Connection=true;TrustServerCertificate=true");

        return new FlashSaleDbContext(optionsBuilder.Options);
    }
}
