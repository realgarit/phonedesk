using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoneDesk.Localization;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace PhoneDesk.ViewModels
{
    /// <summary>A caller ID policy as a row: what it shows on calls and which groups have it.</summary>
    public sealed class CallerIdPolicyRow
    {
        public string Name { get; init; } = string.Empty;
        public string Shows { get; init; } = string.Empty;
        public string Number { get; init; } = string.Empty;
        public string Groups { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public bool HasFinding { get; init; }
    }

    /// <summary>
    /// The caller ID policies of the tenant: what each one shows on outgoing calls, which groups
    /// have it at which rank, what is wrong with them, which policy a user gets and why, and the
    /// assignment of a policy to a user or a group. Scripts and rules come from
    /// <see cref="CallerIdPolicies"/>, the same code the MCP tools use.
    /// </summary>
    public partial class CallerIdViewModel : ViewModelBase
    {
        private CallerIdState? _state;
        private CallerIdPlan? _checked;
        private bool _lastReadFailed;
        private string? _approvedState;

        public ObservableCollection<CallerIdPolicyRow> Policies { get; } = new();

        [ObservableProperty]
        private bool _isLoaded;

        [ObservableProperty]
        private string _summary = string.Empty;

        [ObservableProperty]
        private string _findings = string.Empty;

        [ObservableProperty]
        private string _effectiveUser = string.Empty;

        [ObservableProperty]
        private string _effectiveResult = string.Empty;

        [ObservableProperty]
        private bool _showAssignDialog;

        [ObservableProperty]
        private bool _showEffectiveDialog;

        /// <summary>0 = user, 1 = group.</summary>
        [ObservableProperty]
        private int _targetKindIndex;

        [ObservableProperty]
        private string _dialogTarget = string.Empty;

        /// <summary>Index into <see cref="PolicyChoices"/>: 0 removes the assignment.</summary>
        [ObservableProperty]
        private int _policyIndex;

        [ObservableProperty]
        private string _dialogRank = string.Empty;

        [ObservableProperty]
        private string _dialogPreview = string.Empty;

        [ObservableProperty]
        private bool _canApply;

        public ObservableCollection<string> PolicyChoices { get; } = new();

        public IReadOnlyList<string> TargetKindChoices { get; }

        public CallerIdViewModel(
            IPowerShellContextService powerShellContextService,
            IPowerShellCommandService powerShellCommandService,
            ILoggingService loggingService,
            ISessionManager sessionManager,
            INavigationService navigationService,
            IErrorHandlingService errorHandlingService,
            IValidationService validationService,
            ISharedStateService sharedStateService,
            IDialogService dialogService,
            IAuditLog? auditLog = null,
            ITranslationService? translationService = null)
            : base(powerShellContextService, powerShellCommandService, loggingService,
                  sessionManager, navigationService, errorHandlingService, validationService, sharedStateService, dialogService, auditLog, translationService)
        {
            TargetKindChoices = new[]
            {
                GetText(UiTextKey.CallerIdTargetUser, "User"),
                GetText(UiTextKey.CallerIdTargetGroup, "Group")
            };
            PolicyChoices.Add(GetText(UiTextKey.CallerIdPolicyNone, "No policy (remove the assignment)"));
        }

        public bool ShowEmptyState => !IsLoaded;
        public bool HasFindings => !string.IsNullOrEmpty(Findings);
        public bool HasEffectiveResult => !string.IsNullOrEmpty(EffectiveResult);
        public bool HasDialogPreview => !string.IsNullOrEmpty(DialogPreview);
        public bool IsGroupTarget => TargetKindIndex == 1;

        partial void OnIsLoadedChanged(bool value) => OnPropertyChanged(nameof(ShowEmptyState));
        partial void OnFindingsChanged(string value) => OnPropertyChanged(nameof(HasFindings));
        partial void OnEffectiveResultChanged(string value) => OnPropertyChanged(nameof(HasEffectiveResult));
        partial void OnDialogPreviewChanged(string value) => OnPropertyChanged(nameof(HasDialogPreview));

        partial void OnTargetKindIndexChanged(int value)
        {
            OnPropertyChanged(nameof(IsGroupTarget));
            InvalidateCheck();
        }

        partial void OnDialogTargetChanged(string value) => InvalidateCheck();
        partial void OnPolicyIndexChanged(int value) => InvalidateCheck();
        partial void OnDialogRankChanged(string value) => InvalidateCheck();

        private void InvalidateCheck()
        {
            CanApply = false;
            _checked = null;
            _approvedState = null;
        }

        [RelayCommand]
        private Task LoadAsync() => RunBusyAsync(async () =>
        {
            var state = await ReadAsync(null, null);
            if (state is not null)
            {
                Show(state);
                StatusMessage = string.Empty;
            }
        }, nameof(LoadAsync));

        /// <summary>Reads which policy a user gets and why. Changes nothing.</summary>
        [RelayCommand]
        private Task ShowEffectiveAsync() => RunBusyAsync(async () =>
        {
            EffectiveResult = string.Empty;
            if (string.IsNullOrWhiteSpace(EffectiveUser))
            {
                EffectiveResult = GetText(UiTextKey.CallerIdGiveUser, "Give the sign-in name or object ID of the user.");
                return;
            }

            CallerIdState? state;
            try
            {
                state = await ReadAsync(CallerIdPolicies.User, EffectiveUser);
            }
            catch (ArgumentException)
            {
                EffectiveResult = GetText(UiTextKey.CallerIdInvalidUser, "'{user}' is not a sign-in name or an object ID.", new Dictionary<string, object?> { ["user"] = EffectiveUser.Trim() });
                return;
            }

            if (state is null)
            {
                return;
            }

            Show(state);
            try
            {
                EffectiveResult = EffectiveText(state, CallerIdPolicies.Effective(state));
            }
            catch (InvalidOperationException)
            {
                EffectiveResult = GetText(
                    UiTextKey.CallerIdUserNotFound,
                    "No user '{user}' was found.",
                    new Dictionary<string, object?> { ["user"] = EffectiveUser.Trim() });
            }
        }, nameof(ShowEffectiveAsync));

        [RelayCommand]
        private void OpenEffective() => ShowEffectiveDialog = true;

        [RelayCommand]
        private void CloseEffective() => ShowEffectiveDialog = false;

        [RelayCommand]
        private void OpenAssign()
        {
            DialogTarget = string.Empty;
            DialogRank = string.Empty;
            PolicyIndex = 0;
            DialogPreview = string.Empty;
            InvalidateCheck();
            ShowAssignDialog = true;
        }

        [RelayCommand]
        private void CloseDialog()
        {
            ShowAssignDialog = false;
            DialogPreview = string.Empty;
            InvalidateCheck();
        }

        /// <summary>Reads the user or group and shows what the change would do. Nothing is sent.</summary>
        [RelayCommand]
        private Task CheckAsync() => RunBusyAsync(async () => await PrepareAsync(), nameof(CheckAsync));

        /// <summary>
        /// Runs the checked change. Everything is read again first: when it no longer is what the
        /// check showed, nothing runs and the new check is shown.
        /// </summary>
        [RelayCommand]
        private Task ApplyAsync() => RunBusyAsync(async () =>
        {
            if (!CanApply || _approvedState is null)
            {
                return;
            }

            var approved = _approvedState;
            var prepared = await PrepareAsync();
            if (_lastReadFailed)
            {
                // The status already says why the read failed; nothing was changed.
                return;
            }

            if (!prepared || _checked is null || !string.Equals(approved, _approvedState, StringComparison.Ordinal))
            {
                StatusMessage = GetText(
                    UiTextKey.CallerIdChangedStatus,
                    "The assignments changed after the check. Nothing was changed. Read the new check, then apply again.");
                return;
            }

            var plan = _checked;
            ShowAssignDialog = false;
            var result = await PreviewAndExecuteAsync(
                CallerIdPolicies.GetApplyCommand(plan),
                GetText(UiTextKey.CallerIdAssignAction, "Assign policy"));
            if (result is null)
            {
                StatusMessage = GetText(UiTextKey.RuntimeOperationCancelledByUser, "Operation cancelled by user");
                return;
            }

            var outcomes = CallerIdPolicies.ParseOutcome(plan, string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
            var failed = outcomes.FirstOrDefault(outcome => !outcome.Done);
            var after = await ReadAsync(plan.TargetKind, plan.State.Target!.Id);
            if (after is not null)
            {
                Show(after);
            }

            if (failed is not null)
            {
                var values = new Dictionary<string, object?> { ["details"] = failed.Message, ["policy"] = failed.Step.RestorePolicy, ["rank"] = failed.Step.RestoreRank };
                StatusMessage = failed.Restored switch
                {
                    true => GetText(UiTextKey.CallerIdRestoredStatus, "The new group assignment failed. The group has '{policy}' at rank {rank} again. {details}", values),
                    false => GetText(UiTextKey.CallerIdNoPolicyStatus, "The new group assignment failed, and the old one could not be given back: the group has no caller ID policy now. {details}", values),
                    _ => GetText(UiTextKey.CallerIdStepFailedStatus, "Not everything was done: {details}", values)
                };
            }
            else if (after is null)
            {
                StatusMessage = GetText(
                    UiTextKey.CallerIdUnverifiedStatus,
                    "The change was sent, but it could not be read again, so it is not confirmed. Load the policies to check.");
            }
            else
            {
                StatusMessage = CallerIdPolicies.NotAsWanted(plan, after) is null
                    ? GetText(UiTextKey.CallerIdVerifiedStatus, "Saved. A new read shows the assignment.")
                    : GetText(UiTextKey.CallerIdNotShownStatus, "Sent, but the tenant does not show it yet. Teams can take a moment: load again to check.");
                if (plan.TargetKind == CallerIdPolicies.Group)
                {
                    StatusMessage += " " + GetText(UiTextKey.CallerIdGroupDelay, CallerIdPolicies.GroupDelayNote);
                }
            }
        }, nameof(ApplyAsync));

        /// <summary>Shows policies without a tenant, for the headless renders of the page.</summary>
        public void ShowForDisplay(string readOutput, string? effectiveUser = null)
        {
            var state = CallerIdPolicies.Parse(readOutput);
            Show(state);
            if (effectiveUser is not null && state.Target is not null)
            {
                ShowEffectiveDialog = true;
                EffectiveUser = effectiveUser;
                EffectiveResult = EffectiveText(state, CallerIdPolicies.Effective(state));
            }
        }

        /// <summary>Shows the check of a change without a tenant, for the headless renders.</summary>
        public void CheckForDisplay(string readOutput, int kindIndex, string target, string policy, string rank)
        {
            var state = CallerIdPolicies.Parse(readOutput);
            Show(state);
            ShowAssignDialog = true;
            TargetKindIndex = kindIndex;
            DialogTarget = target;
            PolicyIndex = Math.Max(0, PolicyChoices.IndexOf(policy));
            DialogRank = rank;
            Prepare(state);
        }

        private async Task<CallerIdState?> ReadAsync(string? kind, string? target)
        {
            var command = CallerIdPolicies.GetReadCommand(kind, target);
            var result = await ExecutePowerShellCommandAsync(command, null, "ReadCallerIdPolicies", allowThrottleRetry: true);
            try
            {
                return CallerIdPolicies.Parse(string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
            }
            catch (System.IO.InvalidDataException ex)
            {
                StatusMessage = GetText(
                    UiTextKey.CallerIdLoadFailedStatus,
                    "The caller ID policies could not be read: {details}",
                    new Dictionary<string, object?> { ["details"] = string.IsNullOrWhiteSpace(result.ErrorMessage) ? ex.Message : result.ErrorMessage });
                return null;
            }
        }

        private void Show(CallerIdState state)
        {
            _state = state;
            var findings = CallerIdPolicies.Findings(state);
            Policies.Clear();
            foreach (var policy in state.Policies)
            {
                var groups = state.GroupAssignments
                    .Where(assignment => string.Equals(assignment.PolicyName, policy.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(assignment => $"{(assignment.GroupName.Length > 0 ? assignment.GroupName : assignment.GroupId)} ({assignment.Rank})");
                Policies.Add(new CallerIdPolicyRow
                {
                    Name = policy.Name,
                    Shows = ShowsText(policy),
                    Number = NumberText(policy),
                    Groups = string.Join(", ", groups),
                    Description = policy.Description,
                    HasFinding = findings.Any(finding => string.Equals(finding.Policy, policy.Name, StringComparison.OrdinalIgnoreCase))
                });
            }

            var selected = PolicyIndex > 0 && PolicyIndex < PolicyChoices.Count ? PolicyChoices[PolicyIndex] : null;
            while (PolicyChoices.Count > 1)
            {
                PolicyChoices.RemoveAt(PolicyChoices.Count - 1);
            }

            foreach (var policy in state.Policies)
            {
                PolicyChoices.Add(policy.Name);
            }

            // The choice is kept by name: a policy added or removed since does not move it to another one.
            PolicyIndex = selected is null ? 0 : Math.Max(0, PolicyChoices.IndexOf(selected));
            Findings = string.Join(Environment.NewLine, findings.Select(FindingText));
            IsLoaded = true;
            Summary = GetText(
                UiTextKey.CallerIdSummary,
                "{count} policies, {groups} group assignment(s), {findings} finding(s).",
                new Dictionary<string, object?> { ["count"] = state.Policies.Count, ["groups"] = state.GroupAssignments.Count, ["findings"] = findings.Count });
        }

        private async Task<bool> PrepareAsync()
        {
            InvalidateCheck();
            _lastReadFailed = false;
            if (string.IsNullOrWhiteSpace(DialogTarget))
            {
                DialogPreview = Blocked(GetText(UiTextKey.CallerIdGiveTarget, "Give the user or the group."));
                return false;
            }

            CallerIdState? state;
            try
            {
                state = await ReadAsync(IsGroupTarget ? CallerIdPolicies.Group : CallerIdPolicies.User, DialogTarget);
            }
            catch (ArgumentException)
            {
                DialogPreview = Blocked(GetText(UiTextKey.CallerIdInvalidUser, "'{user}' is not a sign-in name or an object ID.", new Dictionary<string, object?> { ["user"] = DialogTarget.Trim() }));
                return false;
            }

            if (state is null)
            {
                _lastReadFailed = true;
                DialogPreview = Blocked(StatusMessage);
                return false;
            }

            Show(state);
            return Prepare(state);
        }

        private bool Prepare(CallerIdState state)
        {
            InvalidateCheck();
            int? rank = null;
            if (IsGroupTarget && !string.IsNullOrWhiteSpace(DialogRank))
            {
                if (!int.TryParse(DialogRank.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                {
                    DialogPreview = Blocked(GetText(UiTextKey.CallerIdRankInvalid, "The rank is a whole number, 1 is the strongest."));
                    return false;
                }

                rank = value;
            }

            var policy = PolicyIndex > 0 && PolicyIndex < PolicyChoices.Count ? PolicyChoices[PolicyIndex] : null;
            var plan = CallerIdPolicies.Assess(state, policy, rank);
            var lines = new List<string> { CurrentText(state) };
            lines.AddRange(plan.Steps.Select(StepText));
            lines.AddRange(plan.Warnings.Select(warning => WarningText(warning, plan)));
            if (plan.Blockers.Count > 0)
            {
                lines.Add(Blocked(string.Join(" ", plan.Blockers.Select(blocker => BlockerText(state, blocker)))));
            }
            else if (plan.NoChange)
            {
                lines.Add(GetText(UiTextKey.CallerIdPreviewNoChange, "The tenant has this already. There is nothing to save."));
            }
            else
            {
                lines.Add(GetText(UiTextKey.CallerIdPreviewReady, "Ready. Apply shows the script before it runs."));
                _checked = plan;
                _approvedState = CallerIdPolicies.ApprovedState(plan);
                CanApply = true;
            }

            DialogPreview = string.Join(Environment.NewLine, lines);
            return plan.Blockers.Count == 0;
        }

        private string ShowsText(CallerIdPolicy policy) => policy.Substitute.ToLowerInvariant() switch
        {
            "anonymous" => GetText(UiTextKey.CallerIdShowsAnonymous, "No number (anonymous)"),
            "lineuri" => GetText(UiTextKey.CallerIdShowsLineUri, "The user's own number"),
            "resource" => GetText(UiTextKey.CallerIdShowsResource, "The number of a resource account"),
            "service" => GetText(UiTextKey.CallerIdShowsService, "A service number (retired)"),
            _ => policy.Substitute
        };

        private string NumberText(CallerIdPolicy policy)
        {
            if (string.Equals(policy.Substitute, "Resource", StringComparison.OrdinalIgnoreCase))
            {
                var account = policy.ResourceAccountUpn.Length > 0 ? policy.ResourceAccountUpn : policy.ResourceAccountId;
                var number = policy.ResourceAccountNumber.Length > 0
                    ? (policy.ResourceAccountNumber.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ? policy.ResourceAccountNumber[4..] : policy.ResourceAccountNumber)
                    : GetText(UiTextKey.CallerIdNoNumber, "no number");
                return account.Length == 0 ? number : $"{number} · {account}";
            }

            return string.Equals(policy.Substitute, "Service", StringComparison.OrdinalIgnoreCase) ? policy.ServiceNumber : string.Empty;
        }

        private string FindingText(CallerIdFinding finding)
        {
            var policy = _state?.Find(finding.Policy);
            var values = new Dictionary<string, object?>
            {
                ["policy"] = finding.Policy,
                ["account"] = policy is null ? string.Empty : policy.ResourceAccountUpn.Length > 0 ? policy.ResourceAccountUpn : policy.ResourceAccountId
            };
            return finding.Code switch
            {
                "resourceAccountMissing" => GetText(UiTextKey.CallerIdFindingResourceAccountMissing, "'{policy}' should show the number of a resource account, but the account is missing. Calls show no number of the policy.", values),
                "resourceAccountWithoutNumber" => GetText(UiTextKey.CallerIdFindingResourceAccountWithoutNumber, "'{policy}' shows the number of {account}, which has no phone number.", values),
                "legacyServiceSubstitute" => GetText(UiTextKey.CallerIdFindingLegacyService, "'{policy}' uses the retired service number. Change it to a resource account with the number in the Teams admin center.", values),
                "policyMissing" => GetText(UiTextKey.CallerIdFindingPolicyMissing, "A group is given the policy '{policy}', which does not exist.", values),
                _ => finding.Message
            };
        }

        private string WarningText(CallerIdFinding warning, CallerIdPlan plan)
        {
            var target = plan.State.Target;
            var group = target?.GroupSources.OrderBy(source => source.Rank <= 0 ? int.MaxValue : source.Rank).FirstOrDefault();
            return warning.Code switch
            {
                "groupDelay" => GetText(UiTextKey.CallerIdGroupDelay, CallerIdPolicies.GroupDelayNote),
                "groupGap" => GetText(UiTextKey.CallerIdWarningGroupGap, warning.Message, new Dictionary<string, object?>
                {
                    ["policy"] = warning.Policy,
                    ["rank"] = plan.Steps.LastOrDefault()?.RestoreRank ?? 0
                }),
                "groupPolicyApplies" => GetText(UiTextKey.CallerIdWarningGroupPolicyApplies, warning.Message, new Dictionary<string, object?>
                {
                    ["policy"] = warning.Policy,
                    ["group"] = group is null ? string.Empty : group.GroupName.Length > 0 ? group.GroupName : group.GroupId,
                    ["rank"] = group?.Rank ?? 0
                }),
                _ => FindingText(warning)
            };
        }

        private string EffectiveText(CallerIdState state, CallerIdEffective effective)
        {
            var target = state.Target!;
            var values = new Dictionary<string, object?>
            {
                ["user"] = target.DisplayName.Length > 0 ? target.DisplayName : target.UserPrincipalName,
                ["policy"] = effective.Policy,
                ["group"] = effective.GroupName.Length > 0 ? effective.GroupName : effective.GroupId,
                ["rank"] = target.GroupSources.FirstOrDefault(source => string.Equals(source.GroupId, effective.GroupId, StringComparison.OrdinalIgnoreCase))?.Rank ?? 0,
                ["shows"] = effective.Details is null ? string.Empty : ShowsText(effective.Details) + (NumberText(effective.Details) is { Length: > 0 } number ? " (" + number + ")" : string.Empty)
            };
            var lines = new List<string>
            {
                GetText(UiTextKey.CallerIdEffectiveResult, "{user} gets the policy '{policy}'. Calls show: {shows}.", values),
                effective.Source switch
                {
                    "direct" => GetText(UiTextKey.CallerIdEffectiveDirect, "It is assigned to the user directly, which wins over every group.", values),
                    "group" => GetText(UiTextKey.CallerIdEffectiveGroup, "It comes from the group {group} (rank {rank}).", values),
                    "global" => GetText(UiTextKey.CallerIdEffectiveGlobal, "Nothing is assigned to the user directly or through a group, so the Global policy applies.", values),
                    _ => GetText(UiTextKey.CallerIdEffectiveUnknown, "Teams lists no assignment that gives it.", values)
                }
            };
            if (target.GroupSources.Count > 1 || (effective.Source == "direct" && target.GroupSources.Count > 0))
            {
                lines.Add(GetText(
                    UiTextKey.CallerIdEffectiveOtherGroups,
                    "Group assignments that reach the user: {groups}",
                    new Dictionary<string, object?>
                    {
                        ["groups"] = string.Join(", ", target.GroupSources.Select(source => $"{(source.GroupName.Length > 0 ? source.GroupName : source.GroupId)}: {source.PolicyName} ({source.Rank})"))
                    }));
            }

            return string.Join(Environment.NewLine, lines);
        }

        private string CurrentText(CallerIdState state)
        {
            var target = state.Target;
            if (target is null || !target.Found)
            {
                return string.Empty;
            }

            if (target.Kind == CallerIdPolicies.User)
            {
                var name = target.DisplayName.Length > 0 ? $"{target.DisplayName} ({target.UserPrincipalName})" : target.UserPrincipalName;
                return target.DirectPolicy.Length > 0
                    ? GetText(UiTextKey.CallerIdCurrentUserDirect, "{target} has the policy '{policy}' directly.", new Dictionary<string, object?> { ["target"] = name, ["policy"] = target.DirectPolicy })
                    : GetText(UiTextKey.CallerIdCurrentUserNone, "{target} has no direct assignment; Teams applies '{policy}'.", new Dictionary<string, object?>
                    {
                        ["target"] = name,
                        ["policy"] = target.EffectivePolicy.Length > 0 ? target.EffectivePolicy : CallerIdPolicies.GlobalName
                    });
            }

            var existing = state.GroupAssignments.FirstOrDefault(item => string.Equals(item.GroupId, target.Id, StringComparison.OrdinalIgnoreCase));
            return existing is null
                ? GetText(UiTextKey.CallerIdCurrentGroupNone, "The group {target} has no caller ID policy.", new Dictionary<string, object?> { ["target"] = target.DisplayName })
                : GetText(UiTextKey.CallerIdCurrentGroup, "The group {target} has the policy '{policy}' at rank {rank}.", new Dictionary<string, object?>
                {
                    ["target"] = target.DisplayName,
                    ["policy"] = existing.PolicyName,
                    ["rank"] = existing.Rank
                });
        }

        private string StepText(CallerIdStep step) => step.Action switch
        {
            CallerIdPolicies.GrantUser when step.Policy.Length > 0 => GetText(UiTextKey.CallerIdStepGrantUser, "Assign '{policy}' to the user directly.", new Dictionary<string, object?> { ["policy"] = step.Policy }),
            CallerIdPolicies.GrantUser => GetText(UiTextKey.CallerIdStepRemoveUser, "Remove the direct assignment of the user."),
            CallerIdPolicies.RemoveGroup => GetText(UiTextKey.CallerIdStepRemoveGroup, "Remove the group assignment."),
            _ => GetText(UiTextKey.CallerIdStepAddGroup, "Give '{policy}' to the group at rank {rank}.", new Dictionary<string, object?> { ["policy"] = step.Policy, ["rank"] = step.Rank })
        };

        private string BlockerText(CallerIdState state, HolidayBlocker blocker) => blocker.Code switch
        {
            "targetNotFound" => GetText(UiTextKey.CallerIdBlockedTargetNotFound, "'{target}' was not found. {details}", new Dictionary<string, object?> { ["target"] = state.Target?.Input, ["details"] = state.Target?.Problem }),
            "policyNotFound" => GetText(UiTextKey.CallerIdBlockedPolicyNotFound, "The policy does not exist. Load the policies again."),
            "rank" => GetText(UiTextKey.CallerIdBlockedRank, "The rank must be from 1 to {max}.", new Dictionary<string, object?>
            {
                ["max"] = state.GroupAssignments.Count(item => !string.Equals(item.GroupId, state.Target?.Id, StringComparison.OrdinalIgnoreCase)) + 1
            }),
            "rankForUser" or "rankForRemoval" => GetText(UiTextKey.CallerIdBlockedRankNotUsed, "A rank is only for giving a policy to a group. Leave it empty."),
            "globalForGroup" => GetText(UiTextKey.CallerIdBlockedGlobalForGroup, "The Global policy cannot be given to a group. Choose no policy to remove the group assignment."),
            _ => blocker.Message
        };

        private string Blocked(string? details)
            => GetText(UiTextKey.PhoneNumbersPreviewBlocked, "Cannot be done: {details}", new Dictionary<string, object?> { ["details"] = details ?? string.Empty });
    }
}
