using PhoneDesk.Portability;
using PhoneDesk.Services.Interfaces;

namespace PhoneDesk.Services;

public sealed class TenantDocumentationSnapshotParser : ITenantDocumentationSnapshotParser
{
    public TenantDocumentationSnapshot Parse(TenantDocumentationRawData rawData)
    {
        ArgumentNullException.ThrowIfNull(rawData);

        RequireMarkers(rawData.ResourceAccounts,
            "DOCDATA_RA_START", "DOCDATA_RA_END", "DOCDATA_ASSOC_START", "DOCDATA_ASSOC_END");
        RequireMarkers(rawData.AutoAttendants, "DOCDATA_AA_START", "DOCDATA_AA_END");
        RequireMarkers(rawData.CallQueues, "DOCDATA_CQ_START", "DOCDATA_CQ_END");
        RequireMarkers(rawData.Schedules, "DOCDATA_SCHED_START", "DOCDATA_SCHED_END");
        RequireMarkers(rawData.PhoneNumbers, "DOCDATA_PHONE_START", "DOCDATA_PHONE_END");
        RequireMarkers(rawData.VoiceUsers, "DOCDATA_USER_START", "DOCDATA_USER_END");

        var tenant = ParseTenant(rawData.Tenant);
        var associations = ParseWithOccurrences(
            rawData.ResourceAccounts, "DOCDATA_ASSOC:", 4, NameFirst(4),
            (parts, occurrence) => new AssociationRow(parts[1], parts[2], parts[3], occurrence));
        var resourceAccounts = ParseRows(rawData.ResourceAccounts, "DOCDATA_RA:", 5, NameFirst(5))
            .Select(parts => new ResourceAccountInventorySnapshot(
                parts[0], parts[1], parts[2], parts[3], parts[4],
                associations
                    .Where(item => string.Equals(item.ResourceAccountId, parts[2], StringComparison.Ordinal))
                    .Select(item => new ResourceAccountAssociationSnapshot(
                        item.ConfigurationId, item.ConfigurationType, item.Occurrence))
                    .ToArray()))
            .ToArray();
        EnsureParents(
            associations.Select(item => item.ResourceAccountId),
            resourceAccounts.Select(item => item.ObjectId),
            "resource-account association");

        var autoAttendants = ParseRows(rawData.AutoAttendants, "DOCDATA_AA:", 6, SplitAutoAttendantRow)
            .Select(parts => new AutoAttendantInventorySnapshot(
                parts[0], parts[1], parts[2], parts[3], parts[4], parts[5]))
            .ToArray();
        string? ResolveAutoAttendant(string name) => ResolveParentIdentity(
            name, autoAttendants, item => item.Name, item => item.Identity);
        var parentNames = autoAttendants.Select(item => item.Name).ToArray();
        var callFlows = ParseWithOccurrences(
            rawData.AutoAttendants, "DOCDATA_AA_CF:", 3, payload => SplitCallFlowRow(payload, parentNames),
            (parts, occurrence) => new AutoAttendantCallFlowSnapshot(
                parts[0], ResolveAutoAttendant(parts[0]), parts[1], parts[2], occurrence));
        var knownCallFlows = callFlows.Select(item => (item.AutoAttendantName, item.FlowName)).ToArray();
        var menuOptions = ParseWithOccurrences(
            rawData.AutoAttendants, "DOCDATA_AA_MENU:", 5, payload => SplitMenuOptionRow(payload, parentNames, knownCallFlows),
            (parts, occurrence) => new AutoAttendantMenuOptionSnapshot(
                parts[0], ResolveAutoAttendant(parts[0]), parts[1], parts[2], parts[3], parts[4], occurrence));
        var scheduleAssociations = ParseWithOccurrences(
            rawData.AutoAttendants, "DOCDATA_AA_CHA:", 4, NameFirst(4),
            (parts, occurrence) => new AutoAttendantScheduleAssociationSnapshot(
                parts[0], ResolveAutoAttendant(parts[0]), parts[1], parts[2], parts[3], occurrence));
        var operators = ParseWithOccurrences(
            rawData.AutoAttendants, "DOCDATA_AA_OP:", 3, NameFirst(3),
            (parts, occurrence) => new AutoAttendantOperatorSnapshot(
                parts[0], ResolveAutoAttendant(parts[0]), parts[1], parts[2], occurrence));
        var autoAttendantNames = autoAttendants.Select(item => item.Name).ToArray();
        EnsureParents(menuOptions.Select(item => item.AutoAttendantName), autoAttendantNames, "auto-attendant menu option");
        EnsureParents(callFlows.Select(item => item.AutoAttendantName), autoAttendantNames, "auto-attendant call flow");
        EnsureParents(scheduleAssociations.Select(item => item.AutoAttendantName), autoAttendantNames, "auto-attendant schedule association");
        EnsureParents(operators.Select(item => item.AutoAttendantName), autoAttendantNames, "auto-attendant operator");

        var callQueues = ParseRows(rawData.CallQueues, "DOCDATA_CQ:", 10, NameFirst(10))
            .Select(parts => new CallQueueInventorySnapshot(
                parts[0], parts[1], parts[2], parts[3], parts[4], ParseCount(parts[5], "call-queue agent"),
                parts[6], parts[7], parts[8], parts[9]))
            .ToArray();
        string? ResolveCallQueue(string name) => ResolveParentIdentity(
            name, callQueues, item => item.Name, item => item.Identity);
        var agents = ParseWithOccurrences(
            rawData.CallQueues, "DOCDATA_CQ_AGENT:", 3, SplitAgentRow,
            (parts, occurrence) => new CallQueueAgentSnapshot(
                parts[0], ResolveCallQueue(parts[0]), parts[1], parts[2],
                parts.Length >= 4 ? parts[3] : parts[1],
                parts.Length >= 5 ? parts[4] : string.Empty,
                occurrence));
        var distributionLists = ParseWithOccurrences(
            rawData.CallQueues, "DOCDATA_CQ_DL:", 2, NameFirst(2),
            (parts, occurrence) => new CallQueueDistributionListSnapshot(
                parts[0], ResolveCallQueue(parts[0]), parts[1], occurrence));
        var overflows = ParseWithOccurrences(
            rawData.CallQueues, "DOCDATA_CQ_OVERFLOW:", 4, NameFirst(4),
            (parts, occurrence) => new QueueThresholdActionSnapshot(
                parts[0], ResolveCallQueue(parts[0]), "overflow", parts[1], parts[2], parts[3], occurrence));
        var timeouts = ParseWithOccurrences(
            rawData.CallQueues, "DOCDATA_CQ_TIMEOUT:", 4, NameFirst(4),
            (parts, occurrence) => new QueueThresholdActionSnapshot(
                parts[0], ResolveCallQueue(parts[0]), "timeout", parts[1], parts[2], parts[3], occurrence));
        var callQueueNames = callQueues.Select(item => item.Name).ToArray();
        EnsureParents(agents.Select(item => item.CallQueueName), callQueueNames, "call-queue agent");
        EnsureParents(distributionLists.Select(item => item.CallQueueName), callQueueNames, "call-queue distribution list");
        EnsureParents(overflows.Select(item => item.CallQueueName), callQueueNames, "call-queue overflow action");
        EnsureParents(timeouts.Select(item => item.CallQueueName), callQueueNames, "call-queue timeout action");

        var schedules = ParseRows(rawData.Schedules, "DOCDATA_SCHED:", 4, NameFirst(4))
            .Select(parts => new ScheduleInventorySnapshot(
                parts[0], parts[1], parts[2], ParseCount(parts[3], "schedule date-range")))
            .ToArray();
        string? ResolveSchedule(string name) => ResolveParentIdentity(
            name, schedules, item => item.Name, item => item.Id);
        var dateRanges = ParseWithOccurrences(
            rawData.Schedules, "DOCDATA_SCHED_DR:", 3, NameFirst(3),
            (parts, occurrence) => new ScheduleDateRangeSnapshot(
                parts[0], ResolveSchedule(parts[0]), parts[1], parts[2], occurrence));
        var weeklyRanges = ParseWithOccurrences(
            rawData.Schedules, "DOCDATA_SCHED_WK:", 4, NameFirst(4),
            (parts, occurrence) => new ScheduleWeeklyRangeSnapshot(
                parts[0], ResolveSchedule(parts[0]), parts[1], parts[2], parts[3], occurrence));
        var scheduleNames = schedules.Select(item => item.Name).ToArray();
        EnsureParents(dateRanges.Select(item => item.ScheduleName), scheduleNames, "schedule date range");
        EnsureParents(weeklyRanges.Select(item => item.ScheduleName), scheduleNames, "schedule weekly range");

        var phoneNumbers = ParseRows(rawData.PhoneNumbers, "DOCDATA_PHONE:", 7)
            .Select(parts => new PhoneNumberInventorySnapshot(
                parts[0], parts[1], parts[2], parts[3], parts[4], parts[5], parts[6]))
            .ToArray();
        var voiceUsers = ParseRows(rawData.VoiceUsers, "DOCDATA_USER:", 6, NameFirst(6))
            .Select(parts => new VoiceUserInventorySnapshot(
                parts[0], parts[1], parts[2], parts[3], parts[4], parts[5]))
            .ToArray();

        return new TenantDocumentationSnapshot(
            tenant,
            resourceAccounts,
            autoAttendants,
            menuOptions,
            callFlows,
            scheduleAssociations,
            operators,
            callQueues,
            agents,
            distributionLists,
            overflows.Concat(timeouts).ToArray(),
            schedules,
            dateRanges,
            weeklyRanges,
            phoneNumbers,
            voiceUsers);
    }

    private static TenantInformationSnapshot ParseTenant(string raw)
    {
        var rows = ParseRows(raw, "DOCDATA_TENANT:", 4, NameFirst(4));
        if (rows.Count != 1)
        {
            throw new InvalidDataException("Tenant snapshot data must contain exactly one tenant record.");
        }
        var parts = rows[0];
        return new TenantInformationSnapshot(parts[0], parts[1], parts[2], parts[3]);
    }

    private static IReadOnlyList<T> ParseWithOccurrences<T>(
        string raw,
        string prefix,
        int minimumFields,
        Func<string[], int, T> create)
        => ParseWithOccurrences(raw, prefix, minimumFields, null, create);

    private static IReadOnlyList<T> ParseWithOccurrences<T>(
        string raw,
        string prefix,
        int minimumFields,
        Func<string, string[]>? split,
        Func<string[], int, T> create)
    {
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var results = new List<T>();
        foreach (var parts in ParseRows(raw, prefix, minimumFields, split)
                     .OrderBy(row => string.Join('\u001f', row), StringComparer.Ordinal))
        {
            var baseIdentity = JoinKey(parts);
            occurrences.TryGetValue(baseIdentity, out var occurrence);
            results.Add(create(parts, occurrence));
            occurrences[baseIdentity] = occurrence + 1;
        }
        return results;
    }

    private static Func<string, string[]> NameFirst(int fieldCount) => payload => SplitNameFirst(payload, fieldCount);

    /// <summary>
    /// Splits a row whose first field is a name and whose other fields cannot hold a '|' (sign-in
    /// names, IDs, numbers, policy names, kinds, dates). The script writes <paramref name="fieldCount"/>
    /// fields; a row with more has a '|' in the name, such as "Anna Muster | Contoso", and it stays
    /// in the name instead of moving every other field one place. Fields are trimmed.
    /// </summary>
    public static string[] SplitNameFirst(string payload, int fieldCount)
    {
        var fields = (payload ?? string.Empty).Split('|');
        if (fields.Length > fieldCount)
        {
            var extra = fields.Length - fieldCount;
            fields = new[] { string.Join('|', fields[..(extra + 1)]) }.Concat(fields[(extra + 1)..]).ToArray();
        }

        return fields.Select(value => value.Trim()).ToArray();
    }

    /// <summary>
    /// Splits a call-queue agent row, "queue name|agent object ID|opt-in|agent name|agent sign-in
    /// name". Both names can hold a '|': the object ID followed by True or False marks where the
    /// queue name ends, and the sign-in name is the last field. A row of the older three- or
    /// four-field form, or one without such a mark, is split at every '|'.
    /// </summary>
    public static string[] SplitAgentRow(string payload)
    {
        var raw = (payload ?? string.Empty).Split('|');
        var fields = raw.Select(value => value.Trim()).ToArray();
        if (fields.Length <= 5)
        {
            return fields;
        }

        for (var index = 1; index + 2 < fields.Length - 1; index++)
        {
            if (Guid.TryParse(fields[index], out _) && bool.TryParse(fields[index + 1], out _))
            {
                return new[]
                {
                    string.Join('|', raw[..index]).Trim(),
                    fields[index],
                    fields[index + 1],
                    string.Join('|', raw[(index + 2)..^1]).Trim(),
                    fields[^1]
                };
            }
        }

        return fields;
    }

    /// <summary>
    /// Splits an auto attendant row, "name|identity|language|time zone|voice|default call flow
    /// name". Both names can hold a '|': the identity is a GUID, so the first GUID field marks where
    /// the name ends, and the call flow name is everything after the voice. A row without a GUID is
    /// split as a row whose name is the only field that can hold a '|'.
    /// </summary>
    public static string[] SplitAutoAttendantRow(string payload)
    {
        var raw = (payload ?? string.Empty).Split('|');
        if (raw.Length <= 6)
        {
            return raw.Select(value => value.Trim()).ToArray();
        }

        for (var index = 1; index + 4 < raw.Length; index++)
        {
            if (Guid.TryParse(raw[index].Trim(), out _))
            {
                return new[]
                {
                    string.Join('|', raw[..index]).Trim(),
                    raw[index].Trim(),
                    raw[index + 1].Trim(),
                    raw[index + 2].Trim(),
                    raw[index + 3].Trim(),
                    string.Join('|', raw[(index + 4)..]).Trim()
                };
            }
        }

        return SplitNameFirst(payload ?? string.Empty, 6);
    }

    /// <summary>
    /// Splits a menu option row, "auto attendant name|call flow name|key|action|target". The two
    /// names can hold a '|', and the last three fields cannot, so the call flow name is what lies
    /// between. The auto attendant name is a name of <paramref name="autoAttendantNames"/> the row
    /// starts with: the longest one whose call flow is "DefaultCallFlow" or one of
    /// <paramref name="knownCallFlows"/> (the call flow rows read before), otherwise the longest.
    /// </summary>
    public static string[] SplitMenuOptionRow(
        string payload, IReadOnlyCollection<string> autoAttendantNames,
        IReadOnlyCollection<(string AutoAttendant, string CallFlow)>? knownCallFlows = null)
    {
        var raw = (payload ?? string.Empty).Split('|');
        if (raw.Length <= 5)
        {
            return raw.Select(value => value.Trim()).ToArray();
        }

        var candidates = ParentCandidates(raw, autoAttendantNames, raw.Length - 4);
        var parent = candidates.FirstOrDefault(count =>
        {
            var name = string.Join('|', raw[..count]).Trim();
            var flow = string.Join('|', raw[count..^3]).Trim();
            return string.Equals(flow, "DefaultCallFlow", StringComparison.Ordinal) ||
                (knownCallFlows?.Any(item =>
                    string.Equals(item.AutoAttendant, name, StringComparison.Ordinal) &&
                    string.Equals(item.CallFlow, flow, StringComparison.Ordinal)) ?? false);
        });
        if (parent == 0)
        {
            parent = candidates[0];
        }

        return new[]
        {
            string.Join('|', raw[..parent]).Trim(),
            string.Join('|', raw[parent..^3]).Trim(),
            raw[^3].Trim(),
            raw[^2].Trim(),
            raw[^1].Trim()
        };
    }

    /// <summary>
    /// Splits a call flow row, "auto attendant name|call flow name|menu name". All three can hold a
    /// '|'. The auto attendant name is a name of <paramref name="autoAttendantNames"/> the row starts
    /// with: the longest one after which a call flow and menu of the same name follow (as PhoneDesk
    /// names them), otherwise the longest. Of the rest, a call flow and menu of the same name are
    /// split in the middle; otherwise the menu name is the last field.
    /// </summary>
    public static string[] SplitCallFlowRow(string payload, IReadOnlyCollection<string> autoAttendantNames)
    {
        var raw = (payload ?? string.Empty).Split('|');
        if (raw.Length <= 3)
        {
            return raw.Select(value => value.Trim()).ToArray();
        }

        var candidates = ParentCandidates(raw, autoAttendantNames, raw.Length - 2);
        var parent = candidates.FirstOrDefault(count => EqualHalves(raw[count..]) > 0);
        if (parent == 0)
        {
            parent = candidates[0];
        }

        var rest = raw[parent..];
        var half = EqualHalves(rest);
        var split = half > 0 ? half : rest.Length - 1;
        return new[]
        {
            string.Join('|', raw[..parent]).Trim(),
            string.Join('|', rest[..split]).Trim(),
            string.Join('|', rest[split..]).Trim()
        };
    }

    /// <summary>The middle of <paramref name="rest"/> when both halves are the same text; zero otherwise.</summary>
    private static int EqualHalves(string[] rest)
    {
        if (rest.Length % 2 != 0)
        {
            return 0;
        }

        var half = rest.Length / 2;
        return string.Equals(string.Join('|', rest[..half]).Trim(), string.Join('|', rest[half..]).Trim(), StringComparison.Ordinal)
            ? half
            : 0;
    }

    /// <summary>
    /// The numbers of leading segments that form one of <paramref name="names"/>, at most
    /// <paramref name="maximum"/>, longest first; only one when none matches.
    /// </summary>
    private static IReadOnlyList<int> ParentCandidates(string[] raw, IReadOnlyCollection<string> names, int maximum)
    {
        var counts = new List<int>();
        for (var count = Math.Min(maximum, raw.Length); count > 1; count--)
        {
            var candidate = string.Join('|', raw[..count]).Trim();
            if (names.Contains(candidate, StringComparer.Ordinal))
            {
                counts.Add(count);
            }
        }

        counts.Add(1);
        return counts;
    }

    private static IReadOnlyList<string[]> ParseRows(string raw, string prefix, int minimumFields, Func<string, string[]>? split = null)
    {
        var rows = new List<string[]>();
        foreach (var line in Lines(raw))
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }
            var payload = line[prefix.Length..];
            var parts = split is null ? payload.Split('|').Select(value => value.Trim()).ToArray() : split(payload);
            if (parts.Length < minimumFields)
            {
                throw new InvalidDataException($"Malformed {prefix.TrimEnd(':')} snapshot row.");
            }
            rows.Add(parts);
        }
        return rows;
    }

    private static IEnumerable<string> Lines(string raw)
        => (raw ?? string.Empty)
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim());

    private static int ParseCount(string value, string description)
        => int.TryParse(value, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var count) && count >= 0
            ? count
            : throw new InvalidDataException($"Invalid {description} count '{value}'.");

    private static void RequireMarkers(string raw, params string[] markers)
    {
        foreach (var marker in markers)
        {
            if (!(raw ?? string.Empty).Contains(marker, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Tenant snapshot data is missing the {marker} marker.");
            }
        }
    }

    private static void EnsureParents(
        IEnumerable<string> childParentIds,
        IEnumerable<string> parentIds,
        string description)
    {
        var parents = parentIds.ToHashSet(StringComparer.Ordinal);
        var missing = childParentIds.FirstOrDefault(id => !parents.Contains(id));
        if (missing is not null)
        {
            throw new InvalidDataException($"The {description} references unknown parent '{missing}'.");
        }
    }

    private static string? ResolveParentIdentity<T>(
        string parentName,
        IEnumerable<T> parents,
        Func<T, string> getName,
        Func<T, string> getIdentity)
    {
        var identities = parents
            .Where(parent => string.Equals(getName(parent), parentName, StringComparison.Ordinal))
            .Select(getIdentity)
            .Take(2)
            .ToArray();
        return identities.Length == 1 ? identities[0] : null;
    }

    private static string JoinKey(params string[] parts) => string.Join('\u001f', parts);

    private sealed record AssociationRow(
        string ResourceAccountId,
        string ConfigurationId,
        string ConfigurationType,
        int Occurrence);
}
