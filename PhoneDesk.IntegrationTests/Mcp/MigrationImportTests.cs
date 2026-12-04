using System.Text.Json;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.Services.Interfaces;
using PhoneDesk.TestShared;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// The import of a migration package: the read and create scripts run in a real PowerShell engine
/// against the stand-ins of a target tenant, with the package the export writes from the stand-in
/// source tenant.
/// </summary>
public sealed class MigrationImportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "phonedesk-migration-import-" + Guid.NewGuid().ToString("N"));

    public MigrationImportTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static Task<MigrationImportPlan> CompareAsync(SimulatedTenantPowerShell target, string package, string? prefix = null, string? domainMap = SimulatedMigrationTarget.DomainMap)
        => MigrationImport.CompareAsync(SimulatedMigrationTarget.Reader(target), package, MigrationImportOptions.Parse(prefix, domainMap));

    private static async Task<MigrationImportOutcome> ApplyAsync(SimulatedTenantPowerShell target, MigrationImportPlan plan)
    {
        var output = await target.ExecuteCommandAsync(MigrationImport.GetApplyCommand(plan), Cancellation);
        var outcome = MigrationImport.ParseOutcome(output);
        MigrationImport.RecordOutcome(plan, outcome);
        return outcome;
    }

    [Fact]
    public async Task Import_CreatesThePhoneSystemInTheTarget()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);
        Assert.True(plan.CanApply, string.Join(" ", plan.Points.Select(point => point.Message)));
        var outcome = await ApplyAsync(target, plan);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    private static McpTestHost Target(SimulatedTenantPowerShell tenant)
    {
        var host = new McpTestHost(powerShell: tenant).Connected();
        host.Get<ISessionManager>().UpdateTenantInfo(SimulatedMigrationTarget.TenantId, "Fabrikam AG");
        return host;
    }

    [Fact]
    public async Task McpTools_CompareThenPlanThenImport_LeaveTheExpectedTarget()
    {
        // The MCP half of the both-heads check. The desktop half is
        // MigrationViewModelTests.Import_LeavesTheTargetTheMcpToolLeaves: both end with
        // SimulatedMigrationTarget.AssertExpectedStateAsync.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();

        var comparison = McpTestHost.Parse(await tools.CompareMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        Assert.True(comparison.GetProperty("canImport").GetBoolean(), comparison.ToString());
        Assert.Equal(1, comparison.GetProperty("reuse").GetInt32());
        Assert.Equal(0, comparison.GetProperty("blocked").GetInt32());

        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var change = planned.GetProperty("change");
        Assert.Equal("planned", change.GetProperty("status").GetString());
        Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(tenant));

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: change.GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());
        Assert.Equal(12, applied.GetProperty("created").GetArrayLength());
        // A new resource account is not visible to Graph at once: the import waited and tried again.
        Assert.Contains("30", await tenant.ExecuteCommandAsync("$global:simSlept", Cancellation));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(tenant);
        Assert.True(File.Exists(applied.GetProperty("journal").GetString()));
    }

    [Fact]
    public async Task McpImport_RunsNothing_WhenTheTargetChangedAfterThePlan()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        await tenant.ExecuteCommandAsync(
            "$global:simUsers['carla@fabrikam.com'] = [pscustomobject]@{ Id = '73000000-0000-4000-8000-000000000003'; UserPrincipalName = 'carla@fabrikam.com'; UsageLocation = 'CH'; AssignedLicenses = @() }",
            Cancellation);

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.Contains("The tenant changed after this plan was made", applied.GetProperty("error").GetString());
        Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(tenant));
    }

    [Fact]
    public async Task Compare_NamesWhatIsLeftOutAndWhatIsReused()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.Equal(SimulatedMigrationTarget.TenantId, plan.TargetTenantId);
        Assert.Equal(
            new[]
            {
                "existingReused:Voicemail Box:",
                $"groupLeftOut:Main AA:{SimulatedMigrationSource.GoneGroup}",
                "licenseMissing:racq-support@fabrikam.com:",
                "memberLeftOut:Support Team:carla@fabrikam.com",
                "memberLeftOut:Support Team:f1000000-0000-4000-8000-000000000001",
                $"userLeftOut:Main AA:{SimulatedMigrationSource.GoneUser}"
            },
            plan.Points.Select(point => $"{point.Code}:{point.ObjectName}:{point.Detail}").OrderBy(text => text, StringComparer.Ordinal));
        Assert.DoesNotContain(plan.Points, point => point.Blocking);
        Assert.Equal(MigrationImportAction.Reuse, plan.Items.Single(item => item.Key == "group:" + SimulatedMigrationSource.VoicemailGroup).Action);
        // The package's own points that stay true after the import, without those the import names itself.
        Assert.Contains(plan.PackagePoints, point => point.Code == MigrationPackage.PhoneNumberNotCopied);
        Assert.DoesNotContain(plan.PackagePoints, point => point.Code is MigrationPackage.UserNotFound or MigrationPackage.GroupNotFound);
    }

    [Fact]
    public async Task Compare_BlocksANameThatIsTaken_AndAPrefixFreesIt()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant + """

            $global:simAttendants += @([pscustomobject]@{ Identity = '7b999999-0000-4000-8000-000000000000'; Name = 'Main AA'; Detail = 'kept' })
            """);

        var blocked = await CompareAsync(target, package);
        var point = Assert.Single(blocked.Blockers);
        Assert.Equal((MigrationImport.NameTaken, "Main AA"), (point.Code, point.ObjectName));
        Assert.False(blocked.CanApply);
        Assert.Throws<InvalidOperationException>(() => MigrationImport.GetApplyCommand(blocked));

        var prefixed = await CompareAsync(target, package, prefix: "New ");
        Assert.True(prefixed.CanApply);
        Assert.Contains(prefixed.Items, item => item.Key == "attendant:" + SimulatedMigrationSource.MainAttendant && item.TargetName == "New Main AA");
        Assert.Contains(prefixed.Items, item => item.Kind == MigrationImport.ScheduleKind && item.TargetName == "New After Hours");
    }

    [Fact]
    public async Task Compare_BlocksAResourceAccountWhoseDomainTheTargetDoesNotHave()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package, domainMap: null);

        Assert.Equal(
            new[] { "domainMissing:raaa-main@contoso.com:contoso.com", "domainMissing:racq-support@contoso.com:contoso.com" },
            plan.Blockers.Select(point => $"{point.Code}:{point.ObjectName}:{point.Detail}").OrderBy(text => text, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Import_ContinuesAfterARunThatStoppedPartOfTheWay_WithoutCreatingAnythingTwice()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendant = 'Main AA'", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.False(first.Succeeded);
        Assert.Equal("attendant:" + SimulatedMigrationSource.MainAttendant, Assert.Single(first.Failed).Key);
        // The association of its account needs the auto attendant, so it waits for the next run.
        Assert.Contains(first.Skipped, item => item.Key.StartsWith("link:attendant:" + SimulatedMigrationSource.MainAttendant, StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(package, MigrationImportJournal.FileName(SimulatedMigrationTarget.TenantId))));

        await target.ExecuteCommandAsync("$global:simFailAttendant = ''", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.True(second.CanApply, string.Join(" ", second.Blockers.Select(point => point.Message)));
        Assert.Equal(
            new[] { "attendant:" + SimulatedMigrationSource.MainAttendant },
            second.Items.Where(item => item.Action == MigrationImportAction.Create).Select(item => item.Key));
        var outcome = await ApplyAsync(target, second);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_ChangesNothing_WhenTheConnectionMovedToAnotherTenantAfterThePlan()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        var plan = await CompareAsync(target, package);
        await target.ExecuteCommandAsync($"$global:simGraphTargetTenant = '{SimulatedMigrationSource.TenantId}'", Cancellation);

        var error = await Assert.ThrowsAsync<System.Management.Automation.RuntimeException>(
            () => target.ExecuteCommandAsync(MigrationImport.GetApplyCommand(plan), Cancellation));

        Assert.Contains("Microsoft Graph is not connected to the tenant it was planned for", error.Message);
        Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(target));
    }

    [Fact]
    public async Task Compare_Refuses_WhenTeamsAndGraphAreConnectedToDifferentTenants_OrToTheSource()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var split = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant + $"\n$global:simGraphTargetTenant = '{SimulatedMigrationSource.OtherTenantId}'");
        using var source = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant + $"\n$global:simTargetTenant = '{SimulatedMigrationSource.TenantId}'; $global:simGraphTargetTenant = '{SimulatedMigrationSource.TenantId}'");

        Assert.Contains("different tenants", (await Assert.ThrowsAsync<InvalidDataException>(() => CompareAsync(split, package))).Message);
        Assert.Contains("the tenant the package was read from", (await Assert.ThrowsAsync<InvalidDataException>(() => CompareAsync(source, package))).Message);
    }

    [Theory]
    [InlineData("contoso.com")]
    [InlineData("contoso.com=")]
    [InlineData("contoso.com=fabrikam.com=x")]
    [InlineData("contoso.com=fab rikam.com")]
    public void Options_RejectADomainMapThatIsNotSourceEqualsTarget(string map)
        => Assert.Throws<ArgumentException>(() => MigrationImportOptions.Parse(null, map));

    [Fact]
    public void Options_MapOnlyTheDomainsTheyName()
    {
        var options = MigrationImportOptions.Parse("X ", "contoso.com=fabrikam.com; @old.ch=new.ch");

        Assert.Equal(("anna@fabrikam.com", "bea@new.ch", "carl@other.com", "X Main AA"),
            (options.MapUpn("anna@Contoso.com"), options.MapUpn("bea@old.ch"), options.MapUpn("carl@other.com"), options.Name("Main AA")));
    }
}
