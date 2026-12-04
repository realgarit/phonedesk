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
}

public sealed class MigrationTargetNamed
{
    public string Name { get; init; } = string.Empty;
    public List<string> Ids { get; init; } = new();
}

public enum MigrationImportAction
{
    Create,
    Reuse,
    Blocked
}

/// <summary>One object of the package and what the import does with it.</summary>
public sealed record MigrationImportItem(string Key, string Kind, string SourceName, string TargetName, MigrationImportAction Action, string Detail);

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

    internal JsonObject Steps { get; init; } = new();

    public IEnumerable<MigrationImportPoint> Blockers => Points.Where(point => point.Blocking);

    public bool CanApply => !Blockers.Any() && Items.Any(item => item.Action == MigrationImportAction.Create);

    public int Count(MigrationImportAction action) => Items.Count(item => item.Action == action);
}

/// <summary>What a run of the import script did, read from its output.</summary>
public sealed record MigrationImportOutcome(
    IReadOnlyList<MigrationImportCreated> Created,
    IReadOnlyList<MigrationImportProblem> Failed,
    IReadOnlyList<MigrationImportProblem> Skipped,
    bool Completed)
{
    public bool Succeeded => Completed && Failed.Count == 0 && Skipped.Count == 0;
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
    /// <summary>A group or a resource account of the same name exists in the target and is used as it is.</summary>
    public const string ExistingReused = "existingReused";

    // Blockers: the import does not run.
    /// <summary>An auto attendant, call queue or schedule of the same name exists in the target. Use a name prefix.</summary>
    public const string NameTaken = "nameTaken";
    /// <summary>The sign-in name of a resource account is used by a user or by an account of the other kind.</summary>
    public const string AccountTaken = "accountTaken";
    /// <summary>The domain of a resource account is not a domain of the target tenant. Give a domain map.</summary>
    public const string DomainMissing = "domainMissing";
    /// <summary>More than one group of the name exists in the target.</summary>
    public const string GroupAmbiguous = "groupAmbiguous";
    /// <summary>Auto attendants send calls to each other in a circle, so none can be created first.</summary>
    public const string AttendantCycle = "attendantCycle";
    /// <summary>A schedule has a type this version does not create.</summary>
    public const string ScheduleType = "scheduleType";

    public static readonly IReadOnlyList<string> PointCodes = new[]
    {
        UserLeftOut, GroupLeftOut, TargetLeftOut, MemberLeftOut, LicenseMissing, ExistingReused,
        NameTaken, AccountTaken, DomainMissing, GroupAmbiguous, AttendantCycle, ScheduleType
    };

    private const string NewLine = "\n";
    private const int Retries = 8;
    private const int RetryDelaySeconds = 15;

    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    private static readonly string[] QueuePromptKinds = { "SharedVoicemail", "Disconnect", "RedirectPerson", "RedirectVoiceApp", "RedirectPhoneNumber", "RedirectVoicemail" };

    // ---- reading the target ---------------------------------------------------------------------

    /// <summary>Reads the tenant, its domains and its licenses. Only reads.</summary>
    public static string GetReadTargetTenantCommand() => ReadTenantTemplate;

    /// <summary>Reads the objects of the target the import depends on, by sign-in name and by name. Only reads.</summary>
    public static string GetReadTargetObjectsCommand(
        IEnumerable<string> upns,
        IEnumerable<string> groupNames,
        IEnumerable<string> attendantNames,
        IEnumerable<string> queueNames,
        IEnumerable<string> scheduleNames)
        => ReadObjectsTemplate.Replace("__REQUEST__", Encode(new
        {
            upns = Clean(upns),
            groups = Clean(groupNames),
            attendants = Clean(attendantNames),
            queues = Clean(queueNames),
            schedules = Clean(scheduleNames)
        }), StringComparison.Ordinal);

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

        var request = Request(document, options);
        var objects = Parse<MigrationTarget>(await RunAsync(
            read,
            GetReadTargetObjectsCommand(request.Upns, request.Groups, request.Attendants, request.Queues, request.Schedules),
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
        return Compare(document, folder, target, options, MigrationImportJournal.Read(folder, target.TenantId));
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
    /// <exception cref="InvalidOperationException">The plan has blockers or nothing to create.</exception>
    public static string GetApplyCommand(MigrationImportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanApply)
        {
            throw new InvalidOperationException(plan.Blockers.Any()
                ? "The import cannot run: " + string.Join(" ", plan.Blockers.Select(point => point.Message))
                : "The target already has every object of the package. There is nothing to create.");
        }

        var payload = (JsonObject)plan.Steps.DeepClone();
        payload["retries"] = Retries;
        payload["retryDelaySeconds"] = RetryDelaySeconds;
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        return TenantFence.Wrap(ApplyTemplate.Replace("__PLAN__", encoded, StringComparison.Ordinal), plan.TargetTenantId);
    }

    /// <summary>Reads what a run of the import script did.</summary>
    public static MigrationImportOutcome ParseOutcome(string? output)
    {
        var created = new List<MigrationImportCreated>();
        var failed = new List<MigrationImportProblem>();
        var skipped = new List<MigrationImportProblem>();
        var completed = false;
        foreach (var raw in (output ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith(CreatedMarker, StringComparison.Ordinal))
            {
                var parts = line[CreatedMarker.Length..].Split('|', 3);
                if (parts.Length == 3 && created.All(item => item.Key != parts[0]))
                {
                    created.Add(new MigrationImportCreated(parts[0], KindOf(parts[0]), parts[1], parts[2]));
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

        return new MigrationImportOutcome(created, failed, skipped, completed);
    }

    /// <summary>Writes what a run created to the journal beside the package, so the next run reuses it.</summary>
    public static void RecordOutcome(MigrationImportPlan plan, MigrationImportOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Created.Count == 0)
        {
            return;
        }

        var journal = MigrationImportJournal.Read(plan.PackageFolder, plan.TargetTenantId);
        foreach (var item in outcome.Created)
        {
            journal.Entries[item.Key] = new MigrationImportJournalEntry(item.Id, item.Name);
        }

        journal.Write(plan.PackageFolder);
    }

    public static string Describe(MigrationImportPoint point) => point.Code switch
    {
        UserLeftOut => $"{point.ObjectName}: the user {point.Detail} is not in the target tenant and is left out.",
        GroupLeftOut => $"{point.ObjectName}: the group {point.Detail} did not exist in the source tenant and is left out.",
        TargetLeftOut => $"{point.ObjectName}: calls to {point.Detail} are left out, because the target is not created.",
        MemberLeftOut => $"{point.ObjectName}: the member {point.Detail} is not added.",
        LicenseMissing => $"{point.ObjectName}: no free {PhoneSystemSku} license in the target tenant. Assign the license by hand.",
        ExistingReused => $"{point.ObjectName}: exists in the target tenant and is used as it is.",
        NameTaken => $"{point.ObjectName}: the name is taken in the target tenant. Use a name prefix.",
        AccountTaken => $"{point.ObjectName}: the sign-in name {point.Detail} is taken in the target tenant.",
        DomainMissing => $"{point.ObjectName}: the domain {point.Detail} is not a domain of the target tenant. Give a domain map.",
        GroupAmbiguous => $"{point.ObjectName}: the target tenant has {point.Detail} groups of this name.",
        AttendantCycle => $"{point.ObjectName}: the auto attendants send calls to each other in a circle ({point.Detail}).",
        ScheduleType => $"{point.ObjectName}: the schedule type {point.Detail} is not created by this version.",
        _ => $"{point.ObjectName}: {point.Code} {point.Detail}".Trim()
    };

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
            .Concat(UsedAccounts(document).Select(account => options.MapUpn(account.UserPrincipalName)))
            .ToList();
        return new TargetRequest(
            upns,
            document.Groups.Where(group => group.Found).Select(group => options.Name(group.DisplayName)).ToList(),
            document.AutoAttendants.Select(attendant => options.Name(attendant.Name)).ToList(),
            document.CallQueues.Select(queue => options.Name(queue.Name)).ToList(),
            UsedSchedules(document).Select(schedule => options.Name(schedule.Name)).ToList());
    }

    /// <summary>The resource accounts that serve an auto attendant or a call queue of the package.</summary>
    private static IEnumerable<MigrationResourceAccount> UsedAccounts(MigrationPackageDocument document)
    {
        var used = document.AutoAttendants.SelectMany(attendant => attendant.ResourceAccountIds)
            .Concat(document.CallQueues.SelectMany(queue => queue.ResourceAccountIds))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return document.ResourceAccounts.Where(account => used.Contains(account.Id));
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
        private readonly JsonObject _existing = new();
        private readonly JsonArray _steps = new();
        private readonly JsonArray _later = new();

        /// <summary>Source user ID to target user ID, for the users found in the target.</summary>
        private readonly Dictionary<string, string> _users = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Source group ID to its value in the plan: the target ID, or a reference to the group the import creates.</summary>
        private readonly Dictionary<string, Func<JsonNode>> _groups = new(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _accounts = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _audio = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _schedules = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _attendants;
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
            }

            PlanLinks();
            foreach (var step in _later)
            {
                _steps.Add(step!.DeepClone());
            }

            var steps = new JsonObject { ["existing"] = _existing, ["steps"] = _steps };
            return new MigrationImportPlan
            {
                TargetTenantId = _target.TenantId,
                TargetName = _target.Name,
                SourceTenantId = _document.Source.TenantId,
                SourceName = _document.Source.Name,
                PackageFolder = _folder,
                Items = _items,
                Points = _points.Distinct().ToList(),
                PackagePoints = _document.OpenPoints
                    .Where(point => point.Code is not (MigrationPackage.UserNotFound or MigrationPackage.GroupNotFound))
                    .ToList(),
                TargetState = JsonSerializer.Serialize(_target, ReadOptions) + "|" + JsonSerializer.Serialize(_journal.Entries),
                Steps = steps
            };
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
                var ids = Named(_target.Groups, name);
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
                    _items.Add(new MigrationImportItem(key, GroupKind, group.DisplayName, name, MigrationImportAction.Reuse, id));
                    if (!_journal.Entries.TryGetValue(key, out var entry) || entry.Id != id)
                    {
                        _points.Add(new MigrationImportPoint(ExistingReused, MigrationPackage.GroupType, name, string.Empty, false));
                    }

                    continue;
                }

                var members = new JsonArray();
                foreach (var memberId in group.MemberIds)
                {
                    if (_users.TryGetValue(memberId, out var userId))
                    {
                        members.Add(userId);
                    }
                    else
                    {
                        _points.Add(new MigrationImportPoint(MemberLeftOut, MigrationPackage.GroupType, name, UserLabel(memberId), false));
                    }
                }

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

        // ---- resource accounts ----

        private void PlanAccounts()
        {
            var sku = _target.Skus.FirstOrDefault(sku => string.Equals(sku.SkuPartNumber, PhoneSystemSku, StringComparison.OrdinalIgnoreCase));
            var free = sku is null ? 0 : Math.Max(0, sku.Enabled - sku.Consumed);
            foreach (var account in UsedAccounts(_document).OrderBy(account => account.UserPrincipalName, StringComparer.OrdinalIgnoreCase))
            {
                var key = AccountKind + ":" + account.Id;
                var upn = _options.MapUpn(account.UserPrincipalName);
                var name = _options.Name(account.DisplayName);
                var domain = upn[(upn.LastIndexOf('@') + 1)..];
                if (!_target.Domains.Contains(domain, StringComparer.OrdinalIgnoreCase))
                {
                    Block(key, AccountKind, account.UserPrincipalName, upn, DomainMissing, domain);
                    continue;
                }

                var existing = _target.Accounts.FirstOrDefault(found => string.Equals(found.Upn, upn, StringComparison.OrdinalIgnoreCase));
                var user = FindUser(upn);
                if (existing is null && user is not null)
                {
                    Block(key, AccountKind, account.UserPrincipalName, upn, AccountTaken, upn);
                    continue;
                }

                if (existing is not null && !string.Equals(existing.ApplicationId, account.ApplicationId, StringComparison.OrdinalIgnoreCase))
                {
                    Block(key, AccountKind, account.UserPrincipalName, upn, AccountTaken, upn);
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

                var usageLocation = string.IsNullOrWhiteSpace(account.UsageLocation) ||
                                    (user is not null && string.Equals(user.UsageLocation, account.UsageLocation, StringComparison.OrdinalIgnoreCase))
                    ? null
                    : account.UsageLocation;
                if (existing is not null)
                {
                    _existing[key] = existing.Id;
                    if (!_journal.Entries.TryGetValue(key, out var entry) || entry.Id != existing.Id)
                    {
                        _points.Add(new MigrationImportPoint(ExistingReused, MigrationPackage.ResourceAccountType, upn, string.Empty, false));
                    }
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
                if (!TakeName(key, ScheduleKind, schedule.Name, name, _target.Schedules))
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
                                "New-CsOnlineTimeRange", new JsonObject { ["Start"] = range.Start, ["End"] = range.End })).ToArray());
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
            if (!TakeName(key, QueueKind, queue.Name, name, _target.Queues))
            {
                return;
            }

            const string type = MigrationPackage.CallQueueType;
            var p = new JsonObject { ["Name"] = name };
            Set(p, "Description", queue.Description);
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

            SetArray(p, "OboResourceAccountIds", queue.OboResourceAccountIds.Select(id => Account(id, type, name)));
            SetArray(p, "AuthorizedUsers", queue.AuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            SetArray(p, "HideAuthorizedUsers", queue.HideAuthorizedUsers.Select(id => (JsonNode?)Value(User(id, type, name))));
            AddCreate(key, QueueKind, name, New("New-CsCallQueue", p));
            if (later.Count > 1)
            {
                _later.Add(new JsonObject { ["key"] = "update:" + key, ["kind"] = "update", ["name"] = name, ["create"] = New("Set-CsCallQueue", later) });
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

        /// <summary>The auto attendants in an order where each is created after those it sends calls to.</summary>
        private IEnumerable<MigrationAutoAttendant> AttendantOrder()
        {
            var remaining = _document.AutoAttendants.OrderBy(attendant => attendant.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (remaining.Count > 0)
            {
                var next = remaining.FirstOrDefault(attendant => Dependencies(attendant).All(done.Contains));
                if (next is null)
                {
                    foreach (var attendant in remaining)
                    {
                        Block(AttendantKind + ":" + attendant.Id, AttendantKind, attendant.Name, _options.Name(attendant.Name), AttendantCycle,
                            string.Join(", ", remaining.Select(item => item.Name)));
                    }

                    yield break;
                }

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
            if (!TakeName(key, AttendantKind, attendant.Name, name, _target.Attendants))
            {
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
            Set(p, "UserNameExtension", attendant.UserNameExtension);
            AddCreate(key, AttendantKind, name, New("New-CsAutoAttendant", p));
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
                "User" => Value(User(target.Id, type, name)),
                "ApplicationEndpoint" => Account(target.Id, type, name),
                "ConfigurationEndpoint" => Configuration(target.Id, type, name),
                "SharedVoicemail" => Group(target.Id, type, name),
                "ExternalPstn" => JsonValue.Create(target.Id),
                _ => null
            };
            if (id is null)
            {
                if (target.Type is not ("User" or "ApplicationEndpoint" or "ConfigurationEndpoint" or "SharedVoicemail"))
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
        private bool TakeName(string key, string kind, string sourceName, string name, List<MigrationTargetNamed> taken)
        {
            var ids = Named(taken, name);
            if (ids.Count == 0)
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

            Block(key, kind, sourceName, name, NameTaken, string.Empty);
            return false;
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
            foreach ($pdUpn in @(@($pdRequest.upns) | Where-Object { $_ })) {
                try {
                    $pdUser = Get-MgUser -UserId ([string]$pdUpn) -Property 'Id,UserPrincipalName,UsageLocation,AssignedLicenses' -ErrorAction Stop
                    $pdUsers += @([ordered]@{
                        upn = [string]$pdUpn
                        found = $true
                        id = [string]$pdUser.Id
                        usageLocation = [string]$pdUser.UsageLocation
                        skuIds = @(@($pdUser.AssignedLicenses) | Where-Object { $_ } | ForEach-Object { [string]$_.SkuId })
                    })
                }
                catch {
                    if ("$_" -notmatch $pdGone) { throw }
                    $pdUsers += @([ordered]@{ upn = [string]$pdUpn; found = $false; id = ''; usageLocation = ''; skuIds = @() })
                }
            }

            # Teams returns at most 100 resource accounts for one call. A page that brings nothing new ends the read.
            $pdAccounts = @()
            $pdSeen = @{}
            $pdSkip = 0
            $pdWanted = @(@($pdRequest.upns) | Where-Object { $_ } | ForEach-Object { ([string]$_).ToLowerInvariant() })
            do {
                $pdPage = @(Get-CsOnlineApplicationInstance -ResultSize 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.ObjectId })
                $pdNew = 0
                foreach ($pdFound in $pdPage) {
                    $pdKey = [string]$pdFound.ObjectId
                    if ($pdSeen.ContainsKey($pdKey)) { continue }
                    $pdSeen[$pdKey] = $true
                    $pdNew++
                    if ($pdWanted -contains ([string]$pdFound.UserPrincipalName).ToLowerInvariant()) {
                        $pdAccounts += @([ordered]@{ upn = [string]$pdFound.UserPrincipalName; id = $pdKey; applicationId = [string]$pdFound.ApplicationId })
                    }
                }
                if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                $pdSkip += 100
            } while ($pdPage.Count -eq 100)

            $pdGroups = @()
            foreach ($pdName in @(@($pdRequest.groups) | Where-Object { $_ })) {
                $pdFilter = "displayName eq '" + ([string]$pdName).Replace("'", "''") + "'"
                $pdIds = @(@(Get-MgGroup -Filter $pdFilter -All -Property 'Id,DisplayName' -ErrorAction Stop) | Where-Object { $_ -and $_.Id } | ForEach-Object { [string]$_.Id })
                $pdGroups += @([ordered]@{ name = [string]$pdName; ids = @($pdIds) })
            }

            $pdAttendants = @()
            foreach ($pdName in @(@($pdRequest.attendants) | Where-Object { $_ })) {
                $pdIds = @(@(Get-CsAutoAttendant -NameFilter ([string]$pdName) -ErrorAction Stop) | Where-Object { $_ -and $_.Name -eq [string]$pdName } | ForEach-Object { [string]$_.Identity })
                $pdAttendants += @([ordered]@{ name = [string]$pdName; ids = @($pdIds) })
            }

            $pdQueues = @()
            foreach ($pdName in @(@($pdRequest.queues) | Where-Object { $_ })) {
                $pdIds = @(@(Get-CsCallQueue -NameFilter ([string]$pdName) -First 100 -ErrorAction Stop) | Where-Object { $_ -and $_.Name -eq [string]$pdName } | ForEach-Object { [string]$_.Identity })
                $pdQueues += @([ordered]@{ name = [string]$pdName; ids = @($pdIds) })
            }

            $pdSchedules = @()
            $pdAllSchedules = @()
            if (@($pdRequest.schedules).Count -gt 0) { $pdAllSchedules = @(Get-CsOnlineSchedule -ErrorAction Stop | Where-Object { $_ }) }
            foreach ($pdName in @(@($pdRequest.schedules) | Where-Object { $_ })) {
                $pdIds = @($pdAllSchedules | Where-Object { $_.Name -eq [string]$pdName } | ForEach-Object { [string]$_.Id })
                $pdSchedules += @([ordered]@{ name = [string]$pdName; ids = @($pdIds) })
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
                    $pdTry++
                    if ($pdTry -ge [int]$pdPlan.retries) { throw }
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

        foreach ($pdStep in @($pdPlan.steps)) {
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
                        $pdArgs = @{}
                        foreach ($pdParam in @($pdStep.params.PSObject.Properties)) { $pdArgs[$pdParam.Name] = $pdParam.Value }
                        $pdGroup = New-MgGroup @pdArgs -ErrorAction Stop
                        $pdMap[$pdKey] = [string]$pdGroup.Id
                        Write-Host "$($pdStep.name) created successfully with ID: $($pdGroup.Id)"
                        Write-Host "PDIMPORT_CREATED: $pdKey|$($pdGroup.Id)|$($pdStep.name)"
                        foreach ($pdMember in @(@($pdStep.members) | Where-Object { $_ })) {
                            New-MgGroupMember -GroupId ([string]$pdGroup.Id) -DirectoryObjectId ([string]$pdMember) -ErrorAction Stop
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
                        if ($pdStep.existingId) {
                            $pdFile = Get-CsOnlineAudioFile -Identity ([string]$pdStep.existingId) -ApplicationId ([string]$pdStep.application) -ErrorAction Stop
                        }
                        else {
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
                        $pdNow = @(Get-CsOnlineApplicationInstanceAssociation -Identity $pdAccountId -ErrorAction SilentlyContinue) | Where-Object { $_ -and $_.ConfigurationId } | Select-Object -First 1
                        if ($pdNow -and [string]$pdNow.ConfigurationId -ne [string]$pdConfiguration) { throw "The resource account already serves the object $($pdNow.ConfigurationId)." }
                        if (-not $pdNow) {
                            $pdLinkArgs = @{ Identities = @($pdAccountId); ConfigurationId = $pdConfiguration; ConfigurationType = [string]$pdStep.configurationType }
                            if ($pdStep.callPriority) { $pdLinkArgs['CallPriority'] = [int]$pdStep.callPriority }
                            & $pdRetry { New-CsOnlineApplicationInstanceAssociation @pdLinkArgs -ErrorAction Stop | Out-Null }
                        }
                        Write-Host "PDIMPORT_DONE: $pdKey"
                    }
                    'update' {
                        & $pdEval $pdStep.create | Out-Null
                        Write-Host "PDIMPORT_DONE: $pdKey"
                    }
                    default {
                        $pdResult = & $pdEval $pdStep.create
                        $pdId = if ($pdResult.Identity) { [string]$pdResult.Identity } else { [string]$pdResult.Id }
                        if (-not $pdId) { throw 'Teams returned no ID for the new object.' }
                        $pdMap[$pdKey] = $pdId
                        Write-Host "PDIMPORT_CREATED: $pdKey|$pdId|$($pdStep.name)"
                    }
                }
            }
            catch {
                Write-Host "PDIMPORT_FAILED: $pdKey|$(("$_" -replace '[\r\n]+', ' '))"
                $pdProblems++
            }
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

            return new MigrationImportJournal { TargetTenantId = targetTenantId, Entries = new Dictionary<string, MigrationImportJournalEntry>(journal.Entries, StringComparer.Ordinal) };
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
