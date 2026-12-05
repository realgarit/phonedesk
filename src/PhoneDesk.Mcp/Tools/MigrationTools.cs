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
    private const string PackageFolderDescription = "The folder export_migration_package returned, or its name under 'migration' in the data folder of this server.";
    private const string NamePrefixDescription = "Optional text put in front of the names of the objects the import creates, for example 'New '. Use it when a name is taken in the target.";
    private const string DomainMapDescription = "Optional source=target domain pairs for sign-in names, split by commas, for example 'contoso.com=fabrikam.com'.";
    private readonly TenantGateway _tenant;
    private readonly McpEnvironment _environment;
    private readonly MigrationExportState _export;
    private readonly MigrationImportState _import;
    private readonly ChangeGate _changes;
    private readonly CreatedObjectGuard _guard;

    public MigrationTools(
        TenantGateway tenant, McpEnvironment environment, MigrationExportState export, MigrationImportState import, ChangeGate changes, CreatedObjectGuard guard)
    {
        _tenant = tenant;
        _environment = environment;
        _export = export;
        _import = import;
        _changes = changes;
        _guard = guard;
    }

    [McpServerTool(Name = "export_migration_package", ReadOnly = true, Idempotent = false, OpenWorld = true)]
    [Description("Reads the phone system of the connected tenant (auto attendants, call queues, resource accounts, schedules, the groups and users they name, audio files) and writes it as a migration package folder under 'migration' in the data folder. The source side of a migration: use it on a read-only server connected to the source tenant. Only reads the tenant. openPoints lists what a person must decide; phone numbers are never copied. The package holds customer data. When the call ends without an answer, session_status shows the export.")]
    public Task<string> ExportMigrationPackage(CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            _tenant.RequireReady();
            // A client that gives up waiting does not stop the export: it would fail the same way on every retry.
            var result = await _export.RunAsync(stage => MigrationExport.ExportAsync(
                (script, operation) => _tenant.ReadAsync(script, operation, CancellationToken.None),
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

    [McpServerTool(Name = "import_migration_package", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("CHANGES THE TENANT. Creates the phone system of a migration package in the connected target tenant. Without planId it only reads and compares: what is created, what exists and is used, what blocks the import, and a planId when it can run. Show that to the user, then call again with the same arguments and the planId. Users are never created and phone numbers are never copied. After a failure, call it again: a journal beside the package keeps what was created. When the call ends without an answer, session_status shows the run.")]
    public Task<string> ImportMigrationPackage(
        [Description(PackageFolderDescription)] string packageFolder,
        [Description(NamePrefixDescription)] string? namePrefix = null,
        [Description(DomainMapDescription)] string? domainMap = null,
        [Description("The planId from the first call. Omit to compare.")] string? planId = null,
        CancellationToken cancellationToken = default)
        => McpJson.RunAsync(async () =>
        {
            _tenant.RequireReady();
            var plan = await MigrationImport.CompareAsync(
                (script, operation) => _tenant.ReadAsync(script, operation, cancellationToken),
                ResolveFolder(packageFolder),
                MigrationImportOptions.Parse(namePrefix, domainMap),
                _tenant.TenantId);
            if (!plan.CanApply)
            {
                return new { comparison = Describe(plan) };
            }

            var document = MigrationPackage.ReadFolder(plan.PackageFolder);
            MigrationImportOutcome? outcome = null;
            string? journalError = null;
            var started = false;
            async Task RecordAsync(Services.OperationResult<string> result, CancellationToken token)
            {
                var output = OutputOf(result);
                outcome = MigrationImport.ParseOutcome(output);
                try
                {
                    MigrationImport.RecordOutcome(plan, outcome);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    journalError = error.Message;
                }

                foreach (var created in outcome.Created)
                {
                    if (LedgerType(created, document) is { } type)
                    {
                        // The comparison read the target right before the run: without a full backup its
                        // names prove that an object of another name is new. The ID comes from the run's
                        // own line, so no object costs a read of the tenant.
                        await _guard.ClaimProvenAsync(
                            type, created.Name, "MigrationImport", output, CancellationToken.None,
                            plan.TargetNames.GetValueOrDefault(created.Kind), created.Id);
                    }
                }

                foreach (var adopted in plan.Adopted)
                {
                    if (LedgerType(adopted, document) is { } type)
                    {
                        _guard.ClaimAdopted(type, adopted.Name, "MigrationImport", adopted.Id);
                    }
                }
            }

            var request = new ChangeRequest(
                "MigrationImport",
                Label(plan.TargetName, plan.TargetTenantId),
                MigrationImport.GetApplyCommand(plan),
                $"Import the phone system of {Label(plan.SourceName, plan.SourceTenantId)} into {Label(plan.TargetName, plan.TargetTenantId)}: " +
                $"{plan.PendingSteps} step(s): create {plan.Count(MigrationImportAction.Create)} object(s); the other steps add members, licenses, usage locations, settings and associations, also to objects that exist " +
                $"({plan.Count(MigrationImportAction.Reuse)} are used).")
            {
                ApprovedState = plan.TargetState,
                // The import creates objects and adds to accounts and groups. When the full backup fails,
                // what the comparison read of them is the backup, so no server restart is needed.
                ScopedBackupAsync = _ => Task.FromResult(WriteTargetRead(plan)),
                // Only a plan the gate accepted starts a run: a refused plan leaves the last run in session_status.
                BeforeRun = () =>
                {
                    _import.Start(plan);
                    started = true;
                },
                IsSuccess = result => MigrationImport.ParseOutcome(OutputOf(result)).Succeeded,
                OnSuccessAsync = RecordAsync,
                OnFailureAsync = RecordAsync
            };
            if (string.IsNullOrWhiteSpace(planId))
            {
                return new { comparison = Describe(plan), change = await _changes.PlanOrApplyAsync(request, null, cancellationToken) };
            }

            // A client that gives up waiting does not stop the run: what it created would be in no journal.
            object response;
            try
            {
                response = await _changes.PlanOrApplyAsync(request, planId, CancellationToken.None);
            }
            catch (Exception error) when (started)
            {
                _import.End(outcome, error.Message);
                throw;
            }

            if (started)
            {
                _import.End(outcome, journalError);
            }
            if (outcome is null)
            {
                return new { change = response };
            }

            return new
            {
                change = response,
                complete = outcome.Succeeded,
                created = outcome.Created.Select(item => new { key = item.Key, kind = item.Kind, id = item.Id, name = item.Name }),
                failed = outcome.Failed.Select(item => new { key = item.Key, error = item.Message }),
                skipped = outcome.Skipped.Select(item => new { key = item.Key, reason = item.Message }),
                journal = Path.Combine(plan.PackageFolder, MigrationImportJournal.FileName(plan.TargetTenantId)),
                journalError,
                openPoints = plan.Points.Where(point => !point.Blocking).Select(point => point.Message)
                    .Concat(plan.PackagePoints.Select(point => point.Message)),
                next = journalError is not null
                    ? "The journal could not be written, so the next comparison shows the objects of this run as taken. Fix the cause before the import runs again."
                    : !outcome.Completed
                        ? "The run stopped before its end. Call import_migration_package without planId to see what is left."
                        : outcome.Succeeded
                            ? "Assign phone numbers to the resource accounts and work through the open points."
                            : outcome.OnlyErrorsAfterCreate
                            ? "Every object was created, but Teams reported an error after it made the objects in failed. Check each of them in Teams; nothing is left to run. Then assign phone numbers and work through the open points."
                            : "Fix the cause of the failed steps, then call import_migration_package again: what was created is used again and not created twice."
            };
        });

    /// <summary>The file name of the backup the import writes when the full tenant backup fails.</summary>
    internal const string TargetReadPrefix = "phonedesk-migration-target-";

    /// <summary>Writes what the comparison read of the target to the backup folder of the tenant.</summary>
    private ScopedBackupInfo WriteTargetRead(MigrationImportPlan plan)
    {
        var folder = _environment.BackupDirectory(plan.TargetTenantId);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, TargetReadPrefix + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".json");
        var target = System.Text.Json.Nodes.JsonNode.Parse(plan.TargetRead)
                     ?? throw new InvalidDataException("The comparison has no record of the target.");
        var document = new System.Text.Json.Nodes.JsonObject
        {
            ["kind"] = "phonedesk.migrationTargetRead",
            ["schemaVersion"] = 1,
            ["tenantId"] = plan.TargetTenantId,
            ["packageFolder"] = plan.PackageFolder,
            ["note"] = "The target as the migration import compared it, right before the run: accounts with usage locations and licenses, groups with members, links, and the auto attendants, call queues and schedules of the package's names.",
            ["target"] = target
        };
        File.WriteAllText(file, document.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        int Used(string kind) => plan.Items.Count(item => item.Action == MigrationImportAction.Reuse && item.Kind == kind);
        return new ScopedBackupInfo(file, Used(MigrationImport.AttendantKind), Used(MigrationImport.ScheduleKind), 0, 0);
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
        pendingSteps = plan.PendingSteps,
        // What the run changes, also on objects that exist: show it to the user before the run.
        steps = plan.Pending.Select(step => new { key = step.Key, kind = step.Kind, name = step.Name }),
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
            ? "Show the plan to the user, with the steps that change objects that exist. Call import_migration_package again with the same arguments and the planId to run it."
            : plan.Blockers.Any()
                ? "The import cannot run. Fix the blockers: ask the user for a name prefix for taken names, or a domain map for sign-in names."
                : "The target already has every object of the package. Nothing is left to do."
    };

    private static object Point(MigrationImportPoint point)
        => new { code = point.Code, objectType = point.ObjectType, objectName = point.ObjectName, detail = point.Detail, message = point.Message };
}
