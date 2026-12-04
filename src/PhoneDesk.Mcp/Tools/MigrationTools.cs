using System.ComponentModel;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp.Tools;

/// <summary>The migration of a phone system from one tenant to another. This version has the first half: the export from the source tenant.</summary>
[McpServerToolType]
internal sealed class MigrationTools
{
    private const int OpenPointLimit = 100;
    private readonly TenantGateway _tenant;
    private readonly McpEnvironment _environment;
    private readonly MigrationExportState _state;

    public MigrationTools(TenantGateway tenant, McpEnvironment environment, MigrationExportState state)
    {
        _tenant = tenant;
        _environment = environment;
        _state = state;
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
}
