// Copyright (C) 2026 Orhan Özşahin — Asdamir.
// Licensed under the GNU Lesser General Public License v3.0. See LICENSE.
// SPDX-License-Identifier: LGPL-3.0-or-later
//
// This file is part of the Asdamir open core. It is free software: you can redistribute it
// and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation, either version 3 of the License, or (at your option) any later
// version. It is distributed WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU LGPL for more details.

using System.CommandLine;
using Microsoft.Data.SqlClient;

namespace Asdamir.Tools.Commands;

/// <summary>
/// <c>asdamir secrets …</c> — operator tooling for the at-rest encryption key
/// (<c>Security:EncryptionKey</c>) used by Core's EncryptionService. The crypto is re-implemented locally
/// in <see cref="SecretCrypto"/> (byte-compatible) so this CLI tool doesn't bundle all of Asdamir.Core.
///
/// Rotating that key is destructive: every value encrypted under it (the AsdamirVault
/// <c>Apps.EncryptedClientSecret</c> rows and any <c>AppConfigurations</c> row with
/// <c>IsEncrypted = 1</c>, and a secret setting's push queued in <c>FailedSyncOps</c>) becomes undecryptable the moment the deployment switches keys,
/// which breaks AppManagement's orchestration (it can't fetch app client secrets). A free-mode app keeps the
/// same kind of values in its own database (settings, authenticator keys); the commands work there too.
/// <c>secrets rotate-key</c> performs the re-encryption pass so the rotation is safe.
///
/// Keys are NEVER persisted by this tool. They are read from environment variables by default
/// (so they don't land in shell history); flags override only for interactive use.
/// </summary>
public static class SecretsCommand
{
    // Env var names (preferred over flags so secrets stay out of shell history / process args).
    private const string EnvOldKey = "ASDAMIR_OLD_ENCRYPTION_KEY";
    private const string EnvOldSalt = "ASDAMIR_OLD_ENCRYPTION_SALT";
    private const string EnvNewKey = "ASDAMIR_NEW_ENCRYPTION_KEY";
    private const string EnvNewSalt = "ASDAMIR_NEW_ENCRYPTION_SALT";
    private const string EnvKey = "ASDAMIR_ENCRYPTION_KEY";
    private const string EnvSalt = "ASDAMIR_ENCRYPTION_SALT";

    public static Command Build()
    {
        var cmd = new Command("secrets",
            "Secret tooling: re-encrypt stored secrets on Security:EncryptionKey rotation, encrypt secret settings still stored as plaintext, rewrite values still in the legacy v1 (AES-CBC) form, produce an encrypted value, generate a JWT signing key pair, or check that every Gateway trusts a new signing key.");
        cmd.AddCommand(BuildRotateKey());
        cmd.AddCommand(BuildEncrypt());
        cmd.AddCommand(BuildEncryptPlaintext());
        cmd.AddCommand(BuildUpgradeLegacy());
        cmd.AddCommand(BuildNewSigningKey());
        cmd.AddCommand(GatewayKeyCheckCommand.Build());
        return cmd;
    }

    // ───────────────────────────── rotate-key ─────────────────────────────

    private static Command BuildRotateKey()
    {
        var connOpt = new Option<string>(new[] { "--connection", "-c" },
            () => "", "Full ADO.NET connection string to AsdamirVault, or to a free-mode app's own database. Wins over --server/--database/--user/--password. " + VaultConnection.OptionHint);
        var serverOpt = new Option<string>(new[] { "--server", "-S" }, () => "localhost", "SQL Server instance (when --connection is omitted).");
        var databaseOpt = new Option<string>(new[] { "--database", "-d" }, () => "", "Database name. Default: the one named in --connection, or AsdamirVault with --server.");
        var userOpt = new Option<string>(new[] { "--user", "-U" }, () => "", "SQL login (SQL auth). Omit for Windows integrated auth.");
        var passwordOpt = new Option<string>(new[] { "--password", "-P" }, () => "", "Password for --user.");

        var oldKeyOpt = new Option<string>("--old-key", () => "", $"Current encryption key. Default: ${EnvOldKey}.");
        var oldSaltOpt = new Option<string>("--old-salt", () => "", $"Current encryption salt (if Security:EncryptionSalt is set). Default: ${EnvOldSalt}.");
        var newKeyOpt = new Option<string>("--new-key", () => "", $"New encryption key (≥32 chars). Default: ${EnvNewKey}.");
        var newSaltOpt = new Option<string>("--new-salt", () => "", $"New encryption salt (if you use one). Default: ${EnvNewSalt}.");
        var applyOpt = new Option<bool>("--apply", () => false, "Write the re-encrypted values. Without it, runs a DRY-RUN (decrypt + re-encrypt + verify in memory, no writes).");
        var rotateKdfOpt = KdfOption();
        var rotateProviderOpt = ProviderOption();

        var cmd = new Command("rotate-key",
            "Re-encrypt every at-rest secret in AsdamirVault — or in a free-mode app's own database — from the OLD key to the NEW key (Apps.EncryptedClientSecret, AppConfigurations where IsEncrypted=1, queued secret pushes in FailedSyncOps, and the authenticator keys in UserSecondSteps). Dry-run unless --apply; refuses, naming every row, if any value opens under neither key.")
        {
            connOpt, serverOpt, databaseOpt, userOpt, passwordOpt,
            oldKeyOpt, oldSaltOpt, newKeyOpt, newSaltOpt, applyOpt, rotateKdfOpt, rotateProviderOpt,
        };

        cmd.SetHandler(async ctx =>
        {
            var p = ctx.ParseResult;
            ctx.ExitCode = await RotateAsync(
                VaultConnection.Resolve(p.GetValueForOption(connOpt)), p.GetValueForOption(serverOpt) ?? "localhost",
                p.GetValueForOption(databaseOpt) ?? "", p.GetValueForOption(userOpt) ?? "",
                p.GetValueForOption(passwordOpt) ?? "",
                Resolve(p.GetValueForOption(oldKeyOpt), EnvOldKey), Resolve(p.GetValueForOption(oldSaltOpt), EnvOldSalt),
                Resolve(p.GetValueForOption(newKeyOpt), EnvNewKey), Resolve(p.GetValueForOption(newSaltOpt), EnvNewSalt),
                p.GetValueForOption(applyOpt), p.GetValueForOption(rotateKdfOpt), p.GetValueForOption(rotateProviderOpt));
        });
        return cmd;
    }

    private static async Task<int> RotateAsync(
        string connection, string server, string database, string user, string password,
        string oldKey, string oldSalt, string newKey, string newSalt, bool apply, string? kdfName = "sha256", string? vaultProvider = "")
    {
        if (ParseKdf(kdfName) is not { } kdf) { Console.Error.WriteLine(KdfUsage); return ExitCodes.Usage; }
        if (string.IsNullOrWhiteSpace(oldKey) || string.IsNullOrWhiteSpace(newKey))
        {
            Console.Error.WriteLine($"Both keys are required. Set --old-key/--new-key or the {EnvOldKey}/{EnvNewKey} env vars.");
            return ExitCodes.Usage;
        }
        if (oldKey == newKey && oldSalt == newSalt)
        {
            Console.Error.WriteLine("The new key/salt are identical to the old — nothing to rotate.");
            return ExitCodes.Usage;
        }

        SecretCrypto oldSvc, newSvc;
        try
        {
            oldSvc = MakeService(oldKey, oldSalt);
            newSvc = MakeService(newKey, newSalt, kdf);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Invalid key/salt: {ex.Message}");
            return ExitCodes.Usage;
        }

        if (!TryVaultTarget(vaultProvider, connection, server, database, user, password, out var oracle, out var connStr)) return ExitCodes.Usage;

        Console.WriteLine(apply
            ? "Rotating encryption key (APPLY — writing re-encrypted values, single transaction)."
            : "Rotating encryption key (DRY-RUN — verifying re-encryption, no writes; pass --apply to commit).");

        try
        {
            await using var db = await VaultDb.OpenAsync(oracle, connStr);
            var tx = db.Tx;

            var vault = await IsVaultAsync(db);

            var unreadable = new List<string>();
            var apps = vault
                ? await RotateTableAsync(db, oldSvc, newSvc, apply, unreadable, table: "Apps", keyCol: "AppId", valueCol: "EncryptedClientSecret", filter: null)
                : default;
            var cfgs = await RotateTableAsync(db, oldSvc, newSvc, apply, unreadable,
                table: "AppConfigurations", keyCol: "Id", valueCol: "Value", filter: "IsEncrypted = 1", plaintextIsAnError: true, nameCol: "Key");
            // A secret setting's push waiting to be retried carries the value encrypted (AsdamirVault_161);
            // a non-secret one is plain JSON and is not selected. Left out, a queued secret push could not
            // be read once the new key is live.
            var queued = vault
                ? await RotateTableAsync(db, oldSvc, newSvc, apply, unreadable, table: "FailedSyncOps", keyCol: "Id", valueCol: "AppConfigBody", filter: "AppConfigBody LIKE N'v2:%'")
                : default;
            // The authenticator keys of the second sign-in step (AsdamirVault_286). Left out, nobody who set an
            // authenticator up could sign in once the new key is live.
            var totp = await db.HasTableAsync("UserSecondSteps")
                ? await RotateTableAsync(db, oldSvc, newSvc, apply, unreadable, table: "UserSecondSteps", keyCol: "Id", valueCol: "SecretEnc", filter: null, nameCol: "UserId")
                : default;
            if (unreadable.Count > 0)
                throw new RotationException(
                    $"{unreadable.Count} value(s) cannot be decrypted with the OLD key (nor the NEW key):\n  " +
                    string.Join("\n  ", unreadable) +
                    "\nCheck --old-key/--old-salt — they must match the key the data was encrypted with. A value that was " +
                    "written under some other key must be replaced (" + (vault
                        ? "for an app's client secret: rotate it in the console"
                        : "a setting: write its row again, encrypted with `asdamir secrets encrypt`; an authenticator key: remove that person's second step with the procedure UserSecondStep_Remove, they then set it up again") +
                    ") before the rotation can run.");
            var plaintextSecrets = await CountPlaintextSecretsAsync(db);

            if (apply) await tx.CommitAsync(); else await tx.RollbackAsync();

            Console.WriteLine();
            if (vault) Console.WriteLine($"Apps.EncryptedClientSecret : {apps.Rotated} re-encrypted, {apps.AlreadyNew} already on new key, {apps.Total} total.");
            Console.WriteLine($"AppConfigurations (IsEncrypted=1): {cfgs.Rotated} re-encrypted, {cfgs.AlreadyNew} already on new key, {cfgs.Total} total.");
            if (vault) Console.WriteLine($"FailedSyncOps (queued secret pushes): {queued.Rotated} re-encrypted, {queued.AlreadyNew} already on new key, {queued.Total} total.");
            Console.WriteLine($"UserSecondSteps (authenticator keys): {totp.Rotated} re-encrypted, {totp.AlreadyNew} already on new key, {totp.Total} total.");
            if (totp.Total > 0)
                Console.WriteLine("Note: recovery codes are stored as digests under the key and cannot be carried over: everyone with an authenticator makes new ones on \"Account security\" (their authenticator keeps working).");
            if (plaintextSecrets > 0)
                Console.WriteLine($"Note: {plaintextSecrets} secret setting(s) are stored as PLAINTEXT and were not part of this rotation. " +
                                  "Encrypt them with `asdamir secrets encrypt-plaintext` (under the key that will be live).");
            Console.WriteLine(apply
                ? $"\n✅ Committed. Now deploy the NEW key as Security:EncryptionKey and restart {Reader(vault)}."
                : "\n(DRY-RUN ok — re-run with --apply to commit. Back up the database first.)");
            return 0;
        }
        catch (RotationException ex)
        {
            Console.Error.WriteLine($"\n❌ {ex.Message}");
            Console.Error.WriteLine("No changes were committed (transaction rolled back).");
            return 1;
        }
        catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException)
        {
            Console.Error.WriteLine($"SQL error: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Which database this is: an AsdamirVault (it has <c>Apps</c>) or a free-mode app's own one, which keeps its
    /// users and settings itself and has neither <c>Apps</c> nor <c>FailedSyncOps</c>. Anything else is refused:
    /// answering "0 values" about a database that holds no secrets of ours would read as a finished rotation.
    /// </summary>
    private static async Task<bool> IsVaultAsync(VaultDb db)
    {
        if (await db.HasTableAsync("Apps")) return true;
        if (await db.HasTableAsync("AppConfigurations") && await db.HasTableAsync("Users"))
        {
            Console.WriteLine("This is a free-mode app's own database (it has no registered apps).");
            return false;
        }
        throw new RotationException("This database is neither an AsdamirVault nor a free-mode app's own database (no Apps, and no AppConfigurations with Users). Check --connection.");
    }

    /// <summary>What reads the secrets, and so must be restarted.</summary>
    private static string Reader(bool vault) => vault ? "AppManagement" : "the app's Gateway";

    private readonly record struct TableResult(int Total, int Rotated, int AlreadyNew);

    /// <summary>
    /// Re-encrypts one table's encrypted column. Idempotent: rows already on the new key are skipped. A row
    /// neither key opens is added to <paramref name="unreadable"/>; the caller refuses the rotation if any are.
    /// </summary>
    private static async Task<TableResult> RotateTableAsync(
        VaultDb db, SecretCrypto oldSvc, SecretCrypto newSvc,
        bool apply, List<string> unreadable, string table, string keyCol, string valueCol, string? filter, bool plaintextIsAnError = false, string? nameCol = null)
    {
        // What the operator is told a row is: the table as this product names it, the column, the row's key.
        var label = db.Label(table, valueCol);
        // Read the (key, cipher) pairs first, then update — so the read cursor isn't open during writes.
        var rows = new List<(object Key, string Cipher, string Name)>();
        var where = filter is null ? "" : $" WHERE {filter}";
        await using (var read = db.Command($"SELECT {keyCol}, {db.C(valueCol)}{(nameCol is null ? "" : ", " + db.C(nameCol))} FROM {db.T(table)}{where};"))
        {
            await using var r = await read.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var v = VaultDb.Text(r, 1);
                if (string.IsNullOrEmpty(v)) continue;
                // A row is named by what a person recognizes — the setting's key, the user — beside its id.
                var name = nameCol is null || r.IsDBNull(2) ? "" : $" ({nameCol} {Convert.ToString(r.GetValue(2), System.Globalization.CultureInfo.InvariantCulture)})";
                rows.Add((r.GetValue(0), v, name));
            }
        }

        int rotated = 0, alreadyNew = 0, notSecret = 0;
        foreach (var (key, cipher, name) in rows)
        {
            // The console's own registration (_002/_033) holds this marker, not a secret: every vault has it,
            // and treating it as ciphertext made every rotation of a real vault fail.
            if (cipher == SelfManagedMarker) { notSecret++; continue; }

            // A settings row can be flagged encrypted while holding plaintext (flagged by hand, or seeded
            // "encrypted, empty until configured" and then filled in directly). It is not ciphertext under
            // either key, so say what it is instead of blaming the old key. A legacy v1 value IS ciphertext.
            if (plaintextIsAnError && !cipher.StartsWith(CipherPrefix, StringComparison.Ordinal)
                && !oldSvc.TryDecryptLegacy(cipher, out _))
                throw new RotationException(
                    $"{label} for {keyCol}={VaultDb.KeyText(key)}{name} is flagged as encrypted but holds a PLAINTEXT value, so there is nothing to re-encrypt. " +
                    "Encrypt it under the OLD key first: `asdamir secrets encrypt-plaintext --key <old key> --apply`, then run rotate-key again.");

            string plain;
            try
            {
                plain = oldSvc.Decrypt(cipher);
            }
            catch
            {
                // Couldn't decrypt with the OLD key. If the NEW key decrypts it, the row was already
                // rotated (e.g. an earlier interrupted run) → skip, keeping the pass idempotent.
                try { newSvc.Decrypt(cipher); alreadyNew++; continue; }
                catch
                {
                    // Collected, not thrown: an operator who must fix such rows needs all of them, not the first.
                    unreadable.Add($"{label} for {keyCol}={VaultDb.KeyText(key)}{name}");
                    continue;
                }
            }

            var reEncrypted = newSvc.Encrypt(plain);
            // Verify the round-trip under the new key BEFORE writing.
            if (newSvc.Decrypt(reEncrypted) != plain)
                throw new RotationException($"{label} for {keyCol}={VaultDb.KeyText(key)}{name}: re-encrypted value failed verification under the new key.");

            if (apply)
            {
                await using var upd = db.Command($"UPDATE {db.T(table)} SET {db.C(valueCol)} = {db.P("v")} WHERE {keyCol} = {db.P("k")};", ("v", reEncrypted), ("k", key));
                await upd.ExecuteNonQueryAsync();
            }
            rotated++;
        }
        return new TableResult(rows.Count - notSecret, rotated, alreadyNew);
    }

    private const string CipherPrefix = "v2:";

    /// <summary>The value AsdamirVault_002/_033 store as the console's own client secret: a marker, not a secret.</summary>
    private const string SelfManagedMarker = "(self-managed)";

    /// <summary>Secret settings (not flagged encrypted) whose value is not ciphertext.</summary>
    private static async Task<int> CountPlaintextSecretsAsync(VaultDb db)
    {
        // The prefix is compared exactly on both products. On Oracle the value is a large text (an empty one
        // has length 0) and the comparison is a WHERE condition, where the binary sort keys are exact.
        await using var cmd = db.Command(db.IsOracle
            ? "SELECT COUNT(*) FROM AppConfigurations WHERE IsSecret = 1 AND NVL(IsEncrypted, 0) = 0 " +
              "AND DBMS_LOB.GETLENGTH(Value) > 0 " +
              "AND NLSSORT(DBMS_LOB.SUBSTR(Value, 3, 1), 'NLS_SORT=BINARY') <> NLSSORT(N'v2:', 'NLS_SORT=BINARY')"
            : "SELECT COUNT(*) FROM dbo.AppConfigurations WHERE IsSecret = 1 AND ISNULL(IsEncrypted, 0) = 0 " +
              "AND [Value] IS NOT NULL AND [Value] <> N'' AND LEFT([Value], 3) COLLATE Latin1_General_BIN2 <> N'v2:';");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    // ───────────────────────────── encrypt-plaintext ─────────────────────────────

    private static Command BuildEncryptPlaintext()
    {
        var connOpt = new Option<string>(new[] { "--connection", "-c" },
            () => "", "Full ADO.NET connection string to AsdamirVault, or to a free-mode app's own database. Wins over --server/--database/--user/--password. " + VaultConnection.OptionHint);
        var serverOpt = new Option<string>(new[] { "--server", "-S" }, () => "localhost", "SQL Server instance (when --connection is omitted).");
        var databaseOpt = new Option<string>(new[] { "--database", "-d" }, () => "", "Database name. Default: the one named in --connection, or AsdamirVault with --server.");
        var userOpt = new Option<string>(new[] { "--user", "-U" }, () => "", "SQL login (SQL auth). Omit for Windows integrated auth.");
        var passwordOpt = new Option<string>(new[] { "--password", "-P" }, () => "", "Password for --user.");
        var keyOpt = new Option<string>("--key", () => "", $"The deployment's Security:EncryptionKey (≥32 chars). Default: ${EnvKey}.");
        var saltOpt = new Option<string>("--salt", () => "", $"Encryption salt (if you use Security:EncryptionSalt). Default: ${EnvSalt}.");
        var applyOpt = new Option<bool>("--apply", () => false, "Write the encrypted values. Without it, runs a DRY-RUN that lists what would change.");
        var kdfOpt = KdfOption();
        var providerOpt = ProviderOption();

        var cmd = new Command("encrypt-plaintext",
            "Encrypt every secret setting in AsdamirVault — or in a free-mode app's own database — that is still stored as plaintext (AppConfigurations where IsSecret=1 or IsEncrypted=1 and the value is not ciphertext), and flag it encrypted. Dry-run unless --apply. Values are never printed.")
        {
            connOpt, serverOpt, databaseOpt, userOpt, passwordOpt, keyOpt, saltOpt, applyOpt, kdfOpt, providerOpt,
        };

        cmd.SetHandler(async ctx =>
        {
            var p = ctx.ParseResult;
            ctx.ExitCode = await EncryptPlaintextAsync(
                VaultConnection.Resolve(p.GetValueForOption(connOpt)), p.GetValueForOption(serverOpt) ?? "localhost",
                p.GetValueForOption(databaseOpt) ?? "", p.GetValueForOption(userOpt) ?? "",
                p.GetValueForOption(passwordOpt) ?? "",
                Resolve(p.GetValueForOption(keyOpt), EnvKey), Resolve(p.GetValueForOption(saltOpt), EnvSalt),
                p.GetValueForOption(applyOpt), p.GetValueForOption(kdfOpt), p.GetValueForOption(providerOpt));
        });
        return cmd;
    }

    /// <summary>
    /// Encrypts secret settings stored as plaintext. Exit 0: every secret setting is ciphertext readable
    /// with the given key (after this run, or already). Exit 1: at least one row is ciphertext this key
    /// cannot read — the key is wrong for that row, and nothing about it was changed.
    /// </summary>
    private static async Task<int> EncryptPlaintextAsync(
        string connection, string server, string database, string user, string password,
        string key, string salt, bool apply, string? kdfName = "sha256", string? vaultProvider = "")
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.Error.WriteLine($"The encryption key is required. Set --key or the {EnvKey} env var (the deployment's Security:EncryptionKey).");
            return ExitCodes.Usage;
        }
        if (ParseKdf(kdfName) is not { } kdf) { Console.Error.WriteLine(KdfUsage); return ExitCodes.Usage; }

        SecretCrypto svc;
        try { svc = MakeService(key, salt, kdf); }
        catch (Exception ex) { Console.Error.WriteLine($"Invalid key/salt: {ex.Message}"); return ExitCodes.Usage; }

        if (!TryVaultTarget(vaultProvider, connection, server, database, user, password, out var oracle, out var connStr)) return ExitCodes.Usage;

        Console.WriteLine(apply
            ? "Encrypting plaintext secret settings (APPLY — single transaction)."
            : "Encrypting plaintext secret settings (DRY-RUN — no writes; pass --apply to commit).");

        try
        {
            await using var db = await VaultDb.OpenAsync(oracle, connStr);
            var tx = db.Tx;
            var vault = await IsVaultAsync(db);

            var settings = db.T("AppConfigurations");
            var rows = new List<(int Id, string Name, string Value)>();
            // An empty value is not a secret to encrypt (on Oracle it is an empty large text, read as "").
            await using (var read = db.Command(
                $"SELECT Id, {db.C("Key")}, {db.C("Value")} FROM {settings} " +
                $"WHERE (IsSecret = 1 OR IsEncrypted = 1) AND {db.C("Value")} IS NOT NULL ORDER BY {db.C("Key")};"))
            {
                await using var r = await read.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var value = VaultDb.Text(r, 2);
                    if (!string.IsNullOrEmpty(value))
                        rows.Add((Convert.ToInt32(r.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), r.GetString(1), value));
                }
            }

            int encrypted = 0, already = 0;
            var foreign = new List<string>();
            var legacy = new List<string>();
            foreach (var (id, name, value) in rows)
            {
                if (value.StartsWith(CipherPrefix, StringComparison.Ordinal))
                {
                    try { svc.Decrypt(value); already++; }
                    catch (InvalidOperationException) { foreign.Add(name); }
                    continue;
                }

                // A legacy v1 (AES-CBC) value is ciphertext too. Encrypting it as if it were the secret would
                // leave the reader with the old ciphertext as its "secret" — silently.
                if (svc.TryDecryptLegacy(value, out _)) { legacy.Add(name); continue; }

                var cipher = svc.Encrypt(value);
                if (svc.Decrypt(cipher) != value)
                    throw new RotationException($"{settings} '{name}': the encrypted value failed verification.");

                Console.WriteLine($"  {(apply ? "encrypted" : "would encrypt")}: {name}");
                if (apply)
                {
                    await using var upd = db.Command(
                        $"UPDATE {settings} SET {db.C("Value")} = {db.P("v")}, IsEncrypted = 1 WHERE Id = {db.P("k")};", ("v", cipher), ("k", id));
                    await upd.ExecuteNonQueryAsync();
                }
                encrypted++;
            }

            if (apply) await tx.CommitAsync(); else await tx.RollbackAsync();

            Console.WriteLine();
            Console.WriteLine($"Secret settings: {(apply ? "encrypted" : "to encrypt")} {encrypted}, already encrypted {already}, total {rows.Count}.");
            if (legacy.Count > 0)
            {
                Console.Error.WriteLine($"\n❌ {legacy.Count} setting(s) are in the legacy v1 (AES-CBC) form — encrypted, not plaintext; they were not changed:");
                foreach (var name in legacy) Console.Error.WriteLine($"  {name}");
                Console.Error.WriteLine("Rewrite them in the current form with `asdamir secrets upgrade-legacy --apply`.");
            }
            if (foreign.Count > 0)
            {
                Console.Error.WriteLine($"\n❌ {foreign.Count} setting(s) are encrypted under a DIFFERENT key and cannot be read with this one — they were not changed:");
                foreach (var name in foreign) Console.Error.WriteLine($"  {name}");
                Console.Error.WriteLine($"Check --key/--salt against the deployment's Security:EncryptionKey, or re-enter those settings {(vault ? "in the console" : "by writing their rows again, encrypted with `asdamir secrets encrypt`")}.");
            }
            if (legacy.Count > 0 || foreign.Count > 0) return 1;
            Console.WriteLine(apply
                ? $"\n✅ Committed. Restart {Reader(vault)} so it reloads its settings."
                : "\n(DRY-RUN ok — re-run with --apply to commit. Back up the database first.)");
            return 0;
        }
        catch (RotationException ex)
        {
            Console.Error.WriteLine($"\n❌ {ex.Message}");
            Console.Error.WriteLine("No changes were committed (transaction rolled back).");
            return 1;
        }
        catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException)
        {
            Console.Error.WriteLine($"SQL error: {ex.Message}");
            return 1;
        }
    }

    // ───────────────────────────── upgrade-legacy ─────────────────────────────

    private static Command BuildUpgradeLegacy()
    {
        var connOpt = new Option<string>(new[] { "--connection", "-c" },
            () => "", "Full ADO.NET connection string to AsdamirVault, or to a free-mode app's own database. Wins over --server/--database/--user/--password. " + VaultConnection.OptionHint);
        var serverOpt = new Option<string>(new[] { "--server", "-S" }, () => "localhost", "SQL Server instance (when --connection is omitted).");
        var databaseOpt = new Option<string>(new[] { "--database", "-d" }, () => "", "Database name. Default: the one named in --connection, or AsdamirVault with --server.");
        var userOpt = new Option<string>(new[] { "--user", "-U" }, () => "", "SQL login (SQL auth). Omit for Windows integrated auth.");
        var passwordOpt = new Option<string>(new[] { "--password", "-P" }, () => "", "Password for --user.");
        var keyOpt = new Option<string>("--key", () => "", $"The deployment's Security:EncryptionKey (≥32 chars). Default: ${EnvKey}.");
        var saltOpt = new Option<string>("--salt", () => "", $"Encryption salt (if you use Security:EncryptionSalt). Default: ${EnvSalt}.");
        var applyOpt = new Option<bool>("--apply", () => false, "Rewrite the legacy values. Without it, lists them and exits 1 if any remain.");
        var kdfOpt = new Option<string>("--kdf", () => "sha256",
            "sha256: legacy = the v1 (AES-CBC) form. sha512: ALSO the v2 values still under the PBKDF2-SHA256 key — rewritten under the SHA-512 one (every reader must run Core 2.10.0+).");
        var providerOpt = ProviderOption();

        var cmd = new Command("upgrade-legacy",
            "List the at-rest secrets in AsdamirVault — or in a free-mode app's own database — still in the legacy v1 form (AES-CBC, no integrity check) — Apps.EncryptedClientSecret and AppConfigurations secrets — and, with --apply, rewrite them in the current v2 form (AES-256-GCM). Exit 0 = none remain. Values are never printed.")
        {
            connOpt, serverOpt, databaseOpt, userOpt, passwordOpt, keyOpt, saltOpt, applyOpt, kdfOpt, providerOpt,
        };

        cmd.SetHandler(async ctx =>
        {
            var p = ctx.ParseResult;
            ctx.ExitCode = await UpgradeLegacyAsync(
                VaultConnection.Resolve(p.GetValueForOption(connOpt)), p.GetValueForOption(serverOpt) ?? "localhost",
                p.GetValueForOption(databaseOpt) ?? "", p.GetValueForOption(userOpt) ?? "",
                p.GetValueForOption(passwordOpt) ?? "",
                Resolve(p.GetValueForOption(keyOpt), EnvKey), Resolve(p.GetValueForOption(saltOpt), EnvSalt),
                p.GetValueForOption(applyOpt), p.GetValueForOption(kdfOpt), p.GetValueForOption(providerOpt));
        });
        return cmd;
    }

    /// <summary>
    /// Finds values still in the legacy v1 form and, with <paramref name="apply"/>, rewrites them as v2 in one
    /// transaction. Exit 0: none remain (none found, or all rewritten). Exit 1: a dry-run found some — the
    /// answer to "may the legacy read path be removed from this installation?" is no.
    /// </summary>
    /// <remarks>
    /// The legacy read path in Core and in this tool accepts ciphertext with no integrity check. It can be
    /// removed only once no installation holds such a value; this command is how an installation finds out.
    /// A value that is neither v2 nor legacy under this key (plaintext, the console's own marker, ciphertext
    /// under another key) is not touched here — <c>encrypt-plaintext</c> and <c>rotate-key</c> own those.
    /// </remarks>
    private static async Task<int> UpgradeLegacyAsync(
        string connection, string server, string database, string user, string password,
        string key, string salt, bool apply, string? kdfName = "sha256", string? vaultProvider = "")
    {
        if (ParseKdf(kdfName) is not { } kdf) { Console.Error.WriteLine(KdfUsage); return ExitCodes.Usage; }
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.Error.WriteLine($"The encryption key is required. Set --key or the {EnvKey} env var (the deployment's Security:EncryptionKey).");
            return ExitCodes.Usage;
        }

        SecretCrypto svc;
        try { svc = MakeService(key, salt, kdf); }
        catch (Exception ex) { Console.Error.WriteLine($"Invalid key/salt: {ex.Message}"); return ExitCodes.Usage; }

        if (!TryVaultTarget(vaultProvider, connection, server, database, user, password, out var oracle, out var connStr)) return ExitCodes.Usage;

        Console.WriteLine(apply
            ? "Rewriting legacy v1 secrets as v2 (APPLY — single transaction)."
            : "Listing legacy v1 secrets (DRY-RUN — no writes; pass --apply to rewrite them).");

        try
        {
            await using var db = await VaultDb.OpenAsync(oracle, connStr);
            var tx = db.Tx;
            var vault = await IsVaultAsync(db);

            var found = new List<(string Table, string Column, string KeyColumn, object Key, string Name, string Plain)>();
            var sha512 = kdf == SecretCrypto.KeyDerivation.Sha512;
            if (vault) await CollectLegacyAsync(db, svc, found, "Apps", "EncryptedClientSecret", "AppId", "Code", null, sha512);
            await CollectLegacyAsync(db, svc, found, "AppConfigurations", "Value", "Id", "Key", "(IsSecret = 1 OR IsEncrypted = 1)", sha512);
            if (await db.HasTableAsync("UserSecondSteps"))
                await CollectLegacyAsync(db, svc, found, "UserSecondSteps", "SecretEnc", "Id", "Method", null, sha512);

            foreach (var row in found)
            {
                Console.WriteLine($"  {(apply ? "rewritten" : "legacy")}: {db.Label(row.Table, row.Column)} — {row.Name}");
                if (!apply) continue;
                var cipher = svc.Encrypt(row.Plain);
                if (svc.Decrypt(cipher) != row.Plain)
                    throw new RotationException($"{db.T(row.Table)} '{row.Name}': the rewritten value failed verification.");
                await using var upd = db.Command(
                    $"UPDATE {db.T(row.Table)} SET {db.C(row.Column)} = {db.P("v")} WHERE {row.KeyColumn} = {db.P("k")};", ("v", cipher), ("k", row.Key));
                await upd.ExecuteNonQueryAsync();
            }

            if (apply) await tx.CommitAsync(); else await tx.RollbackAsync();

            Console.WriteLine();
            if (found.Count == 0)
            {
                Console.WriteLine("No legacy v1 values — nothing on this installation needs the legacy read path.");
                return 0;
            }
            if (apply)
            {
                Console.WriteLine($"✅ {found.Count} value(s) rewritten as v2. Restart {Reader(vault)} so it reloads its settings.");
                return 0;
            }
            Console.WriteLine($"{found.Count} legacy v1 value(s) remain. Re-run with --apply to rewrite them (back up the database first).");
            return 1;
        }
        catch (RotationException ex)
        {
            Console.Error.WriteLine($"\n❌ {ex.Message}");
            Console.Error.WriteLine("No changes were committed (transaction rolled back).");
            return 1;
        }
        catch (Exception ex) when (ex is SqlException or Oracle.ManagedDataAccess.Client.OracleException)
        {
            Console.Error.WriteLine($"SQL error: {ex.Message}");
            return 1;
        }
    }

    private static async Task CollectLegacyAsync(
        VaultDb db, SecretCrypto svc,
        List<(string Table, string Column, string KeyColumn, object Key, string Name, string Plain)> found,
        string table, string column, string keyColumn, string nameColumn, string? filter, bool includeSha256Key)
    {
        await using var read = db.Command(
            $"SELECT {keyColumn}, {db.C(nameColumn)}, {db.C(column)} FROM {db.T(table)} WHERE {db.C(column)} IS NOT NULL" +
            (filter is null ? "" : $" AND {filter}") + $" ORDER BY {db.C(nameColumn)};");
        await using var r = await read.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var value = VaultDb.Text(r, 2);
            if (string.IsNullOrEmpty(value)) continue;   // an empty large text on Oracle: nothing stored
            if (svc.TryDecryptLegacy(value, out var plain))
                found.Add((table, column, keyColumn, r.GetValue(0), r.GetString(1), plain));
            else if (includeSha256Key && svc.IsOnSha256Key(value))
                found.Add((table, column, keyColumn, r.GetValue(0), r.GetString(1), svc.Decrypt(value)));
        }
    }

    // ───────────────────────────── encrypt ─────────────────────────────

    private static Command BuildEncrypt()
    {
        var valueOpt = new Option<string>(new[] { "--value", "-v" }, () => "", "Plaintext to encrypt. If omitted, read a single line from stdin.");
        var keyOpt = new Option<string>("--key", () => "", $"Encryption key (≥32 chars). Default: ${EnvKey}.");
        var saltOpt = new Option<string>("--salt", () => "", $"Encryption salt (if you use Security:EncryptionSalt). Default: ${EnvSalt}.");
        var kdfOpt = KdfOption();

        var cmd = new Command("encrypt",
            "Encrypt a value with Security:EncryptionKey and print the v2 ciphertext — e.g. to seed an encrypted AppConfigurations value or a Companies connection string.")
        {
            valueOpt, keyOpt, saltOpt, kdfOpt,
        };

        cmd.SetHandler(ctx =>
        {
            var p = ctx.ParseResult;
            var value = p.GetValueForOption(valueOpt) ?? "";
            if (string.IsNullOrEmpty(value)) value = Console.In.ReadLine() ?? "";
            var key = Resolve(p.GetValueForOption(keyOpt), EnvKey);
            var salt = Resolve(p.GetValueForOption(saltOpt), EnvSalt);

            if (string.IsNullOrEmpty(value)) { Console.Error.WriteLine("Nothing to encrypt (pass --value or pipe a line on stdin)."); ctx.ExitCode = ExitCodes.Usage; return; }
            if (string.IsNullOrWhiteSpace(key)) { Console.Error.WriteLine($"No key. Set --key or the {EnvKey} env var."); ctx.ExitCode = ExitCodes.Usage; return; }
            if (ParseKdf(p.GetValueForOption(kdfOpt)) is not { } kdf) { Console.Error.WriteLine(KdfUsage); ctx.ExitCode = ExitCodes.Usage; return; }

            try
            {
                Console.WriteLine(MakeService(key, salt, kdf).Encrypt(value));
                ctx.ExitCode = 0;
            }
            catch (ArgumentException ex) { Console.Error.WriteLine($"Invalid key/salt: {ex.Message}"); ctx.ExitCode = ExitCodes.Usage; }
            catch (Exception ex) { Console.Error.WriteLine($"Encrypt failed: {ex.Message}"); ctx.ExitCode = 1; }
        });
        return cmd;
    }

    // ───────────────────────────── new-signing-key ─────────────────────────────

    /// <summary>File name the private key is written to under <c>--out</c>.</summary>
    internal const string SigningKeyFileName = "jwt-signing-key.pem";

    /// <summary>File name the public key is written to under <c>--out</c>.</summary>
    internal const string PublicKeyFileName = "jwt-public-key.pem";

    /// <summary>
    /// Generates an EC P-256 key pair for ES256 token signing: the private key (PKCS#8 PEM) for the issuer's
    /// <c>Jwt:SigningKeyPem</c> and the public key (SubjectPublicKeyInfo PEM) for every validator's
    /// <c>Jwt:PublicKeyPem</c>.
    /// </summary>
    internal static (string PrivatePem, string PublicPem) GenerateSigningKeyPair()
    {
        using var ecdsa = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return (ecdsa.ExportPkcs8PrivateKeyPem(), ecdsa.ExportSubjectPublicKeyInfoPem());
    }

    private static Command BuildNewSigningKey()
    {
        var outOpt = new Option<string>(new[] { "--out", "-o" }, () => "",
            $"Directory to write {SigningKeyFileName} (owner-only) and {PublicKeyFileName} into. Without it, both PEMs are printed.");
        var forceOpt = new Option<bool>("--force", () => false, "Overwrite existing key files in --out.");

        var cmd = new Command("new-signing-key",
            "Generate an EC P-256 key pair for ES256 JWT signing: the private key goes to the token issuer only (Jwt:SigningKeyPem), the public key to every host that validates tokens (Jwt:PublicKeyPem).")
        {
            outOpt, forceOpt,
        };

        cmd.SetHandler(ctx =>
        {
            var outDir = ctx.ParseResult.GetValueForOption(outOpt) ?? "";
            var force = ctx.ParseResult.GetValueForOption(forceOpt);
            try
            {
                var (privatePem, publicPem) = GenerateSigningKeyPair();
                if (string.IsNullOrWhiteSpace(outDir))
                {
                    Console.WriteLine("# Jwt:SigningKeyPem — the ISSUER only. Keep it secret; never commit it.");
                    Console.WriteLine(privatePem);
                    Console.WriteLine();
                    Console.WriteLine("# Jwt:PublicKeyPem — every host that validates tokens. Not a secret.");
                    Console.WriteLine(publicPem);
                    ctx.ExitCode = 0;
                    return;
                }

                Directory.CreateDirectory(outDir);
                var privatePath = Path.Combine(outDir, SigningKeyFileName);
                var publicPath = Path.Combine(outDir, PublicKeyFileName);
                if (!force && (File.Exists(privatePath) || File.Exists(publicPath)))
                {
                    // Overwriting a signing key in use invalidates every token it signed.
                    Console.Error.WriteLine($"Key files already exist in {outDir}. Pass --force to overwrite them.");
                    ctx.ExitCode = ExitCodes.Usage;
                    return;
                }

                WriteOwnerOnly(privatePath, privatePem);
                File.WriteAllText(publicPath, publicPem + Environment.NewLine);
                Console.WriteLine($"Private key: {privatePath}   → the issuer's Jwt:SigningKeyPem (keep secret)");
                Console.WriteLine($"Public key:  {publicPath}   → each validator's Jwt:PublicKeyPem");
                ctx.ExitCode = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine($"Key generation failed: {ex.Message}"); ctx.ExitCode = 1; }
        });
        return cmd;
    }

    private static void WriteOwnerOnly(string path, string content)
    {
        if (File.Exists(path)) File.Delete(path);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        // Created 0600 from the start on Unix — never world-readable, not even briefly.
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var stream = new FileStream(path, options);
        using var writer = new StreamWriter(stream);
        writer.WriteLine(content);
    }

    // ───────────────────────────── helpers ─────────────────────────────

    private static string Resolve(string? flag, string envVar)
        => !string.IsNullOrWhiteSpace(flag) ? flag : Environment.GetEnvironmentVariable(envVar) ?? "";

    private static SecretCrypto MakeService(string key, string salt, SecretCrypto.KeyDerivation write = SecretCrypto.KeyDerivation.Sha256)
        => new(key, string.IsNullOrWhiteSpace(salt) ? null : salt, write);

    /// <summary>
    /// <c>--kdf</c>: which PBKDF2 key a value this command WRITES is encrypted under. Reading accepts both.
    /// Default <c>sha256</c> because the reader is a control plane that may run a Core older than 2.10.0, which
    /// cannot open a SHA-512 value; pass <c>sha512</c> once every reader runs Core 2.10.0 or later.
    /// </summary>
    private static Option<string> KdfOption() => new("--kdf", () => "sha256",
        "Key derivation for the values this writes: sha256 (any Core can read it) or sha512 (Core 2.10.0+). Reading accepts both.");

    private static SecretCrypto.KeyDerivation? ParseKdf(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "sha256" => SecretCrypto.KeyDerivation.Sha256,
        "sha512" => SecretCrypto.KeyDerivation.Sha512,
        _ => null,
    };

    private const string KdfUsage = "--kdf must be sha256 or sha512.";

    /// <summary>The option that says which product the vault runs on (these commands have no app to read it from).</summary>
    private static Option<string> ProviderOption() => new(OracleVault.OptionName, () => "",
        "The database product it runs on: 'sqlserver' (default) or 'oracle'. With oracle, --connection (or the environment variable) is the whole target.");

    /// <summary>
    /// Decides which vault a command opens: its product and its connection string. On Oracle the connection
    /// string is the whole target — <c>--server</c>, <c>--database</c>, <c>--user</c> and <c>--password</c>
    /// name things Oracle does not have and are refused rather than ignored.
    /// </summary>
    private static bool TryVaultTarget(string? vaultProvider, string connection, string server, string database, string user, string password,
        out bool oracle, out string connStr)
    {
        connStr = "";
        if (!OracleVault.TryResolve(vaultProvider, null, out oracle)) return false;
        if (oracle)
        {
            if (!string.IsNullOrWhiteSpace(database) || !string.IsNullOrWhiteSpace(user) || !string.IsNullOrWhiteSpace(password))
            {
                Console.Error.WriteLine($"{OracleVault.OptionName} oracle takes a full --connection (User Id=…;Password=…;Data Source=//host:1521/service). --database, --user and --password are for SQL Server.");
                return false;
            }
            if (string.IsNullOrWhiteSpace(connection))
            {
                Console.Error.WriteLine($"No connection. Pass --connection or set the {VaultConnection.EnvironmentVariable} environment variable (it keeps the password off the command line).");
                return false;
            }
            try { _ = new Oracle.ManagedDataAccess.Client.OracleConnectionStringBuilder(connection); }
            catch (ArgumentException ex) { Console.Error.WriteLine($"Invalid connection settings: {ex.Message}"); return false; }
            connStr = connection;
            return true;
        }
        try { connStr = BuildConnString(connection, server, database, user, password); return true; }
        catch (Exception ex) { Console.Error.WriteLine($"Invalid connection settings: {ex.Message}"); return false; }
    }

    private static string BuildConnString(string connection, string server, string database, string user, string password)
    {
        if (!string.IsNullOrWhiteSpace(connection))
        {
            var b = new SqlConnectionStringBuilder(connection);
            if (!string.IsNullOrWhiteSpace(database)) b.InitialCatalog = database;
            return b.ConnectionString;
        }
        // --database is empty unless the operator gave it. It used to default to "AsdamirVault", and since a
        // non-empty value overrides the catalog above, the database named in a full connection string was
        // ALWAYS replaced — the command ran against a database called AsdamirVault on that server, whatever
        // the connection string said.
        if (string.IsNullOrWhiteSpace(database)) database = "AsdamirVault";
        var sb = new SqlConnectionStringBuilder { DataSource = server, InitialCatalog = database, TrustServerCertificate = true };
        if (!string.IsNullOrWhiteSpace(user)) { sb.UserID = user; sb.Password = password; }
        else sb.IntegratedSecurity = true;
        return sb.ConnectionString;
    }

    private sealed class RotationException(string message) : Exception(message);
}
