using System.Management.Automation.Language;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.TestShared;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// Caller ID policies. The read and save scripts run in a real PowerShell engine against stand-ins
/// that keep the policies, the group assignments with their ranks and the direct assignments.
/// </summary>
public sealed class CallerIdTests
{
    private const string Ben = "22222222-bbbb-0000-0000-000000000002";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Run(params string[] scripts) => McpHolidayCallHandlingTests.RunPowerShell(scripts.Prepend(SimulatedTenant.CallerIdTenant).ToArray());

    [Fact]
    public void Read_ListsWhatEachPolicyShowsAndFindsWhatShowsTheWrongNumber()
    {
        var state = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand()));
        Assert.Equal(new[] { "Global", "Anonym", "Hotline", "NoNumber", "OldService" }, state.Policies.Select(policy => policy.Name));
        var hotline = state.Find("Tag:Hotline")!;
        Assert.Equal("ra-hotline@contoso.com", hotline.ResourceAccountUpn);
        Assert.Equal("tel:+41445550100", hotline.ResourceAccountNumber);
        Assert.Equal(new[] { "Support Agents@1", "Sales@2" }, state.GroupAssignments.Select(item => $"{item.GroupName}@{item.Rank}"));

        var findings = CallerIdPolicies.Findings(state);
        Assert.Equal(new[] { "NoNumber:resourceAccountWithoutNumber", "OldService:legacyServiceSubstitute" }, findings.Select(finding => $"{finding.Policy}:{finding.Code}"));
    }

    [Theory]
    [InlineData("anna@contoso.com", "Hotline", "group", "dddddddd-1111-2222-3333-444444444444")]
    [InlineData("ben@contoso.com", "Anonym", "direct", "")]
    [InlineData("eeeeeeee-1111-2222-3333-444444444444", "Hotline", "group", "dddddddd-1111-2222-3333-444444444444")]
    public void Effective_SaysWhichPolicyAUserGetsAndFromWhere(string user, string policy, string source, string group)
    {
        var effective = CallerIdPolicies.Effective(CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, user))));
        Assert.Equal(policy, effective.Policy);
        Assert.Equal(source, effective.Source);
        Assert.Equal(group, effective.GroupId);
    }

    [Fact]
    public void Effective_InSeveralGroups_IsThePolicyOfTheBestRank()
    {
        // Anna is in Support Agents (Hotline) and Sales (Anonym); Sales gets rank 1.
        var state = CallerIdPolicies.Parse(Run(
            "$global:pdClidMembership['ffffffff-1111-2222-3333-444444444444'] = @('eeeeeeee-1111-2222-3333-444444444444'); " +
            "foreach ($pdItem in $global:pdClidGroups) { $pdItem.Priority = 3 - $pdItem.Priority }",
            CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna@contoso.com")));
        var effective = CallerIdPolicies.Effective(state);
        Assert.Equal(("Anonym", "group", SimulatedTenant.SalesGroupId), (effective.Policy, effective.Source, effective.GroupId));
        Assert.Equal(2, state.Target!.GroupSources.Count);
    }

    [Fact]
    public void Effective_IsTheGlobalPolicyWhenNothingIsAssigned()
    {
        var state = CallerIdPolicies.Parse(Run(
            "$global:pdClidMembership['dddddddd-1111-2222-3333-444444444444'] = @()",
            CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna@contoso.com")));
        var effective = CallerIdPolicies.Effective(state);
        Assert.Equal(("Global", "global"), (effective.Policy, effective.Source));
        Assert.Equal("LineUri", effective.Details!.Substitute);
    }

    [Fact]
    public void GroupChange_RemovesTheOldAssignmentAndAddsTheNewOneAtItsRank()
    {
        var state = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, "Sales")));
        var plan = CallerIdPolicies.Assess(state, "Hotline", 1);
        Assert.Empty(plan.Blockers);
        Assert.Equal(new[] { "removeGroup", "addGroup" }, plan.Steps.Select(step => step.Action));
        Assert.Contains(plan.Warnings, warning => warning.Code == "groupDelay");

        var script = CallerIdPolicies.GetApplyCommand(plan);
        Parser.ParseInput(script, out _, out var errors);
        Assert.Empty(errors);
        var output = Run(script, CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, SimulatedTenant.SalesGroupId));
        Assert.All(CallerIdPolicies.ParseOutcome(plan, output), outcome => Assert.True(outcome.Done, outcome.Message));
        var after = CallerIdPolicies.Parse(output);
        Assert.Null(CallerIdPolicies.NotAsWanted(plan, after));
        Assert.Equal(new[] { "Sales=Hotline@1", "Support Agents=Hotline@2" }, after.GroupAssignments.Select(item => $"{item.GroupName}={item.PolicyName}@{item.Rank}"));

        // The same again has nothing to do; the group keeps its rank when none is given.
        Assert.True(CallerIdPolicies.Assess(after, "Hotline").NoChange);
    }

    [Fact]
    public void GroupChange_GivesTheOldAssignmentBackWhenTheNewOneFails()
    {
        var state = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, SimulatedTenant.GroupId)));
        var plan = CallerIdPolicies.Assess(state, "Anonym");
        Assert.Contains(plan.Warnings, warning => warning.Code == "groupGap" && warning.Policy == "Hotline");
        var add = plan.Steps.Single(step => step.Action == CallerIdPolicies.AddGroup);
        Assert.Equal(("Hotline", 1), (add.RestorePolicy, add.RestoreRank));

        // Teams refuses the new policy only (throttling, a policy removed in between).
        const string RefuseAnonym = "$global:pdRefuse = 'Anonym'; Rename-Item Function:New-CsGroupPolicyAssignment pdNewGroupAssignment; "
            + "function New-CsGroupPolicyAssignment { [CmdletBinding()] param($GroupId, $PolicyType, $PolicyName, $Rank) "
            + "if ($PolicyName -eq $global:pdRefuse) { throw 'The request was throttled.' }; pdNewGroupAssignment -GroupId $GroupId -PolicyType $PolicyType -PolicyName $PolicyName -Rank $Rank }";
        var output = Run(RefuseAnonym, CallerIdPolicies.GetApplyCommand(plan), CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, SimulatedTenant.GroupId));
        var outcome = CallerIdPolicies.ParseOutcome(plan, output).Single(item => item.Step.Action == CallerIdPolicies.AddGroup);
        Assert.False(outcome.Done);
        Assert.True(outcome.Restored);
        var after = CallerIdPolicies.Parse(output);
        Assert.Contains(after.GroupAssignments, item => item.GroupId == SimulatedTenant.GroupId && item.PolicyName == "Hotline" && item.Rank == 1);

        // When the old one cannot be given back either, the outcome says so.
        var none = Run(RefuseAnonym.Replace("$PolicyName -eq $global:pdRefuse", "$true", StringComparison.Ordinal), CallerIdPolicies.GetApplyCommand(plan));
        Assert.False(CallerIdPolicies.ParseOutcome(plan, none).Single(item => item.Step.Action == CallerIdPolicies.AddGroup).Restored);
    }

    [Fact]
    public void RankChange_IsConfirmedOnlyByTheNewRank()
    {
        var state = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, SimulatedTenant.GroupId)));
        var plan = CallerIdPolicies.Assess(state, "Hotline", 2);
        Assert.Equal(new[] { "removeGroup", "addGroup" }, plan.Steps.Select(step => step.Action));
        // A read that still shows the old rank does not confirm the change.
        Assert.NotNull(CallerIdPolicies.NotAsWanted(plan, state));
    }

    [Fact]
    public void Global_ForAUserInAGroupWithAPolicy_SaysTheGroupPolicyApplies()
    {
        var anna = CallerIdPolicies.Parse(Run(
            "$global:pdClidDirect['eeeeeeee-1111-2222-3333-444444444444'] = 'Anonym'",
            CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna@contoso.com")));
        var plan = CallerIdPolicies.Assess(anna, "Global");
        Assert.Equal(new[] { CallerIdPolicies.GrantUser }, plan.Steps.Select(step => step.Action));
        Assert.Contains(plan.Warnings, warning => warning.Code == "groupPolicyApplies" && warning.Policy == "Hotline");
    }

    [Fact]
    public void Plan_RefusesWhatTeamsWouldRefuseOrWouldNotDoAsMeant()
    {
        var group = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, SimulatedTenant.GroupId)));
        Assert.Contains(CallerIdPolicies.Assess(group, "Global").Blockers, blocker => blocker.Code == "globalForGroup");
        Assert.Contains(CallerIdPolicies.Assess(group, "Missing").Blockers, blocker => blocker.Code == "policyNotFound");
        Assert.Contains(CallerIdPolicies.Assess(group, "Hotline", 3).Blockers, blocker => blocker.Code == "rank");
        Assert.Contains(CallerIdPolicies.Assess(group, "NoNumber").Warnings, warning => warning.Code == "resourceAccountWithoutNumber");
        Assert.Equal(new[] { "removeGroup" }, CallerIdPolicies.Assess(group, null).Steps.Select(step => step.Action));

        var nobody = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.Group, "Nobody")));
        Assert.Contains(CallerIdPolicies.Assess(nobody, "Hotline").Blockers, blocker => blocker.Code == "targetNotFound");

        var user = CallerIdPolicies.Parse(Run(CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "carla@contoso.com")));
        Assert.Contains(CallerIdPolicies.Assess(user, "Hotline", 1).Blockers, blocker => blocker.Code == "rankForUser");
        // Carla has no direct assignment: Global means none, so there is nothing to do.
        Assert.True(CallerIdPolicies.Assess(user, "Global").NoChange);
        Assert.Throws<ArgumentException>(() => CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "anna'; Remove-Item x"));
    }

    [Fact]
    public async Task Tools_PlanRunAndReadAgain_AsTheDesktopPageDoes()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.CallerIdTenant);
        using var host = new McpTestHost(powerShell: tenant).Connected();
        var tools = host.Tool<CallerIdTools>();

        var list = McpTestHost.Parse(await tools.ListCallerIdPolicies(Cancellation));
        Assert.Equal(5, list.GetProperty("policies").GetArrayLength());
        Assert.Equal(2, list.GetProperty("findings").GetArrayLength());

        var effective = McpTestHost.Parse(await tools.CallerIdEffectivePolicy("ben@contoso.com", Cancellation));
        Assert.Equal("direct", effective.GetProperty("source").GetString());

        foreach (var (kind, target, policy, rank) in SimulatedTenant.CallerIdChanges)
        {
            var plan = McpTestHost.Parse(await tools.AssignCallerIdPolicy(kind, target, policy, rank, cancellationToken: Cancellation));
            Assert.Equal("planned", plan.GetProperty("status").GetString());
            var applied = McpTestHost.Parse(await tools.AssignCallerIdPolicy(kind, target, policy, rank, plan.GetProperty("planId").GetString(), Cancellation));
            Assert.Equal("applied", applied.GetProperty("status").GetString());
            Assert.True(applied.GetProperty("shownByTenant").GetBoolean(), applied.ToString());
        }

        await SimulatedTenant.AssertExpectedCallerIdStateAsync(tenant, Cancellation);
        // Ben has no direct policy now and is in no group with one.
        Assert.Equal("global", McpTestHost.Parse(await tools.CallerIdEffectivePolicy(Ben, Cancellation)).GetProperty("source").GetString());
    }

    [Fact]
    public async Task Tools_RefuseAPlanWhenTheGroupAssignmentsChangedAfterIt()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.CallerIdTenant);
        using var host = new McpTestHost(powerShell: tenant).Connected();
        var tools = host.Tool<CallerIdTools>();

        var plan = McpTestHost.Parse(await tools.AssignCallerIdPolicy("group", "Sales", "Hotline", 1, cancellationToken: Cancellation));
        await tenant.ExecuteCommandWithDetailsAsync("$global:pdClidGroups[0].PolicyName = 'Anonym'", null, null, Cancellation);

        var stale = McpTestHost.Parse(await tools.AssignCallerIdPolicy("group", "Sales", "Hotline", 1, plan.GetProperty("planId").GetString(), Cancellation));
        Assert.Contains("changed", stale.GetProperty("error").GetString());
    }
}
