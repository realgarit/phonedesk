using System.Management.Automation;
using PhoneDesk.Services;
using PhoneDesk.Services.ScriptBuilders;

namespace PhoneDesk.IntegrationTests;

/// <summary>
/// The agents the Dashboard (and the MCP list_call_queues) counts for a call queue. Found in a live
/// migration: Teams fills a queue's Agents some time after its Users are set, so a new queue with
/// five users showed no agents. The real script runs in a real PowerShell engine against stand-ins.
/// </summary>
public sealed class DashboardAgentCountTests
{
    private const string Cmdlets = """
        function Get-CsOnlineApplicationInstance { param($ErrorAction) @() }
        function Get-CsAutoAttendant { param($ErrorAction) @() }
        function Get-MgGroup { param([switch]$All, $ErrorAction) @() }
        function Get-CsCallQueue { param($ErrorAction)
            # Created a moment ago: Users is set, Agents is still empty.
            [pscustomobject]@{
                Name = 'New CQ'; Identity = 'cq-new'; RoutingMethod = 'Attendant'; AgentAlertTime = 30
                Users = @([guid]'b1000000-0000-4000-8000-000000000001', [guid]'b2000000-0000-4000-8000-000000000002')
                Agents = @(); DistributionLists = @(); ApplicationInstances = @()
            }
            # Settled: Agents holds the user again and a member of the agent group.
            [pscustomobject]@{
                Name = 'Old CQ'; Identity = 'cq-old'; RoutingMethod = 'Attendant'; AgentAlertTime = 30
                Users = @([guid]'b1000000-0000-4000-8000-000000000001')
                Agents = @([pscustomobject]@{ ObjectId = 'b1000000-0000-4000-8000-000000000001'; OptIn = $true },
                           [pscustomobject]@{ ObjectId = 'b3000000-0000-4000-8000-000000000003'; OptIn = $true })
                DistributionLists = @([guid]'d1000000-0000-4000-8000-000000000001'); ApplicationInstances = @()
            }
            # No agents at all: still reported as such.
            [pscustomobject]@{
                Name = 'Empty CQ'; Identity = 'cq-empty'; RoutingMethod = 'Attendant'; AgentAlertTime = 30
                Users = $null; Agents = $null; DistributionLists = @(); ApplicationInstances = @()
            }
        }
        """;

    [Fact]
    public void Dashboard_CountsTheUsersOfAQueue_BeforeTeamsListsThemAsAgents_AndEachAgentOnce()
    {
        using var shell = PowerShell.Create();
        shell.AddScript(Cmdlets).Invoke();
        shell.Commands.Clear();
        shell.AddScript(new DashboardScriptBuilder().GetRetrieveTenantTopologyCommand()).Invoke();
        Assert.True(shell.Streams.Error.Count == 0, string.Join("; ", shell.Streams.Error.Select(error => error.ToString())));
        var output = string.Join("\n", shell.Streams.Information.Select(record => record.MessageData?.ToString()));
        Assert.DoesNotContain("TOPERR", output, StringComparison.Ordinal);

        var queues = new TenantTopologyAssembler().Assemble(output, DateTimeOffset.UnixEpoch).CallQueues
            .ToDictionary(queue => queue.Identity);

        Assert.Equal(
            new[] { "b1000000-0000-4000-8000-000000000001", "b2000000-0000-4000-8000-000000000002" },
            queues["cq-new"].AgentObjectIds);
        Assert.False(queues["cq-new"].HasNoAgents);
        Assert.Equal(
            new[] { "b1000000-0000-4000-8000-000000000001", "b3000000-0000-4000-8000-000000000003" },
            queues["cq-old"].AgentObjectIds);
        Assert.Empty(queues["cq-empty"].AgentObjectIds);
        Assert.True(queues["cq-empty"].HasNoAgents);
    }
}
