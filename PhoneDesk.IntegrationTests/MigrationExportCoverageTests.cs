using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using PhoneDesk.IntegrationTests.Mcp;
using PhoneDesk.Operations;

namespace PhoneDesk.IntegrationTests;

/// <summary>
/// The migration export must not lose a setting without saying so. This test takes the objects
/// that <c>Get-CsAutoAttendant</c>, <c>Get-CsCallQueue</c> and <c>Get-CsOnlineSchedule</c> return
/// from the bundled Microsoft Teams module itself, gives the real export scripts an object with
/// every property of these types, and notes which properties the scripts read. Every property is
/// either read or named in <see cref="NotExported"/> with the reason.
/// </summary>
/// <remarks>
/// The test needs the modules of scripts/download-modules in the Modules folder of the repository
/// and is skipped without them. When it fails after a module update, Microsoft Teams got a new
/// setting (or lost one): export it in <see cref="MigrationExport"/>, or add it to the list.
/// The three type names are the ones the module of version 8.1.0 returns; no tenant was read.
/// </remarks>
public sealed class MigrationExportCoverageTests
{
    private const string Prefix = "Microsoft.Rtc.Management.Hosted.";

    /// <summary>
    /// What the export leaves out on purpose, with the reason. A name that starts with "*." is a
    /// property with that name on any of the types.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> NotExported = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["*.IsInvokedByTenantAdmin"] = "A flag of the request, not a setting.",
        ["CallQueue.Models.CallQueue.TenantId"] = "The package names its source tenant once.",
        ["OAA.Models.AutoAttendant.TenantId"] = "The package names its source tenant once.",
        ["OAA.Models.AutoAttendant.Id"] = "The same value as Identity.",
        ["CallQueue.Models.CallQueue.AgentsCapped"] = "State that Teams works out from the groups.",
        ["CallQueue.Models.CallQueue.AgentsInSyncWithDistributionLists"] = "State that Teams works out from the groups.",
        ["CallQueue.Models.CallQueue.DistributionListsLastExpanded"] = "State that Teams works out from the groups.",
        ["CallQueue.Models.CallQueue.Statistics"] = "Run-time state, not a setting.",
        ["CallQueue.Models.CallQueue.StatusRecords"] = "Run-time state, not a setting.",
        ["OAA.Models.AutoAttendant.Status"] = "Run-time state, not a setting.",
        ["CallQueue.Models.CallQueue.OboResourceAccounts"] = "The accounts of OboResourceAccountIds again, with their names.",
        ["CallQueue.Models.CallQueue.MusicOnHoldFileDownloadUri"] = "An address that expires. The file is downloaded by its ID.",
        ["CallQueue.Models.CallQueue.WelcomeMusicFileDownloadUri"] = "An address that expires. The file is downloaded by its ID.",
        ["OAA.Models.AutoAttendant.DialByNameResourceId"] = "An ID that Teams makes for the directory search of this auto attendant.",
        ["OAA.Models.AutoAttendant.Schedules"] = "The schedules are read with Get-CsOnlineSchedule. The links to them are in CallHandlingAssociations.",
        ["Online.Models.AudioFile.ApplicationId"] = "The application comes from the object that uses the file.",
        ["Online.Models.AudioFile.Content"] = "The file is downloaded by its ID with Export-CsOnlineAudioFile.",
        ["Online.Models.AudioFile.DownloadUri"] = "An address that expires. The file is downloaded by its ID.",
        ["Online.Models.AudioFile.IsAudioFileAlreadyUploaded"] = "A flag of an upload request, not a setting.",
        ["Online.Models.AudioFile.MarkedForDeletion"] = "State of the file in the source tenant."
    };

    [Fact]
    public void EverySettingOfTheTeamsObjectsIsExportedOrNamedAsLeftOut()
    {
        var modules = FindBundledModules();
        if (modules is null)
        {
            Assert.Skip("The bundled modules are not downloaded. Run scripts/download-modules first.");
        }

        var context = new AssemblyLoadContext("teams-models", isCollectible: true);
        try
        {
            var folder = Path.Combine(modules, "MicrosoftTeams", "bin");
            context.Resolving += (loader, name) =>
            {
                var candidate = Path.Combine(folder, name.Name + ".dll");
                return File.Exists(candidate) ? loader.LoadFromAssemblyPath(candidate) : null;
            };
            var assembly = context.LoadFromAssemblyPath(Path.Combine(folder, "Microsoft.Teams.ConfigAPI.Cmdlets.private.dll"));
            var graph = new TypeGraph(assembly);
            var standIns = new StringBuilder(Tracking)
                .AppendLine("$global:simAttendant = " + graph.Emit(Prefix + "OAA.Models.AutoAttendant"))
                .AppendLine("$global:simQueue = " + graph.Emit(Prefix + "CallQueue.Models.CallQueue"))
                .AppendLine("$global:simSchedule = " + graph.Emit(Prefix + "Online.Models.Schedule"))
                .ToString();

            var output = McpHolidayCallHandlingTests.RunPowerShell(
                standIns,
                MigrationExport.GetReadAutoAttendantsCommand(),
                MigrationExport.GetReadCallQueuesCommand(),
                MigrationExport.GetReadSchedulesCommand(),
                "Write-Host ('READ=' + (@($global:simRead) -join ','))");

            Assert.DoesNotContain("ERROR:", output);
            Assert.Equal(3, output.Split('\n').Count(line => line.StartsWith("SUCCESS:", StringComparison.Ordinal)));
            var read = output.Split('\n').Single(line => line.StartsWith("READ=", StringComparison.Ordinal))["READ=".Length..]
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .ToHashSet(StringComparer.Ordinal);

            var leftOut = graph.MembersOfTypesReachedBy(read).Where(member => !read.Contains(member)).OrderBy(member => member, StringComparer.Ordinal).ToList();
            static string AnyType(string member) => "*" + member[member.LastIndexOf('.')..];
            var notNamed = leftOut.Where(member => !NotExported.ContainsKey(member) && !NotExported.ContainsKey(AnyType(member))).ToList();
            var noLongerLeftOut = NotExported.Keys
                .Where(name => !leftOut.Any(member => member == name || AnyType(member) == name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            Assert.True(
                notNamed.Count == 0,
                "The export scripts do not read these properties of the Microsoft Teams objects. Export them in MigrationExport, " +
                "or name them in NotExported with the reason: " + string.Join(", ", notNamed));
            Assert.True(
                noLongerLeftOut.Count == 0,
                "NotExported names properties that the export reads now, or that Microsoft Teams no longer has: " + string.Join(", ", noLongerLeftOut));
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>An object whose properties note that they were read, and the stand-ins that return one object of each kind.</summary>
    private const string Tracking = """
        $global:simRead = [System.Collections.Generic.HashSet[string]]::new()
        function New-SimTracked { param([string]$Type, $Values)
            $simObject = New-Object psobject
            foreach ($simName in @($Values.Keys)) {
                $simKey = "$Type.$simName"
                $simValue = $Values[$simName]
                $simGetter = { $null = $global:simRead.Add($simKey); $simValue }.GetNewClosure()
                Add-Member -InputObject $simObject -MemberType ScriptProperty -Name $simName -Value $simGetter
            }
            $simObject
        }
        function Get-CsTenant { [pscustomobject]@{ TenantId = '0a000000-0000-4000-8000-000000000001'; DisplayName = 'Contoso AG'; VerifiedDomains = @() } }
        function Get-CsAutoAttendant { [CmdletBinding()] param($First, $Skip) if ($Skip -gt 0) { return }; $global:simAttendant }
        function Get-CsCallQueue { [CmdletBinding()] param($Identity, $First, $Skip) if ($Skip -gt 0) { return }; $global:simQueue }
        function Get-CsOnlineSchedule { [CmdletBinding()] param() $global:simSchedule }

        """;

    /// <summary>The Modules folder of the repository, found from the test output upwards. A worktree uses the one of its main checkout.</summary>
    private static string? FindBundledModules()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var modules = Path.Combine(directory.FullName, "Modules");
            if (File.Exists(Path.Combine(modules, "MicrosoftTeams", "bin", "Microsoft.Teams.ConfigAPI.Cmdlets.private.dll")))
            {
                return modules;
            }
        }

        return null;
    }

    /// <summary>Walks the model types of the module and writes one object of each as PowerShell text.</summary>
    private sealed class TypeGraph
    {
        private readonly Assembly _assembly;

        // Type key -> its member names; type key -> the members ("Type.Member") that hold an object of it.
        private readonly Dictionary<string, List<string>> _members = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _heldBy = new(StringComparer.Ordinal);
        private readonly HashSet<string> _roots = new(StringComparer.Ordinal);

        public TypeGraph(Assembly assembly) => _assembly = assembly;

        public string Emit(string typeName)
        {
            var type = _assembly.GetType(typeName, throwOnError: false)
                ?? throw new InvalidOperationException("The Microsoft Teams module no longer has the type " + typeName + ".");
            _roots.Add(Key(type));
            return Emit(type, new List<Type>());
        }

        /// <summary>All members of the types whose objects the scripts could reach: a root, or held by a member that was read.</summary>
        public IEnumerable<string> MembersOfTypesReachedBy(IReadOnlySet<string> read)
            => _members
                .Where(entry => _roots.Contains(entry.Key) || (_heldBy.TryGetValue(entry.Key, out var holders) && holders.Any(read.Contains)))
                .SelectMany(entry => entry.Value.Select(member => entry.Key + "." + member));

        private static string Key(Type type) => type.FullName!.StartsWith(Prefix, StringComparison.Ordinal) ? type.FullName[Prefix.Length..] : type.FullName;

        private string Emit(Type type, List<Type> path)
        {
            var key = Key(type);
            var members = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetIndexParameters().Length == 0)
                .Select(property => (property.Name, Type: property.PropertyType))
                .Concat(type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(field => (field.Name, Type: field.FieldType)))
                .OrderBy(member => member.Name, StringComparer.Ordinal)
                .ToList();
            _members[key] = members.Select(member => member.Name).ToList();
            path.Add(type);
            var values = members.Select(member => $"'{member.Name}' = {Value(member.Type, key + "." + member.Name, path)}");
            var text = $"(New-SimTracked '{key}' ([ordered]@{{ {string.Join("; ", values)} }}))";
            path.RemoveAt(path.Count - 1);
            return text;
        }

        private string Value(Type type, string holder, List<Type> path)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsArray)
            {
                var element = type.GetElementType()!;
                return element == typeof(byte) ? "$null" : "@(" + Value(element, holder, path) + ")";
            }

            if (type == typeof(string))
            {
                return "'v'";
            }

            if (type == typeof(Guid))
            {
                return "[guid]'0a000000-0000-4000-8000-0000000000aa'";
            }

            if (type == typeof(bool))
            {
                return "$true";
            }

            if (type.IsPrimitive)
            {
                return "1";
            }

            if (type == typeof(TimeSpan))
            {
                return "[TimeSpan]::FromHours(8)";
            }

            if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
            {
                return "[datetime]'2026-01-01'";
            }

            if (type.IsEnum)
            {
                return "'" + Enum.GetNames(type).First() + "'";
            }

            if (type.IsClass && type.Assembly == _assembly && type.FullName!.StartsWith(Prefix, StringComparison.Ordinal) && !path.Contains(type) && path.Count < 8)
            {
                if (!_heldBy.TryGetValue(Key(type), out var holders))
                {
                    _heldBy[Key(type)] = holders = new HashSet<string>(StringComparer.Ordinal);
                }

                holders.Add(holder);
                return Emit(type, path);
            }

            return "$null";
        }
    }
}
