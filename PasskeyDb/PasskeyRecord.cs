namespace PasskeyDb;

public sealed class PasskeyRecord
{
    public byte[] CredentialId { get; set; } = [];
    public string UserId { get; set; } = "";
    public string? Name { get; set; }
    public byte[] PublicKey { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public long SignCount { get; set; }
    public string? Transports { get; set; }
    public bool IsUserVerified { get; set; }
    public bool IsBackupEligible { get; set; }
    public bool IsBackedUp { get; set; }
    public byte[] AttestationObject { get; set; } = [];
    public byte[] ClientDataJson { get; set; } = [];
}
