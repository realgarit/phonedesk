using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoneDesk.Localization;
using PhoneDesk.Operations;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace PhoneDesk.ViewModels
{
    /// <summary>One member of the group in the Members dialog, with the mark that removes it.</summary>
    public partial class GroupMemberRow : ObservableObject
    {
        public string Id { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string UserPrincipalName { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;

        /// <summary>The name and sign-in name in one line.</summary>
        public string Title => UserPrincipalName.Length == 0 ? DisplayName : DisplayName.Length == 0 ? UserPrincipalName : $"{DisplayName} ({UserPrincipalName})";

        [ObservableProperty]
        private bool _remove;
    }

    /// <summary>
    /// The Members dialog of the M365 Groups page: it reads a group, lists its members, and adds
    /// and removes members after a check. The rules and scripts come from <see cref="GroupMembers"/>,
    /// the same code the MCP tools list_group_members and change_group_members use.
    /// </summary>
    public partial class M365GroupsViewModel
    {
        private GroupMembersState? _membersState;
        private string? _membersApproved;

        public ObservableCollection<GroupMemberRow> MemberRows { get; } = new();

        [ObservableProperty]
        private bool _showMembersDialog;

        /// <summary>The group by object ID or exact name.</summary>
        [ObservableProperty]
        private string _membersGroup = string.Empty;

        /// <summary>Sign-in names or object IDs to add, separated by commas, spaces or lines.</summary>
        [ObservableProperty]
        private string _membersToAdd = string.Empty;

        [ObservableProperty]
        private string _membersInfo = string.Empty;

        [ObservableProperty]
        private string _membersSummary = string.Empty;

        [ObservableProperty]
        private bool _canApplyMembers;

        public bool MembersLoaded => _membersState is not null;

        /// <summary>A group is read and Microsoft Graph can change its members.</summary>
        public bool MembersCanChange => _membersState is { CannotChangeCode: null };
        public bool HasMembersSummary => !string.IsNullOrEmpty(MembersSummary);

        partial void OnMembersSummaryChanged(string value) => OnPropertyChanged(nameof(HasMembersSummary));

        partial void OnMembersGroupChanged(string value)
        {
            _membersState = null;
            MemberRows.Clear();
            MembersInfo = string.Empty;
            OnPropertyChanged(nameof(MembersLoaded));
            OnPropertyChanged(nameof(MembersCanChange));
            InvalidateMembersCheck();
        }

        partial void OnMembersToAddChanged(string value) => InvalidateMembersCheck();

        private void InvalidateMembersCheck()
        {
            _membersApproved = null;
            CanApplyMembers = false;
            MembersSummary = string.Empty;
        }

        [RelayCommand]
        private Task OpenMembersAsync()
        {
            ShowMembersDialog = true;
            if (SelectedGroup is { Id.Length: > 0 } group && !string.Equals(group.Id, MembersGroup, StringComparison.OrdinalIgnoreCase))
            {
                MembersGroup = group.Id;
                return LoadMembersAsync();
            }

            return Task.CompletedTask;
        }

        [RelayCommand]
        private void CloseMembers() => ShowMembersDialog = false;

        /// <summary>Reads the group and its members. Changes nothing.</summary>
        [RelayCommand]
        private Task LoadMembersAsync() => RunBusyAsync(async () =>
        {
            var state = await ReadMembersAsync(null);
            if (state is not null)
            {
                ShowMembers(state);
            }
        }, nameof(LoadMembersAsync));

        /// <summary>Looks up the users to add and lists what would change. Sends nothing.</summary>
        [RelayCommand]
        private Task CheckMembersAsync() => RunBusyAsync(async () =>
        {
            var marked = MarkedForRemoval();
            var add = GroupMembers.SplitIdentities(MembersToAdd);
            var state = await ReadMembersAsync(add);
            if (state is null)
            {
                return;
            }

            ShowMembers(state, marked);
            ShowMembersPlan(GroupMembers.Assess(state, add, marked));
        }, nameof(CheckMembersAsync));

        /// <summary>
        /// Reads the group again and saves only when it still holds what the check compared with.
        /// Then it reads once more and reports each member from that read.
        /// </summary>
        [RelayCommand]
        private Task ApplyMembersAsync() => RunBusyAsync(async () =>
        {
            if (_membersApproved is null)
            {
                return;
            }

            var marked = MarkedForRemoval();
            var add = GroupMembers.SplitIdentities(MembersToAdd);
            var fresh = await ReadMembersAsync(add);
            if (fresh is null)
            {
                return;
            }

            var plan = GroupMembers.Assess(fresh, add, marked);
            if (!string.Equals(_membersApproved, GroupMembers.ApprovedState(plan), StringComparison.Ordinal))
            {
                ShowMembers(fresh, marked);
                ShowMembersPlan(plan);
                StatusMessage = MembersStatus = GetText(
                    UiTextKey.GroupMembersChangedStatus,
                    "The group changed after the check. Nothing was saved. Read the new list of changes, then apply again.");
                return;
            }

            var result = await PreviewAndExecuteAsync(
                GroupMembers.GetApplyCommand(plan),
                GetText(UiTextKey.GroupMembersPreviewTitle, "Change the members of {name}", new Dictionary<string, object?> { ["name"] = fresh.DisplayName }));
            if (result is null)
            {
                return;
            }

            var outcomes = GroupMembers.ParseOutcome(plan, string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
            var after = await ReadMembersAsync(null);
            var open = after is null ? null : GroupMembers.NotAsWanted(plan, after).Select(change => change.Action + "|" + change.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>();
            var confirmed = 0;
            foreach (var outcome in outcomes)
            {
                var values = new Dictionary<string, object?> { ["member"] = Show(outcome.Change), ["message"] = outcome.Message };
                var added = outcome.Change.Action == GroupMembers.Add;
                if (!outcome.Done)
                {
                    lines.Add(GetText(UiTextKey.GroupMembersOutcomeFailed, "Not done: {member} ({message})", values));
                }
                else if (open is null)
                {
                    lines.Add(GetText(UiTextKey.GroupMembersOutcomeUnverified, "Sent, but not confirmed because the group could not be read again: {member}", values));
                }
                else if (open.Contains(outcome.Change.Action + "|" + outcome.Change.Id))
                {
                    lines.Add(GetText(UiTextKey.GroupMembersOutcomeNotShown, "Sent, but the group does not show it yet: {member}", values));
                }
                else
                {
                    confirmed++;
                    lines.Add(added
                        ? GetText(UiTextKey.GroupMembersOutcomeAdded, "Added: {member}", values)
                        : GetText(UiTextKey.GroupMembersOutcomeRemoved, "Removed: {member}", values));
                }
            }

            if (after is not null)
            {
                ShowMembers(after);
                MembersToAdd = string.Empty;
            }

            lines.Add(GetText(UiTextKey.GroupMembersAgentGroupNote, GroupMembers.AgentGroupNote));
            MembersSummary = string.Join(Environment.NewLine, lines);
            CanApplyMembers = false;
            StatusMessage = MembersStatus = GetText(
                UiTextKey.GroupMembersDoneStatus,
                "{done} of {total} member changes confirmed.",
                new Dictionary<string, object?> { ["done"] = confirmed, ["total"] = outcomes.Count });
        }, nameof(ApplyMembersAsync));

        /// <summary>The status line inside the dialog.</summary>
        [ObservableProperty]
        private string _membersStatus = string.Empty;

        /// <summary>Shows a group and a plan without a tenant, for the headless renders of the dialog.</summary>
        public void ShowMembersForDisplay(GroupMembersState state, IReadOnlyCollection<string> add, IReadOnlyCollection<string> remove)
        {
            ShowMembersDialog = true;
            MembersGroup = state.Id;
            MembersToAdd = string.Join(", ", add);
            ShowMembers(state, remove);
            if (add.Count > 0 || remove.Count > 0)
            {
                ShowMembersPlan(GroupMembers.Assess(state, add, remove));
            }
        }

        private List<string> MarkedForRemoval() => MemberRows.Where(row => row.Remove).Select(row => row.Id).ToList();

        private async Task<GroupMembersState?> ReadMembersAsync(IReadOnlyList<string>? add)
        {
            if (string.IsNullOrWhiteSpace(MembersGroup))
            {
                StatusMessage = MembersStatus = GetText(UiTextKey.GroupMembersGiveGroup, "Give the object ID or the exact name of the group.");
                return null;
            }

            try
            {
                var result = await ExecutePowerShellCommandAsync(GroupMembers.GetReadCommand(MembersGroup, add), null, "ReadGroupMembers", allowThrottleRetry: true);
                return GroupMembers.Parse(string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
            }
            catch (Exception ex) when (ex is System.IO.InvalidDataException or ArgumentException)
            {
                StatusMessage = MembersStatus = GetText(
                    UiTextKey.GroupMembersReadFailedStatus,
                    "The group could not be read: {details}",
                    new Dictionary<string, object?> { ["details"] = ex.Message });
                return null;
            }
        }

        private void ShowMembers(GroupMembersState state, IReadOnlyCollection<string>? marked = null)
        {
            // Setting the group text clears the state; set it first when it differs.
            var keepToAdd = MembersToAdd;
            if (!string.Equals(MembersGroup, state.Id, StringComparison.OrdinalIgnoreCase) && !string.Equals(MembersGroup, state.DisplayName, StringComparison.Ordinal))
            {
                MembersGroup = state.Id;
            }

            _membersState = state;
            MemberRows.Clear();
            foreach (var member in state.Members)
            {
                var row = new GroupMemberRow
                {
                    Id = member.Id,
                    DisplayName = member.DisplayName,
                    UserPrincipalName = member.UserPrincipalName,
                    Type = member.Type,
                    Remove = marked?.Contains(member.Id, StringComparer.OrdinalIgnoreCase) == true
                };
                row.PropertyChanged += (_, _) => InvalidateMembersCheck();
                MemberRows.Add(row);
            }

            MembersToAdd = keepToAdd;
            var values = new Dictionary<string, object?> { ["name"] = state.DisplayName, ["count"] = state.Members.Count, ["kind"] = KindText(state) };
            MembersInfo = GetText(UiTextKey.GroupMembersInfo, "{name}: {kind}, {count} member(s).", values) +
                          (CannotChangeText(state) is { } reason ? Environment.NewLine + reason : string.Empty);
            OnPropertyChanged(nameof(MembersLoaded));
            OnPropertyChanged(nameof(MembersCanChange));
            InvalidateMembersCheck();
        }

        private void ShowMembersPlan(GroupMembersPlan plan)
        {
            var lines = new List<string>();
            foreach (var blocker in plan.Blockers)
            {
                var details = blocker.Code switch
                {
                    "groupKind" => CannotChangeText(plan.State) ?? blocker.Message,
                    "noId" => GetText(UiTextKey.GroupMembersBlockedNoId, blocker.Message),
                    _ => blocker.Message
                };
                lines.Add(GetText(UiTextKey.EditSettingsBlockedLine, "Cannot be done: {details}", new Dictionary<string, object?> { ["details"] = details }));
            }

            foreach (var change in plan.Changes)
            {
                var values = new Dictionary<string, object?> { ["member"] = Show(change) };
                lines.Add(change.Action == GroupMembers.Add
                    ? GetText(UiTextKey.GroupMembersPlanAdd, "Add: {member}", values)
                    : GetText(UiTextKey.GroupMembersPlanRemove, "Remove: {member}", values));
            }

            foreach (var skip in plan.Skipped)
            {
                lines.Add(GetText(UiTextKey.GroupMembersPlanSkipped, "Skipped: {input} ({reason})", new Dictionary<string, object?> { ["input"] = skip.Input, ["reason"] = SkipText(skip) }));
            }

            if (plan.Changes.Count == 0 && plan.Blockers.Count == 0)
            {
                lines.Add(GetText(UiTextKey.GroupMembersNothingToChange, "Nothing to change: mark members to remove, or give sign-in names to add."));
            }

            MembersSummary = string.Join(Environment.NewLine, lines);
            _membersApproved = GroupMembers.ApprovedState(plan);
            CanApplyMembers = plan.CanApply;
            StatusMessage = MembersStatus = GetText(
                UiTextKey.GroupMembersCheckedStatus,
                "{count} member change(s). Apply shows the script before it runs.",
                new Dictionary<string, object?> { ["count"] = plan.Changes.Count });
        }

        private string KindText(GroupMembersState state) => state.KindCode switch
        {
            "microsoft365" => GetText(UiTextKey.GroupMembersKindMicrosoft365, state.Kind),
            "mailEnabledSecurity" => GetText(UiTextKey.GroupMembersKindMailEnabledSecurity, state.Kind),
            "distribution" => GetText(UiTextKey.GroupMembersKindDistribution, state.Kind),
            _ => GetText(UiTextKey.GroupMembersKindSecurity, state.Kind)
        };

        private string? CannotChangeText(GroupMembersState state) => state.CannotChangeCode switch
        {
            null => null,
            "dynamic" => GetText(UiTextKey.GroupMembersBlockedDynamic, state.CannotChangeReason!),
            "synced" => GetText(UiTextKey.GroupMembersBlockedSynced, state.CannotChangeReason!),
            "exchange" => GetText(UiTextKey.GroupMembersBlockedExchange, state.CannotChangeReason!, new Dictionary<string, object?> { ["kind"] = KindText(state) }),
            "roleAssignable" => GetText(UiTextKey.GroupMembersBlockedRoleAssignable, state.CannotChangeReason!),
            _ => state.CannotChangeReason
        };

        private string SkipText(GroupMemberSkip skip) => skip.Code switch
        {
            "notLookedUp" => GetText(UiTextKey.GroupMembersSkipNotLookedUp, skip.Reason),
            "notFound" => skip.Reason.StartsWith("No user was found: ", StringComparison.Ordinal)
                ? GetText(UiTextKey.GroupMembersSkipNotFoundBecause, skip.Reason, new Dictionary<string, object?> { ["problem"] = skip.Reason["No user was found: ".Length..] })
                : GetText(UiTextKey.GroupMembersSkipNotFound, skip.Reason),
            "alreadyMember" => GetText(UiTextKey.GroupMembersSkipAlreadyMember, skip.Reason),
            "addAndRemove" => GetText(UiTextKey.GroupMembersSkipAddAndRemove, skip.Reason),
            "notMember" => GetText(UiTextKey.GroupMembersSkipNotMember, skip.Reason),
            _ => skip.Reason
        };

        private static string Show(GroupMemberChange change)
            => change.UserPrincipalName.Length > 0 ? change.UserPrincipalName : change.DisplayName.Length > 0 ? change.DisplayName : change.Id;
    }
}
