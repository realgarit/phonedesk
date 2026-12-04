namespace PhoneDesk.Operations;

/// <summary>
/// A check at the start of a script that changes a tenant: the script reads which tenant Microsoft
/// Teams and Microsoft Graph are connected to, and stops before its first change when that is not
/// the tenant the change was planned for. The check runs in the same PowerShell session and at the
/// same moment as the change, so a sign-in that changed after the plan cannot send the change to
/// another tenant.
/// </summary>
public static class TenantFence
{
    /// <summary>The marker of the line a script prints when it stops at the check.</summary>
    public const string Marker = "PDFENCE:";

    /// <summary>
    /// Puts the check in front of a script. Only a tenant ID (a GUID) is written into the script text.
    /// </summary>
    public static string Wrap(string script, string expectedTenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        return Check(expectedTenantId) + Environment.NewLine + script;
    }

    /// <summary>The check alone: it ends the script with an error when a connection is to another tenant.</summary>
    public static string Check(string expectedTenantId)
    {
        if (!Guid.TryParse(expectedTenantId?.Trim(), out var tenant))
        {
            throw new ArgumentException("The expected tenant must be a tenant ID (a GUID).", nameof(expectedTenantId));
        }

        return Template.Replace("__TENANT__", tenant.ToString("D"), StringComparison.Ordinal);
    }

    /// <summary>True when the output shows that the script stopped at the check and changed nothing.</summary>
    public static bool Stopped(string? output)
        => output is not null && output.Contains(Marker, StringComparison.Ordinal);

    // The reads are outside every try block of the script that follows: an error here ends the
    // whole script. A connection that cannot be read counts as the wrong tenant.
    private const string Template = """
        $pdFenceExpected = '__TENANT__'
        $pdFenceTeams = ''
        try { $pdFenceTeams = [string](Get-CsTenant -ErrorAction Stop).TenantId } catch { $pdFenceTeams = '' }
        if ($pdFenceTeams -ne $pdFenceExpected) {
            Write-Host "PDFENCE: Microsoft Teams is connected to '$pdFenceTeams', not to the tenant this change was planned for ($pdFenceExpected). Nothing was changed."
            throw "ERROR: The change did not run: Microsoft Teams is not connected to the tenant it was planned for."
        }
        $pdFenceGraph = ''
        try { $pdFenceContext = Get-MgContext -ErrorAction Stop; if ($pdFenceContext) { $pdFenceGraph = [string]$pdFenceContext.TenantId } } catch { $pdFenceGraph = '' }
        if ($pdFenceGraph -ne $pdFenceExpected) {
            Write-Host "PDFENCE: Microsoft Graph is connected to '$pdFenceGraph', not to the tenant this change was planned for ($pdFenceExpected). Nothing was changed."
            throw "ERROR: The change did not run: Microsoft Graph is not connected to the tenant it was planned for."
        }
        """;
}
