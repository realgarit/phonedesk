using System.ComponentModel;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp.Tools;

/// <summary>
/// Members of a group, through Microsoft Graph. The desktop app has the same in the Members dialog
/// of its M365 Groups page; both use <see cref="GroupMembers"/>.
/// </summary>
[McpServerToolType]
internal sealed class GroupMemberTools
{
    private const string GroupDescription = "The object ID of the group, or its exact display name. A name that several groups have is refused; use the ID then (list_m365_groups, or the agentGroups of get_call_queue_settings).";

    private readonly TenantGateway _tenant;
    private readonly ChangeGate _changes;

    public GroupMemberTools(TenantGateway tenant, ChangeGate changes)
    {
        _tenant = tenant;
        _changes = changes;
    }

    [McpServerTool(Name = "list_group_members", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Lists the members of one group (Microsoft 365 group, security group, distribution list) with object ID, display name, sign-in name and type, and says what kind of group it is and whether change_group_members can change it (a dynamic, on-premises synchronized, mail-enabled security, distribution or role-assignable group cannot be changed through Microsoft Graph; the reason is given). Needs the Microsoft Graph connection. Read-only.")]
    public Task<string> ListGroupMembers(
        [Description(GroupDescription)] string group,
        [Description("Only members whose name, sign-in name or ID contains this text.")] string? search = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            var state = await ReadAsync(group, null, cancellationToken);
            var members = state.Members.Where(member => string.IsNullOrWhiteSpace(search)
                || member.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || member.UserPrincipalName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || member.Id.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            return new
            {
                group = GroupView(state),
                memberCount = state.Members.Count,
                members = members.Select(member => new { id = member.Id, displayName = member.DisplayName, userPrincipalName = member.UserPrincipalName, type = member.Type })
            };
        });

    [McpServerTool(Name = "change_group_members", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("Adds users to a group and removes members from it, through Microsoft Graph. CHANGES THE TENANT. " +
                 "Call it first without planId: it reads the group and looks up every sign-in name, returns each member that would be added or removed, and what is skipped with the reason (not found, a member already, not a member), and changes nothing. " +
                 "Show the plan to the user, then call it again with the same arguments and the planId. A group that changed after the plan refuses it. " +
                 "Each member is changed on its own; the result says for each one whether it was done and whether a new read of the group shows it. " +
                 "A dynamic, on-premises synchronized, mail-enabled security, distribution or role-assignable group is refused with the reason. " +
                 "A call queue whose agents come from the group follows the change after some minutes.")]
    public Task<string> ChangeGroupMembers(
        [Description(GroupDescription)] string group,
        [Description("Sign-in names or object IDs of users to add.")] string[]? add = null,
        [Description("Sign-in names or object IDs of members to remove.")] string[]? remove = null,
        [Description("The planId from the first call. Omit to get the plan.")] string? planId = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(() => ChangeAsync(group, add ?? Array.Empty<string>(), remove ?? Array.Empty<string>(), planId, cancellationToken));

    private async Task<object> ChangeAsync(string group, string[] add, string[] remove, string? planId, CancellationToken cancellationToken)
    {
        if (add.Length == 0 && remove.Length == 0)
        {
            throw new ArgumentException("Give at least one user to add or one member to remove.");
        }

        var state = await ReadAsync(group, add, cancellationToken);
        var plan = GroupMembers.Assess(state, add, remove);
        if (plan.Blockers.Count > 0)
        {
            throw new InvalidOperationException("Nothing was changed. " + string.Join(" ", plan.Blockers.Select(blocker => blocker.Message)));
        }

        var planned = plan.Changes.Select(change => new { action = change.Action, id = change.Id, displayName = change.DisplayName, userPrincipalName = change.UserPrincipalName }).ToList();
        var skipped = plan.Skipped.Count == 0 ? null : plan.Skipped.Select(skip => new { input = skip.Input, reason = skip.Reason }).ToList();
        if (plan.Changes.Count == 0)
        {
            return new { success = true, applied = false, nothingToChange = true, message = "The group already holds what was asked.", group = GroupView(state), skipped };
        }

        IReadOnlyList<GroupMemberOutcome>? outcomes = null;
        var result = await _changes.PlanOrApplyAsync(
            new ChangeRequest(
                "ChangeGroupMembers",
                state.DisplayName,
                GroupMembers.GetApplyCommand(plan),
                $"Change the members of '{state.DisplayName}': " +
                string.Join("; ", plan.Changes.Select(change => $"{change.Action} {Show(change)}")) + ".")
            {
                ApprovedState = GroupMembers.ApprovedState(plan),
                IsSuccess = scriptResult =>
                {
                    outcomes = GroupMembers.ParseOutcome(plan, string.IsNullOrEmpty(scriptResult.RawOutput) ? scriptResult.Value : scriptResult.RawOutput);
                    return outcomes.All(outcome => outcome.Done);
                }
            },
            planId,
            cancellationToken);

        result = McpJson.With(McpJson.With(McpJson.With(result, "changes", planned), "skipped", skipped), "note", GroupMembers.AgentGroupNote);
        if (outcomes is null)
        {
            return result;
        }

        GroupMembersState? after = null;
        string? readProblem = null;
        try
        {
            after = await ReadAsync(state.Id, null, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            readProblem = ex.Message;
        }

        var open = after is null ? null : GroupMembers.NotAsWanted(plan, after).Select(change => change.Action + "|" + change.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        result = McpJson.With(result, "members", outcomes.Select(outcome => new
        {
            action = outcome.Change.Action,
            id = outcome.Change.Id,
            userPrincipalName = outcome.Change.UserPrincipalName,
            done = outcome.Done,
            shownByTenant = open is null ? (bool?)null : !open.Contains(outcome.Change.Action + "|" + outcome.Change.Id),
            message = outcome.Message
        }));
        return readProblem is null
            ? McpJson.With(result, "memberCountNow", after!.Members.Count)
            : McpJson.With(result, "notConfirmed", "The change was sent, but the group could not be read again, so no member is confirmed: " + readProblem + " Read the members again before you tell the user the result.");
    }

    private async Task<GroupMembersState> ReadAsync(string group, IEnumerable<string>? lookUp, CancellationToken cancellationToken)
    {
        var read = await _tenant.ReadAsync(GroupMembers.GetReadCommand(group, lookUp), "ReadGroupMembers", cancellationToken);
        return GroupMembers.Parse(string.IsNullOrEmpty(read.RawOutput) ? read.Value : read.RawOutput);
    }

    private static string Show(GroupMemberChange change)
        => change.UserPrincipalName.Length > 0 ? change.UserPrincipalName : change.DisplayName.Length > 0 ? change.DisplayName : change.Id;

    private static object GroupView(GroupMembersState state) => new
    {
        id = state.Id,
        displayName = state.DisplayName,
        kind = state.Kind,
        canChangeMembers = state.CannotChangeReason is null,
        cannotChangeReason = state.CannotChangeReason
    };
}
