using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneDesk.Operations;

/// <summary>
/// The phone system of one tenant, written to a folder so that it can be created again in another
/// tenant: auto attendants, call queues, resource accounts, schedules, the groups and users they
/// name, and the audio files as files beside the document. The document names the tenant it was
/// read from; a target process refuses a package from the tenant it is connected to.
/// </summary>
public sealed class MigrationPackageDocument
{
    public const string DocumentKind = "phonedesk.migration-package";
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public string Kind { get; init; } = DocumentKind;

    public DateTimeOffset ExportedAtUtc { get; init; }

    /// <summary>The version of the Microsoft Teams PowerShell module that read the objects. Its object model decides which settings exist.</summary>
    public string TeamsModuleVersion { get; init; } = string.Empty;

    public MigrationSourceTenant Source { get; init; } = new();

    public IReadOnlyList<MigrationAutoAttendant> AutoAttendants { get; init; } = Array.Empty<MigrationAutoAttendant>();

    public IReadOnlyList<MigrationCallQueue> CallQueues { get; init; } = Array.Empty<MigrationCallQueue>();

    public IReadOnlyList<MigrationResourceAccount> ResourceAccounts { get; init; } = Array.Empty<MigrationResourceAccount>();

    public IReadOnlyList<MigrationSchedule> Schedules { get; init; } = Array.Empty<MigrationSchedule>();

    public IReadOnlyList<MigrationGroup> Groups { get; init; } = Array.Empty<MigrationGroup>();

    public IReadOnlyList<MigrationUser> Users { get; init; } = Array.Empty<MigrationUser>();

    public IReadOnlyList<MigrationAudioFile> AudioFiles { get; init; } = Array.Empty<MigrationAudioFile>();

    /// <summary>What a person must decide or do by hand, as far as the source tenant alone shows it.</summary>
    public IReadOnlyList<MigrationOpenPoint> OpenPoints { get; init; } = Array.Empty<MigrationOpenPoint>();
}

public sealed class MigrationSourceTenant
{
    public string TenantId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<string> Domains { get; init; } = Array.Empty<string>();
}

public sealed class MigrationAutoAttendant
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string LanguageId { get; init; } = string.Empty;

    public string TimeZoneId { get; init; } = string.Empty;

    public string VoiceId { get; init; } = string.Empty;

    public bool VoiceResponseEnabled { get; init; }

    public string UserNameExtension { get; init; } = string.Empty;

    public MigrationCallTarget? Operator { get; init; }

    public MigrationCallFlow? DefaultCallFlow { get; init; }

    /// <summary>The call flows beside the default one: after hours and holidays.</summary>
    public IReadOnlyList<MigrationCallFlow> CallFlows { get; init; } = Array.Empty<MigrationCallFlow>();

    public IReadOnlyList<MigrationCallHandlingAssociation> CallHandlingAssociations { get; init; } = Array.Empty<MigrationCallHandlingAssociation>();

    /// <summary>Who a caller can reach by name: everybody, or the members of some groups.</summary>
    public MigrationDialScope? InclusionScope { get; init; }

    public MigrationDialScope? ExclusionScope { get; init; }

    public IReadOnlyList<string> AuthorizedUsers { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> HideAuthorizedUsers { get; init; } = Array.Empty<string>();

    /// <summary>The object IDs of the resource accounts the auto attendant answers for.</summary>
    public IReadOnlyList<string> ResourceAccountIds { get; init; } = Array.Empty<string>();

    /// <summary>Settings that have a value and are not created again by this version, by their Teams name.</summary>
    public IReadOnlyDictionary<string, string> OtherSettings { get; init; } = new Dictionary<string, string>();
}

public sealed class MigrationCallFlow
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<MigrationPrompt> Greetings { get; init; } = Array.Empty<MigrationPrompt>();

    public MigrationMenu? Menu { get; init; }

    public bool ForceListenMenuEnabled { get; init; }

    public IReadOnlyDictionary<string, string> OtherSettings { get; init; } = new Dictionary<string, string>();
}

public sealed class MigrationMenu
{
    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<MigrationPrompt> Prompts { get; init; } = Array.Empty<MigrationPrompt>();

    public IReadOnlyList<MigrationMenuOption> Options { get; init; } = Array.Empty<MigrationMenuOption>();

    public bool DialByNameEnabled { get; init; }

    public string DirectorySearchMethod { get; init; } = string.Empty;
}

public sealed class MigrationMenuOption
{
    public string Action { get; init; } = string.Empty;

    /// <summary>The key of the option (Tone0 to Tone9, ToneStar, TonePound), or Automatic for an option without a key.</summary>
    public string DtmfResponse { get; init; } = string.Empty;

    public IReadOnlyList<string> VoiceResponses { get; init; } = Array.Empty<string>();

    public MigrationCallTarget? CallTarget { get; init; }

    public MigrationPrompt? Prompt { get; init; }

    public string Description { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string> OtherSettings { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Where an auto attendant sends a call. <see cref="Type"/> is User, ApplicationEndpoint (a
/// resource account), ConfigurationEndpoint (an auto attendant or call queue), SharedVoicemail (a
/// group) or ExternalPstn (a phone number, <c>tel:+41...</c>).
/// </summary>
public sealed class MigrationCallTarget
{
    public string Id { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;

    public bool? EnableTranscription { get; init; }

    public bool? SuppressSystemPrompt { get; init; }

    public int CallPriority { get; init; }

    /// <summary>A template of the source tenant for the call history of a shared voicemail. It is not created again.</summary>
    public string? SharedVoicemailHistoryTemplateId { get; init; }
}

/// <summary>A greeting or prompt. <see cref="Type"/> is None, TextToSpeech or AudioFile.</summary>
public sealed class MigrationPrompt
{
    public string Type { get; init; } = string.Empty;

    public string? Text { get; init; }

    public MigrationAudioReference? AudioFile { get; init; }
}

/// <summary>Names an audio file of the tenant. The content is in <see cref="MigrationPackageDocument.AudioFiles"/> under the same ID.</summary>
public sealed class MigrationAudioReference
{
    public string Id { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;
}

public sealed class MigrationCallHandlingAssociation
{
    /// <summary>AfterHours or Holiday.</summary>
    public string Type { get; init; } = string.Empty;

    public string ScheduleId { get; init; } = string.Empty;

    public string CallFlowId { get; init; } = string.Empty;

    public bool Enabled { get; init; } = true;

    public int Priority { get; init; }
}

public sealed class MigrationDialScope
{
    public string Type { get; init; } = string.Empty;

    public IReadOnlyList<string> GroupIds { get; init; } = Array.Empty<string>();
}

public sealed class MigrationCallQueue
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string RoutingMethod { get; init; } = string.Empty;

    public int? AgentAlertTime { get; init; }

    public bool AllowOptOut { get; init; }

    public bool ConferenceMode { get; init; }

    public bool PresenceBasedRouting { get; init; }

    public string LanguageId { get; init; } = string.Empty;

    /// <summary>The object IDs of the groups whose members are agents.</summary>
    public IReadOnlyList<string> DistributionLists { get; init; } = Array.Empty<string>();

    /// <summary>The object IDs of the users that are agents by themselves.</summary>
    public IReadOnlyList<string> Users { get; init; } = Array.Empty<string>();

    /// <summary>The agents Teams worked out from the groups and users, with their opt-in state. A record; it is not created again.</summary>
    public IReadOnlyList<MigrationAgent> Agents { get; init; } = Array.Empty<MigrationAgent>();

    /// <summary>Set when the agents are the members of a Teams channel. A voice-enabled channel is not created again by this version.</summary>
    public string ChannelId { get; init; } = string.Empty;

    public string ChannelUserObjectId { get; init; } = string.Empty;

    public string WelcomeTextToSpeechPrompt { get; init; } = string.Empty;

    public MigrationAudioReference? WelcomeMusic { get; init; }

    public bool UseDefaultMusicOnHold { get; init; }

    public MigrationAudioReference? MusicOnHold { get; init; }

    public MigrationQueueExit Overflow { get; init; } = new();

    public MigrationQueueExit Timeout { get; init; } = new();

    public MigrationQueueExit NoAgent { get; init; } = new();

    /// <summary>Which calls the no-agent handling applies to: AllCalls or NewCalls.</summary>
    public string NoAgentApplyTo { get; init; } = string.Empty;

    /// <summary>The resource accounts whose number agents can show for calls they make.</summary>
    public IReadOnlyList<string> OboResourceAccountIds { get; init; } = Array.Empty<string>();

    /// <summary>The object IDs of the resource accounts the call queue answers for.</summary>
    public IReadOnlyList<string> ResourceAccountIds { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> AuthorizedUsers { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> HideAuthorizedUsers { get; init; } = Array.Empty<string>();

    public MigrationCallback Callback { get; init; } = new();

    public int? ServiceLevelThresholdResponseTimeInSecond { get; init; }

    public IReadOnlyDictionary<string, string> OtherSettings { get; init; } = new Dictionary<string, string>();

    [JsonIgnore]
    public IEnumerable<(string Name, MigrationQueueExit Exit)> Exits
        => new[] { ("Overflow", Overflow), ("Timeout", Timeout), ("NoAgent", NoAgent) };
}

public sealed record MigrationAgent(string ObjectId, bool? OptIn);

/// <summary>
/// What a call queue does with a call that leaves it: on overflow, on timeout, or when no agent is
/// signed in. <see cref="Prompts"/> holds the announcement for each kind of action, by the Teams
/// name of the kind (SharedVoicemail, Disconnect, RedirectPerson, RedirectVoiceApp,
/// RedirectPhoneNumber, RedirectVoicemail); only kinds with a text or an audio file are there.
/// </summary>
public sealed class MigrationQueueExit
{
    public int? Threshold { get; init; }

    public string Action { get; init; } = string.Empty;

    public MigrationQueueTarget? Target { get; init; }

    public int CallPriority { get; init; }

    public bool? EnableSharedVoicemailTranscription { get; init; }

    public bool? SuppressSharedVoicemailSystemPrompt { get; init; }

    public IReadOnlyDictionary<string, MigrationQueuePrompt> Prompts { get; init; } = new Dictionary<string, MigrationQueuePrompt>();
}

/// <summary>
/// Where a call queue sends a call. <see cref="Type"/> is User, ApplicationEndpoint (a resource
/// account), ConfigurationEndpoint (an auto attendant or call queue), Mailbox (the group of a
/// shared voicemail) or Phone (a phone number).
/// </summary>
public sealed class MigrationQueueTarget
{
    public string Id { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;
}

public sealed class MigrationQueuePrompt
{
    public string Text { get; init; } = string.Empty;

    public MigrationAudioReference? AudioFile { get; init; }
}

public sealed class MigrationCallback
{
    public bool Enabled { get; init; }

    public string RequestDtmf { get; init; } = string.Empty;

    public int? WaitTimeBeforeOfferingInSecond { get; init; }

    public int? CallsInQueueBeforeOffering { get; init; }

    public int? CallToAgentRatioThresholdBeforeOffering { get; init; }

    public string OfferText { get; init; } = string.Empty;

    public MigrationAudioReference? OfferAudio { get; init; }

    public MigrationQueueTarget? EmailNotificationTarget { get; init; }
}

public sealed class MigrationResourceAccount
{
    public string Id { get; init; } = string.Empty;

    public string UserPrincipalName { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    /// <summary>The Teams application of the account: an auto attendant or a call queue.</summary>
    public string ApplicationId { get; init; } = string.Empty;

    /// <summary>The number of the account in the source tenant. A number is never copied to another tenant.</summary>
    public string PhoneNumber { get; init; } = string.Empty;

    /// <summary>DirectRouting, CallingPlan or OperatorConnect; empty when the account has no number.</summary>
    public string PhoneNumberType { get; init; } = string.Empty;

    /// <summary>The priority of the calls that arrive through this account, when it serves an object.</summary>
    public int? CallPriority { get; init; }

    public string UsageLocation { get; init; } = string.Empty;

    public IReadOnlyList<MigrationLicense> Licenses { get; init; } = Array.Empty<MigrationLicense>();

    /// <summary>Set when the usage location and the licenses could not be read from the directory.</summary>
    public string DirectoryError { get; init; } = string.Empty;

    [JsonIgnore]
    public bool IsAutoAttendant => string.Equals(ApplicationId, MigrationPackage.AutoAttendantApplicationId, StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsCallQueue => string.Equals(ApplicationId, MigrationPackage.CallQueueApplicationId, StringComparison.OrdinalIgnoreCase);
}

public sealed record MigrationLicense(string SkuId, string SkuPartNumber);

public sealed class MigrationSchedule
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>WeeklyRecurrence for opening hours, Fixed for holidays.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>The time ranges of each weekday, by the English name of the day. A day without ranges is closed.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<MigrationTimeRange>> WeeklyHours { get; init; }
        = new Dictionary<string, IReadOnlyList<MigrationTimeRange>>();

    public bool? ComplementEnabled { get; init; }

    public MigrationRecurrenceRange? RecurrenceRange { get; init; }

    /// <summary>The date ranges of a fixed schedule, in the time zone of the auto attendant that uses it. The end is exclusive.</summary>
    public IReadOnlyList<MigrationDateRange> DateRanges { get; init; } = Array.Empty<MigrationDateRange>();

    /// <summary>The IDs of the auto attendants that use the schedule.</summary>
    public IReadOnlyList<string> UsedBy { get; init; } = Array.Empty<string>();
}

/// <summary>A time range of a day as HH:mm. The end of the day is written 24:00.</summary>
public sealed record MigrationTimeRange(string Start, string End);

public sealed record MigrationDateRange(DateTime Start, DateTime End);

public sealed class MigrationRecurrenceRange
{
    public string Type { get; init; } = string.Empty;

    public DateTime? Start { get; init; }

    public DateTime? End { get; init; }

    public int? NumberOfOccurrences { get; init; }
}

public sealed class MigrationGroup
{
    public string Id { get; init; } = string.Empty;

    /// <summary>False when the group does not exist. Every other failure of the read stops the export.</summary>
    public bool Found { get; init; }

    // A package of version 3.43 has an "error" here that is always empty. It is read, so such a package still opens, and not written.
    [JsonInclude, JsonPropertyName("error"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private string? EmptyError { get => null; set { } }

    public string DisplayName { get; init; } = string.Empty;

    public string Mail { get; init; } = string.Empty;

    public string MailNickname { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string Visibility { get; init; } = string.Empty;

    /// <summary>Contains "Unified" for a Microsoft 365 group.</summary>
    public IReadOnlyList<string> GroupTypes { get; init; } = Array.Empty<string>();

    public bool MailEnabled { get; init; }

    public bool SecurityEnabled { get; init; }

    /// <summary>The object IDs of the members. Each member that is a user is in <see cref="MigrationPackageDocument.Users"/>.</summary>
    public IReadOnlyList<string> MemberIds { get; init; } = Array.Empty<string>();
}

/// <summary>A user the phone system names: an agent, a target of a call, an authorized user or a member of a group.</summary>
public sealed class MigrationUser
{
    public string Id { get; init; } = string.Empty;

    /// <summary>False when the user does not exist. Every other failure of the read stops the export.</summary>
    public bool Found { get; init; }

    // A package of version 3.43 has an "error" here that is always empty. It is read, so such a package still opens, and not written.
    [JsonInclude, JsonPropertyName("error"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private string? EmptyError { get => null; set { } }

    /// <summary>The sign-in name. It is how the user is found in the target tenant.</summary>
    public string UserPrincipalName { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public string Mail { get; init; } = string.Empty;

    public bool? AccountEnabled { get; init; }
}

public sealed class MigrationAudioFile
{
    public string Id { get; init; } = string.Empty;

    /// <summary>The Teams application the file was uploaded for: OrgAutoAttendant or HuntGroup. A file can be used only there.</summary>
    public string Application { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;

    /// <summary>True when the content is in the package.</summary>
    public bool Downloaded { get; init; }

    /// <summary>Why the content is not in the package.</summary>
    public string Error { get; init; } = string.Empty;

    /// <summary>The path of the content, from the folder of the package, with forward slashes.</summary>
    public string PackageFile { get; init; } = string.Empty;

    public long SizeBytes { get; init; }

    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The objects that use the file, as "kind:id".</summary>
    public IReadOnlyList<string> UsedBy { get; init; } = Array.Empty<string>();
}

/// <summary>
/// One thing a person must decide or do by hand. <see cref="Code"/> is stable and one of the
/// constants of <see cref="MigrationPackage"/>; <see cref="Detail"/> is the value the point is about.
/// </summary>
public sealed record MigrationOpenPoint(string Code, string ObjectType, string ObjectId, string ObjectName, string Detail)
{
    /// <summary>The point as an English sentence.</summary>
    [JsonIgnore]
    public string Message => MigrationPackage.Describe(this);
}

/// <summary>What a package holds, as numbers.</summary>
public sealed record MigrationPackageSummary(
    int AutoAttendants,
    int CallQueues,
    int ResourceAccounts,
    int Schedules,
    int Groups,
    int Users,
    int AudioFiles,
    int AudioFilesDownloaded,
    int OpenPoints);

public static class MigrationPackage
{
    public const string FileName = "migration-package.json";
    public const string AudioFolder = "audio";
    public const string FolderPrefix = "phonedesk-migration-";

    public const string AutoAttendantApplicationId = "ce933385-9390-45d1-9512-c8d228074e07";
    public const string CallQueueApplicationId = "11cd3e2e-fccb-42ad-ad00-878b93575e07";

    public const string AutoAttendantType = "autoAttendant";
    public const string CallQueueType = "callQueue";
    public const string ResourceAccountType = "resourceAccount";
    public const string GroupType = "group";
    public const string UserType = "user";
    public const string AudioFileType = "audioFile";

    /// <summary>A resource account has a phone number. A number is not copied to another tenant.</summary>
    public const string PhoneNumberNotCopied = "phoneNumberNotCopied";

    /// <summary>A call is sent to a phone number outside Teams. Check that the number is still right for the target tenant.</summary>
    public const string ExternalNumber = "externalNumber";

    /// <summary>A user the phone system names does not exist.</summary>
    public const string UserNotFound = "userNotFound";

    /// <summary>A group the phone system names does not exist.</summary>
    public const string GroupNotFound = "groupNotFound";


    /// <summary>The content of an audio file could not be downloaded. The object is created without that audio.</summary>
    public const string AudioNotDownloaded = "audioNotDownloaded";

    /// <summary>The agents of a call queue are the members of a Teams channel, which this version does not create.</summary>
    public const string ChannelAgents = "channelAgents";

    /// <summary>An object has settings this version does not create again.</summary>
    public const string SettingsNotMigrated = "settingsNotMigrated";

    /// <summary>A call is sent to an object that is not in the package.</summary>
    public const string TargetNotInPackage = "targetNotInPackage";

    /// <summary>A resource account serves no auto attendant and no call queue.</summary>
    public const string ResourceAccountUnused = "resourceAccountUnused";

    /// <summary>A resource account was not found in the directory, so its usage location and licenses are not known.</summary>
    public const string ResourceAccountDetailsNotRead = "resourceAccountDetailsNotRead";

    public static readonly IReadOnlyList<string> OpenPointCodes = new[]
    {
        PhoneNumberNotCopied, ExternalNumber, UserNotFound, GroupNotFound,
        AudioNotDownloaded, ChannelAgents, SettingsNotMigrated, TargetNotInPackage, ResourceAccountUnused,
        ResourceAccountDetailsNotRead
    };

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // A field this version does not know is a reason to stop: it can be a setting that would be lost.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static JsonSerializerOptions JsonOptions => Options;

    public static string Serialize(MigrationPackageDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, Options);
    }

    /// <exception cref="InvalidDataException">The text is not a migration package this version can read.</exception>
    public static MigrationPackageDocument Deserialize(string json)
    {
        MigrationPackageDocument? document;
        try
        {
            using var parsed = JsonDocument.Parse(json);
            var kind = parsed.RootElement.ValueKind == JsonValueKind.Object && parsed.RootElement.TryGetProperty("kind", out var kindValue)
                ? kindValue.GetString()
                : null;
            if (!string.Equals(kind, MigrationPackageDocument.DocumentKind, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The file is not a PhoneDesk migration package.");
            }

            var version = parsed.RootElement.TryGetProperty("schemaVersion", out var versionValue) && versionValue.TryGetInt32(out var number) ? number : 0;
            if (version != MigrationPackageDocument.CurrentSchemaVersion)
            {
                throw new InvalidDataException(
                    $"The migration package has schema version {version}. This version of PhoneDesk reads version {MigrationPackageDocument.CurrentSchemaVersion}.");
            }

            document = JsonSerializer.Deserialize<MigrationPackageDocument>(json, Options);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The migration package cannot be read: " + error.Message);
        }

        if (document is null || !Guid.TryParse(document.Source.TenantId, out _))
        {
            throw new InvalidDataException("The migration package does not name the tenant it was read from.");
        }

        return document;
    }

    /// <summary>
    /// Reads the package in a folder and checks that every audio file it lists is there with the
    /// size and content the document names.
    /// </summary>
    /// <exception cref="InvalidDataException">The package is not complete or was changed.</exception>
    public static MigrationPackageDocument ReadFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        // The folder is the root of the package: everything is read from below its full path.
        var root = Path.GetFullPath(folder);
        var file = Path.Combine(root, FileName);
        if (!File.Exists(file))
        {
            throw new InvalidDataException($"'{root}' holds no {FileName}.");
        }

        var document = Deserialize(File.ReadAllText(file));
        var problems = VerifyFiles(document, root);
        if (problems.Count > 0)
        {
            throw new InvalidDataException("The migration package is not complete: " + string.Join(" ", problems));
        }

        return document;
    }

    /// <summary>The audio files that are missing or differ from what the document names.</summary>
    public static IReadOnlyList<string> VerifyFiles(MigrationPackageDocument document, string folder)
    {
        ArgumentNullException.ThrowIfNull(document);
        var problems = new List<string>();
        var root = Path.GetFullPath(folder);
        foreach (var audio in document.AudioFiles.Where(audio => audio.Downloaded))
        {
            var path = Path.GetFullPath(Path.Combine(root, audio.PackageFile.Replace('/', Path.DirectorySeparatorChar)));
            // A document that was changed by hand must not make this read a file outside the package.
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"The audio file {audio.Id} names a path outside the package.");
                continue;
            }

            if (!File.Exists(path))
            {
                problems.Add($"The audio file '{audio.PackageFile}' is missing.");
                continue;
            }

            if (new FileInfo(path).Length != audio.SizeBytes || !string.Equals(Sha256Of(path), audio.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"The audio file '{audio.PackageFile}' is not the one that was exported.");
            }
        }

        return problems;
    }

    public static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static MigrationPackageSummary Summarize(MigrationPackageDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new MigrationPackageSummary(
            document.AutoAttendants.Count,
            document.CallQueues.Count,
            document.ResourceAccounts.Count,
            document.Schedules.Count,
            document.Groups.Count,
            document.Users.Count,
            document.AudioFiles.Count,
            document.AudioFiles.Count(audio => audio.Downloaded),
            document.OpenPoints.Count);
    }

    /// <summary>The audio files the objects name, each once, with the application it belongs to and the objects that use it.</summary>
    public static IReadOnlyList<MigrationAudioFile> AudioReferences(
        IEnumerable<MigrationAutoAttendant> autoAttendants,
        IEnumerable<MigrationCallQueue> callQueues)
    {
        var files = new Dictionary<string, (string Application, string FileName, List<string> UsedBy)>(StringComparer.OrdinalIgnoreCase);

        void Add(MigrationAudioReference? reference, string application, string user)
        {
            if (reference is null || string.IsNullOrWhiteSpace(reference.Id))
            {
                return;
            }

            // The same ID under two applications would be two files; Teams gives each upload its own ID.
            var key = application + "|" + reference.Id;
            if (!files.TryGetValue(key, out var entry))
            {
                entry = (application, reference.FileName, new List<string>());
                files[key] = entry;
            }

            if (!entry.UsedBy.Contains(user, StringComparer.OrdinalIgnoreCase))
            {
                entry.UsedBy.Add(user);
            }
        }

        foreach (var attendant in autoAttendants)
        {
            var user = AutoAttendantType + ":" + attendant.Id;
            foreach (var flow in FlowsOf(attendant))
            {
                foreach (var prompt in PromptsOf(flow))
                {
                    Add(prompt.AudioFile, AudioFiles.AutoAttendant, user);
                }
            }
        }

        foreach (var queue in callQueues)
        {
            var user = CallQueueType + ":" + queue.Id;
            Add(queue.WelcomeMusic, AudioFiles.CallQueue, user);
            Add(queue.MusicOnHold, AudioFiles.CallQueue, user);
            Add(queue.Callback.OfferAudio, AudioFiles.CallQueue, user);
            foreach (var (_, exit) in queue.Exits)
            {
                foreach (var prompt in exit.Prompts.Values)
                {
                    Add(prompt.AudioFile, AudioFiles.CallQueue, user);
                }
            }
        }

        return files
            .OrderBy(file => file.Key, StringComparer.OrdinalIgnoreCase)
            .Select(file => new MigrationAudioFile
            {
                Id = file.Key[(file.Key.IndexOf('|', StringComparison.Ordinal) + 1)..],
                Application = file.Value.Application,
                FileName = file.Value.FileName,
                UsedBy = file.Value.UsedBy
            })
            .ToList();
    }

    /// <summary>The object IDs of the users the objects name, without group members.</summary>
    public static IReadOnlyList<string> UserReferences(
        IEnumerable<MigrationAutoAttendant> autoAttendants,
        IEnumerable<MigrationCallQueue> callQueues)
    {
        var ids = new List<string>();
        foreach (var attendant in autoAttendants)
        {
            ids.AddRange(attendant.AuthorizedUsers);
            ids.AddRange(attendant.HideAuthorizedUsers);
            ids.AddRange(TargetsOf(attendant).Where(target => IsUserTarget(target.Type)).Select(target => target.Id));
        }

        foreach (var queue in callQueues)
        {
            ids.AddRange(queue.Users);
            ids.AddRange(queue.AuthorizedUsers);
            ids.AddRange(queue.HideAuthorizedUsers);
            ids.AddRange(TargetsOf(queue).Where(target => IsUserTarget(target.Type)).Select(target => target.Id));
        }

        return Distinct(ids);
    }

    /// <summary>The object IDs of the groups the objects name: agent groups, shared voicemail and dial scopes.</summary>
    public static IReadOnlyList<string> GroupReferences(
        IEnumerable<MigrationAutoAttendant> autoAttendants,
        IEnumerable<MigrationCallQueue> callQueues)
    {
        var ids = new List<string>();
        foreach (var attendant in autoAttendants)
        {
            ids.AddRange(attendant.InclusionScope?.GroupIds ?? Array.Empty<string>());
            ids.AddRange(attendant.ExclusionScope?.GroupIds ?? Array.Empty<string>());
            ids.AddRange(TargetsOf(attendant).Where(target => IsType(target.Type, "SharedVoicemail")).Select(target => target.Id));
        }

        foreach (var queue in callQueues)
        {
            ids.AddRange(queue.DistributionLists);
            ids.AddRange(TargetsOf(queue).Where(target => IsGroupTarget(target.Type)).Select(target => target.Id));
        }

        return Distinct(ids);
    }

    /// <summary>The default call flow and the other call flows of an auto attendant.</summary>
    public static IEnumerable<MigrationCallFlow> FlowsOf(MigrationAutoAttendant attendant)
        => (attendant.DefaultCallFlow is null ? Array.Empty<MigrationCallFlow>() : new[] { attendant.DefaultCallFlow }).Concat(attendant.CallFlows);

    /// <summary>
    /// The settings that hold a value other than their default. The export of 3.44.0 also wrote
    /// the enum default "None" (for example MainlineAttendantAgentVoiceId), which is not a setting
    /// that needs a person. Of the leftover settings only those whose names contain "Text" hold a
    /// typed text, and there "None" is what was typed.
    /// </summary>
    private static IEnumerable<string> SetKeys(IReadOnlyDictionary<string, string> settings)
        => settings.Where(setting => !string.IsNullOrWhiteSpace(setting.Value) &&
                                     (!string.Equals(setting.Value.Trim(), "None", StringComparison.OrdinalIgnoreCase) ||
                                      setting.Key.Contains("Text", StringComparison.Ordinal)) &&
                                     !string.Equals(setting.Value.Trim(), "False", StringComparison.OrdinalIgnoreCase))
            .Select(setting => setting.Key);

    private static IEnumerable<MigrationPrompt> PromptsOf(MigrationCallFlow flow)
        => flow.Greetings
            .Concat(flow.Menu?.Prompts ?? Array.Empty<MigrationPrompt>())
            .Concat((flow.Menu?.Options ?? Array.Empty<MigrationMenuOption>()).Where(option => option.Prompt is not null).Select(option => option.Prompt!));

    /// <summary>Every place an auto attendant sends a call to: the operator and the menu options of all call flows.</summary>
    public static IEnumerable<MigrationCallTarget> TargetsOf(MigrationAutoAttendant attendant)
        => (attendant.Operator is null ? Array.Empty<MigrationCallTarget>() : new[] { attendant.Operator })
            .Concat(FlowsOf(attendant)
                .SelectMany(flow => flow.Menu?.Options ?? Array.Empty<MigrationMenuOption>())
                .Where(option => option.CallTarget is not null)
                .Select(option => option.CallTarget!));

    /// <summary>Every place a call queue sends a call to.</summary>
    public static IEnumerable<MigrationQueueTarget> TargetsOf(MigrationCallQueue queue)
        => queue.Exits.Select(exit => exit.Exit.Target)
            .Append(queue.Callback.EmailNotificationTarget)
            .Where(target => target is not null && !string.IsNullOrWhiteSpace(target.Id))
            .Select(target => target!);

    /// <summary>
    /// What a person must decide or do by hand, as far as the source tenant shows it. The list is
    /// in a fixed order, so the same tenant gives the same list.
    /// </summary>
    public static IReadOnlyList<MigrationOpenPoint> FindOpenPoints(MigrationPackageDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var points = new List<MigrationOpenPoint>();
        var users = document.Users.ToDictionary(user => user.Id, StringComparer.OrdinalIgnoreCase);
        var groups = document.Groups.ToDictionary(group => group.Id, StringComparer.OrdinalIgnoreCase);
        var accounts = document.ResourceAccounts.Select(account => account.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var configurations = document.AutoAttendants.Select(attendant => attendant.Id)
            .Concat(document.CallQueues.Select(queue => queue.Id))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        void CheckUsers(string type, string id, string name, IEnumerable<string> ids)
        {
            foreach (var user in Distinct(ids))
            {
                if (!users.TryGetValue(user, out var found) || !found.Found)
                {
                    points.Add(new MigrationOpenPoint(UserNotFound, type, id, name, user));
                }
            }
        }

        void CheckGroups(string type, string id, string name, IEnumerable<string> ids)
        {
            foreach (var group in Distinct(ids))
            {
                if (!groups.TryGetValue(group, out var found) || !found.Found)
                {
                    points.Add(new MigrationOpenPoint(GroupNotFound, type, id, name, group));
                }
            }
        }

        void CheckOther(string type, string id, string name, IEnumerable<string> settings)
        {
            var names = settings.Distinct(StringComparer.Ordinal).OrderBy(setting => setting, StringComparer.Ordinal).ToList();
            if (names.Count > 0)
            {
                points.Add(new MigrationOpenPoint(SettingsNotMigrated, type, id, name, string.Join(", ", names)));
            }
        }

        foreach (var attendant in document.AutoAttendants)
        {
            var targets = TargetsOf(attendant).ToList();
            CheckUsers(AutoAttendantType, attendant.Id, attendant.Name,
                attendant.AuthorizedUsers.Concat(attendant.HideAuthorizedUsers)
                    .Concat(targets.Where(target => IsUserTarget(target.Type)).Select(target => target.Id)));
            CheckGroups(AutoAttendantType, attendant.Id, attendant.Name,
                (attendant.InclusionScope?.GroupIds ?? Array.Empty<string>())
                    .Concat(attendant.ExclusionScope?.GroupIds ?? Array.Empty<string>())
                    .Concat(targets.Where(target => IsType(target.Type, "SharedVoicemail")).Select(target => target.Id)));
            foreach (var number in Distinct(targets.Where(target => IsType(target.Type, "ExternalPstn")).Select(target => target.Id)))
            {
                points.Add(new MigrationOpenPoint(ExternalNumber, AutoAttendantType, attendant.Id, attendant.Name, number));
            }

            foreach (var missing in Distinct(targets
                         .Where(target => (IsType(target.Type, "ApplicationEndpoint") && !accounts.Contains(target.Id)) ||
                                          (IsType(target.Type, "ConfigurationEndpoint") && !configurations.Contains(target.Id)))
                         .Select(target => target.Id)))
            {
                points.Add(new MigrationOpenPoint(TargetNotInPackage, AutoAttendantType, attendant.Id, attendant.Name, missing));
            }

            CheckOther(AutoAttendantType, attendant.Id, attendant.Name,
                SetKeys(attendant.OtherSettings)
                    .Concat(FlowsOf(attendant).SelectMany(flow => SetKeys(flow.OtherSettings)))
                    .Concat(FlowsOf(attendant).SelectMany(flow => flow.Menu?.Options ?? Array.Empty<MigrationMenuOption>()).SelectMany(option => SetKeys(option.OtherSettings)))
                    .Concat(targets.Any(target => !string.IsNullOrWhiteSpace(target.SharedVoicemailHistoryTemplateId))
                        ? new[] { "SharedVoicemailHistoryTemplateId" }
                        : Array.Empty<string>()));
        }

        foreach (var queue in document.CallQueues)
        {
            var targets = TargetsOf(queue).ToList();
            CheckUsers(CallQueueType, queue.Id, queue.Name,
                queue.Users.Concat(queue.AuthorizedUsers).Concat(queue.HideAuthorizedUsers)
                    .Concat(targets.Where(target => IsUserTarget(target.Type)).Select(target => target.Id)));
            CheckGroups(CallQueueType, queue.Id, queue.Name,
                queue.DistributionLists.Concat(targets.Where(target => IsGroupTarget(target.Type)).Select(target => target.Id)));
            foreach (var number in Distinct(targets.Where(target => IsType(target.Type, "Phone")).Select(target => target.Id)))
            {
                points.Add(new MigrationOpenPoint(ExternalNumber, CallQueueType, queue.Id, queue.Name, number));
            }

            foreach (var missing in Distinct(targets
                         .Where(target => (IsType(target.Type, "ApplicationEndpoint") && !accounts.Contains(target.Id)) ||
                                          (IsType(target.Type, "ConfigurationEndpoint") && !configurations.Contains(target.Id)))
                         .Select(target => target.Id)
                         .Concat(queue.OboResourceAccountIds.Where(account => !accounts.Contains(account)))))
            {
                points.Add(new MigrationOpenPoint(TargetNotInPackage, CallQueueType, queue.Id, queue.Name, missing));
            }

            if (!string.IsNullOrWhiteSpace(queue.ChannelId))
            {
                points.Add(new MigrationOpenPoint(ChannelAgents, CallQueueType, queue.Id, queue.Name, queue.ChannelId));
            }

            // New-CsCallQueue has no -Description, so the description is not created again.
            CheckOther(CallQueueType, queue.Id, queue.Name,
                SetKeys(queue.OtherSettings).Concat(string.IsNullOrWhiteSpace(queue.Description) ? Array.Empty<string>() : new[] { "Description" }));
        }

        var used = document.AutoAttendants.SelectMany(attendant => attendant.ResourceAccountIds)
            .Concat(document.CallQueues.SelectMany(queue => queue.ResourceAccountIds))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var account in document.ResourceAccounts)
        {
            if (!string.IsNullOrWhiteSpace(account.PhoneNumber))
            {
                points.Add(new MigrationOpenPoint(PhoneNumberNotCopied, ResourceAccountType, account.Id, account.UserPrincipalName, account.PhoneNumber));
            }

            if (!used.Contains(account.Id))
            {
                points.Add(new MigrationOpenPoint(ResourceAccountUnused, ResourceAccountType, account.Id, account.UserPrincipalName, string.Empty));
            }

            if (!string.IsNullOrWhiteSpace(account.DirectoryError))
            {
                points.Add(new MigrationOpenPoint(ResourceAccountDetailsNotRead, ResourceAccountType, account.Id, account.UserPrincipalName, account.DirectoryError));
            }
        }

        foreach (var audio in document.AudioFiles.Where(audio => !audio.Downloaded))
        {
            points.Add(new MigrationOpenPoint(AudioNotDownloaded, AudioFileType, audio.Id, audio.FileName, audio.Error));
        }

        return points;
    }

    /// <summary>An open point as an English sentence.</summary>
    public static string Describe(MigrationOpenPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        var what = point.ObjectType switch
        {
            AutoAttendantType => $"Auto attendant '{point.ObjectName}'",
            CallQueueType => $"Call queue '{point.ObjectName}'",
            ResourceAccountType => $"Resource account '{point.ObjectName}'",
            GroupType => $"Group '{point.ObjectName}'",
            AudioFileType => $"Audio file '{point.ObjectName}'",
            _ => $"'{point.ObjectName}'"
        };
        return point.Code switch
        {
            PhoneNumberNotCopied => $"{what} has the number {point.Detail}. A number is not copied: assign a number in the target tenant.",
            ExternalNumber => $"{what} sends calls to the phone number {point.Detail}. Check that the number is right for the target tenant.",
            UserNotFound => $"{what} names the user {point.Detail}, who does not exist. The user is left out.",
            GroupNotFound => $"{what} names the group {point.Detail}, which does not exist. The group is left out.",
            AudioNotDownloaded => $"{what} could not be downloaded ({point.Detail}). The objects that use it are created without this audio.",
            ChannelAgents => $"{what} takes its agents from a Teams channel ({point.Detail}). A voice-enabled channel is not created: set the agents in the target tenant.",
            SettingsNotMigrated => $"{what} has settings that are not created again: {point.Detail}.",
            TargetNotInPackage => $"{what} sends calls to {point.Detail}, which is not in the package.",
            ResourceAccountUnused => $"{what} serves no auto attendant and no call queue.",
            ResourceAccountDetailsNotRead => $"{what} was not found in the directory, so its usage location and licenses are not known. Set them in the target tenant.",
            _ => $"{what}: {point.Code} {point.Detail}".TrimEnd()
        };
    }

    private static bool IsType(string? type, string expected) => string.Equals(type, expected, StringComparison.OrdinalIgnoreCase);

    // The group of a shared voicemail, and the group that gets the mail about a callback request.
    private static bool IsGroupTarget(string? type) => IsType(type, "Mailbox") || IsType(type, "Group");

    // A user, and the personal voicemail of a user.
    private static bool IsUserTarget(string? type) => IsType(type, "User") || IsType(type, "Voicemail");

    private static IReadOnlyList<string> Distinct(IEnumerable<string> ids)
        => ids.Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
