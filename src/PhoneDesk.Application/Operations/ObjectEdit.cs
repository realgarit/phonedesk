using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PhoneDesk.Operations;

public enum EditObjectKind
{
    CallQueue,
    AutoAttendant
}

public enum EditFieldType
{
    Text,
    Choice,
    Number,
    Bool,
    Hours
}

/// <summary>One setting of a call queue or an auto attendant that can be changed.</summary>
public sealed record EditField(string Key, string Label, EditFieldType Type, string Help)
{
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();

    public int Minimum { get; init; }

    public int Maximum { get; init; }

    /// <summary>The key of the setting that is always sent together with this one (an action and its target).</summary>
    public string? SentWith { get; init; }
}

/// <summary>What an object holds now, read from the tenant.</summary>
public sealed class EditObjectState
{
    public EditObjectKind Kind { get; init; }

    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>The current value of every field that can be changed for this object.</summary>
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

    /// <summary>Fields that cannot be changed for this object, with the reason.</summary>
    public IReadOnlyDictionary<string, string> Locked { get; init; } = new Dictionary<string, string>();

    /// <summary>What an operator must know before they change the object.</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The objects a change reaches beside the object itself: for an auto attendant the schedule of
    /// its opening hours, who else uses that schedule, and its after-hours call flow. A change is
    /// approved for this reach, and it is saved only to these objects.
    /// </summary>
    public IReadOnlyDictionary<string, string> Scope { get; init; } = new Dictionary<string, string>();
}

public sealed record EditChange(string Key, string Label, string Old, string New);

public sealed class EditAssessment
{
    public EditObjectState State { get; init; } = new();

    /// <summary>The settings that differ from the tenant. Only these are sent.</summary>
    public IReadOnlyList<EditChange> Changes { get; init; } = Array.Empty<EditChange>();

    public IReadOnlyList<HolidayBlocker> Blockers { get; init; } = Array.Empty<HolidayBlocker>();

    /// <summary>What does not stop the change but must be told, each with a code a head can show in its own language.</summary>
    public IReadOnlyList<EditWarning> WarningDetails { get; init; } = Array.Empty<EditWarning>();

    public IReadOnlyList<string> Warnings => WarningDetails.Select(warning => warning.Message).ToList();

    public bool CanApply => Blockers.Count == 0 && Changes.Count > 0;
}

/// <summary>A warning of a change: a code (sharedSchedule, phoneNetwork, promptKindAtRun, storedPrompt), the text, and the setting it is about.</summary>
public sealed record EditWarning(string Code, string Message, string Field = "");

public sealed record EditOutcome(string Key, string Label, bool Saved, string Message);

/// <summary>
/// Changes to a call queue or an auto attendant that exists. The flow is the same in both heads:
/// read the object, compare the wanted values with it, send only the settings that differ, one
/// setting at a time, and report each one. The scripts take the object by its ID, and every value
/// travels inside one Base64 text, so a name or a greeting can hold any character.
/// </summary>
public static class ObjectEdit
{
    public const string ReadMarker = "PDEDIT_JSON: ";
    public const string PropertyMarker = "PDEDIT_PROP: ";

    /// <summary>A sign-in name the script resolved, with the object ID Teams stores for it.</summary>
    public const string TargetMarker = "PDEDIT_TARGET: ";

    public const string Disconnect = "Disconnect";
    public const string Transfer = "Transfer";

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static readonly string[] Days = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

    private static readonly IReadOnlyList<EditField> CallQueueFields = new[]
    {
        new EditField("routingMethod", "Routing method", EditFieldType.Choice, "How calls are given to the agents.") { Choices = new[] { "Attendant", "Serial", "RoundRobin", "LongestIdle" } },
        new EditField("agentAlertTime", "Agent alert time (seconds)", EditFieldType.Number, "How long an agent is called before the next one.") { Minimum = 15, Maximum = 180 },
        new EditField("language", "Language", EditFieldType.Text, "Language of the system prompts, for example de-DE."),
        new EditField("greetingText", "Greeting (spoken text)", EditFieldType.Text, "The text callers hear first. Empty for no greeting."),
        new EditField("allowOptOut", "Agents can opt out", EditFieldType.Bool, "Whether an agent can stop taking calls of this queue."),
        new EditField("presenceBasedRouting", "Presence-based routing", EditFieldType.Bool, "Calls go only to agents whose presence is Available."),
        new EditField("conferenceMode", "Conference mode", EditFieldType.Bool, "Connects the caller and the agent faster."),
        new EditField("agentGroups", "Agent groups (IDs)", EditFieldType.Text, "Object IDs of the groups whose members are the agents, separated by commas."),
        new EditField("overflowThreshold", "Overflow threshold (calls)", EditFieldType.Number, "How many calls may wait before the overflow action applies.") { Minimum = 0, Maximum = 200 },
        new EditField("overflowAction", "Overflow action", EditFieldType.Choice, "What happens to a call over the threshold.") { Choices = new[] { "DisconnectWithBusy", "Forward", "Voicemail", "SharedVoicemail" }, SentWith = "overflowTarget" },
        new EditField("overflowPrompt", "Announcement before the overflow action (spoken text)", EditFieldType.Text, "What callers hear before the overflow action. Teams keeps one announcement per action and kind of target; the one shown belongs to the current action. Empty for none.") { SentWith = "overflowAction" },
        new EditField("overflowTarget", "Overflow target", EditFieldType.Text, "Sign-in name or object ID of the account the call goes to, or an external phone number (+41 44 123 45 67) for Forward. A group ID for SharedVoicemail.") { SentWith = "overflowAction" },
        new EditField("timeoutThreshold", "Timeout (seconds)", EditFieldType.Number, "How long a call may wait before the timeout action applies.") { Minimum = 0, Maximum = 2700 },
        new EditField("timeoutAction", "Timeout action", EditFieldType.Choice, "What happens to a call that waited too long.") { Choices = new[] { "Disconnect", "Forward", "Voicemail", "SharedVoicemail" }, SentWith = "timeoutTarget" },
        new EditField("timeoutPrompt", "Announcement before the timeout action (spoken text)", EditFieldType.Text, "What callers hear before the timeout action. Teams keeps one announcement per action and kind of target; the one shown belongs to the current action. Empty for none.") { SentWith = "timeoutAction" },
        new EditField("timeoutTarget", "Timeout target", EditFieldType.Text, "Sign-in name or object ID of the account the call goes to, or an external phone number (+41 44 123 45 67) for Forward. A group ID for SharedVoicemail.") { SentWith = "timeoutAction" }
    };

    private static readonly IReadOnlyList<EditField> AutoAttendantFields = new[]
    {
        new EditField("language", "Language", EditFieldType.Text, "Language of the spoken texts, for example de-DE."),
        new EditField("timeZone", "Time zone", EditFieldType.Text, "The Windows time zone name, for example W. Europe Standard Time."),
        new EditField("greetingText", "Greeting in opening hours (spoken text)", EditFieldType.Text, "The text callers hear in opening hours. Empty for no greeting."),
        new EditField("defaultAction", "Action in opening hours", EditFieldType.Choice, "What happens to a call in opening hours.") { Choices = new[] { Disconnect, Transfer }, SentWith = "defaultTarget" },
        new EditField("defaultTarget", "Target in opening hours", EditFieldType.Text, "Sign-in name or object ID of the account the call goes to (a resource account or a person), or an external phone number (+41 44 123 45 67).") { SentWith = "defaultAction" },
        new EditField("businessHours", "Opening hours", EditFieldType.Hours, "One entry per day, for example: Mon 08:00-12:00,13:00-17:00; Tue 08:00-17:00; Sat closed. Times in steps of 15 minutes."),
        new EditField("afterHoursGreetingText", "Greeting after hours (spoken text)", EditFieldType.Text, "The text callers hear outside opening hours. Empty for no greeting."),
        new EditField("afterHoursAction", "Action after hours", EditFieldType.Choice, "What happens to a call outside opening hours.") { Choices = new[] { Disconnect, Transfer }, SentWith = "afterHoursTarget" },
        new EditField("afterHoursTarget", "Target after hours", EditFieldType.Text, "Sign-in name or object ID of the account the call goes to, or an external phone number (+41 44 123 45 67).") { SentWith = "afterHoursAction" }
    };

    public static IReadOnlyList<EditField> Fields(EditObjectKind kind)
        => kind == EditObjectKind.CallQueue ? CallQueueFields : AutoAttendantFields;

    /// <summary>The read script. The object is given by its ID, or by its exact name when only one object has it.</summary>
    public static string GetReadCommand(EditObjectKind kind, string idOrName)
    {
        var value = (idOrName ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            throw new ArgumentException("Give the name or the ID of the object.");
        }

        var request = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { value, isId = Guid.TryParse(value, out _) })));
        return (kind == EditObjectKind.CallQueue ? ReadCallQueueTemplate : ReadAutoAttendantTemplate)
            .Replace("__REQUEST__", request, StringComparison.Ordinal);
    }

    public static EditObjectState Parse(EditObjectKind kind, string? output)
    {
        var lines = (output ?? string.Empty).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var json = lines.LastOrDefault(line => line.StartsWith(ReadMarker, StringComparison.Ordinal));
        if (json is null)
        {
            var error = lines.FirstOrDefault(line => line.StartsWith("ERROR:", StringComparison.Ordinal));
            throw new InvalidDataException(error is null ? "The object could not be read." : error["ERROR:".Length..].Trim());
        }

        var raw = JsonSerializer.Deserialize<RawState>(json[ReadMarker.Length..], Options) ?? new RawState();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in Fields(kind))
        {
            if (raw.Values.TryGetValue(field.Key, out var value) && !raw.Locked.ContainsKey(field.Key))
            {
                values[field.Key] = Normalize(field, value ?? string.Empty);
            }
        }

        return new EditObjectState
        {
            Kind = kind,
            Id = raw.Id,
            Name = raw.Name,
            Values = values,
            Locked = new Dictionary<string, string>(raw.Locked, StringComparer.OrdinalIgnoreCase),
            Notes = raw.Notes,
            Scope = new Dictionary<string, string>(raw.Scope.ToDictionary(pair => pair.Key, pair => pair.Value ?? string.Empty), StringComparer.OrdinalIgnoreCase)
        };
    }

    /// <summary>
    /// Compares the wanted values with the object. A value that is not given, or that equals what
    /// the tenant holds, is not a change and is not sent.
    /// </summary>
    public static EditAssessment Assess(EditObjectState state, IReadOnlyDictionary<string, string?> wanted)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(wanted);
        var blockers = new List<HolidayBlocker>();
        var changes = new List<EditChange>();
        var fields = Fields(state.Kind);
        if (!Guid.TryParse(state.Id, out _))
        {
            blockers.Add(new("noId", "The object has no ID the change could be sent to."));
        }

        foreach (var key in wanted.Keys.Where(key => fields.All(field => !string.Equals(field.Key, key, StringComparison.OrdinalIgnoreCase))))
        {
            blockers.Add(new("unknownField", $"'{key}' is not a setting that can be changed. Settings: {string.Join(", ", fields.Select(field => field.Key))}."));
        }

        foreach (var field in fields)
        {
            var given = wanted.FirstOrDefault(pair => string.Equals(pair.Key, field.Key, StringComparison.OrdinalIgnoreCase));
            if (given.Key is null || given.Value is null)
            {
                continue;
            }

            // The lock of a queue announcement holds for the action it has now; another action has
            // another announcement, so the exit decides (AssessExit).
            if (state.Kind == EditObjectKind.CallQueue && IsPromptKey(field.Key) && state.Locked.ContainsKey(field.Key))
            {
                continue;
            }

            if (state.Locked.TryGetValue(field.Key, out var reason))
            {
                blockers.Add(new("locked", $"{field.Label} cannot be changed here: {reason}", field.Key));
                continue;
            }

            if (!state.Values.TryGetValue(field.Key, out var current))
            {
                blockers.Add(new("notRead", $"{field.Label} was not read from the tenant, so it is not changed."));
                continue;
            }

            // A target the tenant holds in a form this tool does not write (an old value) is not a
            // change, and it does not block the other settings.
            if (IsTarget(field) && string.Equals(given.Value.Trim(), current, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string value;
            try
            {
                value = Validate(field, given.Value);
            }
            catch (ArgumentException ex)
            {
                blockers.Add(IsTarget(field) && PhoneTarget.LooksLikeNumber(given.Value)
                    ? new("phoneNumber", $"{field.Label}: {ex.Message}", field.Key)
                    : new("invalid", $"{field.Label}: {ex.Message}", field.Key));
                continue;
            }

            if (!string.Equals(value, current, field.Type == EditFieldType.Text ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            {
                changes.Add(new EditChange(field.Key, field.Label, current, value));
            }
        }

        // An action that sends the call somewhere needs its target, and the two are sent in one call.
        string After(string key) => changes.FirstOrDefault(change => change.Key == key)?.New ?? (state.Values.TryGetValue(key, out var now) ? now : string.Empty);
        foreach (var field in fields.Where(field => field.Type == EditFieldType.Choice && field.SentWith is not null))
        {
            var touched = changes.Any(change => change.Key == field.Key || change.Key == field.SentWith);
            var action = After(field.Key);
            var target = After(field.SentWith!);
            var needsTarget = action is "Forward" or "Voicemail" or "SharedVoicemail" or Transfer;
            if (touched && needsTarget && target.Length == 0)
            {
                blockers.Add(new("targetMissing", $"{field.Label} '{action}' needs a target."));
            }
        }

        var warnings = new List<EditWarning>();
        if (state.Kind == EditObjectKind.CallQueue)
        {
            foreach (var exit in Exits)
            {
                AssessExit(state, wanted, exit, changes, blockers, warnings);
            }
        }

        if (changes.Any(change => IsTargetKey(change.Key) && PhoneTarget.IsNumber(change.New)))
        {
            warnings.Add(new EditWarning(
                "phoneNetwork",
                "A call to an external number leaves through the resource account of this object. It needs a way to the phone network (Calling Plan, Operator Connect or Direct Routing); without it the transfer fails only on a real call. Make a test call.",
                changes.First(change => IsTargetKey(change.Key) && PhoneTarget.IsNumber(change.New)).Key));
        }

        // The list follows the order of the settings, also for a change added above.
        var order = fields.Select(field => field.Key).ToList();
        changes = changes.OrderBy(change => order.IndexOf(change.Key)).ToList();

        if (changes.Any(change => change.Key == "businessHours") && state.Notes.Any(note => note.Contains("shared", StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add(new EditWarning("sharedSchedule", "The schedule of the opening hours is used by more than one auto attendant. The new hours apply to all of them."));
        }

        return new EditAssessment { State = state, Changes = changes, Blockers = blockers, WarningDetails = warnings };
    }

    /// <summary>
    /// The text an approval is bound to: the object, every change with its old and new value, and
    /// the other objects the change reaches. When the auto attendant is given another schedule
    /// after the check, or another auto attendant starts to use its schedule, the approval no
    /// longer holds.
    /// </summary>
    public static string ApprovedState(EditAssessment assessment)
        => assessment.State.Kind + "|" + assessment.State.Id + "\n" +
           string.Join("\n", assessment.Changes.Select(change => $"{change.Key}|{change.Old}|{change.New}")) + "\n" +
           string.Join("\n", assessment.State.Scope.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"scope:{pair.Key}={pair.Value}"));

    /// <summary>
    /// The script that saves the changes. Each setting is saved on its own behind a marker line, so
    /// one that fails does not stop the others and each has its own result. An action and its target
    /// are one step.
    /// </summary>
    public static string GetApplyCommand(EditAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        if (!assessment.CanApply)
        {
            throw new InvalidOperationException("There is nothing to save, or the change is blocked.");
        }

        var state = assessment.State;
        var id = Guid.Parse(state.Id).ToString("D");
        // The values after the change, for every field: a step that sends two settings needs both.
        var values = new Dictionary<string, string>(state.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var change in assessment.Changes)
        {
            values[change.Key] = change.New;
        }

        // The reach the change was approved for. The script saves to these objects and to no others.
        foreach (var (key, value) in state.Scope)
        {
            values["scope" + char.ToUpperInvariant(key[0]) + key[1..]] = value;
        }

        // Which announcement each exit of a call queue writes, and whether it writes one: only an
        // announcement the plan lists is sent, so an audio announcement is never cleared.
        if (state.Kind == EditObjectKind.CallQueue)
        {
            foreach (var exit in Exits)
            {
                values[exit + "PromptKind"] = PromptKind(state, exit, values.GetValueOrDefault(exit + "Action") ?? string.Empty, values.GetValueOrDefault(exit + "Target") ?? string.Empty) ?? string.Empty;
                values[exit + "PromptSend"] = assessment.Changes.Any(change => change.Key == exit + "Prompt") ? "true" : "false";
            }
        }

        if (values.TryGetValue("businessHours", out var hours))
        {
            values["businessHoursJson"] = JsonSerializer.Serialize(BusinessHours.Parse(hours).ToDictionary(
                day => day.Key, day => day.Value.Select(range => new[] { Clock(range.Start), Clock(range.End) }).ToList()));
        }

        var script = new StringBuilder();
        script.Append("$pdEdit = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('")
            .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values)))).Append("')))\n");
        script.Append("$pdEditId = '").Append(id).Append("'\n").Append(Helpers).Append('\n');
        var templates = state.Kind == EditObjectKind.CallQueue ? CallQueueSteps : AutoAttendantSteps;
        foreach (var step in Steps(assessment))
        {
            script.Append("Write-Host '").Append(PropertyMarker).Append(step).Append("'\n");
            script.Append("try {\n").Append(templates[step]).Append("\n    Write-Host 'SUCCESS: saved'\n}\ncatch {\n    Write-Host \"ERROR: $_\"\n}\n");
        }

        return script.ToString();
    }

    /// <summary>The steps of a change, in the order of the fields. An action and its target are one step, named by the action.</summary>
    public static IReadOnlyList<string> Steps(EditAssessment assessment)
    {
        var steps = new List<string>();
        foreach (var field in Fields(assessment.State.Kind))
        {
            if (assessment.Changes.All(change => change.Key != field.Key))
            {
                continue;
            }

            var step = StepOf(field);
            if (!steps.Contains(step))
            {
                steps.Add(step);
            }
        }

        return steps;
    }

    /// <summary>Reads the result of the script per setting.</summary>
    public static IReadOnlyList<EditOutcome> ParseOutcome(EditAssessment assessment, string? output)
    {
        var results = new Dictionary<string, (bool Saved, string Message)>(StringComparer.Ordinal);
        string? current = null;
        foreach (var line in (output ?? string.Empty).Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith(PropertyMarker, StringComparison.Ordinal))
            {
                current = line[PropertyMarker.Length..].Trim();
                continue;
            }

            if (current is null || results.ContainsKey(current))
            {
                continue;
            }

            if (line.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
            {
                results[current] = (false, line);
            }
            else if (line.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                results[current] = (true, "Saved.");
            }
        }

        var fields = Fields(assessment.State.Kind);
        return assessment.Changes.Select(change =>
        {
            var step = StepOf(fields.First(field => field.Key == change.Key));
            return results.TryGetValue(step, out var result)
                ? new EditOutcome(change.Key, change.Label, result.Saved, result.Message)
                : new EditOutcome(change.Key, change.Label, false, "The script did not report a result for this setting.");
        }).ToList();
    }

    /// <summary>The settings a new read of the object does not show as wanted. Empty when all were saved.</summary>
    public static IReadOnlyList<EditChange> NotAsWanted(EditAssessment assessment, EditObjectState after)
        => NotAsWanted(assessment, after, null);

    /// <summary>
    /// The settings a new read of the object does not show as wanted. A target can be given as a
    /// sign-in name, and Teams stores and returns the object ID of that account. The save script
    /// reports the ID it resolved (<see cref="TargetMarker"/>), so a target counts as shown when the
    /// tenant holds that ID. Without the script output only an equal text counts.
    /// </summary>
    public static IReadOnlyList<EditChange> NotAsWanted(EditAssessment assessment, EditObjectState after, string? scriptOutput)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        ArgumentNullException.ThrowIfNull(after);
        var resolved = ResolvedTargets(scriptOutput);
        return assessment.Changes
            .Where(change =>
            {
                if (!after.Values.TryGetValue(change.Key, out var now))
                {
                    return true;
                }

                if (string.Equals(now, change.New, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                return !(change.Key.EndsWith("Target", StringComparison.Ordinal)
                         && resolved.TryGetValue(change.New.Trim(), out var id)
                         && string.Equals(now, id, StringComparison.OrdinalIgnoreCase));
            })
            .ToList();
    }

    /// <summary>The sign-in names the save script resolved, each with the object ID it found.</summary>
    public static IReadOnlyDictionary<string, string> ResolvedTargets(string? scriptOutput)
    {
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in (scriptOutput ?? string.Empty).Split('\n').Select(line => line.Trim()))
        {
            if (!line.StartsWith(TargetMarker, StringComparison.Ordinal))
            {
                continue;
            }

            var separator = line.LastIndexOf('|');
            if (separator > TargetMarker.Length && separator < line.Length - 1)
            {
                resolved[line[TargetMarker.Length..separator].Trim()] = line[(separator + 1)..].Trim();
            }
        }

        return resolved;
    }

    /// <summary>The two exits of a call queue that send a call on: overflow and timeout.</summary>
    private static readonly string[] Exits = { "overflow", "timeout" };

    /// <summary>The announcement kinds Teams keeps per exit, as in Set-CsCallQueue -Overflow&lt;kind&gt;TextToSpeechPrompt.</summary>
    public static readonly IReadOnlyList<string> PromptKinds = new[] { "Disconnect", "RedirectPerson", "RedirectVoiceApp", "RedirectPhoneNumber", "RedirectVoicemail", "SharedVoicemail" };

    /// <summary>The lock reason of a queue announcement that is an audio file (the read script writes the same text).</summary>
    public const string LockPromptAudio = "The announcement is an audio file. Replace it in the Teams admin center.";

    /// <summary>The end of the lock reason of a queue announcement whose target kind is not known (the read script writes the same text).</summary>
    public const string LockPromptKindUnknownEnd = "target is not known here, so its announcement is changed in the Teams admin center.";

    /// <summary>A forward to a sign-in name or a new object ID: person or voice app is known only when the script looks the account up.</summary>
    public const string PromptKindResolvedAtRun = "Redirect";

    /// <summary>
    /// The announcement an exit plays with its action and target: Disconnect, RedirectPerson,
    /// RedirectVoiceApp, RedirectPhoneNumber, RedirectVoicemail or SharedVoicemail. A forward to a
    /// target the tenant has already takes the kind the tenant reported for it; a forward to another
    /// account is <see cref="PromptKindResolvedAtRun"/>. Null when the kind cannot be told.
    /// </summary>
    public static string? PromptKind(EditObjectState state, string exit, string action, string target)
    {
        switch (action)
        {
            case "Disconnect" or "DisconnectWithBusy":
                return "Disconnect";
            case "Voicemail":
                return "RedirectVoicemail";
            case "SharedVoicemail":
                return "SharedVoicemail";
            case "Forward":
                if (PhoneTarget.IsNumber(target))
                {
                    return "RedirectPhoneNumber";
                }

                var current = state.Values.TryGetValue(exit + "Target", out var now) ? now : string.Empty;
                if (target.Length > 0 && string.Equals(target, current, StringComparison.OrdinalIgnoreCase))
                {
                    var type = state.Scope.TryGetValue(exit + "TargetType", out var reported) ? reported : string.Empty;
                    return type switch
                    {
                        "User" => "RedirectPerson",
                        "ApplicationEndpoint" or "ApplicationInstance" or "ConfigurationEndpoint" => "RedirectVoiceApp",
                        "Phone" => "RedirectPhoneNumber",
                        _ => null
                    };
                }

                return target.Length > 0 ? PromptKindResolvedAtRun : null;
            default:
                return null;
        }
    }

    private static string StoredPrompt(EditObjectState state, string exit, string kind)
        => state.Scope.TryGetValue(exit + "Prompt" + kind, out var text) ? text : string.Empty;

    private static bool AudioPrompt(EditObjectState state, string exit, string kind)
        => state.Scope.TryGetValue(exit + "PromptAudio", out var kinds)
           && kinds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(kind, StringComparer.Ordinal);

    /// <summary>
    /// The announcement of an exit after its action or target changes. Teams keeps one text per
    /// kind (a forward to a person has another than a forward to a number), so a new kind means
    /// another stored text: the change compares with that one, and the plan lists it, so nothing is
    /// written that the operator did not see.
    /// </summary>
    private static void AssessExit(
        EditObjectState state, IReadOnlyDictionary<string, string?> wanted, string exit,
        List<EditChange> changes, List<HolidayBlocker> blockers, List<EditWarning> warnings)
    {
        var actionKey = exit + "Action";
        var targetKey = exit + "Target";
        var promptKey = exit + "Prompt";
        var field = Fields(state.Kind).First(item => item.Key == promptKey);
        var locked = state.Locked.TryGetValue(promptKey, out var lockReason);
        var given = wanted.FirstOrDefault(pair => string.Equals(pair.Key, promptKey, StringComparison.OrdinalIgnoreCase)).Value?.Trim();
        if (!changes.Any(change => change.Key == actionKey || change.Key == targetKey || change.Key == promptKey))
        {
            if (locked && given is not null)
            {
                blockers.Add(new("locked", $"{field.Label} cannot be changed here: {lockReason}", promptKey));
            }

            return;
        }

        string Now(string key) => state.Values.TryGetValue(key, out var value) ? value : string.Empty;
        string After(string key) => changes.FirstOrDefault(change => change.Key == key)?.New ?? Now(key);
        var actionAfter = After(actionKey);
        var targetAfter = After(targetKey);
        if (PhoneTarget.IsNumber(targetAfter) && actionAfter is "Voicemail" or "SharedVoicemail")
        {
            blockers.Add(new("targetKind", $"{actionAfter} takes a person or a group, not a phone number. A phone number works with Forward.", targetKey));
        }

        var kindBefore = PromptKind(state, exit, Now(actionKey), Now(targetKey));
        var kindAfter = PromptKind(state, exit, actionAfter, targetAfter);
        if (kindAfter is null || kindAfter == kindBefore)
        {
            // The same announcement as now: its lock (an audio file, a target of unknown kind) holds.
            if (locked && given is not null)
            {
                blockers.Add(new("locked", $"{field.Label} cannot be changed here: {lockReason}", promptKey));
            }
        }
        else
        {
            changes.RemoveAll(change => change.Key == promptKey);
            if (kindAfter == PromptKindResolvedAtRun)
            {
                // An empty text is a change too when the field showed a text: the new target then gets no announcement.
                if (given is not null && (given.Length > 0 || Now(promptKey).Length > 0))
                {
                    if (AudioPrompt(state, exit, "RedirectPerson") || AudioPrompt(state, exit, "RedirectVoiceApp"))
                    {
                        blockers.Add(new("promptAudio", $"{field.Label} cannot be changed here: the announcement for a forward to a person or a voice app is an audio file. Replace it in the Teams admin center.", promptKey));
                    }
                    else
                    {
                        changes.Add(new EditChange(promptKey, field.Label, string.Empty, given));
                        warnings.Add(new EditWarning("promptKindAtRun", $"{field.Label}: it is saved for the kind of the new target (a person, or a call queue or auto attendant), which is known when the change runs.", promptKey));
                    }
                }
            }
            else
            {
                var stored = StoredPrompt(state, exit, kindAfter);
                if (given is not null && !string.Equals(given, stored, StringComparison.Ordinal))
                {
                    if (AudioPrompt(state, exit, kindAfter))
                    {
                        blockers.Add(new("promptAudio", $"{field.Label} cannot be changed here: the announcement for the new action is an audio file. Replace it in the Teams admin center.", promptKey));
                    }
                    else
                    {
                        changes.Add(new EditChange(promptKey, field.Label, stored, given));
                    }
                }
                else if (given is null && AudioPrompt(state, exit, kindAfter))
                {
                    // Teams keeps one announcement per action and target kind: the new one plays what it holds already.
                    warnings.Add(new EditWarning("storedPromptAudio", $"{field.Label}: the new action plays the audio file Teams keeps for it.", promptKey));
                }
                else if (given is null && stored.Length > 0)
                {
                    warnings.Add(new EditWarning(
                        "storedPrompt",
                        $"{field.Label}: the new action plays the announcement Teams keeps for it: \"{stored}\". Give {promptKey} to change it.",
                        promptKey));
                }
            }
        }

        if (actionAfter == "SharedVoicemail" && !AudioPrompt(state, exit, "SharedVoicemail"))
        {
            var text = changes.FirstOrDefault(change => change.Key == promptKey)?.New
                       ?? (kindAfter == kindBefore ? Now(promptKey) : StoredPrompt(state, exit, "SharedVoicemail"));
            if (string.IsNullOrWhiteSpace(text))
            {
                blockers.Add(new("announcementMissing", $"SharedVoicemail needs an announcement. Give {promptKey}.", promptKey));
            }
        }
    }

    private static bool IsTargetKey(string key) => key.EndsWith("Target", StringComparison.Ordinal);

    private static bool IsPromptKey(string key) => key is "overflowPrompt" or "timeoutPrompt";

    /// <summary>The announcement an exit would play with an action and a target, as a page shows it.</summary>
    /// <param name="Kind">The announcement kind, <see cref="PromptKindResolvedAtRun"/>, or null when it cannot be told.</param>
    /// <param name="Text">The text Teams keeps for it (empty for a kind known only at run).</param>
    /// <param name="LockReason">Why it cannot be changed here, or null.</param>
    public sealed record ExitPrompt(string? Kind, string Text, string? LockReason);

    /// <summary>
    /// The announcement of a call queue exit (overflow or timeout) for the action and target a page
    /// shows: the one of today, or, for another action or target kind, the one Teams keeps for that.
    /// </summary>
    public static ExitPrompt PromptFor(EditObjectState state, string exit, string action, string target)
    {
        ArgumentNullException.ThrowIfNull(state);
        var promptKey = exit + "Prompt";
        string Now(string key) => state.Values.TryGetValue(key, out var value) ? value : string.Empty;
        var typed = (target ?? string.Empty).Trim();
        var normalized = PhoneTarget.LooksLikeNumber(typed) ? PhoneTarget.Normalize(typed) ?? typed : typed;
        var kindNow = PromptKind(state, exit, Now(exit + "Action"), Now(exit + "Target"));
        var kind = PromptKind(state, exit, action ?? string.Empty, normalized);
        if (kind is null || kind == kindNow)
        {
            return new(kindNow, Now(promptKey), state.Locked.TryGetValue(promptKey, out var reason) ? reason : null);
        }

        if (kind == PromptKindResolvedAtRun)
        {
            return new(kind, string.Empty,
                AudioPrompt(state, exit, "RedirectPerson") || AudioPrompt(state, exit, "RedirectVoiceApp") ? LockPromptAudio : null);
        }

        return new(kind, StoredPrompt(state, exit, kind), AudioPrompt(state, exit, kind) ? LockPromptAudio : null);
    }

    /// <summary>
    /// An external phone number as a call target. Teams keeps it as <c>tel:+</c> and the digits of
    /// the E.164 number; the operator may write it with spaces, dashes, a <c>tel:</c> prefix or a
    /// leading 00.
    /// </summary>
    public static class PhoneTarget
    {
        public const string Prefix = "tel:";

        /// <summary>
        /// True when the text is meant as a phone number: it starts with + or tel:, or it is digits
        /// with the separators a number is written with. An object ID or a sign-in name that starts
        /// with a digit is not a number.
        /// </summary>
        public static bool LooksLikeNumber(string? text)
        {
            var value = (text ?? string.Empty).Trim();
            if (value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || value.StartsWith('+'))
            {
                return true;
            }

            return value.Length > 0 && char.IsAsciiDigit(value[0]) && !Guid.TryParse(value, out _)
                   && value.All(character => char.IsAsciiDigit(character) || character is ' ' or '-' or '.' or '/' or '(' or ')');
        }

        public static bool IsNumber(string? text)
            => (text ?? string.Empty).StartsWith(Prefix + "+", StringComparison.OrdinalIgnoreCase);

        /// <summary>The number as Teams keeps it (<c>tel:+41441234567</c>), or null when it is not a valid E.164 number.</summary>
        public static string? Normalize(string? text)
        {
            var value = (text ?? string.Empty).Trim();
            if (value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                value = value[Prefix.Length..];
            }

            var compact = new StringBuilder();
            foreach (var character in value)
            {
                if (character is ' ' or '-' or '.' or '/' or '(' or ')')
                {
                    continue;
                }

                compact.Append(character);
            }

            var number = compact.ToString();
            if (number.StartsWith("00", StringComparison.Ordinal))
            {
                number = "+" + number[2..];
            }

            if (number.Length < 2 || number[0] != '+' || number[1] == '0' || !number[1..].All(char.IsAsciiDigit) || number.Length - 1 is < 7 or > 15)
            {
                return null;
            }

            return Prefix + number;
        }
    }

    private static string StepOf(EditField field)
        => field.SentWith is null ? field.Key : field.Type == EditFieldType.Choice ? field.Key : field.SentWith;

    private static string Normalize(EditField field, string value)
    {
        var text = value.Trim();
        try
        {
            return field.Type switch
            {
                EditFieldType.Bool => string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false",
                EditFieldType.Hours => BusinessHours.Format(BusinessHours.Parse(text)),
                EditFieldType.Choice => field.Choices.FirstOrDefault(choice => string.Equals(choice, text, StringComparison.OrdinalIgnoreCase)) ?? text,
                _ when IsTarget(field) && PhoneTarget.IsNumber(text) => PhoneTarget.Normalize(text) ?? text,
                _ => text
            };
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    private static string Validate(EditField field, string value)
    {
        var text = value.Trim();
        switch (field.Type)
        {
            case EditFieldType.Choice:
                return field.Choices.FirstOrDefault(choice => string.Equals(choice, text, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"'{value}' is not one of {string.Join(", ", field.Choices)}.");
            case EditFieldType.Number:
                if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < field.Minimum || number > field.Maximum)
                {
                    throw new ArgumentException($"'{value}' is not a whole number from {field.Minimum} to {field.Maximum}.");
                }

                return number.ToString(CultureInfo.InvariantCulture);
            case EditFieldType.Bool:
                return text.ToLowerInvariant() switch
                {
                    "true" or "yes" or "on" => "true",
                    "false" or "no" or "off" => "false",
                    _ => throw new ArgumentException($"'{value}' is not true or false.")
                };
            case EditFieldType.Hours:
                return BusinessHours.Format(BusinessHours.Parse(text));
            default:
                if (field.Key == "agentGroups")
                {
                    var ids = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (ids.Any(id => !Guid.TryParse(id, out _)))
                    {
                        throw new ArgumentException("Give the object IDs of the groups, separated by commas.");
                    }

                    return string.Join(",", ids.Select(id => Guid.Parse(id).ToString("D")));
                }

                if (IsTarget(field) && PhoneTarget.LooksLikeNumber(text))
                {
                    return PhoneTarget.Normalize(text)
                        ?? throw new ArgumentException($"'{value}' is not a phone number in international form, for example +41 44 123 45 67.");
                }

                if (field.Key is "language" or "timeZone" && text.Length == 0)
                {
                    throw new ArgumentException("A value is needed.");
                }

                return text;
        }
    }

    private static bool IsTarget(EditField field) => IsTargetKey(field.Key);

    private static string Clock(TimeSpan time)
        => time == TimeSpan.FromHours(24) ? "1.00:00" : time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    private sealed class RawState
    {
        public string Id { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public Dictionary<string, string?> Values { get; init; } = new();

        public Dictionary<string, string> Locked { get; init; } = new();

        public List<string> Notes { get; init; } = new();

        public Dictionary<string, string?> Scope { get; init; } = new();
    }

    /// <summary>Opening hours as text: one entry per day, each with its time ranges.</summary>
    public static class BusinessHours
    {
        public static IReadOnlyDictionary<string, IReadOnlyList<(TimeSpan Start, TimeSpan End)>> Parse(string? text)
        {
            var result = Days.ToDictionary(day => day, _ => (IReadOnlyList<(TimeSpan, TimeSpan)>)Array.Empty<(TimeSpan, TimeSpan)>(), StringComparer.OrdinalIgnoreCase);
            foreach (var entry in (text ?? string.Empty).Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var space = entry.IndexOf(' ', StringComparison.Ordinal);
                var dayText = space < 0 ? entry : entry[..space];
                var day = Days.FirstOrDefault(name => dayText.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"'{entry}' does not start with a day (Mon, Tue, Wed, Thu, Fri, Sat, Sun).");
                var rest = space < 0 ? string.Empty : entry[(space + 1)..].Trim();
                if (rest.Length == 0 || rest.Equals("closed", StringComparison.OrdinalIgnoreCase))
                {
                    result[day] = Array.Empty<(TimeSpan, TimeSpan)>();
                    continue;
                }

                var ranges = new List<(TimeSpan Start, TimeSpan End)>();
                foreach (var rangeText in rest.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = rangeText.Split('-', StringSplitOptions.TrimEntries);
                    if (parts.Length != 2 || !TryTime(parts[0], out var start) || !TryTime(parts[1], out var end))
                    {
                        throw new ArgumentException($"'{rangeText}' is not a time range like 08:00-17:00.");
                    }

                    if (end <= start)
                    {
                        throw new ArgumentException($"'{rangeText}' ends before it starts.");
                    }

                    if (start.Minutes % 15 != 0 || end.Minutes % 15 != 0)
                    {
                        throw new ArgumentException($"'{rangeText}': Teams takes times in steps of 15 minutes.");
                    }

                    ranges.Add((start, end));
                }

                ranges.Sort((left, right) => left.Start.CompareTo(right.Start));
                for (var index = 1; index < ranges.Count; index++)
                {
                    if (ranges[index].Start < ranges[index - 1].End)
                    {
                        throw new ArgumentException($"The time ranges of {day} overlap.");
                    }
                }

                result[day] = ranges;
            }

            return result;
        }

        public static string Format(IReadOnlyDictionary<string, IReadOnlyList<(TimeSpan Start, TimeSpan End)>> hours)
            => string.Join("; ", Days.Select(day =>
                day + " " + (hours.TryGetValue(day, out var ranges) && ranges.Count > 0
                    ? string.Join(",", ranges.Select(range => Show(range.Start) + "-" + Show(range.End)))
                    : "closed")));

        private static string Show(TimeSpan time)
            => time >= TimeSpan.FromHours(24) ? "24:00" : time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

        private static bool TryTime(string text, out TimeSpan time)
        {
            if (text == "24:00")
            {
                time = TimeSpan.FromHours(24);
                return true;
            }

            return TimeSpan.TryParseExact(text, new[] { @"hh\:mm", @"h\:mm" }, CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromHours(24);
        }
    }

    private const string Helpers = """
        $pdGuid = '^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$'
        $pdLookup = {
            param($pdText)
            $pdUser = Get-CsOnlineUser -Identity $pdText -ErrorAction Stop
            if (-not $pdUser) { throw "The account '$pdText' was not found." }
            if ($pdText -notmatch $pdGuid) { Write-Host "PDEDIT_TARGET: $pdText|$([string]$pdUser.Identity)" }
            $pdFoundKind = if ("$($pdUser.AccountType)" -eq 'ResourceAccount') { 'RedirectVoiceApp' } else { 'RedirectPerson' }
            return [pscustomobject]@{ Id = [string]$pdUser.Identity; Kind = $pdFoundKind }
        }
        $pdExit = {
            param($pdName, $pdKey, $pdDisconnect)
            $pdParameters = @{ Identity = $pdEditId; WarningAction = 'SilentlyContinue'; ErrorAction = 'Stop' }
            $pdAction = [string]$pdEdit."${pdKey}Action"
            $pdParameters["${pdName}Action"] = $pdAction
            $pdKind = [string]$pdEdit."${pdKey}PromptKind"
            $pdSend = ([string]$pdEdit."${pdKey}PromptSend") -eq 'true'
            $pdTarget = ([string]$pdEdit."${pdKey}Target").Trim()
            if ($pdTarget -and $pdAction -ne $pdDisconnect) {
                # A phone number, a group of a shared voicemail and a known account ID go as they are.
                if ($pdTarget -match '^tel:' -or $pdAction -eq 'SharedVoicemail' -or ($pdTarget -match $pdGuid -and -not ($pdSend -and $pdKind -eq 'Redirect'))) {
                    $pdParameters["${pdName}ActionTarget"] = $pdTarget
                }
                else {
                    $pdAccount = & $pdLookup $pdTarget
                    $pdParameters["${pdName}ActionTarget"] = $pdAccount.Id
                    if ($pdKind -eq 'Redirect') { $pdKind = $pdAccount.Kind }
                }
            }
            if ($pdSend) {
                if (-not $pdKind -or $pdKind -eq 'Redirect') { throw 'The kind of the target is not known, so the announcement was not saved.' }
                $pdText = [string]$pdEdit."${pdKey}Prompt"
                $pdParameters["${pdName}${pdKind}TextToSpeechPrompt"] = if ($pdText) { $pdText } else { $null }
            }
            Set-CsCallQueue @pdParameters | Out-Null
        }
        $pdEntity = {
            param($pdTarget)
            if (([string]$pdTarget).Trim() -match '^tel:') {
                return (New-CsAutoAttendantCallableEntity -Identity ([string]$pdTarget).Trim() -Type ExternalPstn -ErrorAction Stop)
            }
            $pdUser = Get-CsOnlineUser -Identity ([string]$pdTarget).Trim() -ErrorAction Stop
            if (-not $pdUser) { throw "The account '$pdTarget' was not found." }
            Write-Host "PDEDIT_TARGET: $(([string]$pdTarget).Trim())|$([string]$pdUser.Identity)"
            $pdType = if ("$($pdUser.AccountType)" -eq 'ResourceAccount') { 'ApplicationEndpoint' } else { 'User' }
            return (New-CsAutoAttendantCallableEntity -Identity ([string]$pdUser.Identity) -Type $pdType -ErrorAction Stop)
        }
        $pdMenu = {
            param($pdFlow, $pdAction, $pdTarget)
            if ("$pdAction" -eq 'Transfer') {
                $pdOption = New-CsAutoAttendantMenuOption -Action TransferCallToTarget -DtmfResponse Automatic -CallTarget (& $pdEntity $pdTarget) -ErrorAction Stop
            }
            else {
                $pdOption = New-CsAutoAttendantMenuOption -Action DisconnectCall -DtmfResponse Automatic -ErrorAction Stop
            }
            $pdName = if ($pdFlow.Menu -and $pdFlow.Menu.Name) { [string]$pdFlow.Menu.Name } else { 'Menu' }
            $pdFlow.Menu = New-CsAutoAttendantMenu -Name $pdName -MenuOptions @($pdOption) -ErrorAction Stop
        }
        $pdGreeting = {
            param($pdFlow, $pdText)
            if ([string]$pdText) { $pdFlow.Greetings = @(New-CsAutoAttendantPrompt -TextToSpeechPrompt ([string]$pdText) -ErrorAction Stop) }
            else { $pdFlow.Greetings = @() }
        }
        $pdAfterHoursFlow = {
            param($pdAa)
            $pdLink = @($pdAa.CallHandlingAssociations | Where-Object { "$($_.Type)" -eq 'AfterHours' }) | Select-Object -First 1
            if (-not $pdLink) { throw 'The auto attendant has no after-hours call handling.' }
            if ("$($pdLink.CallFlowId)" -ne [string]$pdEdit.scopeCallFlowId) { throw 'The auto attendant has another after-hours call flow than when the change was checked. Nothing was saved to it.' }
            $pdFound = @($pdAa.CallFlows | Where-Object { "$($_.Id)" -eq "$($pdLink.CallFlowId)" }) | Select-Object -First 1
            if (-not $pdFound) { throw 'The after-hours call flow was not found.' }
            return $pdFound
        }
        """;

    private static readonly IReadOnlyDictionary<string, string> CallQueueSteps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["routingMethod"] = "    Set-CsCallQueue -Identity $pdEditId -RoutingMethod ([string]$pdEdit.routingMethod) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["agentAlertTime"] = "    Set-CsCallQueue -Identity $pdEditId -AgentAlertTime ([int]$pdEdit.agentAlertTime) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["language"] = "    Set-CsCallQueue -Identity $pdEditId -LanguageId ([string]$pdEdit.language) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["greetingText"] =
            "    if ([string]$pdEdit.greetingText) { Set-CsCallQueue -Identity $pdEditId -WelcomeTextToSpeechPrompt ([string]$pdEdit.greetingText) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null }\n" +
            "    else { Set-CsCallQueue -Identity $pdEditId -WelcomeTextToSpeechPrompt $null -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null }",
        ["allowOptOut"] = "    Set-CsCallQueue -Identity $pdEditId -AllowOptOut ([string]$pdEdit.allowOptOut -eq 'true') -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["presenceBasedRouting"] = "    Set-CsCallQueue -Identity $pdEditId -PresenceBasedRouting ([string]$pdEdit.presenceBasedRouting -eq 'true') -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["conferenceMode"] = "    Set-CsCallQueue -Identity $pdEditId -ConferenceMode ([string]$pdEdit.conferenceMode -eq 'true') -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["agentGroups"] =
            "    $pdGroups = @(([string]$pdEdit.agentGroups).Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })\n" +
            "    Set-CsCallQueue -Identity $pdEditId -DistributionLists $pdGroups -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["overflowThreshold"] = "    Set-CsCallQueue -Identity $pdEditId -OverflowThreshold ([int]$pdEdit.overflowThreshold) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["overflowAction"] = "    & $pdExit 'Overflow' 'overflow' 'DisconnectWithBusy'",
        ["timeoutThreshold"] = "    Set-CsCallQueue -Identity $pdEditId -TimeoutThreshold ([int]$pdEdit.timeoutThreshold) -WarningAction SilentlyContinue -ErrorAction Stop | Out-Null",
        ["timeoutAction"] = "    & $pdExit 'Timeout' 'timeout' 'Disconnect'"
    };

    private const string GetAa = "    $pdAa = Get-CsAutoAttendant -Identity $pdEditId -ErrorAction Stop\n";
    private const string SetAa = "\n    Set-CsAutoAttendant -Instance $pdAa -ErrorAction Stop | Out-Null";

    private static readonly IReadOnlyDictionary<string, string> AutoAttendantSteps = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["language"] = GetAa + "    $pdAa.LanguageId = [string]$pdEdit.language" + SetAa,
        ["timeZone"] = GetAa + "    $pdAa.TimeZoneId = [string]$pdEdit.timeZone" + SetAa,
        ["greetingText"] = GetAa + "    & $pdGreeting $pdAa.DefaultCallFlow $pdEdit.greetingText" + SetAa,
        ["defaultAction"] = GetAa + "    & $pdMenu $pdAa.DefaultCallFlow $pdEdit.defaultAction $pdEdit.defaultTarget" + SetAa,
        ["afterHoursGreetingText"] = GetAa + "    & $pdGreeting (& $pdAfterHoursFlow $pdAa) $pdEdit.afterHoursGreetingText" + SetAa,
        ["afterHoursAction"] = GetAa + "    & $pdMenu (& $pdAfterHoursFlow $pdAa) $pdEdit.afterHoursAction $pdEdit.afterHoursTarget" + SetAa,
        ["businessHours"] =
            GetAa +
            "    $pdLink = @($pdAa.CallHandlingAssociations | Where-Object { \"$($_.Type)\" -eq 'AfterHours' }) | Select-Object -First 1\n" +
            "    if (-not $pdLink) { throw 'The auto attendant has no after-hours call handling.' }\n" +
            "    if (\"$($pdLink.ScheduleId)\" -ne [string]$pdEdit.scopeScheduleId) { throw 'The auto attendant uses another schedule than when the change was checked. Nothing was saved to it.' }\n" +
            "    $pdSchedule = Get-CsOnlineSchedule -Id ([string]$pdEdit.scopeScheduleId) -ErrorAction Stop\n" +
            "    $pdUsers = (@($pdSchedule.AssociatedConfigurationIds | Where-Object { $_ } | ForEach-Object { [string]$_ } | Sort-Object) -join ',')\n" +
            "    if ($pdUsers -ne [string]$pdEdit.scopeScheduleUsers) { throw 'Other auto attendants use the schedule than when the change was checked. Nothing was saved to it.' }\n" +
            "    $pdHours = ConvertFrom-Json ([string]$pdEdit.businessHoursJson)\n" +
            "    $pdDays = [ordered]@{ Mon = 'MondayHours'; Tue = 'TuesdayHours'; Wed = 'WednesdayHours'; Thu = 'ThursdayHours'; Fri = 'FridayHours'; Sat = 'SaturdayHours'; Sun = 'SundayHours' }\n" +
            "    foreach ($pdDay in $pdDays.Keys) {\n" +
            "        $pdRanges = @(@($pdHours.$pdDay) | Where-Object { $_ } | ForEach-Object { New-CsOnlineTimeRange -Start ([string]$_[0]) -End ([string]$_[1]) -ErrorAction Stop })\n" +
            "        $pdSchedule.WeeklyRecurrentSchedule.($pdDays[$pdDay]) = $pdRanges\n" +
            "    }\n" +
            "    Set-CsOnlineSchedule -Instance $pdSchedule -ErrorAction Stop | Out-Null"
    };

    private const string ReadCommon = """
        try {
            $pdRequest = ConvertFrom-Json ([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('__REQUEST__')))
            $pdValue = [string]$pdRequest.value
        """;

    private const string ReadCallQueueTemplate = ReadCommon + """

            if ($pdRequest.isId) { $pdFound = @(Get-CsCallQueue -Identity $pdValue -WarningAction SilentlyContinue -ErrorAction Stop) }
            else { $pdFound = @(Get-CsCallQueue -NameFilter $pdValue -WarningAction SilentlyContinue -ErrorAction Stop | Where-Object { $_ -and $_.Name -eq $pdValue }) }
            if ($pdFound.Count -eq 0) { throw "No call queue '$pdValue' was found." }
            if ($pdFound.Count -gt 1) { throw "$($pdFound.Count) call queues are named '$pdValue'. Give the ID of the one you mean." }
            $pdQ = $pdFound[0]
            $pdValues = [ordered]@{
                routingMethod = [string]$pdQ.RoutingMethod
                agentAlertTime = [string]$pdQ.AgentAlertTime
                language = [string]$pdQ.LanguageId
                greetingText = [string]$pdQ.WelcomeTextToSpeechPrompt
                allowOptOut = [string]([bool]$pdQ.AllowOptOut)
                presenceBasedRouting = [string]([bool]$pdQ.PresenceBasedRouting)
                conferenceMode = [string]([bool]$pdQ.ConferenceMode)
                agentGroups = (@($pdQ.DistributionLists | Where-Object { $_ } | ForEach-Object { [string]$_ }) -join ',')
                overflowThreshold = [string]$pdQ.OverflowThreshold
                overflowAction = [string]$pdQ.OverflowAction
                overflowTarget = if ($pdQ.OverflowActionTarget) { [string]$pdQ.OverflowActionTarget.Id } else { '' }
                timeoutThreshold = [string]$pdQ.TimeoutThreshold
                timeoutAction = [string]$pdQ.TimeoutAction
                timeoutTarget = if ($pdQ.TimeoutActionTarget) { [string]$pdQ.TimeoutActionTarget.Id } else { '' }
            }
            $pdLocked = [ordered]@{}
            $pdNotes = @()
            $pdScope = [ordered]@{}
            if ($pdQ.WelcomeMusicResourceId) {
                $pdLocked['greetingText'] = 'The greeting is an audio file. Replace it in the Teams admin center.'
            }
            # Teams keeps one announcement per exit, action and kind of target. All of them are read,
            # so a plan is bound to them, and the one of the current action is shown.
            foreach ($pdExitName in @('Overflow', 'Timeout')) {
                $pdKey = $pdExitName.ToLowerInvariant()
                $pdAction = [string]$pdQ."${pdExitName}Action"
                $pdTarget = $pdQ."${pdExitName}ActionTarget"
                $pdType = if ($pdTarget) { [string]$pdTarget.Type } else { '' }
                $pdScope["${pdKey}TargetType"] = $pdType
                $pdAudio = @()
                foreach ($pdKind in @('Disconnect', 'RedirectPerson', 'RedirectVoiceApp', 'RedirectPhoneNumber', 'RedirectVoicemail', 'SharedVoicemail')) {
                    $pdScope["${pdKey}Prompt$pdKind"] = [string]$pdQ."${pdExitName}${pdKind}TextToSpeechPrompt"
                    if ($pdQ."${pdExitName}${pdKind}AudioFilePrompt") { $pdAudio += $pdKind }
                }
                $pdScope["${pdKey}PromptAudio"] = ($pdAudio -join ',')
                $pdNow = switch ($pdAction) {
                    'DisconnectWithBusy' { 'Disconnect' }
                    'Disconnect' { 'Disconnect' }
                    'Voicemail' { 'RedirectVoicemail' }
                    'SharedVoicemail' { 'SharedVoicemail' }
                    'Forward' {
                        if ($pdType -eq 'Phone' -or ($pdTarget -and "$($pdTarget.Id)" -match '^tel:')) { 'RedirectPhoneNumber' }
                        elseif ($pdType -in @('ApplicationEndpoint', 'ApplicationInstance', 'ConfigurationEndpoint')) { 'RedirectVoiceApp' }
                        elseif ($pdType -eq 'User') { 'RedirectPerson' }
                        else { '' }
                    }
                    default { '' }
                }
                if (-not $pdNow) { $pdLocked["${pdKey}Prompt"] = "The kind of the $pdKey target is not known here, so its announcement is changed in the Teams admin center." }
                elseif ($pdAudio -contains $pdNow) { $pdLocked["${pdKey}Prompt"] = 'The announcement is an audio file. Replace it in the Teams admin center.' }
                else { $pdValues["${pdKey}Prompt"] = [string]$pdQ."${pdExitName}${pdNow}TextToSpeechPrompt" }
            }
            $pdDocument = [ordered]@{ id = [string]$pdQ.Identity; name = [string]$pdQ.Name; values = $pdValues; locked = $pdLocked; notes = @($pdNotes); scope = $pdScope }
            Write-Host ("PDEDIT_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Call queue read"
        }
        catch {
            Write-Host "ERROR: $_"
        }
        """;

    private const string ReadAutoAttendantTemplate = ReadCommon + """

            if ($pdRequest.isId) { $pdFound = @(Get-CsAutoAttendant -Identity $pdValue -ErrorAction Stop) }
            else { $pdFound = @(Get-CsAutoAttendant -NameFilter $pdValue -ErrorAction Stop | Where-Object { $_ -and $_.Name -eq $pdValue }) }
            if ($pdFound.Count -eq 0) { throw "No auto attendant '$pdValue' was found." }
            if ($pdFound.Count -gt 1) { throw "$($pdFound.Count) auto attendants are named '$pdValue'. Give the ID of the one you mean." }
            $pdA = $pdFound[0]
            $pdLocked = [ordered]@{}
            $pdNotes = @()
            $pdScope = [ordered]@{}
            $pdValues = [ordered]@{ language = [string]$pdA.LanguageId; timeZone = [string]$pdA.TimeZoneId }
            $pdFlowValues = {
                param($pdFlow, $pdGreetingKey, $pdActionKey, $pdTargetKey, $pdWhere)
                $pdPrompts = @($pdFlow.Greetings | Where-Object { $_ })
                if (@($pdPrompts | Where-Object { $_.AudioFilePrompt }).Count -gt 0) {
                    $pdLocked[$pdGreetingKey] = "The greeting $pdWhere is an audio file. Replace it in the Teams admin center."
                }
                $pdValues[$pdGreetingKey] = if ($pdPrompts.Count -gt 0) { [string]$pdPrompts[0].TextToSpeechPrompt } else { '' }
                $pdOptions = @($pdFlow.Menu.MenuOptions | Where-Object { $_ })
                if ($pdOptions.Count -eq 1 -and "$($pdOptions[0].DtmfResponse)" -eq 'Automatic') {
                    if ("$($pdOptions[0].Action)" -eq 'TransferCallToTarget') {
                        $pdValues[$pdActionKey] = 'Transfer'
                        $pdValues[$pdTargetKey] = [string]$pdOptions[0].CallTarget.Id
                    }
                    elseif ("$($pdOptions[0].Action)" -eq 'DisconnectCall') {
                        $pdValues[$pdActionKey] = 'Disconnect'
                        $pdValues[$pdTargetKey] = ''
                    }
                    else {
                        $pdLocked[$pdActionKey] = "The action $pdWhere is '$($pdOptions[0].Action)', which is not changed here."
                        $pdLocked[$pdTargetKey] = $pdLocked[$pdActionKey]
                    }
                }
                else {
                    $pdLocked[$pdActionKey] = "The call flow $pdWhere has a menu with keys. A menu is changed in the Teams admin center."
                    $pdLocked[$pdTargetKey] = $pdLocked[$pdActionKey]
                }
            }
            & $pdFlowValues $pdA.DefaultCallFlow 'greetingText' 'defaultAction' 'defaultTarget' 'in opening hours'
            $pdLink = @($pdA.CallHandlingAssociations | Where-Object { "$($_.Type)" -eq 'AfterHours' }) | Select-Object -First 1
            $pdAfter = if ($pdLink) { @($pdA.CallFlows | Where-Object { "$($_.Id)" -eq "$($pdLink.CallFlowId)" }) | Select-Object -First 1 } else { $null }
            if ($pdAfter) {
                & $pdFlowValues $pdAfter 'afterHoursGreetingText' 'afterHoursAction' 'afterHoursTarget' 'after hours'
                $pdSchedule = Get-CsOnlineSchedule -Id ([string]$pdLink.ScheduleId) -ErrorAction Stop
                $pdScope['scheduleId'] = [string]$pdLink.ScheduleId
                $pdScope['callFlowId'] = [string]$pdLink.CallFlowId
                $pdScope['scheduleUsers'] = (@($pdSchedule.AssociatedConfigurationIds | Where-Object { $_ } | ForEach-Object { [string]$_ } | Sort-Object) -join ',')
                $pdDays = [ordered]@{ Mon = 'MondayHours'; Tue = 'TuesdayHours'; Wed = 'WednesdayHours'; Thu = 'ThursdayHours'; Fri = 'FridayHours'; Sat = 'SaturdayHours'; Sun = 'SundayHours' }
                $pdParts = @()
                foreach ($pdDay in $pdDays.Keys) {
                    $pdRanges = @($pdSchedule.WeeklyRecurrentSchedule.($pdDays[$pdDay]) | Where-Object { $_ } | ForEach-Object {
                        $pdStart = [TimeSpan]$_.Start
                        $pdEnd = [TimeSpan]$_.End
                        $pdEndText = if ($pdEnd.TotalHours -ge 24) { '24:00' } else { '{0:00}:{1:00}' -f $pdEnd.Hours, $pdEnd.Minutes }
                        ('{0:00}:{1:00}' -f $pdStart.Hours, $pdStart.Minutes) + '-' + $pdEndText
                    })
                    $pdParts += ($pdDay + ' ' + $(if ($pdRanges.Count -gt 0) { $pdRanges -join ',' } else { 'closed' }))
                }
                $pdValues['businessHours'] = ($pdParts -join '; ')
                if (@($pdSchedule.AssociatedConfigurationIds | Where-Object { $_ }).Count -gt 1) {
                    $pdNotes += "The schedule of the opening hours ('$($pdSchedule.Name)') is shared with other auto attendants."
                }
            }
            else {
                foreach ($pdKey in @('businessHours', 'afterHoursGreetingText', 'afterHoursAction', 'afterHoursTarget')) {
                    $pdLocked[$pdKey] = 'The auto attendant has no after-hours call handling.'
                }
            }
            $pdDocument = [ordered]@{ id = [string]$pdA.Identity; name = [string]$pdA.Name; values = $pdValues; locked = $pdLocked; notes = @($pdNotes); scope = $pdScope }
            Write-Host ("PDEDIT_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 6 -Compress))
            Write-Host "SUCCESS: Auto attendant read"
        }
        catch {
            Write-Host "ERROR: $_"
        }
        """;
}
