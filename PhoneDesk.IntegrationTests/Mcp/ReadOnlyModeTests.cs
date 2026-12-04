using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using PhoneDesk.Mcp;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using PhoneDesk.TestShared;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// The read-only server, the source side of a migration between two tenants: it offers no tool
/// that changes, makes no plan, runs no changing script, and does not take up the customer
/// profile of the server that changes.
/// </summary>
public sealed class ReadOnlyModeTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The tool names as the protocol lists them, built the way the server builds them.</summary>
    private static List<string> Offered(bool readOnly)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcpServer().WithPhoneDeskTools(new TenantAccessMode(readOnly));
        using var provider = services.BuildServiceProvider();
        return provider.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void ReadOnlyServer_OffersTheTenantReadsTheExportAndTheSignInsAndNothingElse()
    {
        var all = McpToolCatalog.All();
        // Every tool named for the read-only server exists and is marked as reading.
        foreach (var name in McpToolCatalog.ReadOnlyServerTools)
        {
            Assert.True(all.Single(item => item.Tool.Name == name).Tool.ReadOnly, name);
        }

        var offered = Offered(readOnly: true);

        Assert.Equal(
            McpToolCatalog.ReadOnlyServerTools.Concat(McpToolCatalog.SignInTools).OrderBy(name => name, StringComparer.Ordinal),
            offered);
        Assert.Equal(28, offered.Count);
        Assert.Contains("export_migration_package", offered);
        Assert.Contains("session_status", offered);
        Assert.Contains("list_call_queues", offered);
        Assert.Contains("holiday_call_handling", offered);
        Assert.Contains("backup_tenant", offered);
        foreach (var changing in new[]
                 {
                     "create_call_queue", "create_auto_attendant", "delete_call_queue", "edit_call_queue", "bulk_setup",
                     "guided_setup_run_step", "import_audio_file", "rename_holiday_schedule", "retire_holiday_schedules",
                     "set_phone_number_assignment", "rollback_setup_run", "switch_profile", "configuration_update",
                     // Reading tools of the server that changes: setup, configuration, profiles, holiday catalogs.
                     "guided_setup_preview", "bulk_setup_template", "configuration_get", "list_profiles", "swiss_holidays", "created_objects"
                 })
        {
            Assert.DoesNotContain(changing, offered);
        }

        // The server that changes offers every tool.
        Assert.Equal(all.Select(item => item.Tool.Name!), Offered(readOnly: false));
    }

    [Fact]
    public async Task ReadOnlyServer_ReadsMakesNoPlanAndRunsNoChangingScript()
    {
        using var host = new McpTestHost(readOnly: true).Connected().Configured();

        var status = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus());
        Assert.Equal("readOnly", status.GetProperty("mode").GetString());
        Assert.Contains("only reads", status.GetProperty("role").GetString());

        // A read reaches the tenant.
        var queues = McpTestHost.Parse(await host.Tool<TenantReadTools>().ListCallQueues(cancellationToken: Cancellation));
        Assert.False(queues.TryGetProperty("error", out _), queues.ToString());
        Assert.NotEmpty(host.PowerShell.Executed);

        // A change tool, if it were called all the same: refused before a plan exists.
        var executedBefore = host.PowerShell.Executed.Count;
        var refused = McpTestHost.Parse(await host.Tool<ProvisioningTools>().CreateM365Group(cancellationToken: Cancellation));
        Assert.Equal(TenantAccessMode.ReadOnlyServerRefusal, refused.GetProperty("error").GetString());
        Assert.False(refused.TryGetProperty("planId", out _));
        Assert.Equal(executedBefore, host.PowerShell.Executed.Count);

        // A changing script that reaches the host by any other way is not run.
        var script = host.Get<IPowerShellCommandService>().GetCreateM365GroupCommand("ttgrp-contoso-reception");
        var result = await host.Get<IPowerShellContextService>().ExecuteCommandWithDetailsAsync(script, null, null, Cancellation);
        Assert.True(result.HadErrors);
        Assert.True(TenantAccessMode.IsRefusal(result.Output), result.Output);
        Assert.DoesNotContain(script, host.PowerShell.Executed);

        using var normal = new McpTestHost().Connected().Configured();
        Assert.Equal("readWrite", McpTestHost.Parse(normal.Tool<SessionTools>().SessionStatus()).GetProperty("mode").GetString());
    }

    [Fact]
    public async Task ReadOnlyServer_DoesNotTakeUpTheProfileOfTheServerThatChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), "phonedesk-read-only-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var host = new McpTestHost(dataDirectory: directory, keepDataDirectory: true).Connected().Configured())
            {
                var tools = host.Tool<ProfileTools>();
                tools.Save("Contoso", "contoso.com", "admin@contoso.com");
                await tools.Switch("Contoso", Cancellation);
            }

            // The same data folder, read-only: the tenant this server reads is another customer's.
            using var readOnly = new McpTestHost(dataDirectory: directory, keepDataDirectory: true, readOnly: true);
            var expectation = readOnly.Get<TenantConnectionService>().Identity.Expectation;
            Assert.True(string.IsNullOrEmpty(expectation.Tenant));
            Assert.True(string.IsNullOrEmpty(expectation.Account));
            Assert.Equal(string.Empty, readOnly.Get<IPowerShellContextService>().SessionKey);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void ReadOnlyServer_KeepsItsFilesApartFromTheServerThatChanges()
    {
        Assert.NotEqual(
            new McpEnvironment(null, skipBackup: false, allowDeleteExisting: false, readOnly: true).DataDirectory,
            new McpEnvironment(null, skipBackup: false, allowDeleteExisting: false).DataDirectory);
    }

    [Fact]
    public async Task ReadOnlyHost_RunsAReadAndLeavesTheTenantAsItIs_InARealEngine()
    {
        using var tenant = new SimulatedTenantPowerShell();
        using var host = new ReadOnlyPowerShellContextService(tenant);
        var before = await SimulatedTenant.ReadStateAsync(host, Cancellation);

        // The edit script of the Edit Settings page, built from a real check of the simulated tenant.
        var queue = ObjectEdit.Parse(EditObjectKind.CallQueue, (await host.ExecuteCommandWithDetailsAsync(
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, SimulatedTenant.QueueId), null, null, Cancellation)).Output);
        var change = ObjectEdit.GetApplyCommand(ObjectEdit.Assess(queue, new Dictionary<string, string?> { ["routingMethod"] = "Serial" }));
        var executed = tenant.Executed.Count;

        var refused = await host.ExecuteCommandWithDetailsAsync(change, null, null, Cancellation);
        var text = await host.ExecuteCommandAsync("Set-CsCallQueue -Identity " + SimulatedTenant.QueueId + " -RoutingMethod Serial", Cancellation);

        Assert.True(refused.HadErrors);
        Assert.True(TenantAccessMode.IsRefusal(refused.Output), refused.Output);
        Assert.True(TenantAccessMode.IsRefusal(Assert.Single(refused.Errors).Message));
        Assert.True(TenantAccessMode.IsRefusal(text), text);
        // The result names the command that is not allowed.
        Assert.Contains("'Set-CsCallQueue'", text);
        // Nothing reached the engine, and the tenant holds what it held.
        Assert.Equal(executed, tenant.Executed.Count);
        Assert.Equal(before, await SimulatedTenant.ReadStateAsync(host, Cancellation));
    }
}
