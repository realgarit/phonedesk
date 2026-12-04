using PhoneDesk.Operations;

namespace PhoneDesk.Services;

/// <summary>Writes holiday backups as JSON files into one directory. A file is never overwritten.</summary>
public sealed class FileHolidayBackupStore : IHolidayBackupStore
{
    /// <summary>The start of the file name of a backup that holds auto attendants with their holiday call handling.</summary>
    public const string HolidayPrefix = "phonedesk-holiday-backup-";

    /// <summary>
    /// The start of the file name of a backup that holds the schedules of the tenant only, written
    /// before a schedule is created. It has its own name so that it is not taken for the "before"
    /// of holiday call handling: it holds no auto attendant.
    /// </summary>
    public const string ScheduleListPrefix = "phonedesk-schedule-list-";

    private readonly string _directory;
    private readonly string _prefix;

    /// <summary>The store of the desktop app: the backups folder in the local application data of the user.</summary>
    public FileHolidayBackupStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneDesk", "backups"))
    {
    }

    public FileHolidayBackupStore(string directory, string filePrefix = HolidayPrefix)
    {
        _prefix = filePrefix is HolidayPrefix or ScheduleListPrefix
            ? filePrefix
            : throw new ArgumentException("The file name of a backup starts with one of the two known texts.", nameof(filePrefix));
        _directory = string.IsNullOrWhiteSpace(directory)
            ? throw new ArgumentException("The backup directory is missing.", nameof(directory))
            : directory;
    }

    public string Write(HolidayBackupDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Directory.CreateDirectory(_directory);
        var stamp = document.RetrievedAtUtc.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var file = Path.Combine(_directory, $"{_prefix}{stamp}Z.json");
        for (var number = 2; File.Exists(file); number++)
        {
            file = Path.Combine(_directory, $"{_prefix}{stamp}Z-{number}.json");
        }

        var temporary = file + ".tmp";
        File.WriteAllText(temporary, HolidayBackup.Serialize(document));
        File.Move(temporary, file);
        return file;
    }
}
