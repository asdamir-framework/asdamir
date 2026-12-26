# Agent Audit

**Packages:** `Asdamir.Core` (contracts, `AgentActionRecord`), `Asdamir.Data` (the client sink, `AddAgentAudit`)

## Introduction

Agent audit records what an AI agent — or any other non-human actor — actually did, in a form that can be
**checked later by a machine**. Ordinary audit logging answers "what happened?". This answers a different and
harder question: **"can you show that this record has not been changed since it was written?"**

That distinction is the entire point. A log you can quietly edit is a log you cannot produce as evidence. Every
record here joins a hash chain, so changing, deleting, reordering or inserting any row breaks the chain from
that point on, and verification reports the exact position where it broke.

## What the guarantee is — and what it is not

Read this section before you rely on the feature for anything.

**What it gives you.** A tamper-EVIDENT record. Rows are append-only, chained by SHA-256, and enforced by three
independent layers: a permission-level `DENY`, `INSTEAD OF UPDATE`/`DELETE` triggers, and the hash chain itself.

**What it does not give you.** It is evidence, not prevention. A principal with `db_owner` or `sysadmin` rights
can disable a trigger and edit a row — nothing inside a single database can stop that. What they cannot do is
make the chain agree afterwards. Never state the guarantee more strongly than that.

**On an unsigned record it does not prove WHO acted.** `AgentId` and `OnBehalfOfUserId` are the **application's
assertion**, recorded tamper-evidently. The assurance level of such a record is:

> **application assertion + tamper-evident record** — *not* "the agent cryptographically proved its own
> identity".

An agent that holds a registered key can sign what it records; for a signed record the signature proves that
the holder of that key sent the content — see [Per-agent signatures](#per-agent-signatures) for exactly what
that does and does not prove. The ledger page says both in one sentence above the records, and each record's
detail shows its signature state and hash version.

## Recording an action

```csharp
builder.Services.AddAgentAudit(builder.Configuration, controlPlaneBaseAddress);
```

```csharp
await auditor.RecordAsync(new AgentActionRecord
{
    AgentId       = "asdamir.recon.matcher",
    AgentVersion  = "3.11.2",
    ModelId       = "claude-opus-5-20260501",   // the traceability anchor when behaviour changes
    AuthorityKind = AgentAuthorityKind.Delegated,
    OnBehalfOfUserId = currentUserId,
    ActionType    = "orders.approve",
    TargetType    = "Order",
    TargetId      = "ORD-2026-000913",          // opaque identifier ONLY
    Decision      = AgentActionDecision.Allowed,
    Outcome       = AgentActionOutcome.Success,
    InputDigest   = SHA256.HashData(inputBytes),
    OutputDigest  = SHA256.HashData(outputBytes),
});
```

`RecordAsync` hands the record to a bounded queue and returns, so a slow control plane never slows down the
action being audited. Completion of the call is **not** a guarantee that the row is durable yet — see
[When delivery fails](#when-delivery-fails).

The record carries **no AppId**. The server resolves it from the ingest service token, so an application can
only ever append to its own chain.

> **What "AppId-scoped" does and does not mean.** `AppId` is the **scoping field** — it partitions the ledger
> into one chain per `(AppId, TenantId)` and the server, not the caller, decides its value. It is **not
> enforced by a foreign key**: `dbo.AgentActionLedger.AppId` has no FK to `dbo.Apps`, so an id that does not
> resolve is not rejected at write time; the read path (`AgentActionLedger_List`) `LEFT JOIN`s `dbo.Apps`, so
> such a row simply shows a blank application name instead of failing. The scoping guarantee comes from the
> token, not from referential integrity. Adding the FK is being evaluated for a later phase.

## What is hashed, and what is not

This table is the honest boundary of the guarantee. Everything in the left column is covered by the chain;
everything in the right column is stored but **not** protected by it, and can be changed or removed without
breaking anything.

| Hashed (immutable, unredactable) | NOT hashed (stored, redactable) |
|---|---|
| `HashVersion`, `AppId`, `TenantId`, `SeqNo`, `RecordKind`, `EventId` | `OnBehalfOfUserName` — mutable display data |
| `OccurredAtUtc`, `RecordedAtUtc` | `ErrorMessage` — free-text error detail |
| `AgentId`, `AgentVersion`, `ModelId` | `FoldSeqStart/End/RowCount/SegmentDigest/ArchiveRef` |
| `AuthorityKind`, `OnBehalfOfUserId` | `SignatureAlgo`, `Signature` (reserved, always `NULL`) |
| `SessionId`, `InvocationId`, `CorrelationId` | |
| `ActionType`, `TargetType`, `TargetId` | |
| `Decision`, `Outcome` | |
| `InputDigest`, `OutputDigest`, `ErrorCode`, `ErrorDigest` | |

The unhashed columns are protected by the immutability triggers only. Saying otherwise would be a false
assurance claim.

### There is no payload column

**Raw content is never stored.** There is no `PayloadJson` field and there never was one — only
`InputDigest` / `OutputDigest`, the SHA-256 of content you keep in your own store.

This is deliberate. Anything inside the hash can never be redacted, so putting a payload there would mean a
lawful erasure request could only be honoured by breaking the chain. Digests bind the content to the record
without holding it.

The same reasoning explains `ErrorMessage`: the readable sentence is stored **outside** the hash so it can be
redacted, while `ErrorCode` (a structural code) and `ErrorDigest` (the SHA-256 of the full text) are inside it.
Redacting the message leaves the digest attesting to text that is no longer present — that is the intended
trade, made explicit rather than hidden.

### Two fields are structurally constrained

Because they are hashed and therefore permanently unredactable, two fields reject anything that looks like free
text, at write time:

- **`TargetId`** — at most 128 characters from `[0-9 A-Z a-z . _ : / -]`
- **`ErrorCode`** — at most 64 characters from `[0-9 A-Z a-z . _ -]`

No spaces, no `@`, no commas — so a name, a sentence or an e-mail address cannot be stored there.

**Be clear about what that buys.** It removes the easy accident. It **cannot detect personal data**: a national
identity number, a phone number or a customer's e-mail localpart all fit the character set perfectly well.
Choosing a surrogate key over a natural one remains **your** responsibility.

## Verification is two-layer, and only one layer is the authority

Verification runs in two places, and the difference matters:

| Layer | Where | Covers | Authoritative |
|---|---|---|---|
| **1 — database** | T-SQL, no application needed | Linkage, ordering, SeqNo gaps, head agreement, and each row's hash against the **stored** canonical body | **No — PARTIAL** |
| **2 — canonical** | C# | Re-canonicalizes every row **from its own columns**, compares byte-for-byte, then re-hashes | **Yes** |

Canonicalization happens in C#, so the database can only re-hash the canonical body it already has stored. If
someone edits a projection column — `AgentId`, `ActionType`, `Outcome`, `TargetId` — and leaves the canonical
body and row hash untouched, **the in-database check still passes**. Nothing it can see disagrees. Only
re-canonicalizing from the row's own columns catches it.

So: **a "valid" answer from the database layer alone is not a proof of integrity, and must never be presented
as one** — not in an API response, not in the console, not in a report. `POST /api/agent-audit/verify` runs both
layers and reports the first divergence together with the layer that found it; the combined verdict is always
the worse of the two, so a green database layer can never mask a broken canonical one.

### The verdict is three-valued

| Status | Meaning | Render as |
|---|---|---|
| `Valid` | Everything the database holds verifies, with nothing folded away | Good |
| `Degraded` | Every link and hash agrees, **but the database cannot prove the whole history** — a range was folded into the archive, or a tombstone is unaccounted for | **Not good** |
| `Broken` | A hash mismatch, a broken link or a SeqNo gap. Evidence of tampering | Bad |

**`Degraded` is never rendered green.** It is not a warning decoration on a good result: it means the
in-database proof is incomplete and the archive must be checked. The `IsValid` flag is `true` for `Valid` and
for nothing else — it is `false` for both `Degraded` and `Broken`.

## Who writes to the ledger

> **Single appender for events.** In total there are exactly TWO writers: `_Append` and `_Fold`. Both are stored
> procedures, both self-audit. No other path INSERTs.

`_Fold` exists as the second writer because a fold tombstone must occupy the folded range's first sequence
number, mid-chain, which an appender that only ever writes `LastSeqNo + 1` can never produce. It audits itself
by appending a normal, hash-covered `agentaudit.fold` event at the chain tail in the same transaction.

The ledger lives **only** in the control plane's database. An application never writes to it directly: it POSTs
to the ingest endpoint with a service token, and the server resolves the application's identity from that token.

## Retention: folding, not deleting

Append-only and "delete old rows" are contradictory, so old data is **folded** rather than deleted:

1. The range is exported to an archive in the normative
   **[Archive Format v1](agent-audit-archive-format-v1.md)** — a ZIP holding `manifest.json` and
   `segment.ndjson` — which yields a **segment digest**. The digest is written into the manifest as well as
   returned to the caller, so the archive carries the value that will later be compared against the
   tombstone's `FoldSegmentDigest`. (That comparison, not the manifest's own copy, is the anchoring proof.)
2. The rows are removed and replaced by a single **tombstone** at the range's first sequence number, carrying
   the range's boundary hashes verbatim — so the following row's link stays valid and the chain still verifies.
3. The fold appends its own hash-covered accounting record, so it audits itself.

Retention defaults to **730 days**, with an **enforced minimum of 180 days**: a shorter window is refused by the
database, not merely discouraged. Folding is **operator-triggered only** — nothing schedules it — and requires
both an archive reference and the segment digest, so "export before you fold" is a mechanism rather than a
matter of discipline. A range containing a fold accounting record can never itself be folded, because that
would retroactively orphan an earlier tombstone.

### Folding takes two people

Since `AsdamirVault_134` a fold is not a single action. It is three:

1. **Propose** — an operator holding `ent.agentaudit.fold.propose` exports the range, records where the archive
   was stored, and states **why**. The justification is mandatory: a checker asked to approve an irreversible
   action with no stated reason can only rubber-stamp it. Proposing removes nothing.
2. **Approve or reject** — a **different** operator, holding `ent.agentaudit.fold.approve`, decides. The
   proposer cannot decide their own proposal, and that is enforced by a database `CHECK` constraint on the two
   identities — not only by the stored procedure and not only by the API. If the rule lived solely in the
   application, "four eyes" would mean "four eyes as long as everyone uses the front door".
3. **Execute** — the approved proposal is carried out, again not by its proposer.

Two things stand between an approval and a deletion:

- **Only the proposal id crosses the wire.** The range, the archive reference and the retention window are read
  back from the stored proposal. If they could be supplied at execution time, a caller could have range A
  approved and fold range B, and the approval would attest to something that never happened.
- **The segment digest is re-derived and compared.** The digest recorded when the proposal was made is
  recomputed from the live rows at execution. Any difference refuses the fold and asks for a fresh export and a
  fresh proposal — what was approved is what gets folded, or nothing does.

**An approval expires after seven days.** Seven spans a working week, which is the natural unit for *"the same
two people are still here and still authorized"*. A shorter window forces haste across timezones and shifts,
which turns the second signature into a formality; a longer one lets an approval outlive an access review or an
operator's notice period, and it would then attest to authority that no longer exists. Expiry **refuses and
says so** rather than lapsing quietly — an approval that simply stopped working, with no explanation, reads as
a broken feature and gets worked around.

**Every refusal names its reason.** Each refusal of the fold endpoints — the proposer deciding or executing
their own proposal, a proposal already decided, an expired approval, a range that changed since it was
approved, a range still inside the retention window — answers with a stable `errorKey` (`agentaudit.…`) and a
sentence in the caller's language, and the console shows that sentence beside the proposal list. Several of
them share the status `409`, so a client tells them apart by the key, not by the status.

After a fold the chain still verifies, but the verdict becomes **`Degraded`**: the database no longer holds the
evidence for the folded span, and only the archive can complete the proof.

## Per-agent signatures

Since Faz 3a an agent can sign what it records, so a verifier can check the signer independently of the
application that stored the record.

### What a signature proves — and what it does not

A valid signature proves that **the holder of the named private key signed this record's content**. Stated as
plainly: *the agent meant to send this*.

It does **not** prove that the key was not stolen, that the agent's work was correct, or that the record
belongs where it sits. A compromised key produces signatures that verify perfectly. This is the same kind of
boundary the ledger already draws around its hash chain, and it is written here for the same reason: an
assurance that is not stated precisely will be over-read.

### Division of labour: content from the signature, context from the token

The signed body is the record's canonical body **with the application id zeroed**. That is a rule, not an
omission, and the reason is worth keeping in view:

- Canonical field 2 is the chain's `AppId`, which the control plane resolves from the **ingest token** and
  never from the payload. An agent genuinely does not know it.
- Signing it anyway would mean shipping that id into every application's configuration — where **one wrong
  entry makes every record report INVALID**, a configuration typo wearing the costume of tampering.

So: **the signature carries the CONTENT guarantee** (this agent produced these bytes) and **the ingest token
carries the CONTEXT guarantee** (which application's chain the record may join). Replaying a signed body under
another application's token cannot launder a record into that application's history: the token decides the
chain, and the key registry is scoped per application, so the replayed record reports *key unavailable* rather
than *valid*. That is asserted by a test, not merely argued here.

### Four states, never three

| State | Meaning |
|---|---|
| **Unsigned** | No signature. Valid — signing is optional, so ledgers written before Faz 3a stay correct. |
| **Valid** | A key was resolved and the signature verified against it. |
| **Invalid** | A key was resolved and the signature did **not** verify. |
| **Key unavailable** | Signed, but the key could not be resolved — unknown, expired or revoked. **Nothing was checked.** |

The fourth exists because *"I could not check this"* and *"I checked it and it failed"* are different facts
about the world. Merging them would let an unregistered key look like tampering — or, far worse, let tampering
hide behind a plausible registration gap.

**Invalid is the loud one.** A record whose signature does not verify is worse than an unsigned record: an
unsigned record claims nothing, while a broken signature is a claim that failed. No surface presents them the
same way.

### Keys: rotation and revocation

A key is registered per application and agent with an id, a validity window and an optional revocation
instant. Agents hold a **list** of keys rather than one, because rotation needs an overlap: records already
written must stay verifiable with the key that signed them.

Every record records **which key** signed it. Without that a verifier would have to try every key an agent
ever held — and a revoked key would still verify, which makes revocation a formality.

**Revocation is judged against the signing time, not against now.** A record honestly signed before a key was
withdrawn stays verifiable. Treating revocation as retroactive would silently invalidate history that was
correct when it was written, and would make a key compromise look as though the agent had been lying all
along.

**A key id is immutable.** Registering an existing id with different key material is refused: it would
silently change what every already-signed record verifies against, which is indistinguishable from forging
history. Rotate by registering a new id.

### The signature is stored on ingest and verified on read

Ingest takes a signature as given and never rejects one. That is deliberate. The client spools records it
cannot deliver and dead-letters what the server refuses — a dead letter is a **hole in the audit trail**, and
a hole is worse than a record whose signature fails, because the failing record is visible and the hole is
not. Rejecting at ingest would also require a key to be registered before the first signed record arrives, so
a registration race would quietly turn honest records into gaps.

Verification therefore happens on read, and the verdict is computed every time rather than stored: a persisted
verdict goes stale the moment a key is registered or revoked, and a stale *"valid"* is the one answer an audit
trail must never give.

### Signature verification needs ledger access

**Scope statement:** checking *who signed* a record requires the key registry, which lives in the control
plane's database. An archive is a complete, self-contained proof of **chain integrity** — a third party can
verify it offline, forever, with the published format specification. Identifying the **signer** is a separate
question that needs the registry, in the same way verifying a certificate needs its issuer.

Concretely: `asdamir audit verify-archive` answers *"is this archive intact?"*, and
`asdamir audit verify-signatures` answers *"who signed these records?"*. Archive Format v1 is unchanged and
existing archives remain valid.

### What the chain cannot see, and what reports it

Signature columns sit **outside** the canonical body, so removing a signature breaks no hash — the chain still
reports `Valid`. `verify-signatures` therefore reports separately when a record is **unsigned although its
agent held a usable key at that moment**: either the signature was stripped, or the agent was misconfigured.
Both are worth seeing, and neither is visible anywhere else.

It is a finding, not a refusal. Requiring signatures would be a policy, and this reports rather than enforces.

### Algorithm

**ECDSA P-256 with SHA-256** (`ecdsa-p256-sha256`), signature in fixed-field form (64 bytes).

Ed25519 was the intended choice and was rejected on measurement: it does not exist in .NET 10 — no EdDSA type,
`curve25519` is not a supported named curve, and the OID resolves to nothing. Obtaining it would have required
a third-party crypto dependency in the framework **and** in the CLI, whose verifier is source-linked precisely
to avoid that weight. P-256 is in the box and produces the same 64-byte signature.

The one property lost is determinism, and its consequence is bounded: the signature is outside the canonical
body, so it affects neither the chain nor an archive's digest — it only means a conformance vector verifies a
signature instead of comparing it byte for byte.

**ML-DSA-65** (`ml-dsa-65`, FIPS 204; Core 2.7.0) is the post-quantum alternative: a quantum computer that
breaks P-256 does not break it. Signature 3309 bytes, public key registered as SPKI (1974 bytes, fits the
existing column). An agent chooses per key; the control plane and `asdamir audit verify-signatures` verify
both, by the algorithm the record names, with no setting.

```csharp
using var key = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);          // where the agent's key is made
byte[] seed = key.ExportMLDsaPrivateSeed();                          // 32 bytes — store it like any private key
byte[] spki = MlDsa65PublicKey.ToSubjectPublicKeyInfo(key.ExportMLDsaPublicKey()); // register this, Algo = 'ml-dsa-65'
var signer = MlDsa65AgentActionSigner.FromPrivateSeed("agent-key-2", seed);
```

**Where it can be verified.** .NET 10 implements ML-DSA only on top of OpenSSL 3.5 (Linux) or a current
Windows; on macOS and on Linux with OpenSSL 3.0 (Ubuntu 24.04) `MLDsa.IsSupported` is false. There a signed
ML-DSA record is reported as **`KeyUnavailable` — not checked**, never `Invalid`; the same record verifies on a
host that has the algorithm. So move an agent to ML-DSA once every place that verifies its records (the control
plane's host, the machine running `verify-signatures`) has it. The signature does not carry the chain, so
tamper evidence is unaffected either way.

The key is read from the SPKI by the framework itself (RFC 9881 form) and the signer takes the FIPS 204 seed,
not PKCS#8: in .NET 10 the SPKI and PKCS#8 imports of ML-DSA are marked for evaluation (`SYSLIB5006`), and a
stored contract is not tied to an API that may still change.

**Hybrid — ECDSA P-256 and ML-DSA-65 together** (`ecdsa-p256+ml-dsa-65`; Core 2.8.0). One key id names a
pair, and a record is **valid only when both signatures verify**. It keeps its standing while either algorithm
is unbroken: the classical half covers a flaw found in the young post-quantum algorithm, the post-quantum half
covers a quantum computer. This is the choice for an agent whose records must stay provable for years.

```csharp
using var signer = HybridAgentActionSigner.FromPrivateKeys("agent-key-3", ecdsaPkcs8, mlDsaSeed);
byte[] publicKey = signer.ExportPublicKey();   // register this, Algo = 'ecdsa-p256+ml-dsa-65' (~2070 bytes)
```

| Where it is verified | Both halves good | Classical half bad | Post-quantum half bad |
|---|---|---|---|
| Host with ML-DSA (OpenSSL 3.5, current Windows) | **Valid** | Invalid | Invalid |
| Host without (macOS, OpenSSL 3.0) | **KeyUnavailable** — not checked | Invalid | KeyUnavailable — not checked |

Without ML-DSA the classical half is still checked, and a bad one is reported; a good one is not enough to call
the record verified. **Format** (so another tool can verify it): the public key is DER
`SEQUENCE { ecdsaP256Spki, mlDsa65Spki }`; the signature is DER `SEQUENCE { OCTET STRING ecdsa(64),
OCTET STRING mlDsa(3309) }`; ECDSA-SHA256 signs `"asdamir/agent-action/hybrid/v1" ‖ 0x00 ‖ canonical prefix`
and ML-DSA-65 signs the canonical prefix with that label as its FIPS 204 context. The label means a half cut out
of a hybrid record does not verify as a single-algorithm one. It is our own format: the IETF composite-signature
draft is still changing, and .NET's implementation of it is marked for evaluation. Registering such a key needs
`AsdamirVault_223` (the column was 2000 bytes; the registration procedure used to cut a longer key silently).

### Hash version: SHA-256 or SHA-512

The chain is written in one of two canonicalization versions, chosen by the console setting
**`AgentAudit:LedgerHashVersion`** (Core 2.11.0, `AsdamirVault_224`/`_225`; **2 is the default** since `AsdamirVault_226`):

| Version | Row hash and segment digest | Specification |
|---|---|---|
| 1 | SHA-256, 32 bytes | [Canonicalization v1](agent-audit-canonicalization-v1.md), [Archive Format v1](agent-audit-archive-format-v1.md) |
| 2 (the default) | SHA-512, **64 bytes** | [Canonicalization v2](agent-audit-canonicalization-v2.md), [Archive Format v2](agent-audit-archive-format-v2.md) |

Why 2: a quantum computer weakens collision resistance by the hash's output length — about 2^85 for 32 bytes —
and the chain is what an archive kept for years is proven by. Setting 2 switches each chain at its next row (it
links to the last v1 hash); the setting is read on every write, no restart. **A chain never goes back:** with the
setting returned to 1, a chain that already holds v2 rows keeps writing v2. Verification never reads the setting —
every row is checked under the version it carries — and old rows are never re-hashed. Agents need no change: the
console builds the canonical body, and an agent's signature covers its own v1 body whatever the ledger's version.
An archive holds one version; export or fold each side of the switch separately.

A new installation writes its first chain in v2. `AsdamirVault_226` sets the setting to 2 only where it is still the seeded 1, no operator has saved it, and the ledger holds no row — an installation that cannot be told from a fresh one. An installation that already has a chain, or whose operator chose a value, keeps it: there the switch date stays the operator's decision, because archives exported after it need a v2-capable verifier (Core 2.11.0 / Tools 2.35.0). A missing or unreadable setting selects 2; only an explicit 1 selects SHA-256.

### Key handling is the operator's responsibility

Private keys never reach the control plane; signing happens on the agent's side. A design where the server
could sign would empty the claim the signature exists to make.

The framework imports a private key into a signer and does nothing else with it: it is not logged, not
persisted, not copied and never transmitted. Everything before that is yours — where the key is stored, who
can read it, and whether it can reach a log line, a crash dump or a configuration file in source control. A
signing key in a log is a signing key that is gone, and no API can prevent that from the inside.

HSM/KMS integration is **not** part of this version.

## When delivery fails

An audit record has no second copy, so the client never drops one quietly. Every path ends somewhere
accountable: delivered, spooled for retry, or dead-lettered with a standing alarm. That includes shutdown:
the batch the sink is in the middle of delivering when the process stops, and everything still queued behind
it, are handled by the same policy as any other undelivered record.

`AgentAuditOptions.OnSinkFailure` chooses the policy — a compliance decision, not a performance one:

| Mode | Behaviour |
|---|---|
| `Spool` *(default)* | Undelivered records go to a bounded local NDJSON spool and are replayed at startup **and while the process runs** — every `SpoolReplayInterval` (default 1 minute, floor 1 second), once delivery is healthy and the in-memory queue has room |
| `Throw` | Fail-closed: once delivery is failing, subsequent calls throw rather than let an unauditable action proceed |
| `DropAndWarn` | The gap is accepted and merely logged — **including records still held at shutdown**, which are dropped rather than spooled. Only for an advisory ledger — never for a record you may have to produce |

Because delivery is asynchronous, `Throw` cannot fail the very record that could not be sent; it fails the
**next** call. That is a real limitation of an asynchronous sink, and it is why `Spool` is the default.

### Permanent versus transient — and why an unknown status is transient

Each submitted record comes back with one of a **closed, versioned** set of statuses:

| Status | Meaning | Client action |
|---|---|---|
| `appended` | Written to the ledger | Done |
| `duplicate` | Already present — the expected result of an at-least-once replay | Done, successfully |
| `rejected` | **Permanent.** These exact bytes can never be written | Dead-letter it |
| `failed` | **Transient.** The same record may succeed later | Retry to the cap |

The split is what makes dead-lettering possible at all. Retry a permanent rejection for ever and the record
merely looks busy while the gap goes unnoticed; dead-letter a transient failure and you discard a record that
would have succeeded. Both are silent audit gaps.

**A status this client version does not recognise is always treated as TRANSIENT.** The response carries a
contract version precisely so new statuses can be added; assuming an unknown one is permanent would silently
discard a record that a newer server considered retryable. The retry cap
(`AgentAuditOptions.MaxDeliveryAttempts`) is what stops such a record circulating for ever.

The same event id may come back **twice** in one response — the same record recorded twice lands in one batch,
and the server answers `appended` for one copy and `duplicate` for the other. The client accepts that; when
the answers for one id differ, the one saying the record **is** in the ledger applies to every copy of it.

### An outage does not spend the retry budget

`MaxDeliveryAttempts` counts failures that are **about the record**: a per-item transient status, a missing
per-item result, or a request the server refused as malformed (for example a `400`, `404` or `413`). A failure
that is about the **service** says nothing about the record and spends nothing:

- a connection failure or a timeout,
- any `5xx`, a `408` or a `429`,
- a `401` or `403` — almost always a misconfigured or expired key, which an operator fixes.

In those cases the batch is held and retried with exponential backoff for as long as the outage lasts and is
**never dead-lettered for it**; the sink logs once when the ingest becomes unreachable and once when delivery
resumes. Discarding records because a key expired would turn a configuration mistake into permanent data loss.

There are therefore exactly **two routes into the dead letter**: a status known to be permanent, and a
failure about the record itself (an unknown or transient status, or a refused request) that exhausted the
retry cap.

### The dead-letter alarm is persistent by design

A dead-lettered record is a **hole in the audit trail**. It is written to a separate `dead-letter.ndjson` file,
counted, and reported at **error level** — the level the framework forwards to central error monitoring — both
when it happens and **repeatedly thereafter**, every `DeadLetterWarningInterval`, for as long as anything
remains dead-lettered.

The alarm is deliberately **not** warn-once, and the count is re-derived from the file at startup, so **a
restart does not silence it**. A warning that a restart clears is a warning that will be cleared by a restart.
It stops only when someone deals with the file.

## Permissions

Four separate permissions, because reading, verifying, asking to fold and allowing a fold are genuinely
different powers — folding removes rows and is the only one that can destroy evidence:

- `ent.agentaudit.read` — view records and chain state
- `ent.agentaudit.verify` — run a chain verification
- `ent.agentaudit.fold.propose` — export a range and open a fold proposal
- `ent.agentaudit.fold.approve` — decide on a proposal, and execute an approved one

**Why the fold permission was split rather than kept as one.** A single code cannot express *may ask* versus
*may allow*: whoever holds it holds both halves, and the second pair of eyes becomes a step the same person
completes alone. `AsdamirVault_134` therefore replaced `ent.agentaudit.fold` with the pair above and
**deleted** the old code rather than deprecating it — a permission left seeded keeps satisfying any policy that
still requires it.

### Roles: who holds them

| Role | `read` | `verify` | `fold.propose` | `fold.approve` |
|---|:--:|:--:|:--:|:--:|
| **SuperAdmin** | ✅ | ✅ | ✅ | ✅ |
| **Auditor** | ✅ | ✅ | **no** | **no** |

**Why an Auditor exists at all.** Until `AsdamirVault_132` all three permissions belonged to SuperAdmin
alone — the widest authority on the platform, and therefore *the actor most in need of auditing*. An audit
trail that only its own subject can read is the classic failure shape. The argument is the same one
[Archive Format v1](agent-audit-archive-format-v1.md) makes outward ("if verification depends on the closed
component, assurance collapses to trusting the vendor"), turned inward.

**Why the Auditor cannot fold.** Folding is the one irreversible operation here: it removes rows. The party
auditing must not be able to destroy what it audits. The omission is deliberate and is asserted at the API,
not merely hidden in the console — the fold panel is not offered to a non-holder, but that is a courtesy;
the policy refuses the request whether or not the page was ever opened.

**SuperAdmin is unchanged, deliberately.** The aim is to ADD a second pair of eyes, not to remove the first.

### Migration note: this enables a second operator, it does not create one

`AsdamirVault_134` seeds both fold permissions and grants them to `SuperAdmin`. It creates **no** additional
operator and assigns **no** role to anyone. Who proposes and who approves is a human decision about your
organization, and a migration that invented a second account would be answering it on your behalf.

The consequence is worth stating plainly rather than discovering: **on a fresh install, or on any deployment
with exactly one console operator, folding cannot complete.** The proposal step works; the decision step
refuses, because the only available decider is the proposer. That is the rule working, not a defect — the
console says so on screen rather than leaving a dead button.

To enable folding, give a second operator `ent.agentaudit.fold.approve`. Note that `SuperAdmin` and `AppAdmin`
cannot be hand-assigned for this purpose (the API refuses it): they derive their permissions from the built-in
catalogue, so granting one to obtain an approver would hand over the entire platform. Create a role carrying
just the approve permission, or use `Auditor` plus that one grant.

**Scope — the role is app-scoped, its READ is not.** Roles in this schema carry an `AppId`, and `Auditor` is
no exception. But an auditor who can see only one application audits nothing, so the ledger endpoints are
cross-app by construction and an Auditor reads **every** app's chain. That is a deliberate deviation from
"a role is scoped to one app", and it is contained: it applies to the ledger endpoints and to nothing else.
The negative test set asserts that reach does not extend to the app registry, the user directory, role
administration, app configuration or localization — **one surface at a time**, because a single "cannot do
admin things" assertion would pass while one specific endpoint stood open.

### The honesty boundary — what a role does NOT establish

**This is access control. It is not evidence.**

The Auditor role answers *"who may look?"*. Whether what they see is TRUE is a different question, answered
by the hash chain (this page) and by [independent verification](agent-audit-archive-format-v1.md) — never by
the role. A narrative that blends the two claims a stronger guarantee than exists: granting a read
permission to a second person adds a witness, not integrity. Integrity was already there, or it was not, and
no role changes which.

Concretely: an Auditor reading a chain that reports `Valid` has learned that *this database's rows hash
consistently*. That is exactly what a SuperAdmin reading the same screen learns. What separation of duties
adds is that the reading is no longer performed solely by the party with the most to hide — a governance
property, not a cryptographic one.

## See also

- [Canonicalization v2 (SHA-512)](agent-audit-canonicalization-v2.md) · [Archive Format v2](agent-audit-archive-format-v2.md)

- **[Canonicalization Specification v1](agent-audit-canonicalization-v1.md)** — the normative wire format:
  field order, byte encodings, the hash chain, the tombstone exception, and the verification algorithm.
  Enough to write an **independent verifier** in any language, with frozen
  [golden vectors](agent-audit-golden-vectors-v1.json) to check it against. Read it if you need to prove the
  ledger's integrity without trusting our tooling.
- **[Archive Format v1](agent-audit-archive-format-v1.md)** — what a folded segment is exported to, and
  how to verify one **without the product**: no database, no control plane, no network. Read its
  "assurance boundary" section before quoting any verification result.
- [Audit Logging](audit-logging.md) · [Authorization](authorization.md) · [Observability](observability.md)
