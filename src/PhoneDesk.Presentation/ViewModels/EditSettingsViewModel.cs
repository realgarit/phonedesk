using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoneDesk.Localization;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace PhoneDesk.ViewModels
{
    /// <summary>One setting of the object on the page: what the tenant holds, and what the operator wants.</summary>
    public partial class EditFieldRow : ObservableObject
    {
        public string Key { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public string Help { get; init; } = string.Empty;
        public bool IsChoice { get; init; }
        public bool IsText => !IsChoice && !IsLocked;
        public bool ShowChoice => IsChoice && !IsLocked;
        public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();

        /// <summary>What the field held before the operator typed: a value that still equals it is not sent.</summary>
        public string Baseline { get; set; } = string.Empty;

        /// <summary>What the tenant holds. For a queue announcement: the one of the action the page shows.</summary>
        [ObservableProperty]
        private string _current = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsText), nameof(ShowChoice))]
        private bool _isLocked;

        [ObservableProperty]
        private string _lockReason = string.Empty;

        [ObservableProperty]
        private string _newValue = string.Empty;
    }

    /// <summary>
    /// Changes to a call queue or an auto attendant that exists. The page reads the object, shows
    /// each setting with its current value, lists what would change, and saves only that. The
    /// rules and scripts come from <see cref="ObjectEdit"/>, the same code the MCP server uses.
    /// </summary>
    public partial class EditSettingsViewModel : ViewModelBase
    {
        private EditObjectState? _state;
        private EditAssessment? _checked;
        private string? _approvedState;

        public ObservableCollection<EditFieldRow> Fields { get; } = new();

        /// <summary>0 for a call queue, 1 for an auto attendant.</summary>
        [ObservableProperty]
        private int _kindIndex;

        [ObservableProperty]
        private string _objectName = string.Empty;

        [ObservableProperty]
        private string _loadedTitle = string.Empty;

        [ObservableProperty]
        private string _notes = string.Empty;

        [ObservableProperty]
        private string _summary = string.Empty;

        [ObservableProperty]
        private bool _canApply;

        public EditSettingsViewModel(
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
            // The call queue or auto attendant page sent the operator here with an object.
            if (sharedStateService?.EditRequest is { } request)
            {
                sharedStateService.EditRequest = null;
                KindIndex = request.Kind == EditObjectKind.AutoAttendant ? 1 : 0;
                ObjectName = request.Name;
            }
        }

        private EditObjectKind Kind => KindIndex == 1 ? EditObjectKind.AutoAttendant : EditObjectKind.CallQueue;

        public bool IsLoaded => _state is not null;
        public bool ShowEmptyState => _state is null;
        public bool HasNotes => !string.IsNullOrEmpty(Notes);
        public bool HasSummary => !string.IsNullOrEmpty(Summary);

        partial void OnNotesChanged(string value) => OnPropertyChanged(nameof(HasNotes));
        partial void OnSummaryChanged(string value) => OnPropertyChanged(nameof(HasSummary));

        // Another object or kind makes what is on the page stale.
        partial void OnKindIndexChanged(int value) => Clear();
        partial void OnObjectNameChanged(string value) => InvalidateCheck();

        private void Clear()
        {
            _state = null;
            Fields.Clear();
            LoadedTitle = string.Empty;
            Notes = string.Empty;
            InvalidateCheck();
            OnPropertyChanged(nameof(IsLoaded));
            OnPropertyChanged(nameof(ShowEmptyState));
        }

        private void InvalidateCheck()
        {
            _checked = null;
            _approvedState = null;
            CanApply = false;
            Summary = string.Empty;
        }

        /// <summary>Reads the object and shows its settings. Changes nothing.</summary>
        [RelayCommand]
        private Task LoadAsync() => RunBusyAsync(async () =>
        {
            var state = await ReadAsync();
            if (state is not null)
            {
                Show(state);
                StatusMessage = GetText(UiTextKey.EditSettingsLoadedStatus, "Read from the tenant. Change the values you want, then select Check.");
            }
        }, nameof(LoadAsync));

        /// <summary>Lists what would change. Sends nothing.</summary>
        [RelayCommand]
        private void Check()
        {
            if (_state is null)
            {
                StatusMessage = GetText(UiTextKey.EditSettingsReadFirstStatus, "Read the object first.");
                return;
            }

            ShowAssessment(ObjectEdit.Assess(_state, Wanted()));
        }

        /// <summary>
        /// Reads the object again and saves only when it still holds what the check compared with.
        /// Then it reads once more and reports each setting from that read.
        /// </summary>
        [RelayCommand]
        private Task ApplyAsync() => RunBusyAsync(async () =>
        {
            if (_checked is null || _approvedState is null)
            {
                return;
            }

            var wanted = Wanted();
            var fresh = await ReadAsync();
            if (fresh is null)
            {
                return;
            }

            var assessment = ObjectEdit.Assess(fresh, wanted);
            if (!string.Equals(_approvedState, ObjectEdit.ApprovedState(assessment), StringComparison.Ordinal))
            {
                // Someone changed the object since the check: the operator sees the new values first.
                Show(fresh, wanted);
                ShowAssessment(assessment);
                StatusMessage = GetText(
                    UiTextKey.EditSettingsChangedStatus,
                    "The object changed in the tenant after the check. Nothing was saved. Read the new list of changes, then apply again.");
                return;
            }

            var result = await PreviewAndExecuteAsync(
                ObjectEdit.GetApplyCommand(assessment),
                GetText(UiTextKey.EditSettingsPreviewTitle, "Change {name}", new Dictionary<string, object?> { ["name"] = fresh.Name }));
            if (result is null)
            {
                return;
            }

            var scriptOutput = string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput;
            var outcomes = ObjectEdit.ParseOutcome(assessment, scriptOutput);
            var after = await ReadAsync();
            var open = after is null ? null : ObjectEdit.NotAsWanted(assessment, after, scriptOutput).Select(change => change.Key).ToHashSet(StringComparer.Ordinal);
            var lines = new List<string>();
            var confirmed = 0;
            foreach (var outcome in outcomes)
            {
                var values = new Dictionary<string, object?> { ["setting"] = LabelOf(outcome.Key, outcome.Label), ["message"] = outcome.Message };
                // A setting counts as saved only when the script said so and a new read shows it.
                // Without that read nothing is confirmed.
                if (!outcome.Saved)
                {
                    lines.Add(GetText(UiTextKey.EditSettingsOutcomeFailed, "Not saved: {setting} ({message})", values));
                }
                else if (open is null)
                {
                    lines.Add(GetText(UiTextKey.EditSettingsOutcomeUnverified, "Sent, but not confirmed because the object could not be read again: {setting}", values));
                }
                else if (open.Contains(outcome.Key))
                {
                    lines.Add(GetText(UiTextKey.EditSettingsOutcomeNotShown, "Sent, but the tenant does not show it yet: {setting}", values));
                }
                else
                {
                    confirmed++;
                    lines.Add(GetText(UiTextKey.EditSettingsOutcomeSaved, "Saved: {setting}", values));
                }
            }

            if (after is not null)
            {
                Show(after);
            }

            Summary = string.Join(Environment.NewLine, lines);
            StatusMessage = after is null
                ? GetText(
                    UiTextKey.EditSettingsUnverifiedStatus,
                    "The change was sent, but the object could not be read again, so the result is not confirmed. Read the object to see what it holds.")
                : GetText(
                    UiTextKey.EditSettingsDoneStatus,
                    "{saved} of {total} settings saved.",
                    new Dictionary<string, object?> { ["saved"] = confirmed, ["total"] = outcomes.Count });
        }, nameof(ApplyAsync));

        /// <summary>Shows an object without a tenant, for the headless renders of the page.</summary>
        public void ShowForDisplay(EditObjectState state, IReadOnlyDictionary<string, string?> wanted)
        {
            Show(state, wanted);
            ShowAssessment(ObjectEdit.Assess(state, Wanted()));
        }

        private async Task<EditObjectState?> ReadAsync()
        {
            try
            {
                var result = await ExecutePowerShellCommandAsync(
                    ObjectEdit.GetReadCommand(Kind, ObjectName), null, "ReadObjectSettings", allowThrottleRetry: true);
                return ObjectEdit.Parse(Kind, string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
            }
            catch (Exception ex) when (ex is System.IO.InvalidDataException or ArgumentException)
            {
                StatusMessage = GetText(
                    UiTextKey.EditSettingsReadFailedStatus,
                    "The object could not be read: {details}",
                    new Dictionary<string, object?> { ["details"] = ex.Message });
                return null;
            }
        }

        /// <summary>The settings the operator changed, as the MCP tool gets them: an untouched field is not sent.</summary>
        private Dictionary<string, string?> Wanted()
            => Fields.Where(row => !row.IsLocked && !string.Equals(row.NewValue, row.Baseline, StringComparison.Ordinal))
                .ToDictionary(row => row.Key, row => (string?)row.NewValue, StringComparer.Ordinal);

        private void Show(EditObjectState state, IReadOnlyDictionary<string, string?>? keep = null)
        {
            _state = state;
            Fields.Clear();
            foreach (var field in ObjectEdit.Fields(state.Kind))
            {
                var locked = state.Locked.TryGetValue(field.Key, out var reason);
                if (!locked && !state.Values.ContainsKey(field.Key))
                {
                    continue;
                }

                var current = locked ? string.Empty : state.Values[field.Key];
                var row = new EditFieldRow
                {
                    Key = field.Key,
                    Label = LabelOf(field.Key, field.Label),
                    Help = HelpOf(field.Key, field.Help),
                    Current = current,
                    IsChoice = field.Type is EditFieldType.Choice or EditFieldType.Bool,
                    Choices = field.Type == EditFieldType.Bool ? new[] { "true", "false" } : field.Choices,
                    IsLocked = locked,
                    LockReason = LockText(reason),
                    Baseline = current,
                    NewValue = keep is not null && keep.TryGetValue(field.Key, out var kept) && kept is not null ? kept : current
                };
                row.PropertyChanged += (_, args) =>
                {
                    InvalidateCheck();
                    if (args.PropertyName == nameof(EditFieldRow.NewValue) && state.Kind == EditObjectKind.CallQueue && ExitOf(row.Key) is { } exit)
                    {
                        RefreshPrompt(exit);
                    }
                };
                Fields.Add(row);
            }

            if (state.Kind == EditObjectKind.CallQueue)
            {
                RefreshPrompt("overflow");
                RefreshPrompt("timeout");
            }

            LoadedTitle = state.Name;
            Notes = string.Join(Environment.NewLine, state.Notes);
            InvalidateCheck();
            OnPropertyChanged(nameof(IsLoaded));
            OnPropertyChanged(nameof(ShowEmptyState));
        }

        private void ShowAssessment(EditAssessment assessment)
        {
            _checked = assessment;
            _approvedState = ObjectEdit.ApprovedState(assessment);
            var lines = new List<string>();
            foreach (var blocker in assessment.Blockers)
            {
                lines.Add(GetText(UiTextKey.EditSettingsBlockedLine, "Cannot be done: {details}", new Dictionary<string, object?> { ["details"] = BlockerText(blocker) }));
            }

            foreach (var change in assessment.Changes)
            {
                lines.Add(GetText(
                    UiTextKey.EditSettingsChangeLine,
                    "{setting}: {old} → {new}",
                    new Dictionary<string, object?>
                    {
                        ["setting"] = LabelOf(change.Key, change.Label),
                        ["old"] = change.Old.Length == 0 ? GetText(UiTextKey.EditSettingsEmptyValue, "(empty)") : change.Old,
                        ["new"] = change.New.Length == 0 ? GetText(UiTextKey.EditSettingsEmptyValue, "(empty)") : change.New
                    }));
            }

            foreach (var warning in assessment.WarningDetails)
            {
                lines.Add(warning.Code switch
                {
                    "sharedSchedule" => GetText(UiTextKey.EditSettingsWarningSharedSchedule, warning.Message),
                    "phoneNetwork" => GetText(UiTextKey.EditSettingsWarningPhoneNetwork, warning.Message),
                    "promptKindAtRun" => GetText(UiTextKey.EditSettingsWarningPromptKindAtRun, warning.Message, FieldValues(warning.Field)),
                    "storedPromptAudio" => GetText(UiTextKey.EditSettingsWarningStoredPromptAudio, warning.Message, FieldValues(warning.Field)),
                    "storedPrompt" => GetText(UiTextKey.EditSettingsWarningStoredPrompt, warning.Message, StoredValues(warning)),
                    _ => warning.Message
                });
            }
            if (assessment.Changes.Count == 0 && assessment.Blockers.Count == 0)
            {
                lines.Add(GetText(UiTextKey.EditSettingsNoChanges, "Nothing differs from the tenant. There is nothing to save."));
            }

            Summary = string.Join(Environment.NewLine, lines);
            CanApply = assessment.CanApply;
            StatusMessage = GetText(
                UiTextKey.EditSettingsCheckedStatus,
                "{count} setting(s) would change. Apply shows the script before it runs.",
                new Dictionary<string, object?> { ["count"] = assessment.Changes.Count });
        }

        private string Suffix(string key) => (Kind == EditObjectKind.CallQueue ? "Cq" : "Aa") + char.ToUpperInvariant(key[0]) + key[1..];

        private static string? ExitOf(string key) => key switch
        {
            "overflowAction" or "overflowTarget" => "overflow",
            "timeoutAction" or "timeoutTarget" => "timeout",
            _ => null
        };

        /// <summary>
        /// Teams keeps one announcement per action and target kind. When the operator picks another
        /// action or target, the announcement field shows the one Teams keeps for it (or its lock),
        /// unless the operator typed one already.
        /// </summary>
        private void RefreshPrompt(string exit)
        {
            var prompt = Fields.FirstOrDefault(row => row.Key == exit + "Prompt");
            if (_state is null || prompt is null)
            {
                return;
            }

            string Shown(string key) => Fields.FirstOrDefault(row => row.Key == key)?.NewValue
                ?? (_state.Values.TryGetValue(key, out var value) ? value : string.Empty);
            var view = ObjectEdit.PromptFor(_state, exit, Shown(exit + "Action"), Shown(exit + "Target"));
            var edited = !prompt.IsLocked && !string.Equals(prompt.NewValue, prompt.Baseline, StringComparison.Ordinal);
            prompt.IsLocked = view.LockReason is not null;
            prompt.LockReason = LockText(view.LockReason);
            prompt.Current = view.LockReason is null ? view.Text : string.Empty;
            prompt.Baseline = prompt.Current;
            if (!edited || prompt.IsLocked)
            {
                prompt.NewValue = prompt.Current;
            }
        }

        private Dictionary<string, object?> FieldValues(string key)
            => new() { ["field"] = key.Length == 0 ? string.Empty : LabelOf(key, key) };

        private Dictionary<string, object?> StoredValues(EditWarning warning)
        {
            var values = FieldValues(warning.Field);
            var start = warning.Message.IndexOf('"');
            var end = warning.Message.LastIndexOf('"');
            values["text"] = start >= 0 && end > start ? warning.Message[(start + 1)..end] : string.Empty;
            return values;
        }

        private string BlockerText(PhoneDesk.Operations.HolidayBlocker blocker) => blocker.Code switch
        {
            "phoneNumber" => GetText(UiTextKey.EditSettingsBlockedPhoneNumber, blocker.Message, FieldValues(blocker.Field)),
            "targetKind" => GetText(UiTextKey.EditSettingsBlockedTargetKind, blocker.Message, FieldValues(blocker.Field)),
            "promptAudio" => GetText(UiTextKey.EditSettingsBlockedPromptAudio, blocker.Message, FieldValues(blocker.Field)),
            "announcementMissing" => GetText(UiTextKey.EditSettingsBlockedAnnouncementMissing, blocker.Message, FieldValues(blocker.Field)),
            _ => blocker.Message
        };

        private string LockText(string? reason)
            => reason is null ? string.Empty
                : reason == ObjectEdit.LockPromptAudio ? GetText(UiTextKey.EditSettingsLockPromptAudio, reason)
                : reason.EndsWith(ObjectEdit.LockPromptKindUnknownEnd, StringComparison.Ordinal) ? GetText(UiTextKey.EditSettingsLockPromptKindUnknown, reason)
                : reason;

        private string LabelOf(string key, string fallback)
            => Enum.TryParse<UiTextKey>("EditLabel" + Suffix(key), out var id) ? GetText(id, fallback) : fallback;

        private string HelpOf(string key, string fallback)
            => Enum.TryParse<UiTextKey>("EditHelp" + Suffix(key), out var id) ? GetText(id, fallback) : fallback;
    }
}
