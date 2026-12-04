namespace PhoneDesk.Mcp;

/// <summary>Where the server keeps its files and which safety switches are set.</summary>
internal sealed class McpEnvironment
{
    public const string DataDirectoryVariable = "PHONEDESK_MCP_DATA_DIR";
    public const string SkipBackupVariable = "PHONEDESK_MCP_SKIP_BACKUP";
    public const string AllowDeleteExistingVariable = "PHONEDESK_MCP_ALLOW_DELETE_EXISTING";

    /// <summary>
    /// "1" or "true" makes the server read-only: it signs in to a tenant and reads it, offers no
    /// tool that changes it, and refuses every script that could. It is the source side of a
    /// migration between two tenants.
    /// </summary>
    public const string ReadOnlyVariable = "PHONEDESK_MCP_READ_ONLY";

    public McpEnvironment()
        : this(
            Environment.GetEnvironmentVariable(DataDirectoryVariable),
            IsSet(SkipBackupVariable),
            IsSet(AllowDeleteExistingVariable),
            ReadOnlyFromEnvironment())
    {
    }

    public McpEnvironment(string? dataDirectory, bool skipBackup, bool allowDeleteExisting, bool readOnly = false)
    {
        // A read-only server has its own folder: its backups, reports and audit log belong to the
        // other tenant, and it must not load the configuration or the profile of the server that changes.
        // With a data folder set, it uses a subfolder of it: both servers can have the same setting.
        DataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneDesk", readOnly ? "mcp-read-only" : "mcp")
            : readOnly ? Path.Combine(dataDirectory, "read-only") : dataDirectory;
        SkipBackup = skipBackup;
        AllowDeleteExisting = allowDeleteExisting;
        ReadOnly = readOnly;
    }

    /// <summary>The mode the environment asks for. Program start reads it before the services exist.</summary>
    public static bool ReadOnlyFromEnvironment() => IsSet(ReadOnlyVariable);

    public string DataDirectory { get; }

    /// <summary>When true, the server only reads a tenant.</summary>
    public bool ReadOnly { get; }

    /// <summary>When true, a change runs without the automatic tenant backup.</summary>
    public bool SkipBackup { get; }

    /// <summary>When true, delete tools also accept objects this server did not create.</summary>
    public bool AllowDeleteExisting { get; }

    public string ConfigurationFile => Path.Combine(DataDirectory, "configuration.json");

    public string CreatedObjectsFile => Path.Combine(DataDirectory, "created-objects.json");

    public string ExportDirectory => Path.Combine(DataDirectory, "exports");

    /// <summary>Where migration packages are written: one folder per export.</summary>
    public string MigrationDirectory => Path.Combine(DataDirectory, "migration");

    public string BackupDirectory(string tenantId) => Path.Combine(DataDirectory, "backups", SafeName(tenantId));

    private static string SafeName(string value)
        => string.Concat(value.Select(character => char.IsLetterOrDigit(character) || character == '-' ? character : '_'));

    private static bool IsSet(string variable)
        => PhoneDesk.Operations.TenantAccessMode.IsSwitchedOn(Environment.GetEnvironmentVariable(variable));
}
