using System.Management.Automation.Language;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.TestShared;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// Members of a group through Microsoft Graph. The read and save scripts run in a real PowerShell
/// engine against stand-ins that keep the members, so a save is checked by a new read.
/// </summary>
public sealed class GroupMembersTests
{
    private const string Anna = "eeeeeeee-1111-2222-3333-444444444444";
    private const string Ben = "22222222-bbbb-0000-0000-000000000002";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Run(params string[] scripts) => McpHolidayCallHandlingTests.RunPowerShell(scripts.Prepend(SimulatedTenant.GroupTenant).ToArray());

    [Fact]
    public void Plan_AddsOnlyNewUsersRemovesOnlyMembersAndSaysWhyItSkipsTheRest()
    {
        var add = new[] { "ben@contoso.com", "anna@contoso.com", "nobody@contoso.com" };
        var remove = new[] { "carla@contoso.com", "ben@example.org" };
        var state = GroupMembers.Parse(Run(GroupMembers.GetReadCommand(SimulatedTenant.GroupName, add)));
        Assert.Equal(SimulatedTenant.GroupId, state.Id);
        Assert.Equal("Microsoft 365 group", state.Kind);
        Assert.Null(state.CannotChangeReason);
        Assert.Equal(new[] { "anna@contoso.com", "carla@contoso.com" }, state.Members.Select(member => member.UserPrincipalName));
        Assert.Equal("user", state.Members[0].Type);

        var plan = GroupMembers.Assess(state, add, remove);
        Assert.Empty(plan.Blockers);
        Assert.Equal(new[] { "add|" + Ben, "remove|33333333-cccc-0000-0000-000000000003" }, plan.Changes.Select(change => change.Action + "|" + change.Id));
        Assert.Contains(plan.Skipped, skip => skip.Input == "anna@contoso.com" && skip.Reason.Contains("member already", StringComparison.Ordinal));
        Assert.Contains(plan.Skipped, skip => skip.Input == "nobody@contoso.com" && skip.Reason.Contains("does not exist", StringComparison.Ordinal));
        Assert.Contains(plan.Skipped, skip => skip.Input == "ben@example.org" && skip.Reason.Contains("not a member", StringComparison.Ordinal));

        var script = GroupMembers.GetApplyCommand(plan);
        Parser.ParseInput(script, out _, out var errors);
        Assert.Empty(errors);
        // The IDs travel inside the Base64 text only.
        Assert.DoesNotContain(Ben, script);

        var output = Run(script, GroupMembers.GetReadCommand(SimulatedTenant.GroupId));
        Assert.All(GroupMembers.ParseOutcome(plan, output), outcome => Assert.True(outcome.Done, outcome.Message));
        var after = GroupMembers.Parse(output);
        Assert.Equal(new[] { "anna@contoso.com", "ben@contoso.com" }, after.Members.Select(member => member.UserPrincipalName));
        Assert.Empty(GroupMembers.NotAsWanted(plan, after));
    }

    [Fact]
    public void Save_CountsAMemberThatIsThereAlreadyAsAddedAndReportsEachFailure()
    {
        var state = GroupMembers.Parse(Run(GroupMembers.GetReadCommand(SimulatedTenant.GroupId, new[] { "ben@contoso.com" })));
        var plan = GroupMembers.Assess(state, new[] { "ben@contoso.com" }, new[] { "anna@contoso.com" });

        // Someone added Ben and removed Anna in between.
        var output = Run(
            $"$global:pdFakeMembers.Add('{Ben}'); $global:pdFakeMembers.Remove('{Anna}') | Out-Null",
            GroupMembers.GetApplyCommand(plan));
        var outcomes = GroupMembers.ParseOutcome(plan, output).ToDictionary(outcome => outcome.Change.Action);
        Assert.True(outcomes[GroupMembers.Add].Done);
        Assert.Contains("already", outcomes[GroupMembers.Add].Message);
        Assert.False(outcomes[GroupMembers.Remove].Done);
        Assert.Contains("does not exist", outcomes[GroupMembers.Remove].Message);
    }

    [Theory]
    [InlineData("@('DynamicMembership', 'Unified')", "$true", "$false", "$null", "dynamic membership")]
    [InlineData("@()", "$true", "$false", "$null", "distribution list")]
    [InlineData("@()", "$true", "$true", "$null", "mail-enabled security group")]
    [InlineData("@('Unified')", "$true", "$false", "$true", "on-premises")]
    public void Plan_RefusesAGroupGraphCannotChange(string types, string mail, string security, string synced, string reason)
    {
        var state = GroupMembers.Parse(Run(
            $"$global:pdFakeGroup.GroupTypes = {types}; $global:pdFakeGroup.MailEnabled = {mail}; $global:pdFakeGroup.SecurityEnabled = {security}; $global:pdFakeGroup.OnPremisesSyncEnabled = {synced}",
            GroupMembers.GetReadCommand(SimulatedTenant.GroupId, new[] { "ben@contoso.com" })));

        var plan = GroupMembers.Assess(state, new[] { "ben@contoso.com" }, null);
        Assert.Contains(reason, Assert.Single(plan.Blockers).Message);
        Assert.False(plan.CanApply);
    }

    [Fact]
    public void Plan_RefusesARoleAssignableGroup()
    {
        var state = GroupMembers.Parse(Run(
            "$global:pdFakeGroup | Add-Member -NotePropertyName IsAssignableToRole -NotePropertyValue $true -Force",
            GroupMembers.GetReadCommand(SimulatedTenant.GroupId, new[] { "ben@contoso.com" })));
        Assert.Equal("roleAssignable", state.CannotChangeCode);
        Assert.False(GroupMembers.Assess(state, new[] { "ben@contoso.com" }, null).CanApply);
    }

    [Fact]
    public void Plan_DoesNotRemoveAUserThatIsAlsoGivenToAdd()
    {
        var state = GroupMembers.Parse(Run(GroupMembers.GetReadCommand(SimulatedTenant.GroupId, new[] { "anna@contoso.com" })));
        var plan = GroupMembers.Assess(state, new[] { " anna@contoso.com " }, new[] { "anna@contoso.com" });
        Assert.Empty(plan.Changes);
    }

    [Fact]
    public void Plan_FindsAGuestBySignInName()
    {
        const string Guest = "gast_fabrikam.com#EXT#@contoso.onmicrosoft.com";
        var state = GroupMembers.Parse(Run(GroupMembers.GetReadCommand(SimulatedTenant.GroupId, new[] { Guest })));
        var plan = GroupMembers.Assess(state, new[] { Guest }, Array.Empty<string>());
        Assert.Equal("add|44444444-dddd-0000-0000-000000000004", Assert.Single(plan.Changes).Action + "|" + plan.Changes[0].Id);
    }

    [Fact]
    public void Read_FindsANameWithAnApostropheAndRefusesAnUnknownOne()
    {
        Assert.Equal("O'Brien Team", GroupMembers.Parse(Run(GroupMembers.GetReadCommand("O'Brien Team"))).DisplayName);
        Assert.Contains("No group", Assert.Throws<InvalidDataException>(() => GroupMembers.Parse(Run(GroupMembers.GetReadCommand("Nobody's Group")))).Message);
    }

    [Fact]
    public async Task Tools_PlanRunAndReadAgain_AsTheDesktopDialogDoes()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.GroupTenant);
        using var host = new McpTestHost(powerShell: tenant).Connected();
        var tools = host.Tool<GroupMemberTools>();

        var list = McpTestHost.Parse(await tools.ListGroupMembers(SimulatedTenant.GroupName, cancellationToken: Cancellation));
        Assert.Equal(2, list.GetProperty("memberCount").GetInt32());
        Assert.True(list.GetProperty("group").GetProperty("canChangeMembers").GetBoolean());

        var add = SimulatedTenant.GroupAdd.ToArray();
        var remove = SimulatedTenant.GroupRemove.ToArray();
        var plan = McpTestHost.Parse(await tools.ChangeGroupMembers(SimulatedTenant.GroupName, add, remove, cancellationToken: Cancellation));
        Assert.Equal("planned", plan.GetProperty("status").GetString());
        Assert.Equal(2, plan.GetProperty("changes").GetArrayLength());
        Assert.Equal("nobody@contoso.com", Assert.Single(plan.GetProperty("skipped").EnumerateArray()).GetProperty("input").GetString());

        var applied = McpTestHost.Parse(await tools.ChangeGroupMembers(SimulatedTenant.GroupName, add, remove, plan.GetProperty("planId").GetString(), Cancellation));
        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.All(applied.GetProperty("members").EnumerateArray(), member =>
        {
            Assert.True(member.GetProperty("done").GetBoolean());
            Assert.True(member.GetProperty("shownByTenant").GetBoolean());
        });

        await SimulatedTenant.AssertExpectedGroupStateAsync(tenant, Cancellation);

        // The same call again has nothing to do.
        Assert.True(McpTestHost.Parse(await tools.ChangeGroupMembers(SimulatedTenant.GroupName, add, remove, cancellationToken: Cancellation)).GetProperty("nothingToChange").GetBoolean());
    }

    [Fact]
    public async Task Tools_RefuseAPlanWhenTheMembersChangedAfterIt()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.GroupTenant);
        using var host = new McpTestHost(powerShell: tenant).Connected();
        var tools = host.Tool<GroupMemberTools>();
        var add = new[] { "ben@contoso.com" };

        var plan = McpTestHost.Parse(await tools.ChangeGroupMembers(SimulatedTenant.GroupId, add, cancellationToken: Cancellation));
        await tenant.ExecuteCommandWithDetailsAsync("$global:pdFakeMembers.Remove('33333333-cccc-0000-0000-000000000003') | Out-Null", null, null, Cancellation);

        var stale = McpTestHost.Parse(await tools.ChangeGroupMembers(SimulatedTenant.GroupId, add, planId: plan.GetProperty("planId").GetString(), cancellationToken: Cancellation));
        Assert.Contains("changed", stale.GetProperty("error").GetString());
    }
}
