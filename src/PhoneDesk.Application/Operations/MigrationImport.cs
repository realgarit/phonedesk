using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PhoneDesk.Services;

namespace PhoneDesk.Operations;

/// <summary>
/// How the objects of a package are named in the target tenant. <see cref="NamePrefix"/> goes in
/// front of the names of auto attendants, call queues, schedules, created groups and the display
/// names of resource accounts. <see cref="DomainMap"/> changes the domain of a sign-in name; a
/// domain without an entry stays the same.
/// </summary>
public sealed record MigrationImportOptions
{
    public string NamePrefix { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string> DomainMap { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads a domain map written as "source=target" entries, split by commas, semicolons or lines.</summary>
    /// <exception cref="ArgumentException">An entry is not "source=target".</exception>
    public static MigrationImportOptions Parse(string? namePrefix, string? domainMap)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in (domainMap ?? string.Empty).Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('=', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !IsDomain(parts[0]) || !IsDomain(parts[1]))
            {
                throw new ArgumentException($"'{entry}' is not a domain map entry. Write it as source.com=target.com.");
            }

            map[parts[0].TrimStart('@')] = parts[1].TrimStart('@');
        }

        return new MigrationImportOptions { NamePrefix = namePrefix ?? string.Empty, DomainMap = map };
    }

    /// <summary>The sign-in name in the target tenant.</summary>
    public string MapUpn(string upn)
    {
        var at = upn.LastIndexOf('@');
        if (at < 0)
        {
            return upn;
        }

        var domain = upn[(at + 1)..];
        return DomainMap.TryGetValue(domain, out var target) ? upn[..(at + 1)] + target : upn;
    }

    public string Name(string name) => NamePrefix + name;

    private static bool IsDomain(string value)
        => value.TrimStart('@').Length > 2 && value.TrimStart('@').Contains('.', StringComparison.Ordinal) &&
           value.TrimStart('@').All(character => char.IsLetterOrDigit(character) || character is '.' or '-');
}

/// <summary>What the target tenant holds that the import depends on.</summary>
public sealed class MigrationTarget
{
    public string TenantId { get; init; } = string.Empty;
    public string GraphTenantId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public List<string> Domains { get; init; } = new();
    public List<MigrationTargetSku> Skus { get; init; } = new();
    public List<MigrationTargetUser> Users { get; init; } = new();
    public List<MigrationTargetAccount> Accounts { get; init; } = new();
    public List<MigrationTargetNamed> Groups { get; init; } = new();
    public List<MigrationTargetNamed> Attendants { get; init; } = new();
    public List<MigrationTargetNamed> Queues { get; init; } = new();
    public List<MigrationTargetNamed> Schedules { get; init; } = new();
}

public sealed class MigrationTargetSku
{
    public string SkuId { get; init; } = string.Empty;
    public string SkuPartNumber { get; init; } = string.Empty;
    public int Enabled { get; init; }
    public int Consumed { get; init; }
}

public sealed class MigrationTargetUser
{
    public string Upn { get; init; } = string.Empty;
    public bool Found { get; init; }
    public string Id { get; init; } = string.Empty;
    public string UsageLocation { get; init; } = string.Empty;
    public List<string> SkuIds { get; init; } = new();
}

public sealed class MigrationTargetAccount
{
    public string Upn { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string ApplicationId { get; init; } = string.Empty;

    /// <summary>The auto attendant or call queue the account serves; empty when it serves none.</summary>
    public string ConfigurationId { get; init; } = string.Empty;
}

public sealed class MigrationTargetNamed
{
    public string Name { get; init; } = string.Empty;
    public List<string> Ids { get; init; } = new();

    /// <summary>For a group of this name that exists once: the IDs of its members.</summary>
    public List<string> Members { get; init; } = new();

    /// <summary>
    /// For an auto attendant, call queue or schedule found by name: a few of its settings, one text for
    /// each ID in the same order (<see cref="MigrationImport.Facts(MigrationAutoAttendant)"/>). They tell
    /// an object an earlier run made from another object of the same name.
    /// </summary>
    public List<string> Facts { get; init; } = new();
}

public enum MigrationImportAction
{
    Create,
    Reuse,
    Blocked
}

/// <summary>One object of the package and what the import does with it.</summary>
public sealed record MigrationImportItem(string Key, string Kind, string SourceName, string TargetName, MigrationImportAction Action, string Detail);

/// <summary>A step of the run: its kind (group, account, audio, schedule, queue, attendant, attendantSettings, update, link) and the object it works on.</summary>
public sealed record MigrationImportStep(string Key, string Kind, string Name);

/// <summary>
/// Something the import leaves out or that a person must do after it, or, with
/// <see cref="Blocking"/>, a reason the import cannot run. <see cref="Code"/> is one of the
/// constants of <see cref="MigrationImport"/>; <see cref="Detail"/> is the value it is about.
/// </summary>
public sealed record MigrationImportPoint(string Code, string ObjectType, string ObjectName, string Detail, bool Blocking)
{
    [JsonIgnore]
    public string Message => MigrationImport.Describe(this);
}

/// <summary>The import of one package into one target tenant, as far as the target was read.</summary>
public sealed class MigrationImportPlan
{
    public string TargetTenantId { get; init; } = string.Empty;
    public string TargetName { get; init; } = string.Empty;
    public string SourceTenantId { get; init; } = string.Empty;
    public string SourceName { get; init; } = string.Empty;
    public string PackageFolder { get; init; } = string.Empty;
    public IReadOnlyList<MigrationImportItem> Items { get; init; } = Array.Empty<MigrationImportItem>();

    /// <summary>The import's own points, then the open points of the package that still apply.</summary>
    public IReadOnlyList<MigrationImportPoint> Points { get; init; } = Array.Empty<MigrationImportPoint>();

    public IReadOnlyList<MigrationOpenPoint> PackagePoints { get; init; } = Array.Empty<MigrationOpenPoint>();

    /// <summary>The target as it was read, as text. A plan runs only while the target reads the same.</summary>
    public string TargetState { get; init; } = string.Empty;

    /// <summary>
    /// What the comparison read of the target, as JSON: the accounts with their usage locations and
    /// licenses, the groups with their members, the links and the names of the objects. The import
    /// creates objects and adds to these, so this is its backup when the full tenant backup fails.
    /// </summary>
    public string TargetRead { get; init; } = string.Empty;

    /// <summary>
    /// By kind (<see cref="MigrationImport.AttendantKind"/> and the others), the names, or for a
    /// resource account the sign-in names, the target held for the objects of the package when it
    /// was read. An object the run created under a name not in this list is new: the proof the MCP
    /// server needs to record it when the full backup was not taken.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> TargetNames { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// The objects an earlier run of this import made while it reported an error, which the comparison
    /// found afterwards and uses (<see cref="MigrationImport.CreatedAfterError"/>). A run writes them to
    /// the journal under their own key.
    /// </summary>
    public IReadOnlyList<MigrationImportCreated> Adopted { get; init; } = Array.Empty<MigrationImportCreated>();

    internal JsonObject Steps { get; init; } = new();

    /// <summary>The steps that change the target: objects to create, and members, licenses, settings and links still to be made.</summary>
    public IReadOnlyList<MigrationImportStep> Pending { get; init; } = Array.Empty<MigrationImportStep>();

    public int PendingSteps => Pending.Count;

    public IEnumerable<MigrationImportPoint> Blockers => Points.Where(point => point.Blocking);

    public bool CanApply => !Blockers.Any() && PendingSteps > 0;

    public int Count(MigrationImportAction action) => Items.Count(item => item.Action == action);
}

/// <summary>What a run of the import script did, read from its output.</summary>
public sealed record MigrationImportOutcome(
    IReadOnlyList<MigrationImportCreated> Created,
    IReadOnlyList<MigrationImportProblem> Failed,
    IReadOnlyList<MigrationImportProblem> Skipped,
    bool Completed)
{
    /// <summary>The steps that changed an object this import created earlier (the exits of a call queue), with the ID of that object.</summary>
    public IReadOnlyList<MigrationImportCreated> Done { get; init; } = Array.Empty<MigrationImportCreated>();

    /// <summary>The creates that failed without a found object, by key, with the name they used. Teams can still show the object later.</summary>
    public IReadOnlyDictionary<string, string> Unsure { get; init; } = new Dictionary<string, string>();

    public bool Succeeded => Completed && Failed.Count == 0 && Skipped.Count == 0;

    /// <summary>
    /// The run reached its end and every failed step made its object anyway: Teams reported an error
    /// after it had made it (the failure line starts with <see cref="MigrationImport.CreatedDespiteError"/>).
    /// Nothing is left to do, but each such object must be checked in Teams. An account or group step
    /// that failed after its object was made (usage location, license, a member) still has work left.
    /// </summary>
    public bool OnlyErrorsAfterCreate => Completed && Skipped.Count == 0 && Failed.Count > 0 &&
                                         Failed.All(problem => problem.Message.StartsWith(MigrationImport.CreatedDespiteError, StringComparison.Ordinal) &&
                                                               Created.Any(created => created.Key == problem.Key));
}

public sealed record MigrationImportCreated(string Key, string Kind, string Id, string Name);

public sealed record MigrationImportProblem(string Key, string Message);

/// <summary>
/// Creates the phone system of a migration package in the tenant this session is connected to.
/// The import reads the target first and compares (<see cref="CompareAsync"/>): what exists is
/// reused only when an earlier import of the same package created it or when it is a group or a
/// resource account of the same name; any other name that is taken stops the import. Users are
/// never created: a user the package names is found by its sign-in name, and is left out with a
/// point when it is not there. A phone number is never copied. The script that creates the
/// objects (<see cref="GetApplyCommand"/>) runs only in the tenant it was planned for
/// (<see cref="TenantFence"/>), creates each object on its own, and skips what depends on an
/// object that failed. What it created is written to a journal beside the package, so the
/// next run of the same package continues instead of creating the objects twice.
/// </summary>
public static class MigrationImport
{
    public const string JsonMarker = "PDIMPORT_JSON: ";
    public const string CreatedMarker = "PDIMPORT_CREATED: ";
    public const string FailedMarker = "PDIMPORT_FAILED: ";
    /// <summary>A create that failed and whose object was not found: Teams can still show it later.</summary>
    public const string UnsureMarker = "PDIMPORT_UNSURE: ";
    /// <summary>How a failure line of the apply script starts when Teams made the object and then reported an error.</summary>
    public const string CreatedDespiteError = "Created, but Teams reported an error afterwards.";
    public const string SkippedMarker = "PDIMPORT_SKIPPED: ";
    public const string DoneMarker = "PDIMPORT_DONE: ";
    public const string CompletedLine = "PDIMPORT_COMPLETE";
    public const string PhoneSystemSku = "PHONESYSTEM_VIRTUALUSER";

    public const string AttendantKind = "attendant";
    public const string QueueKind = "queue";
    public const string ScheduleKind = "schedule";
    public const string AccountKind = "account";
    public const string GroupKind = "group";
    public const string AudioKind = "audio";

    /// <summary>A step that saves settings of an auto attendant after it was created.</summary>
    public const string SettingsKind = "attendantSettings";
    /// <summary>The step that sets the caller ID of a call queue after the queue and the caller-ID account exist.</summary>
    public const string CallerIdKind = "callerId";

    // Points: the import leaves something out or a person must act.
    /// <summary>A user the package names has no account of its sign-in name in the target.</summary>
    public const string UserLeftOut = "userLeftOut";
    /// <summary>A group the package names is not in the package because it no longer existed in the source.</summary>
    public const string GroupLeftOut = "groupLeftOut";
    /// <summary>A call goes to an object that is not created: it is left out, or the call uses the default action.</summary>
    public const string TargetLeftOut = "targetLeftOut";
    /// <summary>A member of a group is not added: the user is not in the target, or the member is not a user.</summary>
    public const string MemberLeftOut = "memberLeftOut";
    /// <summary>A resource account gets no license: the target has no free Teams Phone Resource Account license.</summary>
    public const string LicenseMissing = "licenseMissing";
    /// <summary>Auto attendants send calls to each other or to themselves: the call that closes the circle is left out.</summary>
    public const string AttendantCycle = "attendantCycle";
    /// <summary>The callback of a call queue stays off, because the group that gets its e-mail is not created.</summary>
    public const string CallbackOff = "callbackOff";
    /// <summary>An earlier run of this import created the object under another name. It is used as it is.</summary>
    public const string CreatedEarlier = "createdEarlier";
    /// <summary>
    /// A resource account that is no auto attendant's or call queue's own account (it serves nothing, or
    /// it is only a caller ID) is left out instead of stopping the import. <c>Detail</c> is the reason as
    /// "code:value" (<see cref="LeftOutReason"/>): a blocker code, or <see cref="OtherApplication"/>.
    /// </summary>
    public const string AccountLeftOut = "accountLeftOut";
    /// <summary>
    /// An earlier run reported an error while it created the object and did not find it then; the only
    /// object of the name now is used as the one it made. A person checks it in Teams.
    /// </summary>
    public const string CreatedAfterError = "createdAfterError";
    /// <summary>The reason of <see cref="AccountLeftOut"/> for an account of an application that is not part of a phone system.</summary>
    public const string OtherApplication = "otherApplication";

    // Blockers: the import does not run.
    /// <summary>An auto attendant, call queue or schedule of the same name exists in the target. Use a name prefix.</summary>
    public const string NameTaken = "nameTaken";
    /// <summary>The sign-in name of a resource account is used by a user or by an account of the other kind.</summary>
    public const string AccountTaken = "accountTaken";
    /// <summary>A resource account of the target serves an object that this import did not create.</summary>
    public const string AccountInUse = "accountInUse";
    /// <summary>The domain of a resource account is not a domain of the target tenant. Give a domain map.</summary>
    public const string DomainMissing = "domainMissing";
    /// <summary>More than one group of the name exists in the target.</summary>
    public const string GroupAmbiguous = "groupAmbiguous";
    /// <summary>A distribution list, a mail-enabled security group or a dynamic group: Microsoft Graph cannot create it.</summary>
    public const string GroupNotCreatable = "groupNotCreatable";
    /// <summary>A schedule has a type this version does not create.</summary>
    public const string ScheduleType = "scheduleType";
    /// <summary>
    /// An earlier run reported an error while it created the object, and an object of the name is in the
    /// target now, but it cannot be told to be that one: its settings differ, or another failed create
    /// of the import used the name.
    /// </summary>
    public const string NameTakenAfterError = "nameTakenAfterError";
    /// <summary>A resource account that serves no auto attendant or call queue of the package is created.</summary>
    public const string AccountUnused = "accountUnused";

    private const int Retries = 8;
    private const int RetryDelaySeconds = 15;

    // A new resource account is not visible to every service at once. Only these errors are worth a wait.
    private const string RetryOn = "does not exist|not found|NotFound|invalid usage location";

    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    private static readonly string[] QueuePromptKinds = { "SharedVoicemail", "Disconnect", "RedirectPerson", "RedirectVoiceApp", "RedirectPhoneNumber", "RedirectVoicemail" };

    // ---- reading the target ---------------------------------------------------------------------

    /// <summary>Reads the tenant, its domains and its licenses. Only reads.</summary>
    public static string GetReadTargetTenantCommand() => ReadTenantTemplate;

    /// <summary>
    /// Reads the objects of the target the import depends on, by sign-in name and by name, and the
    /// objects an earlier run created, by the ID in its journal (key to ID). Only reads.
    /// </summary>
    public static string GetReadTargetObjectsCommand(
        IEnumerable<string> upns,
        IEnumerable<string> groupNames,
        IEnumerable<string> attendantNames,
        IEnumerable<string> queueNames,
        IEnumerable<string> scheduleNames,
        IReadOnlyDictionary<string, string>? journaled = null)
    {
        List<string> Ids(string kind)
            => Clean((journaled ?? new Dictionary<string, string>())
                .Where(entry => string.Equals(KindOf(entry.Key), kind, StringComparison.Ordinal) && Guid.TryParse(entry.Value, out _))
                .Select(entry => entry.Value));
        return ReadObjectsTemplate.Replace("__REQUEST__", Encode(new
        {
            upns = Clean(upns),
            groups = Clean(groupNames),
            attendants = Clean(attendantNames),
            queues = Clean(queueNames),
            schedules = Clean(scheduleNames),
            journal = new
            {
                accounts = Ids(AccountKind),
                groups = Ids(GroupKind),
                attendants = Ids(AttendantKind),
                queues = Ids(QueueKind),
                schedules = Ids(ScheduleKind)
            }
        }), StringComparison.Ordinal);
    }

    /// <summary>Reads the target and compares it with the package. Only reads the tenant.</summary>
    /// <exception cref="InvalidDataException">The package or the target cannot be read.</exception>
    public static async Task<MigrationImportPlan> CompareAsync(
        Func<string, string, Task<OperationResult<string>>> read,
        string packageFolder,
        MigrationImportOptions options,
        string? connectedTenantId = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(options);
        var folder = Path.GetFullPath(packageFolder);
        var document = MigrationPackage.ReadFolder(folder);

        var tenant = Parse<MigrationTarget>(await RunAsync(read, GetReadTargetTenantCommand(), "MigrationImportReadTenant"));
        if (!string.Equals(tenant.TenantId, tenant.GraphTenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Microsoft Teams ({tenant.TenantId}) and Microsoft Graph ({tenant.GraphTenantId}) are connected to different tenants. Connect both to the target tenant.");
        }

        if (!string.IsNullOrWhiteSpace(connectedTenantId) && !string.Equals(connectedTenantId.Trim(), tenant.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"The tenant that was read ({tenant.TenantId}) is not the tenant this session is connected to ({connectedTenantId.Trim()}).");
        }

        if (string.Equals(tenant.TenantId, document.Source.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The connected tenant is the tenant the package was read from. Connect to the target tenant.");
        }

        var journal = MigrationImportJournal.Read(folder, tenant.TenantId);
        var request = Request(document, options);
        var objects = Parse<MigrationTarget>(await RunAsync(
            read,
            GetReadTargetObjectsCommand(
                request.Upns, request.Groups, request.Attendants, request.Queues, request.Schedules,
                journal.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Id, StringComparer.Ordinal)),
            "MigrationImportReadObjects"));
        if (!string.Equals(objects.TenantId, tenant.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The target changed between two reads. Check again.");
        }

        var target = new MigrationTarget
        {
            TenantId = tenant.TenantId,
            GraphTenantId = tenant.GraphTenantId,
            Name = tenant.Name,
            Domains = tenant.Domains,
            Skus = tenant.Skus,
            Users = objects.Users,
            Accounts = objects.Accounts,
            Groups = objects.Groups,
            Attendants = objects.Attendants,
            Queues = objects.Queues,
            Schedules = objects.Schedules
        };
        return Compare(document, folder, target, options, journal);
    }

    // ---- comparing --------------------------------------------------------------------------------

    /// <summary>Compares a package with a target that was read. Does not touch the tenant.</summary>
    public static MigrationImportPlan Compare(
        MigrationPackageDocument document,
        string packageFolder,
        MigrationTarget target,
        MigrationImportOptions options,
        MigrationImportJournal? journal = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        var builder = new PlanBuilder(document, Path.GetFullPath(packageFolder), target, options, journal ?? new MigrationImportJournal { TargetTenantId = target.TenantId });
        return builder.Build();
    }

    /// <summary>The script that creates the plan in the target. It stops before any change when Teams or Graph is connected to another tenant.</summary>
    /// <exception cref="InvalidOperationException">The plan has blockers or nothing to do.</exception>
    public static string GetApplyCommand(MigrationImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanApply)
        {
            throw new InvalidOperationException(plan.Blockers.Any()
                ? "The import cannot run: " + string.Join(" ", plan.Blockers.Select(point => point.Message))
                : "The target already has every object of the package. There is nothing to do.");
        }

        var payload = (JsonObject)plan.Steps.DeepClone();
        payload["retries"] = Retries;
        payload["retryDelaySeconds"] = RetryDelaySeconds;
        payload["retryOn"] = RetryOn;
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        return TenantFence.Wrap(ApplyTemplate.Replace("__PLAN__", encoded, StringComparison.Ordinal), plan.TargetTenantId);
    }

    /// <summary>Reads what a run of the import script did.</summary>
    public static MigrationImportOutcome ParseOutcome(string? output)
    {
        var created = new List<MigrationImportCreated>();
        var done = new List<MigrationImportCreated>();
        var failed = new List<MigrationImportProblem>();
        var skipped = new List<MigrationImportProblem>();
        var unsure = new Dictionary<string, string>(StringComparer.Ordinal);
        var completed = false;
        foreach (var raw in (output ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith(CreatedMarker, StringComparison.Ordinal) || line.StartsWith(DoneMarker, StringComparison.Ordinal))
            {
                var isCreated = line.StartsWith(CreatedMarker, StringComparison.Ordinal);
                var into = isCreated ? created : done;
                var parts = line[(isCreated ? CreatedMarker : DoneMarker).Length..].Split('|', 3);
                if (parts.Length == 3 && into.All(item => item.Key != parts[0]))
                {
                    into.Add(new MigrationImportCreated(parts[0], KindOf(parts[0]), parts[1], parts[2]));
                }
            }
            else if (line.StartsWith(UnsureMarker, StringComparison.Ordinal))
            {
                var parts = line[UnsureMarker.Length..].Split('|', 2);
                if (parts.Length == 2)
                {
                    unsure[parts[0]] = parts[1];
                }
            }
            else if (line.StartsWith(FailedMarker, StringComparison.Ordinal))
            {
                var parts = line[FailedMarker.Length..].Split('|', 2);
                failed.Add(new MigrationImportProblem(parts[0], parts.Length > 1 ? parts[1] : string.Empty));
            }
            else if (line.StartsWith(SkippedMarker, StringComparison.Ordinal))
            {
                var parts = line[SkippedMarker.Length..].Split('|', 2);
                skipped.Add(new MigrationImportProblem(parts[0], parts.Length > 1 ? parts[1] : string.Empty));
            }
            else if (line == CompletedLine)
            {
                completed = true;
            }
        }

        return new MigrationImportOutcome(created, failed, skipped, completed) { Done = done, Unsure = unsure };
    }

    /// <summary>Writes what a run created and changed to the journal beside the package, so the next run reuses it.</summary>
    /// <exception cref="IOException">The journal cannot be written. The next comparison then finds the new objects as taken.</exception>
    public static void RecordOutcome(MigrationImportPlan plan, MigrationImportOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Created.Count == 0 && outcome.Done.Count == 0 && outcome.Unsure.Count == 0 && plan.Adopted.Count == 0)
        {
            return;
        }

        var journal = MigrationImportJournal.Read(plan.PackageFolder, plan.TargetTenantId);
        foreach (var (key, name) in outcome.Unsure)
        {
            journal.Unsure[key] = name;
        }

        // An object the comparison took up after a late error is the import's own from now on: the next
        // comparison finds it by its ID, also once its follow-up steps hold the same ID.
        foreach (var item in plan.Adopted.Concat(outcome.Created).Concat(outcome.Done))
        {
            journal.Unsure.Remove(item.Key);
            journal.Entries[item.Key] = new MigrationImportJournalEntry(item.Id, item.Name);
        }

        journal.Write(plan.PackageFolder);
    }

    /// <summary>The point as an English sentence, with the object it is about.</summary>
    public static string Describe(MigrationImportPoint point) => $"{point.ObjectName}: {Sentence(point)}";

    /// <summary>The point as an English sentence, without the object it is about. The desktop catalog has the same text.</summary>
    public static string Sentence(MigrationImportPoint point) => point.Code switch
    {
        UserLeftOut => $"The user {point.Detail} is not in the target tenant and is left out.",
        GroupLeftOut => $"The group {point.Detail} did not exist in the source tenant and is left out.",
        TargetLeftOut => $"Calls to {point.Detail} are left out, because this target is not created.",
        MemberLeftOut => $"The member {point.Detail} is not added.",
        LicenseMissing => "No free Teams Phone Resource Account license in the target tenant. Assign the license by hand.",
        AttendantCycle => $"Calls to {point.Detail} are left out, because the auto attendants send calls to each other. Set this target by hand after the import.",
        CallbackOff => "The callback stays off, because the group that gets its e-mail is not created. Switch it on by hand.",
        CreatedEarlier => $"An earlier run of this import created this object as {point.Detail}. It is used under that name.",
        CreatedAfterError => "An earlier run of this import reported an error while it created this object, and the object appeared afterwards. It is used: check it in Teams.",
        AccountLeftOut => $"The resource account is no auto attendant's or call queue's own account and is left out. {Sentence(LeftOutReason(point))} Create it by hand if it is needed.",
        OtherApplication => $"It belongs to the application {point.Detail}, which is not part of the phone system.",
        NameTaken => "The name is taken in the target tenant. Use a name prefix.",
        NameTakenAfterError => "An earlier run of this import reported an error while it created this object. An object of this name is in the target tenant, but the import cannot tell it is the one it made. Check it in Teams: delete it if the import made it and check again, or use a name prefix.",
        AccountUnused => "The resource account serves no auto attendant or call queue of the package. It is created, and gets a license when the source account had one. Delete it afterwards if it is not needed.",
        AccountTaken => $"The sign-in name {point.Detail} is taken in the target tenant.",
        AccountInUse => $"The resource account serves the object {point.Detail} in the target tenant. Remove that link, or map the sign-in name to another domain.",
        DomainMissing => $"The domain {point.Detail} is not a domain of the target tenant. Give a domain map.",
        GroupAmbiguous => $"The target tenant has {point.Detail} groups of this name.",
        GroupNotCreatable => "Microsoft Graph cannot create a distribution list, a mail-enabled security group or a dynamic group. Create the group by hand, then check again: the import uses it by name.",
        ScheduleType => $"The schedule type {point.Detail} is not created by this version.",
        _ => $"{point.Code} {point.Detail}".Trim()
    };

    /// <summary>The settings of an auto attendant that tell it from another of the same name.</summary>
    public static string Facts(MigrationAutoAttendant attendant) => attendant.LanguageId + "|" + attendant.TimeZoneId;

    /// <summary>The settings of a call queue that tell it from another of the same name.</summary>
    public static string Facts(MigrationCallQueue queue) => queue.LanguageId + "|" + queue.RoutingMethod;

    /// <summary>The setting of a schedule that tells it from another of the same name.</summary>
    public static string Facts(MigrationSchedule schedule) => schedule.Type;

    /// <summary>The reason of an <see cref="AccountLeftOut"/> point as a point of its own, for its sentence.</summary>
    public static MigrationImportPoint LeftOutReason(MigrationImportPoint point)
    {
        var colon = point.Detail.IndexOf(':', StringComparison.Ordinal);
        return colon < 0
            ? point with { Code = point.Detail, Detail = string.Empty }
            : point with { Code = point.Detail[..colon], Detail = point.Detail[(colon + 1)..] };
    }

    /// <summary>The kind of an object, from its key.</summary>
    public static string KindOf(string key)
    {
        var colon = key.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? key : key[..colon];
    }

    // ---- the plan ---------------------------------------------------------------------------------

    private sealed record TargetRequest(List<string> Upns, List<string> Groups, List<string> Attendants, List<string> Queues, List<string> Schedules);

    private static TargetRequest Request(MigrationPackageDocument document, MigrationImportOptions options)
    {
        var upns = document.Users.Where(user => user.Found && !string.IsNullOrWhiteSpace(user.UserPrincipalName))
            .Select(user => options.MapUpn(user.UserPrincipalName))
            .Concat(ImportedAccounts(document).Select(account => options.MapUpn(account.UserPrincipalName)))
            .ToList();
        return new TargetRequest(
            upns,
            document.Groups.Where(group => group.Found).Select(group => options.Name(group.DisplayName)).ToList(),
            document.AutoAttendants.Select(attendant => options.Name(attendant.Name)).ToList(),
            document.CallQueues.Select(queue => options.Name(queue.Name)).ToList(),
            UsedSchedules(document).Select(schedule => options.Name(schedule.Name)).ToList());
    }

    /// <summary>The own resource accounts of the auto attendants and call queues of the package. Only these can stop the import.</summary>
    private static HashSet<string> ServedAccountIds(MigrationPackageDocument document)
        => document.AutoAttendants.SelectMany(attendant => attendant.ResourceAccountIds)
            .Concat(document.CallQueues.SelectMany(queue => queue.ResourceAccountIds))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> CallerIdAccountIds(MigrationPackageDocument document)
        => document.CallQueues.SelectMany(queue => queue.OboResourceAccountIds).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsPhoneSystemAccount(MigrationResourceAccount account, HashSet<string> served, HashSet<string> callerIds)
        => served.Contains(account.Id) ||
           callerIds.Contains(account.Id) ||
           string.Equals(account.ApplicationId, ConstantsService.TeamsPhone.AutoAttendantAppId, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(account.ApplicationId, ConstantsService.TeamsPhone.CallQueueAppId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The resource accounts the import creates: the own accounts of auto attendants and call queues,
    /// then the caller-ID accounts of call queues, then the auto attendant and call queue accounts that
    /// serve nothing (one can hold a number kept for later), in this order, so the free licenses go to
    /// the first ones. Accounts of other applications are not part of the phone system.
    /// </summary>
    private static IEnumerable<MigrationResourceAccount> ImportedAccounts(MigrationPackageDocument document)
    {
        var served = ServedAccountIds(document);
        var callerIds = CallerIdAccountIds(document);
        return document.ResourceAccounts
            .Where(account => IsPhoneSystemAccount(account, served, callerIds))
            .OrderBy(account => served.Contains(account.Id) ? 0 : callerIds.Contains(account.Id) ? 1 : 2)
            .ThenBy(account => account.UserPrincipalName, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<MigrationSchedule> UsedSchedules(MigrationPackageDocument document)
    {
        var used = document.AutoAttendants.SelectMany(attendant => attendant.CallHandlingAssociations.Select(link => link.ScheduleId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return document.Schedules.Where(schedule => used.Contains(schedule.Id));
    }

    private sealed class PlanBuilder
    {
        private readonly MigrationPackageDocument _document;
        private readonly string _folder;
        private readonly MigrationTarget _target;
        private readonly MigrationImportOptions _options;
        private readonly MigrationImportJournal _journal;
        private readonly List<MigrationImportItem> _items = new();
        private readonly List<MigrationImportPoint> _points = new();
        private readonly List<MigrationImportCreated> _adopted = new();
        private readonly JsonObject _existing = new();
        private readonly JsonArray _steps = new();
        private readonly JsonArray _later = new();

        /// <summary>Source user ID to target user ID, for the users found in the target.</summary>
        private readonly Dictionary<string, string> _users = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Source group ID to its value in the plan: the target ID, or a reference to the group the import creates.</summary>
        private readonly Dictionary<string, Func<JsonNode>> _groups = new(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _accounts = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Source account ID to the account of the same sign-in name that exists in the target.</summary>
        private readonly Dictionary<string, MigrationTargetAccount> _existingAccounts = new(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _audio = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _schedules = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _attendants;

        /// <summary>The auto attendants planned so far. A call to one that is not planned yet would close a circle.</summary>
        private readonly HashSet<string> _attendantsPlanned = new(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _queues;

        public PlanBuilder(MigrationPackageDocument document, string folder, MigrationTarget target, MigrationImportOptions options, MigrationImportJournal journal)
        {
            _document = document;
            _folder = folder;
            _target = target;
            _options = options;
            _journal = journal;
            _attendants = document.AutoAttendants.Select(attendant => attendant.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _queues = document.CallQueues.Select(queue => queue.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public MigrationImportPlan Build()
        {
            MapUsers();
            PlanGroups();
            PlanAccounts();
            PlanAudio();
            PlanSchedules();
            foreach (var queue in _document.CallQueues.OrderBy(queue => queue.Name, StringComparer.OrdinalIgnoreCase))
            {
                PlanQueue(queue);
            }

            foreach (var attendant in AttendantOrder())
            {
                PlanAttendant(attendant);
                _attendantsPlanned.Add(attendant.Id);
            }

            PlanLinks();
            foreach (var step in _later)
            {
                _steps.Add(step!.DeepClone());
            }

            var steps = new JsonObject { ["existing"] = _existing, ["steps"] = _steps };
            // An audio file that exists is only looked up for the objects that use it: alone it is nothing to do.
            var pending = _steps
                .Where(step => step!["kind"]?.GetValue<string>() != AudioKind || step["existingId"] is null)
                .Select(step => new MigrationImportStep(step!["key"]!.GetValue<string>(), step["kind"]!.GetValue<string>(), step["name"]?.GetValue<string>() ?? string.Empty))
                .ToList();
            var targetRead = State();
            return new MigrationImportPlan
            {
                TargetTenantId = _target.TenantId,
                TargetName = _target.Name,
                SourceTenantId = _document.Source.TenantId,
                SourceName = _document.Source.Name,
                PackageFolder = _folder,
                Items = _items,
                Points = _points.Distinct().ToList(),
                // Found again from the package, so a package of an earlier version names what this version leaves out.
                PackagePoints = MigrationPackage.FindOpenPoints(_document)
                    .Where(point => point.Code is not (MigrationPackage.UserNotFound or MigrationPackage.GroupNotFound))
                    .ToList(),
                TargetState = targetRead + "|" + JsonSerializer.Serialize(_journal.Entries),
                TargetRead = targetRead,
                TargetNames = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    // The read answers every name it was asked for; a name without IDs does not exist.
                    [AttendantKind] = Existing(_target.Attendants),
                    [QueueKind] = Existing(_target.Queues),
                    [ScheduleKind] = Existing(_target.Schedules),
                    [GroupKind] = Existing(_target.Groups),
                    [AccountKind] = _target.Accounts.Select(item => item.Upn)
                        .Concat(_target.Users.Where(user => user.Found).Select(user => user.Upn))
                        .ToList()
                },
                Adopted = _adopted,
                Steps = steps,
                Pending = pending
            };
        }

        private static List<string> Existing(List<MigrationTargetNamed> named)
            => named.Where(item => item.Ids.Count > 0).Select(item => item.Name).ToList();

        /// <summary>
        /// The target as far as the plan depends on it. Of the licenses only the Phone System license
        /// of the resource accounts counts: the other licenses of a tenant change all day and would
        /// refuse every plan between the comparison and the run.
        /// </summary>
        private string State()
        {
            var skus = _target.Skus.Where(sku => string.Equals(sku.SkuPartNumber, PhoneSystemSku, StringComparison.OrdinalIgnoreCase)).ToList();
            var ids = skus.Select(sku => sku.SkuId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var state = new MigrationTarget
            {
                TenantId = _target.TenantId,
                GraphTenantId = _target.GraphTenantId,
                Name = _target.Name,
                Domains = _target.Domains,
                Skus = skus,
                Users = _target.Users.Select(user => new MigrationTargetUser
                {
                    Upn = user.Upn,
                    Found = user.Found,
                    Id = user.Id,
                    UsageLocation = user.UsageLocation,
                    SkuIds = user.SkuIds.Where(ids.Contains).ToList()
                }).ToList(),
                Accounts = _target.Accounts,
                Groups = _target.Groups,
                Attendants = _target.Attendants,
                Queues = _target.Queues,
                Schedules = _target.Schedules
            };
            return JsonSerializer.Serialize(state, ReadOptions);
        }

        // ---- users and groups ----

        private void MapUsers()
        {
            foreach (var user in _document.Users.Where(user => user.Found))
            {
                var found = FindUser(_options.MapUpn(user.UserPrincipalName));
                if (found is not null)
                {
                    _users[user.Id] = found.Id;
                }
            }
        }

        private MigrationTargetUser? FindUser(string upn)
            => _target.Users.FirstOrDefault(user => user.Found && string.Equals(user.Upn, upn, StringComparison.OrdinalIgnoreCase));

        private string UserLabel(string sourceId)
        {
            var user = _document.Users.FirstOrDefault(user => string.Equals(user.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            return user is { Found: true } ? _options.MapUpn(user.UserPrincipalName) : sourceId;
        }

        /// <summary>The target ID of a user, or null with a point.</summary>
        private string? User(string sourceId, string objectType, string objectName)
        {
            if (_users.TryGetValue(sourceId, out var id))
            {
                return id;
            }

            _points.Add(new MigrationImportPoint(UserLeftOut, objectType, objectName, UserLabel(sourceId), false));
            return null;
        }

        private JsonNode? Group(string sourceId, string objectType, string objectName)
        {
            if (_groups.TryGetValue(sourceId, out var value))
            {
                return value();
            }

            var group = _document.Groups.FirstOrDefault(group => string.Equals(group.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            _points.Add(new MigrationImportPoint(group is { Found: true } ? TargetLeftOut : GroupLeftOut, objectType, objectName,
                group is { Found: true } ? _options.Name(group.DisplayName) : sourceId, false));
            return null;
        }

        private void PlanGroups()
        {
            foreach (var group in _document.Groups.Where(group => group.Found).OrderBy(group => group.DisplayName, StringComparer.OrdinalIgnoreCase))
            {
                var key = GroupKind + ":" + group.Id;
                var name = _options.Name(group.DisplayName);
                var ids = IdsFor(key, GroupKind, _target.Groups, name);
                if (ids.Count > 1)
                {
                    Block(key, GroupKind, group.DisplayName, name, GroupAmbiguous, ids.Count.ToString(CultureInfo.InvariantCulture));
                    continue;
                }

                if (ids.Count == 1)
                {
                    var id = ids[0];
                    _existing[key] = id;
                    _groups[group.Id] = () => JsonValue.Create(id)!;
                    // A group this import created gets the members an earlier run could not add; any other group is used as it is.
                    var present = _target.Groups.Where(item => item.Ids.Contains(id, StringComparer.OrdinalIgnoreCase)).SelectMany(item => item.Members);
                    var missing = Created(key, id) ? Members(group, name, present) : new JsonArray();
                    if (missing.Count > 0)
                    {
                        _steps.Add(new JsonObject { ["key"] = key, ["kind"] = GroupKind, ["name"] = name, ["members"] = missing });
                    }

                    _items.Add(new MigrationImportItem(key, GroupKind, group.DisplayName, name, MigrationImportAction.Reuse, id));
                    continue;
                }

                if (!CanCreate(group))
                {
                    Block(key, GroupKind, group.DisplayName, name, GroupNotCreatable, string.Empty);
                    continue;
                }

                var members = Members(group, name, Array.Empty<string>());
                var nickname = new string((_options.NamePrefix + group.MailNickname).Where(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.').ToArray());
                var parameters = new JsonObject
                {
                    ["DisplayName"] = name,
                    ["MailNickname"] = string.IsNullOrEmpty(nickname) ? "group" + group.Id[..8] : nickname,
                    ["MailEnabled"] = group.MailEnabled,
                    ["SecurityEnabled"] = group.SecurityEnabled
                };
                Set(parameters, "Description", group.Description);
                if (group.GroupTypes.Count > 0)
                {
                    parameters["GroupTypes"] = new JsonArray(group.GroupTypes.Select(type => (JsonNode?)JsonValue.Create(type)).ToArray());
                }

                Set(parameters, "Visibility", group.Visibility);
                _steps.Add(new JsonObject { ["key"] = key, ["kind"] = GroupKind, ["name"] = name, ["params"] = parameters, ["members"] = members });
                _groups[group.Id] = () => Ref(key);
                _items.Add(new MigrationImportItem(key, GroupKind, group.DisplayName, name, MigrationImportAction.Create, $"{members.Count} member(s)"));
            }
        }

        /// <summary>The target IDs of the members of a source group that are not among <paramref name="present"/>. A member that is not in the target gets a point.</summary>
        private JsonArray Members(MigrationGroup group, string name, IEnumerable<string> present)
        {
            var have = present.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var members = new JsonArray();
            foreach (var memberId in group.MemberIds)
            {
                if (!_users.TryGetValue(memberId, out var userId))
                {
                    _points.Add(new MigrationImportPoint(MemberLeftOut, MigrationPackage.GroupType, name, UserLabel(memberId), false));
                }
                else if (!have.Contains(userId))
                {
                    members.Add(userId);
                }
            }

            return members;
        }

        /// <summary>
        /// Microsoft Graph creates a Microsoft 365 group and a security group. A distribution list, a
        /// mail-enabled security group and a dynamic group must be made in Exchange or by hand.
        /// </summary>
        private static bool CanCreate(MigrationGroup group)
            => !group.GroupTypes.Contains("DynamicMembership", StringComparer.OrdinalIgnoreCase) &&
               (group.GroupTypes.Contains("Unified", StringComparer.OrdinalIgnoreCase) || (!group.MailEnabled && group.SecurityEnabled));

        /// <summary>True when an earlier run of this import created the object of the key with this ID.</summary>
        private bool Created(string key, string id)
            => _journal.Entries.TryGetValue(key, out var entry) && string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase);

        // ---- resource accounts ----

        private void PlanAccounts()
        {
            var sku = _target.Skus.FirstOrDefault(sku => string.Equals(sku.SkuPartNumber, PhoneSystemSku, StringComparison.OrdinalIgnoreCase));
            var free = sku is null ? 0 : Math.Max(0, sku.Enabled - sku.Consumed);
            var served = ServedAccountIds(_document);
            var callerIds = CallerIdAccountIds(_document);
            foreach (var account in _document.ResourceAccounts.Where(account => !IsPhoneSystemAccount(account, served, callerIds)))
            {
                _points.Add(new MigrationImportPoint(AccountLeftOut, MigrationPackage.ResourceAccountType, _options.MapUpn(account.UserPrincipalName), OtherApplication + ":" + account.ApplicationId, false));
            }

            foreach (var account in ImportedAccounts(_document))
            {
                var key = AccountKind + ":" + account.Id;
                // Only an auto attendant's or call queue's own account stops the import. A caller-ID account
                // and one that serves nothing are left out with a point; the queue is then made without that caller ID.
                void Refuse(string code, string detail)
                {
                    if (served.Contains(account.Id))
                    {
                        Block(key, AccountKind, account.UserPrincipalName, _options.MapUpn(account.UserPrincipalName), code, detail);
                    }
                    else
                    {
                        _points.Add(new MigrationImportPoint(AccountLeftOut, MigrationPackage.ResourceAccountType, _options.MapUpn(account.UserPrincipalName), code + ":" + detail, false));
                    }
                }

                var upn = _options.MapUpn(account.UserPrincipalName);
                var name = _options.Name(account.DisplayName);
                // The account an earlier run created is used whatever its sign-in name is now.
                var journaled = _journal.Entries.TryGetValue(key, out var entry)
                    ? _target.Accounts.FirstOrDefault(found => string.Equals(found.Id, entry.Id, StringComparison.OrdinalIgnoreCase))
                    : null;
                var domain = upn[(upn.LastIndexOf('@') + 1)..];
                if (journaled is null && !_target.Domains.Contains(domain, StringComparer.OrdinalIgnoreCase))
                {
                    Refuse(DomainMissing, domain);
                    continue;
                }

                if (journaled is not null && !string.Equals(journaled.Upn, upn, StringComparison.OrdinalIgnoreCase))
                {
                    _points.Add(new MigrationImportPoint(CreatedEarlier, MigrationPackage.ResourceAccountType, upn, journaled.Upn, false));
                }

                var existing = journaled ?? _target.Accounts.FirstOrDefault(found => string.Equals(found.Upn, upn, StringComparison.OrdinalIgnoreCase));
                var user = FindUser(existing?.Upn ?? upn);
                if (existing is null && user is not null)
                {
                    Refuse(AccountTaken, upn);
                    continue;
                }

                if (existing is not null && !string.Equals(existing.ApplicationId, account.ApplicationId, StringComparison.OrdinalIgnoreCase))
                {
                    Refuse(AccountTaken, upn);
                    continue;
                }

                var ours = existing is not null && Created(key, existing.Id);
                if (existing is not null && !string.IsNullOrWhiteSpace(existing.ConfigurationId) &&
                    !_journal.Entries.Values.Any(entry => string.Equals(entry.Id, existing.ConfigurationId, StringComparison.OrdinalIgnoreCase)))
                {
                    // Its link would fail at the end of the run, after everything else was created.
                    Refuse(AccountInUse, existing.ConfigurationId);
                    continue;
                }

                var wantsLicense = account.Licenses.Count > 0 || !string.IsNullOrEmpty(account.DirectoryError);
                var hasLicense = sku is not null && user is not null && user.SkuIds.Contains(sku.SkuId, StringComparer.OrdinalIgnoreCase);
                string? skuId = null;
                if (wantsLicense && !hasLicense)
                {
                    if (free > 0)
                    {
                        skuId = sku!.SkuId;
                        free--;
                    }
                    else
                    {
                        _points.Add(new MigrationImportPoint(LicenseMissing, MigrationPackage.ResourceAccountType, upn, string.Empty, false));
                    }
                }

                if (existing is null && !served.Contains(account.Id) && !callerIds.Contains(account.Id))
                {
                    _points.Add(new MigrationImportPoint(AccountUnused, MigrationPackage.ResourceAccountType, upn, string.Empty, false));
                }

                // An account this import did not create keeps the usage location it has.
                var usageLocation = string.IsNullOrWhiteSpace(account.UsageLocation) ||
                                    (user is not null && string.Equals(user.UsageLocation, account.UsageLocation, StringComparison.OrdinalIgnoreCase)) ||
                                    (existing is not null && !ours && !string.IsNullOrWhiteSpace(user?.UsageLocation))
                    ? null
                    : account.UsageLocation;
                if (existing is not null)
                {
                    _existing[key] = existing.Id;
                    _existingAccounts[account.Id] = existing;
                }

                _accounts.Add(account.Id);
                if (existing is not null && usageLocation is null && skuId is null)
                {
                    _items.Add(new MigrationImportItem(key, AccountKind, account.UserPrincipalName, upn, MigrationImportAction.Reuse, existing.Id));
                    continue;
                }

                var step = new JsonObject
                {
                    ["key"] = key,
                    ["kind"] = AccountKind,
                    ["name"] = upn,
                    ["upn"] = upn,
                    ["displayName"] = name,
                    ["applicationId"] = account.ApplicationId
                };
                Set(step, "usageLocation", usageLocation);
                Set(step, "skuId", skuId);
                _steps.Add(step);
                _items.Add(new MigrationImportItem(
                    key, AccountKind, account.UserPrincipalName, upn,
                    existing is null ? MigrationImportAction.Create : MigrationImportAction.Reuse,
                    existing?.Id ?? (skuId is null ? string.Empty : PhoneSystemSku)));
            }
        }

        private JsonNode? Account(string sourceId, string objectType, string objectName)
        {
            if (_accounts.Contains(sourceId))
            {
                return Ref(AccountKind + ":" + sourceId);
            }

            var account = _document.ResourceAccounts.FirstOrDefault(account => string.Equals(account.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            _points.Add(new MigrationImportPoint(TargetLeftOut, objectType, objectName, account?.UserPrincipalName ?? sourceId, false));
            return null;
        }

        /// <summary>A caller-ID account. One left out has its own point already; its queue gets no caller ID.</summary>
        private JsonNode? CallerIdAccount(string sourceId, string objectType, string objectName)
        {
            if (_accounts.Contains(sourceId))
            {
                return Ref(AccountKind + ":" + sourceId);
            }

            var account = _document.ResourceAccounts.FirstOrDefault(account => string.Equals(account.Id, sourceId, StringComparison.OrdinalIgnoreCase));
            if (account is null)
            {
                _points.Add(new MigrationImportPoint(TargetLeftOut, objectType, objectName, sourceId, false));
            }

            return null;
        }

        // ---- audio ----

        private void PlanAudio()
        {
            foreach (var audio in _document.AudioFiles.Where(audio => audio.Downloaded).OrderBy(audio => audio.PackageFile, StringComparer.Ordinal))
            {
                var key = AudioKind + ":" + audio.Id;
                var path = Path.GetFullPath(Path.Combine(_folder, audio.PackageFile.Replace('/', Path.DirectorySeparatorChar)));
                var step = new JsonObject
                {
                    ["key"] = key,
                    ["kind"] = AudioKind,
                    ["name"] = audio.FileName,
                    ["application"] = audio.Application,
                    ["path"] = path
                };
                var reused = _journal.Entries.TryGetValue(key, out var entry);
                if (reused)
                {
                    step["existingId"] = entry!.Id;
                }

                _steps.Add(step);
                _audio.Add(audio.Id);
                _items.Add(new MigrationImportItem(key, AudioKind, audio.FileName, audio.FileName,
                    reused ? MigrationImportAction.Reuse : MigrationImportAction.Create, audio.Application));
            }
        }

        private JsonNode? AudioObject(MigrationAudioReference? audio)
            => audio is not null && _audio.Contains(audio.Id) ? new JsonObject { ["audio"] = AudioKind + ":" + audio.Id } : null;

        private JsonNode? AudioId(MigrationAudioReference? audio)
            => audio is not null && _audio.Contains(audio.Id) ? Ref(AudioKind + ":" + audio.Id) : null;

        // ---- schedules ----

        private void PlanSchedules()
        {
            foreach (var schedule in UsedSchedules(_document).OrderBy(schedule => schedule.Name, StringComparer.OrdinalIgnoreCase))
            {
                var key = ScheduleKind + ":" + schedule.Id;
                var name = _options.Name(schedule.Name);
                if (!TakeName(key, ScheduleKind, schedule.Name, name, _target.Schedules, Facts(schedule)))
                {
                    if (_existing.ContainsKey(key))
                    {
                        _schedules.Add(schedule.Id);
                    }

                    continue;
                }

                var parameters = new JsonObject { ["Name"] = name };
                if (string.Equals(schedule.Type, "WeeklyRecurrence", StringComparison.OrdinalIgnoreCase))
                {
                    parameters["WeeklyRecurrentSchedule"] = true;
                    foreach (var day in new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" })
                    {
                        if (schedule.WeeklyHours.TryGetValue(day, out var ranges) && ranges.Count > 0)
                        {
                            parameters[day + "Hours"] = new JsonArray(ranges.Select(range => (JsonNode?)New(
                                "New-CsOnlineTimeRange", new JsonObject { ["Start"] = range.Start, ["End"] = TimeOfDay(range.End) })).ToArray());
                        }
                    }

                    if (schedule.ComplementEnabled == true)
                    {
                        parameters["Complement"] = true;
                    }
                }
                else if (string.Equals(schedule.Type, "Fixed", StringComparison.OrdinalIgnoreCase))
                {
                    parameters["FixedSchedule"] = true;
                    if (schedule.DateRanges.Count > 0)
                    {
                        parameters["DateTimeRanges"] = new JsonArray(schedule.DateRanges.Select(range => (JsonNode?)New(
                            "New-CsOnlineDateTimeRange",
                            new JsonObject { ["Start"] = TeamsDate(range.Start), ["End"] = TeamsDate(range.End) })).ToArray());
                    }
                }
                else
                {
                    _items.RemoveAt(_items.Count - 1);
                    Block(key, ScheduleKind, schedule.Name, name, ScheduleType, schedule.Type);
                    continue;
                }

                AddCreate(key, ScheduleKind, name, New("New-CsOnlineSchedule", parameters));
                _schedules.Add(schedule.Id);
            }
        }

        // ---- call queues ----

        private void PlanQueue(MigrationCallQueue queue)
        {
            var key = QueueKind + ":" + queue.Id;
            var name = _options.Name(queue.Name);
            var create = TakeName(key, QueueKind, queue.Name, name, _target.Queues, Facts(queue));
            if (!create && !_existing.ContainsKey(key))
            {
                return;
            }

            // New-CsCallQueue has no -Description: the package names the description as a setting that is not created again.
            const string type = MigrationPackage.CallQueueType;
            var p = new JsonObject { ["Name"] = name };
            Set(p, "RoutingMethod", queue.RoutingMethod);
            if (queue.AgentAlertTime is { } alert)
            {
                p["AgentAlertTime"] = alert;
            }

            p["AllowOptOut"] = queue.AllowOptOut;
            p["ConferenceMode"] = queue.ConferenceMode;
            p["PresenceBasedRouting"] = queue.PresenceBasedRouting;
            Set(p, "LanguageId", queue.LanguageId);
            SetArray(p, "DistributionLists", queue.DistributionLists.Select(id => Group(id, type, name)));
            SetArray(p, "Users", queue.Users.Select(id => (JsonNode?)Value(User(id, type, name))));
            if (!string.IsNullOrWhiteSpace(queue.WelcomeTextToSpeechPrompt))
            {
                p["WelcomeTextToSpeechPrompt"] = queue.WelcomeTextToSpeechPrompt;
            }
            else if (AudioId(queue.WelcomeMusic) is { } welcome)
            {
                p["WelcomeMusicAudioFileId"] = welcome;
            }

            if (!queue.UseDefaultMusicOnHold && AudioId(queue.MusicOnHold) is { } hold)
            {
                p["MusicOnHoldAudioFileId"] = hold;
            }
            else
            {
                p["UseDefaultMusicOnHold"] = true;
            }

            var later = new JsonObject { ["Identity"] = Ref(key) };
            foreach (var (prefix, exit) in queue.Exits)
            {
                AddExit(p, later, prefix, exit, name);
            }

            Set(p, "NoAgentApplyTo", queue.NoAgentApplyTo);
            AddCallback(p, queue.Callback, name);
            if (queue.ServiceLevelThresholdResponseTimeInSecond is { } serviceLevel)
            {
                p["ServiceLevelThresholdResponseTimeInSecond"] = serviceLevel;
            }

            // The caller ID is set in a step of its own after the queue exists: a caller-ID account that is
            // not made, or that Teams does not take yet, then fails that step alone, not the queue or its exits.
            var callerId = new JsonObject { ["Identity"] = Ref(key) };
            SetArray(callerId, "OboResourceAccountIds", queue.OboResourceAccountIds.Select(id => CallerIdAccount(id, type, name)));
            SetArray(p, "AuthorizedUsers", queue.AuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            SetArray(p, "HideAuthorizedUsers", queue.HideAuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            if (create)
            {
                AddCreate(key, QueueKind, name, New("New-CsCallQueue", p));
            }

            // The exits to auto attendants and call queues are set when those exist. A queue an earlier run
            // created still needs them when that run stopped before.
            var update = "update:" + key;
            if (later.Count > 1 && (create || !Created(update, _existing[key]!.GetValue<string>())))
            {
                _later.Add(new JsonObject { ["key"] = update, ["kind"] = "update", ["name"] = name, ["create"] = New("Set-CsCallQueue", later) });
            }

            // Planned until it ran, so a caller ID that becomes possible in a later run is still set. A run
            // that could set only some of the queue's caller-ID accounts has its own key: the next run that
            // can set more of them runs the step again.
            var included = callerId["OboResourceAccountIds"] is JsonArray set ? set.Count : 0;
            var callerIdKey = CallerIdKind + ":" + key + (included < queue.OboResourceAccountIds.Count ? "/" + included : string.Empty);
            if (callerId.Count > 1 && (create || !Created(callerIdKey, _existing[key]!.GetValue<string>())))
            {
                _later.Add(new JsonObject { ["key"] = callerIdKey, ["kind"] = CallerIdKind, ["name"] = name, ["create"] = New("Set-CsCallQueue", callerId) });
            }
        }

        private void AddExit(JsonObject p, JsonObject later, string prefix, MigrationQueueExit exit, string name)
        {
            if (exit.Threshold is { } threshold && prefix != "NoAgent")
            {
                p[prefix + "Threshold"] = threshold;
            }

            if (string.IsNullOrWhiteSpace(exit.Action))
            {
                return;
            }

            var into = p;
            JsonNode? target = null;
            if (exit.Target is { } wanted && !string.IsNullOrWhiteSpace(wanted.Id))
            {
                target = QueueTarget(wanted, name, out var deferred);
                if (deferred && target is not null)
                {
                    into = later;
                }
            }

            var needsTarget = exit.Target is not null && !string.IsNullOrWhiteSpace(exit.Target.Id);
            if (needsTarget && target is null)
            {
                // The target already has its point; the call uses the default of Teams instead of going nowhere.
                p[prefix + "Action"] = prefix switch { "Overflow" => "DisconnectWithBusy", "Timeout" => "Disconnect", _ => "Queue" };
                return;
            }

            into[prefix + "Action"] = exit.Action;
            if (target is not null)
            {
                into[prefix + "ActionTarget"] = target;
            }

            if (exit.CallPriority > 0 && target is not null)
            {
                into[prefix + "ActionCallPriority"] = exit.CallPriority;
            }

            if (exit.EnableSharedVoicemailTranscription == true)
            {
                into["Enable" + prefix + "SharedVoicemailTranscription"] = true;
            }

            if (exit.SuppressSharedVoicemailSystemPrompt == true)
            {
                into["Enable" + prefix + "SharedVoicemailSystemPromptSuppression"] = true;
            }

            foreach (var kind in QueuePromptKinds)
            {
                if (!exit.Prompts.TryGetValue(kind, out var prompt))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(prompt.Text))
                {
                    into[prefix + kind + "TextToSpeechPrompt"] = prompt.Text;
                }
                else if (AudioId(prompt.AudioFile) is { } audio)
                {
                    into[prefix + kind + "AudioFilePrompt"] = audio;
                }
            }
        }

        /// <summary>The target of a queue exit in the target tenant, or null with a point.</summary>
        private JsonNode? QueueTarget(MigrationQueueTarget target, string name, out bool deferred)
        {
            const string type = MigrationPackage.CallQueueType;
            deferred = false;
            switch (target.Type)
            {
                case "User":
                    return Value(User(target.Id, type, name));
                case "ApplicationEndpoint":
                    return Account(target.Id, type, name);
                case "ConfigurationEndpoint":
                    deferred = true;
                    return Configuration(target.Id, type, name);
                case "Mailbox":
                case "Group":
                    return Group(target.Id, type, name);
                case "Phone":
                    return JsonValue.Create(target.Id);
                default:
                    _points.Add(new MigrationImportPoint(TargetLeftOut, type, name, target.Type + " " + target.Id, false));
                    return null;
            }
        }

        private JsonNode? Configuration(string sourceId, string objectType, string objectName)
        {
            if (_queues.Contains(sourceId))
            {
                return Ref(QueueKind + ":" + sourceId);
            }

            if (_attendants.Contains(sourceId))
            {
                if (objectType == MigrationPackage.AutoAttendantType && !_attendantsPlanned.Contains(sourceId))
                {
                    // An auto attendant is created after those it sends calls to; one later in the order, or itself, closes a circle.
                    var attendant = _document.AutoAttendants.First(item => string.Equals(item.Id, sourceId, StringComparison.OrdinalIgnoreCase));
                    _points.Add(new MigrationImportPoint(AttendantCycle, objectType, objectName, _options.Name(attendant.Name), false));
                    return null;
                }

                return Ref(AttendantKind + ":" + sourceId);
            }

            _points.Add(new MigrationImportPoint(TargetLeftOut, objectType, objectName, sourceId, false));
            return null;
        }

        private void AddCallback(JsonObject p, MigrationCallback callback, string name)
        {
            if (!callback.Enabled)
            {
                return;
            }

            JsonNode? email = null;
            if (callback.EmailNotificationTarget is { } target && !string.IsNullOrWhiteSpace(target.Id))
            {
                email = Group(target.Id, MigrationPackage.CallQueueType, name);
                if (email is null)
                {
                    // Teams needs the e-mail target of a callback: without it the callback stays off.
                    _points.Add(new MigrationImportPoint(CallbackOff, MigrationPackage.CallQueueType, name, string.Empty, false));
                    return;
                }
            }

            p["IsCallbackEnabled"] = true;
            Set(p, "CallbackRequestDtmf", callback.RequestDtmf);
            if (callback.WaitTimeBeforeOfferingInSecond is { } wait)
            {
                p["WaitTimeBeforeOfferingCallbackInSecond"] = wait;
            }

            if (callback.CallsInQueueBeforeOffering is { } calls)
            {
                p["NumberOfCallsInQueueBeforeOfferingCallback"] = calls;
            }

            if (callback.CallToAgentRatioThresholdBeforeOffering is { } ratio)
            {
                p["CallToAgentRatioThresholdBeforeOfferingCallback"] = ratio;
            }

            if (!string.IsNullOrWhiteSpace(callback.OfferText))
            {
                p["CallbackOfferTextToSpeechPrompt"] = callback.OfferText;
            }
            else if (AudioId(callback.OfferAudio) is { } audio)
            {
                p["CallbackOfferAudioFilePromptResourceId"] = audio;
            }

            if (email is not null)
            {
                p["CallbackEmailNotificationTarget"] = email;
            }
        }

        // ---- auto attendants ----

        /// <summary>
        /// The auto attendants in an order where each is created after those it sends calls to. When
        /// they send calls to each other in a circle, the first by name goes first, and its calls to
        /// those not created yet are left out with a point.
        /// </summary>
        private IEnumerable<MigrationAutoAttendant> AttendantOrder()
        {
            var remaining = _document.AutoAttendants.OrderBy(attendant => attendant.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (remaining.Count > 0)
            {
                var next = remaining.FirstOrDefault(attendant => Dependencies(attendant).All(done.Contains)) ?? remaining[0];
                remaining.Remove(next);
                done.Add(next.Id);
                yield return next;
            }
        }

        private IEnumerable<string> Dependencies(MigrationAutoAttendant attendant)
            => MigrationPackage.TargetsOf(attendant)
                .Where(target => target.Type == "ConfigurationEndpoint" && _attendants.Contains(target.Id) && !string.Equals(target.Id, attendant.Id, StringComparison.OrdinalIgnoreCase))
                .Select(target => target.Id);

        private void PlanAttendant(MigrationAutoAttendant attendant)
        {
            var key = AttendantKind + ":" + attendant.Id;
            var name = _options.Name(attendant.Name);
            if (!TakeName(key, AttendantKind, attendant.Name, name, _target.Attendants, Facts(attendant)))
            {
                PlanAttendantSettings(attendant, key, name, create: false);
                return;
            }

            const string type = MigrationPackage.AutoAttendantType;
            var p = new JsonObject { ["Name"] = name };
            Set(p, "LanguageId", attendant.LanguageId);
            Set(p, "VoiceId", attendant.VoiceId);
            Set(p, "TimeZoneId", attendant.TimeZoneId);
            if (attendant.DefaultCallFlow is { } defaultFlow)
            {
                p["DefaultCallFlow"] = Flow(defaultFlow, name);
            }

            var flows = attendant.CallFlows.Select(flow => (JsonNode?)Flow(flow, name)).ToArray();
            if (flows.Length > 0)
            {
                p["CallFlows"] = new JsonArray(flows);
            }

            var links = new JsonArray();
            foreach (var link in attendant.CallHandlingAssociations.OrderBy(link => link.Priority))
            {
                if (!_schedules.Contains(link.ScheduleId) || attendant.CallFlows.All(flow => flow.Id != link.CallFlowId))
                {
                    _points.Add(new MigrationImportPoint(TargetLeftOut, type, name, link.Type + " " + link.ScheduleId, false));
                    continue;
                }

                var linkParams = new JsonObject
                {
                    ["Type"] = link.Type,
                    ["ScheduleId"] = Ref(ScheduleKind + ":" + link.ScheduleId),
                    ["CallFlowId"] = new JsonObject { ["local"] = "flow:" + link.CallFlowId, ["property"] = "Id" }
                };
                if (!link.Enabled)
                {
                    linkParams["Disable"] = true;
                }

                links.Add(New("New-CsAutoAttendantCallHandlingAssociation", linkParams));
            }

            if (links.Count > 0)
            {
                p["CallHandlingAssociations"] = links;
            }

            if (attendant.Operator is { } op && Entity(op, name) is { } entity)
            {
                p["Operator"] = entity;
            }

            if (attendant.VoiceResponseEnabled)
            {
                p["EnableVoiceResponse"] = true;
            }

            if (Scope(attendant.InclusionScope, name) is { } inclusion)
            {
                p["InclusionScope"] = inclusion;
            }

            if (Scope(attendant.ExclusionScope, name) is { } exclusion)
            {
                p["ExclusionScope"] = exclusion;
            }

            SetArray(p, "AuthorizedUsers", attendant.AuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            SetArray(p, "HideAuthorizedUsers", attendant.HideAuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            AddCreate(key, AttendantKind, name, New("New-CsAutoAttendant", p));
            PlanAttendantSettings(attendant, key, name, create: true);
        }

        /// <summary>
        /// The settings New-CsAutoAttendant cannot take. The MicrosoftTeams module (8.1.0) passes its
        /// -UserNameExtension on to an inner status read that does not know it, so the auto attendant
        /// is created and the call still fails. The value is saved afterwards with Set-CsAutoAttendant,
        /// and only when it is not the default "None".
        /// </summary>
        private void PlanAttendantSettings(MigrationAutoAttendant attendant, string key, string name, bool create)
        {
            var extension = attendant.UserNameExtension?.Trim();
            if (string.IsNullOrEmpty(extension) || string.Equals(extension, "None", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var settingsKey = SettingsKind + ":" + key;
            if (!create && (_existing[key] is not JsonValue existing || Created(settingsKey, existing.GetValue<string>())))
            {
                return;
            }

            _later.Add(new JsonObject
            {
                ["key"] = settingsKey,
                ["kind"] = SettingsKind,
                ["name"] = name,
                ["attendant"] = Ref(key),
                ["settings"] = new JsonObject { ["UserNameExtension"] = extension }
            });
        }

        private JsonObject Flow(MigrationCallFlow flow, string name)
        {
            var p = new JsonObject { ["Name"] = flow.Name };
            var greetings = flow.Greetings.Select(Prompt).Where(prompt => prompt is not null).ToArray();
            if (greetings.Length > 0)
            {
                p["Greetings"] = new JsonArray(greetings);
            }

            p["Menu"] = Menu(flow.Menu, name);
            if (flow.ForceListenMenuEnabled)
            {
                p["ForceListenMenuEnabled"] = true;
            }

            return New("New-CsAutoAttendantCallFlow", p, "flow:" + flow.Id);
        }

        private JsonObject Menu(MigrationMenu? menu, string name)
        {
            var p = new JsonObject { ["Name"] = string.IsNullOrWhiteSpace(menu?.Name) ? "Menu" : menu!.Name };
            var options = new JsonArray();
            foreach (var option in menu?.Options ?? Array.Empty<MigrationMenuOption>())
            {
                if (MenuOption(option, name) is { } node)
                {
                    options.Add(node);
                }
            }

            if (options.Count > 0)
            {
                p["MenuOptions"] = options;
            }

            var prompts = (menu?.Prompts ?? Array.Empty<MigrationPrompt>()).Select(Prompt).Where(prompt => prompt is not null).ToArray();
            if (prompts.Length > 0)
            {
                p["Prompts"] = new JsonArray(prompts);
            }

            if (menu?.DialByNameEnabled == true)
            {
                p["EnableDialByName"] = true;
            }

            Set(p, "DirectorySearchMethod", menu?.DirectorySearchMethod);
            return New("New-CsAutoAttendantMenu", p);
        }

        private JsonObject? MenuOption(MigrationMenuOption option, string name)
        {
            var p = new JsonObject { ["Action"] = option.Action, ["DtmfResponse"] = option.DtmfResponse };
            if (option.CallTarget is { } target)
            {
                var entity = Entity(target, name);
                if (entity is null)
                {
                    if (!string.Equals(option.DtmfResponse, "Automatic", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    // The flow must still do something: without its target the call ends.
                    return New("New-CsAutoAttendantMenuOption", new JsonObject { ["Action"] = "DisconnectCall", ["DtmfResponse"] = "Automatic" });
                }

                p["CallTarget"] = entity;
            }

            if (option.VoiceResponses.Count > 0)
            {
                p["VoiceResponses"] = new JsonArray(option.VoiceResponses.Select(response => (JsonNode?)JsonValue.Create(response)).ToArray());
            }

            if (Prompt(option.Prompt) is { } prompt)
            {
                p["Prompt"] = prompt;
            }

            Set(p, "Description", option.Description);
            return New("New-CsAutoAttendantMenuOption", p);
        }

        private JsonObject? Entity(MigrationCallTarget target, string name)
        {
            const string type = MigrationPackage.AutoAttendantType;
            JsonNode? id = target.Type switch
            {
                // Voicemail is the personal voicemail of a user.
                "User" or "Voicemail" => Value(User(target.Id, type, name)),
                "ApplicationEndpoint" => Account(target.Id, type, name),
                "ConfigurationEndpoint" => Configuration(target.Id, type, name),
                "SharedVoicemail" => Group(target.Id, type, name),
                "ExternalPstn" => JsonValue.Create(target.Id),
                _ => null
            };
            if (id is null)
            {
                if (target.Type is not ("User" or "Voicemail" or "ApplicationEndpoint" or "ConfigurationEndpoint" or "SharedVoicemail"))
                {
                    _points.Add(new MigrationImportPoint(TargetLeftOut, type, name, target.Type + " " + target.Id, false));
                }

                return null;
            }

            var p = new JsonObject { ["Identity"] = id, ["Type"] = target.Type };
            if (target.EnableTranscription == true)
            {
                p["EnableTranscription"] = true;
            }

            if (target.SuppressSystemPrompt == true)
            {
                p["EnableSharedVoicemailSystemPromptSuppression"] = true;
            }

            if (target.CallPriority > 0 && target.Type is "ApplicationEndpoint" or "ConfigurationEndpoint")
            {
                p["CallPriority"] = target.CallPriority;
            }

            return New("New-CsAutoAttendantCallableEntity", p);
        }

        private JsonObject? Prompt(MigrationPrompt? prompt)
        {
            if (prompt is null)
            {
                return null;
            }

            if (prompt.AudioFile is not null)
            {
                return AudioObject(prompt.AudioFile) is { } audio
                    ? New("New-CsAutoAttendantPrompt", new JsonObject { ["AudioFilePrompt"] = audio })
                    : null;
            }

            return string.IsNullOrWhiteSpace(prompt.Text)
                ? null
                : New("New-CsAutoAttendantPrompt", new JsonObject { ["TextToSpeechPrompt"] = prompt.Text });
        }

        private JsonObject? Scope(MigrationDialScope? scope, string name)
        {
            if (scope is null || scope.GroupIds.Count == 0)
            {
                return null;
            }

            var ids = scope.GroupIds.Select(id => Group(id, MigrationPackage.AutoAttendantType, name)).Where(id => id is not null).ToArray();
            return ids.Length == 0
                ? null
                : New("New-CsAutoAttendantDialScope", new JsonObject { ["GroupScope"] = true, ["GroupIds"] = new JsonArray(ids) });
        }

        // ---- associations ----

        private void PlanLinks()
        {
            var created = _items.Where(item => item.Action != MigrationImportAction.Blocked).Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var queue in _document.CallQueues)
            {
                AddLink(QueueKind, queue.Id, queue.Name, "CallQueue", queue.ResourceAccountIds, created);
            }

            foreach (var attendant in _document.AutoAttendants)
            {
                AddLink(AttendantKind, attendant.Id, attendant.Name, "AutoAttendant", attendant.ResourceAccountIds, created);
            }
        }

        private void AddLink(string kind, string id, string sourceName, string configurationType, IReadOnlyList<string> accounts, HashSet<string> planned)
        {
            var key = kind + ":" + id;
            if (accounts.Count == 0 || !planned.Contains(key))
            {
                return;
            }

            foreach (var accountId in accounts.Where(_accounts.Contains))
            {
                if (_existingAccounts.TryGetValue(accountId, out var linked) && _existing[key] is { } configuration &&
                    string.Equals(linked.ConfigurationId, configuration.GetValue<string>(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var account = _document.ResourceAccounts.First(item => string.Equals(item.Id, accountId, StringComparison.OrdinalIgnoreCase));
                var step = new JsonObject
                {
                    ["key"] = "link:" + key + ":" + accountId,
                    ["kind"] = "link",
                    ["name"] = _options.Name(sourceName),
                    ["account"] = Ref(AccountKind + ":" + accountId),
                    ["configuration"] = Ref(key),
                    ["configurationType"] = configurationType
                };
                if (account.CallPriority is { } priority and > 0)
                {
                    step["callPriority"] = priority;
                }

                _later.Add(step);
            }
        }

        // ---- helpers ----

        /// <summary>
        /// Decides what happens with an object of a name that must be free: it is created, it is
        /// reused when this package's earlier import created it, or the name blocks the import.
        /// </summary>
        /// <summary>
        /// The IDs of the object of the key: the one an earlier run of this import created, when the
        /// target still has it, whatever its name is now; otherwise those of the objects of the name.
        /// </summary>
        private List<string> IdsFor(string key, string kind, List<MigrationTargetNamed> list, string name)
        {
            if (_journal.Entries.TryGetValue(key, out var entry) &&
                list.FirstOrDefault(item => item.Ids.Contains(entry.Id, StringComparer.OrdinalIgnoreCase)) is { } found)
            {
                if (!string.Equals(found.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    _points.Add(new MigrationImportPoint(CreatedEarlier, ObjectTypeOf(kind), name, found.Name, false));
                }

                return new List<string> { entry.Id };
            }

            return Named(list, name);
        }

        private bool TakeName(string key, string kind, string sourceName, string name, List<MigrationTargetNamed> taken, string facts)
        {
            var ids = IdsFor(key, kind, taken, name);
            // Two objects of the package can have one name (every auto attendant PhoneDesk made has an
            // "After Hours Schedule"). When an earlier run made only the other one, the name is taken by
            // this import itself, not by the target: this one is still created.
            var takenByThisImport = ids.Count > 0 && !(_journal.Entries.TryGetValue(key, out var own) && ids.Contains(own.Id, StringComparer.OrdinalIgnoreCase)) &&
                                    ids.All(id => _journal.Entries.Any(other => other.Key != key && KindOf(other.Key) == kind &&
                                                                               string.Equals(other.Value.Id, id, StringComparison.OrdinalIgnoreCase)));
            if (ids.Count == 0 || takenByThisImport)
            {
                _items.Add(new MigrationImportItem(key, kind, sourceName, name, MigrationImportAction.Create, string.Empty));
                return true;
            }

            if (_journal.Entries.TryGetValue(key, out var entry) && ids.Contains(entry.Id, StringComparer.OrdinalIgnoreCase))
            {
                _existing[key] = entry.Id;
                _items.Add(new MigrationImportItem(key, kind, sourceName, name, MigrationImportAction.Reuse, entry.Id));
                return false;
            }

            // A create of an earlier run failed and its object was not found then. Teams can show a new
            // object later: the only object of the name is that one when no other object of the import
            // (of the same kind: a follow-up step holds the ID of its object) has its ID, no other failed
            // create used the name, and its settings are the package's. An object a person made by hand
            // under the name has other settings in most cases.
            if (_journal.Unsure.TryGetValue(key, out var unsureName) && string.Equals(unsureName, name, StringComparison.OrdinalIgnoreCase))
            {
                if (ids.Count == 1 &&
                    !_journal.Unsure.Any(other => other.Key != key && KindOf(other.Key) == kind && string.Equals(other.Value, name, StringComparison.OrdinalIgnoreCase)) &&
                    !_journal.Entries.Any(other => KindOf(other.Key) == kind && string.Equals(other.Value.Id, ids[0], StringComparison.OrdinalIgnoreCase)) &&
                    string.Equals(FactsOf(taken, name, ids[0]), facts, StringComparison.OrdinalIgnoreCase))
                {
                    _existing[key] = ids[0];
                    _adopted.Add(new MigrationImportCreated(key, kind, ids[0], name));
                    _items.Add(new MigrationImportItem(key, kind, sourceName, name, MigrationImportAction.Reuse, ids[0]));
                    _points.Add(new MigrationImportPoint(CreatedAfterError, ObjectTypeOf(kind), name, string.Empty, false));
                    return false;
                }

                Block(key, kind, sourceName, name, NameTakenAfterError, string.Empty);
                return false;
            }

            Block(key, kind, sourceName, name, NameTaken, string.Empty);
            return false;
        }

        /// <summary>The settings the target read for the object of this name and ID; null when it read none.</summary>
        private static string? FactsOf(List<MigrationTargetNamed> list, string name, string id)
        {
            foreach (var item in list.Where(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                var index = item.Ids.FindIndex(found => string.Equals(found, id, StringComparison.OrdinalIgnoreCase));
                if (index >= 0 && index < item.Facts.Count)
                {
                    return item.Facts[index];
                }
            }

            return null;
        }

        private static List<string> Named(List<MigrationTargetNamed> list, string name)
            => list.Where(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                .SelectMany(item => item.Ids)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        private void Block(string key, string kind, string sourceName, string name, string code, string detail)
        {
            _items.Add(new MigrationImportItem(key, kind, sourceName, name, MigrationImportAction.Blocked, code));
            _points.Add(new MigrationImportPoint(code, ObjectTypeOf(kind), name, detail, true));
        }

        private void AddCreate(string key, string kind, string name, JsonObject node)
            => _steps.Add(new JsonObject { ["key"] = key, ["kind"] = kind, ["name"] = name, ["create"] = node });

        private static string ObjectTypeOf(string kind) => kind switch
        {
            AttendantKind => MigrationPackage.AutoAttendantType,
            QueueKind => MigrationPackage.CallQueueType,
            AccountKind => MigrationPackage.ResourceAccountType,
            GroupKind => MigrationPackage.GroupType,
            AudioKind => MigrationPackage.AudioFileType,
            _ => kind
        };
    }

    private static JsonObject New(string command, JsonObject parameters, string? saveAs = null)
    {
        var node = new JsonObject { ["new"] = command, ["params"] = parameters };
        if (saveAs is not null)
        {
            node["as"] = saveAs;
        }

        return node;
    }

    private static JsonObject Ref(string key) => new() { ["ref"] = key };

    private static JsonNode? Value(string? value) => value is null ? null : JsonValue.Create(value);

    private static void Set(JsonObject node, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            node[name] = value;
        }
    }

    private static void SetArray(JsonObject node, string name, IEnumerable<JsonNode?> values)
    {
        var items = values.Where(value => value is not null).ToArray();
        if (items.Length > 0)
        {
            node[name] = new JsonArray(items);
        }
    }

    private static string TeamsDate(DateTime value) => value.ToString("d/M/yyyy H:mm", CultureInfo.InvariantCulture);

    /// <summary>A time of day as [timespan] reads it: the package writes the end of the day as 24:00, which [timespan] refuses.</summary>
    private static string TimeOfDay(string value) => value == "24:00" ? "1.00:00" : value;

    private static List<string> Clean(IEnumerable<string> values)
        => values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();

    private static string Encode(object request)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request)));

    private static async Task<string> RunAsync(Func<string, string, Task<OperationResult<string>>> read, string command, string operation)
    {
        var result = await read(command, operation);
        if (!result.IsSuccess)
        {
            throw new InvalidDataException(result.ErrorMessage ?? "The target tenant could not be read.");
        }

        var lines = (result.Value ?? string.Empty).Split('\n').Select(line => line.Trim()).ToList();
        var diagnostic = lines.FirstOrDefault(line =>
            line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase) ||
            (line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase) && !TenantSnapshotCollector.IsInformationalWarning(line)));
        if (diagnostic is not null)
        {
            throw new InvalidDataException("The target tenant could not be read completely: " + diagnostic);
        }

        var json = lines.LastOrDefault(line => line.StartsWith(JsonMarker.Trim(), StringComparison.Ordinal))
                   ?? throw new InvalidDataException("The target tenant could not be read: the read returned no data.");
        return json[JsonMarker.Trim().Length..].Trim();
    }

    private static T Parse<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, ReadOptions) ?? throw new InvalidDataException("The target read returned empty data.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The target read returned data that cannot be used. " + error.Message);
        }
    }

    // ---- scripts ----------------------------------------------------------------------------------

    private const string ReadTenantTemplate = """
        try {
            $pdTenant = Get-CsTenant -ErrorAction Stop
            $pdTenantId = if ($pdTenant) { [string]$pdTenant.TenantId } else { '' }
            if (-not $pdTenantId) { throw 'The tenant of the Microsoft Teams connection could not be read.' }
            $pdDomains = @(@($pdTenant.VerifiedDomains) | Where-Object { $_ } | ForEach-Object { if ($_.Name) { [string]$_.Name } else { [string]$_ } })
            $pdContext = Get-MgContext -ErrorAction Stop
            $pdGraphTenant = if ($pdContext) { [string]$pdContext.TenantId } else { '' }
            $pdSkus = @(@(Get-MgSubscribedSku -All -ErrorAction Stop) | Where-Object { $_ } | ForEach-Object {
                [ordered]@{
                    skuId = [string]$_.SkuId
                    skuPartNumber = [string]$_.SkuPartNumber
                    enabled = [int]$_.PrepaidUnits.Enabled
                    consumed = [int]$_.ConsumedUnits
                }
            })
            $pdDocument = [ordered]@{ tenantId = $pdTenantId; graphTenantId = $pdGraphTenant; name = [string]$pdTenant.DisplayName; domains = @($pdDomains); skus = @($pdSkus) }
            Write-Host ("PDIMPORT_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Target tenant read for the migration import"
        }
        catch {
            Write-Host "ERROR: Failed to read the target tenant for the migration import: $_"
        }
        """;

    private const string ReadObjectsTemplate = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdTenant = Get-CsTenant -ErrorAction Stop
            $pdTenantId = if ($pdTenant) { [string]$pdTenant.TenantId } else { '' }
            if (-not $pdTenantId) { throw 'The tenant of the Microsoft Teams connection could not be read.' }
            # A user that does not exist is a result; every other failure (throttling, no permission) stops the read.
            $pdGone = 'does not exist|ResourceNotFound'

            $pdUsers = @()
            $pdReadUser = {
                param($pdUpn)
                try {
                    $pdUser = Get-MgUser -UserId ([string]$pdUpn) -Property 'Id,UserPrincipalName,UsageLocation,AssignedLicenses' -ErrorAction Stop
                    @([ordered]@{
                        upn = [string]$pdUpn
                        found = $true
                        id = [string]$pdUser.Id
                        usageLocation = [string]$pdUser.UsageLocation
                        skuIds = @(@($pdUser.AssignedLicenses) | Where-Object { $_ } | ForEach-Object { [string]$_.SkuId })
                    })
                }
                catch {
                    if ("$_" -notmatch $pdGone) { throw }
                    @([ordered]@{ upn = [string]$pdUpn; found = $false; id = ''; usageLocation = ''; skuIds = @() })
                }
            }
            foreach ($pdUpn in @(@($pdRequest.upns) | Where-Object { $_ })) { $pdUsers += @(& $pdReadUser $pdUpn) }

            # Teams returns at most 100 resource accounts for one call. A page that brings nothing new ends the read.
            $pdAccounts = @()
            $pdSeen = @{}
            $pdSkip = 0
            $pdWanted = @(@($pdRequest.upns) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            # Objects an earlier run of the import created are also found by their ID: their name can have
            # changed (another prefix or domain map, a rename in Teams), and Graph finds a new one by its name
            # only after some time.
            $pdJournal = $pdRequest.journal
            $pdJournalAccounts = @(@($pdJournal.accounts) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            do {
                $pdPage = @(Get-CsOnlineApplicationInstance -ResultSize 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.ObjectId })
                $pdNew = 0
                foreach ($pdFound in $pdPage) {
                    $pdKey = [string]$pdFound.ObjectId
                    if ($pdSeen.ContainsKey($pdKey)) { continue }
                    $pdSeen[$pdKey] = $true
                    $pdNew++
                    if ($pdWanted -contains ([string]$pdFound.UserPrincipalName).ToLowerInvariant() -or $pdJournalAccounts -contains $pdKey.ToLowerInvariant()) {
                        # An account that serves nothing has no association, and Teams answers with an error whose
                        # text is not known. Any error counts as "serves nothing": the link step finds out later.
                        $pdServes = ''
                        try {
                            $pdLink = @(Get-CsOnlineApplicationInstanceAssociation -Identity $pdKey -ErrorAction Stop) | Where-Object { $_ -and $_.ConfigurationId } | Select-Object -First 1
                            if ($pdLink) { $pdServes = [string]$pdLink.ConfigurationId }
                        }
                        catch { $pdServes = '' }
                        $pdAccounts += @([ordered]@{ upn = [string]$pdFound.UserPrincipalName; id = $pdKey; applicationId = [string]$pdFound.ApplicationId; configurationId = $pdServes })
                    }
                }
                if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                $pdSkip += 100
            } while ($pdPage.Count -eq 100)
            foreach ($pdAccount in $pdAccounts) {
                if ($pdWanted -notcontains ([string]$pdAccount.upn).ToLowerInvariant()) { $pdUsers += @(& $pdReadUser ([string]$pdAccount.upn)) }
            }

            $pdGroups = @()
            foreach ($pdName in @(@($pdRequest.groups) | Where-Object { $_ })) {
                $pdFilter = "displayName eq '" + ([string]$pdName).Replace("'", "''") + "'"
                $pdIds = @(@(Get-MgGroup -Filter $pdFilter -All -Property 'Id,DisplayName' -ErrorAction Stop) | Where-Object { $_ -and $_.Id } | ForEach-Object { [string]$_.Id })
                # The members tell which agents an earlier run of the import could not add.
                $pdMembers = @()
                if ($pdIds.Count -eq 1) { $pdMembers = @(@(Get-MgGroupMember -GroupId $pdIds[0] -All -ErrorAction Stop) | Where-Object { $_ -and $_.Id } | ForEach-Object { [string]$_.Id }) }
                $pdGroups += @([ordered]@{ name = [string]$pdName; ids = @($pdIds); members = @($pdMembers) })
            }
            foreach ($pdId in @(@($pdJournal.groups) | Where-Object { $_ })) {
                try { $pdGroup = Get-MgGroup -GroupId ([string]$pdId) -Property 'Id,DisplayName' -ErrorAction Stop }
                catch { if ("$_" -notmatch $pdGone) { throw }; continue }
                $pdMembers = @(@(Get-MgGroupMember -GroupId ([string]$pdId) -All -ErrorAction Stop) | Where-Object { $_ -and $_.Id } | ForEach-Object { [string]$_.Id })
                $pdGroups += @([ordered]@{ name = [string]$pdGroup.DisplayName; ids = @([string]$pdGroup.Id); members = @($pdMembers) })
            }

            $pdAttendants = @()
            foreach ($pdName in @(@($pdRequest.attendants) | Where-Object { $_ })) {
                $pdFound = @(@(Get-CsAutoAttendant -NameFilter ([string]$pdName) -ErrorAction Stop) | Where-Object { $_ -and $_.Name -eq [string]$pdName })
                $pdIds = @($pdFound | ForEach-Object { [string]$_.Identity })
                $pdFacts = @($pdFound | ForEach-Object { "$($_.LanguageId)|$($_.TimeZoneId)" })
                $pdAttendants += @([ordered]@{ name = [string]$pdName; ids = @($pdIds); facts = @($pdFacts) })
            }
            $pdJournalAttendants = @(@($pdJournal.attendants) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            if ($pdJournalAttendants.Count -gt 0) {
                $pdSkip = 0
                $pdSeen = @{}
                do {
                    $pdPage = @(Get-CsAutoAttendant -First 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.Identity })
                    $pdNew = 0
                    foreach ($pdFound in $pdPage) {
                        if ($pdSeen.ContainsKey([string]$pdFound.Identity)) { continue }
                        $pdSeen[[string]$pdFound.Identity] = $true
                        $pdNew++
                        if ($pdJournalAttendants -contains ([string]$pdFound.Identity).ToLowerInvariant()) { $pdAttendants += @([ordered]@{ name = [string]$pdFound.Name; ids = @([string]$pdFound.Identity) }) }
                    }
                    if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                    $pdSkip += 100
                } while ($pdPage.Count -eq 100)
            }

            $pdQueues = @()
            foreach ($pdName in @(@($pdRequest.queues) | Where-Object { $_ })) {
                $pdFound = @(@(Get-CsCallQueue -NameFilter ([string]$pdName) -First 100 -ErrorAction Stop) | Where-Object { $_ -and $_.Name -eq [string]$pdName })
                $pdIds = @($pdFound | ForEach-Object { [string]$_.Identity })
                $pdFacts = @($pdFound | ForEach-Object { "$($_.LanguageId)|$($_.RoutingMethod)" })
                $pdQueues += @([ordered]@{ name = [string]$pdName; ids = @($pdIds); facts = @($pdFacts) })
            }
            $pdJournalQueues = @(@($pdJournal.queues) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            if ($pdJournalQueues.Count -gt 0) {
                $pdSkip = 0
                $pdSeen = @{}
                do {
                    $pdPage = @(Get-CsCallQueue -First 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.Identity })
                    $pdNew = 0
                    foreach ($pdFound in $pdPage) {
                        if ($pdSeen.ContainsKey([string]$pdFound.Identity)) { continue }
                        $pdSeen[[string]$pdFound.Identity] = $true
                        $pdNew++
                        if ($pdJournalQueues -contains ([string]$pdFound.Identity).ToLowerInvariant()) { $pdQueues += @([ordered]@{ name = [string]$pdFound.Name; ids = @([string]$pdFound.Identity) }) }
                    }
                    if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                    $pdSkip += 100
                } while ($pdPage.Count -eq 100)
            }

            $pdSchedules = @()
            $pdAllSchedules = @()
            $pdJournalSchedules = @(@($pdJournal.schedules) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            if (@($pdRequest.schedules).Count -gt 0 -or $pdJournalSchedules.Count -gt 0) { $pdAllSchedules = @(Get-CsOnlineSchedule -ErrorAction Stop | Where-Object { $_ }) }
            foreach ($pdName in @(@($pdRequest.schedules) | Where-Object { $_ })) {
                $pdFound = @($pdAllSchedules | Where-Object { $_.Name -eq [string]$pdName })
                $pdIds = @($pdFound | ForEach-Object { [string]$_.Id })
                $pdFacts = @($pdFound | ForEach-Object { [string]$_.Type })
                $pdSchedules += @([ordered]@{ name = [string]$pdName; ids = @($pdIds); facts = @($pdFacts) })
            }
            foreach ($pdFound in @($pdAllSchedules | Where-Object { $pdJournalSchedules -contains ([string]$_.Id).ToLowerInvariant() })) {
                $pdSchedules += @([ordered]@{ name = [string]$pdFound.Name; ids = @([string]$pdFound.Id) })
            }

            $pdDocument = [ordered]@{
                tenantId = $pdTenantId
                users = @($pdUsers)
                accounts = @($pdAccounts)
                groups = @($pdGroups)
                attendants = @($pdAttendants)
                queues = @($pdQueues)
                schedules = @($pdSchedules)
            }
            Write-Host ("PDIMPORT_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Target objects read for the migration import"
        }
        catch {
            Write-Host "ERROR: Failed to read the target objects for the migration import: $_"
        }
        """;

    /// <summary>
    /// Runs the steps of a plan. A value of the plan is a literal, a reference to an object of this
    /// import ({"ref": key}, its ID; {"audio": key}, its audio file object), an object made earlier
    /// in the same step ({"local": name}) or a command to run ({"new": command, "params": {...}}).
    /// Only the commands that build phone system objects may be named. Each step runs on its own:
    /// one that fails is reported and the others go on, except those that need what failed.
    /// </summary>
    private const string ApplyTemplate = """
        $pdPlan = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__PLAN__')))
        $pdAllowed = @('New-CsAutoAttendantPrompt', 'New-CsAutoAttendantCallableEntity', 'New-CsAutoAttendantMenuOption', 'New-CsAutoAttendantMenu',
            'New-CsAutoAttendantCallFlow', 'New-CsAutoAttendantCallHandlingAssociation', 'New-CsAutoAttendantDialScope', 'New-CsAutoAttendant',
            'New-CsOnlineTimeRange', 'New-CsOnlineDateTimeRange', 'New-CsOnlineSchedule', 'New-CsCallQueue', 'Set-CsCallQueue')
        $pdMap = @{}
        $pdAudio = @{}
        $pdLocal = @{}
        $pdProblems = 0
        if ($pdPlan.existing) { foreach ($pdEntry in @($pdPlan.existing.PSObject.Properties)) { $pdMap[$pdEntry.Name] = [string]$pdEntry.Value } }

        $pdEval = {
            param($pdNode)
            if ($null -eq $pdNode) { return $null }
            if ($pdNode -is [System.Array]) {
                $pdList = @()
                foreach ($pdItem in $pdNode) { $pdList += @(,(& $pdEval $pdItem)) }
                return ,$pdList
            }
            if ($pdNode -isnot [System.Management.Automation.PSCustomObject]) { return $pdNode }
            $pdNames = @($pdNode.PSObject.Properties.Name)
            if ($pdNames -contains 'ref') {
                if (-not $pdMap.ContainsKey([string]$pdNode.ref)) { throw "The object $($pdNode.ref) was not created." }
                return $pdMap[[string]$pdNode.ref]
            }
            if ($pdNames -contains 'audio') {
                if (-not $pdAudio.ContainsKey([string]$pdNode.audio)) { throw "The audio file $($pdNode.audio) was not uploaded." }
                return $pdAudio[[string]$pdNode.audio]
            }
            if ($pdNames -contains 'local') {
                $pdObject = $pdLocal[[string]$pdNode.local]
                if ($null -eq $pdObject) { throw "The part $($pdNode.local) was not made." }
                if ($pdNode.property) { return $pdObject.([string]$pdNode.property) }
                return $pdObject
            }
            if ($pdNames -contains 'new') {
                $pdCommand = [string]$pdNode.new
                if ($pdAllowed -notcontains $pdCommand) { throw "The command $pdCommand may not run in a migration import." }
                $pdArgs = @{}
                if ($pdNode.params) { foreach ($pdParam in @($pdNode.params.PSObject.Properties)) { $pdArgs[$pdParam.Name] = (& $pdEval $pdParam.Value) } }
                $pdResult = & $pdCommand @pdArgs -ErrorAction Stop
                if ($pdNode.as) { $pdLocal[[string]$pdNode.as] = $pdResult }
                return $pdResult
            }
            throw 'The import plan has a value that cannot be read.'
        }

        $pdRetry = {
            param($pdAction)
            $pdTry = 0
            while ($true) {
                try { & $pdAction; return }
                catch {
                    # Only an object that is not visible yet is worth a wait; any other error fails the step at once.
                    $pdTry++
                    if ($pdTry -ge [int]$pdPlan.retries -or "$_" -notmatch [string]$pdPlan.retryOn) { throw }
                    Start-Sleep -Seconds ([int]$pdPlan.retryDelaySeconds)
                }
            }
        }

        $pdNeeds = {
            param($pdNode)
            if ($null -eq $pdNode) { return }
            if ($pdNode -is [System.Array]) { foreach ($pdItem in $pdNode) { & $pdNeeds $pdItem }; return }
            if ($pdNode -isnot [System.Management.Automation.PSCustomObject]) { return }
            foreach ($pdProperty in @($pdNode.PSObject.Properties)) {
                if ($pdProperty.Name -eq 'ref' -or $pdProperty.Name -eq 'audio') { [string]$pdProperty.Value }
                else { & $pdNeeds $pdProperty.Value }
            }
        }

        # The run takes minutes, and the sign-in belongs to the process: another profile or a new sign-in
        # can move it to another tenant meanwhile. Each step checks first; a change ends the run here,
        # without a terminating error: the host drops the output of a script that throws, and the
        # lines of the steps that ran are the only record of what they created.
        # A create command can throw after Teams made the object (the Teams module reads the new object
        # again with parameters its inner command does not know). The comparison found no object of
        # the name before the run, so an object of the name now that this run does not know already
        # (created by an earlier step under the same name, or reused) is the one this step made, when
        # it is the only one. A new object can take some seconds to be found by name.
        # A name whose create failed without a found object is not adopted later in the run: an object of
        # that name found then can be the one the earlier step made, after its search ended. The waits of
        # all searches together are capped, so many real failures do not stretch the run.
        $pdUnsure = @{}
        $pdFindWaits = @{ count = 0; limit = 12 }
        $pdFindCreated = {
            param($pdKind, $pdName)
            if (-not $pdName -or $pdKind -notin @('attendant', 'queue', 'schedule')) { return $null }
            $pdUnsureKey = "$($pdKind):$($pdName)".ToLowerInvariant()
            if ($pdUnsure.ContainsKey($pdUnsureKey)) { return $null }
            $pdUnsure[$pdUnsureKey] = $true
            $pdKnown = @($pdMap.Values | ForEach-Object { ([string]$_).ToLowerInvariant() })
            foreach ($pdTry in 1..3) {
                try {
                    $pdFound = @()
                    if ($pdKind -eq 'attendant') { $pdFound = @(Get-CsAutoAttendant -NameFilter $pdName -First 100 -ErrorAction Stop) }
                    elseif ($pdKind -eq 'queue') { $pdFound = @(Get-CsCallQueue -NameFilter $pdName -First 100 -ErrorAction Stop) }
                    else { $pdFound = @(Get-CsOnlineSchedule -ErrorAction Stop) }
                    $pdIds = @($pdFound | Where-Object { $_ -and [string]$_.Name -eq $pdName } |
                        ForEach-Object { if ($_.Identity) { [string]$_.Identity } else { [string]$_.Id } } |
                        Where-Object { $_ -and $pdKnown -notcontains $_.ToLowerInvariant() } | Select-Object -Unique)
                    if ($pdIds.Count -eq 1) { $pdUnsure.Remove($pdUnsureKey); return $pdIds[0] }
                    if ($pdIds.Count -gt 1) { return $null }
                }
                catch { }
                if ($pdTry -lt 3 -and $pdFindWaits.count -lt $pdFindWaits.limit) { $pdFindWaits.count++; Start-Sleep -Seconds 5 }
            }
            return $null
        }

        $pdStillTarget = {
            $pdGraphNow = ''
            try { $pdGraphNow = [string](Get-MgContext -ErrorAction Stop).TenantId } catch { $pdGraphNow = '' }
            $pdTeamsNow = ''
            foreach ($pdTry in 1..3) {
                try { $pdTeamsNow = [string](Get-CsTenant -ErrorAction Stop).TenantId; break } catch { Start-Sleep -Seconds 5 }
            }
            if ($pdGraphNow -ne $pdFenceExpected -or $pdTeamsNow -ne $pdFenceExpected) {
                Write-Host "PDFENCE: The connection changed during the import (Teams '$pdTeamsNow', Graph '$pdGraphNow', planned $pdFenceExpected). The import stopped before the next step."
                return $false
            }
            return $true
        }

        $pdStopped = $false
        foreach ($pdStep in @($pdPlan.steps)) {
            if (-not (& $pdStillTarget)) { $pdStopped = $true; break }
            $pdKey = [string]$pdStep.key
            $pdLocal = @{}
            $pdMissing = @(& $pdNeeds $pdStep | Where-Object { $_ -ne $pdKey -and -not $pdMap.ContainsKey($_) } | Select-Object -Unique)
            if ($pdMissing.Count -gt 0) {
                Write-Host "PDIMPORT_SKIPPED: $pdKey|needs $($pdMissing -join ', ')"
                $pdProblems++
                continue
            }
            try {
                switch ([string]$pdStep.kind) {
                    'group' {
                        # A group an earlier run created gets only the members that run could not add.
                        if (-not $pdMap.ContainsKey($pdKey)) {
                            $pdArgs = @{}
                            foreach ($pdParam in @($pdStep.params.PSObject.Properties)) { $pdArgs[$pdParam.Name] = $pdParam.Value }
                            $pdGroup = New-MgGroup @pdArgs -ErrorAction Stop
                            $pdMap[$pdKey] = [string]$pdGroup.Id
                            Write-Host "$($pdStep.name) created successfully with ID: $($pdGroup.Id)"
                            Write-Host "PDIMPORT_CREATED: $pdKey|$($pdGroup.Id)|$($pdStep.name)"
                        }
                        $pdGroupId = $pdMap[$pdKey]
                        foreach ($pdMember in @(@($pdStep.members) | Where-Object { $_ })) {
                            # Graph shows a new member to a read only after some time: a member that is there already is done.
                            try { & $pdRetry { New-MgGroupMember -GroupId $pdGroupId -DirectoryObjectId ([string]$pdMember) -ErrorAction Stop } }
                            catch { if ("$_" -notmatch 'already exist') { throw } }
                        }
                    }
                    'account' {
                        if (-not $pdMap.ContainsKey($pdKey)) {
                            $pdAccount = New-CsOnlineApplicationInstance -UserPrincipalName ([string]$pdStep.upn) -ApplicationId ([string]$pdStep.applicationId) -DisplayName ([string]$pdStep.displayName) -ErrorAction Stop
                            if (-not $pdAccount.ObjectId) { throw 'Teams returned no ID for the new resource account.' }
                            $pdMap[$pdKey] = [string]$pdAccount.ObjectId
                            Write-Host "PDIMPORT_CREATED: $pdKey|$($pdAccount.ObjectId)|$($pdStep.name)"
                        }
                        $pdAccountId = $pdMap[$pdKey]
                        # A new resource account is not visible to Microsoft Graph for some time.
                        if ($pdStep.usageLocation) { & $pdRetry { Update-MgUser -UserId $pdAccountId -UsageLocation ([string]$pdStep.usageLocation) -ErrorAction Stop } }
                        if ($pdStep.skuId) { & $pdRetry { Set-MgUserLicense -UserId $pdAccountId -AddLicenses @(@{ SkuId = [string]$pdStep.skuId }) -RemoveLicenses @() -ErrorAction Stop | Out-Null } }
                    }
                    'audio' {
                        # Teams deletes an audio file that nothing uses after 48 to 72 hours: an upload of an earlier
                        # run that cannot be read any more is uploaded again.
                        $pdFile = $null
                        if ($pdStep.existingId) {
                            try { $pdFile = Get-CsOnlineAudioFile -Identity ([string]$pdStep.existingId) -ApplicationId ([string]$pdStep.application) -ErrorAction Stop }
                            catch { $pdFile = $null }
                        }
                        if (-not $pdFile -or -not $pdFile.Id) {
                            $pdBytes = [System.IO.File]::ReadAllBytes([string]$pdStep.path)
                            $pdFile = Import-CsOnlineAudioFile -ApplicationId ([string]$pdStep.application) -FileName ([string]$pdStep.name) -Content $pdBytes -ErrorAction Stop
                            Write-Host "PDIMPORT_CREATED: $pdKey|$($pdFile.Id)|$($pdStep.name)"
                        }
                        if (-not $pdFile -or -not $pdFile.Id) { throw 'Teams returned no audio file.' }
                        $pdAudio[$pdKey] = $pdFile
                        $pdMap[$pdKey] = [string]$pdFile.Id
                    }
                    'link' {
                        $pdAccountId = & $pdEval $pdStep.account
                        $pdConfiguration = & $pdEval $pdStep.configuration
                        $pdNow = $null
                        try { $pdNow = @(Get-CsOnlineApplicationInstanceAssociation -Identity $pdAccountId -ErrorAction Stop) | Where-Object { $_ -and $_.ConfigurationId } | Select-Object -First 1 }
                        # Any error of the read counts as "no association": the association command decides.
                        catch { $pdNow = $null }
                        if ($pdNow -and [string]$pdNow.ConfigurationId -ne [string]$pdConfiguration) { throw "The resource account already serves the object $($pdNow.ConfigurationId)." }
                        if (-not $pdNow) {
                            $pdLinkArgs = @{ Identities = @($pdAccountId); ConfigurationId = $pdConfiguration; ConfigurationType = [string]$pdStep.configurationType }
                            if ($pdStep.callPriority) { $pdLinkArgs['CallPriority'] = [int]$pdStep.callPriority }
                            & $pdRetry { New-CsOnlineApplicationInstanceAssociation @pdLinkArgs -ErrorAction Stop | Out-Null }
                        }
                    }
                    'attendantSettings' {
                        $pdAttendantId = & $pdEval $pdStep.attendant
                        # The auto attendant was made seconds earlier and can take some seconds to be found.
                        & $pdRetry {
                            $pdAttendant = Get-CsAutoAttendant -Identity $pdAttendantId -ErrorAction Stop
                            foreach ($pdSetting in @($pdStep.settings.PSObject.Properties)) { $pdAttendant.($pdSetting.Name) = $pdSetting.Value }
                            Set-CsAutoAttendant -Instance $pdAttendant -ErrorAction Stop | Out-Null
                        }
                        Write-Host "PDIMPORT_DONE: $pdKey|$pdAttendantId|$($pdStep.name)"
                    }
                    'update' {
                        & $pdEval $pdStep.create | Out-Null
                        Write-Host "PDIMPORT_DONE: $pdKey|$(& $pdEval $pdStep.create.params.Identity)|$($pdStep.name)"
                    }
                    'callerId' {
                        # A caller-ID account made by this run can take some seconds to be found. Whether Teams
                        # takes an account without a phone number is not known: the import copies no numbers.
                        try { & $pdRetry { & $pdEval $pdStep.create | Out-Null } }
                        catch { throw "$(("$_" -replace '[\r\n]+', ' ')) When a caller-ID account has no phone number yet, Teams may not take it: assign it a number, then run the import again." }
                        Write-Host "PDIMPORT_DONE: $pdKey|$(& $pdEval $pdStep.create.params.Identity)|$($pdStep.name)"
                    }
                    default {
                        $pdLateError = $null
                        $pdResult = $null
                        try { $pdResult = & $pdEval $pdStep.create }
                        catch {
                            $pdFoundId = & $pdFindCreated ([string]$pdStep.kind) ([string]$pdStep.create.params.Name)
                            if (-not $pdFoundId) {
                                # Teams can still show the object later: the next comparison takes it up.
                                if ([string]$pdStep.kind -in @('attendant', 'queue', 'schedule')) { Write-Host "PDIMPORT_UNSURE: $pdKey|$($pdStep.create.params.Name)" }
                                throw
                            }
                            $pdLateError = "$_"
                            $pdResult = [pscustomobject]@{ Identity = $pdFoundId }
                        }
                        $pdId = if ($pdResult.Identity) { [string]$pdResult.Identity } else { [string]$pdResult.Id }
                        if (-not $pdId) {
                            # Teams answered without an ID: the object can still be there.
                            $pdId = & $pdFindCreated ([string]$pdStep.kind) ([string]$pdStep.create.params.Name)
                            if (-not $pdId) {
                                Write-Host "PDIMPORT_UNSURE: $pdKey|$($pdStep.create.params.Name)"
                                throw 'Teams returned no ID for the new object.'
                            }
                        }
                        $pdMap[$pdKey] = $pdId
                        Write-Host "PDIMPORT_CREATED: $pdKey|$pdId|$($pdStep.name)"
                        if ($pdLateError) {
                            # Recorded as created, so the next run does not make it twice; reported, so a person checks it.
                            Write-Host "PDIMPORT_FAILED: $pdKey|Created, but Teams reported an error afterwards. Check the object in Teams: $($pdLateError -replace '[\r\n]+', ' ')"
                            $pdProblems++
                        }
                    }
                }
            }
            catch {
                Write-Host "PDIMPORT_FAILED: $pdKey|$(("$_" -replace '[\r\n]+', ' '))"
                $pdProblems++
            }
        }
        if ($pdStopped) {
            Write-Error 'The import stopped: the connection is no longer to the tenant it was planned for.'
            return
        }
        Write-Host 'PDIMPORT_COMPLETE'
        if ($pdProblems -eq 0) { Write-Host 'SUCCESS: The migration package was created in the target tenant.' }
        else { Write-Host "ERROR: $pdProblems step(s) of the migration import failed or were skipped. Run the import again after the cause is fixed: what was created is reused." }
        """;
}

/// <summary>What earlier imports of one package created in one target tenant, by the key of each object.</summary>
public sealed class MigrationImportJournal
{
    public string TargetTenantId { get; init; } = string.Empty;

    public Dictionary<string, MigrationImportJournalEntry> Entries { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The creates of earlier runs that failed without a found object, by key, with the name they used.</summary>
    public Dictionary<string, string> Unsure { get; init; } = new(StringComparer.Ordinal);

    public static string FileName(string targetTenantId) => $"import-{targetTenantId}.json";

    public static MigrationImportJournal Read(string packageFolder, string targetTenantId)
    {
        var path = PathOf(packageFolder, targetTenantId);
        if (!File.Exists(path))
        {
            return new MigrationImportJournal { TargetTenantId = targetTenantId };
        }

        try
        {
            var journal = JsonSerializer.Deserialize<MigrationImportJournal>(File.ReadAllText(path));
            if (journal is null || !string.Equals(journal.TargetTenantId, targetTenantId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The import journal {path} is for another tenant.");
            }

            return new MigrationImportJournal
            {
                TargetTenantId = targetTenantId,
                Entries = new Dictionary<string, MigrationImportJournalEntry>(journal.Entries, StringComparer.Ordinal),
                Unsure = new Dictionary<string, string>(journal.Unsure ?? new Dictionary<string, string>(), StringComparer.Ordinal)
            };
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"The import journal {path} cannot be read: {error.Message}");
        }
    }

    public void Write(string packageFolder)
    {
        var path = PathOf(packageFolder, TargetTenantId);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    private static string PathOf(string packageFolder, string targetTenantId)
    {
        if (!Guid.TryParse(targetTenantId, out var tenant))
        {
            throw new ArgumentException("The target tenant must be a tenant ID.", nameof(targetTenantId));
        }

        return Path.Combine(Path.GetFullPath(packageFolder), FileName(tenant.ToString("D")));
    }
}

public sealed record MigrationImportJournalEntry(string Id, string Name);
