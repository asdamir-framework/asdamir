# Agent Action Ledger — Archive Format Specification v2

**Status:** normative. **FormatVersion:** `2`. Archive Format v2 is
[Archive Format v1](agent-audit-archive-format-v1.md) for segments of
[HashVersion 2](agent-audit-canonicalization-v2.md) rows. Container, members, NDJSON layout, the verification
algorithm (§9 of v1) and the four results with their exit codes are unchanged; this page states only the
differences.

## Differences from v1

| | v1 | v2 |
|---|---|---|
| `manifest.FormatVersion` | `1` | `2` |
| `manifest.HashVersion` | `1` | `2` — **FormatVersion and HashVersion must be equal**; any other pairing is a format error, and NO checks are performed |
| `RowHash` (every row), `RowHashAtEnd`, `SegmentDigest` | 64 hex characters (SHA-256) | **128** hex characters (SHA-512) |
| `PrevHash` (row), `PrevHashAtStart` | 64 hex characters | 128 hex characters — or **64** when the segment starts at the row where its chain switched from v1. A 64-character `PrevHash` anywhere else breaks that row's hash or link and is reported **Broken** |
| Row hash in step 5 | SHA-256 | SHA-512 |
| Segment digest in step 7 | SHA-256 over 32-byte hashes | SHA-512 over 64-byte hashes |
| `InputDigest`, `OutputDigest`, `ErrorDigest` | 64 hex characters | 64 **or** 128 hex characters (the agent's choice; see Canonicalization v2 §2) |
| Expected digest (the anchor) | 64 hex characters | 128 hex characters |

## Version handling

- A verifier that implements only v1 refuses a v2 archive as an unsupported format/hash version — never a verdict.
- A verifier that implements both dispatches on the manifest. `asdamir audit verify-archive` (Tools 2.35.0+) and
  `AgentLedgerArchiveVerifier.Default` (Core 2.11.0+) implement both; `--expected-digest` takes 64 or 128 hex
  characters.
- The C# verifier and the independent Python verifier are checked against the same matrix of v2 cases,
  including an archive that breaks two rules at once.

## See also

- [Canonicalization v2](agent-audit-canonicalization-v2.md)
- [Archive Format v1](agent-audit-archive-format-v1.md)
