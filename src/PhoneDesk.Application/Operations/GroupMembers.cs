using System.Text;
using System.Text.Json;

namespace PhoneDesk.Operations;

/// <summary>One member of a group as Microsoft Graph lists it.</summary>
public sealed record GroupMember(string Id, string DisplayName, string UserPrincipalName, string Type);

/// <summary>A sign-in name or object ID given to be added, with the user Graph found for it, or why none.</summary>
public sealed record GroupIdentity(string Input, string Id, string DisplayName, string UserPrincipalName, string Problem)
{
    public bool Found => Problem.Length == 0 && Guid.TryParse(Id, out _);
}

/// <summary>A group, its members and the identities that were looked up, read from the tenant.</summary>
public sealed class GroupMembersState
{
    public string Id { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public IReadOnlyList<string> GroupTypes { get; init; } = Array.Empty<string>();

    public bool MailEnabled { get; init; }

    public bool SecurityEnabled { get; init; }

    public bool OnPremisesSyncEnabled { get; init; }

    public bool IsAssignableToRole { get; init; }

    public IReadOnlyList<GroupMember> Members { get; init; } = Array.Empty<GroupMember>();

    public IReadOnlyList<GroupIdentity> Identities { get; init; } = Array.Empty<GroupIdentity>();

    public bool IsMicrosoft365 => GroupTypes.Contains("Unified", StringComparer.OrdinalIgnoreCase);

    public bool IsDynamic => GroupTypes.Contains("DynamicMembership", StringComparer.OrdinalIgnoreCase);

    /// <summary>What kind of group it is, as a code: microsoft365, mailEnabledSecurity, distribution or security.</summary>
    public string KindCode => IsMicrosoft365 ? "microsoft365"
        : MailEnabled && SecurityEnabled ? "mailEnabledSecurity"
        : MailEnabled ? "distribution"
        : "security";

    /// <summary>Why the members cannot be changed, as a code (dynamic, synced, exchange, roleAssignable), or null.</summary>
    public string? CannotChangeCode =>
        IsDynamic ? "dynamic"
        : OnPremisesSyncEnabled ? "synced"
        : !IsMicrosoft365 && MailEnabled ? "exchange"
        : IsAssignableToRole ? "roleAssignable"
        : null;

    /// <summary>What kind of group it is, in words.</summary>
    public string Kind => IsMicrosoft365 ? "Microsoft 365 group"
        : MailEnabled && SecurityEnabled ? "Mail-enabled security group"
        : MailEnabled ? "Distribution list"
        : "Security group";

    /// <summary>
    /// Why Microsoft Graph cannot change the members of this group, or null when it can. A dynamic
    /// group follows its rule, a synced group its on-premises source, a distribution list and a
    /// mail-enabled security group Exchange, and a role-assignable group needs a role this app does
    /// not ask for.
    /// </summary>
    public string? CannotChangeReason =>
        IsDynamic ? "The group has dynamic membership: its members follow its membership rule. Change the rule in Microsoft Entra ID."
        : OnPremisesSyncEnabled ? "The group is synchronized from on-premises Active Directory. Change its members there."
        : !IsMicrosoft365 && MailEnabled ? $"Microsoft Graph cannot change the members of a {Kind.ToLowerInvariant()}. Change them in Exchange Online."
        : IsAssignableToRole ? "The group can be assigned to Microsoft Entra roles. Its members are changed by a Privileged Role Administrator, not here."
        : null;
}

/// <summary>One member that a plan adds or removes.</summary>
public sealed record GroupMemberChange(string Action, string Id, string DisplayName, string UserPrincipalName);

/// <summary>A given identity that the plan does not act on, with the reason.</summary>
public sealed record GroupMemberSkip(string Input, string Reason, string Code = "");

public sealed class GroupMembersPlan
{
    public GroupMembersState State { get; init; } = new();

    public IReadOnlyList<GroupMemberChange> Changes { get; init; } = Array.Empty<GroupMemberChange>();

    public IReadOnlyList<GroupMemberSkip> Skipped { get; init; } = Array.Empty<GroupMemberSkip>();

    public IReadOnlyList<HolidayBlocker> Blockers { get; init; } = Array.Empty<HolidayBlocker>();

    public bool CanApply => Blockers.Count == 0 && Changes.Count > 0;
}

public sealed record GroupMemberOutcome(GroupMemberChange Change, bool Done, string Message);

/// <summary>
/// Members of a group, read and changed through Microsoft Graph, the same in both heads. The read
/// takes the group by its ID or exact display name and looks up the identities that are to be
/// added; the plan adds only users that are not members and removes only members; the save runs
/// member by member, and a new read decides what the group holds.
/// </summary>
public static class GroupMembers
{
    public const string Add = "add";
    public const string Remove = "remove";
    public const string ReadMarker = "PDGROUP_JSON: ";
    public const string StepMarker = "PDGROUP_STEP: ";

    /// <summary>What a person must know after a change of an agent group.</summary>
    public const string AgentGroupNote =
        "A call queue that takes its agents from this group follows the change after some minutes; Teams reads the group again on its own.";

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The read script: the group, its members, and each identity in <paramref name="lookUp"/> as Graph finds it.</summary>
    public static string GetReadCommand(string groupIdOrName, IEnumerable<string>? lookUp = null)
    {
        var group = (groupIdOrName ?? string.Empty).Trim();
        if (group.Length == 0)
        {
            throw new ArgumentException("Give the object ID or the exact name of the group.");
        }

        var request = new
        {
            group,
            isId = Guid.TryParse(group, out _),
            lookUp = (lookUp ?? Array.Empty<string>()).Select(item => item.Trim()).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
        };
        return ReadTemplate.Replace("__REQUEST__", Encode(request), StringComparison.Ordinal);
    }

    public static GroupMembersState Parse(string? output)
    {
        var lines = (output ?? string.Empty).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var json = lines.LastOrDefault(line => line.StartsWith(ReadMarker, StringComparison.Ordinal));
        if (json is null)
        {
            var error = lines.FirstOrDefault(line => line.StartsWith("ERROR:", StringComparison.Ordinal));
            throw new InvalidDataException(error is null ? "The group could not be read." : error["ERROR:".Length..].Trim());
        }

        var raw = JsonSerializer.Deserialize<RawState>(json[ReadMarker.Length..], Options) ?? new RawState();
        return new GroupMembersState
        {
            Id = raw.Id ?? string.Empty,
            DisplayName = raw.DisplayName ?? string.Empty,
            GroupTypes = raw.GroupTypes ?? new List<string>(),
            MailEnabled = raw.MailEnabled,
            SecurityEnabled = raw.SecurityEnabled,
            OnPremisesSyncEnabled = raw.OnPremisesSyncEnabled,
            IsAssignableToRole = raw.IsAssignableToRole,
            Members = (raw.Members ?? new List<RawMember>())
                .Select(member => new GroupMember(member.Id ?? string.Empty, member.DisplayName ?? string.Empty, member.UserPrincipalName ?? string.Empty, member.Type ?? string.Empty))
                .OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            Identities = (raw.Identities ?? new List<RawIdentity>())
                .Select(item => new GroupIdentity(item.Input ?? string.Empty, item.Id ?? string.Empty, item.DisplayName ?? string.Empty, item.UserPrincipalName ?? string.Empty, item.Problem ?? string.Empty))
                .ToList()
        };
    }

    /// <summary>Splits a text of sign-in names or IDs (commas, semicolons, spaces or lines) into entries.</summary>
    public static IReadOnlyList<string> SplitIdentities(string? text)
        => (text ?? string.Empty)
            .Split(new[] { ',', ';', '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Compares what is wanted with the group. An identity to add must be a user Graph found and not
    /// a member yet; one to remove must be a member (by object ID or sign-in name). Everything else
    /// is skipped with its reason, and a group Graph cannot change blocks the plan.
    /// </summary>
    public static GroupMembersPlan Assess(GroupMembersState state, IEnumerable<string>? add, IEnumerable<string>? remove)
    {
        ArgumentNullException.ThrowIfNull(state);
        var blockers = new List<HolidayBlocker>();
        var changes = new List<GroupMemberChange>();
        var skipped = new List<GroupMemberSkip>();
        if (!Guid.TryParse(state.Id, out _))
        {
            blockers.Add(new("noId", "The group has no ID the change could be sent to."));
        }

        if (state.CannotChangeReason is { } reason)
        {
            blockers.Add(new("groupKind", reason));
        }

        var removals = (remove ?? Array.Empty<string>()).Select(item => item.Trim()).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var additions = (add ?? Array.Empty<string>()).Select(item => item.Trim()).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var input in additions)
        {
            var found = state.Identities.FirstOrDefault(item => string.Equals(item.Input, input, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                skipped.Add(new(input, "It was not looked up. Check again.", "notLookedUp"));
            }
            else if (!found.Found)
            {
                skipped.Add(new(input, found.Problem.Length > 0 ? "No user was found: " + found.Problem : "No user was found.", "notFound"));
            }
            else if (state.Members.Any(member => string.Equals(member.Id, found.Id, StringComparison.OrdinalIgnoreCase)))
            {
                skipped.Add(new(input, "It is a member already.", "alreadyMember"));
            }
            else if (removals.Contains(input, StringComparer.OrdinalIgnoreCase))
            {
                skipped.Add(new(input, "It is given to add and to remove.", "addAndRemove"));
            }
            else if (changes.All(change => !string.Equals(change.Id, found.Id, StringComparison.OrdinalIgnoreCase)))
            {
                changes.Add(new(Add, Guid.Parse(found.Id).ToString("D"), found.DisplayName, found.UserPrincipalName));
            }
        }

        foreach (var input in removals)
        {
            if (additions.Contains(input, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var member = state.Members.FirstOrDefault(item =>
                string.Equals(item.Id, input, StringComparison.OrdinalIgnoreCase) ||
                (item.UserPrincipalName.Length > 0 && string.Equals(item.UserPrincipalName, input, StringComparison.OrdinalIgnoreCase)));
            if (member is null || !Guid.TryParse(member.Id, out var id))
            {
                skipped.Add(new(input, "It is not a member.", "notMember"));
            }
            else if (changes.All(change => !string.Equals(change.Id, member.Id, StringComparison.OrdinalIgnoreCase)))
            {
                changes.Add(new(Remove, id.ToString("D"), member.DisplayName, member.UserPrincipalName));
            }
        }

        return new GroupMembersPlan { State = state, Changes = changes, Skipped = skipped, Blockers = blockers };
    }

    /// <summary>The text an approval is bound to: the group, its members at the check, and every change.</summary>
    public static string ApprovedState(GroupMembersPlan plan)
        => plan.State.Id + "|" + string.Join(",", plan.State.GroupTypes.Order(StringComparer.OrdinalIgnoreCase)) + "|" + plan.State.MailEnabled + "|" + plan.State.OnPremisesSyncEnabled + "\n" +
           string.Join(",", plan.State.Members.Select(member => member.Id.ToLowerInvariant()).Order(StringComparer.Ordinal)) + "\n" +
           string.Join("\n", plan.Changes.Select(change => change.Action + "|" + change.Id));

    /// <summary>The save script: one step per member, each behind a marker line, so one that fails does not stop the others.</summary>
    public static string GetApplyCommand(GroupMembersPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanApply)
        {
            throw new InvalidOperationException("There is nothing to change, or the change is blocked.");
        }

        var request = new
        {
            groupId = Guid.Parse(plan.State.Id).ToString("D"),
            changes = plan.Changes.Select(change => new { action = change.Action, id = Guid.Parse(change.Id).ToString("D") }).ToArray()
        };
        return ApplyTemplate.Replace("__REQUEST__", Encode(request), StringComparison.Ordinal);
    }

    /// <summary>Reads the result of the save script per member.</summary>
    public static IReadOnlyList<GroupMemberOutcome> ParseOutcome(GroupMembersPlan plan, string? output)
    {
        var results = new Dictionary<string, (bool Done, string Message)>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        foreach (var line in (output ?? string.Empty).Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith(StepMarker, StringComparison.Ordinal))
            {
                current = line[StepMarker.Length..].Trim();
                continue;
            }

            if (current is null || results.ContainsKey(current))
            {
                continue;
            }

            if (line.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
            {
                results[current] = (false, line);
            }
            else if (line.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                results[current] = (true, line["SUCCESS:".Length..].Trim());
            }
        }

        return plan.Changes.Select(change => results.TryGetValue(change.Action + "|" + change.Id, out var result)
                ? new GroupMemberOutcome(change, result.Done, result.Message)
                : new GroupMemberOutcome(change, false, "The script did not report a result for this member."))
            .ToList();
    }

    /// <summary>The changes a new read of the group does not show. Empty when the group holds what was planned.</summary>
    public static IReadOnlyList<GroupMemberChange> NotAsWanted(GroupMembersPlan plan, GroupMembersState after)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(after);
        bool IsMember(string id) => after.Members.Any(member => string.Equals(member.Id, id, StringComparison.OrdinalIgnoreCase));
        return plan.Changes.Where(change => change.Action == Add ? !IsMember(change.Id) : IsMember(change.Id)).ToList();
    }

    private static string Encode(object value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));

    private sealed class RawState
    {
        public string? Id { get; init; }

        public string? DisplayName { get; init; }

        public List<string>? GroupTypes { get; init; }

        public bool MailEnabled { get; init; }

        public bool SecurityEnabled { get; init; }

        public bool OnPremisesSyncEnabled { get; init; }

        public bool IsAssignableToRole { get; init; }

        public List<RawMember>? Members { get; init; }

        public List<RawIdentity>? Identities { get; init; }
    }

    private sealed class RawMember
    {
        public string? Id { get; init; }

        public string? DisplayName { get; init; }

        public string? UserPrincipalName { get; init; }

        public string? Type { get; init; }
    }

    private sealed class RawIdentity
    {
        public string? Input { get; init; }

        public string? Id { get; init; }

        public string? DisplayName { get; init; }

        public string? UserPrincipalName { get; init; }

        public string? Problem { get; init; }
    }

    private const string ReadTemplate = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdValue = [string]$pdRequest.group
            $pdProperties = @('Id', 'DisplayName', 'GroupTypes', 'MailEnabled', 'SecurityEnabled', 'OnPremisesSyncEnabled', 'IsAssignableToRole')
            if ($pdRequest.isId) { $pdFound = @(Get-MgGroup -GroupId $pdValue -Property $pdProperties -ErrorAction Stop) }
            else {
                $pdEscaped = $pdValue.Replace("'", "''")
                $pdFound = @(Get-MgGroup -Filter "displayName eq '$pdEscaped'" -All -Property $pdProperties -ErrorAction Stop | Where-Object { $_ -and $_.DisplayName -eq $pdValue })
            }
            if ($pdFound.Count -eq 0) { throw "No group '$pdValue' was found." }
            if ($pdFound.Count -gt 1) { throw "$($pdFound.Count) groups are named '$pdValue'. Give the object ID of the one you mean." }
            $pdGroup = $pdFound[0]
            $pdMembers = @(Get-MgGroupMember -GroupId ([string]$pdGroup.Id) -All -ErrorAction Stop | Where-Object { $_ } | ForEach-Object {
                $pdMore = $_.AdditionalProperties
                [ordered]@{
                    id = [string]$_.Id
                    displayName = if ($pdMore) { [string]$pdMore['displayName'] } else { '' }
                    userPrincipalName = if ($pdMore) { [string]$pdMore['userPrincipalName'] } else { '' }
                    type = if ($pdMore) { ([string]$pdMore['@odata.type']) -replace '^#microsoft\.graph\.', '' } else { '' }
                }
            })
            $pdIdentities = @(foreach ($pdInput in @($pdRequest.lookUp | Where-Object { $_ })) {
                try {
                    # A sign-in name is looked up by filter: the SDK does not encode the # of a guest (…#EXT#@…) in the path.
                    $pdGuid = [guid]::Empty
                    if ([guid]::TryParse([string]$pdInput, [ref]$pdGuid)) {
                        $pdUser = Get-MgUser -UserId ([string]$pdInput) -Property Id, DisplayName, UserPrincipalName -ErrorAction Stop
                    }
                    else {
                        $pdUpn = ([string]$pdInput).Replace("'", "''")
                        $pdUser = @(Get-MgUser -Filter "userPrincipalName eq '$pdUpn'" -Property Id, DisplayName, UserPrincipalName -ErrorAction Stop) | Select-Object -First 1
                        if (-not $pdUser) { throw "The user '$pdInput' does not exist." }
                    }
                    [ordered]@{ input = [string]$pdInput; id = [string]$pdUser.Id; displayName = [string]$pdUser.DisplayName; userPrincipalName = [string]$pdUser.UserPrincipalName; problem = '' }
                }
                catch {
                    [ordered]@{ input = [string]$pdInput; id = ''; displayName = ''; userPrincipalName = ''; problem = "$_" }
                }
            })
            $pdDocument = [ordered]@{
                id = [string]$pdGroup.Id
                displayName = [string]$pdGroup.DisplayName
                groupTypes = @($pdGroup.GroupTypes | Where-Object { $_ } | ForEach-Object { [string]$_ })
                mailEnabled = [bool]$pdGroup.MailEnabled
                securityEnabled = [bool]$pdGroup.SecurityEnabled
                onPremisesSyncEnabled = [bool]$pdGroup.OnPremisesSyncEnabled
                isAssignableToRole = [bool]$pdGroup.IsAssignableToRole
                members = $pdMembers
                identities = $pdIdentities
            }
            Write-Host ("PDGROUP_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Group read"
        }
        catch {
            Write-Host "ERROR: $_"
        }
        """;

    private const string ApplyTemplate = """
        $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
        $pdGroupId = [string]$pdRequest.groupId
        foreach ($pdChange in @($pdRequest.changes)) {
            $pdId = [string]$pdChange.id
            Write-Host "PDGROUP_STEP: $([string]$pdChange.action)|$pdId"
            try {
                if ([string]$pdChange.action -eq 'add') {
                    try {
                        New-MgGroupMember -GroupId $pdGroupId -DirectoryObjectId $pdId -ErrorAction Stop | Out-Null
                        Write-Host 'SUCCESS: added'
                    }
                    catch {
                        if ("$_" -match 'already exist') { Write-Host 'SUCCESS: a member already' } else { throw }
                    }
                }
                else {
                    Remove-MgGroupMemberDirectoryObjectByRef -GroupId $pdGroupId -DirectoryObjectId $pdId -ErrorAction Stop | Out-Null
                    Write-Host 'SUCCESS: removed'
                }
            }
            catch {
                Write-Host "ERROR: $_"
            }
        }
        """;
}
