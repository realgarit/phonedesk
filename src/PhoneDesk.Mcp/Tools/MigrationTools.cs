using System.ComponentModel;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp.Tools;

/// <summary>
/// The migration of a phone system from one tenant to another: the export from the source tenant,
/// and the comparison with and the import into the target tenant. The logic is
/// <see cref="MigrationExport"/> and <see cref="MigrationImport"/>, which the desktop page uses too.
/// </summary>
[McpServerToolType]
internal sealed class MigrationTools
{
    private const int OpenPointLimit = 100;
    private const string PackageFolderDescription = "The folder of the migration package: the folder export_migration_package returned, or its name under 'migration' in the data folder of this server.";
    private const string NamePrefixDescription = "Optional text put in front of the names of auto attendants, call queues, schedules, created groups and the display names of resource accounts, for example 'New '. Use it when a name is taken in the target.";
    private const string DomainMapDescription = "Optional domain map for sign-in names, as source=target entries split by commas, for example 'contoso.com=fabrikam.com'. A domain without an entry stays the same. Users and resource accounts are found and created in the target by the mapped sign-in name.";
    private readonly TenantGateway _tenant;
    private readonly McpEnvironment _environment;
    private readonly MigrationExportState _state;
    private readonly ChangeGate _changes;
    private readonly CreatedObjectGuard _guard;

    public MigrationTools(TenantGateway tenant, McpEnvironment environment, MigrationExportState state, ChangeGate changes, CreatedObjectGuard guard)
    {
        _tenant = tenant;
        _environment = environment;
        _state = state;
        _changes = changes;
        _guard = guard;
    }

    [McpServerTool(Name = "export_migration_package", ReadOnly = true, Idempotent = false, OpenWorld = true)]
    [Description("Reads the whole phone system of the connected tenant and writes it as a migration package: a new folder under 'migration' in the data folder of this server with migration-package.json (auto attendants with all call flows, menus and schedule links; call queues with all settings; resource accounts with usage location and licenses; schedules; the groups and users these objects name, with the members of each group) and the audio files (greetings, music on hold, announcements) as files. It is the source side of a migration to another tenant: use it on a read-only server connected to the source tenant. Only reads from the tenant; the package is the only thing written. The export stops without a package when a read fails or when Teams and Graph are connected to different tenants. What a person must decide later is in openPoints: a phone number is never copied, a user or group that no longer exists is left out, an audio file that could not be downloaded is named, a call that goes to an external number is marked. The package names the tenant it was read from and holds names, sign-in names and phone numbers of that tenant: tell the user where the folder is and treat it as customer data. The export takes minutes in a large tenant: if the call ends without an answer, session_status shows the export in progress, or the folder of the last package and its error.")]
    public Task<string> ExportMigrationPackage(CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            _tenant.RequireReady();
            var result = await _state.RunAsync(stage => MigrationExport.ExportAsync(
                (script, operation) => _tenant.ReadAsync(script, operation, cancellationToken),
                _environment.MigrationDirectory,
                DateTimeOffset.UtcNow,
                _tenant.TenantId,
                stage));
            var document = result.Document;
            const int take = OpenPointLimit;
            return new
            {
                success = true,
                folder = result.Folder,
                file = result.File,
                sourceTenant = new { tenantId = document.Source.TenantId, name = document.Source.Name, domains = document.Source.Domains },
                exportedAtUtc = document.ExportedAtUtc,
                contents = result.Summary,
                audioFiles = document.AudioFiles.Select(audio => new
                {
                    id = audio.Id,
                    application = audio.Application,
                    fileName = audio.FileName,
                    downloaded = audio.Downloaded,
                    packageFile = audio.PackageFile,
                    sizeBytes = audio.SizeBytes,
                    error = audio.Error
                }),
                openPointCount = document.OpenPoints.Count,
                openPointsTruncated = document.OpenPoints.Count > take,
                openPoints = document.OpenPoints.Take(take).Select(point => new
                {
                    code = point.Code,
                    objectType = point.ObjectType,
                    objectId = point.ObjectId,
                    objectName = point.ObjectName,
                    detail = point.Detail,
                    message = point.Message
                }),
                note = "The package shows the tenant at the time of the export. It holds customer data: keep the folder on this computer or hand it over in a safe way. Nothing in the tenant was changed."
            };
        });

    [McpServerTool(Name = "compare_migration_package", ReadOnly = true, Idempotent = true, OpenWorld = true)]
    [Description("Reads the connected tenant as the target of a migration and compares it with a migration package: what would be created, what exists and would be used as it is, and what stops the import (a name that is taken, a domain the target does not have, a sign-in name used by another account). Users are never created: a user the package names is found in the target by its sign-in name after the domain map, and is left out with a point when it is not there. A phone number is never copied. Only reads the tenant. Connect Teams and Graph to the target tenant first; the tool refuses the source tenant of the package.")]
    public Task<string> CompareMigrationPackage(
        [Description(PackageFolderDescription)] string packageFolder,
        [Description(NamePrefixDescription)] string? namePrefix = null,
        [Description(DomainMapDescription)] string? domainMap = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () => Describe(await CompareAsync(packageFolder, namePrefix, domainMap, cancellationToken)));

    [McpServerTool(Name = "import_migration_package", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("CHANGES THE TENANT. Creates the phone system of a migration package in the connected tenant: groups, resource accounts with usage location and license, audio files, schedules, call queues, auto attendants with all call flows and menus, and the links between resource accounts and their objects, in that order. Call it first without planId: it compares like compare_migration_package, returns the plan and the script, and changes nothing. Show the plan to the user, then call it again with the same arguments and the planId. The plan runs only while the target reads the same as at the time of the plan, and only in that tenant. Each object is created on its own; one that fails is reported and what depends on it is skipped. A journal beside the package records what was created, so calling the tool again after a failure continues without creating anything twice. A tenant backup is taken first. Phone numbers are not assigned: assign them afterwards.")]
    public Task<string> ImportMigrationPackage(
        [Description(PackageFolderDescription)] string packageFolder,
        [Description(NamePrefixDescription)] string? namePrefix = null,
        [Description(DomainMapDescription)] string? domainMap = null,
        [Description("The planId from the first call. Omit to get the plan.")] string? planId = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            var plan = await CompareAsync(packageFolder, namePrefix, domainMap, cancellationToken);
            var script = MigrationImport.GetApplyCommand(plan);
            var document = MigrationPackage.ReadFolder(plan.PackageFolder);
            MigrationImportOutcome? outcome = null;
            async Task RecordAsync(Services.OperationResult<string> result, CancellationToken token)
            {
                var output = OutputOf(result);
                outcome = MigrationImport.ParseOutcome(output);
                MigrationImport.RecordOutcome(plan, outcome);
                foreach (var created in outcome.Created)
                {
                    if (LedgerType(created, document) is { } type)
                    {
                        await _guard.ClaimProvenAsync(type, created.Name, "MigrationImport", output, token);
                    }
                }
            }

            var summary = $"Import the phone system of {Label(plan.SourceName, plan.SourceTenantId)} into {Label(plan.TargetName, plan.TargetTenantId)}: " +
                          $"create {plan.Count(MigrationImportAction.Create)} object(s), use {plan.Count(MigrationImportAction.Reuse)} that exist." +
                          (plan.Points.Count > 0 ? " " + string.Join(" ", plan.Points.Select(point => point.Message)) : string.Empty);
            var response = await _changes.PlanOrApplyAsync(
                new ChangeRequest("MigrationImport", Label(plan.TargetName, plan.TargetTenantId), script, summary)
                {
                    ApprovedState = plan.TargetState,
                    IsSuccess = result => MigrationImport.ParseOutcome(OutputOf(result)).Succeeded,
                    OnSuccessAsync = RecordAsync,
                    OnFailureAsync = RecordAsync
                },
                planId,
                cancellationToken);
            if (outcome is null)
            {
                return new { comparison = Describe(plan), change = response };
            }

            return new
            {
                change = response,
                complete = outcome.Succeeded,
                created = outcome.Created.Select(item => new { key = item.Key, kind = item.Kind, id = item.Id, name = item.Name }),
                failed = outcome.Failed.Select(item => new { key = item.Key, error = item.Message }),
                skipped = outcome.Skipped.Select(item => new { key = item.Key, reason = item.Message }),
                journal = Path.Combine(plan.PackageFolder, MigrationImportJournal.FileName(plan.TargetTenantId)),
                openPoints = plan.Points.Where(point => !point.Blocking).Select(point => point.Message)
                    .Concat(plan.PackagePoints.Select(point => point.Message)),
                next = outcome.Succeeded
                    ? "Assign phone numbers to the resource accounts and work through the open points."
                    : "Fix the cause of the failed steps, then call import_migration_package again: what was created is used again and not created twice."
            };
        });

    private async Task<MigrationImportPlan> CompareAsync(string packageFolder, string? namePrefix, string? domainMap, CancellationToken cancellationToken)
    {
        _tenant.RequireReady();
        var options = MigrationImportOptions.Parse(namePrefix, domainMap);
        return await MigrationImport.CompareAsync(
            (script, operation) => _tenant.ReadAsync(script, operation, cancellationToken),
            ResolveFolder(packageFolder),
            options,
            _tenant.TenantId);
    }

    /// <summary>A full path, or the name of a package folder below the migration folder of this server.</summary>
    private string ResolveFolder(string packageFolder)
    {
        if (string.IsNullOrWhiteSpace(packageFolder))
        {
            throw new ArgumentException("Name the folder of the migration package.");
        }

        var value = packageFolder.Trim();
        if (Path.IsPathFullyQualified(value))
        {
            return Path.GetFullPath(value);
        }

        if (value != Path.GetFileName(value) || value is "." or "..")
        {
            throw new ArgumentException("Give the full path of the package folder, or the name of a folder under 'migration' in the data folder of this server.");
        }

        return Path.Combine(Path.GetFullPath(_environment.MigrationDirectory), value);
    }

    private static string OutputOf(Services.OperationResult<string> result)
        => string.IsNullOrEmpty(result.RawOutput) ? result.Value ?? string.Empty : result.RawOutput;

    private static TenantObjectType? LedgerType(MigrationImportCreated created, MigrationPackageDocument document)
    {
        switch (created.Kind)
        {
            case MigrationImport.AccountKind:
                return TenantObjectType.ResourceAccount;
            case MigrationImport.QueueKind:
                return TenantObjectType.CallQueue;
            case MigrationImport.AttendantKind:
                return TenantObjectType.AutoAttendant;
            case MigrationImport.GroupKind:
                return TenantObjectType.M365Group;
            case MigrationImport.ScheduleKind:
                // An opening-hours schedule is removed with its auto attendant; a holiday schedule can be removed on its own.
                var id = created.Key[(MigrationImport.ScheduleKind.Length + 1)..];
                return document.Schedules.Any(schedule => schedule.Id == id && schedule.Type == "Fixed") ? TenantObjectType.HolidaySchedule : null;
            default:
                return null;
        }
    }

    private static string Label(string name, string tenantId) => string.IsNullOrWhiteSpace(name) ? tenantId : $"{name} ({tenantId})";

    private static object Describe(MigrationImportPlan plan) => new
    {
        sourceTenant = new { tenantId = plan.SourceTenantId, name = plan.SourceName },
        targetTenant = new { tenantId = plan.TargetTenantId, name = plan.TargetName },
        packageFolder = plan.PackageFolder,
        canImport = plan.CanApply,
        create = plan.Count(MigrationImportAction.Create),
        reuse = plan.Count(MigrationImportAction.Reuse),
        blocked = plan.Count(MigrationImportAction.Blocked),
        items = plan.Items.Select(item => new
        {
            key = item.Key,
            kind = item.Kind,
            sourceName = item.SourceName,
            targetName = item.TargetName,
            action = item.Action.ToString().ToLowerInvariant(),
            detail = item.Detail
        }),
        blockers = plan.Blockers.Select(Point),
        points = plan.Points.Where(point => !point.Blocking).Select(Point),
        packagePoints = plan.PackagePoints.Select(point => new { code = point.Code, objectType = point.ObjectType, objectName = point.ObjectName, detail = point.Detail, message = point.Message }),
        next = plan.CanApply
            ? "Show the plan to the user. import_migration_package with the same arguments creates it."
            : plan.Blockers.Any()
                ? "The import cannot run. Fix the blockers: a name prefix frees taken names, a domain map maps sign-in names to a domain of the target."
                : "The target already has every object of the package."
    };

    private static object Point(MigrationImportPoint point)
        => new { code = point.Code, objectType = point.ObjectType, objectName = point.ObjectName, detail = point.Detail, message = point.Message };
}
