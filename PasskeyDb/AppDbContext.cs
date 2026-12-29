using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace PasskeyDb;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<IdentityUser> Users => Set<IdentityUser>();
    public DbSet<PasskeyRecord> FlatPasskeys => Set<PasskeyRecord>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<IdentityUser>(b =>
        {
            b.ToTable("AspNetUsers");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasMaxLength(450);
            b.Property(x => x.UserName).HasMaxLength(256);
            b.Property(x => x.NormalizedUserName).HasMaxLength(256);
            b.Property(x => x.Email).HasMaxLength(256);
            b.Property(x => x.NormalizedEmail).HasMaxLength(256);
            b.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
            b.HasIndex(x => x.NormalizedUserName).IsUnique().HasDatabaseName("UserNameIndex");
            b.HasIndex(x => x.NormalizedEmail).HasDatabaseName("EmailIndex");
        });
        model.Entity<PasskeyRecord>(b =>
        {
            b.ToTable("AspNetUserPasskeys");
            b.HasKey(x => x.CredentialId);
            b.Property(x => x.CredentialId).HasMaxLength(1024);
            b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Transports).HasMaxLength(200);
            b.HasIndex(x => x.UserId);
            b.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId);
        });
    }
}