using System.Text.Json;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Contracts.Tests;

public sealed class PreferenceContractTests
{
    [Theory]
    [InlineData("{broken")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":1,\"preferredMode\":\"Native\"}")]
    [InlineData("{\"schemaVersion\":1,\"preferredMode\":0,\"preferredTemplateId\":null,\"aiEnabled\":false,\"showZonesWhenValid\":false}")]
    [InlineData("{\"schemaVersion\":1,\"preferredMode\":\"Native\",\"preferredTemplateId\":null,\"aiEnabled\":false,\"showZonesWhenValid\":false,\"extra\":1}")]
    public async Task Corrupt_settings_are_never_reported_as_default_success(string json)
    {
        var mock = new MockPreferences();
        mock.SetSettingsJsonForTest(json);
        var result = await mock.LoadSettingsAsync();
        Assert.False(result.Ok);
        Assert.Null(result.Data);
        Assert.Equal(ErrorCodes.StorageCorrupt, result.Code);
    }
    [Fact]
    public async Task Unknown_version_and_load_save_faults_are_explicit_and_preserve_original()
    {
        var mock = new MockPreferences();
        mock.SetSettingsJsonForTest(JsonSerializer.Serialize(AppSettings.Default() with { SchemaVersion = 999 }, ContractJson.Options));
        Assert.Equal(ExtensionErrors.UnsupportedVersion, (await mock.LoadSettingsAsync()).Code);
        Assert.True((await mock.SaveSettingsAsync(AppSettings.Default())).Ok);
        mock.FailSettingsSave = true;
        Assert.Equal(ExtensionErrors.SettingsSaveFailed, (await mock.SaveSettingsAsync(AppSettings.Default() with { AiEnabled = true })).Code);
        Assert.False((await mock.LoadSettingsAsync()).Data!.Settings.AiEnabled);
        mock.FailSettingsLoad = true;
        Assert.Equal(ExtensionErrors.SettingsLoadFailed, (await mock.LoadSettingsAsync()).Code);
        mock.FailRulesSave = true;
        Assert.Equal(ExtensionErrors.RulesSaveFailed, (await mock.SaveRulesAsync(new(1, []))).Code);
        mock.FailRulesLoad = true;
        Assert.False((await mock.LoadRulesAsync()).Ok);
        Assert.False((await mock.LoadOverridesAsync()).Ok);
    }
    [Theory]
    [InlineData(RuleMatchKind.Extension, "txt")]
    [InlineData(RuleMatchKind.Extension, ".*")]
    [InlineData(RuleMatchKind.Keyword, "C:\\private")]
    [InlineData(RuleMatchKind.ExactName, " ")]
    public void Bad_rule_patterns_are_rejected(RuleMatchKind kind, string pattern)
    {
        var rules = new UserRuleSet(1, [new(Guid.NewGuid(), "dev", kind, pattern, 0, true)]);
        Assert.False(PreferenceGuard.Validate(rules).Ok);
    }
    [Fact]
    public void Identity_resolution_uses_unique_persistent_key_and_kind_after_item_ids_change()
    {
        var snapshot = DemoFixture.Snapshot();
        var value = new ManualOverrideSet(1, [new(Guid.NewGuid(), snapshot.Items[0].PersistentKey!, ItemKind.Shortcut, "design", true)]);
        var fresh = snapshot with { SnapshotId = Guid.NewGuid(), Items = snapshot.Items.Select(i => i with { ItemId = "new-" + i.ItemId }).ToArray() };
        fresh = fresh with { Fingerprint = ContractJson.ComputeFingerprint(fresh) };
        var applied = PreferenceGuard.Resolve(value, fresh).Data!;
        Assert.Equal("new-I01", applied.Assignments.Single().ItemId);
        Assert.Equal(AssignmentSource.Manual, applied.Assignments.Single().Source);
        Assert.Empty(applied.Rejected);
        var duplicate = fresh with { Items = fresh.Items.Select((i, n) => n == 1 ? i with { PersistentKey = fresh.Items[0].PersistentKey } : i).ToArray() };
        duplicate = duplicate with { Fingerprint = ContractJson.ComputeFingerprint(duplicate) };
        Assert.Empty(PreferenceGuard.Resolve(value, duplicate).Data!.Assignments);
        Assert.Single(PreferenceGuard.Resolve(value, duplicate).Data!.Rejected);
        var missing = value with { Overrides = [value.Overrides[0] with { PersistentKey = "not-present" }] };
        Assert.Empty(PreferenceGuard.Resolve(missing, fresh).Data!.Assignments);
        var wrongKind = value with { Overrides = [value.Overrides[0] with { Kind = ItemKind.Folder }] };
        Assert.Empty(PreferenceGuard.Resolve(wrongKind, fresh).Data!.Assignments);
        Assert.False(PreferenceGuard.Resolve(value, fresh with { Fingerprint = "tampered" }).Ok);
    }
    [Fact]
    public async Task Explicit_delete_checks_confirmation_checksum_one_use_and_preserves_other_records()
    {
        var store = new MockStore();
        var first = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var other = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        var request = new SnapshotDeletionRequest(Guid.NewGuid(), first.RecordId, first.Checksum, false);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await store.DeleteSnapshotAsync(request)).Code);
        Assert.Equal(2, (await store.ListSnapshotsAsync()).Data!.Length);
        request = request with { ExplicitlyConfirmed = true };
        Assert.False((await store.DeleteSnapshotAsync(request with { ExpectedChecksum = new string('0', 64) })).Ok);
        store.FailDelete = true;
        Assert.Equal(ExtensionErrors.HistoryDeleteFailed, (await store.DeleteSnapshotAsync(request)).Code);
        Assert.True((await store.LoadSnapshotAsync(first.RecordId)).Ok);
        store.FailDelete = false;
        Assert.True((await store.DeleteSnapshotAsync(request)).Data!.Deleted);
        Assert.False((await store.LoadSnapshotAsync(first.RecordId)).Ok);
        Assert.True((await store.LoadSnapshotAsync(other.RecordId)).Ok);
        Assert.Equal(ErrorCodes.ApprovalInvalid, (await store.DeleteSnapshotAsync(request)).Code);
    }
    [Fact]
    public async Task Diagnostic_events_use_whitelisted_metadata_and_rotate_without_touching_snapshots()
    {
        var log = new MockDiagnosticLog(2);
        var trace = Guid.NewGuid().ToString("N");
        var entry = new DiagnosticEvent(DateTimeOffset.UtcNow, trace, DiagnosticLevel.Information, "scan", ErrorCodes.Ok, 8);
        Assert.True((await log.WriteAsync(entry)).Ok);
        Assert.False((await log.WriteAsync(entry with { Operation = "C:\\private\\file.txt" })).Ok);
        Assert.False((await log.WriteAsync(entry with { Code = "secret-file.txt" })).Ok);
        Assert.False((await log.WriteAsync(entry with { TraceId = "token" })).Ok);
        Assert.True((await log.WriteAsync(entry with { Operation = "backup" })).Ok);
        Assert.True((await log.WriteAsync(entry with { Operation = "execute" })).Ok);
        Assert.Equal(new[] { "backup", "execute" }, (await log.ReadTraceAsync(trace)).Data!.Select(e => e.Operation));
        Assert.Empty((await log.ReadTraceAsync(Guid.NewGuid().ToString("N"))).Data!);
        log.FailWrite = true;
        Assert.Equal(ExtensionErrors.DiagnosticWriteFailed, (await log.WriteAsync(entry)).Code);
    }
    [Fact]
    public async Task Maintenance_does_not_pretend_unknown_migrations_or_bad_records_succeeded()
    {
        var store = new MockStore();
        var saved = (await store.SaveSnapshotAsync(DemoFixture.Snapshot(), SnapshotKind.Manual)).Data!;
        store.CorruptForTest(saved.RecordId);
        var maintenance = new MockDataMaintenance(store);
        Assert.False((await maintenance.RebuildSnapshotIndexAsync(false)).Ok);
        var report = (await maintenance.RebuildSnapshotIndexAsync(true)).Data!;
        Assert.Equal(0, report.VerifiedRecords);
        Assert.Contains(saved.RecordId, report.UnavailableRecords);
        Assert.False((await maintenance.MigrateAsync(new(StoredDataKind.Settings, 99, 1, true))).Ok);
        var noOp = (await maintenance.MigrateAsync(new(StoredDataKind.Settings, 1, 1, true))).Data!;
        Assert.False(noOp.Changed);
        Assert.True(noOp.OriginalPreserved);
        Assert.Null(noOp.BackupId);
        Assert.Equal(2, (await maintenance.InspectVersionAsync(StoredDataKind.Snapshot)).Data!.SupportedVersion);
        Assert.Equal(1, (await maintenance.InspectVersionAsync(StoredDataKind.Settings)).Data!.SupportedVersion);
    }
    [Fact]
    public void New_rule_and_settings_json_roundtrip_without_changing_baseline_version()
    {
        var rule = new UserRuleSet(1, [new(Guid.NewGuid(), "dev", RuleMatchKind.Keyword, "开发", 5, false)]);
        var json = JsonSerializer.Serialize(rule, ContractJson.Options);
        Assert.Contains("\"matchKind\": \"keyword\"", json);
        Assert.Equal(ContractJson.Checksum(rule), ContractJson.Checksum(JsonSerializer.Deserialize<UserRuleSet>(json, ContractJson.Options)!));
        Assert.Equal("2.0-predev.1", ContractVersion.Baseline);
        Assert.Equal(2, ContractVersion.Schema);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RuleMatchKind>("1", ContractJson.Options));
    }
}
