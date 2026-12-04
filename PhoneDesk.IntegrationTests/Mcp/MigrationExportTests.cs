using System.Text.Json;
using PhoneDesk.Mcp;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using PhoneDesk.TestShared;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// The export of a migration package. The read scripts run in a real PowerShell engine against
/// stand-ins with the property names of the Microsoft Teams objects, through a read-only server:
/// a script the read-only check refuses would fail the export.
/// </summary>
public sealed class MigrationExportTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static McpTestHost Source(SimulatedTenantPowerShell tenant, string? sessionTenant = null)
    {
        var host = new McpTestHost(powerShell: tenant, readOnly: true).Connected();
        host.Get<ISessionManager>().UpdateTenantInfo(sessionTenant ?? SimulatedMigrationSource.TenantId, "Contoso AG");
        return host;
    }

    private static string[] Packages(McpTestHost host)
    {
        var folder = host.Get<McpEnvironment>().MigrationDirectory;
        return Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder) : Array.Empty<string>();
    }

    [Fact]
    public async Task Export_WritesThePhoneSystemOfTheTenantWithItsAudioFiles()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = Source(tenant);

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        Assert.True(result.TryGetProperty("success", out var success) && success.GetBoolean(), result.ToString());
        var folder = result.GetProperty("folder").GetString()!;
        Assert.Equal(folder, Assert.Single(Packages(host)));
        Assert.StartsWith(MigrationPackage.FolderPrefix + "0a000000-", Path.GetFileName(folder));
        Assert.Equal(SimulatedMigrationSource.TenantId, result.GetProperty("sourceTenant").GetProperty("tenantId").GetString());
        Assert.Equal(2, result.GetProperty("contents").GetProperty("autoAttendants").GetInt32());
        Assert.Equal(3, result.GetProperty("contents").GetProperty("audioFilesDownloaded").GetInt32());
        Assert.Equal(10, result.GetProperty("openPointCount").GetInt32());
        SimulatedMigrationSource.AssertExpectedPackage(folder);

        var document = MigrationPackage.ReadFolder(folder);

        // The auto attendant with everything a caller hears and every place a call can go.
        var main = document.AutoAttendants.Single(attendant => attendant.Id == SimulatedMigrationSource.MainAttendant);
        Assert.Equal(("de-DE", "W. Europe Standard Time", "Female", true), (main.LanguageId, main.TimeZoneId, main.VoiceId, main.VoiceResponseEnabled));
        Assert.Equal((SimulatedMigrationSource.Ben, "User"), (main.Operator!.Id, main.Operator.Type));
        var flow = main.DefaultCallFlow!;
        Assert.True(flow.ForceListenMenuEnabled);
        var greeting = Assert.Single(flow.Greetings);
        Assert.Equal(("AudioFile", "aa-audio-1", "welcome.wav"), (greeting.Type, greeting.AudioFile!.Id, greeting.AudioFile.FileName));
        Assert.Equal("Drücken Sie 1 für den Support, \"2\" für Anna.", Assert.Single(flow.Menu!.Prompts).Text);
        Assert.Equal(("Main menu", true, "ByName"), (flow.Menu.Name, flow.Menu.DialByNameEnabled, flow.Menu.DirectorySearchMethod));
        Assert.Equal(new[] { "Tone1", "Tone2", "Tone3", "Tone4", "Tone0" }, flow.Menu.Options.Select(option => option.DtmfResponse));
        Assert.Equal("tel:+41441112233", flow.Menu.Options[2].CallTarget!.Id);
        Assert.True(flow.Menu.Options[3].CallTarget!.EnableTranscription);
        Assert.Null(flow.Menu.Options[1].CallTarget!.EnableTranscription);
        Assert.Equal("TransferCallToOperator", flow.Menu.Options[4].Action);
        Assert.Null(flow.Menu.Options[4].CallTarget);
        Assert.Equal(new[] { "After hours", "Christmas" }, main.CallFlows.Select(item => item.Name));
        var holiday = main.CallHandlingAssociations.Single(link => link.Type == "Holiday");
        Assert.Equal((SimulatedMigrationSource.HolidaySchedule, "f0000000-0000-4000-8000-000000000003", true, 2), (holiday.ScheduleId, holiday.CallFlowId, holiday.Enabled, holiday.Priority));
        Assert.Equal(("GroupScope", SimulatedMigrationSource.GoneGroup), (main.InclusionScope!.Type, Assert.Single(main.InclusionScope.GroupIds)));
        Assert.Null(main.ExclusionScope);
        Assert.Equal(new[] { SimulatedMigrationSource.Anna, SimulatedMigrationSource.GoneUser }, main.AuthorizedUsers);
        Assert.Equal("True", main.OtherSettings["MainlineAttendantEnabled"]);
        Assert.Empty(document.AutoAttendants.Single(attendant => attendant.Id == SimulatedMigrationSource.NightAttendant).OtherSettings);

        // The call queue was read by its ID: the list of the stand-in has no settings.
        var queue = document.CallQueues.Single(item => item.Id == SimulatedMigrationSource.SupportQueue);
        Assert.Equal(("Attendant", 30, true, true, false, "First level"), (queue.RoutingMethod, queue.AgentAlertTime, queue.AllowOptOut, queue.ConferenceMode, queue.PresenceBasedRouting, queue.Description));
        Assert.Equal(new[] { new MigrationAgent(SimulatedMigrationSource.Anna, true), new MigrationAgent(SimulatedMigrationSource.Ben, false) }, queue.Agents);
        Assert.Equal(("cq-audio-1", "cq-welcome.mp3"), (queue.WelcomeMusic!.Id, queue.WelcomeMusic.FileName));
        Assert.False(queue.UseDefaultMusicOnHold);
        Assert.Equal("cq-audio-2", queue.MusicOnHold!.Id);
        Assert.Equal((50, "Forward", SimulatedMigrationSource.Anna, "User", 3), (queue.Overflow.Threshold, queue.Overflow.Action, queue.Overflow.Target!.Id, queue.Overflow.Target.Type, queue.Overflow.CallPriority));
        Assert.Equal(new[] { "Disconnect", "RedirectPerson" }, queue.Overflow.Prompts.Keys);
        Assert.Equal("cq-audio-broken", queue.Overflow.Prompts["Disconnect"].AudioFile!.Id);
        Assert.Equal("Sie werden mit Anna verbunden.", queue.Overflow.Prompts["RedirectPerson"].Text);
        Assert.Equal((1200, "SharedVoicemail", "Mailbox", true, false), (queue.Timeout.Threshold, queue.Timeout.Action, queue.Timeout.Target!.Type, queue.Timeout.EnableSharedVoicemailTranscription, queue.Timeout.SuppressSharedVoicemailSystemPrompt));
        Assert.Equal("Bitte hinterlassen Sie eine Nachricht.", queue.Timeout.Prompts["SharedVoicemail"].Text);
        Assert.Equal((null, "Forward", "tel:+41445556677", "NewCalls"), (queue.NoAgent.Threshold, queue.NoAgent.Action, queue.NoAgent.Target!.Id, queue.NoAgentApplyTo));
        Assert.Equal(SimulatedMigrationSource.AttendantAccount, Assert.Single(queue.OboResourceAccountIds));
        Assert.Equal((true, "Tone1", 60, "Drücken Sie 1 für einen Rückruf."), (queue.Callback.Enabled, queue.Callback.RequestDtmf, queue.Callback.WaitTimeBeforeOfferingInSecond, queue.Callback.OfferText));
        Assert.Equal(20, queue.ServiceLevelThresholdResponseTimeInSecond);
        Assert.Equal("team-1", queue.OtherSettings["ShiftsTeamId"]);
        Assert.Equal("19:channel@thread.tacv2", document.CallQueues.Single(item => item.Id == SimulatedMigrationSource.ChannelQueue).ChannelId);

        // The end of a day is 24:00, and a closed day has no ranges.
        var hours = document.Schedules.Single(schedule => schedule.Id == SimulatedMigrationSource.HoursSchedule);
        Assert.Equal(new MigrationTimeRange("08:00", "24:00"), Assert.Single(hours.WeeklyHours["Tuesday"]));
        Assert.Empty(hours.WeeklyHours["Sunday"]);
        Assert.Equal(7, hours.WeeklyHours.Count);
        Assert.True(hours.ComplementEnabled);
        Assert.Equal(SimulatedMigrationSource.MainAttendant, Assert.Single(hours.UsedBy));

        // Resource accounts: the call priority only of an account that serves an object.
        var account = document.ResourceAccounts.Single(item => item.Id == SimulatedMigrationSource.AttendantAccount);
        Assert.True(account.IsAutoAttendant);
        Assert.Equal(("+41441110000", "DirectRouting", 2, "CH"), (account.PhoneNumber, account.PhoneNumberType, account.CallPriority, account.UsageLocation));
        Assert.Equal("PHONESYSTEM_VIRTUALUSER", Assert.Single(account.Licenses).SkuPartNumber);
        var spare = document.ResourceAccounts.Single(item => item.Id == SimulatedMigrationSource.SpareAccount);
        Assert.True(spare.IsCallQueue);
        Assert.Null(spare.CallPriority);
        Assert.Empty(spare.Licenses);

        // Groups with their members; a member that is a user is a user of the package, a device is not.
        var group = document.Groups.Single(item => item.Id == SimulatedMigrationSource.SupportGroup);
        Assert.Equal(("Support Team", "support", "Unified", true), (group.DisplayName, group.MailNickname, Assert.Single(group.GroupTypes), group.MailEnabled));
        Assert.Equal(3, group.MemberIds.Count);
        Assert.Equal("carla@contoso.com", document.Users.Single(user => user.Id == SimulatedMigrationSource.Carla).UserPrincipalName);
        Assert.False(document.Users.Single(user => user.Id == SimulatedMigrationSource.Ben).AccountEnabled);
        Assert.DoesNotContain(document.Users, user => user.Id.StartsWith("f1", StringComparison.Ordinal));
        var gone = document.Users.Single(user => user.Id == SimulatedMigrationSource.GoneUser);
        Assert.False(gone.Found);

        // Audio: each file once, with the application it belongs to and who uses it.
        var welcome = document.AudioFiles.Single(file => file.Id == "aa-audio-1");
        Assert.Equal((AudioFiles.AutoAttendant, "welcome.wav", "audio/autoattendant-aa-audio-1.wav"), (welcome.Application, welcome.FileName, welcome.PackageFile));
        Assert.Equal(MigrationPackage.AutoAttendantType + ":" + SimulatedMigrationSource.MainAttendant, Assert.Single(welcome.UsedBy));
        Assert.Equal(64, welcome.Sha256.Length);
        var broken = document.AudioFiles.Single(file => file.Id == "cq-audio-broken");
        Assert.False(broken.Downloaded);
        Assert.Contains("cannot be downloaded", broken.Error);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(folder, MigrationPackage.AudioFolder)).Length);

        // Every open point says what to do, in words.
        var points = document.OpenPoints.ToDictionary(point => point.Code + ":" + point.ObjectId + ":" + point.Detail, point => point.Message);
        Assert.Contains("A number is not copied", points[$"{MigrationPackage.PhoneNumberNotCopied}:{SimulatedMigrationSource.AttendantAccount}:+41441110000"]);
        Assert.Contains("Auto attendant 'Main AA' names the user", points[$"{MigrationPackage.UserNotFound}:{SimulatedMigrationSource.MainAttendant}:{SimulatedMigrationSource.GoneUser}"]);
        Assert.Contains("tel:+41445556677", points[$"{MigrationPackage.ExternalNumber}:{SimulatedMigrationSource.SupportQueue}:tel:+41445556677"]);
        Assert.Contains("MainlineAttendantEnabled", points[$"{MigrationPackage.SettingsNotMigrated}:{SimulatedMigrationSource.MainAttendant}:MainlineAttendantEnabled"]);
        Assert.All(document.OpenPoints, point => Assert.Contains(point.Code, MigrationPackage.OpenPointCodes));

        // Nothing but reads and downloads was sent, and no value of the tenant is script text.
        Assert.All(tenant.Executed, script => Assert.Null(ReadOnlyScriptCheck.FindRefusal(script)));
        Assert.DoesNotContain(tenant.Executed, script => script.Contains(folder, StringComparison.OrdinalIgnoreCase) || script.Contains(SimulatedMigrationSource.Anna, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Export_WritesThePackage_WhenTheClientGaveUpWaiting()
    {
        // A client that stops waiting does not stop the export: session_status names the package.
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = Source(tenant);
        using var client = new CancellationTokenSource();
        await client.CancelAsync();

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: client.Token));

        Assert.True(result.TryGetProperty("success", out var success) && success.GetBoolean(), result.ToString());
        var status = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationExport");
        Assert.Equal(("written", result.GetProperty("folder").GetString()), (status.GetProperty("state").GetString(), status.GetProperty("folder").GetString()));
    }

    [Fact]
    public async Task Package_OfVersion343_WithItsEmptyErrorFields_StillOpens()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = Source(tenant);
        var folder = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation)).GetProperty("folder").GetString()!;
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(folder, MigrationPackage.FileName)))!;
        // 3.43 wrote an "error" that was always empty on every user and group.
        foreach (var item in json["users"]!.AsArray().Concat(json["groups"]!.AsArray()))
        {
            item!["error"] = string.Empty;
        }

        var document = MigrationPackage.Deserialize(json.ToJsonString());

        Assert.Equal(4, document.Users.Count);
        Assert.DoesNotContain("\"error\"", MigrationPackage.Serialize(new MigrationPackageDocument { Source = document.Source, Users = document.Users, Groups = document.Groups }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_StopsWithoutAPackage_WhenTeamsAndGraphAreConnectedToDifferentTenants()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant + $"\n$global:simGraphTenant = '{SimulatedMigrationSource.OtherTenantId}'");
        using var host = Source(tenant);

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        var error = result.GetProperty("error").GetString();
        Assert.Contains("did not all come from one tenant", error);
        Assert.Contains(SimulatedMigrationSource.OtherTenantId, error);
        Assert.Empty(Packages(host));
        // The audio files were not asked for: the export stopped before the first download.
        Assert.DoesNotContain(tenant.Executed, script => script.Contains("Export-CsOnlineAudioFile", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Export_StopsWithoutAPackage_WhenTheSessionIsConnectedToAnotherTenantThanTheOneThatWasRead()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = Source(tenant, sessionTenant: SimulatedMigrationSource.OtherTenantId);

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        Assert.Contains("is not the tenant this session is connected to", result.GetProperty("error").GetString());
        Assert.Empty(Packages(host));
    }

    [Theory]
    [InlineData("function global:Get-CsOnlineSchedule { throw 'The service is busy.' }", "The service is busy.")]
    [InlineData("function global:Get-CsCallQueue { param($Identity, $First, $Skip) if ($Identity) { throw 'Access denied.' }; [pscustomobject]@{ Identity = 'c1000000-0000-4000-8000-000000000001'; Name = 'Support CQ' } }", "Access denied.")]
    [InlineData("function global:Get-CsOnlineApplicationInstance { Write-Warning 'Only the first 100 results are shown.' }", "Only the first 100 results are shown.")]
    [InlineData("function global:Get-MgContext { $null }", "Microsoft Graph connection could not be read")]
    // Only an object that no longer exists is left out with an open point; a throttled or refused lookup stops the export.
    [InlineData("function global:Get-MgUser { param($UserId, $Property) throw 'Too many requests.' }", "Too many requests.")]
    [InlineData("function global:Get-MgGroup { param($GroupId, $Property) throw 'Insufficient privileges.' }", "Insufficient privileges.")]
    [InlineData("function global:Get-MgGroupMember { param($GroupId, [switch]$All) throw 'Request timed out.' }", "Request timed out.")]
    [InlineData("function global:Get-CsCallQueue { param($Identity, $First, $Skip) Write-Warning 'The agents could not be read completely.'; [pscustomobject]@{ Identity = 'c1000000-0000-4000-8000-000000000001'; Name = 'Support CQ' } }", "The agents could not be read completely.")]
    [InlineData("function global:Get-CsOnlineApplicationInstanceAssociation { param($Identity) throw 'The association could not be read.' }", "The association could not be read.")]
    [InlineData("function global:Get-CsPhoneNumberAssignment { param($AssignedPstnTargetId) throw 'The number could not be read.' }", "The number could not be read.")]
    public async Task Export_StopsWithoutAPackage_WhenAReadFailsOrWarns(string fault, string expected)
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant + "\n" + fault);
        using var host = Source(tenant);

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        Assert.Contains(expected, result.GetProperty("error").GetString());
        Assert.Empty(Packages(host));
        var export = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationExport");
        Assert.Equal("failed", export.GetProperty("state").GetString());
        Assert.Contains(expected, export.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Export_LeavesNoFolder_WhenTheDownloadOfTheAudioFilesFailsAsAWhole()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        // The tenant of the connection changes before the downloads: they are not from the tenant that was read.
        tenant.StandIn(
            script => script.Contains("Export-CsOnlineAudioFile", StringComparison.Ordinal),
            $"Write-Host 'PDMIGRATE_JSON: {{\"tenantId\":\"{SimulatedMigrationSource.OtherTenantId}\",\"files\":[]}}'");
        using var host = Source(tenant);

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        Assert.Contains("did not all come from one tenant", result.GetProperty("error").GetString());
        Assert.Empty(Packages(host));
    }

    [Fact]
    public void ReadScripts_Fail_WhenTeamsReturnsTheSamePageAgain()
    {
        // A cmdlet that ignores -Skip returns the same hundred objects for every page.
        const string sameHundred = """
            function Get-CsTenant { [pscustomobject]@{ TenantId = '0a000000-0000-4000-8000-000000000001'; DisplayName = 'Contoso AG'; VerifiedDomains = @() } }
            $global:pdCalls = 0
            function Get-CsAutoAttendant { [CmdletBinding()] param($First, $Skip)
                $global:pdCalls++
                1..100 | ForEach-Object { [pscustomobject]@{ Identity = "aa-$_"; Name = "AA $_"; DefaultCallFlow = $null; CallFlows = @() } }
            }
            """;

        var output = McpHolidayCallHandlingTests.RunPowerShell(sameHundred, MigrationExport.GetReadAutoAttendantsCommand(), "Write-Host \"calls=$global:pdCalls\"");

        // A list that cannot be read completely is no list: no package holds the first hundred only.
        Assert.Contains("The list cannot be read completely", output);
        Assert.DoesNotContain("SUCCESS: Auto attendants read", output);
        Assert.DoesNotContain(MigrationExport.JsonMarker, output);
        Assert.Contains("calls=2", output);
    }

    [Fact]
    public void ReadScripts_KeepOnlyObjects_WhenTheModuleWritesTextIntoThePipeline()
    {
        const string textBesideTheObject = """
            function Get-CsTenant { [pscustomobject]@{ TenantId = '0a000000-0000-4000-8000-000000000001'; DisplayName = 'Contoso AG'; VerifiedDomains = @() } }
            function Get-CsAutoAttendant { [CmdletBinding()] param($First, $Skip)
                'Correlation id for this request : 5f0c0000-0000-4000-8000-000000000001'
                [pscustomobject]@{ Identity = 'aa-1'; Name = 'Main AA'; DefaultCallFlow = $null; CallFlows = @() }
            }
            """;

        var output = McpHolidayCallHandlingTests.RunPowerShell(textBesideTheObject, MigrationExport.GetReadAutoAttendantsCommand());

        Assert.Contains("SUCCESS: Auto attendants read", output);
        var json = output.Split('\n').Single(line => line.StartsWith(MigrationExport.JsonMarker, StringComparison.Ordinal))[MigrationExport.JsonMarker.Length..];
        var item = Assert.Single(JsonDocument.Parse(json).RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("aa-1", item.GetProperty("id").GetString());
    }

    [Fact]
    public async Task Package_IsRefused_WhenItIsNotTheOneThatWasExported()
    {
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = Source(tenant);
        var folder = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation)).GetProperty("folder").GetString()!;
        var file = Path.Combine(folder, MigrationPackage.FileName);
        var json = File.ReadAllText(file);

        // A field this version does not know, another kind of document, a later version.
        Assert.Contains("cannot be read", Assert.Throws<InvalidDataException>(() => MigrationPackage.Deserialize(json.Replace("\"callQueues\":", "\"voiceApps\": [], \"callQueues\":", StringComparison.Ordinal))).Message);
        Assert.Contains("not a PhoneDesk migration package", Assert.Throws<InvalidDataException>(() => MigrationPackage.Deserialize(json.Replace(MigrationPackageDocument.DocumentKind, "phonedesk.topology", StringComparison.Ordinal))).Message);
        Assert.Contains("schema version 2", Assert.Throws<InvalidDataException>(() => MigrationPackage.Deserialize(json.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal))).Message);
        Assert.Contains("does not name the tenant", Assert.Throws<InvalidDataException>(() => MigrationPackage.Deserialize(json.Replace(SimulatedMigrationSource.TenantId, "contoso", StringComparison.Ordinal))).Message);

        // An audio file that was changed, and one that is gone.
        var audio = Path.Combine(folder, MigrationPackage.AudioFolder, "callqueue-cq-audio-2.wav");
        File.WriteAllText(audio, "RIFF-music-on-hole");
        Assert.Contains("is not the one that was exported", Assert.Throws<InvalidDataException>(() => MigrationPackage.ReadFolder(folder)).Message);
        File.Delete(audio);
        Assert.Contains("is missing", Assert.Throws<InvalidDataException>(() => MigrationPackage.ReadFolder(folder)).Message);

        // A document that names a file outside its folder reads nothing there.
        var outside = MigrationPackage.Deserialize(json.Replace("audio/callqueue-cq-audio-2.wav", "../../outside.wav", StringComparison.Ordinal));
        Assert.Contains(MigrationPackage.VerifyFiles(outside, folder), problem => problem.Contains("outside the package", StringComparison.Ordinal));
        Assert.Contains("holds no migration-package.json", Assert.Throws<InvalidDataException>(() => MigrationPackage.ReadFolder(Path.Combine(folder, MigrationPackage.AudioFolder))).Message);
    }

    [Fact]
    public async Task TheServerThatChanges_ExportsTheSamePackage()
    {
        // The export is not bound to the read-only mode: the same tool on the other server writes the same package.
        using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        using var host = new McpTestHost(powerShell: tenant).Connected();
        host.Get<ISessionManager>().UpdateTenantInfo(SimulatedMigrationSource.TenantId, "Contoso AG");

        var result = McpTestHost.Parse(await host.Tool<MigrationTools>().ExportMigrationPackage(cancellationToken: Cancellation));

        var folder = result.GetProperty("folder").GetString()!;
        SimulatedMigrationSource.AssertExpectedPackage(folder);
        Assert.Equal(10, result.GetProperty("openPoints").GetArrayLength());
        Assert.False(result.GetProperty("openPointsTruncated").GetBoolean());

        // A client that gave up waiting finds the package through session_status.
        var export = McpTestHost.Parse(host.Tool<SessionTools>().SessionStatus()).GetProperty("migrationExport");
        Assert.Equal("written", export.GetProperty("state").GetString());
        Assert.Equal(folder, export.GetProperty("folder").GetString());
    }
}
