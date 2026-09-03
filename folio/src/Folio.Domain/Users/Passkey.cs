using Folio.Domain.Common;

namespace Folio.Domain.Users;

/// <summary>
/// One registered authenticator: a phone, a laptop's secure enclave, a hardware key.
///
/// <para>SPEC 7.2 wants passkeys first, TOTP as fallback and a password last. The reason is not
/// fashion: a passkey cannot be phished, because the private key never leaves the device and the
/// signature is bound to the origin that asked for it. A password can be typed into a convincing
/// copy of this site; a passkey cannot.</para>
///
/// <para>Stored here is only what verification needs. The private key is on the authenticator
/// and this system never sees it, which is also why a stolen database of these is not a stolen
/// set of credentials.</para>
/// </summary>
public sealed record Passkey
{
    public const int MaxNameLength = 60;

    private Passkey(
        byte[] credentialId, byte[] publicKey, uint signCount,
        Guid aaGuid, string name, DateTimeOffset createdAt)
    {
        CredentialId = credentialId;
        PublicKey = publicKey;
        SignCount = signCount;
        AaGuid = aaGuid;
        Name = name;
        CreatedAt = createdAt;
        LastUsedAt = null;
    }

    /// <summary>The authenticator's handle for this credential. Opaque, and the lookup key.</summary>
    public byte[] CredentialId { get; private set; }

    /// <summary>The COSE-encoded public key the signature is checked against.</summary>
    public byte[] PublicKey { get; private set; }

    /// <summary>
    /// The authenticator's own counter. It must never go backwards: a lower count than the one
    /// stored means the credential has been cloned, which is the one thing this field detects.
    /// </summary>
    public uint SignCount { get; private set; }

    /// <summary>Identifies the authenticator model. Kept so a lost device can be recognised in a list.</summary>
    public Guid AaGuid { get; private set; }

    /// <summary>What the owner calls it - "work laptop", "yubikey" - so a list is prunable.</summary>
    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastUsedAt { get; private set; }

    public static Result<Passkey> Create(
        byte[]? credentialId, byte[]? publicKey, uint signCount,
        Guid aaGuid, string? name, DateTimeOffset createdAt)
    {
        if (credentialId is null || credentialId.Length == 0)
            return Result<Passkey>.Fail(new Error("passkey.credential", "A credential id is required."));

        if (publicKey is null || publicKey.Length == 0)
            return Result<Passkey>.Fail(new Error("passkey.public_key", "A public key is required."));

        var label = string.IsNullOrWhiteSpace(name) ? "Passkey" : name.Trim();

        if (label.Length > MaxNameLength)
            return Result<Passkey>.Fail(new Error("passkey.name",
                $"A passkey name is at most {MaxNameLength} characters."));

        return Result<Passkey>.Ok(new Passkey(credentialId, publicKey, signCount, aaGuid, label, createdAt));
    }

    /// <summary>
    /// Records a successful use.
    ///
    /// <para>A counter that did not advance is refused. Authenticators that support the counter
    /// increment it on every assertion, so a repeat or a lower value is the signature of a cloned
    /// credential being replayed. Zero is the exception and not a failure: it is what an
    /// authenticator reports when it does not implement the counter at all, and refusing those
    /// would lock out most platform passkeys.</para>
    /// </summary>
    public Result RecordUse(uint newSignCount, DateTimeOffset at)
    {
        if (newSignCount != 0 && newSignCount <= SignCount)
            return Result.Fail(new Error("passkey.cloned",
                "The authenticator's counter did not advance, which suggests a cloned credential."));

        SignCount = newSignCount;
        LastUsedAt = at;
        return Result.Ok();
    }

    public Result Rename(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
            return Result.Fail(new Error("passkey.name",
                $"A passkey name is required and is at most {MaxNameLength} characters."));

        Name = name.Trim();
        return Result.Ok();
    }
}
