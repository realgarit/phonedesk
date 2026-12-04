using System.Text;
using System.Text.Json;
using PhoneDesk.Services;

namespace PhoneDesk.Operations;

/// <summary>The part of an export that is running, for a progress text.</summary>
public enum MigrationExportStage
{
    AutoAttendants,
    CallQueues,
    Schedules,
    ResourceAccounts,
    Directory,
    AudioFiles,
    Writing
}

/// <summary>A package that was written: its folder, its document file and what it holds.</summary>
public sealed record MigrationExportResult(string Folder, string File, MigrationPackageDocument Document)
{
    public MigrationPackageSummary Summary => MigrationPackage.Summarize(Document);
}

/// <summary>
/// Reads the phone system of the connected tenant and writes it as a migration package. Every
/// script only reads the tenant; the only thing written is the package on this computer. The
/// export fails closed: when a read fails, warns or returns no data, no package is left behind,
/// so a partial package is never taken for a complete one. What can be missing without stopping
/// the export is named in the package: a user or group that no longer exists, and an audio file
/// that could not be downloaded.
/// </summary>
public static class MigrationExport
{
    public const string JsonMarker = "PDMIGRATE_JSON: ";

    private const string NewLine = "\n";

    private static readonly string[] AudioExtensions = { ".wav", ".mp3", ".wma" };

    public static string GetReadAutoAttendantsCommand() => TeamsHead + NewLine + AutoAttendantsBody + NewLine + TeamsTail("Auto attendants");

    public static string GetReadCallQueuesCommand() => TeamsHead + NewLine + CallQueuesBody + NewLine + TeamsTail("Call queues");

    public static string GetReadSchedulesCommand() => TeamsHead + NewLine + SchedulesBody + NewLine + TeamsTail("Schedules");

    /// <param name="associatedAccountIds">The resource accounts that serve an auto attendant or a call queue. Only for these is the call priority read.</param>
    public static string GetReadResourceAccountsCommand(IEnumerable<string>? associatedAccountIds = null)
        => (TeamsHead + NewLine + ResourceAccountsBody + NewLine + TeamsTail("Resource accounts"))
            .Replace("__REQUEST__", Encode(new { associated = Guids(associatedAccountIds) }), StringComparison.Ordinal);

    /// <summary>Reads users, groups with their members, and the usage location and licenses of resource accounts from the directory.</summary>
    public static string GetReadDirectoryCommand(
        IEnumerable<string>? userIds,
        IEnumerable<string>? groupIds,
        IEnumerable<string>? resourceAccountIds)
        => DirectoryTemplate.Replace(
            "__REQUEST__",
            Encode(new { users = Guids(userIds), groups = Guids(groupIds), accounts = Guids(resourceAccountIds) }),
            StringComparison.Ordinal);

    /// <summary>
    /// Downloads audio files from the tenant and writes each to the path given for it. The paths
    /// travel in an encoded request, never as script text.
    /// </summary>
    public static string GetDownloadAudioCommand(IEnumerable<(string Id, string Application, string Path)> files)
        => AudioTemplate.Replace(
            "__REQUEST__",
            Encode(new
            {
                files = files.Select(file => new { id = file.Id, application = AudioFiles.NormalizeApplication(file.Application), path = file.Path }).ToList()
            }),
            StringComparison.Ordinal);

    /// <summary>
    /// Reads the tenant and writes the package into a new folder under <paramref name="parentFolder"/>.
    /// </summary>
    /// <param name="read">Runs one read-only command (script, operation name) and returns its result.</param>
    /// <param name="expectedTenantId">
    /// The tenant the session is connected to, as the head knows it. When the reads come from another
    /// tenant, the sign-in changed under the session and no package is written.
    /// </param>
    /// <exception cref="InvalidDataException">The tenant could not be read completely. No package is left.</exception>
    public static async Task<MigrationExportResult> ExportAsync(
        Func<string, string, Task<OperationResult<string>>> read,
        string parentFolder,
        DateTimeOffset nowUtc,
        string? expectedTenantId = null,
        Action<MigrationExportStage>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentException.ThrowIfNullOrWhiteSpace(parentFolder);

        progress?.Invoke(MigrationExportStage.AutoAttendants);
        var attendants = Parse<TeamsRead<MigrationAutoAttendant>>(await RunAsync(read, GetReadAutoAttendantsCommand(), "MigrationExportAutoAttendants"));
        progress?.Invoke(MigrationExportStage.CallQueues);
        var queues = Parse<TeamsRead<MigrationCallQueue>>(await RunAsync(read, GetReadCallQueuesCommand(), "MigrationExportCallQueues"));
        progress?.Invoke(MigrationExportStage.Schedules);
        var schedules = Parse<TeamsRead<MigrationSchedule>>(await RunAsync(read, GetReadSchedulesCommand(), "MigrationExportSchedules"));

        var associated = attendants.Items.SelectMany(attendant => attendant.ResourceAccountIds)
            .Concat(queues.Items.SelectMany(queue => queue.ResourceAccountIds))
            .ToList();
        progress?.Invoke(MigrationExportStage.ResourceAccounts);
        var accounts = Parse<TeamsRead<AccountRow>>(await RunAsync(read, GetReadResourceAccountsCommand(associated), "MigrationExportResourceAccounts"));

        progress?.Invoke(MigrationExportStage.Directory);
        var directory = Parse<DirectoryRead>(await RunAsync(
            read,
            GetReadDirectoryCommand(
                MigrationPackage.UserReferences(attendants.Items, queues.Items),
                MigrationPackage.GroupReferences(attendants.Items, queues.Items),
                accounts.Items.Select(account => account.Id)),
            "MigrationExportDirectory"));

        var tenantId = RequireOneTenant(attendants.TenantId, queues.TenantId, schedules.TenantId, accounts.TenantId, directory.TenantId);
        if (!string.IsNullOrWhiteSpace(expectedTenantId) && !string.Equals(expectedTenantId.Trim(), tenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"The migration export stopped: the tenant that was read ({tenantId}) is not the tenant this session is connected to ({expectedTenantId.Trim()}). " +
                "Sign out, sign in again and repeat the export. No package was written.");
        }
        var audio = MigrationPackage.AudioReferences(attendants.Items, queues.Items);

        var folder = NewFolder(parentFolder, tenantId, nowUtc);
        try
        {
            progress?.Invoke(MigrationExportStage.AudioFiles);
            if (audio.Count > 0)
            {
                Directory.CreateDirectory(Path.Combine(folder, MigrationPackage.AudioFolder));
                var planned = audio.Select(file => (File: file, Name: AudioFileName(file))).ToList();
                var download = Parse<AudioRead>(await RunAsync(
                    read,
                    GetDownloadAudioCommand(planned.Select(item => (item.File.Id, item.File.Application, Path.Combine(folder, MigrationPackage.AudioFolder, item.Name)))),
                    "MigrationExportAudioFiles"));
                RequireOneTenant(tenantId, download.TenantId);
                audio = planned.Select(item => Downloaded(item.File, item.Name, folder, download)).ToList();
            }

            progress?.Invoke(MigrationExportStage.Writing);
            var document = Build(nowUtc, attendants, queues.Items, schedules.Items, accounts.Items, directory, audio);
            var file = Path.Combine(folder, MigrationPackage.FileName);
            // The document is written last: a folder without it is not a package.
            File.WriteAllText(file, MigrationPackage.Serialize(document), new UTF8Encoding(false));

            // What was written must be what a target process reads.
            return new MigrationExportResult(folder, file, MigrationPackage.ReadFolder(folder));
        }
        catch
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // The folder holds no document, so nothing takes it for a package.
            }
            catch (UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    private static MigrationPackageDocument Build(
        DateTimeOffset nowUtc,
        TeamsRead<MigrationAutoAttendant> attendants,
        IReadOnlyList<MigrationCallQueue> queues,
        IReadOnlyList<MigrationSchedule> schedules,
        IReadOnlyList<AccountRow> accounts,
        DirectoryRead directory,
        IReadOnlyList<MigrationAudioFile> audio)
    {
        var skuNames = directory.Skus
            .Where(sku => !string.IsNullOrWhiteSpace(sku.SkuId))
            .GroupBy(sku => sku.SkuId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().SkuPartNumber, StringComparer.OrdinalIgnoreCase);
        var accountDetails = directory.Accounts
            .GroupBy(account => account.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        // A member of a group that is a user is a user the phone system names.
        var users = directory.Users.ToDictionary(user => user.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var member in directory.Groups.SelectMany(group => group.Members).Where(member => member.IsUser))
        {
            if (!users.ContainsKey(member.Id))
            {
                users[member.Id] = new MigrationUser
                {
                    Id = member.Id,
                    Found = true,
                    UserPrincipalName = member.UserPrincipalName,
                    DisplayName = member.DisplayName,
                    Mail = member.Mail
                };
            }
        }

        var document = new MigrationPackageDocument
        {
            ExportedAtUtc = nowUtc.ToUniversalTime(),
            TeamsModuleVersion = attendants.ModuleVersion,
            Source = new MigrationSourceTenant
            {
                TenantId = attendants.TenantId,
                Name = attendants.TenantName,
                Domains = attendants.Domains.OrderBy(domain => domain, StringComparer.OrdinalIgnoreCase).ToList()
            },
            AutoAttendants = attendants.Items.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToList(),
            CallQueues = queues.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToList(),
            Schedules = schedules.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToList(),
            ResourceAccounts = accounts
                .Select(account =>
                {
                    accountDetails.TryGetValue(account.Id, out var details);
                    return new MigrationResourceAccount
                    {
                        Id = account.Id,
                        UserPrincipalName = account.UserPrincipalName,
                        DisplayName = account.DisplayName,
                        ApplicationId = account.ApplicationId,
                        PhoneNumber = account.PhoneNumber,
                        PhoneNumberType = account.PhoneNumberType,
                        CallPriority = account.CallPriority,
                        UsageLocation = details?.UsageLocation ?? string.Empty,
                        Licenses = (details?.SkuIds ?? new List<string>())
                            .Select(sku => new MigrationLicense(sku, skuNames.GetValueOrDefault(sku, string.Empty)))
                            .OrderBy(license => license.SkuId, StringComparer.OrdinalIgnoreCase)
                            .ToList(),
                        DirectoryError = details is null
                            ? "The directory returned no data for the account."
                            : details.Found ? string.Empty : details.Error.Length > 0 ? details.Error : "The account was not found in the directory."
                    };
                })
                .OrderBy(item => item.UserPrincipalName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Groups = directory.Groups
                .Select(group => new MigrationGroup
                {
                    Id = group.Id,
                    Found = group.Found,
                    Error = group.Error,
                    DisplayName = group.DisplayName,
                    Mail = group.Mail,
                    MailNickname = group.MailNickname,
                    Description = group.Description,
                    Visibility = group.Visibility,
                    GroupTypes = group.GroupTypes,
                    MailEnabled = group.MailEnabled,
                    SecurityEnabled = group.SecurityEnabled,
                    MemberIds = group.Members.Select(member => member.Id).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList(),
                    MembersError = group.MembersError
                })
                .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Users = users.Values
                .OrderBy(item => item.UserPrincipalName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            AudioFiles = audio
        };

        return Clone(document, MigrationPackage.FindOpenPoints(document));
    }

    private static MigrationPackageDocument Clone(MigrationPackageDocument document, IReadOnlyList<MigrationOpenPoint> openPoints)
        => new()
        {
            SchemaVersion = document.SchemaVersion,
            Kind = document.Kind,
            ExportedAtUtc = document.ExportedAtUtc,
            TeamsModuleVersion = document.TeamsModuleVersion,
            Source = document.Source,
            AutoAttendants = document.AutoAttendants,
            CallQueues = document.CallQueues,
            ResourceAccounts = document.ResourceAccounts,
            Schedules = document.Schedules,
            Groups = document.Groups,
            Users = document.Users,
            AudioFiles = document.AudioFiles,
            OpenPoints = openPoints
        };

    private static MigrationAudioFile Downloaded(MigrationAudioFile file, string name, string folder, AudioRead download)
    {
        var row = download.Files.FirstOrDefault(item =>
            string.Equals(item.Id, file.Id, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.Application, file.Application, StringComparison.OrdinalIgnoreCase));
        var path = Path.Combine(folder, MigrationPackage.AudioFolder, name);
        var written = row is { Ok: true } && File.Exists(path) && new FileInfo(path).Length > 0;
        if (!written && File.Exists(path))
        {
            // A file the download did not finish is not part of the package.
            File.Delete(path);
        }

        return new MigrationAudioFile
        {
            Id = file.Id,
            Application = file.Application,
            FileName = file.FileName,
            UsedBy = file.UsedBy,
            Downloaded = written,
            Error = written ? string.Empty : row is null ? "The download returned no result for this file." : row.Error.Length > 0 ? row.Error : "Teams returned no content.",
            PackageFile = written ? MigrationPackage.AudioFolder + "/" + name : string.Empty,
            SizeBytes = written ? new FileInfo(path).Length : 0,
            Sha256 = written ? MigrationPackage.Sha256Of(path) : string.Empty
        };
    }

    /// <summary>The name of an audio file in the package: its application and ID, with the extension of the original name when it is a known one.</summary>
    private static string AudioFileName(MigrationAudioFile file)
    {
        var id = new string(file.Id.Where(character => char.IsAsciiLetterOrDigit(character) || character == '-').ToArray());
        if (id.Length == 0)
        {
            id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(file.Id)))[..32].ToLowerInvariant();
        }

        var extension = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
        var prefix = string.Equals(file.Application, AudioFiles.AutoAttendant, StringComparison.Ordinal) ? "autoattendant-" : "callqueue-";
        return prefix + id + (AudioExtensions.Contains(extension, StringComparer.Ordinal) ? extension : ".bin");
    }

    private static string NewFolder(string parentFolder, string tenantId, DateTimeOffset nowUtc)
    {
        var parent = Path.GetFullPath(parentFolder);
        Directory.CreateDirectory(parent);
        var name = MigrationPackage.FolderPrefix + tenantId[..8].ToLowerInvariant() + "-" +
                   nowUtc.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var folder = Path.Combine(parent, name);
        for (var number = 2; Directory.Exists(folder) || File.Exists(folder); number++)
        {
            folder = Path.Combine(parent, name + "-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// All parts of a package must come from one tenant: Microsoft Teams and Microsoft Graph can be
    /// connected to different tenants, and a sign-in can change between two reads.
    /// </summary>
    private static string RequireOneTenant(params string[] tenantIds)
    {
        var first = tenantIds[0];
        if (!Guid.TryParse(first, out _))
        {
            throw new InvalidDataException("The migration export stopped: the tenant of the connection could not be read.");
        }

        if (tenantIds.Any(id => !string.Equals(id, first, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException(
                "The migration export stopped: the reads did not all come from one tenant (" +
                string.Join(", ", tenantIds.Distinct(StringComparer.OrdinalIgnoreCase)) +
                "). Microsoft Teams and Microsoft Graph must be connected to the same tenant. No package was written.");
        }

        return first;
    }

    private static async Task<string> RunAsync(
        Func<string, string, Task<OperationResult<string>>> read,
        string command,
        string operation)
    {
        var result = await read(command, operation);
        if (!result.IsSuccess)
        {
            throw new InvalidDataException(result.ErrorMessage ?? $"The {operation} read did not complete successfully.");
        }

        var lines = (result.Value ?? string.Empty)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .ToList();
        var diagnostic = lines
            .Select(line => line.Trim())
            .FirstOrDefault(line =>
                line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase) ||
                (line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase) && !TenantSnapshotCollector.IsInformationalWarning(line)));
        if (diagnostic is not null)
        {
            throw new InvalidDataException($"The migration export is incomplete: {diagnostic}");
        }

        var json = lines.LastOrDefault(line => line.StartsWith(JsonMarker, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"The migration export is incomplete: the {operation} read returned no data.");
        return json[JsonMarker.Length..];
    }

    private static T Parse<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, MigrationPackage.JsonOptions)
                   ?? throw new InvalidDataException("The migration export is incomplete: a read returned empty data.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The migration export is incomplete: a read returned data that cannot be used. " + error.Message);
        }
    }

    private static List<string> Guids(IEnumerable<string>? ids)
        => (ids ?? Array.Empty<string>())
            .Where(id => Guid.TryParse(id?.Trim(), out _))
            .Select(id => Guid.Parse(id.Trim()).ToString("D"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string Encode(object request)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request)));

    private sealed class TeamsRead<T>
    {
        public string TenantId { get; init; } = string.Empty;

        public string TenantName { get; init; } = string.Empty;

        public List<string> Domains { get; init; } = new();

        public string ModuleVersion { get; init; } = string.Empty;

        public List<T> Items { get; init; } = new();
    }

    private sealed class AccountRow
    {
        public string Id { get; init; } = string.Empty;

        public string UserPrincipalName { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public string ApplicationId { get; init; } = string.Empty;

        public string PhoneNumber { get; init; } = string.Empty;

        public string PhoneNumberType { get; init; } = string.Empty;

        public int? CallPriority { get; init; }
    }

    private sealed class DirectoryRead
    {
        public string TenantId { get; init; } = string.Empty;

        public List<MigrationUser> Users { get; init; } = new();

        public List<GroupRow> Groups { get; init; } = new();

        public List<AccountDetails> Accounts { get; init; } = new();

        public List<SkuRow> Skus { get; init; } = new();
    }

    private sealed class GroupRow
    {
        public string Id { get; init; } = string.Empty;

        public bool Found { get; init; }

        public string Error { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public string Mail { get; init; } = string.Empty;

        public string MailNickname { get; init; } = string.Empty;

        public string Description { get; init; } = string.Empty;

        public string Visibility { get; init; } = string.Empty;

        public List<string> GroupTypes { get; init; } = new();

        public bool MailEnabled { get; init; }

        public bool SecurityEnabled { get; init; }

        public List<MemberRow> Members { get; init; } = new();

        public string MembersError { get; init; } = string.Empty;
    }

    private sealed class MemberRow
    {
        public string Id { get; init; } = string.Empty;

        public string Type { get; init; } = string.Empty;

        public string UserPrincipalName { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public string Mail { get; init; } = string.Empty;

        // Graph names the kind of a member; a member without a kind that has a sign-in name is a user too.
        public bool IsUser => Type.EndsWith("user", StringComparison.OrdinalIgnoreCase) ||
                              (Type.Length == 0 && UserPrincipalName.Length > 0);
    }

    private sealed class AccountDetails
    {
        public string Id { get; init; } = string.Empty;

        public bool Found { get; init; }

        public string Error { get; init; } = string.Empty;

        public string UsageLocation { get; init; } = string.Empty;

        public List<string> SkuIds { get; init; } = new();
    }

    private sealed class SkuRow
    {
        public string SkuId { get; init; } = string.Empty;

        public string SkuPartNumber { get; init; } = string.Empty;
    }

    private sealed class AudioRead
    {
        public string TenantId { get; init; } = string.Empty;

        public List<AudioRow> Files { get; init; } = new();
    }

    private sealed class AudioRow
    {
        public string Id { get; init; } = string.Empty;

        public string Application { get; init; } = string.Empty;

        public bool Ok { get; init; }

        public long SizeBytes { get; init; }

        public string Error { get; init; } = string.Empty;
    }

    // Every Teams read names the tenant it came from, so the parts of a package can be checked
    // against each other.
    private const string TeamsHead = """
        try {
            $pdTenant = Get-CsTenant -ErrorAction Stop
            $pdTenantId = if ($pdTenant) { [string]$pdTenant.TenantId } else { '' }
            if (-not $pdTenantId) { throw 'The tenant of the Microsoft Teams connection could not be read.' }
            $pdDomains = @(@($pdTenant.VerifiedDomains) | Where-Object { $_ } | ForEach-Object { if ($_.Name) { [string]$_.Name } else { [string]$_ } })
            $pdModule = Get-Module -Name MicrosoftTeams | Select-Object -First 1
            $pdModuleVersion = if ($pdModule) { [string]$pdModule.Version } else { '' }
            $pdOtherOf = {
                param($pdObject, $pdNames)
                $pdOther = [ordered]@{}
                foreach ($pdName in $pdNames) {
                    $pdValue = $pdObject.$pdName
                    $pdText = (@($pdValue) | Where-Object { $null -ne $_ } | ForEach-Object { [string]$_ }) -join ','
                    if ($pdText -and $pdText -ne 'False') { $pdOther[$pdName] = $pdText }
                }
                $pdOther
            }
            $pdItems = @()
        """;

    private static string TeamsTail(string what) => """
            $pdDocument = [ordered]@{
                tenantId = $pdTenantId
                tenantName = [string]$pdTenant.DisplayName
                domains = @($pdDomains)
                moduleVersion = $pdModuleVersion
                items = @($pdItems)
            }
            Write-Host ("PDMIGRATE_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 20 -Compress))
            Write-Host "SUCCESS: __WHAT__ read for the migration package"
        }
        catch {
            Write-Host "ERROR: Failed to read the __WHAT_LOWER__ for the migration package: $_"
        }
        """.Replace("__WHAT_LOWER__", what.ToLowerInvariant(), StringComparison.Ordinal).Replace("__WHAT__", what, StringComparison.Ordinal);

    private const string AutoAttendantsBody = """
            $pdTargetOf = {
                param($pdEntity)
                if (-not $pdEntity -or -not $pdEntity.Id) { return $null }
                [ordered]@{
                    id = [string]$pdEntity.Id
                    type = [string]$pdEntity.Type
                    enableTranscription = $pdEntity.EnableTranscription
                    suppressSystemPrompt = $pdEntity.EnableSharedVoicemailSystemPromptSuppression
                    callPriority = [int]$pdEntity.CallPriority
                    sharedVoicemailHistoryTemplateId = $pdEntity.SharedVoicemailHistoryTemplateId
                }
            }
            $pdPromptOf = {
                param($pdPrompt)
                if (-not $pdPrompt) { return $null }
                $pdAudio = $null
                if ($pdPrompt.AudioFilePrompt -and $pdPrompt.AudioFilePrompt.Id) {
                    $pdAudio = [ordered]@{ id = [string]$pdPrompt.AudioFilePrompt.Id; fileName = [string]$pdPrompt.AudioFilePrompt.FileName }
                }
                [ordered]@{ type = [string]$pdPrompt.ActiveType; text = $pdPrompt.TextToSpeechPrompt; audioFile = $pdAudio }
            }
            $pdScopeOf = {
                param($pdScope)
                if (-not $pdScope) { return $null }
                $pdGroupIds = @()
                if ($pdScope.GroupScope) { $pdGroupIds = @(@($pdScope.GroupScope.GroupIds) | Where-Object { $_ } | ForEach-Object { [string]$_ }) }
                [ordered]@{ type = [string]$pdScope.Type; groupIds = @($pdGroupIds) }
            }
            $pdFlowOf = {
                param($pdFlow)
                if (-not $pdFlow) { return $null }
                $pdMenu = $null
                if ($pdFlow.Menu) {
                    $pdMenuPrompts = @()
                    foreach ($pdMenuPrompt in @($pdFlow.Menu.Prompts)) {
                        if ($pdMenuPrompt) { $pdMenuPrompts += @(& $pdPromptOf $pdMenuPrompt) }
                    }
                    $pdOptions = @()
                    foreach ($pdOption in @($pdFlow.Menu.MenuOptions)) {
                        if (-not $pdOption) { continue }
                        $pdOptions += @([ordered]@{
                            action = [string]$pdOption.Action
                            dtmfResponse = [string]$pdOption.DtmfResponse
                            voiceResponses = @(@($pdOption.VoiceResponses) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                            callTarget = (& $pdTargetOf $pdOption.CallTarget)
                            prompt = (& $pdPromptOf $pdOption.Prompt)
                            description = [string]$pdOption.Description
                            otherSettings = (& $pdOtherOf $pdOption @('MainlineAttendantTarget', 'AgentTargetType', 'AgentTarget', 'AgentTargetTagTemplateId'))
                        })
                    }
                    $pdMenu = [ordered]@{
                        name = [string]$pdFlow.Menu.Name
                        prompts = @($pdMenuPrompts)
                        options = @($pdOptions)
                        dialByNameEnabled = [bool]$pdFlow.Menu.DialByNameEnabled
                        directorySearchMethod = [string]$pdFlow.Menu.DirectorySearchMethod
                    }
                }
                $pdGreetings = @()
                foreach ($pdGreeting in @($pdFlow.Greetings)) {
                    if ($pdGreeting) { $pdGreetings += @(& $pdPromptOf $pdGreeting) }
                }
                [ordered]@{
                    id = [string]$pdFlow.Id
                    name = [string]$pdFlow.Name
                    greetings = @($pdGreetings)
                    menu = $pdMenu
                    forceListenMenuEnabled = [bool]$pdFlow.ForceListenMenuEnabled
                    otherSettings = (& $pdOtherOf $pdFlow @('RingResourceAccountDelegates', 'TimeoutThreshold', 'TimeoutDisconnectPromptType', 'TimeoutDisconnectPromptCustomText', 'AiDisclaimerType', 'AiDisclaimerCustomText'))
                }
            }

            # Teams returns at most 100 auto attendants for one call.
            $pdAttendants = @()
            $pdSeen = @{}
            $pdSkip = 0
            do {
                $pdPage = @(Get-CsAutoAttendant -First 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.Identity })
                $pdNew = 0
                foreach ($pdFound in $pdPage) {
                    $pdKey = [string]$pdFound.Identity
                    if (-not $pdSeen.ContainsKey($pdKey)) { $pdSeen[$pdKey] = $true; $pdAttendants += @($pdFound); $pdNew++ }
                }
                # A cmdlet that ignores -Skip returns the same page again: the list cannot be read completely.
                if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                $pdSkip += 100
            } while ($pdPage.Count -eq 100)

            foreach ($pdAa in $pdAttendants) {
                $pdFlows = @()
                foreach ($pdCallFlow in @($pdAa.CallFlows)) {
                    if ($pdCallFlow) { $pdFlows += @(& $pdFlowOf $pdCallFlow) }
                }
                $pdLinks = @()
                foreach ($pdLink in @($pdAa.CallHandlingAssociations)) {
                    if (-not $pdLink) { continue }
                    $pdLinks += @([ordered]@{
                        type = [string]$pdLink.Type
                        scheduleId = [string]$pdLink.ScheduleId
                        callFlowId = [string]$pdLink.CallFlowId
                        enabled = [bool]$pdLink.Enabled
                        priority = [int]$pdLink.Priority
                    })
                }
                $pdInclusion = $null
                $pdExclusion = $null
                if ($pdAa.DirectoryLookupScope) {
                    $pdInclusion = (& $pdScopeOf $pdAa.DirectoryLookupScope.InclusionScope)
                    $pdExclusion = (& $pdScopeOf $pdAa.DirectoryLookupScope.ExclusionScope)
                }
                $pdItems += @([ordered]@{
                    id = [string]$pdAa.Identity
                    name = [string]$pdAa.Name
                    languageId = [string]$pdAa.LanguageId
                    timeZoneId = [string]$pdAa.TimeZoneId
                    voiceId = [string]$pdAa.VoiceId
                    voiceResponseEnabled = [bool]$pdAa.VoiceResponseEnabled
                    userNameExtension = [string]$pdAa.UserNameExtension
                    operator = (& $pdTargetOf $pdAa.Operator)
                    defaultCallFlow = (& $pdFlowOf $pdAa.DefaultCallFlow)
                    callFlows = @($pdFlows)
                    callHandlingAssociations = @($pdLinks)
                    inclusionScope = $pdInclusion
                    exclusionScope = $pdExclusion
                    authorizedUsers = @(@($pdAa.AuthorizedUsers) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    hideAuthorizedUsers = @(@($pdAa.HideAuthorizedUsers) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    resourceAccountIds = @(@($pdAa.ApplicationInstances) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    otherSettings = (& $pdOtherOf $pdAa @('MainlineAttendantEnabled', 'MainlineAttendantAgentVoiceId', 'AutoRecordingTemplateId', 'SpamDetectionTemplateId', 'SharedVoicemailTriageSettingsTemplateId'))
                })
            }
        """;

    private const string CallQueuesBody = """
            # Teams gives a target as an object, and also as two plain values.
            $pdQueueTarget = {
                param($pdTarget, $pdTargetId, $pdTargetType)
                if ($pdTarget -and $pdTarget.Id) { return [ordered]@{ id = [string]$pdTarget.Id; type = [string]$pdTarget.Type } }
                if ($pdTargetId) { return [ordered]@{ id = [string]$pdTargetId; type = [string]$pdTargetType } }
                $null
            }
            $pdAudioOf = {
                param($pdAudioId, $pdAudioName)
                if (-not $pdAudioId) { return $null }
                [ordered]@{ id = [string]$pdAudioId; fileName = [string]$pdAudioName }
            }
            $pdExitOf = {
                param($pdQueue, $pdPrefix)
                $pdPrompts = [ordered]@{}
                foreach ($pdKind in @('SharedVoicemail', 'Disconnect', 'RedirectPerson', 'RedirectVoiceApp', 'RedirectPhoneNumber', 'RedirectVoicemail')) {
                    $pdText = [string]$pdQueue.("$pdPrefix${pdKind}TextToSpeechPrompt")
                    $pdAudio = (& $pdAudioOf $pdQueue.("$pdPrefix${pdKind}AudioFilePrompt") $pdQueue.("$pdPrefix${pdKind}AudioFilePromptFileName"))
                    if ($pdText -or $pdAudio) { $pdPrompts[$pdKind] = [ordered]@{ text = $pdText; audioFile = $pdAudio } }
                }
                [ordered]@{
                    threshold = $pdQueue.("${pdPrefix}Threshold")
                    action = [string]$pdQueue.("${pdPrefix}Action")
                    target = (& $pdQueueTarget $pdQueue.("${pdPrefix}ActionTarget") $pdQueue.("${pdPrefix}ActionTargetId") $pdQueue.("${pdPrefix}ActionTargetType"))
                    callPriority = [int]$pdQueue.("${pdPrefix}ActionCallPriority")
                    enableSharedVoicemailTranscription = $pdQueue.("Enable${pdPrefix}SharedVoicemailTranscription")
                    suppressSharedVoicemailSystemPrompt = $pdQueue.("Enable${pdPrefix}SharedVoicemailSystemPromptSuppression")
                    prompts = $pdPrompts
                }
            }

            # Teams returns at most 100 call queues for one call. A page that brings nothing new ends the read.
            $pdQueueIds = @()
            $pdSeen = @{}
            $pdSkip = 0
            do {
                $pdPage = @(Get-CsCallQueue -First 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.Identity })
                $pdNew = 0
                foreach ($pdFound in $pdPage) {
                    $pdKey = [string]$pdFound.Identity
                    if (-not $pdSeen.ContainsKey($pdKey)) { $pdSeen[$pdKey] = $true; $pdQueueIds += @($pdKey); $pdNew++ }
                }
                # A cmdlet that ignores -Skip returns the same page again: the list cannot be read completely.
                if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                $pdSkip += 100
            } while ($pdPage.Count -eq 100)

            foreach ($pdQueueId in $pdQueueIds) {
                # One call queue by its ID carries every setting; a list can leave content out.
                $pdQ = Get-CsCallQueue -Identity $pdQueueId -ErrorAction Stop
                if (-not $pdQ) { throw "The call queue $pdQueueId could not be read." }
                $pdItems += @([ordered]@{
                    id = [string]$pdQ.Identity
                    name = [string]$pdQ.Name
                    description = [string]$pdQ.Description
                    routingMethod = [string]$pdQ.RoutingMethod
                    agentAlertTime = $pdQ.AgentAlertTime
                    allowOptOut = [bool]$pdQ.AllowOptOut
                    conferenceMode = [bool]$pdQ.ConferenceMode
                    presenceBasedRouting = [bool]$pdQ.PresenceBasedRouting
                    languageId = [string]$pdQ.LanguageId
                    distributionLists = @(@($pdQ.DistributionLists) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    users = @(@($pdQ.Users) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    agents = @(@($pdQ.Agents) | Where-Object { $_ } | ForEach-Object { [ordered]@{ objectId = [string]$_.ObjectId; optIn = $_.OptIn } })
                    channelId = [string]$pdQ.ChannelId
                    channelUserObjectId = [string]$pdQ.ChannelUserObjectId
                    welcomeTextToSpeechPrompt = [string]$pdQ.WelcomeTextToSpeechPrompt
                    welcomeMusic = (& $pdAudioOf $pdQ.WelcomeMusicResourceId $pdQ.WelcomeMusicFileName)
                    useDefaultMusicOnHold = [bool]$pdQ.UseDefaultMusicOnHold
                    musicOnHold = (& $pdAudioOf $pdQ.MusicOnHoldResourceId $pdQ.MusicOnHoldFileName)
                    overflow = (& $pdExitOf $pdQ 'Overflow')
                    timeout = (& $pdExitOf $pdQ 'Timeout')
                    noAgent = (& $pdExitOf $pdQ 'NoAgent')
                    noAgentApplyTo = [string]$pdQ.NoAgentApplyTo
                    oboResourceAccountIds = @(@($pdQ.OboResourceAccountIds) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    resourceAccountIds = @(@($pdQ.ApplicationInstances) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    authorizedUsers = @(@($pdQ.AuthorizedUsers) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    hideAuthorizedUsers = @(@($pdQ.HideAuthorizedUsers) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    callback = [ordered]@{
                        enabled = [bool]$pdQ.IsCallbackEnabled
                        requestDtmf = [string]$pdQ.CallbackRequestDtmf
                        waitTimeBeforeOfferingInSecond = $pdQ.WaitTimeBeforeOfferingCallbackInSecond
                        callsInQueueBeforeOffering = $pdQ.NumberOfCallsInQueueBeforeOfferingCallback
                        callToAgentRatioThresholdBeforeOffering = $pdQ.CallToAgentRatioThresholdBeforeOfferingCallback
                        offerText = [string]$pdQ.CallbackOfferTextToSpeechPrompt
                        offerAudio = (& $pdAudioOf $pdQ.CallbackOfferAudioFilePromptResourceId $pdQ.CallbackOfferAudioFilePromptFileName)
                        emailNotificationTarget = (& $pdQueueTarget $pdQ.CallbackEmailNotificationTarget $pdQ.CallbackEmailNotificationTargetId $pdQ.CallbackEmailNotificationTargetType)
                    }
                    serviceLevelThresholdResponseTimeInSecond = $pdQ.ServiceLevelThresholdResponseTimeInSecond
                    otherSettings = (& $pdOtherOf $pdQ @('ShiftsTeamId', 'ShiftsSchedulingGroupId', 'ComplianceRecordingForCallQueueTemplateId', 'TextAnnouncementForCR', 'CustomAudioFileAnnouncementForCR', 'TextAnnouncementForCRFailure', 'CustomAudioFileAnnouncementForCRFailure', 'SharedCallQueueHistoryTemplateId', 'AutoRecordingTemplateId', 'SharedVoicemailTriageSettingsTemplateId'))
                })
            }
        """;

    private const string SchedulesBody = """
            $pdDays = [ordered]@{ Monday = 'MondayHours'; Tuesday = 'TuesdayHours'; Wednesday = 'WednesdayHours'; Thursday = 'ThursdayHours'; Friday = 'FridayHours'; Saturday = 'SaturdayHours'; Sunday = 'SundayHours' }
            $pdTimeOf = {
                param($pdTime, $pdIsEnd)
                $pdSpan = [TimeSpan]$pdTime
                if ($pdIsEnd -and $pdSpan.TotalHours -ge 24) { '24:00' } else { '{0:00}:{1:00}' -f $pdSpan.Hours, $pdSpan.Minutes }
            }
            $pdDateOf = {
                param($pdDate)
                if ($null -eq $pdDate) { return $null }
                ([datetime]$pdDate).ToString('yyyy-MM-ddTHH:mm:ss')
            }
            foreach ($pdSchedule in @(Get-CsOnlineSchedule -ErrorAction Stop)) {
                if (-not $pdSchedule) { continue }
                $pdWeekly = [ordered]@{}
                $pdComplement = $null
                $pdRecurrence = $null
                if ($pdSchedule.WeeklyRecurrentSchedule) {
                    foreach ($pdDay in $pdDays.Keys) {
                        $pdWeekly[$pdDay] = @(@($pdSchedule.WeeklyRecurrentSchedule.($pdDays[$pdDay])) | Where-Object { $_ } | ForEach-Object {
                            [ordered]@{ start = (& $pdTimeOf $_.Start $false); end = (& $pdTimeOf $_.End $true) }
                        })
                    }
                    $pdComplement = $pdSchedule.WeeklyRecurrentSchedule.ComplementEnabled
                    $pdRange = $pdSchedule.WeeklyRecurrentSchedule.RecurrenceRange
                    if ($pdRange) {
                        $pdRecurrence = [ordered]@{
                            type = [string]$pdRange.Type
                            start = (& $pdDateOf $pdRange.StartDateTime)
                            end = (& $pdDateOf $pdRange.EndDateTime)
                            numberOfOccurrences = $pdRange.NumberOfOccurrences
                        }
                    }
                }
                $pdDates = @()
                if ($pdSchedule.FixedSchedule) {
                    foreach ($pdDateRange in @($pdSchedule.FixedSchedule.DateTimeRanges)) {
                        if ($pdDateRange) { $pdDates += @([ordered]@{ start = (& $pdDateOf $pdDateRange.Start); end = (& $pdDateOf $pdDateRange.End) }) }
                    }
                }
                $pdItems += @([ordered]@{
                    id = [string]$pdSchedule.Id
                    name = [string]$pdSchedule.Name
                    type = [string]$pdSchedule.Type
                    weeklyHours = $pdWeekly
                    complementEnabled = $pdComplement
                    recurrenceRange = $pdRecurrence
                    dateRanges = @($pdDates)
                    usedBy = @(@($pdSchedule.AssociatedConfigurationIds) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                })
            }
        """;

    private const string ResourceAccountsBody = """
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdAssociated = @(@($pdRequest.associated) | Where-Object { $_ } | ForEach-Object { [string]$_ })

            # A page that brings nothing new ends the read.
            $pdAccounts = @()
            $pdSeen = @{}
            $pdSkip = 0
            do {
                $pdPage = @(Get-CsOnlineApplicationInstance -ResultSize 100 -Skip $pdSkip -ErrorAction Stop | Where-Object { $_ -and $_.ObjectId })
                $pdNew = 0
                foreach ($pdFound in $pdPage) {
                    $pdKey = [string]$pdFound.ObjectId
                    if (-not $pdSeen.ContainsKey($pdKey)) { $pdSeen[$pdKey] = $true; $pdAccounts += @($pdFound); $pdNew++ }
                }
                # A cmdlet that ignores -Skip returns the same page again: the list cannot be read completely.
                if ($pdPage.Count -eq 100 -and $pdNew -eq 0) { throw 'Teams returned the same page of results again. The list cannot be read completely.' }
                $pdSkip += 100
            } while ($pdPage.Count -eq 100)

            foreach ($pdAccount in $pdAccounts) {
                $pdAccountId = [string]$pdAccount.ObjectId
                $pdPriority = $null
                if ($pdAssociated -contains $pdAccountId) {
                    $pdLink = Get-CsOnlineApplicationInstanceAssociation -Identity $pdAccountId -ErrorAction Stop
                    if ($pdLink) { $pdPriority = [int]$pdLink.CallPriority }
                }
                $pdNumber = ([string]$pdAccount.PhoneNumber) -replace '^tel:', ''
                $pdNumberType = ''
                if ($pdNumber) {
                    $pdAssignment = @(Get-CsPhoneNumberAssignment -AssignedPstnTargetId $pdAccountId -ErrorAction Stop) | Where-Object { $_ } | Select-Object -First 1
                    if ($pdAssignment) { $pdNumberType = [string]$pdAssignment.NumberType }
                }
                $pdItems += @([ordered]@{
                    id = $pdAccountId
                    userPrincipalName = [string]$pdAccount.UserPrincipalName
                    displayName = [string]$pdAccount.DisplayName
                    applicationId = [string]$pdAccount.ApplicationId
                    phoneNumber = $pdNumber
                    phoneNumberType = $pdNumberType
                    callPriority = $pdPriority
                })
            }
        """;

    private const string DirectoryTemplate = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdContext = Get-MgContext -ErrorAction Stop
            $pdTenantId = if ($pdContext) { [string]$pdContext.TenantId } else { '' }
            if (-not $pdTenantId) { throw 'The tenant of the Microsoft Graph connection could not be read.' }
            # An object that no longer exists is named in the package; every other failure (throttling, no permission) stops the read.
            $pdGone = 'does not exist|ResourceNotFound'

            $pdUserRows = @()
            foreach ($pdUserId in @(@($pdRequest.users) | Where-Object { $_ })) {
                try {
                    $pdUser = Get-MgUser -UserId ([string]$pdUserId) -Property 'Id,UserPrincipalName,DisplayName,Mail,AccountEnabled' -ErrorAction Stop
                    $pdUserRows += @([ordered]@{
                        id = [string]$pdUserId
                        found = $true
                        error = ''
                        userPrincipalName = [string]$pdUser.UserPrincipalName
                        displayName = [string]$pdUser.DisplayName
                        mail = [string]$pdUser.Mail
                        accountEnabled = $pdUser.AccountEnabled
                    })
                }
                catch {
                    if ("$_" -notmatch $pdGone) { throw }
                    $pdUserRows += @([ordered]@{
                        id = [string]$pdUserId
                        found = $false
                        error = ''
                        userPrincipalName = ''
                        displayName = ''
                        mail = ''
                        accountEnabled = $null
                    })
                }
            }

            $pdGroupRows = @()
            foreach ($pdGroupId in @(@($pdRequest.groups) | Where-Object { $_ })) {
                $pdGroup = $null
                $pdGroupError = ''
                try {
                    $pdGroup = Get-MgGroup -GroupId ([string]$pdGroupId) -Property 'Id,DisplayName,Mail,MailNickname,Description,Visibility,GroupTypes,MailEnabled,SecurityEnabled' -ErrorAction Stop
                }
                catch {
                    if ("$_" -notmatch $pdGone) { throw }
                }
                $pdMembers = @()
                $pdMembersError = ''
                # An "if" used as a value turns a list with one entry into that entry: the list is built first.
                $pdGroupTypes = @()
                if ($pdGroup) {
                    $pdGroupTypes = @(@($pdGroup.GroupTypes) | Where-Object { $_ } | ForEach-Object { [string]$_ })
                    try {
                        foreach ($pdMember in @(Get-MgGroupMember -GroupId ([string]$pdGroupId) -All -ErrorAction Stop)) {
                            if (-not $pdMember) { continue }
                            $pdMore = $pdMember.AdditionalProperties
                            $pdMembers += @([ordered]@{
                                id = [string]$pdMember.Id
                                type = if ($pdMore) { [string]$pdMore['@odata.type'] } else { '' }
                                userPrincipalName = if ($pdMore) { [string]$pdMore['userPrincipalName'] } else { '' }
                                displayName = if ($pdMore) { [string]$pdMore['displayName'] } else { '' }
                                mail = if ($pdMore) { [string]$pdMore['mail'] } else { '' }
                            })
                        }
                    }
                    catch {
                        $pdMembers = @()
                        $pdMembersError = "$_"
                    }
                }
                $pdGroupRows += @([ordered]@{
                    id = [string]$pdGroupId
                    found = [bool]$pdGroup
                    error = $pdGroupError
                    displayName = if ($pdGroup) { [string]$pdGroup.DisplayName } else { '' }
                    mail = if ($pdGroup) { [string]$pdGroup.Mail } else { '' }
                    mailNickname = if ($pdGroup) { [string]$pdGroup.MailNickname } else { '' }
                    description = if ($pdGroup) { [string]$pdGroup.Description } else { '' }
                    visibility = if ($pdGroup) { [string]$pdGroup.Visibility } else { '' }
                    groupTypes = @($pdGroupTypes)
                    mailEnabled = if ($pdGroup) { [bool]$pdGroup.MailEnabled } else { $false }
                    securityEnabled = if ($pdGroup) { [bool]$pdGroup.SecurityEnabled } else { $false }
                    members = @($pdMembers)
                    membersError = $pdMembersError
                })
            }

            $pdAccountRows = @()
            foreach ($pdAccountId in @(@($pdRequest.accounts) | Where-Object { $_ })) {
                try {
                    $pdAccount = Get-MgUser -UserId ([string]$pdAccountId) -Property 'Id,UsageLocation,AssignedLicenses' -ErrorAction Stop
                    $pdAccountRows += @([ordered]@{
                        id = [string]$pdAccountId
                        found = $true
                        error = ''
                        usageLocation = [string]$pdAccount.UsageLocation
                        skuIds = @(@($pdAccount.AssignedLicenses) | Where-Object { $_ -and $_.SkuId } | ForEach-Object { [string]$_.SkuId })
                    })
                }
                catch {
                    if ("$_" -notmatch $pdGone) { throw }
                    $pdAccountRows += @([ordered]@{
                        id = [string]$pdAccountId
                        found = $false
                        error = ''
                        usageLocation = ''
                        skuIds = @()
                    })
                }
            }

            # The names of the licenses are a help for the reader; without them the IDs are still there.
            $pdSkuRows = @()
            try {
                $pdSkuRows = @(Get-MgSubscribedSku -All -ErrorAction Stop | Where-Object { $_ } | ForEach-Object {
                    [ordered]@{ skuId = [string]$_.SkuId; skuPartNumber = [string]$_.SkuPartNumber }
                })
            }
            catch { $pdSkuRows = @() }

            $pdDocument = [ordered]@{
                tenantId = $pdTenantId
                users = @($pdUserRows)
                groups = @($pdGroupRows)
                accounts = @($pdAccountRows)
                skus = @($pdSkuRows)
            }
            Write-Host ("PDMIGRATE_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 12 -Compress))
            Write-Host "SUCCESS: Users and groups read for the migration package"
        }
        catch {
            Write-Host "ERROR: Failed to read the users and groups for the migration package: $_"
        }
        """;

    private const string AudioTemplate = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdTenant = Get-CsTenant -ErrorAction Stop
            $pdTenantId = if ($pdTenant) { [string]$pdTenant.TenantId } else { '' }
            if (-not $pdTenantId) { throw 'The tenant of the Microsoft Teams connection could not be read.' }
            $pdRows = @()
            foreach ($pdFile in @(@($pdRequest.files) | Where-Object { $_ })) {
                try {
                    $pdBytes = [byte[]]@(Export-CsOnlineAudioFile -ApplicationId ([string]$pdFile.application) -Identity ([string]$pdFile.id) -ErrorAction Stop)
                    if ($pdBytes.Length -eq 0) { throw 'Teams returned no content.' }
                    [System.IO.File]::WriteAllBytes([string]$pdFile.path, $pdBytes)
                    $pdRows += @([ordered]@{ id = [string]$pdFile.id; application = [string]$pdFile.application; ok = $true; sizeBytes = [long]$pdBytes.Length; error = '' })
                }
                catch {
                    $pdRows += @([ordered]@{ id = [string]$pdFile.id; application = [string]$pdFile.application; ok = $false; sizeBytes = 0; error = "$_" })
                }
            }
            $pdDocument = [ordered]@{ tenantId = $pdTenantId; files = @($pdRows) }
            Write-Host ("PDMIGRATE_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Audio files downloaded for the migration package"
        }
        catch {
            Write-Host "ERROR: Failed to download the audio files for the migration package: $_"
        }
        """;
}
