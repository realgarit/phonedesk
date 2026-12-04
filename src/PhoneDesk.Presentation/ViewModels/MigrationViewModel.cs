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

    /// <summary>Something a person must decide before or after the objects are created in the target tenant.</summary>
    public sealed class MigrationOpenPointRow
    {
        public string ObjectType { get; init; } = string.Empty;
        public string ObjectName { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
    }

    /// <summary>
    /// The migration of a phone system from one tenant to another. This version has the first part:
    /// the export of the source tenant as a package (one JSON file and the audio files). The export
    /// only reads, so it also runs in a read-only window. The read scripts, the package and the
    /// open points come from <see cref="MigrationExport"/> and <see cref="MigrationPackage"/>, the
    /// same code the MCP server uses.
    /// </summary>
    public partial class MigrationViewModel : ViewModelBase
    {
        private readonly IPortabilityFileService? _files;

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
            IPortabilityFileService? portabilityFileService = null)
            : base(powerShellContextService, powerShellCommandService, loggingService,
                  sessionManager, navigationService, errorHandlingService, validationService, sharedStateService, dialogService, auditLog, translationService)
        {
            _files = portabilityFileService;
            IsConnected = BothConnected();
        }

        public bool ShowEmptyState => !HasPackage;
        public bool ShowConnectHint => !IsConnected;
        public bool HasOpenPoints => OpenPoints.Count > 0;
        public bool ShowNoOpenPoints => HasPackage && OpenPoints.Count == 0;

        partial void OnHasPackageChanged(bool value)
        {
            OnPropertyChanged(nameof(ShowEmptyState));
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
                    "Connect to Microsoft Teams and Microsoft Graph on the Readiness Check page first. The export reads from both.");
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
                var result = await MigrationExport.ExportAsync(
                    (script, operation) => ExecutePowerShellCommandAsync(script, null, operation, allowThrottleRetry: true),
                    parentFolder,
                    DateTimeOffset.UtcNow,
                    _sessionManager.TenantId,
                    stage => StatusMessage = StageText(stage));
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

        private string StageText(MigrationExportStage stage) => stage switch
        {
            MigrationExportStage.AutoAttendants => GetText(UiTextKey.MigrationStageAutoAttendants, "Reading the auto attendants..."),
            MigrationExportStage.CallQueues => GetText(UiTextKey.MigrationStageCallQueues, "Reading the call queues..."),
            MigrationExportStage.Schedules => GetText(UiTextKey.MigrationStageSchedules, "Reading the schedules..."),
            MigrationExportStage.ResourceAccounts => GetText(UiTextKey.MigrationStageResourceAccounts, "Reading the resource accounts..."),
            MigrationExportStage.Directory => GetText(UiTextKey.MigrationStageDirectory, "Reading the users and groups..."),
            MigrationExportStage.AudioFiles => GetText(UiTextKey.MigrationStageAudioFiles, "Downloading the audio files..."),
            _ => GetText(UiTextKey.MigrationStageWriting, "Writing the package...")
        };

        private string TypeText(string type) => type switch
        {
            MigrationPackage.AutoAttendantType => GetText(UiTextKey.MigrationObjectAutoAttendant, "Auto attendant"),
            MigrationPackage.CallQueueType => GetText(UiTextKey.MigrationObjectCallQueue, "Call queue"),
            MigrationPackage.ResourceAccountType => GetText(UiTextKey.MigrationObjectResourceAccount, "Resource account"),
            MigrationPackage.GroupType => GetText(UiTextKey.MigrationObjectGroup, "Group"),
            MigrationPackage.UserType => GetText(UiTextKey.MigrationObjectUser, "User"),
            MigrationPackage.AudioFileType => GetText(UiTextKey.MigrationObjectAudioFile, "Audio file"),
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
                    "Names the user {detail}. This user does not exist or could not be read, and is left out.", detail),
                MigrationPackage.GroupNotFound => GetText(
                    UiTextKey.MigrationPointGroupNotFound,
                    "Names the group {detail}. This group does not exist or could not be read, and is left out.", detail),
                MigrationPackage.GroupMembersNotRead => GetText(
                    UiTextKey.MigrationPointGroupMembersNotRead,
                    "The members could not be read ({detail}).", detail),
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
                    "The usage location and the licenses could not be read ({detail}). Set them in the target tenant.", detail),
                _ => MigrationPackage.Describe(point)
            };
        }
    }
}
