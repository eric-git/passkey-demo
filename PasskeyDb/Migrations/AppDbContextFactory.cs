using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PasskeyDb.Migrations;

public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        options.UseSqlServer("Server=localhost;Database=utopia;User Id=passkey_app;Password=P@$$w0rd123!;TrustServerCertificate=True");
        return new AppDbContext(options.Options);
    }
}