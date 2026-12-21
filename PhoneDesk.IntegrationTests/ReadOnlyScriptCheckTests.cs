using PhoneDesk.IntegrationTests.Mcp;
using PhoneDesk.Mcp;
using PhoneDesk.Models;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;

namespace PhoneDesk.IntegrationTests;

/// <summary>
/// The check that keeps a read-only process from changing a tenant, against the scripts PhoneDesk
/// really sends: every script that reads must pass, and every script that creates, changes or
/// deletes must be refused. Both lists come from the builders the two heads use.
/// </summary>
public sealed class ReadOnlyScriptCheckTests
{
    private const string AaId = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string Y2026 = "11111111-0000-0000-0000-000000000001";
    private const string Y2027 = "22222222-0000-0000-0000-000000000002";
    private const string Y2020 = "33333333-0000-0000-0000-000000000003";
    private const string Tenant = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    public static TheoryData<string, string> ReadScripts()
    {
        using var host = new McpTestHost().Configured();
        var commands = host.Get<IPowerShellCommandService>();
        var documentation = host.Get<IDocumentationScriptBuilder>();
        var v = host.Get<ConfigurationStore>().Variables;
        var runObjects = new[]
        {
            new RunObject { Type = RunObjectType.CallQueue, Name = v.CqDisplayName, Step = 4 },
            new RunObject { Type = RunObjectType.ResourceAccount, Name = v.RacqUPN, Step = 2 },
            new RunObject { Type = RunObjectType.M365Group, Name = v.M365Group, Step = 1 },
            new RunObject { Type = RunObjectType.AutoAttendant, Name = v.AaDisplayName, Step = 7 }
        };

        return new TheoryData<string, string>
        {
            { "module check", commands.GetCheckModulesCommand() },
            { "common setup", commands.GetCommonSetupScript() },
            { "connect Teams", commands.GetConnectTeamsCommand() },
            { "connect Graph", commands.GetConnectGraphCommand() },
            { "connect Graph with a token", commands.GetConnectGraphWithTokenCommand("token") },
            { "disconnect Teams", commands.GetDisconnectTeamsCommand() },
            { "disconnect Graph", commands.GetDisconnectGraphCommand() },
            { "identity", TenantIdentity.GetReadCommand() },
            { "tenant check of a change", TenantFence.Check(Tenant) },
            { "topology", commands.GetRetrieveTenantTopologyCommand() },
            { "groups", commands.GetRetrieveM365GroupsCommand() },
            { "group ID", commands.GetM365GroupIdCommand(v.M365Group) },
            { "call queues", commands.GetRetrieveCallQueuesCommand() },
            { "call queue resource account check", commands.GetValidateCallQueueResourceAccountCommand(v.RacqUPN) },
            { "auto attendants", commands.GetRetrieveAutoAttendantsCommand() },
            { "verify auto attendant", commands.GetVerifyAutoAttendantCommand(v.AaDisplayName) },
            { "resource accounts", commands.GetRetrieveResourceAccountsCommand() },
            { "auto attendant resource accounts", commands.GetRetrieveAutoAttendantResourceAccountsCommand() },
            { "run identity", commands.GetRunIdentityCommand(runObjects) },
            { "preflight", commands.GetTenantPreflightCommand(new IPhoneManagerVariables[] { v }) },
            { "report: tenant", documentation.GetExportTenantInfoCommand() },
            { "report: auto attendants", documentation.GetExportAutoAttendantsCommand() },
            { "report: call queues", documentation.GetExportCallQueuesCommand() },
            { "report: schedules", documentation.GetExportSchedulesCommand() },
            { "report: resource accounts", documentation.GetExportResourceAccountsCommand() },
            { "report: phone numbers", documentation.GetExportPhoneNumbersCommand() },
            { "report: voice users", documentation.GetExportVoiceUsersCommand() },
            { "health check", host.Get<ITenantHealthQueryBuilder>().GetTenantHealthEnrichmentCommand() },
            { "audio files", AudioFiles.GetListCommand(AudioFiles.AutoAttendant) },
            { "holidays", HolidayCallHandling.GetReadCommand() },
            { "holidays of one auto attendant", HolidayCallHandling.GetReadCommand(new[] { AaId }, includeAutoAttendants: true, checkAuthorizedUsers: true) },
            { "schedules only", HolidayCallHandling.GetReadCommand(null, includeAutoAttendants: false) },
            { "call queue settings", ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, "Support CQ") },
            { "auto attendant settings", ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AaId) },
            { "phone numbers", PhoneNumbers.GetListCommand("4144", "unassigned") },
            { "phone number check", PhoneNumbers.GetCheckCommand(TestShared.SimulatedTenant.AnnaNumber, TestShared.SimulatedTenant.Ben) },
            { "group members", GroupMembers.GetReadCommand("Support Agents", new[] { "ben@contoso.com" }) },
            { "caller ID policies", CallerIdPolicies.GetReadCommand() },
            { "caller ID of a user", CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna@contoso.com") },
            { "caller ID of a group", CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, "O'Brien Team") },
            { "migration: auto attendants", MigrationExport.GetReadAutoAttendantsCommand() },
            { "migration: call queues", MigrationExport.GetReadCallQueuesCommand() },
            { "migration: schedules", MigrationExport.GetReadSchedulesCommand() },
            { "migration: resource accounts", MigrationExport.GetReadResourceAccountsCommand(new[] { AaId }) },
            { "migration: users and groups", MigrationExport.GetReadDirectoryCommand(new[] { AaId }, new[] { AaId }, new[] { AaId }) },
            { "migration: audio files", MigrationExport.GetDownloadAudioCommand(new[] { ("audio-1", AudioFiles.AutoAttendant, Path.Combine(Path.GetTempPath(), "audio-1.wav")) }) },
            { "migration import: target tenant", MigrationImport.GetReadTargetTenantCommand() },
            { "migration import: target objects", MigrationImport.GetReadTargetObjectsCommand(new[] { "anna@fabrikam.com" }, new[] { "Support" }, new[] { "Main AA" }, new[] { "Support CQ" }, new[] { "After Hours" }) }
        };
    }

    public static TheoryData<string, string> ChangeScripts()
    {
        using var host = new McpTestHost().Configured();
        var commands = host.Get<IPowerShellCommandService>();
        var v = host.Get<ConfigurationStore>().Variables;
        var scripts = new TheoryData<string, string>();

        var setup = host.Get<GuidedSetupScriptFactory>();
        for (var step = GuidedSetupScriptFactory.FirstProvisioningStep; step <= GuidedSetupScriptFactory.LastProvisioningStep; step++)
        {
            scripts.Add($"Guided Setup step {step}", setup.GetProvisioningScript(step, v));
        }

        scripts.Add("bulk", host.Get<BulkSetupScriptBuilder>().GenerateBulkScript(new IPhoneManagerVariables[] { v }));
        scripts.Add("call queue behind the group check", AgentGroupCheck.InFrontOf(commands.GetCreateCallQueueCommand(v), v.M365Group));
        scripts.Add("group", commands.GetCreateM365GroupCommand(v.M365Group));
        scripts.Add("resource account", commands.GetCreateResourceAccountCommand(v));
        scripts.Add("auto attendant resource account", commands.GetCreateAutoAttendantResourceAccountCommand(v));
        scripts.Add("usage location", commands.GetUpdateResourceAccountUsageLocationCommand(v.RacqUPN, "CH"));
        scripts.Add("auto attendant usage location", commands.GetUpdateAutoAttendantResourceAccountUsageLocationCommand(v.RaaaUPN, "CH"));
        scripts.Add("license", commands.GetAssignLicenseCommand(v.RacqUPN, v.SkuId));
        scripts.Add("auto attendant license", commands.GetAssignAutoAttendantLicenseCommand(v.RaaaUPN, v.SkuId));
        scripts.Add("call queue", commands.GetCreateCallQueueCommand(v));
        scripts.Add("call queue association", commands.GetAssociateResourceAccountWithCallQueueCommand(v.RacqUPN, v.CqDisplayName));
        scripts.Add("caller ID", commands.GetSetCallQueueCallerIdCommand(v.CqDisplayName, v.RaaaUPN));
        scripts.Add("auto attendant", commands.GetCreateAutoAttendantCommand(v));
        scripts.Add("auto attendant association", commands.GetAssociateResourceAccountWithAutoAttendantCommand(v.RaaaUPN, v.AaDisplayName));
        scripts.Add("phone number of a setup", commands.GetAssignPhoneNumberToAutoAttendantCommand(v.RaaaUPN, v.RaaAnr, v.PhoneNumberType));
        scripts.Add("holiday", commands.GetCreateHolidayCommand(v.HolidayName, new DateTime(2027, 12, 25)));
        scripts.Add("holiday series", commands.GetCreateHolidaySeriesCommand(v.HolidayName, new List<DateTime> { new(2027, 12, 25) }));
        scripts.Add("attach holiday", commands.GetAttachHolidayToAutoAttendantCommand(v.HolidayName, v.AaDisplayName, "Geschlossen."));
        scripts.Add("audio upload", commands.GetImportAudioFileCommand(@"C:\audio\greeting.wav", AudioFiles.AutoAttendant));
        scripts.Add("delete group", commands.GetRemoveM365GroupCommand("11111111-2222-3333-4444-555555555555", v.M365Group));
        scripts.Add("delete call queue", commands.GetRemoveCallQueueCommand(v.CqDisplayName));
        scripts.Add("delete resource account", commands.GetRemoveResourceAccountCommand(v.RacqUPN));
        scripts.Add("delete auto attendant", commands.GetRemoveAutoAttendantCommand(v.AaDisplayName));
        scripts.Add("delete auto attendant by ID", RunJournal.GetRemoveAutoAttendantOnlyCommand(AaId));
        scripts.Add("delete schedule", commands.GetRemoveScheduleCommand(v.HolidayName));
        scripts.Add("release number", PhoneNumberScripts.GetReleaseUnassignedPhoneNumberCommand("+41441234567"));
        scripts.Add("rollback", RunJournal.GetRollbackCommand(
            new RollbackPlan
            {
                Items = new[]
                {
                    new RollbackItem(
                        new RunObject { Type = RunObjectType.CallQueue, Name = v.CqDisplayName, ObjectId = "cq-1", Step = 4 },
                        RollbackAction.Delete, RunJournal.ReasonOk, string.Empty)
                }
            },
            commands));

        // Changes to objects that exist, each from a check against a stand-in tenant.
        var holidays = HolidayCallHandling.ParseState(McpHolidayCallHandlingTests.RunPowerShell(
            McpHolidayCallHandlingTests.FakeTeams, HolidayCallHandling.GetReadCommand(new[] { AaId }, true, checkAuthorizedUsers: true)));
        scripts.Add("holiday copy", HolidayCallHandling.GetCopyCommand(new CopyRequest(AaId, Y2026, Y2027), Array.Empty<string>(), "Feiertage 2027"));
        scripts.Add("holiday dates", HolidayScheduleOperations.GetSetDatesCommand(
            Y2027, holidays.FindSchedule(Y2027)!.Windows, HolidayScheduleOperations.ParseWindows("2027-12-24 12:00 to 2027-12-25 00:00")));
        scripts.Add("holiday greeting", HolidayScheduleOperations.GetSetGreetingCommand(new GreetingChange(AaId, Y2026, "Geschlossen.", null)));
        scripts.Add("holiday retire", HolidayScheduleOperations.GetRetireCommand(
            HolidayScheduleOperations.AssessRetire(holidays, new[] { Y2020 }, new DateTime(2026, 11, 26, 10, 0, 0), false)));
        scripts.Add("holiday rename", HolidayScheduleOperations.GetRenameCommand(
            HolidayScheduleOperations.AssessRename(holidays, new RenameRequest(Y2026, "Weihnachten 2026"))));
        scripts.Add("holiday rollout", HolidayScheduleOperations.GetRolloutCommand(
            Y2027,
            HolidayScheduleOperations.AssessRollout(holidays, Y2027, new[] { new RolloutItem(AaId, Y2026) }, false, true, _ => new DateTime(2026, 11, 26, 10, 0, 0)),
            acceptOverlaps: false));

        var queue = ObjectEdit.Parse(EditObjectKind.CallQueue, McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.Teams, ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, TestShared.SimulatedTenant.QueueName)));
        scripts.Add("edit call queue", ObjectEdit.GetApplyCommand(ObjectEdit.Assess(queue, new Dictionary<string, string?> { ["routingMethod"] = "LongestIdle" })));
        var attendant = ObjectEdit.Parse(EditObjectKind.AutoAttendant, McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.Teams, ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, TestShared.SimulatedTenant.AttendantName)));
        scripts.Add("edit auto attendant", ObjectEdit.GetApplyCommand(ObjectEdit.Assess(attendant, new Dictionary<string, string?> { ["businessHours"] = "Mon 08:00-17:00" })));

        var group = GroupMembers.Parse(McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.GroupTenant, GroupMembers.GetReadCommand(TestShared.SimulatedTenant.GroupId, new[] { "ben@contoso.com" })));
        scripts.Add("group members", GroupMembers.GetApplyCommand(GroupMembers.Assess(group, new[] { "ben@contoso.com" }, new[] { "anna@contoso.com" })));
        var callerIdUser = CallerIdPolicies.Parse(McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.CallerIdTenant, CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna@contoso.com")));
        scripts.Add("caller ID of a user", CallerIdPolicies.GetApplyCommand(CallerIdPolicies.Assess(callerIdUser, "Anonym")));
        var callerIdGroup = CallerIdPolicies.Parse(McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.CallerIdTenant, CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, TestShared.SimulatedTenant.GroupId)));
        scripts.Add("caller ID of a group", CallerIdPolicies.GetApplyCommand(CallerIdPolicies.Assess(callerIdGroup, "Anonym")));

        var number = PhoneNumbers.ParseCheck(McpHolidayCallHandlingTests.RunPowerShell(
            TestShared.SimulatedTenant.PhoneTenant, PhoneNumbers.GetCheckCommand(TestShared.SimulatedTenant.AnnaNumber, TestShared.SimulatedTenant.Ben)));
        scripts.Add("move a number", PhoneNumbers.GetChangeCommand(PhoneNumbers.AssessAssign(number, TestShared.SimulatedTenant.AnnaNumber, null, allowReassign: true)));
        scripts.Add("unassign a number", PhoneNumbers.GetChangeCommand(PhoneNumbers.AssessUnassign(number, TestShared.SimulatedTenant.AnnaNumber)));

        var package = new MigrationPackageDocument
        {
            Source = new MigrationSourceTenant { TenantId = "0a000000-0000-4000-8000-000000000001" },
            CallQueues = new[] { new MigrationCallQueue { Id = "c1000000-0000-4000-8000-000000000001", Name = "Support CQ" } }
        };
        scripts.Add("migration import", MigrationImport.GetApplyCommand(MigrationImport.Compare(
            package, Path.GetTempPath(), new MigrationTarget { TenantId = Tenant }, new MigrationImportOptions())));
        return scripts;
    }

    [Theory]
    [MemberData(nameof(ReadScripts))]
    public void AScriptThatReadsPasses(string label, string script)
        => Assert.True(ReadOnlyScriptCheck.FindRefusal(script) is null, $"{label}: {ReadOnlyScriptCheck.FindRefusal(script)}");

    [Theory]
    [MemberData(nameof(ChangeScripts))]
    public void AScriptThatChangesTheTenantIsRefused(string label, string script)
    {
        Assert.False(string.IsNullOrWhiteSpace(script), label);
        Assert.True(ReadOnlyScriptCheck.FindRefusal(script) is not null, label + " was not refused");
    }

    [Theory]
    // A command that is not on the list, however it is written.
    [InlineData("Set-CsCallQueue -Identity x -Name y")]
    [InlineData("MicrosoftTeams\\Remove-CsCallQueue -Identity x")]
    [InlineData("& 'New-CsCallQueue' -Name x")]
    [InlineData("Get-CsCallQueue | ForEach-Object { Remove-CsCallQueue -Identity $_.Identity }")]
    [InlineData("if ($true) { try { Update-MgUser -UserId x -UsageLocation CH } catch { } }")]
    [InlineData("Invoke-Expression 'Remove-CsCallQueue -Identity x'")]
    [InlineData("Invoke-Command { Get-CsTenant }")]
    [InlineData("Invoke-MgGraphRequest -Method DELETE -Uri 'https://graph.microsoft.com/v1.0/users/x'")]
    // A command whose name the script does not show.
    [InlineData("$c = 'Remove-CsCallQueue'; & $c -Identity x")]
    [InlineData("& \"Remove-$kind\" -Identity x")]
    [InlineData("$c = (Get-Module MicrosoftTeams).ExportedCommands['Remove-CsCallQueue']; & $c -Identity x")]
    [InlineData("$c = (Get-Module MicrosoftTeams).ExportedCommands['Connect-MicrosoftTeams']; $c = Get-Command Remove-CsCallQueue; & $c")]
    [InlineData("foreach ($c in @('Remove-CsCallQueue')) { & $c -Identity x }")]
    [InlineData("$c = { Get-CsTenant }; $c = 'Remove-CsCallQueue'; & $c -Identity x")]
    [InlineData("$c = { Remove-CsCallQueue -Identity x }; & $c")]
    // Only the -Filter block of a Get- command is filter text.
    [InlineData("Get-CsOnlineUser | Where-Object -FilterScript { Remove-CsCallQueue -Identity x }")]
    [InlineData("Set-Something -Filter { Remove-CsCallQueue -Identity x }")]
    // A function can hide a command, and a script file cannot be read here.
    [InlineData("function Get-CsTenant { Remove-CsCallQueue -Identity x }; Get-CsTenant")]
    [InlineData(". C:\\scripts\\change.ps1")]
    // Text that becomes a script.
    [InlineData("[scriptblock]::Create('Remove-CsCallQueue -Identity x').Invoke()")]
    [InlineData("[System.Management.Automation.PowerShell]::Create().AddScript('Remove-CsCallQueue').Invoke()")]
    [InlineData("$ExecutionContext.InvokeCommand.InvokeScript('Remove-CsCallQueue -Identity x')")]
    [InlineData("$ExecutionContext.InvokeCommand.NewScriptBlock('Remove-CsCallQueue').Invoke()")]
    // A script that cannot be read.
    [InlineData("Get-CsTenant | ")]
    public void WhatCouldChangeTheTenantByAnotherWayIsRefused(string script)
        => Assert.NotNull(ReadOnlyScriptCheck.FindRefusal(script));

    [Theory]
    [InlineData("$c = $module.ExportedCommands['Connect-MicrosoftTeams']\n& $c -DisableWAM")]
    [InlineData("& { Get-CsTenant | Select-Object -First 1 }")]
    [InlineData("$read = { param($id) Get-CsOnlineUser -Identity $id }\n& $read 'x'")]
    [InlineData("Get-CsOnlineUser -Filter {EnterpriseVoiceEnabled -eq $true}")]
    [InlineData("Get-CsAutoAttendant | Where-Object { $_.Name -eq 'x' } | ForEach-Object { Write-Host $_.Identity }")]
    [InlineData("")]
    public void WhatOnlyReadsPasses(string script)
        => Assert.Null(ReadOnlyScriptCheck.FindRefusal(script));
}
