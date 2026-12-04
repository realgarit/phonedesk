namespace PhoneDesk.Operations;

/// <summary>
/// Says whether this process may change a tenant. A read-only process signs in to a tenant and
/// reads it, and refuses every script that could change it. It is the source side of a migration
/// between two tenants: the tenant that is only read gets its own process, so no command for the
/// target tenant can reach it.
/// </summary>
public sealed record TenantAccessMode(bool ReadOnly)
{
    /// <summary>The start argument of the desktop app that makes its window read-only.</summary>
    public const string DesktopArgument = "--read-only";

    /// <summary>The environment variable that makes the desktop app read-only, for a start without arguments.</summary>
    public const string DesktopVariable = "PHONEDESK_READ_ONLY";

    /// <summary>The marker at the start of the result of a script that was refused.</summary>
    public const string RefusedMarker = "ERROR: Read-only mode:";

    /// <summary>What a read-only MCP server answers when a change is asked for.</summary>
    public const string ReadOnlyServerRefusal =
        "This PhoneDesk server is read-only: it reads a tenant and changes nothing. No plan was made and nothing was sent. " +
        "Make the change with the PhoneDesk server that is not read-only, connected to the tenant you want to change.";

    public static TenantAccessMode ReadWrite { get; } = new(false);

    /// <summary>The mode as both heads report it.</summary>
    public string Name => ReadOnly ? "readOnly" : "readWrite";

    /// <summary>The result text for a script that was not run.</summary>
    public static string Refused(string reason)
        => $"{RefusedMarker} this PhoneDesk process only reads a tenant and did not run the script. Nothing was sent. Reason: {reason}";

    /// <summary>True when the text is the result of a script the read-only mode refused.</summary>
    public static bool IsRefusal(string? output)
        => output is not null && output.Contains(RefusedMarker, StringComparison.Ordinal);

    /// <summary>Reads a switch value the way both heads do: "1" or "true".</summary>
    public static bool IsSwitchedOn(string? value)
        => string.Equals(value?.Trim(), "1", StringComparison.Ordinal) ||
           string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The mode of a desktop start: read-only with the start argument or the environment variable.</summary>
    public static TenantAccessMode ForDesktop(IEnumerable<string>? arguments, string? variableValue)
        => new((arguments ?? []).Any(argument => string.Equals(argument?.Trim(), DesktopArgument, StringComparison.OrdinalIgnoreCase)) ||
               IsSwitchedOn(variableValue));
}
