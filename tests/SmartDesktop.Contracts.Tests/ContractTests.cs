using System.Text.Json;
using SmartDesktop.Contracts;
using SmartDesktop.Mocks;

namespace SmartDesktop.Contracts.Tests;

public sealed class ContractTests
{
    [Fact]
    public void Committed_golden_json_matches_compiled_contract_and_frozen_digest()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "fixtures");
        var source = JsonSerializer.Deserialize<DesktopSnapshot>(File.ReadAllText(Path.Combine(dir, "desktop-12x8.json")), ContractJson.Options)!;
        var plan = JsonSerializer.Deserialize<LayoutPlan>(File.ReadAllText(Path.Combine(dir, "expected-native-plan.json")), ContractJson.Options)!;
        Assert.True(PlanGuard.Validate(source, plan).Ok);
        Assert.Equal("75bb4bad7ee7fd066ad25df22660847dab71102697891e75bdf42aa890ddb8a3", ContractJson.ComputePlanDigest(plan));
        var bytes = File.ReadAllBytes(Path.Combine(dir, "plan-digest-input.json"));
        Assert.Equal(plan.Digest, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    [Fact]
    public void Numeric_enums_and_unknown_json_fields_are_rejected()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LayoutMode>("0", ContractJson.Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Cell>("{\"col\":0,\"row\":0,\"extra\":1}", ContractJson.Options));
    }

    [Fact]
    public void Canonical_json_orders_object_keys_ordinally()
    {
        Assert.Equal("{\"a\":1,\"b\":2}", System.Text.Encoding.UTF8.GetString(ContractJson.CanonicalBytes(new { b = 2, a = 1 })));
    }

    [Fact]
    public void Fixture_has_complete_unique_targets_and_keeps_locked_item()
    {
        var source = DemoFixture.Snapshot();
        var plan = DemoFixture.Plan(source);
        Assert.True(PlanGuard.Validate(source, plan).Ok);
        Assert.Equal(source.Items.Length, plan.TargetCells.Length);
        Assert.Equal(new Cell(10, 5), plan.TargetCells.Single(t => t.ItemId == "I08").Cell);
    }

    [Fact]
    public void Json_uses_frozen_field_and_enum_spelling_and_roundtrips()
    {
        var plan = DemoFixture.Plan(DemoFixture.Snapshot(), LayoutMode.Zones);
        var json = JsonSerializer.Serialize(plan, ContractJson.Options);
        Assert.Contains("\"mode\": \"Zones\"", json);
        Assert.Contains("\"status\": \"valid\"", json);
        Assert.Contains("\"sourceSnapshotId\"", json);
        Assert.DoesNotContain("SourceSnapshotId", json);
        var copy = JsonSerializer.Deserialize<LayoutPlan>(json, ContractJson.Options)!;
        Assert.Equal(plan.Digest, ContractJson.ComputePlanDigest(copy));
    }

    [Fact]
    public void Digest_ignores_plan_id_and_input_array_order_but_detects_changed_targets()
    {
        var plan = DemoFixture.Plan(DemoFixture.Snapshot(), LayoutMode.Zones);
        Assert.Equal(plan.Digest, ContractJson.ComputePlanDigest(plan with
        {
            PlanId = Guid.NewGuid(), TargetCells = plan.TargetCells.Reverse().ToArray(), Zones = plan.Zones.Reverse().ToArray()
        }));
        var changed = plan with { TargetCells = plan.TargetCells.Select((t, n) => n == 0 ? t with { Cell = new(0, 1) } : t).ToArray() };
        Assert.NotEqual(plan.Digest, ContractJson.ComputePlanDigest(changed));
    }

    [Theory]
    [InlineData(-1, 0)] [InlineData(12, 0)] [InlineData(0, 8)]
    public void Out_of_grid_target_is_blocked(int col, int row)
    {
        var source = DemoFixture.Snapshot();
        var plan = DemoFixture.Plan(source);
        plan = ContractJson.Seal(plan with { TargetCells = plan.TargetCells.Select((t, n) => n == 0 ? t with { Cell = new(col, row) } : t).ToArray() });
        Assert.Equal(ErrorCodes.PlanBlocked, PlanGuard.Validate(source, plan).Code);
    }

    [Fact]
    public void Duplicate_target_and_moved_lock_are_blocked()
    {
        var source = DemoFixture.Snapshot();
        var plan = DemoFixture.Plan(source);
        var duplicate = ContractJson.Seal(plan with { TargetCells = plan.TargetCells.Select((t, n) => n == 0 ? t with { Cell = new(1, 0) } : t).ToArray() });
        Assert.False(PlanGuard.Validate(source, duplicate).Ok);
        var movedLock = ContractJson.Seal(plan with { TargetCells = plan.TargetCells.Select(t => t.ItemId == "I08" ? t with { Cell = new(11, 5) } : t).ToArray() });
        Assert.False(PlanGuard.Validate(source, movedLock).Ok);
    }

    [Fact]
    public void Source_fingerprint_tampering_is_rejected()
    {
        var source = DemoFixture.Snapshot();
        var plan = DemoFixture.Plan(source);
        source.Items[0] = source.Items[0] with { CurrentCell = new(3, 1) };
        Assert.Equal(ErrorCodes.PlanStale, PlanGuard.Validate(source, plan).Code);
    }

    [Fact]
    public void Failure_never_carries_success_data()
    {
        var result = Result<DesktopSnapshot>.Failure(ErrorCodes.ScanUnavailable, "test");
        Assert.False(result.Ok);
        Assert.Null(result.Data);
        Assert.False(string.IsNullOrWhiteSpace(result.TraceId));
    }
}
