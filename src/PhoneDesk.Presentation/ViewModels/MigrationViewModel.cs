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
    /// <summary>How many objects of one kind a migration package holds.</summary>
    public sealed class MigrationCountRow
    {
        public string Label { get; init; } = string.Empty;
        public string Value { get; init; } = string.Empty;
    }

    /// <summary>One object of a package and what the import does with it.</summary>
    public sealed class MigrationImportRow
    {
        public string ObjectType { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Action { get; init; } = string.Empty;
        public bool IsBlocked { get; init; }
    }

    /// <summary>Something a person must decide before or after the objects are created in the target tenant.</summary>
    public sealed class MigrationOpenPointRow
    {
        public string ObjectType { get; init; } = string.Empty;
        public string ObjectName { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
    }

    /// <summary>
    /// The migration of a phone system from one tenant to another: the export of the source tenant
    /// as a package (one JSON file and the audio files), and the import of a package into the
    /// connected tenant. The export only reads, so it also runs in a read-only window; the import
    /// is not offered there. The scripts, the comparison and the open points come from
    /// <see cref="MigrationExport"/>, <see cref="MigrationPackage"/> and <see cref="MigrationImport"/>,
    /// the same code the MCP server uses.
    /// </summary>
    public partial class MigrationViewModel : ViewModelBase
    {
        private readonly IPortabilityFileService? _files;
        private readonly TenantAccessMode _accessMode;

        public ObservableCollection<MigrationCountRow> Contents { get; } = new();

        public ObservableCollection<MigrationOpenPointRow> OpenPoints { get; } = new();

        [ObservableProperty]
        private bool _hasPackage;

        [ObservableProperty]
        private bool _isConnected;

        [ObservableProperty]
        private string _sourceTenant = string.Empty;

        [ObservableProperty]
        private string _packageFolder = string.Empty;

        [ObservableProperty]
        private string _openPointsHeader = string.Empty;

        public MigrationViewModel(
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
            ITranslationService? translationService = null,
            IPortabilityFileService? portabilityFileService = null,
            TenantAccessMode? accessMode = null)
            : base(powerShellContextService, powerShellCommandService, loggingService,
                  sessionManager, navigationService, errorHandlingService, validationService, sharedStateService, dialogService, auditLog, translationService)
        {
            _files = portabilityFileService;
            _accessMode = accessMode ?? TenantAccessMode.ReadWrite;
            IsConnected = BothConnected();
        }

        public bool ShowConnectHint => !IsConnected;
        public bool HasOpenPoints => OpenPoints.Count > 0;
        public bool ShowNoOpenPoints => HasPackage && OpenPoints.Count == 0;

        partial void OnHasPackageChanged(bool value)
        {
            OnPropertyChanged(nameof(ShowNoOpenPoints));
        }

        partial void OnIsConnectedChanged(bool value) => OnPropertyChanged(nameof(ShowConnectHint));

        /// <summary>Asks for a folder and writes the migration package of the connected tenant into a new folder there.</summary>
        [RelayCommand]
        private async Task ExportAsync()
        {
            IsConnected = BothConnected();
            if (!IsConnected || _files is null)
            {
                StatusMessage = GetText(
                    UiTextKey.MigrationConnectHint,
                    "Connect to Microsoft Teams and Microsoft Graph on the Readiness Check page first.");
                return;
            }

            var folder = await _files.PickFolderAsync(
                GetText(UiTextKey.MigrationFolderTitle, "Choose the folder for the migration package"));
            if (string.IsNullOrWhiteSpace(folder))
            {
                return;
            }

            await ExportToAsync(folder);
        }

        [RelayCommand]
        private void OpenReadiness() => NavigateTo(ConstantsService.Pages.GetStarted);

        /// <summary>
        /// Reads the connected tenant and writes the package into a new folder under
        /// <paramref name="parentFolder"/>. Nothing is left there when a read fails.
        /// </summary>
        public async Task<MigrationExportResult?> ExportToAsync(string parentFolder)
        {
            try
            {
                IsBusy = true;
                StatusMessage = GetText(UiTextKey.MigrationExportingStatus, "Reading the tenant and writing the package...");
                var result = await MigrationExport.ExportAsync(
                    (script, operation) => ExecutePowerShellCommandAsync(script, null, operation, allowThrottleRetry: true),
                    parentFolder,
                    DateTimeOffset.UtcNow,
                    _sessionManager.TenantId);
                Show(result);
                StatusMessage = GetText(
                    UiTextKey.MigrationDoneStatus,
                    "The migration package is written. Open points: {count}.",
                    new Dictionary<string, object?> { ["count"] = result.Document.OpenPoints.Count });
                return result;
            }
            catch (Exception ex)
            {
                StatusMessage = GetText(
                    UiTextKey.MigrationFailedStatus,
                    "No migration package was written: {error}",
                    new Dictionary<string, object?> { ["error"] = ex.Message });
                LogException(nameof(ExportToAsync), ex);
                return null;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>Shows a package without a tenant, for the headless renders of the page.</summary>
        public void ShowPackageForDisplay(MigrationExportResult result)
        {
            IsConnected = true;
            Show(result);
            StatusMessage = GetText(
                UiTextKey.MigrationDoneStatus,
                "The migration package is written. Open points: {count}.",
                new Dictionary<string, object?> { ["count"] = result.Document.OpenPoints.Count });
        }

        private bool BothConnected() => _sessionManager.TeamsConnected && _sessionManager.GraphConnected;

        private void Show(MigrationExportResult result)
        {
            HasComparison = false;
            var document = result.Document;
            var summary = result.Summary;
            SourceTenant = GetText(
                UiTextKey.MigrationSourceLabel,
                "Source tenant: {name} ({id})",
                new Dictionary<string, object?>
                {
                    ["name"] = string.IsNullOrWhiteSpace(document.Source.Name) ? document.Source.Domains.FirstOrDefault() ?? string.Empty : document.Source.Name,
                    ["id"] = document.Source.TenantId
                });
            PackageFolder = result.Folder;

            Contents.Clear();
            AddCount(UiTextKey.MigrationCountAutoAttendants, "Auto attendants", summary.AutoAttendants);
            AddCount(UiTextKey.MigrationCountCallQueues, "Call queues", summary.CallQueues);
            AddCount(UiTextKey.MigrationCountResourceAccounts, "Resource accounts", summary.ResourceAccounts);
            AddCount(UiTextKey.MigrationCountSchedules, "Schedules", summary.Schedules);
            AddCount(UiTextKey.MigrationCountGroups, "Groups", summary.Groups);
            AddCount(UiTextKey.MigrationCountUsers, "Users", summary.Users);
            Contents.Add(new MigrationCountRow
            {
                Label = GetText(UiTextKey.MigrationCountAudioFiles, "Audio files"),
                Value = summary.AudioFiles == summary.AudioFilesDownloaded
                    ? summary.AudioFiles.ToString(System.Globalization.CultureInfo.CurrentCulture)
                    : GetText(
                        UiTextKey.MigrationAudioCount,
                        "{downloaded} of {total}",
                        new Dictionary<string, object?> { ["downloaded"] = summary.AudioFilesDownloaded, ["total"] = summary.AudioFiles })
            });

            OpenPoints.Clear();
            foreach (var point in document.OpenPoints)
            {
                OpenPoints.Add(new MigrationOpenPointRow
                {
                    ObjectType = TypeText(point.ObjectType),
                    ObjectName = point.ObjectName,
                    Text = PointText(point)
                });
            }

            OpenPointsHeader = GetText(
                UiTextKey.MigrationOpenPointsHeader,
                "Open points ({count})",
                new Dictionary<string, object?> { ["count"] = OpenPoints.Count });
            HasPackage = true;
            OnPropertyChanged(nameof(HasOpenPoints));
            OnPropertyChanged(nameof(ShowNoOpenPoints));
        }

        private void AddCount(UiTextKey key, string fallback, int value)
            => Contents.Add(new MigrationCountRow
            {
                Label = GetText(key, fallback),
                Value = value.ToString(System.Globalization.CultureInfo.CurrentCulture)
            });

        private string TypeText(string type) => type switch
        {
            MigrationPackage.AutoAttendantType => GetText(UiTextKey.MigrationObjectAutoAttendant, "Auto attendant"),
            MigrationPackage.CallQueueType => GetText(UiTextKey.MigrationObjectCallQueue, "Call queue"),
            MigrationPackage.ResourceAccountType => GetText(UiTextKey.MigrationObjectResourceAccount, "Resource account"),
            MigrationPackage.GroupType => GetText(UiTextKey.MigrationObjectGroup, "Group"),
            MigrationPackage.UserType => GetText(UiTextKey.MigrationObjectUser, "User"),
            MigrationPackage.AudioFileType => GetText(UiTextKey.MigrationObjectAudioFile, "Audio file"),
            MigrationImport.ScheduleKind => GetText(UiTextKey.MigrationObjectSchedule, "Schedule"),
            _ => type
        };

        private string PointText(MigrationOpenPoint point)
        {
            var detail = new Dictionary<string, object?> { ["detail"] = point.Detail };
            return point.Code switch
            {
                MigrationPackage.PhoneNumberNotCopied => GetText(
                    UiTextKey.MigrationPointPhoneNumberNotCopied,
                    "Has the number {detail}. A number is not copied: assign a number in the target tenant.", detail),
                MigrationPackage.ExternalNumber => GetText(
                    UiTextKey.MigrationPointExternalNumber,
                    "Sends calls to the phone number {detail}. Check that the number is right for the target tenant.", detail),
                MigrationPackage.UserNotFound => GetText(
                    UiTextKey.MigrationPointUserNotFound,
                    "Names the user {detail}. This user does not exist and is left out.", detail),
                MigrationPackage.GroupNotFound => GetText(
                    UiTextKey.MigrationPointGroupNotFound,
                    "Names the group {detail}. This group does not exist and is left out.", detail),
                MigrationPackage.AudioNotDownloaded => GetText(
                    UiTextKey.MigrationPointAudioNotDownloaded,
                    "Could not be downloaded ({detail}). The objects that use it are created without this audio.", detail),
                MigrationPackage.ChannelAgents => GetText(
                    UiTextKey.MigrationPointChannelAgents,
                    "Takes its agents from a Teams channel ({detail}). A voice-enabled channel is not created: set the agents in the target tenant.", detail),
                MigrationPackage.SettingsNotMigrated => GetText(
                    UiTextKey.MigrationPointSettingsNotMigrated,
                    "Has settings that are not created again: {detail}.", detail),
                MigrationPackage.TargetNotInPackage => GetText(
                    UiTextKey.MigrationPointTargetNotInPackage,
                    "Sends calls to {detail}. This target is not in the package.", detail),
                MigrationPackage.ResourceAccountUnused => GetText(
                    UiTextKey.MigrationPointResourceAccountUnused,
                    "Serves no auto attendant and no call queue."),
                MigrationPackage.ResourceAccountDetailsNotRead => GetText(
                    UiTextKey.MigrationPointResourceAccountDetailsNotRead,
                    "Was not found in the directory, so its usage location and licenses are not known. Set them in the target tenant."),
                _ => MigrationPackage.Describe(point)
            };
        }
    

        // ---- import ----------------------------------------------------------------------------

        /// <summary>The objects of the package and what the import does with each.</summary>
        public ObservableCollection<MigrationImportRow> ImportItems { get; } = new();

        /// <summary>What blocks the import, what it leaves out, and the open points of the package.</summary>
        public ObservableCollection<MigrationOpenPointRow> ImportPoints { get; } = new();

        public ObservableCollection<MigrationCountRow> ImportCounts { get; } = new();

        [ObservableProperty]
        private bool _hasComparison;

        [ObservableProperty]
        private string _importFolder = string.Empty;

        [ObservableProperty]
        private string _importRoute = string.Empty;

        [ObservableProperty]
        private string _namePrefix = string.Empty;

        [ObservableProperty]
        private string _domainMap = string.Empty;

        [ObservableProperty]
        private string _importItemsHeader = string.Empty;

        [ObservableProperty]
        private string _importPointsHeader = string.Empty;

        [ObservableProperty]
        private bool _canCreate;

        private MigrationImportPlan? _plan;

        /// <summary>A read-only window only exports: the import is not offered there.</summary>
        public bool CanImport => !_accessMode.ReadOnly;

        public bool HasImportPoints => ImportPoints.Count > 0;

        /// <summary>Asks for the folder of a package and compares it with the connected tenant.</summary>
        [RelayCommand]
        private async Task ChooseImportPackageAsync()
        {
            IsConnected = BothConnected();
            if (!IsConnected || _files is null)
            {
                StatusMessage = GetText(UiTextKey.MigrationConnectHint, "Connect to Microsoft Teams and Microsoft Graph on the Readiness Check page first.");
                return;
            }

            var folder = await _files.PickFolderAsync(GetText(UiTextKey.MigrationImportFolderTitle, "Choose the folder of the migration package"));
            if (string.IsNullOrWhiteSpace(folder))
            {
                return;
            }

            ImportFolder = folder;
            await CompareAsync();
        }

        /// <summary>Reads the connected tenant and compares it with the chosen package. Only reads.</summary>
        [RelayCommand]
        public async Task<MigrationImportPlan?> CompareAsync()
        {
            if (string.IsNullOrWhiteSpace(ImportFolder))
            {
                return null;
            }

            try
            {
                IsBusy = true;
                StatusMessage = GetText(UiTextKey.MigrationComparingStatus, "Reading the target tenant...");
                var plan = await ReadPlanAsync();
                ShowPlan(plan);
                return plan;
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                _plan = null;
                CanCreate = false;
                StatusMessage = GetText(
                    UiTextKey.MigrationCompareFailedStatus,
                    "The target could not be compared: {error}",
                    new Dictionary<string, object?> { ["error"] = ex.Message });
                LogException(nameof(CompareAsync), ex);
                return null;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Creates the compared package in the connected tenant. The target is read again first: when
        /// it changed since the comparison, nothing runs and the new comparison is shown.
        /// </summary>
        [RelayCommand]
        public async Task<MigrationImportOutcome?> CreateAsync()
        {
            if (_plan is null || !_plan.CanApply)
            {
                return null;
            }

            try
            {
                IsBusy = true;
                StatusMessage = GetText(UiTextKey.MigrationComparingStatus, "Reading the target tenant...");
                var fresh = await ReadPlanAsync();
                if (!string.Equals(fresh.TargetState, _plan.TargetState, StringComparison.Ordinal))
                {
                    ShowPlan(fresh);
                    StatusMessage = GetText(UiTextKey.MigrationTargetChangedStatus, "The target changed after the check. Check the new result, then create again.");
                    return null;
                }

                var result = await ConfirmAndRunAsync(fresh);
                if (result is null)
                {
                    ShowPlan(fresh);
                    return null;
                }

                var outcome = MigrationImport.ParseOutcome(string.IsNullOrEmpty(result.RawOutput) ? result.Value : result.RawOutput);
                try
                {
                    MigrationImport.RecordOutcome(fresh, outcome);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // Not a comparison error: the objects exist, only the record of them is missing.
                    StatusMessage = GetText(
                        UiTextKey.MigrationJournalFailedStatus,
                        "The objects were created, but the import journal could not be written: {error} The next check shows them as taken.",
                        new Dictionary<string, object?> { ["error"] = ex.Message });
                    LogException(nameof(CreateAsync), ex);
                    return outcome;
                }

                var error = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? GetText(UiTextKey.MigrationImportNoOutput, "The script returned no output.")
                    : result.ErrorMessage;
                var status = !outcome.Completed && outcome.Created.Count == 0 && outcome.Done.Count == 0 && outcome.Failed.Count == 0
                    ? GetText(
                        UiTextKey.MigrationImportStoppedEarlyStatus,
                        "The run stopped before its first step ended: {error} The check below shows the target as it is now.",
                        new Dictionary<string, object?> { ["error"] = error })
                    : !outcome.Completed
                    ? GetText(
                        UiTextKey.MigrationImportStoppedStatus,
                        "The run stopped before its end: {error} What it created is recorded. Create again to finish.",
                        new Dictionary<string, object?> { ["error"] = error })
                    : outcome.Succeeded
                        ? GetText(
                            UiTextKey.MigrationImportDoneStatus,
                            "Created {count} objects. Assign the phone numbers and work through the open points.",
                            new Dictionary<string, object?> { ["count"] = outcome.Created.Count })
                    : outcome.OnlyErrorsAfterCreate
                        ? GetText(
                            UiTextKey.MigrationImportCheckStatus,
                            "Created {count} objects. Teams reported an error after it made {failed} of them: {error} Check those in Teams; nothing is left to create.",
                            new Dictionary<string, object?>
                            {
                                ["count"] = outcome.Created.Count,
                                ["failed"] = outcome.Failed.Count,
                                ["error"] = outcome.Failed.Select(problem => problem.Key + ": " + problem.Message).First()
                            })
                        : GetText(
                            UiTextKey.MigrationImportPartialStatus,
                            "{count} steps failed or were skipped: {error} Fix the cause and create again: what was created is used again.",
                            new Dictionary<string, object?>
                            {
                                ["count"] = outcome.Failed.Count + outcome.Skipped.Count,
                                ["error"] = outcome.Failed.Concat(outcome.Skipped).Select(problem => problem.Key + ": " + problem.Message).FirstOrDefault()
                                            ?? error
                            });
                try
                {
                    ShowPlan(await ReadPlanAsync());
                    StatusMessage = status;
                }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
                {
                    // The run happened: its result stays, with the reason the new check failed.
                    _plan = null;
                    CanCreate = false;
                    StatusMessage = status + " " + GetText(
                        UiTextKey.MigrationCompareFailedStatus,
                        "The target could not be compared: {error}",
                        new Dictionary<string, object?> { ["error"] = ex.Message });
                    LogException(nameof(CreateAsync), ex);
                }

                return outcome;
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                StatusMessage = GetText(
                    UiTextKey.MigrationCompareFailedStatus,
                    "The target could not be compared: {error}",
                    new Dictionary<string, object?> { ["error"] = ex.Message });
                LogException(nameof(CreateAsync), ex);
                return null;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Asks before the run. The script is one encoded plan nobody can read, so the question names
        /// the tenant and what changes instead of showing it.
        /// </summary>
        private async Task<OperationResult<string>?> ConfirmAndRunAsync(MigrationImportPlan plan)
        {
            var context = GetText(UiTextKey.MigrationImportPreview, "Migration import");
            using var scope = SessionScope.Expect(_powerShellContextService.SessionKey);
            if (_dialogService is not null && !await _dialogService.ShowConfirmationAsync(
                    WithTenant(context),
                    GetText(
                        UiTextKey.MigrationImportConfirm,
                        "{steps} steps run. They create {create} objects and add members, licenses, settings and associations, also to the {reuse} objects that exist. Users are not created and phone numbers are not copied. Continue?",
                        new Dictionary<string, object?>
                        {
                            ["steps"] = plan.PendingSteps,
                            ["create"] = plan.Count(MigrationImportAction.Create),
                            ["reuse"] = plan.Count(MigrationImportAction.Reuse)
                        })))
            {
                return null;
            }

            StatusMessage = GetText(UiTextKey.MigrationImportingStatus, "Creating the objects...");
            return await ExecutePowerShellCommandAsync(MigrationImport.GetApplyCommand(plan), null, context);
        }

        /// <summary>Shows a comparison without a tenant, for the headless renders of the page.</summary>
        public void ShowComparisonForDisplay(MigrationImportPlan plan, string folder)
        {
            IsConnected = true;
            ImportFolder = folder;
            ShowPlan(plan);
        }

        private Task<MigrationImportPlan> ReadPlanAsync()
            => MigrationImport.CompareAsync(
                (script, operation) => ExecutePowerShellCommandAsync(script, null, operation, allowThrottleRetry: true),
                ImportFolder,
                MigrationImportOptions.Parse(NamePrefix, DomainMap),
                _sessionManager.TenantId);

        private void ShowPlan(MigrationImportPlan plan)
        {
            _plan = plan;
            HasPackage = false;
            ImportRoute = GetText(
                UiTextKey.MigrationImportRoute,
                "{source} → {target}",
                new Dictionary<string, object?>
                {
                    ["source"] = string.IsNullOrWhiteSpace(plan.SourceName) ? plan.SourceTenantId : plan.SourceName,
                    ["target"] = string.IsNullOrWhiteSpace(plan.TargetName) ? plan.TargetTenantId : plan.TargetName
                });

            ImportCounts.Clear();
            AddImportCount(UiTextKey.MigrationActionCreate, "Create", plan.Count(MigrationImportAction.Create));
            AddImportCount(UiTextKey.MigrationActionReuse, "Use as it is", plan.Count(MigrationImportAction.Reuse));
            AddImportCount(UiTextKey.MigrationActionBlocked, "Blocked", plan.Count(MigrationImportAction.Blocked));

            ImportItems.Clear();
            foreach (var item in plan.Items.OrderBy(item => item.Action == MigrationImportAction.Blocked ? 0 : 1))
            {
                ImportItems.Add(new MigrationImportRow
                {
                    ObjectType = TypeText(KindType(item.Kind)),
                    Name = item.TargetName,
                    Action = item.Action switch
                    {
                        MigrationImportAction.Create => GetText(UiTextKey.MigrationActionCreate, "Create"),
                        MigrationImportAction.Reuse => GetText(UiTextKey.MigrationActionReuse, "Use as it is"),
                        _ => GetText(UiTextKey.MigrationActionBlocked, "Blocked")
                    },
                    IsBlocked = item.Action == MigrationImportAction.Blocked
                });
            }

            ImportPoints.Clear();
            foreach (var point in plan.Points.OrderBy(point => point.Blocking ? 0 : 1))
            {
                ImportPoints.Add(new MigrationOpenPointRow { ObjectType = TypeText(point.ObjectType), ObjectName = point.ObjectName, Text = ImportPointText(point) });
            }

            foreach (var point in plan.PackagePoints)
            {
                ImportPoints.Add(new MigrationOpenPointRow { ObjectType = TypeText(point.ObjectType), ObjectName = point.ObjectName, Text = PointText(point) });
            }

            ImportItemsHeader = GetText(UiTextKey.MigrationObjectsHeader, "Objects ({count})", new Dictionary<string, object?> { ["count"] = ImportItems.Count });
            ImportPointsHeader = GetText(UiTextKey.MigrationOpenPointsHeader, "Open points ({count})", new Dictionary<string, object?> { ["count"] = ImportPoints.Count });
            CanCreate = plan.CanApply;
            HasComparison = true;
            OnPropertyChanged(nameof(HasImportPoints));
            StatusMessage = plan.CanApply
                ? GetText(
                    UiTextKey.MigrationReadyStatus,
                    "Ready: {create} objects are created, {reuse} are used as they are.",
                    new Dictionary<string, object?> { ["create"] = plan.Count(MigrationImportAction.Create), ["reuse"] = plan.Count(MigrationImportAction.Reuse) })
                : plan.Blockers.Any()
                    ? GetText(
                        UiTextKey.MigrationBlockedStatus,
                        "The import cannot run. Fix the blocked objects: a name prefix frees taken names, a domain map moves sign-in names to a domain of the target.")
                    : GetText(UiTextKey.MigrationNothingToCreateStatus, "The target already has every object of the package.");
        }

        private void AddImportCount(UiTextKey key, string fallback, int value)
        {
            if (value > 0)
            {
                ImportCounts.Add(new MigrationCountRow { Label = GetText(key, fallback), Value = value.ToString(System.Globalization.CultureInfo.CurrentCulture) });
            }
        }

        private static string KindType(string kind) => kind switch
        {
            MigrationImport.AttendantKind => MigrationPackage.AutoAttendantType,
            MigrationImport.QueueKind => MigrationPackage.CallQueueType,
            MigrationImport.AccountKind => MigrationPackage.ResourceAccountType,
            MigrationImport.GroupKind => MigrationPackage.GroupType,
            MigrationImport.AudioKind => MigrationPackage.AudioFileType,
            MigrationImport.SettingsKind => MigrationPackage.AutoAttendantType,
            MigrationImport.CallerIdKind or "update" => MigrationPackage.CallQueueType,
            _ => kind
        };

        /// <summary>The point in the language of the page. Without a catalog the English text of <see cref="MigrationImport.Sentence"/> is shown.</summary>
        private string ImportPointText(MigrationImportPoint point)
        {
            if (point.Code == MigrationImport.AccountLeftOut)
            {
                var reason = ImportPointText(MigrationImport.LeftOutReason(point));
                return _translationService?.Get(UiTextKey.MigrationPointAccountLeftOut, new Dictionary<string, object?> { ["reason"] = reason })
                       ?? MigrationImport.Sentence(point);
            }

            UiTextKey? key = point.Code switch
            {
                MigrationImport.UserLeftOut => UiTextKey.MigrationPointUserLeftOut,
                MigrationImport.GroupLeftOut => UiTextKey.MigrationPointGroupLeftOut,
                MigrationImport.TargetLeftOut => UiTextKey.MigrationPointTargetLeftOut,
                MigrationImport.MemberLeftOut => UiTextKey.MigrationPointMemberLeftOut,
                MigrationImport.LicenseMissing => UiTextKey.MigrationPointLicenseMissing,
                MigrationImport.AttendantCycle => UiTextKey.MigrationPointAttendantCycle,
                MigrationImport.CallbackOff => UiTextKey.MigrationPointCallbackOff,
                MigrationImport.CreatedEarlier => UiTextKey.MigrationPointCreatedEarlier,
                MigrationImport.CreatedAfterError => UiTextKey.MigrationPointCreatedAfterError,
                MigrationImport.OtherApplication => UiTextKey.MigrationPointOtherApplication,
                MigrationImport.NameTaken => UiTextKey.MigrationPointNameTaken,
                MigrationImport.NameTakenAfterError => UiTextKey.MigrationPointNameTakenAfterError,
                MigrationImport.AccountUnused => UiTextKey.MigrationPointAccountUnused,
                MigrationImport.AccountTaken => UiTextKey.MigrationPointAccountTaken,
                MigrationImport.AccountInUse => UiTextKey.MigrationPointAccountInUse,
                MigrationImport.DomainMissing => UiTextKey.MigrationPointDomainMissing,
                MigrationImport.GroupAmbiguous => UiTextKey.MigrationPointGroupAmbiguous,
                MigrationImport.GroupNotCreatable => UiTextKey.MigrationPointGroupNotCreatable,
                MigrationImport.ScheduleType => UiTextKey.MigrationPointScheduleType,
                _ => null
            };
            var sentence = MigrationImport.Sentence(point);
            return key is null ? sentence : _translationService?.Get(key.Value, new Dictionary<string, object?> { ["detail"] = point.Detail }) ?? sentence;
        }
    }
}
