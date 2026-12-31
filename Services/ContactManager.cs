/*
    Contacts storage (contacts.p2e): load/save encrypted contact list after unlock.
    - Supports add/remove/update contact entries; used by MainWindow and Network peers.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Zer0Talk.Containers;
using System.Diagnostics;
using Zer0Talk.Models;
using Zer0Talk.Utilities;

namespace Zer0Talk.Services
{
    public enum AddContactOutcome
    {
        Invalid = 0,
        Added = 1,
        MergedExisting = 2,
    }

    public sealed record ContactBackupCreateResult(bool Succeeded, string? BackupPath, int ContactCount, string? Error);
    public sealed record ContactBackupVerificationResult(int TotalFiles, int VerifiedFiles, int UnreadableFiles, string? NewestVerifiedBackupPath, int NewestVerifiedContactCount, string? Error);
    public sealed record ContactBackupRestoreResult(bool Succeeded, string? RestoredBackupPath, string? SafetyBackupPath, int ContactCount, string? Error);

    public partial class ContactManager
    {
        private const string FileName = "contacts.p2e";
        private readonly P2EContainer _container = new();
        private readonly List<Contact> _contacts = new();
        // Protect concurrent save/read of the contacts list when persisting asynchronously
        private readonly object _saveLock = new();
        private readonly object _pendingSaveLock = new();
        private readonly HashSet<Task<bool>> _pendingSaves = new();
        private bool _loaded;
        private bool _loadFailed;
        public IReadOnlyList<Contact> Contacts => _contacts;
        public event Action? Changed;

        private string GetPath()
        {
            return Zer0Talk.Utilities.AppDataPaths.Combine(FileName);
        }

        private static string GetDefaultRoamingPath()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, Zer0Talk.Utilities.AppDataPaths.NewRootName, FileName);
        }

        private static string GetLegacyPath()
        {
            return Path.Combine(Zer0Talk.Utilities.AppDataPaths.OldRoot, FileName);
        }

        private static string GetBackupDirectory()
        {
            return Zer0Talk.Utilities.AppDataPaths.Combine("backups", "contacts");
        }

        private static string BuildBackupPath(DateTime utc)
        {
            return Path.Combine(GetBackupDirectory(), $"contacts-{utc:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.p2e");
        }

        public ContactBackupCreateResult CreateBackup(string passphrase)
        {
            lock (_saveLock)
            {
                if (_loadFailed) return new(false, null, 0, "Contacts could not be loaded. Recover them before creating a backup.");
                if (!_loaded) return new(false, null, 0, "Contacts are not loaded yet.");
                return CreateBackupSnapshotUnsafe(passphrase);
            }
        }

        public ContactBackupVerificationResult VerifyBackups(string passphrase)
        {
            lock (_saveLock)
            {
                var directory = GetBackupDirectory();
                if (!Directory.Exists(directory)) return new(0, 0, 0, null, 0, null);

                string[] backupPaths;
                try
                {
                    backupPaths = Directory.GetFiles(directory, "contacts-*.p2e")
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .ToArray();
                }
                catch (Exception ex)
                {
                    return new(0, 0, 0, null, 0, ex.Message);
                }

                var verified = 0;
                var unreadable = 0;
                string? newestVerifiedPath = null;
                var newestVerifiedCount = 0;
                foreach (var backupPath in backupPaths)
                {
                    if (!TryLoadContactsFromFile(backupPath, passphrase, out var contacts))
                    {
                        unreadable++;
                        continue;
                    }

                    verified++;
                    if (newestVerifiedPath is null)
                    {
                        newestVerifiedPath = backupPath;
                        newestVerifiedCount = contacts.Count;
                    }
                }

                Logger.Log($"Contacts backup verification completed: verified={verified}, unreadable={unreadable}, total={backupPaths.Length}");
                return new(backupPaths.Length, verified, unreadable, newestVerifiedPath, newestVerifiedCount, null);
            }
        }

        public ContactBackupRestoreResult RestoreLatestVerifiedBackup(string passphrase)
        {
            ContactBackupRestoreResult result;
            lock (_saveLock)
            {
                result = RestoreLatestVerifiedBackupUnsafe(passphrase, GetPath());
            }

            if (result.Succeeded) Changed?.Invoke();
            return result;
        }

        private ContactBackupCreateResult CreateBackupSnapshotUnsafe(string passphrase, bool pruneBackups = true)
        {
            var backupPath = BuildBackupPath(DateTime.UtcNow);
            var json = JsonSerializer.Serialize(_contacts, SerializationDefaults.Indented);
            var bytes = Encoding.UTF8.GetBytes(json);

            try
            {
                Directory.CreateDirectory(GetBackupDirectory());
                _container.SaveFile(backupPath, bytes, passphrase);
                if (!TryLoadContactsFromFile(backupPath, passphrase, out var verifiedContacts)
                    || !HaveSameContactUids(_contacts, verifiedContacts))
                {
                    return new(false, backupPath, _contacts.Count, "The saved backup could not be verified against the current contact list.");
                }

                if (pruneBackups)
                {
                    var keep = 5;
                    var maxAgeDays = 30;
                    try
                    {
                        keep = Math.Max(1, AppServices.Settings.Settings.ContactBackupMaxFiles);
                        maxAgeDays = Math.Max(0, AppServices.Settings.Settings.ContactBackupMaxAgeDays);
                    }
                    catch { }
                    PruneBackups(keep, maxAgeDays);
                }

                Logger.Log($"Contacts backup created and verified: {backupPath} (contacts={verifiedContacts.Count})");
                return new(true, backupPath, verifiedContacts.Count, null);
            }
            catch (Exception ex)
            {
                Logger.Log($"Contacts backup creation failed: {ex.Message}");
                return new(false, backupPath, _contacts.Count, ex.Message);
            }
        }

        private ContactBackupRestoreResult RestoreLatestVerifiedBackupUnsafe(string passphrase, string targetPath)
        {
            var backupDirectory = GetBackupDirectory();
            if (!Directory.Exists(backupDirectory))
            {
                return new(false, null, null, 0, "No contacts backup folder exists for this profile.");
            }

            string[] backupPaths;
            try
            {
                backupPaths = Directory.GetFiles(backupDirectory, "contacts-*.p2e")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .ToArray();
            }
            catch (Exception ex)
            {
                return new(false, null, null, 0, $"Could not scan contacts backups: {ex.Message}");
            }

            string? selectedBackup = null;
            List<Contact>? recoveredContacts = null;
            foreach (var backupPath in backupPaths)
            {
                if (!TryLoadContactsFromFile(backupPath, passphrase, out var candidateContacts)) continue;
                selectedBackup = backupPath;
                recoveredContacts = candidateContacts;
                break;
            }

            if (selectedBackup is null || recoveredContacts is null)
            {
                return new(false, null, null, 0, "No readable contacts backup was found for this profile and passphrase.");
            }

            string? safetyBackupPath = null;
            if (_loaded && !_loadFailed)
            {
                var safetyBackup = CreateBackupSnapshotUnsafe(passphrase, pruneBackups: false);
                if (!safetyBackup.Succeeded)
                {
                    return new(false, selectedBackup, null, 0, $"Could not create a safety backup before restore: {safetyBackup.Error}");
                }
                safetyBackupPath = safetyBackup.BackupPath;
            }

            try
            {
                var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(recoveredContacts, SerializationDefaults.Indented));
                _container.SaveFile(targetPath, payload, passphrase);
                _contacts.Clear();
                _contacts.AddRange(recoveredContacts);
                _loadFailed = false;
                _loaded = true;
                var keep = 5;
                var maxAgeDays = 30;
                try
                {
                    keep = Math.Max(1, AppServices.Settings.Settings.ContactBackupMaxFiles);
                    maxAgeDays = Math.Max(0, AppServices.Settings.Settings.ContactBackupMaxAgeDays);
                }
                catch { }
                PruneBackups(keep, maxAgeDays);
                Logger.Log($"Contacts restored from verified backup: {selectedBackup} (contacts={recoveredContacts.Count})");
                return new(true, selectedBackup, safetyBackupPath, recoveredContacts.Count, null);
            }
            catch (Exception ex)
            {
                Logger.Log($"Contacts backup restore failed: {ex.Message}");
                return new(false, selectedBackup, safetyBackupPath, 0, ex.Message);
            }
        }

        private static bool HaveSameContactUids(IReadOnlyList<Contact> left, IReadOnlyList<Contact> right)
        {
            if (left.Count != right.Count) return false;
            var leftUids = left.Select(contact => NormalizeUid(contact.UID)).OrderBy(uid => uid, StringComparer.OrdinalIgnoreCase);
            var rightUids = right.Select(contact => NormalizeUid(contact.UID)).OrderBy(uid => uid, StringComparer.OrdinalIgnoreCase);
            return leftUids.SequenceEqual(rightUids, StringComparer.OrdinalIgnoreCase);
        }

        private static void PruneBackups(int keep, int maxAgeDays)
        {
            try
            {
                var dir = GetBackupDirectory();
                if (!Directory.Exists(dir)) return;

                keep = Math.Max(1, keep);
                maxAgeDays = Math.Max(0, maxAgeDays);

                var files = Directory.GetFiles(dir, "contacts-*.p2e")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .ToList();

                var nowUtc = DateTime.UtcNow;
                var cutoffUtc = maxAgeDays > 0 ? nowUtc.AddDays(-maxAgeDays) : DateTime.MinValue;

                for (var i = keep; i < files.Count; i++)
                {
                    try { Utilities.SecureFileWiper.SecureWipeFile(files[i]); } catch { }
                }

                if (maxAgeDays > 0)
                {
                    for (var i = 0; i < Math.Min(keep, files.Count); i++)
                    {
                        try
                        {
                            var path = files[i];
                            var lastWriteUtc = File.GetLastWriteTimeUtc(path);
                            if (lastWriteUtc <= cutoffUtc)
                            {
                                Utilities.SecureFileWiper.SecureWipeFile(path);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void TryBackupExistingContacts(string path)
        {
            try
            {
                try
                {
                    if (!AppServices.Settings.Settings.AutoContactBackupsEnabled) return;
                }
                catch { }

                if (!File.Exists(path) || new FileInfo(path).Length == 0) return;
                var dir = GetBackupDirectory();
                Directory.CreateDirectory(dir);
                var backupPath = BuildBackupPath(DateTime.UtcNow);
                File.Copy(path, backupPath, overwrite: false);

                var keep = 5;
                var maxAgeDays = 30;
                try
                {
                    var settings = AppServices.Settings.Settings;
                    keep = Math.Max(1, settings.ContactBackupMaxFiles);
                    maxAgeDays = Math.Max(0, settings.ContactBackupMaxAgeDays);
                }
                catch { }

                PruneBackups(keep, maxAgeDays);
            }
            catch { }
        }

        private static bool TryRecoverMissingContacts(string targetPath)
        {
            try
            {
                var targetDir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrWhiteSpace(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                var defaultRoamingPath = GetDefaultRoamingPath();
                if (File.Exists(defaultRoamingPath)
                    && !string.Equals(defaultRoamingPath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(defaultRoamingPath, targetPath, overwrite: false);
                    Logger.Log($"Contacts recovery: restored missing contacts from default roaming path {defaultRoamingPath}");
                    return true;
                }

                var legacyPath = GetLegacyPath();
                if (File.Exists(legacyPath))
                {
                    File.Copy(legacyPath, targetPath, overwrite: false);
                    Logger.Log($"Contacts recovery: restored missing contacts from legacy path {legacyPath}");
                    return true;
                }

                var backupDir = GetBackupDirectory();
                if (!Directory.Exists(backupDir)) return false;

                var latestBackup = Directory.GetFiles(backupDir, "contacts-*.p2e")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (string.IsNullOrWhiteSpace(latestBackup) || !File.Exists(latestBackup)) return false;

                File.Copy(latestBackup, targetPath, overwrite: false);
                Logger.Log($"Contacts recovery: restored missing contacts from backup {latestBackup}");
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Load(string passphrase)
        {
            var notifyChanged = false;
            lock (_saveLock)
            {
                if (_loaded) return;

                var path = GetPath();
                try
                {
                    if (!File.Exists(path))
                    {
                        TryRecoverMissingContacts(path);
                    }

                    if (!File.Exists(path))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        _loadFailed = false;
                        if (TrySave(passphrase, path)) _loaded = true;
                        else _loadFailed = true;
                        return;
                    }

                    var bytes = _container.LoadFile(path, passphrase);
                    var json = Encoding.UTF8.GetString(bytes);
                    var list = JsonSerializer.Deserialize<List<Contact>>(json) ?? new List<Contact>();
                    var sanitized = SanitizeContacts(list, out var report);
                    _contacts.Clear();
                    _contacts.AddRange(sanitized);
                    _loadFailed = false;
                    _loaded = true;

                    foreach (var c in _contacts)
                    {
                        try { c.PublicKeyVerified = c.IsVerified || c.PublicKeyVerified; } catch { }
                    }

                    if (report.Changed)
                    {
                        TrySave(passphrase, path);
                        Logger.Log($"Contacts sanitized: {report}");
                        Zer0Talk.Utilities.ErrorLogger.LogException(new InvalidOperationException(report.ToString()), source: "Contacts.Sanitize");
                    }

                    notifyChanged = true;
                }
                catch (Exception ex)
                {
                    _loadFailed = true;
                    _loaded = false;
                    Logger.Log($"Contacts load failed: {ex.Message}");
                    notifyChanged = TryRestoreLatestBackup(path, passphrase);
                }
            }

            if (notifyChanged) Changed?.Invoke();
        }

        private bool TryRestoreLatestBackup(string targetPath, string passphrase)
        {
            var result = RestoreLatestVerifiedBackupUnsafe(passphrase, targetPath);
            return result.Succeeded;
        }

        private static string TrimUidPrefix(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return string.Empty;
            return uid.StartsWith("usr-", StringComparison.OrdinalIgnoreCase) && uid.Length > 4 ? uid.Substring(4) : uid;
        }

        private static string NormalizeUid(string? uid)
        {
            return TrimUidPrefix((uid ?? string.Empty).Trim());
        }

        private sealed class SanitizeReport
        {
            public int DroppedNullOrEmpty { get; set; }
            public int DuplicatesMerged { get; set; }
            public int DisplayNamesDefaulted { get; set; }
            public int UidsTrimmed { get; set; }
            public bool Changed => DroppedNullOrEmpty > 0 || DuplicatesMerged > 0 || DisplayNamesDefaulted > 0 || UidsTrimmed > 0;
            public override string ToString() => $"Dropped={DroppedNullOrEmpty}, DuplicatesMerged={DuplicatesMerged}, DefaultedNames={DisplayNamesDefaulted}, UidsTrimmed={UidsTrimmed}";
        }

        private static List<Contact> SanitizeContacts(List<Contact> list, out SanitizeReport report)
        {
            report = new SanitizeReport();
            var merged = new Dictionary<string, Contact>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in list)
            {
                if (c == null) { report.DroppedNullOrEmpty++; continue; }
                var uid = (c.UID ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(uid)) { report.DroppedNullOrEmpty++; continue; }
                var trimmed = TrimUidPrefix(uid);
                if (!string.Equals(uid, trimmed, StringComparison.Ordinal)) report.UidsTrimmed++;
                uid = trimmed;

                if (!merged.TryGetValue(uid, out var existing))
                {
                    c.UID = uid;
                    if (string.IsNullOrWhiteSpace(c.DisplayName))
                    {
                        c.DisplayName = uid;
                        report.DisplayNamesDefaulted++;
                    }
                    merged[uid] = c;
                    continue;
                }

                report.DuplicatesMerged++;
                MergeContact(existing, c, uid, report);
            }

            return merged.Values.ToList();
        }

        private static void MergeContact(Contact target, Contact incoming, string uid, SanitizeReport report)
        {
            // Prefer a non-placeholder display name; keep stable UID identity.
            var targetName = (target.DisplayName ?? string.Empty).Trim();
            var incomingName = (incoming.DisplayName ?? string.Empty).Trim();
            var targetIsPlaceholder = string.IsNullOrWhiteSpace(targetName) || string.Equals(targetName, uid, StringComparison.OrdinalIgnoreCase);
            var incomingIsPlaceholder = string.IsNullOrWhiteSpace(incomingName) || string.Equals(incomingName, uid, StringComparison.OrdinalIgnoreCase);
            if ((targetIsPlaceholder && !incomingIsPlaceholder)
                || (targetIsPlaceholder && incomingIsPlaceholder && incomingName.Length > targetName.Length)
                || (!incomingIsPlaceholder && incomingName.Length > targetName.Length && string.Equals(targetName, uid, StringComparison.OrdinalIgnoreCase)))
            {
                target.DisplayName = incomingName;
            }

            if (string.IsNullOrWhiteSpace(target.DisplayName))
            {
                target.DisplayName = uid;
                report.DisplayNamesDefaulted++;
            }

            if (string.IsNullOrWhiteSpace(target.Bio) && !string.IsNullOrWhiteSpace(incoming.Bio))
            {
                target.Bio = incoming.Bio;
            }
            else if (!string.IsNullOrWhiteSpace(target.Bio) && !string.IsNullOrWhiteSpace(incoming.Bio) && incoming.Bio!.Length > target.Bio!.Length)
            {
                target.Bio = incoming.Bio;
            }

            target.IsTrusted = target.IsTrusted || incoming.IsTrusted;
            target.IsVerified = target.IsVerified || incoming.IsVerified;
            target.IsMutual = target.IsMutual || incoming.IsMutual;
            target.IsSimulated = target.IsSimulated || incoming.IsSimulated;
            target.MuteNotifications = target.MuteNotifications || incoming.MuteNotifications;
            target.PriorityNotifications = target.PriorityNotifications || incoming.PriorityNotifications;
            target.LastKnownEncrypted = target.LastKnownEncrypted || incoming.LastKnownEncrypted;

            if (string.IsNullOrWhiteSpace(target.ExpectedPublicKeyHex) && !string.IsNullOrWhiteSpace(incoming.ExpectedPublicKeyHex))
            {
                target.ExpectedPublicKeyHex = incoming.ExpectedPublicKeyHex;
            }
            if (string.IsNullOrWhiteSpace(target.LastKnownPublicKeyHex) && !string.IsNullOrWhiteSpace(incoming.LastKnownPublicKeyHex))
            {
                target.LastKnownPublicKeyHex = incoming.LastKnownPublicKeyHex;
            }
            if (string.IsNullOrWhiteSpace(target.PreferredRelay) && !string.IsNullOrWhiteSpace(incoming.PreferredRelay))
            {
                target.PreferredRelay = incoming.PreferredRelay;
            }

            target.DisplayNameChangeCount = Math.Max(target.DisplayNameChangeCount, incoming.DisplayNameChangeCount);

            if (!target.LastVerifiedUtc.HasValue || (incoming.LastVerifiedUtc.HasValue && incoming.LastVerifiedUtc.Value > target.LastVerifiedUtc.Value))
            {
                target.LastVerifiedUtc = incoming.LastVerifiedUtc;
            }

            var mergedDisplayHistory = new List<DisplayNameRecord>();
            if (target.DisplayNameHistory != null) mergedDisplayHistory.AddRange(target.DisplayNameHistory);
            if (incoming.DisplayNameHistory != null) mergedDisplayHistory.AddRange(incoming.DisplayNameHistory);
            if (mergedDisplayHistory.Count > 0)
            {
                target.DisplayNameHistory = mergedDisplayHistory
                    .Where(h => h != null && !string.IsNullOrWhiteSpace(h.Name))
                    .GroupBy(h => $"{h.Name}|{h.ChangedAtUtc:o}", StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderByDescending(h => h.ChangedAtUtc)
                    .ToList();
            }

            var mergedVerificationHistory = new List<VerificationHistoryEntry>();
            if (target.VerificationHistory != null) mergedVerificationHistory.AddRange(target.VerificationHistory);
            if (incoming.VerificationHistory != null) mergedVerificationHistory.AddRange(incoming.VerificationHistory);
            if (mergedVerificationHistory.Count > 0)
            {
                target.VerificationHistory = mergedVerificationHistory
                    .Where(v => v != null)
                    .GroupBy(v => $"{v.VerifiedAtUtc:o}|{v.Fingerprint}|{v.Method}", StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .OrderByDescending(v => v.VerifiedAtUtc)
                    .Take(20)
                    .ToList();
            }
        }

        public void Save(string passphrase)
        {
            TrySave(passphrase, GetPath());
        }

        private bool TrySave(string passphrase, string path)
        {
            try
            {
                lock (_saveLock)
                {
                    if (_loadFailed)
                    {
                        Logger.Log("Contacts save skipped because the existing contact file failed to load; recover contacts before saving.");
                        return false;
                    }

                    var json = JsonSerializer.Serialize(_contacts, SerializationDefaults.Indented);
                    var bytes = Encoding.UTF8.GetBytes(json);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    TryBackupExistingContacts(path);
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        if (Utilities.LoggingPaths.Enabled)
                            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.UI, $"{DateTime.Now:O} [Contacts] Save start size={bytes.Length}\n");
                    }
                    catch { }
                    _container.SaveFile(path, bytes, passphrase);
                    _loaded = true;
                    sw.Stop();
                    Logger.Log($"Contacts saved: {path} ({bytes.Length} bytes before encryption)");
                    try
                    {
                        if (Utilities.LoggingPaths.Enabled)
                            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.UI, $"{DateTime.Now:O} [Contacts] Save complete size={bytes.Length} elapsedMs={sw.ElapsedMilliseconds}\n");
                    }
                    catch { }

                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"Contacts save failed: {ex.Message}");
                try { if (Utilities.LoggingPaths.Enabled) Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.UI, $"{DateTime.Now:O} [Contacts] Save FAILED: {ex.Message}\n"); } catch { }
                return false;
            }
        }

        public bool FlushPendingSaves()
        {
            var succeeded = true;
            while (true)
            {
                Task<bool>[] pending;
                lock (_pendingSaveLock) pending = _pendingSaves.ToArray();
                if (pending.Length == 0) return succeeded;

                try { Task.WaitAll(pending); }
                catch (AggregateException ex)
                {
                    Logger.Warning($"Waiting for contact saves failed: {ex.GetBaseException().Message}", source: nameof(ContactManager), categoryOverride: "contacts");
                    succeeded = false;
                }

                if (pending.Any(task => task.Status != TaskStatus.RanToCompletion || !task.Result)) succeeded = false;
            }
        }

        private void QueueSave(string passphrase, string path)
        {
            var task = Task.Run(() => TrySave(passphrase, path));
            lock (_pendingSaveLock) _pendingSaves.Add(task);
            _ = task.ContinueWith(
                completed =>
                {
                    lock (_pendingSaveLock) _pendingSaves.Remove(completed);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        public bool AddContact(Contact contact, string passphrase)
        {
            return AddOrMergeContact(contact, passphrase) == AddContactOutcome.Added;
        }

        public AddContactOutcome AddOrMergeContact(Contact? contact, string passphrase)
        {
            if (contact == null) return AddContactOutcome.Invalid;

            contact.UID = NormalizeUid(contact.UID);
            if (string.IsNullOrWhiteSpace(contact.UID)) return AddContactOutcome.Invalid;
            if (string.IsNullOrWhiteSpace(contact.DisplayName)) contact.DisplayName = contact.UID;

            AddContactOutcome outcome;
            lock (_saveLock)
            {
                var existing = _contacts.FirstOrDefault(c => string.Equals(c.UID, contact.UID, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    _contacts.Add(contact);
                    outcome = AddContactOutcome.Added;
                }
                else
                {
                    var report = new SanitizeReport();
                    MergeContact(existing, contact, existing.UID, report);
                    outcome = AddContactOutcome.MergedExisting;
                }
            }

            var path = GetPath();
            Changed?.Invoke();
            QueueSave(passphrase, path);

            return outcome;
        }

        // Force trigger the Changed event (for external UI refresh when needed)
        public void NotifyChanged()
        {
            Changed?.Invoke();
        }

        public bool TryImportFromLocalSources(string passphrase, out int importedCount, out int readableSourceCount)
        {
            importedCount = 0;
            readableSourceCount = 0;
            var mergedCount = 0;

            try
            {
                var candidates = new List<string>();
                var defaultRoamingPath = GetDefaultRoamingPath();
                var primaryPath = GetPath();
                var legacyPath = GetLegacyPath();
                var backupDir = GetBackupDirectory();

                if (!string.IsNullOrWhiteSpace(defaultRoamingPath)) candidates.Add(defaultRoamingPath);
                if (!string.IsNullOrWhiteSpace(primaryPath)) candidates.Add(primaryPath);
                if (!string.IsNullOrWhiteSpace(legacyPath)) candidates.Add(legacyPath);
                if (Directory.Exists(backupDir))
                {
                    try
                    {
                        candidates.AddRange(Directory.GetFiles(backupDir, "contacts-*.p2e")
                            .OrderByDescending(File.GetLastWriteTimeUtc));
                    }
                    catch { }
                }

                var dedupedCandidates = candidates
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var path in dedupedCandidates)
                {
                    if (!File.Exists(path)) continue;
                    if (!TryLoadContactsFromFile(path, passphrase, out var loadedContacts)) continue;

                    readableSourceCount++;

                    if (loadedContacts.Count == 0) continue;

                    lock (_saveLock)
                    {
                        var existing = _contacts
                            .Where(c => c != null)
                            .GroupBy(c => NormalizeUid(c.UID), StringComparer.OrdinalIgnoreCase)
                            .Where(g => !string.IsNullOrWhiteSpace(g.Key))
                            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                        var report = new SanitizeReport();
                        foreach (var contact in loadedContacts)
                        {
                            var uid = NormalizeUid(contact.UID);
                            if (string.IsNullOrWhiteSpace(uid)) continue;
                            if (existing.TryGetValue(uid, out var current))
                            {
                                MergeContact(current, contact, uid, report);
                                mergedCount++;
                                continue;
                            }

                            contact.UID = uid;
                            if (string.IsNullOrWhiteSpace(contact.DisplayName)) contact.DisplayName = uid;
                            contact.PublicKeyVerified = contact.IsVerified || contact.PublicKeyVerified;
                            _contacts.Add(contact);
                            existing[uid] = contact;
                            importedCount++;
                        }
                    }
                }

                if (importedCount > 0 || mergedCount > 0)
                {
                    lock (_saveLock)
                    {
                        var wasLoadFailed = _loadFailed;
                        _loadFailed = false;
                        if (!TrySave(passphrase, GetPath())) _loadFailed = wasLoadFailed;
                    }
                    Changed?.Invoke();
                }

                return readableSourceCount > 0;
            }
            catch
            {
                return false;
            }
        }

        private bool TryLoadContactsFromFile(string path, string passphrase, out List<Contact> contacts)
        {
            contacts = new List<Contact>();
            try
            {
                var bytes = _container.LoadFile(path, passphrase);
                var json = Encoding.UTF8.GetString(bytes);
                var parsed = JsonSerializer.Deserialize<List<Contact>>(json) ?? new List<Contact>();
                contacts = SanitizeContacts(parsed, out _);
                return true;
            }
            catch
            {
                contacts = new List<Contact>();
                return false;
            }
        }

        public bool RemoveContact(string uid, string passphrase)
        {
            uid = NormalizeUid(uid);
            var removed = _contacts.RemoveAll(c => string.Equals(c.UID, uid, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                Save(passphrase);
                Changed?.Invoke();

                // Clean up peer entry and disconnect any active session
                try { AppServices.Peers.RemovePeer(uid); } catch { }
                try { AppServices.Network.DisconnectPeer(uid); } catch { }
            }
            return removed;
        }

        // Update a contact's display name and persist. Returns true if updated.
        public bool UpdateDisplayName(string uid, string newDisplayName, string passphrase)
        {
            try
            {
                uid = NormalizeUid(uid);
                if (string.IsNullOrWhiteSpace(uid)) return false;
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return false;
                newDisplayName = newDisplayName?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(newDisplayName) || string.Equals(c.DisplayName, newDisplayName, StringComparison.Ordinal))
                    return false;
                
                // Track display name history
                if (c.DisplayNameHistory == null)
                {
                    c.DisplayNameHistory = new System.Collections.Generic.List<DisplayNameRecord>();
                    // Add current name as first historical entry if not already tracked
                    if (!string.IsNullOrWhiteSpace(c.DisplayName))
                    {
                        c.DisplayNameHistory.Add(new DisplayNameRecord { Name = c.DisplayName, ChangedAtUtc = System.DateTime.UtcNow });
                    }
                }
                
                // Add new name to history
                c.DisplayNameHistory.Add(new DisplayNameRecord { Name = newDisplayName, ChangedAtUtc = System.DateTime.UtcNow });
                c.DisplayNameChangeCount++;
                c.DisplayName = newDisplayName;
                
                Save(passphrase);
                Changed?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }

        // Local-only: set trusted flag for a contact and persist
        public bool SetTrusted(string uid, bool trusted, string passphrase)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return false;
                if (c.IsTrusted == trusted) return true;
                c.IsTrusted = trusted;
                Save(passphrase);
                Changed?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void SetPreferredRelay(string uid, string? relayAddress, string passphrase)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return;
                var next = string.IsNullOrWhiteSpace(relayAddress) ? null : relayAddress.Trim();
                if (string.Equals(c.PreferredRelay, next, StringComparison.OrdinalIgnoreCase)) return;
                c.PreferredRelay = next;
                var path = GetPath();
                QueueSave(passphrase, path);
            }
            catch { }
        }

        public string? GetPreferredRelay(string uid)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                return c?.PreferredRelay;
            }
            catch { return null; }
        }

        // [VERIFY] Transient: set PublicKeyVerified on a contact (not persisted) and notify UI
        public void SetPublicKeyVerified(string uid, bool verified)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return;
                c.PublicKeyVerified = verified;
                Changed?.Invoke();
            }
            catch { }
        }

        // Persisted: set IsVerified on a contact (for manual/Debug toggles) and persist to contacts.p2e
        public bool SetIsVerified(string uid, bool isVerified, string passphrase)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return false;
                if (c.IsVerified == isVerified) return true;
                c.IsVerified = isVerified;
                Save(passphrase);
                Changed?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool SetIsMutual(string uid, bool isMutual, string passphrase)
        {
            try
            {
                uid = NormalizeUid(uid);
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return false;
                if (c.IsMutual == isMutual) return true;
                c.IsMutual = isMutual;
                Save(passphrase);
                Changed?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }

        // Persisted trust-ceremony record for profile history and auditing.
        public bool RecordVerification(string uid, string passphrase, string fingerprint, string method)
        {
            try
            {
                uid = NormalizeUid(uid);
                if (string.IsNullOrWhiteSpace(uid)) return false;
                var c = _contacts.FirstOrDefault(x => string.Equals(x.UID, uid, StringComparison.OrdinalIgnoreCase));
                if (c == null) return false;

                var normalizedFingerprint = (fingerprint ?? string.Empty).Trim();
                var normalizedMethod = string.IsNullOrWhiteSpace(method) ? "Verified" : method.Trim();
                var now = DateTime.UtcNow;

                c.IsVerified = true;
                c.PublicKeyVerified = true;
                c.LastVerifiedUtc = now;
                if (string.IsNullOrWhiteSpace(c.ExpectedPublicKeyHex)
                    && !string.IsNullOrWhiteSpace(c.LastKnownPublicKeyHex))
                {
                    c.ExpectedPublicKeyHex = c.LastKnownPublicKeyHex;
                }

                c.VerificationHistory ??= new List<VerificationHistoryEntry>();
                var latest = c.VerificationHistory.Count > 0 ? c.VerificationHistory[0] : null;

                // Dedupe repeated notifications for the same ceremony in a short window.
                var isDuplicateRecent = latest != null
                    && string.Equals(latest.Fingerprint, normalizedFingerprint, StringComparison.Ordinal)
                    && string.Equals(latest.Method, normalizedMethod, StringComparison.Ordinal)
                    && (now - latest.VerifiedAtUtc) <= TimeSpan.FromMinutes(5);

                if (!isDuplicateRecent)
                {
                    c.VerificationHistory.Insert(0, new VerificationHistoryEntry
                    {
                        VerifiedAtUtc = now,
                        Fingerprint = normalizedFingerprint,
                        Method = normalizedMethod,
                    });

                    const int maxEntries = 20;
                    if (c.VerificationHistory.Count > maxEntries)
                    {
                        c.VerificationHistory.RemoveRange(maxEntries, c.VerificationHistory.Count - maxEntries);
                    }
                }

                Save(passphrase);
                Changed?.Invoke();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
