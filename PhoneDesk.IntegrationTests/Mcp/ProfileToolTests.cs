using System.Text.Json;
using PhoneDesk.Mcp;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.Services.Interfaces;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// Customer profiles through the MCP tools: a switch swaps the configuration, sets the expected
/// tenant, and counts only the sign-ins the profile made itself.
/// </summary>
public sealed class ProfileToolTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Switch_SwapsTheConfigurationSetsTheExpectedTenantAndSignsOut()
    {
        using var host = new McpTestHost().Connected().Configured();
        var tools = host.Tool<ProfileTools>();
        var store = host.Get<ConfigurationStore>();

        // The configuration of the first customer becomes a profile.
        var created = McpTestHost.Parse(tools.Save("Contoso", "contoso.com", "admin@contoso.com"));
        Assert.True(created.GetProperty("created").GetBoolean());
        Assert.False(created.GetProperty("profile").GetProperty("inUse").GetBoolean());
        await tools.Switch("Contoso", Cancellation);

        // The second customer: another configuration, saved as its own profile.
        store.Patch(new Dictionary<string, JsonElement> { ["general.customer"] = McpTestHost.Json("fabrikam") });
        McpTestHost.Parse(tools.Save("Fabrikam", "fabrikam.com"));
        // The same name again updates that profile; it does not make a second one.
        var updated = McpTestHost.Parse(tools.Save("Fabrikam", "other.com"));
        Assert.False(updated.GetProperty("created").GetBoolean());
        Assert.Equal("other.com", updated.GetProperty("profile").GetProperty("expectedTenant").GetString());

        // Back on Contoso the edit above belongs to Contoso; the switch to Fabrikam keeps it there.
        host.Connected();
        var switched = McpTestHost.Parse(await tools.Switch("Fabrikam", Cancellation));
        Assert.Equal("Fabrikam", switched.GetProperty("activeProfile").GetProperty("name").GetString());
        Assert.Equal("fabrikam", store.Variables.Customer);
        Assert.Equal("other.com", host.Get<TenantConnectionService>().Identity.Expectation.Tenant);
        // The profile has its own session: the connection of the customer before is not used for this one.
        var fabrikamId = host.Get<TenantProfileService>().Find("Fabrikam")!.Id;
        Assert.Equal(fabrikamId, host.PowerShell.SessionKey);
        Assert.False(switched.GetProperty("teamsConnected").GetBoolean());
        Assert.False(host.Get<TenantConnectionService>().IsReady);
        Assert.Contains("fabrikam", host.Get<TenantProfileService>().Find("Contoso")!.ConfigurationJson);

        var listed = McpTestHost.Parse(tools.List());
        Assert.Equal("Fabrikam", listed.GetProperty("activeProfile").GetString());
        Assert.Equal(2, listed.GetProperty("profiles").GetArrayLength());

        Assert.Contains("no profile", McpTestHost.Parse(await tools.Switch("Nobody", Cancellation)).GetProperty("error").GetString());
        // The profile in use is not removed.
        Assert.Contains("in use", McpTestHost.Parse(tools.Delete("Fabrikam")).GetProperty("error").GetString());
        Assert.Equal("Contoso", McpTestHost.Parse(tools.Delete("Contoso")).GetProperty("deleted").GetString());
        Assert.Equal(1, McpTestHost.Parse(tools.List()).GetProperty("profiles").GetArrayLength());
    }

    [Fact]
    public async Task ARestartedServerChecksTheSignInsAgainstTheProfileInUse()
    {
        var directory = Path.Combine(Path.GetTempPath(), "phonedesk-profile-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var host = new McpTestHost(dataDirectory: directory, keepDataDirectory: true).Connected().Configured())
            {
                var tools = host.Tool<ProfileTools>();
                tools.Save("Contoso", "contoso.com", "admin@contoso.com");
                await tools.Switch("Contoso", Cancellation);

                // Switching to the profile in use keeps the edits made since: nothing older is loaded.
                host.Get<ConfigurationStore>().Patch(new Dictionary<string, JsonElement> { ["general.customerGroupName"] = McpTestHost.Json("hotline") });
                host.Connected();
                var again = McpTestHost.Parse(await tools.Switch("Contoso", Cancellation));
                Assert.True(again.GetProperty("alreadyInUse").GetBoolean());
                Assert.False(again.GetProperty("signedOut").GetBoolean());
                Assert.Equal("hotline", host.Get<ConfigurationStore>().Variables.CustomerGroupName);
                Assert.True(host.Get<TenantConnectionService>().IsReady);
                Assert.Contains("hotline", host.Get<TenantProfileService>().Find("Contoso")!.ConfigurationJson);
            }

            // A new server on the same data: the expected tenant is in place before the first sign-in.
            using var restarted = new McpTestHost(dataDirectory: directory, keepDataDirectory: true);
            var expectation = restarted.Get<TenantConnectionService>().Identity.Expectation;
            Assert.Equal("contoso.com", expectation.Tenant);
            Assert.Equal("admin@contoso.com", expectation.Account);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>What the identity read answers while the whole server is signed in to Contoso.</summary>
    private static string ContosoIdentity => TenantIdentity.JsonMarker + JsonSerializer.Serialize(new
    {
        teamsTenantId = McpTestHost.TenantId,
        teamsTenantName = "Contoso AG",
        teamsDomains = new[] { "contoso.com" },
        graphTenantId = McpTestHost.TenantId,
        graphAccount = "admin@contoso.com"
    });

    /// <summary>A server with the profile Contoso in use and signed in through connect_teams and connect_graph.</summary>
    private static async Task<McpTestHost> ContosoSignedInAsync()
    {
        var host = new McpTestHost().Configured();
        host.Get<ISessionManager>().UpdateModulesChecked(true);
        var commands = host.Get<IPowerShellCommandService>();
        var tools = host.Tool<ProfileTools>();
        tools.Save("Contoso", "contoso.com");
        // This profile names no organization: only the record of who signed in can stop it.
        tools.Save("Fabrikam");
        await tools.Switch("Contoso", Cancellation);
        host.PowerShell.Respond(
            commands.GetConnectTeamsCommand(),
            $"Connected to tenant: Contoso AG ({McpTestHost.TenantId})\nSUCCESS: Connected to Microsoft Teams");
        host.PowerShell.Respond(commands.GetConnectGraphWithTokenCommand("test-token"), "SUCCESS: Connected to Microsoft Graph");
        // The modules keep one sign-in for the whole server: every session reads this identity from now on.
        host.PowerShell.Respond(TenantIdentity.GetReadCommand(), ContosoIdentity);
        var signIn = host.Tool<SessionTools>();
        Assert.True(McpTestHost.Parse(await signIn.ConnectTeams(cancellationToken: Cancellation)).GetProperty("success").GetBoolean());
        Assert.True(McpTestHost.Parse(await signIn.ConnectGraph(cancellationToken: Cancellation)).GetProperty("success").GetBoolean());
        Assert.True(host.Get<TenantConnectionService>().IsReady);
        return host;
    }

    [Fact]
    public async Task ASignInOfAnotherProfile_IsNotUsedAfterASwitch()
    {
        using var host = await ContosoSignedInAsync();
        var tools = host.Tool<ProfileTools>();

        var switched = McpTestHost.Parse(await tools.Switch("Fabrikam", Cancellation));

        // The sign-ins of Contoso are in place, and Fabrikam expects no organization. Before, the
        // server counted them as the connections of Fabrikam.
        Assert.False(switched.GetProperty("teamsConnected").GetBoolean());
        Assert.False(switched.GetProperty("graphConnected").GetBoolean());
        Assert.Equal("Contoso AG", switched.GetProperty("signInOfOtherProfile").GetProperty("teamsTenant").GetString());
        Assert.Equal("admin@contoso.com", switched.GetProperty("signInOfOtherProfile").GetProperty("graphAccount").GetString());
        Assert.Equal(2, switched.GetProperty("identityProblems").GetArrayLength());
        Assert.Contains("connect_teams, then connect_graph", switched.GetProperty("next").GetString());
        Assert.False(host.Get<TenantConnectionService>().IsReady);

        var executedBefore = host.PowerShell.Executed.Count;
        var read = McpTestHost.Parse(await host.Tool<TenantReadTools>().ListAutoAttendants(cancellationToken: Cancellation));
        Assert.Contains("Nothing is sent to the tenant", read.GetProperty("error").GetString());
        Assert.Contains("not made for the profile in use", read.GetProperty("error").GetString());
        Assert.Equal(executedBefore, host.PowerShell.Executed.Count);

        // Nobody signed in since: back on Contoso its own sign-ins are still the ones in place.
        var back = McpTestHost.Parse(await tools.Switch("Contoso", Cancellation));
        Assert.True(back.GetProperty("teamsConnected").GetBoolean());
        Assert.True(back.GetProperty("graphConnected").GetBoolean());
        Assert.Equal("Contoso AG", back.GetProperty("tenant").GetString());
        Assert.True(host.Get<TenantConnectionService>().IsReady);
        Assert.False(back.TryGetProperty("signInOfOtherProfile", out _));
        Assert.False(back.TryGetProperty("identityProblems", out _));
    }

    [Fact]
    public async Task ASwitchThatCannotReadTheConnections_SendsNothingUntilTheyAreKnown()
    {
        using var host = await ContosoSignedInAsync();
        var tools = host.Tool<ProfileTools>();
        // The read fails, for example because the session of the profile cannot load the module.
        host.PowerShell.Respond(TenantIdentity.GetReadCommand(), "ERROR: Failed to read the identity of the connections: no module");

        var switched = McpTestHost.Parse(await tools.Switch("Fabrikam", Cancellation));

        // The sign-ins of Contoso can still be in place, so "not connected" alone is not safe to assume.
        Assert.False(switched.GetProperty("teamsConnected").GetBoolean());
        Assert.Equal(TenantIdentity.IdentityUnknown, Assert.Single(host.Get<TenantIdentityGuard>().Problems).Code);
        var read = McpTestHost.Parse(await host.Tool<TenantReadTools>().ListAutoAttendants(cancellationToken: Cancellation));
        Assert.Contains("Nothing is sent to the tenant", read.GetProperty("error").GetString());

        // A sign-out of both services ends it: no sign-in is in place then.
        await host.Tool<SessionTools>().Disconnect(Cancellation);
        Assert.Empty(host.Get<TenantIdentityGuard>().Problems);
        // And the sign-ins of Contoso are gone for Contoso too.
        host.PowerShell.Respond(TenantIdentity.GetReadCommand(), ContosoIdentity);
        var back = McpTestHost.Parse(await tools.Switch("Contoso", Cancellation));
        Assert.False(back.GetProperty("teamsConnected").GetBoolean());
        Assert.Equal("Contoso AG", back.GetProperty("signInOfOtherProfile").GetProperty("teamsTenant").GetString());
    }

    [Fact]
    public async Task APlanMadeForOneProfileIsNotAppliedToAnother()
    {
        using var host = new McpTestHost().Connected().Configured();
        var profiles = host.Tool<ProfileTools>();
        profiles.Save("Contoso", "contoso.com");
        profiles.Save("Fabrikam", "fabrikam.com");
        await profiles.Switch("Contoso", Cancellation);
        host.Connected();
        var plan = McpTestHost.Parse(await host.Tool<GuidedSetupTools>().RunStep(1, cancellationToken: Cancellation));

        await profiles.Switch("Fabrikam", Cancellation);
        host.Connected();
        var executedBefore = host.PowerShell.Executed.Count;
        var refused = McpTestHost.Parse(await host.Tool<GuidedSetupTools>().RunStep(1, plan.GetProperty("planId").GetString(), Cancellation));

        Assert.Contains("Another profile was taken into use", refused.GetProperty("error").GetString());
        Assert.Equal(executedBefore, host.PowerShell.Executed.Count);
    }

    [Fact]
    public async Task APlanNamesTheTenantItIsFor()
    {
        using var host = new McpTestHost().Connected().Configured();
        host.Get<ISessionManager>().UpdateTenantInfo(McpTestHost.TenantId, "Contoso AG");

        var plan = McpTestHost.Parse(await host.Tool<GuidedSetupTools>().RunStep(1, cancellationToken: Cancellation));

        Assert.Equal($"Contoso AG ({McpTestHost.TenantId})", plan.GetProperty("tenant").GetString());
    }
}
