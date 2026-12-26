# Encryption

**Package:** `Asdamir.Core` · **Namespace:** `Asdamir.Core.Services`, `Asdamir.Core.Contracts`

## Introduction

Asdamir provides authenticated symmetric encryption for protecting sensitive values at rest (configuration secrets, stored tokens, PII columns). It uses modern **AES-GCM** with a key derived from your master key via **PBKDF2**, and refuses the older unauthenticated form (AES-CBC) unless you switch its read path on to migrate.

## `IEncryptionService`

```csharp
public interface IEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);
    bool   IsEncrypted(string text);
}
```

```csharp
public sealed class SecretStore(IEncryptionService crypto)
{
    public string Protect(string value)   => crypto.Encrypt(value);
    public string Reveal(string protec)    => crypto.Decrypt(protec);
    public bool   AlreadyProtected(string v) => crypto.IsEncrypted(v);
}
```

## How it works

- **v2 (default):** `AES-GCM` — authenticated encryption with a random per-message nonce and an auth tag, so tampering is detected on decrypt.
- **Legacy (refused since Core 2.12.0):** an `AES-CBC` value written by an older version carries no integrity check, so it is refused with an error that names the way out. To migrate such values set `Security:AllowLegacyCiphertext=true`, run `asdamir secrets upgrade-legacy --apply` until it exits `0`, then remove the setting. (Before 2.12.0 they were read silently.) `CryptographyService` follows the same rule; its two-argument constructor (`allowLegacyCiphertext: true`) is the switch there.
- **Salt:** `Security:EncryptionSalt` is optional; when set it must be at least 16 characters. A shorter one stops the service at startup since Core 2.12.0 — before, it was ignored and the key derived as if none were set, so **removing** it keeps exactly the key such a deployment has been using.
- **Key derivation:** the symmetric key is derived from `Security:EncryptionKey` with `PBKDF2` (`Rfc2898DeriveBytes.Pbkdf2`) — the configured key is a passphrase, not the raw AES key. Since Core 2.10.0 a new value is encrypted under a **PBKDF2-SHA512** key (210 000 iterations); a value written earlier under the PBKDF2-SHA256 key still decrypts — the SHA-512 key is tried first, and when the GCM tag refuses it the SHA-256 key is tried (the tag makes that safe: a wrong key fails, it never yields other text). The format and the `v2:` prefix are unchanged. A reader older than Core 2.10.0 cannot open a new value and **fails** on it — it never takes it for plaintext. To move stored values onto the SHA-512 key once every reader runs 2.10.0+: `asdamir secrets upgrade-legacy --kdf sha512 --apply`.

`IsEncrypted` lets call sites detect already-protected values (idempotent encrypt-on-save). It answers yes for the `v2:` prefix only (since Core 2.12.0; before, any base64 text longer than one block — an API key, a token — counted as encrypted). With `Security:AllowLegacyCiphertext=true` the old guess applies again.

## Configuration

```jsonc
// appsettings.json holds NO secret. Supply the key out-of-band:
//   dev : dotnet user-secrets set "Security:EncryptionKey" "<32+ char>"
//   prod: environment variable  Security__EncryptionKey
```

The key must be **≥ 32 characters**. Rotating it is a data-migration event: values encrypted under the old key cannot be read under a new one, so decrypt-then-re-encrypt during rotation — use `asdamir secrets rotate-key`. See the **[Secret Management & Key Rotation runbook](../secret-rotation.md)**.

## Hashing

`CryptographyService` provides hashing helpers used for non-reversible needs (e.g. the management app hashes refresh tokens with SHA-256 before storage — the raw token is never persisted). Use encryption for values you must read back, hashing for values you only need to compare.

## Post-quantum posture

A large quantum computer would break some of today's cryptography and only weaken the rest. Which kind each
primitive in Asdamir is (measured from the source on 2026-12-15; the framework's own test suite keeps the list
in step with the code):

| Primitive | Used for | Against a quantum computer |
|---|---|---|
| AES-256-GCM | values at rest (`v2:`) | weakened: Grover's search leaves 128-bit security — enough, nothing to change |
| AES-CBC | **decrypting only** values written before `v2:` existed, and only with `Security:AllowLegacyCiphertext=true` (Core 2.12.0) | weakened; no new value is written this way |
| PBKDF2-SHA512 | password hashes (Core 2.9.0; older SHA-256 hashes still verify and are rewritten at the next sign-in) | weakened, enough |
| PBKDF2-SHA512 | the AES key from `Security:EncryptionKey` for new values (Core 2.10.0; the SHA-256 key still read) | weakened, enough |
| HKDF-SHA512, HMAC-SHA512 | the two-factor code key and the stored code digest (since 2026-12-15) | weakened, enough |
| SHA-256 / 384 / 512 | token and code digests; the agent-audit hash chain and segment digests (SHA-512 with 64-byte hashes when `AgentAudit:LedgerHashVersion` is 2 — Core 2.11.0) | weakened (128-bit preimage resistance for SHA-256), enough |
| HMAC-SHA1 | **authenticator codes only** (RFC 6238 / RFC 4226): the variant the apps on people's phones support. HMAC does not depend on collision resistance, which is what SHA-1 lost; the gate allows it in one file | weakened, enough for a code that lives half a minute |
| HMAC-SHA512 | digests of recovery codes, keyed by `Security:EncryptionKey` | weakened, enough |
| HMAC-SHA256 (HS256) | free-mode tokens, forwarder service tokens | weakened, enough (SHA-512 is planned) |
| ECDSA P-256 (ES256) | commercial-mode tokens and their key set, app service keys, agent-action signatures | **breakable** (Shor's algorithm) |
| ML-DSA-65 | agent-action signatures, when the agent's key is one (Core 2.7.0), alone or beside ECDSA in a hybrid key (Core 2.8.0) | not affected (post-quantum) |
| Random numbers | keys, nonces, salts, tokens, codes | not affected |

What follows from it:

- **Data at rest does not need re-encrypting.** Symmetric encryption and hashing at 256 bits stay sound.
- **Tokens:** an ES256 token lives minutes, so a forged one is a risk only once a machine that breaks P-256
  exists — the move to a post-quantum signature is needed before then, not now. The token handler already
  accepts several keys at once (`kid` + the published key set), which is what such a move needs.
- **The agent-audit ledger:** its tamper evidence is the SHA-256 chain and the segment digest an archive is
  anchored to — not the signatures. A forged agent signature cannot change an anchored archive without
  breaking the chain. What a signature adds is *which agent wrote the row*; an agent can sign with the
  post-quantum **ML-DSA-65** for that (Core 2.7.0, see [Agent Audit → Algorithm](agent-audit.md#algorithm)).
- **Traffic (TLS)** is negotiated by the host's TLS stack, not by the framework. A hybrid post-quantum key
  exchange arrives with the operating system's TLS library; check the reverse proxy or Kestrel host you deploy on.

**Platform support (measured 2026-12-15, .NET 10):** `MLDsa`, `MLKem`, `SlhDsa` and `CompositeMLDsa` report
`IsSupported = false` on macOS and on Linux with OpenSSL 3.0 (Ubuntu 24.04, the default .NET 10 image); all
four are available on Linux with OpenSSL 3.5 (Ubuntu 26.04). That is why no post-quantum algorithm is the
default yet: a deployment on an older system could not verify it.

## Related: Data Protection (web)

For browser-facing token protection (email/refresh tokens in cookies), `Asdamir.Web` exposes ASP.NET Core **Data Protection** via `DataProtectionService` with keyed purposes — see [Web Security](../web-security.md).

## See also

- [Authentication](authentication.md) · [Web Security](../web-security.md) · [Getting Started → secrets](../getting-started.md#configuration-secrets)
