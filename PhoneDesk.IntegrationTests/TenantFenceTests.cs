using PhoneDesk.IntegrationTests.Mcp;
using PhoneDesk.Operations;

namespace PhoneDesk.IntegrationTests;

/// <summary>
/// The check in front of a script that changes a tenant: it reads, in the session and at the
/// moment of the change, which tenant Microsoft Teams and Microsoft Graph are connected to, and
/// the change runs only when both are the tenant it was planned for. Runs in a real PowerShell
/// engine against stand-ins for the two read commands.
/// </summary>
public sealed class TenantFenceTests
{
    private const string Planned = "aaaaaaaa-1111-2222-3333-444444444444";
    private const string Other = "bbbbbbbb-1111-2222-3333-444444444444";

    /// <summary>The body of a change: it records that it ran.</summary>
    private const string Change = "$global:pdChanged = $true\nWrite-Host 'SUCCESS: changed'";

    private static string Connections(string? teams, string? graph)
        => "$global:pdChanged = $false\n" +
           (teams is null
               ? "function global:Get-CsTenant { [CmdletBinding()] param() throw 'You must call the Connect-MicrosoftTeams cmdlet before calling any other cmdlets.' }\n"
               : "function global:Get-CsTenant { [CmdletBinding()] param() [pscustomobject]@{ TenantId = [guid]'" + teams + "' } }\n") +
           (graph is null
               ? "function global:Get-MgContext { [CmdletBinding()] param() return $null }\n"
               : "function global:Get-MgContext { [CmdletBinding()] param() [pscustomobject]@{ TenantId = '" + graph + "' } }\n");

    /// <summary>Runs the fenced change and returns what it wrote, with a last line that says whether the body ran.</summary>
    private static string Run(string? teams, string? graph)
        => McpHolidayCallHandlingTests.RunPowerShell(
            Connections(teams, graph),
            "try { " + TenantFence.Wrap(Change, Planned.ToUpperInvariant()) + " } catch { Write-Host \"STOPPED: $_\" }",
            "Write-Host \"BODY RAN: $global:pdChanged\"");

    [Fact]
    public void TheChangeRunsWhenBothConnectionsAreToThePlannedTenant()
    {
        var output = Run(Planned, Planned);

        Assert.Contains("SUCCESS: changed", output);
        Assert.Contains("BODY RAN: True", output);
        Assert.False(TenantFence.Stopped(output));
    }

    [Theory]
    [InlineData(Other, Planned, "Microsoft Teams is connected to '" + Other + "'")]
    [InlineData(Planned, Other, "Microsoft Graph is connected to '" + Other + "'")]
    [InlineData(null, Planned, "Microsoft Teams is connected to ''")]
    [InlineData(Planned, null, "Microsoft Graph is connected to ''")]
    public void TheChangeStopsBeforeItsFirstLineWhenAConnectionIsToAnotherTenantOrMissing(string? teams, string? graph, string expected)
    {
        var output = Run(teams, graph);

        Assert.True(TenantFence.Stopped(output), output);
        Assert.Contains(expected, output);
        Assert.Contains("Nothing was changed.", output);
        Assert.Contains("BODY RAN: False", output);
        Assert.DoesNotContain("SUCCESS: changed", output);
    }

    [Theory]
    [InlineData("contoso.com")]
    [InlineData("x'; Remove-CsCallQueue -Identity y; '")]
    [InlineData("")]
    public void OnlyATenantIdGoesIntoTheScript(string tenant)
        => Assert.Throws<ArgumentException>(() => TenantFence.Wrap(Change, tenant));
}
