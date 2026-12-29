using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using PasskeyDb;

namespace PasskeyApi;

public sealed class CustomPasskeyStore(AppDbContext db)
    : UserOnlyStore<IdentityUser, AppDbContext, string, IdentityUserClaim<string>, IdentityUserLogin<string>, IdentityUserToken<string>, IdentityUserPasskey<string>>(db)
{
    public override async Task AddOrUpdatePasskeyAsync(IdentityUser user, UserPasskeyInfo info, CancellationToken ct)
    {
        var row = await Context.FlatPasskeys.FindAsync([info.CredentialId], ct);
        if (row is null)
        {
            row = new PasskeyRecord { CredentialId = info.CredentialId, UserId = user.Id };
            Context.FlatPasskeys.Add(row);
        }
        else if (row.UserId != user.Id) throw new InvalidOperationException("Passkey belongs to another account");
        row.Name = info.Name;
        row.PublicKey = info.PublicKey;
        row.CreatedAt = info.CreatedAt;
        row.SignCount = info.SignCount;
        row.Transports = info.Transports is null ? null : string.Join(',', info.Transports);
        row.IsUserVerified = info.IsUserVerified;
        row.IsBackupEligible = info.IsBackupEligible;
        row.IsBackedUp = info.IsBackedUp;
        row.AttestationObject = info.AttestationObject;
        row.ClientDataJson = info.ClientDataJson;
        await Context.SaveChangesAsync(ct);
    }

    public override async Task<IdentityUser?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken ct)
    {
        var row = await Context.FlatPasskeys.FindAsync([credentialId], ct);
        return row is null ? null : await FindByIdAsync(row.UserId, ct);
    }

    public override async Task<UserPasskeyInfo?> FindPasskeyAsync(IdentityUser user, byte[] credentialId, CancellationToken ct)
    {
        var row = await Context.FlatPasskeys.FindAsync([credentialId], ct);
        return row is null || row.UserId != user.Id ? null : ConvertRow(row);
    }

    public override async Task<IList<UserPasskeyInfo>> GetPasskeysAsync(IdentityUser user, CancellationToken ct)
    {
        var rows = await Context.FlatPasskeys.AsNoTracking().Where(x => x.UserId == user.Id).ToListAsync(ct);
        return rows.Select(ConvertRow).ToList();
    }

    public override async Task RemovePasskeyAsync(IdentityUser user, byte[] credentialId, CancellationToken ct)
    {
        var row = await Context.FlatPasskeys.FindAsync([credentialId], ct);
        if (row is not null && row.UserId == user.Id)
        {
            Context.FlatPasskeys.Remove(row);
            await Context.SaveChangesAsync(ct);
        }
    }

    public override Task<IList<Claim>> GetClaimsAsync(
    IdentityUser user,
    CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IList<Claim>>([]);
    }

    private static UserPasskeyInfo ConvertRow(PasskeyRecord row) => new(
        row.CredentialId, row.PublicKey, row.CreatedAt, checked((uint)row.SignCount),
        row.Transports?.Split(',', StringSplitOptions.RemoveEmptyEntries),
        row.IsUserVerified, row.IsBackupEligible, row.IsBackedUp,
        row.AttestationObject, row.ClientDataJson)
    { Name = row.Name };
}
