using System.ComponentModel;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp.Tools;

/// <summary>
/// Caller ID policies (CallingLineIdentity): what they show, which policy a user gets and why, and
/// the assignment of a policy to a user or a group. The desktop app has the same on its Caller ID
/// page; both use <see cref="CallerIdPolicies"/>.
/// </summary>
[McpServerToolType]
internal sealed class CallerIdTools
{
    private readonly TenantGateway _tenant;
    private readonly ChangeGate _changes;

    public CallerIdTools(TenantGateway tenant, ChangeGate changes)
    {
        _tenant = tenant;
        _changes = changes;
    }

    [McpServerTool(Name = "list_caller_id_policies", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Lists the caller ID policies (CallingLineIdentity) of the tenant: what each one shows on outgoing calls (Anonymous, the user's own number LineUri, or the number of a resource account), the resource account with its sign-in name and phone number, and the groups each policy is given to with their rank (1 wins over 2). " +
                 "findings names what makes calls show another number than meant: a resource account that is gone or has no phone number, the retired Service substitute, a group assignment of a policy that does not exist. " +
                 "Group names need the Microsoft Graph connection; without it only the group IDs are given. Read-only. Creating and changing policies is done in the Teams admin center.")]
    public Task<string> ListCallerIdPolicies(CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            var state = await ReadAsync(null, null, cancellationToken);
            return new
            {
                policies = state.Policies.Select(policy => PolicyView(policy, state)),
                groupAssignments = state.GroupAssignments.Select(AssignmentView),
                findings = CallerIdPolicies.Findings(state).Select(finding => new { code = finding.Code, policy = finding.Policy, message = finding.Message })
            };
        });

    [McpServerTool(Name = "caller_id_effective_policy", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Says which caller ID policy one user gets and why: a direct assignment wins; otherwise the group assignment with the best rank; otherwise the Global policy. Gives the policy, its source (direct, group with the group, global), what the policy shows on calls, the user's own number, and every group assignment that reaches the user. Read-only.")]
    public Task<string> CallerIdEffectivePolicy(
        [Description("The user's sign-in name or object ID.")] string user,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            var state = await ReadAsync(CallerIdPolicies.User, user, cancellationToken);
            var effective = CallerIdPolicies.Effective(state);
            var target = state.Target!;
            return new
            {
                user = new { id = target.Id, displayName = target.DisplayName, userPrincipalName = target.UserPrincipalName, number = target.Number },
                policy = effective.Policy,
                source = effective.Source,
                group = effective.GroupId.Length == 0 ? null : new { id = effective.GroupId, displayName = effective.GroupName },
                explanation = effective.Explanation,
                shows = effective.Details is null ? null : PolicyView(effective.Details, state),
                directPolicy = target.DirectPolicy.Length == 0 ? null : target.DirectPolicy,
                groupSources = target.GroupSources.Select(AssignmentView),
                findings = effective.Details is null ? null : CallerIdPolicies.PolicyFindings(effective.Details).Select(finding => new { code = finding.Code, message = finding.Message })
            };
        });

    [McpServerTool(Name = "assign_caller_id_policy", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("Gives a caller ID policy to one user or one group, or takes it away. CHANGES THE TENANT. " +
                 "For a user the policy is assigned directly (it wins over every group); policy empty or Global removes the direct assignment. " +
                 "For a group the policy is given at a rank (1 wins over 2 for a user in several groups; default: the group's rank now, or after the last one); policy empty removes the group assignment. Teams cannot change a group assignment, so a change removes it and adds the new one. " +
                 "Call it first without planId: it returns what the user or group has now, the steps, and warnings (a resource account without a number, the retired Service substitute), and changes nothing. " +
                 "Show the plan to the user, then call it again with the same arguments and the planId. A change after the plan refuses it. " +
                 "A group assignment reaches the members after up to several hours; caller_id_effective_policy shows when.")]
    public Task<string> AssignCallerIdPolicy(
        [Description("user or group.")] string targetKind,
        [Description("For a user: sign-in name or object ID. For a group: object ID or exact display name (a name needs the Microsoft Graph connection).")] string target,
        [Description("The policy name (as list_caller_id_policies gives it, without 'Tag:'). Empty removes the assignment.")] string? policy = null,
        [Description("For a group: the rank, 1 is the strongest.")] int? rank = null,
        [Description("The planId from the first call. Omit to get the plan.")] string? planId = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(() => AssignAsync(targetKind, target, policy, rank, planId, cancellationToken));

    private async Task<object> AssignAsync(string targetKind, string target, string? policy, int? rank, string? planId, CancellationToken cancellationToken)
    {
        var kind = (targetKind ?? string.Empty).Trim().ToLowerInvariant();
        var state = await ReadAsync(kind, target, cancellationToken);
        var plan = CallerIdPolicies.Assess(state, policy, rank);
        if (plan.Blockers.Count > 0)
        {
            throw new InvalidOperationException("Nothing was changed. " + string.Join(" ", plan.Blockers.Select(blocker => blocker.Message)));
        }

        var view = TargetView(state.Target!);
        var warnings = plan.Warnings.Count == 0 ? null : plan.Warnings.Select(warning => new { code = warning.Code, message = warning.Message }).ToList();
        if (plan.NoChange)
        {
            return new { success = true, applied = false, nothingToChange = true, message = "The tenant has this already. " + plan.Current, target = view, warnings };
        }

        var steps = plan.Steps.Select(step => new { action = step.Action, policy = step.Policy.Length == 0 ? null : step.Policy, rank = step.Rank == 0 ? (int?)null : step.Rank }).ToList();
        IReadOnlyList<CallerIdOutcome>? outcomes = null;
        var name = state.Target!.DisplayName.Length > 0 ? state.Target.DisplayName : state.Target.Input;
        var result = await _changes.PlanOrApplyAsync(
            new ChangeRequest(
                "AssignCallerIdPolicy",
                name,
                CallerIdPolicies.GetApplyCommand(plan),
                plan.Policy.Length == 0
                    ? $"Remove the caller ID policy of the {plan.TargetKind} '{name}'. {plan.Current}"
                    : $"Give the caller ID policy '{plan.Policy}' to the {plan.TargetKind} '{name}'{(plan.TargetKind == CallerIdPolicies.Group ? $" at rank {plan.Rank}" : string.Empty)}. {plan.Current}")
            {
                ApprovedState = CallerIdPolicies.ApprovedState(plan),
                IsSuccess = scriptResult =>
                {
                    outcomes = CallerIdPolicies.ParseOutcome(plan, string.IsNullOrEmpty(scriptResult.RawOutput) ? scriptResult.Value : scriptResult.RawOutput);
                    return outcomes.All(outcome => outcome.Done);
                }
            },
            planId,
            cancellationToken);

        result = McpJson.With(McpJson.With(McpJson.With(McpJson.With(result, "target", view), "current", plan.Current), "steps", steps), "warnings", warnings);
        if (outcomes is null)
        {
            return result;
        }

        result = McpJson.With(result, "stepResults", outcomes.Select(outcome => new
        {
            action = outcome.Step.Action,
            done = outcome.Done,
            message = outcome.Message,
            oldAssignmentRestored = outcome.Restored
        }));
        if (outcomes.Any(outcome => outcome.Restored == false))
        {
            result = McpJson.With(result, "groupHasNoPolicy", "The old group assignment was removed, the new one failed, and giving the old one back failed too: the group has no caller ID policy now. Tell the user.");
        }
        try
        {
            var after = await ReadAsync(kind, state.Target.Id, cancellationToken);
            var problem = CallerIdPolicies.NotAsWanted(plan, after);
            return problem is null
                ? McpJson.With(result, "shownByTenant", true)
                : McpJson.With(McpJson.With(result, "shownByTenant", false), "notShown", problem + " Teams can take a moment to show an assignment; read it again before you tell the user it failed.");
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            return McpJson.With(result, "notConfirmed", "The change was sent, but it could not be read again, so it is not confirmed: " + ex.Message);
        }
    }

    private async Task<CallerIdState> ReadAsync(string? kind, string? target, CancellationToken cancellationToken)
    {
        var read = await _tenant.ReadAsync(CallerIdPolicies.GetReadCommand(kind, target), "ReadCallerIdPolicies", cancellationToken);
        return CallerIdPolicies.Parse(string.IsNullOrEmpty(read.RawOutput) ? read.Value : read.RawOutput);
    }

    private static object TargetView(CallerIdTarget target) => new
    {
        kind = target.Kind,
        id = target.Id,
        displayName = target.DisplayName,
        userPrincipalName = target.UserPrincipalName.Length == 0 ? null : target.UserPrincipalName,
        directPolicy = target.Kind == CallerIdPolicies.User ? target.DirectPolicy : null
    };

    private static object PolicyView(CallerIdPolicy policy, CallerIdState state) => new
    {
        name = policy.Name,
        identity = policy.Identity,
        description = policy.Description.Length == 0 ? null : policy.Description,
        shows = policy.Substitute,
        resourceAccount = policy.ResourceAccountId.Length == 0 ? null : new
        {
            id = policy.ResourceAccountId,
            userPrincipalName = policy.ResourceAccountUpn,
            number = policy.ResourceAccountNumber,
            problem = policy.ResourceAccountProblem.Length == 0 ? null : policy.ResourceAccountProblem
        },
        serviceNumber = policy.ServiceNumber.Length == 0 ? null : policy.ServiceNumber,
        enableUserOverride = policy.EnableUserOverride,
        blockIncomingCallerId = policy.BlockIncomingCallerId,
        companyName = policy.CompanyName.Length == 0 ? null : policy.CompanyName,
        groups = state.GroupAssignments.Where(assignment => string.Equals(assignment.PolicyName, policy.Name, StringComparison.OrdinalIgnoreCase)).Select(AssignmentView)
    };

    private static object AssignmentView(CallerIdGroupAssignment assignment) => new
    {
        groupId = assignment.GroupId,
        groupName = assignment.GroupName.Length == 0 ? null : assignment.GroupName,
        policy = assignment.PolicyName,
        rank = assignment.Rank
    };
}
