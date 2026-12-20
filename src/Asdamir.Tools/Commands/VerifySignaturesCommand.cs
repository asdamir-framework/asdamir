// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later

using System.CommandLine;
using System.Globalization;
using Asdamir.Core.AgentAudit;
using Microsoft.Data.SqlClient;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir audit verify-signatures</c> — checks agent signatures in a live ledger.
/// </summary>
/// <remarks>
/// <para><b>Why this is not part of <c>verify-archive</c>.</b> Archive Format v1 is frozen and its published
/// specification says a conforming verifier <b>MUST NOT</b> treat the signature fields as evidence. Making the
/// archive verifier check them would therefore be a format change by the format's own rules, and Faz 3a
/// deliberately does not produce a v2. So the split is: <c>verify-archive</c> answers "is this archive
/// internally intact", and this command answers "who signed these records" — the second needs the key
/// registry, which lives in the database and is not in the ZIP.</para>
///
/// <para><b>Signature verification requires ledger access. That is a scope statement, not a shortfall.</b> A
/// third party holding only an archive can still verify the chain end to end; identifying the signer is a
/// separate question that needs the registry, exactly as verifying a certificate needs its issuer.</para>
///
/// <para><b>Exit codes stay inside the existing band.</b> Invalid signatures are FINDINGS (1), the same as any
/// other gate in this CLI. A new verdict number would collide with <c>verify-archive</c>'s 0–4, where the
/// numbers already mean something else.</para>
/// </remarks>
public static class VerifySignaturesCommand
{
    /// <summary>Builds the command.</summary>
    /// <returns>The configured <c>verify-signatures</c> command.</returns>
    public static Command Build() => Build((connection, appCode, tenant, oracle) => Run(connection, appCode, tenant, oracle));

    /// <summary>
    /// Builds the command around an explicit verification delegate — the seam that lets a test drive the REAL
    /// option binding and exit-code propagation without a database.
    /// </summary>
    /// <remarks>
    /// <b>The handler assigns <c>ctx.ExitCode</c>; it does not return the code.</b> It used to be
    /// <c>SetHandler((string cs, string? code, string? tn) =&gt; Run(cs, code, tn), …)</c>. System.CommandLine
    /// 2.0.0-beta4 has no <c>Func&lt;T1,T2,T3,int&gt;</c> overload, so that lambda bound to the
    /// <c>Action&lt;T1,T2,T3&gt;</c> one and the returned <see cref="int"/> was silently DISCARDED: a ledger
    /// with INVALID signatures printed the finding and still exited <c>0</c> — a verification gate that could
    /// not fail. The compiler says nothing, because discarding a lambda's result is legal.
    /// </remarks>
    /// <param name="verify">Runs the verification and returns the exit code (connection, app code, tenant).</param>
    /// <returns>The configured <c>verify-signatures</c> command.</returns>
    internal static Command Build(Func<string, string?, string?, int> verify) => Build((connection, appCode, tenant, _) => verify(connection, appCode, tenant));

    /// <summary>The same, for a delegate that is also told the vault's product (true = Oracle).</summary>
    /// <param name="verify">Runs the verification and returns the exit code (connection, app code, tenant, Oracle).</param>
    /// <returns>The configured <c>verify-signatures</c> command.</returns>
    internal static Command Build(Func<string, string?, string?, bool, int> verify)
    {
        var connection = new Option<string>("--connection", "AsdamirVault connection string. " + VaultConnection.OptionHint);
        var appCode = new Option<string>("--app-code", "Restrict to one registered application code.");
        var tenant = new Option<string>("--tenant", "Restrict to one tenant.");
        var provider = new Option<string>(OracleVault.OptionName, () => "", "The database product the AsdamirVault runs on: 'sqlserver' (default) or 'oracle'.");

        var cmd = new Command(
            "verify-signatures",
            "Verify agent signatures in the live ledger against the registered public keys.");
        cmd.AddOption(connection);
        cmd.AddOption(appCode);
        cmd.AddOption(tenant);
        cmd.AddOption(provider);

        cmd.SetHandler(ctx =>
        {
            var resolved = VaultConnection.Resolve(ctx.ParseResult.GetValueForOption(connection));
            if (resolved.Length == 0)
            {
                // No longer a parser-required option (the environment variable is an equal source), so the
                // "nothing to connect to" case is refused here — as a usage error, before anything is read.
                Console.Error.WriteLine($"No connection. Pass --connection or set the {VaultConnection.EnvironmentVariable} environment variable.");
                ctx.ExitCode = ExitCodes.Usage;
                return;
            }
            if (!OracleVault.TryResolve(ctx.ParseResult.GetValueForOption(provider), null, out var oracle))
            {
                ctx.ExitCode = ExitCodes.Usage;
                return;
            }
            ctx.ExitCode = verify(resolved, ctx.ParseResult.GetValueForOption(appCode), ctx.ParseResult.GetValueForOption(tenant), oracle);
        });

        return cmd;
    }

    private static int Run(string connectionString, string? appCode, string? tenantId, bool oracle)
    {
        try
        {
            return Verify(connectionString, appCode, tenantId, oracle);
        }
        catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException or ArgumentException or FormatException)
        {
            // An unreachable server, a wrong login, a malformed connection string, a database without the
            // ledger: NOTHING was verified. That is not a finding (1 would read as "invalid signatures") and
            // not an internal error (it used to escape as one, with "please report it") — the command could
            // not examine what it was pointed at.
            Console.Error.WriteLine($"verify-signatures: could not read the ledger — {ex.Message}");
            Console.Error.WriteLine("Nothing was verified. Check --connection (it must point at AsdamirVault).");
            return ExitCodes.Usage;
        }
    }

    private static int Verify(string connectionString, string? appCode, string? tenantId, bool oracle)
    {
        var verifier = new AgentActionSignatureVerifier();
        int unsigned = 0, valid = 0, invalid = 0, unavailable = 0, silentlyUnsigned = 0;
        var offenders = new List<string>();
        var silent = new List<string>();

        // CLI setup context; IDbConnectionFactory is a runtime multi-tenant abstraction that does not exist
        // here — the same reason db-apply and localization-verify carry this suppression.
        using System.Data.Common.DbConnection conn = oracle
            ? new Oracle.ManagedDataAccess.Client.OracleConnection(connectionString) // audit-lint:ignore AUD002
            : new SqlConnection(connectionString); // audit-lint:ignore AUD002
        conn.Open();

        // One statement, written for each product: the tables without a schema prefix on Oracle, a flag as
        // NUMBER(1), a parameter as :name. Which records it reads, and in which order, is the same.
        using var cmd = conn.CreateCommand();
        var t = oracle ? "" : "dbo.";
        var p = oracle ? ":" : "@";
        var flag = oracle ? "NUMBER(1)" : "BIT";
        cmd.CommandText = $"""
            SELECT l.AppId, l.TenantId, l.SeqNo, l.AgentId, l.OccurredAtUtc, l.HashVersion,
                   l.RecordKind, l.EventId, l.AgentVersion, l.ModelId, l.AuthorityKind,
                   l.OnBehalfOfUserId, l.SessionId, l.InvocationId, l.CorrelationId, l.ActionType,
                   l.TargetType, l.TargetId, l.Decision, l.Outcome, l.InputDigest, l.OutputDigest,
                   l.ErrorCode, l.ErrorDigest,
                   l.SignatureAlgo, l.Signature, l.SigningKeyId,
                   k.Algo AS KeyAlgo, k.PublicKey, k.ValidFromUtc, k.ValidToUtc, k.RevokedAtUtc,
                   CAST(CASE WHEN EXISTS (
                        SELECT 1 FROM {t}AgentSigningKeys u
                         WHERE u.AppId = l.AppId AND u.AgentId = l.AgentId
                           AND l.OccurredAtUtc >= u.ValidFromUtc
                           AND (u.ValidToUtc   IS NULL OR l.OccurredAtUtc <  u.ValidToUtc)
                           AND (u.RevokedAtUtc IS NULL OR l.OccurredAtUtc <  u.RevokedAtUtc))
                        THEN 1 ELSE 0 END AS {flag}) AS HadUsableKey
              FROM {t}AgentActionLedger l
              LEFT JOIN {t}Apps a ON a.AppId = l.AppId
              LEFT JOIN {t}AgentSigningKeys k
                     ON k.AppId = l.AppId AND k.AgentId = l.AgentId AND k.KeyId = l.SigningKeyId
             WHERE l.RecordKind <> 2
               AND ({p}appCode IS NULL OR a.Code = {p}appCode)
               AND ({p}tenantId IS NULL OR l.TenantId = {p}tenantId)
             ORDER BY l.AppId, l.TenantId, l.SeqNo
            """;
        if (cmd is Oracle.ManagedDataAccess.Client.OracleCommand oracleCmd)
        {
            oracleCmd.BindByName = true;
            oracleCmd.Parameters.Add(new Oracle.ManagedDataAccess.Client.OracleParameter("appCode", Oracle.ManagedDataAccess.Client.OracleDbType.NVarchar2) { Value = (object?)appCode ?? DBNull.Value });
            oracleCmd.Parameters.Add(new Oracle.ManagedDataAccess.Client.OracleParameter("tenantId", Oracle.ManagedDataAccess.Client.OracleDbType.NVarchar2) { Value = (object?)tenantId ?? DBNull.Value });
        }
        else
        {
            ((SqlCommand)cmd).Parameters.AddWithValue("@appCode", (object?)appCode ?? DBNull.Value);
            ((SqlCommand)cmd).Parameters.AddWithValue("@tenantId", (object?)tenantId ?? DBNull.Value);
        }

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var r = reader;
            var state = Evaluate(reader, verifier);
            switch (state)
            {
                case AgentSignatureState.Valid: valid++; break;
                case AgentSignatureState.Invalid:
                    invalid++;
                    offenders.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"  {reader.GetString(reader.GetOrdinal("TenantId"))} #{Long(reader, "SeqNo")} — signature does NOT verify"));
                    break;
                case AgentSignatureState.KeyUnavailable: unavailable++; break;
                default:
                    unsigned++;

                    // The Faz 3a finding the chain structurally cannot produce. Signature columns are OUTSIDE
                    // the canonical body, so REMOVING a signature breaks no hash and the chain still reports
                    // Valid. The only way to notice is to ask a different question: did this agent hold a
                    // usable key at the moment it acted? If it did and the record is unsigned, either the
                    // signature was stripped or the agent was misconfigured — both are worth seeing, and
                    // neither is visible anywhere else.
                    //
                    // It is a FINDING, not a refusal. Rejecting unsigned records would be a policy, and policy
                    // is deliberately out of scope: this reports, it does not enforce.
                    if (!r.IsDBNull(r.GetOrdinal("HadUsableKey")) && Long(r, "HadUsableKey") != 0)
                    {
                        silentlyUnsigned++;
                        silent.Add(string.Create(
                            CultureInfo.InvariantCulture,
                            $"  {r.GetString(r.GetOrdinal("TenantId"))} #{Long(r, "SeqNo")} — unsigned, but {r.GetString(r.GetOrdinal("AgentId"))} held a usable key"));
                    }

                    break;
            }
        }

        var total = unsigned + valid + invalid + unavailable;
        Console.WriteLine($"verify-signatures: {total} record(s) — {valid} valid, {unsigned} unsigned, {unavailable} not checked (key unavailable), {invalid} INVALID.");

        // The three non-valid states are never collapsed. "Unsigned" claims nothing, "not checked" means the
        // check did not happen, and "invalid" is a claim that failed — reporting them as one number would
        // hide the only one that is an alarm.
        if (unavailable > 0)
            Console.WriteLine($"  ⚠️  {unavailable} signed record(s) could NOT be checked — their key is unknown, expired or revoked. A skip is not a pass.");

        if (silentlyUnsigned > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"⚠️  {silentlyUnsigned} record(s) are UNSIGNED although the agent held a usable key at the time.");
            Console.WriteLine("    The chain cannot see this: signatures are outside the canonical body, so a stripped");
            Console.WriteLine("    signature leaves every hash intact. Either the signature was removed, or the agent");
            Console.WriteLine("    was not configured to sign. Reported, not refused — enforcing would be a policy.");
            foreach (var line in silent.Take(20)) Console.WriteLine(line);
            if (silent.Count > 20) Console.WriteLine($"    … and {silent.Count - 20} more.");
        }

        if (invalid == 0) return ExitCodes.Success;

        Console.WriteLine();
        Console.WriteLine("INVALID signatures (worse than unsigned — an unsigned record claims nothing, a broken signature is a claim that failed):");
        foreach (var line in offenders.Take(50)) Console.WriteLine(line);
        if (offenders.Count > 50) Console.WriteLine($"  … and {offenders.Count - 50} more.");

        return ExitCodes.Findings;
    }

    private static AgentSignatureState Evaluate(System.Data.Common.DbDataReader r, IAgentActionSignatureVerifier verifier)
    {
        var algo = Str(r, "SignatureAlgo");
        var sig = Bytes(r, "Signature");
        if (algo is null || sig is null || sig.Length == 0) return AgentSignatureState.Unsigned;

        var keyId = Str(r, "SigningKeyId");
        var publicKey = Bytes(r, "PublicKey");
        if (keyId is null || publicKey is null) return AgentSignatureState.KeyUnavailable;

        var key = new AgentSigningKey(
            keyId, r.GetString(r.GetOrdinal("AgentId")), Str(r, "KeyAlgo") ?? string.Empty, publicKey,
            r.GetDateTime(r.GetOrdinal("ValidFromUtc")), Date(r, "ValidToUtc"), Date(r, "RevokedAtUtc"));

        var record = new AgentActionRecord
        {
            EventId = Id(r, "EventId"),
            TenantId = r.GetString(r.GetOrdinal("TenantId")),
            OccurredAtUtc = r.GetDateTime(r.GetOrdinal("OccurredAtUtc")),
            AgentId = r.GetString(r.GetOrdinal("AgentId")),
            AgentVersion = Str(r, "AgentVersion"),
            ModelId = Str(r, "ModelId"),
            AuthorityKind = (AgentAuthorityKind)(byte)Long(r, "AuthorityKind"),
            OnBehalfOfUserId = r.IsDBNull(r.GetOrdinal("OnBehalfOfUserId")) ? null : (int)Long(r, "OnBehalfOfUserId"),
            SessionId = Str(r, "SessionId"),
            InvocationId = Str(r, "InvocationId"),
            CorrelationId = Str(r, "CorrelationId"),
            ActionType = r.GetString(r.GetOrdinal("ActionType")),
            TargetType = Str(r, "TargetType"),
            TargetId = Str(r, "TargetId"),
            Decision = (AgentActionDecision)(byte)Long(r, "Decision"),
            Outcome = (AgentActionOutcome)(byte)Long(r, "Outcome"),
            InputDigest = Bytes(r, "InputDigest"),
            OutputDigest = Bytes(r, "OutputDigest"),
            ErrorCode = Str(r, "ErrorCode"),
            ErrorDigest = Bytes(r, "ErrorDigest"),
        };

        // The ZERO AppId is the signing contract, not a placeholder: canonical field 2 is resolved from the
        // ingest token, so an agent cannot know it and does not sign it. Both sides zero it or nothing verifies.
        //
        // And the layout is the AGENT's, version 1, whatever version the ledger stored the row in: the agent
        // signs before the ledger decides how to hash. Rebuilding the body with the row's HashVersion (as this
        // did until Tools 2.47.0) reported every honest signature on a version-2 row — what a new installation
        // writes — as INVALID. The console's evaluator had been corrected for exactly this; this command, its
        // sibling, had not, and no test of it read a ledger.
        var body = AgentActionCanonicalizer.BuildPrefix(
            Guid.Empty, record, (byte)Long(r, "RecordKind"), AgentActionCanonicalizer.HashVersion1);

        return verifier.Verify(
            body, new AgentActionSignature(algo, keyId, sig), key, record.OccurredAtUtc);
    }

    // A whole number, whatever the product hands it over as (a tinyint, a bit, an Oracle NUMBER as a decimal).
    private static long Long(System.Data.Common.DbDataReader r, string c)
        => Convert.ToInt64(r.GetValue(r.GetOrdinal(c)), CultureInfo.InvariantCulture);

    // A Guid: SQL Server hands one over; Oracle holds it as RAW(16), big-endian (the framework's stored form).
    private static Guid Id(System.Data.Common.DbDataReader r, string c)
        => r.GetValue(r.GetOrdinal(c)) is byte[] raw ? new Guid(raw, bigEndian: true) : r.GetGuid(r.GetOrdinal(c));

    private static string? Str(System.Data.Common.DbDataReader r, string c)
        => r.IsDBNull(r.GetOrdinal(c)) ? null : r.GetString(r.GetOrdinal(c));

    private static byte[]? Bytes(System.Data.Common.DbDataReader r, string c)
        => r.IsDBNull(r.GetOrdinal(c)) ? null : (byte[])r[c];

    private static DateTime? Date(System.Data.Common.DbDataReader r, string c)
        => r.IsDBNull(r.GetOrdinal(c)) ? null : r.GetDateTime(r.GetOrdinal(c));
}
