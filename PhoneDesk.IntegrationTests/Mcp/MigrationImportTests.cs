using System.Text.Json;
using System.Text.Json.Nodes;
using PhoneDesk.Mcp;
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

        // The first call compares and plans; nothing is sent to the tenant before the plan ID comes back.
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var comparison = planned.GetProperty("comparison");
        Assert.True(comparison.GetProperty("canImport").GetBoolean(), comparison.ToString());
        Assert.Equal(1, comparison.GetProperty("reuse").GetInt32());
        Assert.Equal(0, comparison.GetProperty("blocked").GetInt32());
        Assert.Equal(comparison.GetProperty("pendingSteps").GetInt32(), comparison.GetProperty("steps").GetArrayLength());
        Assert.Contains(comparison.GetProperty("steps").EnumerateArray(), step => step.GetProperty("kind").GetString() == "link");
        var change = planned.GetProperty("change");
        Assert.Equal("planned", change.GetProperty("status").GetString());
        Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(tenant));

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: change.GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());
        Assert.Equal(13, applied.GetProperty("created").GetArrayLength());
        // A new resource account is not visible to Graph at once: the import waited and tried again.
        Assert.Contains("45", await tenant.ExecuteCommandAsync("$global:simSlept", Cancellation));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(tenant);
        Assert.True(File.Exists(applied.GetProperty("journal").GetString()));
    }

    [Fact]
    public async Task McpImport_RecordsWhatItCreated_SoTheDeleteToolsAcceptIt()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = new McpTestHost(skipBackup: false, powerShell: tenant).Connected();
        host.Get<ISessionManager>().UpdateTenantInfo(SimulatedMigrationTarget.TenantId, "Fabrikam AG");
        // The backup before the change reads an empty tenant: everything the import creates is new.
        var commands = host.Get<IPowerShellCommandService>();
        var documentation = host.Get<IDocumentationScriptBuilder>();
        foreach (var (script, output) in new[]
                 {
                     (commands.GetRetrieveTenantTopologyCommand(), "SUCCESS: Tenant topology retrieved"),
                     (documentation.GetExportTenantInfoCommand(), $"DOCDATA_TENANT:Fabrikam AG|{SimulatedMigrationTarget.TenantId}|CH|de-DE"),
                     (documentation.GetExportResourceAccountsCommand(), "DOCDATA_RA_START\nDOCDATA_RA_END\nDOCDATA_ASSOC_START\nDOCDATA_ASSOC_END"),
                     (documentation.GetExportAutoAttendantsCommand(), "DOCDATA_AA_START\nDOCDATA_AA_END"),
                     (documentation.GetExportCallQueuesCommand(), "DOCDATA_CQ_START\nDOCDATA_CQ_END"),
                     (documentation.GetExportSchedulesCommand(), "DOCDATA_SCHED_START\nDOCDATA_SCHED_END"),
                     (documentation.GetExportPhoneNumbersCommand(), "DOCDATA_PHONE_START\nDOCDATA_PHONE_END"),
                     (documentation.GetExportVoiceUsersCommand(), "DOCDATA_USER_START\nDOCDATA_USER_END")
                 })
        {
            var lines = string.Join("; ", output.Split('\n').Select(line => "Write-Output '" + line + "'"));
            tenant.StandIn(candidate => candidate == script, lines);
        }

        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));
        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());

        // The opening-hours schedule is not listed: the auto attendant delete removes it.
        var ledger = McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray()
            .Select(item => item.GetProperty("type").ToString() + " " + item.GetProperty("displayName").GetString())
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            new[]
            {
                "autoAttendant Main AA", "autoAttendant Night AA", "callQueue Channel CQ", "callQueue Support CQ",
                "holidaySchedule Christmas 2026", "m365Group Support Team",
                "resourceAccount raaa-main@fabrikam.com", "resourceAccount racq-support@fabrikam.com", "resourceAccount spare@fabrikam.com"
            },
            ledger);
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
    public async Task McpImport_Runs_WhenOnlyALicenseTheImportDoesNotGiveChangedAfterThePlan()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        // Another license of the tenant is assigned meanwhile, also to an agent.
        await tenant.ExecuteCommandAsync(
            "$global:simOtherSkuConsumed = 11; $global:simUsers['anna@fabrikam.com'].AssignedLicenses = @([pscustomobject]@{ SkuId = '06ebc4ee-1bb5-47dd-8120-11324bc54e06' })",
            Cancellation);

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());
    }

    [Fact]
    public async Task McpImport_RunsNothing_WhenAPhoneSystemLicenseWasTakenAfterThePlan()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        await tenant.ExecuteCommandAsync("$global:simAccountLicenses['someone-else'] = '440eaaa8-b3e0-484b-a8be-62870b9ba70a'", Cancellation);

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
                "accountUnused:spare@fabrikam.com:",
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
        // The account that serves nothing does not stop the import: it is left out with a point.
        var spare = Assert.Single(plan.Points, point => point.ObjectName == "spare@contoso.com");
        Assert.Equal((MigrationImport.AccountLeftOut, "domainMissing:contoso.com", false), (spare.Code, spare.Detail, spare.Blocking));
        Assert.Contains("The domain contoso.com is not a domain of the target tenant", MigrationImport.Sentence(spare), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compare_GivesTheFreeLicensesToTheAccountsThatServeSomethingFirst()
    {
        // The target has one free license. An account that serves nothing sorts first by name; it must not take it.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            var accounts = document["resourceAccounts"]!.AsArray();
            var main = accounts.Single(account => account!["userPrincipalName"]!.GetValue<string>() == "raaa-main@contoso.com")!;
            var spare = accounts.Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!;
            spare["userPrincipalName"] = "aaa-spare@contoso.com";
            spare["licenses"] = main["licenses"]!.DeepClone();
        });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.Equal(
            new[] { "aaa-spare@fabrikam.com", "racq-support@fabrikam.com" },
            plan.Points.Where(point => point.Code == MigrationImport.LicenseMissing).Select(point => point.ObjectName).Order(StringComparer.Ordinal));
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
    public async Task Import_RecordsAnAutoAttendantTeamsCreated_WhenItsCreateCallFailedAfterwards()
    {
        // Found in a live migration: New-CsAutoAttendant created the auto attendant and then threw.
        // It was reported as failed, left out of the journal, and the next comparison found its name taken.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendantAfterCreate = 'Main AA'", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        var key = "attendant:" + SimulatedMigrationSource.MainAttendant;
        Assert.Contains(outcome.Created, item => item.Key == key);
        Assert.Contains("Created, but Teams reported an error", Assert.Single(outcome.Failed).Message, StringComparison.Ordinal);
        Assert.Empty(outcome.Skipped);
        // The steps that need the auto attendant ran: its account is linked to it.
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);

        await target.ExecuteCommandAsync("$global:simFailAttendantAfterCreate = ''", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.Empty(second.Blockers);
        Assert.Equal(MigrationImportAction.Reuse, Assert.Single(second.Items, item => item.Key == key).Action);
        Assert.Equal(0, second.PendingSteps);
    }

    [Fact]
    public async Task Import_DoesNotTakeAnObjectOfTheSameNameThisRunCreated_ForAFailedCreate()
    {
        // Two auto attendants of one name: the second create fails before Teams makes anything. The
        // object of that name in the tenant is the first one, which this run made: it stays the first one's.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => Named(document, "autoAttendants", "Night AA")["name"] = "Main AA");
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailSecondOfName = $true", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        var failed = Assert.Single(outcome.Failed, item => item.Key.StartsWith("attendant:", StringComparison.Ordinal));
        Assert.Contains("service is not available", failed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(outcome.Created, item => item.Key == failed.Key);
        Assert.Single(outcome.Created, item => item.Key.StartsWith("attendant:", StringComparison.Ordinal));

        // The next run creates the second one: the name is held by this import's own first object, not by the target.
        await target.ExecuteCommandAsync("$global:simFailSecondOfName = $false", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.True(second.CanApply, string.Join(" ", second.Blockers.Select(point => point.Message)));
        Assert.Equal(MigrationImportAction.Create, Assert.Single(second.Items, item => item.Key == failed.Key).Action);
        var rerun = await ApplyAsync(target, second);
        Assert.True(rerun.Succeeded, string.Join(" ", rerun.Failed.Concat(rerun.Skipped)));
        Assert.Contains(rerun.Created, item => item.Key == failed.Key);
    }

    [Fact]
    public async Task McpImport_RecordsWhatItCreated_WithoutAFullBackup()
    {
        // Found in a live migration: with the backup switched off the ledger stayed empty, so the
        // delete tools accepted none of the 27 objects. The comparison right before the run is the proof.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();

        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));
        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());

        var ledger = McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray()
            .Select(item => item.GetProperty("type").ToString() + " " + item.GetProperty("displayName").GetString())
            .ToList();
        Assert.Contains("autoAttendant Main AA", ledger);
        Assert.Contains("autoAttendant Night AA", ledger);
        Assert.Contains("callQueue Support CQ", ledger);
        Assert.Contains("callQueue Channel CQ", ledger);
        Assert.Contains("resourceAccount spare@fabrikam.com", ledger);
        Assert.Contains("holidaySchedule Christmas 2026", ledger);
        Assert.Contains(ledger, entry => entry.StartsWith("m365Group ", StringComparison.Ordinal));
        // The voicemail group existed in the target before: it is used, not recorded.
        Assert.DoesNotContain("m365Group Voicemail Box", ledger);
        // Every object has the ID the run printed (a group is recorded by its ID), so the delete tools find it without a name search.
        var objects = McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray().ToList();
        Assert.All(objects, item => Assert.True(
            item.GetProperty("type").GetString() == "m365Group" || item.TryGetProperty("objectId", out var id) && !string.IsNullOrWhiteSpace(id.GetString()),
            item.ToString()));
    }

    [Fact]
    public async Task McpImport_KeepsTheFirstObjectOfANameInTheLedger_WhenTheImportCreatesTwo()
    {
        // The ledger holds one ID per name. The second object of the name overwrote the first one's ID,
        // so the first could no longer be confirmed as this server's own.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => Named(document, "autoAttendants", "Night AA")["name"] = "Main AA");
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();

        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));
        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());

        var journal = MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId);
        var first = new[] { SimulatedMigrationSource.MainAttendant, SimulatedMigrationSource.NightAttendant }
            .Select(id => journal.Entries["attendant:" + id].Id)
            .Order(StringComparer.Ordinal)
            .First();
        var recorded = Assert.Single(
            McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray(),
            item => item.GetProperty("type").GetString() == "autoAttendant");
        Assert.Equal(first, recorded.GetProperty("objectId").GetString());
    }

    [Fact]
    public async Task Import_RecordsAQueueAndAScheduleTeamsCreated_WhenTheirCreateCallFailedAfterwards()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailQueueAfterCreate = 'Support CQ'; $global:simFailScheduleAfterCreate = 'Christmas 2026'", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        var keys = new[] { "queue:" + SimulatedMigrationSource.SupportQueue, "schedule:" + SimulatedMigrationSource.HolidaySchedule };
        Assert.Equal(keys.Order(StringComparer.Ordinal), outcome.Failed.Select(item => item.Key).Order(StringComparer.Ordinal));
        Assert.All(keys, key => Assert.Contains(outcome.Created, item => item.Key == key));
        Assert.Empty(outcome.Skipped);
        Assert.True(outcome.OnlyErrorsAfterCreate);
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_RecordsNothing_WhenTwoUnknownObjectsOfTheNameAppearAfterAFailedCreate()
    {
        // Which of the two the step made is not known: neither is taken, and the failure stands.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simTwinAttendant = 'Main AA'", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        var key = "attendant:" + SimulatedMigrationSource.MainAttendant;
        Assert.Contains("two auto attendants Main AA", Assert.Single(outcome.Failed).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(outcome.Created, item => item.Key == key);
        Assert.False(outcome.OnlyErrorsAfterCreate);
    }

    [Fact]
    public async Task Import_UsesAnAutoAttendantTeamsShowedOnlyAfterTheRun_WhenItsCreateFailed()
    {
        // The create failed, and the search after it did not find the new auto attendant in time. The
        // next comparison found its name taken and blocked the whole import.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simHiddenAttendants = @('Main AA')", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        var key = "attendant:" + SimulatedMigrationSource.MainAttendant;
        Assert.Contains(first.Failed, item => item.Key == key);
        Assert.DoesNotContain(first.Created, item => item.Key == key);
        Assert.Equal("Main AA", first.Unsure[key]);
        Assert.Equal("Main AA", MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId).Unsure[key]);

        await target.ExecuteCommandAsync("$global:simRevealLate = $true", Cancellation);
        var second = await CompareAsync(target, package);

        Assert.Empty(second.Blockers);
        Assert.Equal(MigrationImportAction.Reuse, Assert.Single(second.Items, item => item.Key == key).Action);
        Assert.Contains(second.Points, point => point.Code == MigrationImport.CreatedAfterError && point.ObjectName == "Main AA");
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Compare_DoesNotTakeALateObject_WhenTwoFailedCreatesUsedItsName()
    {
        // Two auto attendants of one name both failed. Which of them made the one object of the name
        // is not known, so neither takes it.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => Named(document, "autoAttendants", "Night AA")["name"] = "Main AA");
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simHiddenAttendants = @('Main AA'); $global:simFailSecondOfName = $true", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.Equal(
            new[] { "attendant:" + SimulatedMigrationSource.MainAttendant, "attendant:" + SimulatedMigrationSource.NightAttendant },
            first.Unsure.Keys.Order(StringComparer.Ordinal));
        await target.ExecuteCommandAsync("$global:simRevealLate = $true", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.Contains(second.Blockers, point => point.Code == MigrationImport.NameTakenAfterError && point.ObjectName == "Main AA");
        Assert.DoesNotContain(second.Points, point => point.Code == MigrationImport.CreatedAfterError);
    }

    [Fact]
    public async Task Compare_KeepsAnAutoAttendantItTookAfterAFailedCreate_OnTheComparisonAfterThat()
    {
        // Night AA has a step of its own after the create (its name extension), and that step holds the
        // auto attendant's ID too. The third comparison counted it as another object with that ID and
        // blocked the import.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simHiddenAttendants = @('Night AA')", Cancellation);
        var key = "attendant:" + SimulatedMigrationSource.NightAttendant;

        var first = await ApplyAsync(target, await CompareAsync(target, package));
        Assert.Equal("Night AA", first.Unsure[key]);
        await target.ExecuteCommandAsync("$global:simRevealLate = $true", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.Equal(key, Assert.Single(second.Adopted).Key);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));

        var journal = MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId);
        Assert.Empty(journal.Unsure);
        Assert.Equal(second.Adopted[0].Id, journal.Entries[key].Id);
        var third = await CompareAsync(target, package);
        Assert.Empty(third.Blockers);
        Assert.Equal(MigrationImportAction.Reuse, Assert.Single(third.Items, item => item.Key == key).Action);
        Assert.Empty(third.Pending);
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Compare_DoesNotTakeALateObject_WhoseSettingsAreNotThoseOfThePackage()
    {
        // An object of the name appeared after a failed create, but in another language: it may be one
        // a person made, so the import does not take it as its own.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simHiddenAttendants = @('Main AA')", Cancellation);
        await ApplyAsync(target, await CompareAsync(target, package));

        await target.ExecuteCommandAsync(
            "$global:simRevealLate = $true; $global:simAttendants | Where-Object { $_.Name -eq 'Main AA' } | ForEach-Object { $_.LanguageId = 'fr-FR' }",
            Cancellation);
        var second = await CompareAsync(target, package);

        Assert.Contains(second.Blockers, point => point.Code == MigrationImport.NameTakenAfterError && point.ObjectName == "Main AA");
        Assert.Empty(second.Adopted);
    }

    [Fact]
    public async Task McpImport_RecordsAnAutoAttendantItTookAfterAFailedCreate_WithItsId()
    {
        // No backup can prove such an object new, so it stayed out of created_objects and the delete
        // tools refused it.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await tenant.ExecuteCommandAsync("$global:simHiddenAttendants = @('Main AA')", Cancellation);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        async Task<JsonElement> RunAsync()
        {
            var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
            return McpTestHost.Parse(await tools.ImportMigrationPackage(
                package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));
        }

        Assert.False((await RunAsync()).GetProperty("complete").GetBoolean());
        await tenant.ExecuteCommandAsync("$global:simRevealLate = $true", Cancellation);
        var second = await RunAsync();
        Assert.True(second.GetProperty("complete").GetBoolean(), second.ToString());

        var id = MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId).Entries["attendant:" + SimulatedMigrationSource.MainAttendant].Id;
        var recorded = Assert.Single(
            McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray(),
            item => item.GetProperty("type").GetString() == "autoAttendant" && item.GetProperty("displayName").GetString() == "Main AA");
        Assert.Equal(id, recorded.GetProperty("objectId").GetString());
    }

    [Fact]
    public async Task McpImport_RunsOnWhatItsComparisonRead_WhenTheFullBackupFails()
    {
        // In the live migration the full backup failed and the import could not run at all.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        // The backup reads are not stood in for in this tenant, so the full backup fails.
        using var host = new McpTestHost(skipBackup: false, powerShell: tenant).Connected();
        host.Get<ISessionManager>().UpdateTenantInfo(SimulatedMigrationTarget.TenantId, "Fabrikam AG");
        var tools = host.Tool<MigrationTools>();

        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());
        Assert.Contains("failed:", applied.ToString(), StringComparison.Ordinal);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(host.DataDirectory, "backups"), MigrationTools.TargetReadPrefix + "*.json", SearchOption.AllDirectories));
        Assert.Contains("phonedesk.migrationTargetRead", await File.ReadAllTextAsync(file, Cancellation), StringComparison.Ordinal);
        var ledger = McpTestHost.Parse(host.Tool<HealthAndBackupTools>().CreatedObjects()).GetProperty("objects").EnumerateArray()
            .Select(item => item.GetProperty("type").ToString() + " " + item.GetProperty("displayName").GetString())
            .ToList();
        Assert.Contains("autoAttendant Main AA", ledger);
        await SimulatedMigrationTarget.AssertExpectedStateAsync(tenant);
    }

    [Fact]
    public async Task Import_WaitsForLateObjects_OnlyAsOftenAsTheRunAllows()
    {
        // Each search for a late auto attendant waits twice. The waits of all searches of a run are capped.
        const string cap = "$pdFindWaits = @{ count = 0; limit = 12 }";
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        async Task<string> SleptAsync(int? limit)
        {
            using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
            await target.ExecuteCommandAsync("$global:simHiddenAttendants = @('Main AA', 'Night AA')", Cancellation);
            var command = MigrationImport.GetApplyCommand(await CompareAsync(target, package));
            Assert.Contains(cap, command, StringComparison.Ordinal);
            if (limit is not null)
            {
                command = command.Replace(cap, "$pdFindWaits = @{ count = 0; limit = " + limit + " }", StringComparison.Ordinal);
            }

            await target.ExecuteCommandAsync(command, Cancellation);
            return (await target.ExecuteCommandAsync("$global:simSlept", Cancellation)).Trim();
        }

        // One wait of 15 seconds for each new account, then the searches: four waits of 5 seconds, or three with a limit of three.
        Assert.Equal("65", await SleptAsync(null));
        Assert.Equal("60", await SleptAsync(3));
    }

    [Fact]
    public async Task Import_RecordsAnAutoAttendantTeamsMade_WhenItsCreateAnsweredWithoutAnId()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simNoIdAttendant = 'Main AA'", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.Contains(outcome.Created, item => item.Key == "attendant:" + SimulatedMigrationSource.MainAttendant);
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_SavesTheDialByNameSettingAgain_WhenItsSaveFailed()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailSetAttendant = $true", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        var key = MigrationImport.SettingsKind + ":attendant:" + SimulatedMigrationSource.NightAttendant;
        Assert.Equal(key, Assert.Single(first.Failed).Key);
        var second = await CompareAsync(target, package);
        Assert.Equal(1, second.PendingSteps);
        Assert.Equal(key, Assert.Single(second.Pending).Key);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_SetsACallerIdAccountTheRunCreated_AfterTheQueueExists()
    {
        // Found in a live migration: an account that is only the caller ID of a queue was dropped.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
            Named(document, "callQueues", "Support CQ")["oboResourceAccountIds"] = new JsonArray(SimulatedMigrationSource.SpareAccount));
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);
        var outcome = await ApplyAsync(target, plan);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        // The queue is made without it; a step of its own after the queue sets it.
        Assert.Contains(plan.Pending, step => step.Key == MigrationImport.CallerIdKind + ":queue:" + SimulatedMigrationSource.SupportQueue);
        var summary = await SimulatedMigrationTarget.SummaryAsync(target);
        Assert.Contains("OboResourceAccountIds=spare@fabrikam.com;", summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_SetsTheQueueExits_WhenItsCallerIdAccountCannotBeCreated_AndTheCallerIdOnTheNextRun()
    {
        // The caller ID shared one step with the exits to auto attendants and call queues: an account
        // that failed at its create held the exits back on every run.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
            Named(document, "callQueues", "Channel CQ")["oboResourceAccountIds"] = new JsonArray(SimulatedMigrationSource.SpareAccount));
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAccount = 'spare@fabrikam.com'", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        var callerId = MigrationImport.CallerIdKind + ":queue:" + SimulatedMigrationSource.ChannelQueue;
        Assert.Contains(first.Failed, item => item.Key == "account:" + SimulatedMigrationSource.SpareAccount);
        Assert.Contains(first.Skipped, item => item.Key == callerId);
        var queue = await QueueLineAsync(target, "Channel CQ");
        Assert.Contains("TimeoutActionTarget=Main AA", queue, StringComparison.Ordinal);
        Assert.DoesNotContain("OboResourceAccountIds", queue, StringComparison.Ordinal);

        await target.ExecuteCommandAsync("$global:simFailAccount = ''", Cancellation);
        var second = await CompareAsync(target, package);
        Assert.Contains(second.Pending, step => step.Key == callerId);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.Contains("OboResourceAccountIds=spare@fabrikam.com;", await QueueLineAsync(target, "Channel CQ"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_SetsACallerIdThatBecamePossible_AfterARunSetTheQueueExits()
    {
        // The first run leaves the caller-ID account out and sets the exits of the queue. When the
        // operator gives the missing domain, the next run creates the account and sets the caller ID.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            Named(document, "callQueues", "Channel CQ")["oboResourceAccountIds"] = new JsonArray(SimulatedMigrationSource.SpareAccount);
            document["resourceAccounts"]!.AsArray()
                .Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!["userPrincipalName"] = "spare@elsewhere.example";
        });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        var first = await ApplyAsync(target, await CompareAsync(target, package));
        Assert.True(first.Succeeded, string.Join(" ", first.Failed.Concat(first.Skipped)));
        Assert.Contains("TimeoutActionTarget=Main AA", await QueueLineAsync(target, "Channel CQ"), StringComparison.Ordinal);

        var second = await CompareAsync(target, package, domainMap: SimulatedMigrationTarget.DomainMap + "; elsewhere.example=fabrikam.com");

        Assert.Contains(second.Pending, step => step.Key == MigrationImport.CallerIdKind + ":queue:" + SimulatedMigrationSource.ChannelQueue);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.Contains("OboResourceAccountIds=spare@fabrikam.com;", await QueueLineAsync(target, "Channel CQ"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_SetsTheRestOfACallerId_WhenAnEarlierRunCouldSetOnlyPartOfIt()
    {
        // The caller-ID step was done once it ran, so the account left out the first time was never set.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            Named(document, "callQueues", "Channel CQ")["oboResourceAccountIds"] =
                new JsonArray(SimulatedMigrationSource.AttendantAccount, SimulatedMigrationSource.SpareAccount);
            document["resourceAccounts"]!.AsArray()
                .Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!["userPrincipalName"] = "spare@elsewhere.example";
        });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        var callerId = MigrationImport.CallerIdKind + ":queue:" + SimulatedMigrationSource.ChannelQueue;
        static string CallerIds(string queue) => queue.Split("OboResourceAccountIds=")[1].Split(';')[0];

        var plan = await CompareAsync(target, package);
        Assert.Contains(plan.Pending, step => step.Key == callerId + "/1");
        var first = await ApplyAsync(target, plan);
        Assert.True(first.Succeeded, string.Join(" ", first.Failed.Concat(first.Skipped)));
        Assert.Equal("raaa-main@fabrikam.com", CallerIds(await QueueLineAsync(target, "Channel CQ")));

        var second = await CompareAsync(target, package, domainMap: SimulatedMigrationTarget.DomainMap + "; elsewhere.example=fabrikam.com");
        Assert.Contains(second.Pending, step => step.Key == callerId);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        var both = CallerIds(await QueueLineAsync(target, "Channel CQ"));
        Assert.Contains("raaa-main@fabrikam.com", both, StringComparison.Ordinal);
        Assert.Contains("spare@fabrikam.com", both, StringComparison.Ordinal);
        Assert.Empty((await CompareAsync(target, package, domainMap: SimulatedMigrationTarget.DomainMap + "; elsewhere.example=fabrikam.com")).Pending);
    }

    private static async Task<string> QueueLineAsync(SimulatedTenantPowerShell target, string name)
        => (await SimulatedMigrationTarget.SummaryAsync(target)).Split('\n').Single(line => line.StartsWith("SIM queue " + name + " ", StringComparison.Ordinal));

    [Fact]
    public async Task Compare_LeavesOutACallerIdAccountItCannotCreate_AndCreatesTheQueueWithoutIt()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            Named(document, "callQueues", "Support CQ")["oboResourceAccountIds"] = new JsonArray(SimulatedMigrationSource.SpareAccount);
            document["resourceAccounts"]!.AsArray()
                .Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!["userPrincipalName"] = "spare@elsewhere.example";
        });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.True(plan.CanApply, string.Join(" ", plan.Blockers.Select(point => point.Message)));
        var point = Assert.Single(plan.Points, point => point.Code == MigrationImport.AccountLeftOut);
        Assert.Equal(("spare@elsewhere.example", "domainMissing:elsewhere.example"), (point.ObjectName, point.Detail));
        var outcome = await ApplyAsync(target, plan);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        var queue = (await SimulatedMigrationTarget.SummaryAsync(target)).Split('\n').Single(line => line.StartsWith("SIM queue Support CQ", StringComparison.Ordinal));
        Assert.DoesNotContain("OboResourceAccountIds", queue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compare_NamesAResourceAccountOfAnotherApplication_ThatIsNotCarried()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => document["resourceAccounts"]!.AsArray()
            .Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!["applicationId"] = "00000000-0000-4000-8000-0000000000aa");
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        var point = Assert.Single(plan.Points, point => point.Code == MigrationImport.AccountLeftOut);
        Assert.Equal(MigrationImport.OtherApplication + ":00000000-0000-4000-8000-0000000000aa", point.Detail);
        Assert.Contains("not part of the phone system", MigrationImport.Sentence(point), StringComparison.Ordinal);
        Assert.DoesNotContain(plan.Items, item => item.Key == MigrationImport.AccountKind + ":" + SimulatedMigrationSource.SpareAccount);
    }

    [Fact]
    public async Task Compare_DoesNotAskAboutASettingThatHoldsItsDefault_InAPackageOfAnEarlierVersion()
    {
        // The export of 3.44.0 wrote "None" for MainlineAttendantAgentVoiceId, and the package raised
        // settingsNotMigrated for it.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
            Named(document, "autoAttendants", "Night AA")["otherSettings"] = new JsonObject { ["MainlineAttendantAgentVoiceId"] = "None" });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.DoesNotContain(plan.PackagePoints, point => point.ObjectId == SimulatedMigrationSource.NightAttendant);
    }

    [Fact]
    public async Task Compare_StillNamesAFreeTextSettingWhoseTextIsNone()
    {
        // "None" is the default of an enum setting, and also a text a customer can have written.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
            Named(document, "autoAttendants", "Night AA")["otherSettings"] = new JsonObject { ["AiDisclaimerCustomText"] = "None" });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.Contains(plan.PackagePoints, point => point.ObjectId == SimulatedMigrationSource.NightAttendant && point.Detail.Contains("AiDisclaimerCustomText", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Import_UsesWhatARunBeforeCreated_WhenTheNamePrefixChanged()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendant = 'Main AA'", Cancellation);
        await ApplyAsync(target, await CompareAsync(target, package));
        await target.ExecuteCommandAsync("$global:simFailAttendant = ''", Cancellation);

        // The objects of the first run are found by the IDs in the journal, not by their new names. The
        // voicemail group existed before the import: under the new name it is created.
        var second = await CompareAsync(target, package, prefix: "New ");

        Assert.True(second.CanApply, string.Join(" ", second.Blockers.Select(point => point.Message)));
        Assert.Equal(
            new[] { "group:" + SimulatedMigrationSource.VoicemailGroup, "attendant:" + SimulatedMigrationSource.MainAttendant },
            second.Items.Where(item => item.Action == MigrationImportAction.Create).Select(item => item.Key));
        Assert.Contains(second.Points, point => point.Code == MigrationImport.CreatedEarlier && point.ObjectName == "New Support CQ" && point.Detail == "Support CQ");
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        var state = (await SimulatedMigrationTarget.SummaryAsync(target)).Split('\n');
        Assert.Equal(2, state.Count(line => line.StartsWith("SIM queue ", StringComparison.Ordinal)));
        Assert.Single(state, line => line.StartsWith("SIM group Support Team ", StringComparison.Ordinal));
        Assert.Single(state, line => line.StartsWith("SIM attendant New Main AA ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Import_RunsTheQueueExitAgain_WhenItsUpdateFailed()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailUpdate = $true", Cancellation);

        var first = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.StartsWith("update:", Assert.Single(first.Failed).Key, StringComparison.Ordinal);
        var second = await CompareAsync(target, package);
        Assert.Equal(new[] { "update" }, second.Pending.Select(step => step.Kind).Distinct());
        Assert.DoesNotContain(second.Items, item => item.Action == MigrationImportAction.Create);
        var outcome = await ApplyAsync(target, second);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
        Assert.False((await CompareAsync(target, package)).CanApply);
    }

    [Fact]
    public async Task Import_UploadsAnAudioFileAgain_WhenTeamsDeletedTheUploadOfARunBefore()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendant = 'Main AA'", Cancellation);
        await ApplyAsync(target, await CompareAsync(target, package));
        // Nothing used the greeting of the auto attendant that failed: Teams deleted it.
        await target.ExecuteCommandAsync(
            "$global:simFailAttendant = ''; $global:simAudioFiles = @($global:simAudioFiles | Where-Object { $_.FileName -ne 'welcome.wav' })", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.Contains(outcome.Created, item => item.Kind == MigrationImport.AudioKind && item.Name == "welcome.wav");
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Compare_UsesTheResourceAccountsARunBeforeCreated_WhenTheDomainMapChanged()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await ApplyAsync(target, await CompareAsync(target, package));

        var second = await CompareAsync(target, package, domainMap: "contoso.com=fabrikam.onmicrosoft.com");

        var accounts = second.Items.Where(item => item.Kind == MigrationImport.AccountKind).ToList();
        Assert.NotEmpty(accounts);
        Assert.All(accounts, account => Assert.Equal(MigrationImportAction.Reuse, account.Action));
        Assert.Contains(second.Points, point => point.Code == MigrationImport.CreatedEarlier && point.Detail == "raaa-main@fabrikam.com");
    }

    [Fact]
    public async Task Import_UsesTheGroupARunBeforeCreated_WhenGraphDoesNotFindItByItsNameYet()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendant = 'Main AA'", Cancellation);
        await ApplyAsync(target, await CompareAsync(target, package));
        await target.ExecuteCommandAsync("$global:simFailAttendant = ''; $global:simGraphLag = $true", Cancellation);

        var second = await CompareAsync(target, package);

        Assert.Equal(MigrationImportAction.Reuse, second.Items.Single(item => item.Key == "group:" + SimulatedMigrationSource.SupportGroup).Action);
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

    /// <summary>Changes the package file, for a source tenant the stand-in source does not have.</summary>
    private static void EditPackage(string package, Action<JsonNode> edit)
    {
        var path = Path.Combine(package, MigrationPackage.FileName);
        var document = JsonNode.Parse(File.ReadAllText(path))!;
        edit(document);
        File.WriteAllText(path, document.ToJsonString());
    }

    private static JsonNode Named(JsonNode document, string list, string name)
        => document[list]!.AsArray().Single(item => (string?)(item!["name"] ?? item["displayName"]) == name)!;

    private static JsonNode MainMenuOption(JsonNode document, string tone)
        => Named(document, "autoAttendants", "Main AA")["defaultCallFlow"]!["menu"]!["options"]!.AsArray().Single(option => (string?)option!["dtmfResponse"] == tone)!;

    [Fact]
    public async Task Import_SetsTheQueueExitToAnAutoAttendant_WhenTheRunBeforeStoppedAtThatAutoAttendant()
    {
        // Channel CQ sends calls after the timeout to Main AA. The first run fails at Main AA, so the
        // exit waits; the second run must set it on the call queue the first run created.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailAttendant = 'Main AA'", Cancellation);
        var first = await ApplyAsync(target, await CompareAsync(target, package));
        Assert.Contains(first.Skipped, item => item.Key == "update:queue:" + SimulatedMigrationSource.ChannelQueue);

        await target.ExecuteCommandAsync("$global:simFailAttendant = ''", Cancellation);
        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_RunsAgain_WhenOnlyAnAssociationIsLeft_AndThenHasNothingLeft()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailLink = $true", Cancellation);
        var first = await ApplyAsync(target, await CompareAsync(target, package));
        Assert.StartsWith("link:", Assert.Single(first.Failed).Key);

        var second = await CompareAsync(target, package);
        Assert.DoesNotContain(second.Items, item => item.Action == MigrationImportAction.Create);
        Assert.True(second.CanApply, $"{second.PendingSteps} step(s) left");
        var outcome = await ApplyAsync(target, second);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
        var third = await CompareAsync(target, package);
        Assert.False(third.CanApply);
        Assert.Equal(0, third.PendingSteps);
        Assert.Empty(third.Blockers);
    }

    [Fact]
    public async Task Import_AddsTheMembersARunBeforeCouldNotAdd()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simFailMember = '71000000-0000-4000-8000-000000000001'", Cancellation);
        var first = await ApplyAsync(target, await CompareAsync(target, package));
        Assert.Equal("group:" + SimulatedMigrationSource.SupportGroup, Assert.Single(first.Failed).Key);
        Assert.Contains(first.Created, item => item.Key == "group:" + SimulatedMigrationSource.SupportGroup);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Compare_Blocks_AResourceAccountThatServesAnotherObjectInTheTarget()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant + """

            $global:simAccounts += @([pscustomobject]@{ ObjectId = '77999999-0000-4000-8000-000000000001'; UserPrincipalName = 'racq-support@fabrikam.com'; ApplicationId = '11cd3e2e-fccb-42ad-ad00-878b93575e07'; DisplayName = 'Old' })
            $global:simLinks += @([pscustomobject]@{ Id = '77999999-0000-4000-8000-000000000001'; ConfigurationId = '7c999999-0000-4000-8000-000000000000'; ConfigurationType = 'CallQueue'; CallPriority = 2 })
            """);

        var plan = await CompareAsync(target, package);

        var point = Assert.Single(plan.Blockers);
        Assert.Equal((MigrationImport.AccountInUse, "racq-support@fabrikam.com"), (point.Code, point.ObjectName));
    }

    [Fact]
    public async Task Import_KeepsTheUsageLocationOfAResourceAccountThatExists()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant + """

            $global:simAccounts += @([pscustomobject]@{ ObjectId = '77999999-0000-4000-8000-000000000001'; UserPrincipalName = 'raaa-main@fabrikam.com'; ApplicationId = 'ce933385-9390-45d1-9512-c8d228074e07'; DisplayName = 'Existing' })
            $global:simNames['77999999-0000-4000-8000-000000000001'] = 'raaa-main@fabrikam.com'
            $global:simAccountUsage['77999999-0000-4000-8000-000000000001'] = 'DE'
            $global:simGraphSeen['77999999-0000-4000-8000-000000000001'] = $true
            """);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        var state = await SimulatedMigrationTarget.SummaryAsync(target);
        Assert.Contains("SIM account raaa-main@fabrikam.com [Existing,ce933385,DE,", state);
        Assert.Contains("SIM link raaa-main@fabrikam.com -> Main AA [AutoAttendant,priority=2]", state);
    }

    [Fact]
    public async Task Import_DoesNotRetry_AnErrorThatIsNotAMissingObject()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simLicenseError = 'License assignment failed because service plans are mutually exclusive.'", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        var account = Assert.Single(outcome.Failed, item => item.Key.StartsWith("account:", StringComparison.Ordinal) && item.Message.Contains("mutually exclusive", StringComparison.Ordinal));
        // One wait for each new account, which Graph does not show at once; none for the license.
        Assert.Equal("45", (await target.ExecuteCommandAsync("$global:simSlept", Cancellation)).Trim());
        // The account was made before its license failed. Its step is still to do, so the run does not
        // say that nothing is left to run.
        Assert.Contains(outcome.Created, item => item.Key == account.Key);
        Assert.False(outcome.OnlyErrorsAfterCreate);
        Assert.Contains((await CompareAsync(target, package)).Pending, step => step.Key == account.Key);
    }

    [Fact]
    public async Task Import_WaitsForAUsageLocationTheLicenseServiceDoesNotSeeYet()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simUsageLag = $true", Cancellation);

        var outcome = await ApplyAsync(target, await CompareAsync(target, package));

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_FinishesAfterALicenseFailure_WhenGraphDoesNotShowTheNewMembersYet()
    {
        // The second run reads no members of the group the first run filled, so it adds them again:
        // a member that is there already counts as done.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        await target.ExecuteCommandAsync("$global:simLicenseError = 'License assignment failed because service plans are mutually exclusive.'", Cancellation);
        Assert.False((await ApplyAsync(target, await CompareAsync(target, package))).Succeeded);
        await target.ExecuteCommandAsync("$global:simLicenseError = ''; $global:simMemberReadLag = $true", Cancellation);

        var second = await CompareAsync(target, package);
        Assert.Contains(second.Pending, step => step.Key == "group:" + SimulatedMigrationSource.SupportGroup);
        var outcome = await ApplyAsync(target, second);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
    }

    [Fact]
    public async Task Import_StopsBeforeTheNextStep_WhenTheConnectionMovesToAnotherTenantDuringTheRun()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        var plan = await CompareAsync(target, package);
        await target.ExecuteCommandAsync("$global:simSwitchTenantAfterAttendant = $true", Cancellation);

        var result = await target.ExecuteCommandWithDetailsAsync(MigrationImport.GetApplyCommand(plan), null, null, Cancellation);

        Assert.True(result.HadErrors);
        Assert.Contains("no longer to the tenant it was planned for", result.Output);
        var state = await SimulatedMigrationTarget.SummaryAsync(target);
        Assert.Single(state.Split('\n'), line => line.StartsWith("SIM attendant ", StringComparison.Ordinal));
        Assert.DoesNotContain("SIM link ", state);
        // The stop is no terminating error: the host keeps the lines of the steps that ran, so the
        // journal records the auto attendant and the next run does not find its name taken.
        var outcome = MigrationImport.ParseOutcome(result.Output);
        Assert.False(outcome.Completed);
        Assert.Contains(outcome.Created, item => item.Kind == MigrationImport.AttendantKind);
    }

    [Theory]
    [InlineData(false, new[] { "Unified", "DynamicMembership" })]
    [InlineData(true, new string[0])]
    public async Task Compare_Blocks_AGroupGraphCannotCreate(bool mailEnabled, string[] types)
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            var group = Named(document, "groups", "Support Team");
            group["mailEnabled"] = mailEnabled;
            group["securityEnabled"] = !mailEnabled;
            group["groupTypes"] = new JsonArray(types.Select(type => (JsonNode?)JsonValue.Create(type)).ToArray());
        });
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        var point = Assert.Single(plan.Blockers);
        Assert.Equal((MigrationImport.GroupNotCreatable, "Support Team"), (point.Code, point.ObjectName));
    }

    [Theory]
    [InlineData(SimulatedMigrationSource.MainAttendant)]
    [InlineData(SimulatedMigrationSource.NightAttendant)]
    public async Task Import_LeavesOutTheCallsBetweenAutoAttendantsThatCallEachOther_AndCreatesTheRest(string target)
    {
        // Main AA sends Tone3 to itself, or to Night AA, which sends every call back to Main AA.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
        {
            MainMenuOption(document, "Tone3")["callTarget"] = new JsonObject { ["id"] = target, ["type"] = "ConfigurationEndpoint", ["callPriority"] = 0 };
            Named(document, "autoAttendants", "Night AA")["defaultCallFlow"]!["menu"]!["options"]![0]!["callTarget"]!["id"] = SimulatedMigrationSource.MainAttendant;
        });
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(tenant, package);

        Assert.True(plan.CanApply, string.Join(" ", plan.Blockers.Select(point => point.Message)));
        var point = Assert.Single(plan.Points, point => point.Code == MigrationImport.AttendantCycle);
        Assert.Equal("Main AA", point.ObjectName);
        var outcome = await ApplyAsync(tenant, plan);
        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        var state = await SimulatedMigrationTarget.SummaryAsync(tenant);
        Assert.DoesNotContain("Tone3=", state);
        Assert.Contains("SIM attendant Night AA [en-US,Male,UTC | default flow Night AA Default Call Flow{menu Night[Automatic=TransferCallToTarget>ConfigurationEndpoint:Main AA]} | names+Office]", state);
    }

    [Fact]
    public async Task Import_CreatesAVoicemailTarget()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => MainMenuOption(document, "Tone2")["callTarget"]!["type"] = "Voicemail");
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);
        var outcome = await ApplyAsync(target, plan);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.DoesNotContain(plan.Points, point => point.Code == MigrationImport.TargetLeftOut);
        Assert.Contains("Tone2=TransferCallToTarget>Voicemail:anna@fabrikam.com", await SimulatedMigrationTarget.SummaryAsync(target));
    }

    [Fact]
    public async Task Import_SwitchesTheCallbackOff_AndSaysSo_WhenTheGroupThatGetsItsMailIsMissing()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document =>
            Named(document, "callQueues", "Support CQ")["callback"]!["emailNotificationTarget"]!["id"] = SimulatedMigrationSource.GoneGroup);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);
        var outcome = await ApplyAsync(target, plan);

        Assert.True(outcome.Succeeded, string.Join(" ", outcome.Failed.Concat(outcome.Skipped)));
        Assert.Contains(plan.Points, point => point.Code == MigrationImport.CallbackOff && point.ObjectName == "Support CQ");
        var queue = (await SimulatedMigrationTarget.SummaryAsync(target)).Split('\n').Single(line => line.StartsWith("SIM queue Support CQ", StringComparison.Ordinal));
        Assert.DoesNotContain("IsCallbackEnabled=True", queue);
    }

    [Fact]
    public async Task Compare_NamesTheQueueDescription_AsASettingThatIsNotCreated()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);

        var plan = await CompareAsync(target, package);

        Assert.Contains(plan.PackagePoints, point => point.Code == MigrationPackage.SettingsNotMigrated && point.ObjectName == "Support CQ" && point.Detail.Contains("Description", StringComparison.Ordinal));
    }

    [Fact]
    public async Task McpImport_FinishesAndKeepsItsJournal_WhenTheClientGivesUpWaiting()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        using var client = new CancellationTokenSource();
        tenant.Process["Cancel"] = client;

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: client.Token));

        Assert.True(client.IsCancellationRequested);
        Assert.True(applied.GetProperty("complete").GetBoolean(), applied.ToString());
        await SimulatedMigrationTarget.AssertExpectedStateAsync(tenant);
        var journal = MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId);
        Assert.Contains("attendant:" + SimulatedMigrationSource.MainAttendant, journal.Entries.Keys);
        var status = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationImport");
        Assert.Equal(("complete", true), (status.GetProperty("state").GetString(), status.GetProperty("reachedEnd").GetBoolean()));
    }

    [Fact]
    public async Task McpImport_SaysSo_WhenTheRunEndedBeforeItsEnd()
    {
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        using var host = Target(tenant);
        var tools = host.Tool<MigrationTools>();
        var planned = McpTestHost.Parse(await tools.ImportMigrationPackage(package, domainMap: SimulatedMigrationTarget.DomainMap, cancellationToken: Cancellation));
        // The host lost the end of the output: the run created one group and nothing more is known.
        tenant.StandIn(script => script.Contains(MigrationImport.CompletedLine, StringComparison.Ordinal),
            $"Write-Host 'PDIMPORT_CREATED: group:{SimulatedMigrationSource.SupportGroup}|76000001-0000-4000-8000-000000000000|Support Team'");

        var applied = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));

        Assert.False(applied.GetProperty("complete").GetBoolean());
        Assert.Contains("stopped before its end", applied.GetProperty("next").GetString());
        Assert.Contains("group:" + SimulatedMigrationSource.SupportGroup, MigrationImportJournal.Read(package, SimulatedMigrationTarget.TenantId).Entries.Keys);
        var status = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationImport");
        Assert.Equal(("incomplete", false), (status.GetProperty("state").GetString(), status.GetProperty("reachedEnd").GetBoolean()));

        // A plan the gate refuses runs nothing, so the last run stays in session_status.
        var refused = McpTestHost.Parse(await tools.ImportMigrationPackage(
            package, domainMap: SimulatedMigrationTarget.DomainMap, planId: planned.GetProperty("change").GetProperty("planId").GetString(), cancellationToken: Cancellation));
        Assert.Contains("already used", refused.GetProperty("error").GetString());
        var after = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationImport");
        Assert.Equal(status.ToString(), after.ToString());
    }

    [Fact]
    public void ImportState_RefusesASecondRun_WhileOneRuns()
    {
        var state = new MigrationImportState(TimeProvider.System);
        var plan = new MigrationImportPlan { TargetTenantId = SimulatedMigrationTarget.TenantId, PackageFolder = _folder };
        state.Start(plan);

        Assert.Throws<InvalidOperationException>(() => state.Start(plan));
        state.End(null, "stopped");
        state.Start(plan);
    }

    [Fact]
    public async Task Ledger_TakesEachGroupIdFromItsOwnLine_WhenOneGroupNameEndsWithAnother()
    {
        // The MCP server records a created group by the ID on its line in the import output.
        var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
        EditPackage(package, document => document["groups"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "d3000000-0000-4000-8000-000000000003", ["found"] = true, ["displayName"] = "Team", ["mailNickname"] = "team",
            ["groupTypes"] = new JsonArray("Unified"), ["mailEnabled"] = true, ["securityEnabled"] = false
        }));
        using var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
        var output = await target.ExecuteCommandAsync(MigrationImport.GetApplyCommand(await CompareAsync(target, package)), Cancellation);

        var created = MigrationImport.ParseOutcome(output).Created.Where(item => item.Kind == MigrationImport.GroupKind).ToDictionary(item => item.Name, item => item.Id);

        Assert.Equal(new[] { "Support Team", "Team" }, created.Keys.Order(StringComparer.Ordinal));
        Assert.All(created, group => Assert.Equal(group.Value, CreatedObjectGuard.GroupIdIn(output, group.Key)));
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
