using System.Text;
using System.Text.Json;

namespace PhoneDesk.Operations;

/// <summary>A caller ID policy (CallingLineIdentity) as Teams lists it, with the resource account it names.</summary>
public sealed record CallerIdPolicy
{
    /// <summary>"Global" or "Tag:Name".</summary>
    public string Identity { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    /// <summary>Anonymous, LineUri, Resource, or the retired Service.</summary>
    public string Substitute { get; init; } = string.Empty;

    public bool EnableUserOverride { get; init; }

    public bool BlockIncomingCallerId { get; init; }

    public string CompanyName { get; init; } = string.Empty;

    public string ServiceNumber { get; init; } = string.Empty;

    /// <summary>The object ID of the resource account whose number is shown, for the Resource substitute.</summary>
    public string ResourceAccountId { get; init; } = string.Empty;

    public string ResourceAccountUpn { get; init; } = string.Empty;

    public string ResourceAccountNumber { get; init; } = string.Empty;

    /// <summary>Why the resource account could not be read, or empty.</summary>
    public string ResourceAccountProblem { get; init; } = string.Empty;

    /// <summary>The name a grant takes: "Global", or the part after "Tag:".</summary>
    public string Name => CallerIdPolicies.ShortName(Identity);

    public bool IsGlobal => string.Equals(Name, CallerIdPolicies.GlobalName, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A caller ID policy given to a group, with its rank: rank 1 wins over rank 2 for a user in both groups.</summary>
public sealed record CallerIdGroupAssignment(string GroupId, string GroupName, string PolicyName, int Rank);

/// <summary>Something about a policy that makes calls show another number than meant.</summary>
public sealed record CallerIdFinding(string Code, string Policy, string Message);

/// <summary>A user or a group, as the read found it.</summary>
public sealed record CallerIdTarget
{
    /// <summary>"user" or "group".</summary>
    public string Kind { get; init; } = string.Empty;

    public string Input { get; init; } = string.Empty;

    public string Id { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public string UserPrincipalName { get; init; } = string.Empty;

    /// <summary>The user's own phone number (LineUri), or empty.</summary>
    public string Number { get; init; } = string.Empty;

    /// <summary>Why it was not found, or empty.</summary>
    public string Problem { get; init; } = string.Empty;

    /// <summary>For a user: the policy assigned to the user directly, or empty.</summary>
    public string DirectPolicy { get; init; } = string.Empty;

    /// <summary>For a user: the policy Teams applies. Empty means Global.</summary>
    public string EffectivePolicy { get; init; } = string.Empty;

    /// <summary>For a user: the group assignments that reach the user, with policy and group ID.</summary>
    public IReadOnlyList<CallerIdGroupAssignment> GroupSources { get; init; } = Array.Empty<CallerIdGroupAssignment>();

    public bool Found => Problem.Length == 0 && Guid.TryParse(Id, out _);
}

/// <summary>The caller ID policies of the tenant, their group assignments, and the user or group asked about.</summary>
public sealed class CallerIdState
{
    public IReadOnlyList<CallerIdPolicy> Policies { get; init; } = Array.Empty<CallerIdPolicy>();

    public IReadOnlyList<CallerIdGroupAssignment> GroupAssignments { get; init; } = Array.Empty<CallerIdGroupAssignment>();

    public CallerIdTarget? Target { get; init; }

    public CallerIdPolicy? Find(string? name)
    {
        var shortName = CallerIdPolicies.ShortName(name ?? string.Empty);
        return Policies.FirstOrDefault(policy => string.Equals(policy.Name, shortName, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Which policy a user gets, and from where.</summary>
public sealed record CallerIdEffective(string Policy, string Source, string GroupId, string GroupName, CallerIdPolicy? Details, string Explanation);

/// <summary>
/// One step of a change: a grant to a user, or a group assignment removed or made. An add that
/// follows a removal carries the old assignment, which the script gives back when the add fails.
/// </summary>
public sealed record CallerIdStep(string Action, string TargetId, string Policy, int Rank, string RestorePolicy = "", int RestoreRank = 0);

public sealed class CallerIdPlan
{
    public CallerIdState State { get; init; } = new();

    public string TargetKind { get; init; } = string.Empty;

    /// <summary>The policy wanted; empty removes the assignment.</summary>
    public string Policy { get; init; } = string.Empty;

    public int Rank { get; init; }

    public IReadOnlyList<CallerIdStep> Steps { get; init; } = Array.Empty<CallerIdStep>();

    public IReadOnlyList<HolidayBlocker> Blockers { get; init; } = Array.Empty<HolidayBlocker>();

    public IReadOnlyList<CallerIdFinding> Warnings { get; init; } = Array.Empty<CallerIdFinding>();

    /// <summary>What the tenant has now, in words.</summary>
    public string Current { get; init; } = string.Empty;

    public bool NoChange => Blockers.Count == 0 && Steps.Count == 0;

    public bool CanApply => Blockers.Count == 0 && Steps.Count > 0;
}

/// <summary>The result of a step. Restored: after a failed add, whether the old group assignment was given back (null when nothing was to restore).</summary>
public sealed record CallerIdOutcome(CallerIdStep Step, bool Done, string Message, bool? Restored = null);

/// <summary>
/// Caller ID policies (CallingLineIdentity), the same in both heads: read the policies with the
/// resource account each one shows and the group assignments, say which policy a user gets and
/// why, and give a policy to a user or a group (with its rank) or take it away. Creating and
/// changing the policies themselves stays in the Teams admin center.
/// </summary>
public static class CallerIdPolicies
{
    public const string GlobalName = "Global";
    public const string User = "user";
    public const string Group = "group";
    public const string GrantUser = "grantUser";
    public const string AddGroup = "addGroup";
    public const string RemoveGroup = "removeGroup";
    public const string ReadMarker = "PDCLID_JSON: ";
    public const string StepMarker = "PDCLID_STEP: ";

    /// <summary>The note that goes with every group assignment.</summary>
    public const string GroupDelayNote =
        "Teams gives a group assignment to the members of the group in the background: it can take several hours to reach every member, and a user with a direct assignment keeps that one.";

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static string ShortName(string identity)
    {
        var text = (identity ?? string.Empty).Trim();
        return text.StartsWith("Tag:", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
    }

    /// <summary>
    /// The read script. With a target it reads the user (by sign-in name or object ID) or the group
    /// (by object ID or exact name) too; for a user also the policy sources Teams reports.
    /// </summary>
    public static string GetReadCommand(string? targetKind = null, string? target = null)
    {
        var kind = (targetKind ?? string.Empty).Trim().ToLowerInvariant();
        var value = (target ?? string.Empty).Trim();
        if (kind.Length > 0 && kind is not (User or Group))
        {
            throw new ArgumentException("The target is a user or a group.");
        }

        if (kind.Length > 0 && value.Length == 0)
        {
            throw new ArgumentException(kind == User ? "Give the sign-in name or object ID of the user." : "Give the object ID or exact name of the group.");
        }

        if (kind == User)
        {
            value = PhoneNumbers.RequireIdentity(value);
        }

        var request = new { kind, target = value, isId = Guid.TryParse(value, out _) };
        return ReadTemplate.Replace("__REQUEST__", Encode(request), StringComparison.Ordinal);
    }

    public static CallerIdState Parse(string? output)
    {
        var lines = (output ?? string.Empty).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var json = lines.LastOrDefault(line => line.StartsWith(ReadMarker, StringComparison.Ordinal));
        if (json is null)
        {
            var error = lines.FirstOrDefault(line => line.StartsWith("ERROR:", StringComparison.Ordinal));
            throw new InvalidDataException(error is null ? "The caller ID policies could not be read." : error["ERROR:".Length..].Trim());
        }

        var raw = JsonSerializer.Deserialize<RawState>(json[ReadMarker.Length..], Options) ?? new RawState();
        var policies = (raw.Policies ?? new List<RawPolicy>()).Select(policy => new CallerIdPolicy
        {
            Identity = policy.Identity ?? string.Empty,
            Description = policy.Description ?? string.Empty,
            Substitute = policy.Substitute ?? string.Empty,
            EnableUserOverride = policy.EnableUserOverride,
            BlockIncomingCallerId = policy.BlockIncomingCallerId,
            CompanyName = policy.CompanyName ?? string.Empty,
            ServiceNumber = policy.ServiceNumber ?? string.Empty,
            ResourceAccountId = policy.ResourceAccountId ?? string.Empty,
            ResourceAccountUpn = policy.ResourceAccountUpn ?? string.Empty,
            ResourceAccountNumber = policy.ResourceAccountNumber ?? string.Empty,
            ResourceAccountProblem = policy.ResourceAccountProblem ?? string.Empty
        }).OrderBy(policy => policy.IsGlobal ? 0 : 1).ThenBy(policy => policy.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var groups = Assignments(raw.GroupAssignments);
        CallerIdTarget? target = null;
        if (raw.Target is { } item)
        {
            target = new CallerIdTarget
            {
                Kind = item.Kind ?? string.Empty,
                Input = item.Input ?? string.Empty,
                Id = item.Id ?? string.Empty,
                DisplayName = item.DisplayName ?? string.Empty,
                UserPrincipalName = item.UserPrincipalName ?? string.Empty,
                Number = item.Number ?? string.Empty,
                Problem = item.Problem ?? string.Empty,
                DirectPolicy = ShortName(item.DirectPolicy ?? string.Empty),
                EffectivePolicy = ShortName(item.EffectivePolicy ?? string.Empty),
                GroupSources = Assignments(item.GroupSources).Select(source => source with
                {
                    GroupName = source.GroupName.Length > 0 ? source.GroupName
                        : groups.FirstOrDefault(group => string.Equals(group.GroupId, source.GroupId, StringComparison.OrdinalIgnoreCase))?.GroupName ?? string.Empty,
                    Rank = source.Rank > 0 ? source.Rank
                        : groups.FirstOrDefault(group => string.Equals(group.GroupId, source.GroupId, StringComparison.OrdinalIgnoreCase))?.Rank ?? 0
                }).ToList()
            };
        }

        return new CallerIdState { Policies = policies, GroupAssignments = groups, Target = target };
    }

    /// <summary>
    /// What is wrong with the policies as they are: a resource account that is gone or has no
    /// number, the retired Service substitute, and group assignments of a policy that does not exist.
    /// </summary>
    public static IReadOnlyList<CallerIdFinding> Findings(CallerIdState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var findings = new List<CallerIdFinding>();
        foreach (var policy in state.Policies)
        {
            findings.AddRange(PolicyFindings(policy));
        }

        foreach (var assignment in state.GroupAssignments.Where(assignment => state.Find(assignment.PolicyName) is null))
        {
            findings.Add(new("policyMissing", assignment.PolicyName,
                $"The group {Label(assignment)} is given the policy '{assignment.PolicyName}', which does not exist."));
        }

        return findings;
    }

    public static IReadOnlyList<CallerIdFinding> PolicyFindings(CallerIdPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var findings = new List<CallerIdFinding>();
        if (string.Equals(policy.Substitute, "Service", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new("legacyServiceSubstitute", policy.Name,
                $"The policy '{policy.Name}' uses the retired Service substitute{(policy.ServiceNumber.Length > 0 ? $" ({policy.ServiceNumber})" : string.Empty)}. Teams supports Anonymous, LineUri and Resource: change it to Resource with a resource account that has the number."));
        }
        else if (string.Equals(policy.Substitute, "Resource", StringComparison.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(policy.ResourceAccountId, out _) || policy.ResourceAccountProblem.Length > 0)
            {
                findings.Add(new("resourceAccountMissing", policy.Name,
                    $"The policy '{policy.Name}' shows the number of a resource account, but {(policy.ResourceAccountId.Length == 0 ? "names none" : $"the account {policy.ResourceAccountId} could not be found")}. Calls show no number of the policy."));
            }
            else if (policy.ResourceAccountNumber.Length == 0)
            {
                findings.Add(new("resourceAccountWithoutNumber", policy.Name,
                    $"The policy '{policy.Name}' shows the number of the resource account {policy.ResourceAccountUpn}, which has no phone number."));
            }
        }

        return findings;
    }

    /// <summary>
    /// The policy a user gets: a direct assignment wins; otherwise the group assignment with the
    /// best rank (1 before 2); otherwise the Global policy. Teams reports the result; the source is
    /// taken from the assignments it lists.
    /// </summary>
    public static CallerIdEffective Effective(CallerIdState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var target = state.Target ?? throw new InvalidOperationException("No user was read.");
        if (!target.Found)
        {
            throw new InvalidOperationException($"No user '{target.Input}' was found: {target.Problem}");
        }

        var name = target.EffectivePolicy.Length > 0 ? target.EffectivePolicy : GlobalName;
        var details = state.Find(name);
        if (target.DirectPolicy.Length > 0)
        {
            return new(target.DirectPolicy, "direct", string.Empty, string.Empty, state.Find(target.DirectPolicy),
                $"The policy '{target.DirectPolicy}' is assigned to the user directly. A direct assignment wins over every group assignment.");
        }

        var group = target.GroupSources
            .Where(source => string.Equals(source.PolicyName, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(source => source.Rank <= 0 ? int.MaxValue : source.Rank)
            .FirstOrDefault();
        if (group is not null)
        {
            var others = target.GroupSources.Count - 1;
            return new(name, "group", group.GroupId, group.GroupName, details,
                $"The policy '{name}' comes from the group {Label(group)} (rank {group.Rank})." +
                (others > 0 ? $" The user is in {others} more group(s) with a caller ID policy; the best rank wins." : string.Empty));
        }

        return string.Equals(name, GlobalName, StringComparison.OrdinalIgnoreCase)
            ? new(GlobalName, "global", string.Empty, string.Empty, details,
                "No policy is assigned to the user directly or through a group, so the Global policy applies.")
            : new(name, "unknown", string.Empty, string.Empty, details,
                $"Teams applies the policy '{name}', but lists no direct or group assignment that gives it.");
    }

    /// <summary>
    /// Plans a grant. For a user: the policy is assigned directly, or the direct assignment taken
    /// away (policy empty or Global). For a group: the group gets the policy at a rank (default:
    /// its rank now, or after the last one), or loses it (policy empty). Teams has no command that
    /// changes a group assignment, so a change removes it and adds the new one.
    /// </summary>
    public static CallerIdPlan Assess(CallerIdState state, string? policyName, int? rank = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var target = state.Target ?? throw new InvalidOperationException("No user or group was read.");
        var blockers = new List<HolidayBlocker>();
        var warnings = new List<CallerIdFinding>();
        var steps = new List<CallerIdStep>();
        var wanted = ShortName(policyName ?? string.Empty);
        var policy = wanted.Length == 0 ? null : state.Find(wanted);
        if (!target.Found)
        {
            blockers.Add(new("targetNotFound", $"No {target.Kind} '{target.Input}' was found{(target.Problem.Length > 0 ? ": " + target.Problem : ".")}"));
        }

        if (wanted.Length > 0 && policy is null)
        {
            blockers.Add(new("policyNotFound", $"There is no caller ID policy '{wanted}'. Policies: {string.Join(", ", state.Policies.Select(item => item.Name))}."));
        }

        if (policy is not null)
        {
            warnings.AddRange(PolicyFindings(policy));
        }

        var current = string.Empty;
        var finalRank = 0;
        if (target.Kind == User)
        {
            if (policy is { IsGlobal: true })
            {
                wanted = string.Empty;
            }
            else if (policy is not null)
            {
                wanted = policy.Name;
            }

            current = target.DirectPolicy.Length > 0
                ? $"The user has the policy '{target.DirectPolicy}' directly."
                : $"The user has no direct assignment; Teams applies '{(target.EffectivePolicy.Length > 0 ? target.EffectivePolicy : GlobalName)}'.";
            if (rank is not null)
            {
                blockers.Add(new("rankForUser", "A rank is for a group assignment only."));
            }

            if (blockers.Count == 0 && !string.Equals(target.DirectPolicy, wanted, StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(new(GrantUser, Guid.Parse(target.Id).ToString("D"), wanted, 0));
                var group = target.GroupSources.OrderBy(source => source.Rank <= 0 ? int.MaxValue : source.Rank).FirstOrDefault();
                if (wanted.Length == 0 && group is not null)
                {
                    warnings.Add(new("groupPolicyApplies", group.PolicyName,
                        $"The user is in the group {Label(group)}, so Teams applies its policy '{group.PolicyName}' (rank {group.Rank}), not Global."));
                }
            }
        }
        else
        {
            var others = state.GroupAssignments.Where(assignment => !string.Equals(assignment.GroupId, target.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            var existing = state.GroupAssignments.FirstOrDefault(assignment => string.Equals(assignment.GroupId, target.Id, StringComparison.OrdinalIgnoreCase));
            current = existing is null
                ? "The group has no caller ID policy."
                : $"The group has the policy '{existing.PolicyName}' at rank {existing.Rank}.";
            if (policy is { IsGlobal: true })
            {
                blockers.Add(new("globalForGroup", "The Global policy cannot be given to a group: it is what applies when nothing else does. Leave the policy empty to remove the group assignment."));
            }

            if (wanted.Length == 0)
            {
                if (rank is not null)
                {
                    blockers.Add(new("rankForRemoval", "A rank is for an assignment, not for a removal."));
                }

                if (blockers.Count == 0 && existing is not null)
                {
                    steps.Add(new(RemoveGroup, Guid.Parse(target.Id).ToString("D"), string.Empty, 0));
                }
            }
            else
            {
                var highest = others.Count + 1;

                // Teams may number ranks with gaps; a default never goes past the last place.
                finalRank = rank ?? (existing is { Rank: > 0 } ? Math.Min(existing.Rank, highest) : highest);
                if (finalRank < 1 || finalRank > highest)
                {
                    blockers.Add(new("rank", $"The rank must be from 1 to {highest}: {others.Count} other group(s) have a caller ID policy."));
                }

                if (blockers.Count == 0 && policy is not null &&
                    !(existing is not null && string.Equals(existing.PolicyName, policy.Name, StringComparison.OrdinalIgnoreCase) && (rank is null || existing.Rank == finalRank)))
                {
                    var id = Guid.Parse(target.Id).ToString("D");
                    var restoreRank = existing is null ? 0 : existing.Rank > 0 ? Math.Min(existing.Rank, highest) : highest;
                    if (existing is not null)
                    {
                        // Teams cannot change a group assignment: the old one is removed first. Until the new
                        // one reaches the members they fall back to another group or Global.
                        steps.Add(new(RemoveGroup, id, string.Empty, 0));
                        warnings.Add(new("groupGap", existing.PolicyName,
                            $"Teams cannot change a group assignment, so '{existing.PolicyName}' is removed and the new one added. Until the new one reaches the members, they get the policy of another group or Global. When the add fails, the script gives the group '{existing.PolicyName}' at rank {restoreRank} back."));
                    }

                    steps.Add(new(AddGroup, id, policy.Name, finalRank, existing?.PolicyName ?? string.Empty, restoreRank));
                    wanted = policy.Name;
                }
            }

            if (steps.Count > 0)
            {
                warnings.Add(new("groupDelay", wanted, GroupDelayNote));
            }
        }

        return new CallerIdPlan
        {
            State = state,
            TargetKind = target.Kind,
            Policy = wanted,
            Rank = finalRank,
            Steps = steps,
            Blockers = blockers,
            Warnings = warnings,
            Current = current
        };
    }

    /// <summary>The text an approval is bound to: the target, what it has now, the policy, its resource account, and the steps.</summary>
    public static string ApprovedState(CallerIdPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var target = plan.State.Target;
        var policy = plan.Policy.Length == 0 ? null : plan.State.Find(plan.Policy);
        return string.Join("\n",
            plan.TargetKind + "|" + target?.Id + "|" + target?.DirectPolicy,
            string.Join(";", plan.State.GroupAssignments.OrderBy(item => item.GroupId, StringComparer.OrdinalIgnoreCase).Select(item => $"{item.GroupId.ToLowerInvariant()}={item.PolicyName}@{item.Rank}")),
            policy is null ? "-" : $"{policy.Identity}|{policy.Substitute}|{policy.ResourceAccountId}|{policy.ResourceAccountNumber}",
            string.Join(";", plan.Steps.Select(step => $"{step.Action}:{step.TargetId}:{step.Policy}:{step.Rank}")));
    }

    public static string GetApplyCommand(CallerIdPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanApply)
        {
            throw new InvalidOperationException("There is nothing to change, or the change is blocked.");
        }

        var request = new
        {
            steps = plan.Steps.Select(step => new { action = step.Action, id = step.TargetId, policy = step.Policy, rank = step.Rank, restorePolicy = step.RestorePolicy, restoreRank = step.RestoreRank }).ToArray()
        };
        return ApplyTemplate.Replace("__REQUEST__", Encode(request), StringComparison.Ordinal);
    }

    public static IReadOnlyList<CallerIdOutcome> ParseOutcome(CallerIdPlan plan, string? output)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var results = new Dictionary<int, (bool Done, string Message)>();
        var restored = new Dictionary<int, bool>();
        int? current = null;
        foreach (var line in (output ?? string.Empty).Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith(StepMarker, StringComparison.Ordinal))
            {
                current = int.TryParse(line[StepMarker.Length..].Trim(), out var index) ? index : null;
                continue;
            }

            if (current is { } restoreStep && line.StartsWith("RESTORE", StringComparison.Ordinal))
            {
                restored[restoreStep] = line.StartsWith("RESTORED", StringComparison.Ordinal);
                continue;
            }

            if (current is not { } step || results.ContainsKey(step))
            {
                continue;
            }

            if (line.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
            {
                results[step] = (false, line);
            }
            else if (line.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                results[step] = (true, line["SUCCESS:".Length..].Trim());
            }
        }

        return plan.Steps.Select((step, index) => results.TryGetValue(index, out var result)
                ? new CallerIdOutcome(step, result.Done, result.Message, restored.TryGetValue(index, out var back) ? back : null)
                : new CallerIdOutcome(step, false, index > 0 && results.TryGetValue(index - 1, out var before) && !before.Done
                    ? "Not run, because the step before it failed."
                    : "The script did not report a result for this step."))
            .ToList();
    }

    /// <summary>Null when a new read shows what was planned; otherwise what it shows instead.</summary>
    public static string? NotAsWanted(CallerIdPlan plan, CallerIdState after)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(after);
        var id = plan.State.Target?.Id ?? string.Empty;
        if (plan.TargetKind == User)
        {
            var direct = after.Target?.DirectPolicy ?? string.Empty;
            return string.Equals(direct, plan.Policy, StringComparison.OrdinalIgnoreCase)
                ? null
                : direct.Length == 0 ? "The user shows no direct assignment yet." : $"The user shows the policy '{direct}' directly.";
        }

        var assignment = after.GroupAssignments.FirstOrDefault(item => string.Equals(item.GroupId, id, StringComparison.OrdinalIgnoreCase));
        if (plan.Policy.Length == 0)
        {
            return assignment is null ? null : $"The group still has the policy '{assignment.PolicyName}'.";
        }

        return assignment is not null && string.Equals(assignment.PolicyName, plan.Policy, StringComparison.OrdinalIgnoreCase) && (plan.Rank <= 0 || assignment.Rank == plan.Rank)
            ? null
            : assignment is null ? "The group shows no caller ID policy." : $"The group shows the policy '{assignment.PolicyName}' at rank {assignment.Rank}.";
    }

    private static string Label(CallerIdGroupAssignment assignment)
        => assignment.GroupName.Length > 0 ? $"'{assignment.GroupName}' ({assignment.GroupId})" : assignment.GroupId;

    private static List<CallerIdGroupAssignment> Assignments(List<RawAssignment>? raw)
        => (raw ?? new List<RawAssignment>())
            .Select(item => new CallerIdGroupAssignment(item.GroupId ?? string.Empty, item.GroupName ?? string.Empty, ShortName(item.PolicyName ?? string.Empty), item.Rank))
            .OrderBy(item => item.Rank <= 0 ? int.MaxValue : item.Rank)
            .ToList();

    private static string Encode(object value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));

    private sealed class RawState
    {
        public List<RawPolicy>? Policies { get; init; }

        public List<RawAssignment>? GroupAssignments { get; init; }

        public RawTarget? Target { get; init; }
    }

    private sealed class RawPolicy
    {
        public string? Identity { get; init; }

        public string? Description { get; init; }

        public string? Substitute { get; init; }

        public bool EnableUserOverride { get; init; }

        public bool BlockIncomingCallerId { get; init; }

        public string? CompanyName { get; init; }

        public string? ServiceNumber { get; init; }

        public string? ResourceAccountId { get; init; }

        public string? ResourceAccountUpn { get; init; }

        public string? ResourceAccountNumber { get; init; }

        public string? ResourceAccountProblem { get; init; }
    }

    private sealed class RawAssignment
    {
        public string? GroupId { get; init; }

        public string? GroupName { get; init; }

        public string? PolicyName { get; init; }

        public int Rank { get; init; }
    }

    private sealed class RawTarget
    {
        public string? Kind { get; init; }

        public string? Input { get; init; }

        public string? Id { get; init; }

        public string? DisplayName { get; init; }

        public string? UserPrincipalName { get; init; }

        public string? Number { get; init; }

        public string? Problem { get; init; }

        public string? DirectPolicy { get; init; }

        public string? EffectivePolicy { get; init; }

        public List<RawAssignment>? GroupSources { get; init; }
    }

    private const string ReadTemplate = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdGroupNames = @{}
            $pdGroupName = {
                param($Id)
                if (-not $Id) { return '' }
                if (-not $pdGroupNames.ContainsKey($Id)) {
                    $pdGroupNames[$Id] = try { [string](Get-MgGroup -GroupId $Id -Property Id, DisplayName -ErrorAction Stop).DisplayName } catch { '' }
                }
                $pdGroupNames[$Id]
            }
            $pdRank = { param($Item) if ($null -ne $Item.Rank) { [int]$Item.Rank } elseif ($null -ne $Item.Priority) { [int]$Item.Priority } else { 0 } }
            $pdPolicies = @(Get-CsCallingLineIdentity -ErrorAction Stop | Where-Object { $_ } | ForEach-Object {
                $pdPolicy = $_
                $pdAccountId = [string]$pdPolicy.ResourceAccount
                $pdUpn = ''; $pdNumber = ''; $pdProblem = ''
                if ($pdAccountId) {
                    try {
                        $pdAccount = Get-CsOnlineUser -Identity $pdAccountId -ErrorAction Stop
                        $pdUpn = [string]$pdAccount.UserPrincipalName
                        $pdNumber = [string]$pdAccount.LineUri
                    }
                    catch { $pdProblem = "$_" }
                }
                [ordered]@{
                    identity = [string]$pdPolicy.Identity
                    description = [string]$pdPolicy.Description
                    substitute = [string]$pdPolicy.CallingIDSubstitute
                    enableUserOverride = [bool]$pdPolicy.EnableUserOverride
                    blockIncomingCallerId = [bool]$pdPolicy.BlockIncomingPstnCallerID
                    companyName = [string]$pdPolicy.CompanyName
                    serviceNumber = [string]$pdPolicy.ServiceNumber
                    resourceAccountId = $pdAccountId
                    resourceAccountUpn = $pdUpn
                    resourceAccountNumber = $pdNumber
                    resourceAccountProblem = $pdProblem
                }
            })
            $pdAssignments = @(Get-CsGroupPolicyAssignment -PolicyType CallingLineIdentity -ErrorAction Stop | Where-Object { $_ } | ForEach-Object {
                [ordered]@{ groupId = [string]$_.GroupId; groupName = (& $pdGroupName ([string]$_.GroupId)); policyName = [string]$_.PolicyName; rank = (& $pdRank $_) }
            })
            $pdTarget = $null
            $pdValue = [string]$pdRequest.target
            if ($pdRequest.kind -eq 'user') {
                $pdTarget = [ordered]@{ kind = 'user'; input = $pdValue; id = ''; displayName = ''; userPrincipalName = ''; number = ''; problem = ''; directPolicy = ''; effectivePolicy = ''; groupSources = @() }
                try {
                    $pdUser = Get-CsOnlineUser -Identity $pdValue -ErrorAction Stop
                    $pdTarget.id = [string]$pdUser.Identity
                    $pdTarget.displayName = [string]$pdUser.DisplayName
                    $pdTarget.userPrincipalName = [string]$pdUser.UserPrincipalName
                    $pdTarget.number = [string]$pdUser.LineUri
                    $pdAssigned = @(Get-CsUserPolicyAssignment -Identity $pdValue -PolicyType CallingLineIdentity -ErrorAction Stop | Where-Object { $_ })
                    if ($pdAssigned.Count -gt 0) {
                        $pdTarget.effectivePolicy = [string]$pdAssigned[0].PolicyName
                        $pdSources = @($pdAssigned[0].PolicySource | Where-Object { $_ })
                        $pdTarget.directPolicy = [string](@($pdSources | Where-Object { [string]$_.AssignmentType -eq 'Direct' } | Select-Object -First 1).PolicyName)
                        $pdTarget.groupSources = @($pdSources | Where-Object { [string]$_.AssignmentType -eq 'Group' } | ForEach-Object {
                            [ordered]@{ groupId = [string]$_.Reference; groupName = (& $pdGroupName ([string]$_.Reference)); policyName = [string]$_.PolicyName; rank = (& $pdRank $_) }
                        })
                    }
                }
                catch { $pdTarget.problem = "$_" }
            }
            elseif ($pdRequest.kind -eq 'group') {
                $pdTarget = [ordered]@{ kind = 'group'; input = $pdValue; id = ''; displayName = ''; userPrincipalName = ''; number = ''; problem = ''; directPolicy = ''; effectivePolicy = ''; groupSources = @() }
                try {
                    if ($pdRequest.isId) { $pdFound = @(Get-MgGroup -GroupId $pdValue -Property Id, DisplayName -ErrorAction Stop) }
                    else {
                        $pdEscaped = $pdValue.Replace("'", "''")
                        $pdFound = @(Get-MgGroup -Filter "displayName eq '$pdEscaped'" -All -Property Id, DisplayName -ErrorAction Stop | Where-Object { $_ -and $_.DisplayName -eq $pdValue })
                    }
                    if ($pdFound.Count -eq 0) { throw "No group '$pdValue' was found." }
                    if ($pdFound.Count -gt 1) { throw "$($pdFound.Count) groups are named '$pdValue'. Give the object ID of the one you mean." }
                    $pdTarget.id = [string]$pdFound[0].Id
                    $pdTarget.displayName = [string]$pdFound[0].DisplayName
                }
                catch { $pdTarget.problem = "$_" }
            }
            $pdDocument = [ordered]@{ policies = $pdPolicies; groupAssignments = $pdAssignments; target = $pdTarget }
            Write-Host ("PDCLID_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Caller ID policies read"
        }
        catch {
            Write-Host "ERROR: $_"
        }
        """;

    private const string ApplyTemplate = """
        $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
        $pdIndex = 0
        foreach ($pdStep in @($pdRequest.steps)) {
            Write-Host "PDCLID_STEP: $pdIndex"
            $pdIndex++
            $pdId = [string]$pdStep.id
            $pdPolicy = [string]$pdStep.policy
            try {
                switch ([string]$pdStep.action) {
                    'grantUser' {
                        if ($pdPolicy) { Grant-CsCallingLineIdentity -Identity $pdId -PolicyName $pdPolicy -ErrorAction Stop | Out-Null; Write-Host "SUCCESS: policy '$pdPolicy' assigned" }
                        else { Grant-CsCallingLineIdentity -Identity $pdId -PolicyName $null -ErrorAction Stop | Out-Null; Write-Host 'SUCCESS: direct assignment removed' }
                    }
                    'removeGroup' {
                        Remove-CsGroupPolicyAssignment -GroupId $pdId -PolicyType CallingLineIdentity -ErrorAction Stop | Out-Null
                        Write-Host 'SUCCESS: group assignment removed'
                    }
                    'addGroup' {
                        try {
                            New-CsGroupPolicyAssignment -GroupId $pdId -PolicyType CallingLineIdentity -PolicyName $pdPolicy -Rank ([int]$pdStep.rank) -ErrorAction Stop | Out-Null
                            Write-Host "SUCCESS: policy '$pdPolicy' given to the group at rank $([int]$pdStep.rank)"
                        }
                        catch {
                            $pdError = "$_"
                            $pdBack = [string]$pdStep.restorePolicy
                            if ($pdBack) {
                                try {
                                    New-CsGroupPolicyAssignment -GroupId $pdId -PolicyType CallingLineIdentity -PolicyName $pdBack -Rank ([int]$pdStep.restoreRank) -ErrorAction Stop | Out-Null
                                    Write-Host "RESTORED: the group has '$pdBack' at rank $([int]$pdStep.restoreRank) again"
                                }
                                catch { Write-Host "RESTORE FAILED: $_" }
                            }
                            throw $pdError
                        }
                    }
                    default { throw "Unknown step $([string]$pdStep.action)." }
                }
            }
            catch {
                Write-Host "ERROR: $_"
                break
            }
        }
        """;
}
