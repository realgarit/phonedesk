using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using Xunit;

namespace PhoneDesk.TestShared;

/// <summary>
/// The target tenant of a migration, as stand-ins in a PowerShell session. The stand-ins take only
/// the parameters the real commands of the Microsoft Teams and Microsoft Graph modules have, with
/// their types and allowed values, so a wrong parameter name or value fails the test. They keep
/// what was created, and <see cref="Summary"/> describes it with names in place of IDs. This file
/// is compiled into both test projects, so the desktop page and the MCP tool import the same
/// package into the same tenant and must leave the same state.
/// </summary>
public static class SimulatedMigrationTarget
{
    public const string TenantId = "0c000000-0000-4000-8000-000000000003";
    public const string DomainMap = "contoso.com=fabrikam.com";

    /// <summary>The target after the import of the package of <see cref="SimulatedMigrationSource"/>, as <see cref="Summary"/> writes it.</summary>
    public const string ExpectedState = """
        SIM group Support Team [support,mail=True,security=False,types=Unified,Private,Agents of the support] members=anna@fabrikam.com
        SIM account raaa-main@fabrikam.com [Main AA account,ce933385,CH,licenses=1]
        SIM account racq-support@fabrikam.com [Support CQ account,11cd3e2e,CH,licenses=0]
        SIM account spare@fabrikam.com [Spare account,11cd3e2e,DE,licenses=0]
        SIM audio cq-welcome.mp3 [HuntGroup,29]
        SIM audio hold.wav [HuntGroup,18]
        SIM audio welcome.wav [OrgAutoAttendant,34]
        SIM schedule After Hours [Monday=08:00:00-12:00:00,13:00:00-17:00:00|Tuesday=08:00:00-1.00:00:00|complement]
        SIM schedule Christmas 2026 [fixed=25/12/2026 0:00..26/12/2026 0:00]
        SIM queue Channel CQ [AgentAlertTime=20; AllowOptOut=False; ConferenceMode=True; LanguageId=en-US; NoAgentAction=Queue; NoAgentApplyTo=AllCalls; OverflowAction=DisconnectWithBusy; OverflowThreshold=50; PresenceBasedRouting=True; RoutingMethod=LongestIdle; TimeoutAction=Forward; TimeoutActionTarget=Main AA; TimeoutThreshold=1200; UseDefaultMusicOnHold=True; WelcomeTextToSpeechPrompt=Welcome]
        SIM queue Support CQ [AgentAlertTime=30; AllowOptOut=True; CallbackEmailNotificationTarget=Support Team; CallbackOfferTextToSpeechPrompt=Drücken Sie 1 für einen Rückruf.; CallbackRequestDtmf=Tone1; ConferenceMode=True; DistributionLists=Support Team; EnableTimeoutSharedVoicemailTranscription=True; IsCallbackEnabled=True; LanguageId=de-DE; MusicOnHoldAudioFileId=hold.wav; NoAgentAction=Forward; NoAgentActionTarget=tel:+41445556677; NoAgentApplyTo=NewCalls; OboResourceAccountIds=raaa-main@fabrikam.com; OverflowAction=Forward; OverflowActionCallPriority=3; OverflowActionTarget=anna@fabrikam.com; OverflowRedirectPersonTextToSpeechPrompt=Sie werden mit Anna verbunden.; OverflowThreshold=50; PresenceBasedRouting=False; RoutingMethod=Attendant; ServiceLevelThresholdResponseTimeInSecond=20; TimeoutAction=SharedVoicemail; TimeoutActionTarget=Voicemail Box; TimeoutSharedVoicemailTextToSpeechPrompt=Bitte hinterlassen Sie eine Nachricht.; TimeoutThreshold=1200; Users=ben@fabrikam.com; WaitTimeBeforeOfferingCallbackInSecond=60; WelcomeMusicAudioFileId=cq-welcome.mp3]
        SIM attendant Main AA [de-DE,Female,W. Europe Standard Time,voice | default flow Main AA Default Call Flow{greet=audio:welcome.wav menu Main menu[Tone1=TransferCallToTarget>ApplicationEndpoint:racq-support@fabrikam.com,Tone2=TransferCallToTarget>User:anna@fabrikam.com,Tone3=TransferCallToTarget>ExternalPstn:tel:+41441112233,Tone4=TransferCallToTarget>SharedVoicemail:Voicemail Box(transcription),Tone0=TransferCallToOperator] prompts=say:Drücken Sie 1 für den Support, "2" für Anna. dialByName} | flow After hours{greet=say:Wir sind geschlossen. menu Closed[Automatic=DisconnectCall]} | flow Christmas{greet=say:Frohe Weihnachten, heute ist geschlossen. menu Christmas[Automatic=DisconnectCall]} | AfterHours@After Hours->After hours | Holiday@Christmas 2026->Christmas | operator=User:ben@fabrikam.com | authorized=anna@fabrikam.com]
        SIM attendant Night AA [en-US,Male,UTC | default flow Night AA Default Call Flow{menu Night[Automatic=TransferCallToTarget>ConfigurationEndpoint:Support CQ]} | names+Office]
        SIM link raaa-main@fabrikam.com -> Main AA [AutoAttendant,priority=2]
        SIM link racq-support@fabrikam.com -> Support CQ [CallQueue,priority=2]
        """;

    /// <summary>Writes the package of <see cref="SimulatedMigrationSource"/> into a new folder below <paramref name="parentFolder"/>.</summary>
    public static async Task<string> WritePackageAsync(string parentFolder)
    {
        using var source = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
        var result = await MigrationExport.ExportAsync(
            Reader(source),
            parentFolder,
            new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
        return result.Folder;
    }

    /// <summary>Runs a script like the app's host does and maps its result the same way.</summary>
    public static Func<string, string, Task<OperationResult<string>>> Reader(IPowerShellContextService tenant)
        => async (script, _) => PowerShellOperationResultMapper.Map(await tenant.ExecuteCommandWithDetailsAsync(script, null));

    /// <summary>What the stand-ins hold, with names in place of IDs, one object per line.</summary>
    public static async Task<string> SummaryAsync(IPowerShellContextService tenant)
    {
        var output = await tenant.ExecuteCommandAsync("Get-SimTargetSummary");
        return string.Join("\n", output.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.StartsWith("SIM ", StringComparison.Ordinal)));
    }

    public static async Task AssertExpectedStateAsync(IPowerShellContextService tenant)
    {
        var actual = await SummaryAsync(tenant);
        // A checkout with CRLF line endings (Git for Windows on a CI runner) puts \r\n into the raw string.
        Assert.True(string.Equals(ExpectedState.ReplaceLineEndings("\n"), actual, StringComparison.Ordinal), "The target holds:\n" + actual);
    }

    private static string Command(string name, IEnumerable<string> parameters)
        => "function global:" + name + " { [CmdletBinding()] param(" + string.Join(", ", parameters) + ")\n";

    // The types and allowed values of the parameters of New-CsCallQueue in MicrosoftTeams 8.1.0, so a
    // wrong value fails the test like it fails in a tenant. A parameter not named here is text.
    private static readonly Dictionary<string, string> QueueTypes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RoutingMethod"] = "[ValidateSet('Attendant', 'Serial', 'RoundRobin', 'LongestIdle')][string]",
            ["OverflowAction"] = "[ValidateSet('DisconnectWithBusy', 'Forward', 'Voicemail', 'SharedVoicemail')][string]",
            ["TimeoutAction"] = "[ValidateSet('Disconnect', 'Forward', 'Voicemail', 'SharedVoicemail')][string]",
            ["NoAgentAction"] = "[ValidateSet('Queue', 'Disconnect', 'Forward', 'Voicemail', 'SharedVoicemail')][string]",
            ["NoAgentApplyTo"] = "[ValidateSet('NewCalls', 'AllCalls')][string]",
            ["IsCallbackEnabled"] = "[Nullable[bool]]",
            ["WaitTimeBeforeOfferingCallbackInSecond"] = "[Nullable[int]]",
            ["NumberOfCallsInQueueBeforeOfferingCallback"] = "[Nullable[int]]",
            ["CallToAgentRatioThresholdBeforeOfferingCallback"] = "[Nullable[double]]",
            ["ServiceLevelThresholdResponseTimeInSecond"] = "[Nullable[int]]"
        }
        .Concat(new[] { "AgentAlertTime", "OverflowThreshold", "TimeoutThreshold", "OverflowActionCallPriority", "TimeoutActionCallPriority", "NoAgentActionCallPriority" }
            .Select(name => KeyValuePair.Create(name, "[int16]")))
        .Concat(new[] { "AllowOptOut", "ConferenceMode", "PresenceBasedRouting", "UseDefaultMusicOnHold" }
            .Concat(new[] { "Overflow", "Timeout", "NoAgent" }.SelectMany(prefix => new[] { "Enable" + prefix + "SharedVoicemailTranscription", "Enable" + prefix + "SharedVoicemailSystemPromptSuppression" }))
            .Select(name => KeyValuePair.Create(name, "[bool]")))
        .Concat(new[] { "DistributionLists", "Users", "OboResourceAccountIds", "AuthorizedUsers", "HideAuthorizedUsers" }
            .Select(name => KeyValuePair.Create(name, "[guid[]]")))
        .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static readonly string[] QueueExitParameters = new[] { "Overflow", "Timeout", "NoAgent" }
        .SelectMany(prefix => new[]
            {
                prefix + "Action", prefix + "ActionTarget", prefix + "ActionCallPriority",
                "Enable" + prefix + "SharedVoicemailTranscription", "Enable" + prefix + "SharedVoicemailSystemPromptSuppression"
            }
            .Concat(new[] { "SharedVoicemail", "Disconnect", "RedirectPerson", "RedirectVoiceApp", "RedirectPhoneNumber", "RedirectVoicemail" }
                .SelectMany(kind => new[] { prefix + kind + "TextToSpeechPrompt", prefix + kind + "AudioFilePrompt" })))
        .Concat(new[] { "OverflowThreshold", "TimeoutThreshold", "NoAgentApplyTo" })
        .ToArray();

    // New-CsCallQueue has no -Description: an import that passes one fails here like in a tenant.
    private static readonly string[] QueueParameters = new[]
        {
            "Name", "RoutingMethod", "AgentAlertTime", "AllowOptOut", "ConferenceMode", "PresenceBasedRouting", "LanguageId",
            "DistributionLists", "Users", "WelcomeTextToSpeechPrompt", "WelcomeMusicAudioFileId", "UseDefaultMusicOnHold", "MusicOnHoldAudioFileId",
            "IsCallbackEnabled", "CallbackRequestDtmf", "WaitTimeBeforeOfferingCallbackInSecond", "NumberOfCallsInQueueBeforeOfferingCallback",
            "CallToAgentRatioThresholdBeforeOfferingCallback", "CallbackOfferTextToSpeechPrompt", "CallbackOfferAudioFilePromptResourceId",
            "CallbackEmailNotificationTarget", "ServiceLevelThresholdResponseTimeInSecond", "OboResourceAccountIds", "AuthorizedUsers", "HideAuthorizedUsers"
        }
        .Concat(QueueExitParameters)
        .ToArray();

    private static IEnumerable<string> Typed(IEnumerable<string> names)
        => names.Select(name => (QueueTypes.TryGetValue(name, out var type) ? type : "[string]") + "$" + name);

    /// <summary>
    /// The stand-ins of the target tenant: Teams and Graph, connected to the same tenant. Switches
    /// that make a command fail: <c>$global:simFailAttendant</c> (the name of an auto attendant),
    /// <c>$global:simFailLink</c> (the next association fails once), <c>$global:simFailMember</c>
    /// (the ID of a user whose next addition to a group fails once) and <c>$global:simLicenseError</c>
    /// (every license assignment fails with this text), <c>$global:simUsageLag</c> (the first license
    /// assignment of each account fails for its usage location), <c>$global:simMemberReadLag</c> (group
    /// members are not read back) and <c>$global:simSwitchTenantAfterAttendant</c> (both connections move
    /// to another tenant after the first auto attendant), <c>$global:simGraphElsewhereOnce</c> (the next
    /// Graph context is of another tenant), <c>$global:simFailUpdate</c> (the next
    /// Set-CsCallQueue fails once), <c>$global:simFailQueueAfterCreate</c> and
    /// <c>$global:simFailScheduleAfterCreate</c> (the name of a call queue or schedule that is created
    /// and then throws), <c>$global:simNoIdAttendant</c> (the name of an auto attendant whose create
    /// answers without an ID), <c>$global:simTwinAttendant</c> (the name of an auto attendant whose
    /// create makes two objects of the name and then throws), <c>$global:simHiddenAttendants</c> (the
    /// names of auto attendants whose create makes the object and throws, and which no read shows until
    /// <c>$global:simRevealLate</c> is set), <c>$global:simFailAccount</c> (the sign-in name of a
    /// resource account whose create fails) and <c>$global:simFailSetAttendant</c>
    /// (the next Set-CsAutoAttendant fails once). A <see cref="CancellationTokenSource"/> in
    /// <c>Process["Cancel"]</c> is cancelled when the first auto attendant is created.
    /// </summary>
    public static string Tenant { get; } = """
        $global:simTargetTenant = '0c000000-0000-4000-8000-000000000003'
        $global:simGraphTargetTenant = '0c000000-0000-4000-8000-000000000003'
        $global:simNames = @{}
        $global:simCounter = 0
        $global:simNewId = { param($pdPrefix) $global:simCounter++; '{0}{1:D6}-0000-4000-8000-000000000000' -f $pdPrefix, $global:simCounter }
        $global:simUsers = @{
            'anna@fabrikam.com' = [pscustomobject]@{ Id = '71000000-0000-4000-8000-000000000001'; UserPrincipalName = 'anna@fabrikam.com'; UsageLocation = 'CH'; AssignedLicenses = @() }
            'ben@fabrikam.com' = [pscustomobject]@{ Id = '72000000-0000-4000-8000-000000000002'; UserPrincipalName = 'ben@fabrikam.com'; UsageLocation = 'CH'; AssignedLicenses = @() }
        }
        foreach ($pdUser in $global:simUsers.Values) { $global:simNames[$pdUser.Id] = $pdUser.UserPrincipalName }
        $global:simGroups = @([pscustomobject]@{ Id = '75000000-0000-4000-8000-000000000005'; DisplayName = 'Voicemail Box'; Members = @(); Created = $false })
        $global:simNames['75000000-0000-4000-8000-000000000005'] = 'Voicemail Box'
        $global:simAccounts = @()
        $global:simAccountLicenses = @{}
        $global:simAccountUsage = @{}
        $global:simGraphSeen = @{}
        $global:simAudioFiles = @()
        $global:simSchedules = @()
        $global:simQueues = @()
        $global:simAttendants = @()
        $global:simLinks = @()
        # The retry pause of the import: counted, not waited for.
        $global:simSlept = 0
        function global:Start-Sleep { [CmdletBinding()] param([int]$Seconds) $global:simSlept += $Seconds }
        $global:simFailAttendant = ''
        $global:simFailLink = $false
        $global:simFailMember = ''
        $global:simLicenseError = ''
        $global:simMemberReadLag = $false
        $global:simUsageLag = $false
        $global:simUsageSeen = @{}
        $global:simSwitchTenantAfterAttendant = $false
        $global:simGraphElsewhereOnce = $false
        $global:simOtherSkuConsumed = 10
        $global:simGraphLag = $false
        $global:simFailUpdate = $false
        $global:simHiddenAttendants = @()
        $global:simRevealLate = $false
        $global:simFailAccount = ''

        function global:Get-CsTenant { [CmdletBinding()] param()
            [pscustomobject]@{ TenantId = $global:simTargetTenant; DisplayName = 'Fabrikam AG'; VerifiedDomains = @([pscustomobject]@{ Name = 'fabrikam.onmicrosoft.com' }, [pscustomobject]@{ Name = 'fabrikam.com' }) }
        }
        function global:Get-MgContext { [CmdletBinding()] param()
            if ($global:simGraphElsewhereOnce) { $global:simGraphElsewhereOnce = $false; return [pscustomobject]@{ TenantId = '0b000000-0000-4000-8000-000000000002'; Account = 'admin@other.com' } }
            [pscustomobject]@{ TenantId = $global:simGraphTargetTenant; Account = 'admin@fabrikam.com' }
        }
        function global:Get-MgSubscribedSku { [CmdletBinding()] param([switch]$All)
            [pscustomobject]@{ SkuId = '440eaaa8-b3e0-484b-a8be-62870b9ba70a'; SkuPartNumber = 'PHONESYSTEM_VIRTUALUSER'; PrepaidUnits = [pscustomobject]@{ Enabled = 3 }; ConsumedUnits = 2 + @($global:simAccountLicenses.Values | Where-Object { $_ }).Count }
            [pscustomobject]@{ SkuId = '06ebc4ee-1bb5-47dd-8120-11324bc54e06'; SkuPartNumber = 'SPE_E5'; PrepaidUnits = [pscustomobject]@{ Enabled = 50 }; ConsumedUnits = $global:simOtherSkuConsumed }
        }
        function global:Get-MgUser { [CmdletBinding()] param([string]$UserId, [string[]]$Property)
            if ($global:simUsers.ContainsKey($UserId.ToLowerInvariant())) { return $global:simUsers[$UserId.ToLowerInvariant()] }
            $pdAccount = $global:simAccounts | Where-Object { $_.UserPrincipalName -eq $UserId -or $_.ObjectId -eq $UserId } | Select-Object -First 1
            if ($pdAccount) { return [pscustomobject]@{ Id = $pdAccount.ObjectId; UserPrincipalName = $pdAccount.UserPrincipalName; UsageLocation = $global:simAccountUsage[$pdAccount.ObjectId]; AssignedLicenses = @($global:simAccountLicenses[$pdAccount.ObjectId] | Where-Object { $_ } | ForEach-Object { [pscustomobject]@{ SkuId = $_ } }) } }
            throw "Resource '$UserId' does not exist or one of its queried reference-property objects are not present."
        }
        function global:Get-MgGroup { [CmdletBinding()] param([string]$GroupId, [string]$Filter, [switch]$All, [string[]]$Property)
            if ($GroupId) {
                $pdGroup = $global:simGroups | Where-Object { $_.Id -eq $GroupId } | Select-Object -First 1
                if (-not $pdGroup) { throw "Resource '$GroupId' does not exist or one of its queried reference-property objects are not present." }
                return $pdGroup
            }
            $pdName = ([regex]::Match($Filter, "^displayName eq '(.*)'$").Groups[1].Value).Replace("''", "'")
            # A new group is found by its name only after some time.
            @($global:simGroups | Where-Object { $_.DisplayName -eq $pdName -and -not ($global:simGraphLag -and $_.Created) })
        }
        function global:Get-MgGroupMember { [CmdletBinding()] param([string]$GroupId, [switch]$All)
            $pdGroup = $global:simGroups | Where-Object { $_.Id -eq $GroupId } | Select-Object -First 1
            if (-not $pdGroup) { throw "Resource '$GroupId' does not exist or one of its queried reference-property objects are not present." }
            # Graph shows a new member to a read only after some time.
            if ($global:simMemberReadLag) { return @() }
            @($pdGroup.Members | ForEach-Object { [pscustomobject]@{ Id = $_ } })
        }
        function global:Get-CsOnlineApplicationInstance { [CmdletBinding()] param([string]$Identity, [int]$ResultSize, [int]$Skip)
            if ($Skip -gt 0) { return @() }
            $global:simAccounts
        }
        function global:Get-CsAutoAttendant { [CmdletBinding()] param([string]$Identity, [string]$NameFilter, [uint32]$First, [uint32]$Skip)
            # Teams shows a new auto attendant to a read only after some time.
            $pdVisible = @($global:simAttendants | Where-Object { $global:simRevealLate -or -not $_.Hidden })
            if ($Identity) {
                $pdFound = @($pdVisible | Where-Object { $_.Identity -eq $Identity })
                if ($pdFound.Count -eq 0) { throw "The auto attendant $Identity does not exist." }
                return $pdFound[0]
            }
            @($pdVisible | Where-Object { "$($_.Name)".Contains($NameFilter) } | Select-Object -Skip $Skip | ForEach-Object { [pscustomobject]@{ Identity = $_.Identity; Name = $_.Name; LanguageId = $_.LanguageId; TimeZoneId = $_.TimeZoneId } })
        }
        function global:Get-CsCallQueue { [CmdletBinding()] param([string]$Identity, [string]$NameFilter, [int]$First, [int]$Skip)
            @($global:simQueues | Where-Object { "$($_.Name)".Contains($NameFilter) } | Select-Object -Skip $Skip | ForEach-Object { [pscustomobject]@{ Identity = $_.Identity; Name = $_.Name; LanguageId = $_.Settings['LanguageId']; RoutingMethod = $_.Settings['RoutingMethod'] } })
        }
        function global:Get-CsOnlineSchedule { [CmdletBinding()] param([string]$Id) @($global:simSchedules) }

        function global:New-MgGroup { [CmdletBinding()] param([string]$DisplayName, [string]$MailNickname, [switch]$MailEnabled, [switch]$SecurityEnabled, [string]$Description, [string[]]$GroupTypes, [string]$Visibility)
            $pdId = & $global:simNewId '76'
            $global:simGroups += @([pscustomobject]@{ Id = $pdId; DisplayName = $DisplayName; Members = @(); Created = $true; Detail = "$MailNickname,mail=$([bool]$MailEnabled),security=$([bool]$SecurityEnabled),types=$($GroupTypes -join '+'),$Visibility,$Description" })
            $global:simNames[$pdId] = $DisplayName
            [pscustomobject]@{ Id = $pdId; DisplayName = $DisplayName }
        }
        function global:New-MgGroupMember { [CmdletBinding()] param([string]$GroupId, [string]$DirectoryObjectId)
            $pdGroup = $global:simGroups | Where-Object { $_.Id -eq $GroupId }
            if (-not $pdGroup) { throw "Group $GroupId does not exist." }
            if ($global:simFailMember -and $DirectoryObjectId -eq $global:simFailMember) { $global:simFailMember = ''; throw "Simulated failure of the member $DirectoryObjectId." }
            if ($pdGroup.Members -contains $DirectoryObjectId) { throw 'One or more added object references already exist for the following modified properties: members.' }
            $pdGroup.Members += @($DirectoryObjectId)
        }
        function global:New-CsOnlineApplicationInstance { [CmdletBinding()] param([string]$UserPrincipalName, [Nullable[guid]]$ApplicationId, [string]$DisplayName)
            if ($global:simAccounts | Where-Object { $_.UserPrincipalName -eq $UserPrincipalName }) { throw "The user principal name $UserPrincipalName is in use." }
            if ($UserPrincipalName -eq $global:simFailAccount) { throw "Simulated failure: the account $UserPrincipalName cannot be created now." }
            $pdId = & $global:simNewId '77'
            $global:simAccounts += @([pscustomobject]@{ ObjectId = $pdId; UserPrincipalName = $UserPrincipalName; ApplicationId = [string]$ApplicationId; DisplayName = $DisplayName })
            $global:simNames[$pdId] = $UserPrincipalName
            [pscustomobject]@{ ObjectId = $pdId; UserPrincipalName = $UserPrincipalName }
        }
        # A new account is not visible to Graph at the first call, like in a real tenant.
        $global:simLate = {
            param($pdId)
            if (-not $global:simGraphSeen.ContainsKey($pdId)) { $global:simGraphSeen[$pdId] = $true; throw "Resource '$pdId' does not exist or one of its queried reference-property objects are not present." }
        }
        function global:Update-MgUser { [CmdletBinding()] param([string]$UserId, [string]$UsageLocation)
            & $global:simLate $UserId
            $global:simAccountUsage[$UserId] = $UsageLocation
        }
        function global:Set-MgUserLicense { [CmdletBinding()] param([string]$UserId, [hashtable[]]$AddLicenses, [string[]]$RemoveLicenses)
            & $global:simLate $UserId
            if ($global:simLicenseError) { throw $global:simLicenseError }
            # A usage location that was just set is not seen at once by the license service.
            if ($global:simUsageLag -and -not $global:simUsageSeen.ContainsKey($UserId)) { $global:simUsageSeen[$UserId] = $true; throw "License assignment cannot be done for user with invalid usage location." }
            $global:simAccountLicenses[$UserId] = @($AddLicenses | ForEach-Object { [string]([guid]$_.SkuId) })
            [pscustomobject]@{ Id = $UserId }
        }
        function global:Import-CsOnlineAudioFile { [CmdletBinding()] param([ValidateSet('OrgAutoAttendant', 'HuntGroup', 'TenantGlobal')][string]$ApplicationId, [string]$FileName, [byte[]]$Content)
            $pdId = 'audio-' + (& $global:simNewId '78')
            $global:simAudioFiles += @([pscustomobject]@{ Id = $pdId; ApplicationId = $ApplicationId; FileName = $FileName; Length = $Content.Length })
            $global:simNames[$pdId] = "$FileName"
            [pscustomobject]@{ Id = $pdId; FileName = $FileName; ApplicationId = $ApplicationId }
        }
        function global:Get-CsOnlineAudioFile { [CmdletBinding()] param([string]$Identity, [string]$ApplicationId)
            $global:simAudioFiles | Where-Object { $_.Id -eq $Identity } | ForEach-Object { [pscustomobject]@{ Id = $_.Id; FileName = $_.FileName; ApplicationId = $_.ApplicationId } }
        }
        # Teams reads a time of day: 24:00 is not one, the end of the day is 1.00:00.
        function global:New-CsOnlineTimeRange { [CmdletBinding()] param([string]$Start, [string]$End) "$([timespan]$Start)-$([timespan]$End)" }
        function global:New-CsOnlineDateTimeRange { [CmdletBinding()] param([string]$Start, [string]$End)
            foreach ($pdValue in @($Start, $End) | Where-Object { $_ }) { [datetime]::ParseExact($pdValue, 'd/M/yyyy H:mm', [cultureinfo]::InvariantCulture) | Out-Null }
            "$Start..$End"
        }
        function global:New-CsOnlineSchedule { [CmdletBinding()] param([string]$Name, [switch]$WeeklyRecurrentSchedule, $MondayHours, $TuesdayHours, $WednesdayHours, $ThursdayHours, $FridayHours, $SaturdayHours, $SundayHours, [switch]$Complement, [switch]$FixedSchedule, $DateTimeRanges)
            $pdId = & $global:simNewId '79'
            $pdParts = @()
            if ($WeeklyRecurrentSchedule) {
                foreach ($pdDay in 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday') {
                    $pdHours = Get-Variable -Name "${pdDay}Hours" -ValueOnly
                    if ($pdHours) { $pdParts += "$pdDay=$($pdHours -join ',')" }
                }
                if ($Complement) { $pdParts += 'complement' }
            }
            if ($FixedSchedule) { $pdParts += "fixed=$($DateTimeRanges -join ',')" }
            $global:simSchedules += @([pscustomobject]@{ Id = $pdId; Name = $Name; Type = $(if ($FixedSchedule) { 'Fixed' } else { 'WeeklyRecurrence' }); Detail = ($pdParts -join '|') })
            $global:simNames[$pdId] = $Name
            if ($Name -eq $global:simFailScheduleAfterCreate) { throw "Simulated failure after the schedule $Name was made." }
            [pscustomobject]@{ Id = $pdId; Name = $Name }
        }

        function global:Get-SimName { param($pdValue)
            if ($null -eq $pdValue) { return '' }
            if ($pdValue -is [System.Array]) { return (@($pdValue | ForEach-Object { Get-SimName $_ }) -join '+') }
            if ($pdValue -is [hashtable] -and $pdValue.Kind) { return Get-SimPart $pdValue }
            $pdText = [string]$pdValue
            if ($global:simNames.ContainsKey($pdText)) { return $global:simNames[$pdText] }
            $pdText
        }
        function global:Get-SimPart { param($pdPart)
            if ($null -eq $pdPart) { return '' }
            switch ($pdPart.Kind) {
                'Prompt' { if ($pdPart.Audio) { return "audio:$(Get-SimName $pdPart.Audio.Id)" } else { return "say:$($pdPart.Text)" } }
                'Entity' { return "$($pdPart.Type):$(Get-SimName $pdPart.Identity)$(if ($pdPart.Flags) { '(' + $pdPart.Flags + ')' })" }
                'Option' { return "$($pdPart.DtmfResponse)=$($pdPart.Action)$(if ($pdPart.CallTarget) { '>' + (Get-SimPart $pdPart.CallTarget) })" }
                'Menu' { return "menu $($pdPart.Name)[$((@($pdPart.MenuOptions) | Where-Object { $_ } | ForEach-Object { Get-SimPart $_ }) -join ',')]$(if ($pdPart.Prompts) { ' prompts=' + ((@($pdPart.Prompts) | ForEach-Object { Get-SimPart $_ }) -join ',') })$(if ($pdPart.DialByName) { ' dialByName' })" }
                'Flow' { return "flow $($pdPart.Name){$(if ($pdPart.Greetings) { 'greet=' + ((@($pdPart.Greetings) | ForEach-Object { Get-SimPart $_ }) -join ',') + ' ' })$(Get-SimPart $pdPart.Menu)}" }
                'Link' { return "$($pdPart.Type)@$(Get-SimName $pdPart.ScheduleId)->$($pdPart.FlowName)$(if ($pdPart.Disabled) { ' off' })" }
                'Scope' { return "scope=$(Get-SimName $pdPart.GroupIds)" }
            }
            [string]$pdPart
        }
        $global:simFlows = @{}
        function global:New-CsAutoAttendantPrompt { [CmdletBinding()] param([string]$TextToSpeechPrompt, $AudioFilePrompt, [ValidateSet('None', 'TextToSpeech', 'AudioFile')][string]$ActiveType)
            @{ Kind = 'Prompt'; Text = $TextToSpeechPrompt; Audio = $AudioFilePrompt }
        }
        function global:New-CsAutoAttendantCallableEntity { [CmdletBinding()] param([string]$Identity,
            [ValidateSet('User', 'OrganizationalAutoAttendant', 'HuntGroup', 'ApplicationEndpoint', 'ExternalPstn', 'SharedVoicemail', 'ConfigurationEndpoint', 'Voicemail')][string]$Type,
            [switch]$EnableTranscription, [switch]$EnableSharedVoicemailSystemPromptSuppression, [int16]$CallPriority, [string]$SharedVoicemailHistoryTemplateId)
            $pdFlags = @()
            if ($EnableTranscription) { $pdFlags += 'transcription' }
            if ($EnableSharedVoicemailSystemPromptSuppression) { $pdFlags += 'noSystemPrompt' }
            if ($CallPriority) { $pdFlags += "priority=$CallPriority" }
            @{ Kind = 'Entity'; Identity = $Identity; Type = $Type; Flags = ($pdFlags -join ',') }
        }
        function global:New-CsAutoAttendantMenuOption { [CmdletBinding()] param(
            [ValidateSet('TransferCallToOperator', 'DisconnectCall', 'TransferCallToTarget', 'Announcement', 'MainlineAttendantFlow', 'AgentsAndQueues')][string]$Action,
            [ValidateSet('Tone0', 'Tone1', 'Tone2', 'Tone3', 'Tone4', 'Tone5', 'Tone6', 'Tone7', 'Tone8', 'Tone9', 'ToneStar', 'TonePound', 'Automatic')][string]$DtmfResponse,
            [string[]]$VoiceResponses, $CallTarget, $Prompt, [string]$Description)
            if ($Action -eq 'TransferCallToTarget' -and -not $CallTarget) { throw 'TransferCallToTarget needs a call target.' }
            @{ Kind = 'Option'; Action = $Action; DtmfResponse = $DtmfResponse; CallTarget = $CallTarget }
        }
        function global:New-CsAutoAttendantMenu { [CmdletBinding()] param([string]$Name, $MenuOptions, $Prompts, [switch]$EnableDialByName, [ValidateSet('None', 'ByName', 'ByExtension')][string]$DirectorySearchMethod)
            @{ Kind = 'Menu'; Name = $Name; MenuOptions = $MenuOptions; Prompts = $Prompts; DialByName = [bool]$EnableDialByName }
        }
        function global:New-CsAutoAttendantCallFlow { [CmdletBinding()] param([string]$Name, $Menu, $Greetings, [switch]$ForceListenMenuEnabled)
            $pdId = & $global:simNewId '7a'
            $global:simFlows[$pdId] = $Name
            [pscustomobject]@{ Id = $pdId; Part = @{ Kind = 'Flow'; Name = $Name; Menu = $Menu; Greetings = $Greetings } }
        }
        function global:New-CsAutoAttendantCallHandlingAssociation { [CmdletBinding()] param([ValidateSet('AfterHours', 'Holiday')][string]$Type, [string]$ScheduleId, [string]$CallFlowId, [switch]$Disable)
            if (-not $global:simFlows.ContainsKey($CallFlowId)) { throw "The call flow $CallFlowId does not exist." }
            @{ Kind = 'Link'; Type = $Type; ScheduleId = $ScheduleId; FlowName = $global:simFlows[$CallFlowId]; Disabled = [bool]$Disable }
        }
        function global:New-CsAutoAttendantDialScope { [CmdletBinding()] param([switch]$GroupScope, [string[]]$GroupIds)
            @{ Kind = 'Scope'; GroupIds = $GroupIds }
        }
        function global:New-CsAutoAttendant { [CmdletBinding()] param([string]$Name, [string]$LanguageId, [string]$VoiceId, [string]$TimeZoneId, $DefaultCallFlow, $CallFlows, $CallHandlingAssociations, $Operator, [switch]$EnableVoiceResponse, $InclusionScope, $ExclusionScope, [guid[]]$AuthorizedUsers, [guid[]]$HideAuthorizedUsers, [string]$UserNameExtension)
            if ($Name -eq $global:simFailAttendant) { throw "Simulated failure of $Name." }
            if ($global:simFailSecondOfName -and @($global:simAttendants | Where-Object { $_.Name -eq $Name }).Count -gt 0) { throw 'Simulated failure: the service is not available.' }
            # A client that gives up waiting while the import runs.
            if ($global:pdProcess['Cancel']) { $global:pdProcess['Cancel'].Cancel() }
            $pdId = & $global:simNewId '7b'
            $pdParts = @("$LanguageId,$VoiceId,$TimeZoneId$(if ($EnableVoiceResponse) { ',voice' })")
            $pdParts += 'default ' + (Get-SimPart $DefaultCallFlow.Part)
            foreach ($pdFlow in @($CallFlows)) { if ($pdFlow) { $pdParts += Get-SimPart $pdFlow.Part } }
            foreach ($pdLink in @($CallHandlingAssociations)) { if ($pdLink) { $pdParts += Get-SimPart $pdLink } }
            if ($Operator) { $pdParts += 'operator=' + (Get-SimPart $Operator) }
            if ($InclusionScope) { $pdParts += 'include ' + (Get-SimPart $InclusionScope) }
            if ($ExclusionScope) { $pdParts += 'exclude ' + (Get-SimPart $ExclusionScope) }
            if ($AuthorizedUsers) { $pdParts += 'authorized=' + (Get-SimName $AuthorizedUsers) }
            $pdHidden = $Name -in $global:simHiddenAttendants
            $global:simAttendants += @([pscustomobject]@{ Identity = $pdId; Name = $Name; LanguageId = $LanguageId; TimeZoneId = $TimeZoneId; Detail = ($pdParts -join ' | '); UserNameExtension = 'None'; Hidden = $pdHidden })
            $global:simNames[$pdId] = $Name
            if ($pdHidden) { throw 'Simulated failure: the service is not available.' }
            if ($Name -eq $global:simTwinAttendant) {
                $pdTwin = & $global:simNewId '7b'
                $global:simAttendants += @([pscustomobject]@{ Identity = $pdTwin; Name = $Name; LanguageId = $LanguageId; TimeZoneId = $TimeZoneId; Detail = 'twin'; UserNameExtension = 'None' })
                $global:simNames[$pdTwin] = $Name
                throw "Simulated failure after two auto attendants $Name were made."
            }
            if ($Name -eq $global:simNoIdAttendant) { return $null }
            # MicrosoftTeams 8.1.0 passes -UserNameExtension on to the inner Get-CsAutoAttendantStatus,
            # which does not know it: the auto attendant exists and the call still fails.
            if ($PSBoundParameters.ContainsKey('UserNameExtension') -or $Name -eq $global:simFailAttendantAfterCreate) {
                throw "A parameter cannot be found that matches parameter name 'UserNameExtension'."
            }
            # Another profile signs in to another tenant while the import runs.
            if ($global:simSwitchTenantAfterAttendant) { $global:simTargetTenant = '0b000000-0000-4000-8000-000000000002'; $global:simGraphTargetTenant = '0b000000-0000-4000-8000-000000000002' }
            [pscustomobject]@{ Identity = $pdId; Name = $Name }
        }
        function global:Set-CsAutoAttendant { [CmdletBinding()] param($Instance)
            if ($global:simFailSetAttendant) { $global:simFailSetAttendant = $false; throw 'Simulated failure: the service is not available.' }
            $pdStored = @($global:simAttendants | Where-Object { $_.Identity -eq $Instance.Identity })
            if ($pdStored.Count -eq 0) { throw "The auto attendant $($Instance.Identity) does not exist." }
            $pdStored[0].UserNameExtension = [string]$Instance.UserNameExtension
        }
        # An account that serves nothing has no association, and Teams reports an error whose text is
        # not known: the stand-in uses a text the import cannot recognise.
        function global:Get-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param([string]$Identity)
            $pdLink = $global:simLinks | Where-Object { $_.Id -eq $Identity } | Select-Object -First 1
            if ($pdLink) { return $pdLink }
            Write-Error "Correlation id for this request : 00000000-0000-0000-0000-000000000000. The request could not be completed (code 7)."
        }
        function global:New-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param([string[]]$Identities, [string]$ConfigurationId, [ValidateSet('AutoAttendant', 'CallQueue')][string]$ConfigurationType, [int16]$CallPriority)
            if ($global:simFailLink) { $global:simFailLink = $false; throw 'Simulated failure of the association.' }
            foreach ($pdId in $Identities) {
                if ($global:simLinks | Where-Object { $_.Id -eq $pdId }) { throw "The resource account $pdId is associated already." }
                $global:simLinks += @([pscustomobject]@{ Id = $pdId; ConfigurationId = $ConfigurationId; ConfigurationType = $ConfigurationType; CallPriority = $CallPriority })
            }
        }

        function global:Get-SimTargetSummary {
            foreach ($pdGroup in @($global:simGroups | Where-Object { $_.Created } | Sort-Object DisplayName)) {
                Write-Output "SIM group $($pdGroup.DisplayName) [$($pdGroup.Detail)] members=$(Get-SimName @($pdGroup.Members))"
            }
            foreach ($pdAccount in @($global:simAccounts | Sort-Object UserPrincipalName)) {
                Write-Output "SIM account $($pdAccount.UserPrincipalName) [$($pdAccount.DisplayName),$($pdAccount.ApplicationId.Substring(0, 8)),$($global:simAccountUsage[$pdAccount.ObjectId]),licenses=$(@($global:simAccountLicenses[$pdAccount.ObjectId] | Where-Object { $_ }).Count)]"
            }
            foreach ($pdAudio in @($global:simAudioFiles | Sort-Object FileName)) { Write-Output "SIM audio $($pdAudio.FileName) [$($pdAudio.ApplicationId),$($pdAudio.Length)]" }
            foreach ($pdSchedule in @($global:simSchedules | Sort-Object Name)) { Write-Output "SIM schedule $($pdSchedule.Name) [$($pdSchedule.Detail)]" }
            foreach ($pdQueue in @($global:simQueues | Sort-Object Name)) {
                $pdText = @($pdQueue.Settings.Keys | Sort-Object | ForEach-Object { "$_=$(Get-SimName $pdQueue.Settings[$_])" }) -join '; '
                Write-Output "SIM queue $($pdQueue.Name) [$pdText]"
            }
            foreach ($pdAttendant in @($global:simAttendants | Sort-Object Name)) {
                $pdExtension = if ($pdAttendant.UserNameExtension -and $pdAttendant.UserNameExtension -ne 'None') { " | names+$($pdAttendant.UserNameExtension)" } else { '' }
                Write-Output "SIM attendant $($pdAttendant.Name) [$($pdAttendant.Detail)$pdExtension]"
            }
            foreach ($pdLink in @($global:simLinks | Sort-Object { Get-SimName $_.Id })) {
                Write-Output "SIM link $(Get-SimName $pdLink.Id) -> $(Get-SimName $pdLink.ConfigurationId) [$($pdLink.ConfigurationType)$(if ($pdLink.CallPriority) { ',priority=' + $pdLink.CallPriority })]"
            }
        }
        """
        + "\n" + Command("New-CsCallQueue", Typed(QueueParameters)) + """
            $pdId = & $global:simNewId '7c'
            $pdSettings = [ordered]@{}
            foreach ($pdKey in $PSBoundParameters.Keys) { if ($pdKey -notin 'Name', 'ErrorAction') { $pdSettings[$pdKey] = $PSBoundParameters[$pdKey] } }
            $global:simQueues += @([pscustomobject]@{ Identity = $pdId; Name = $Name; Settings = $pdSettings })
            $global:simNames[$pdId] = $Name
            if ($Name -eq $global:simFailQueueAfterCreate) { throw "Simulated failure after the call queue $Name was made." }
            [pscustomobject]@{ Identity = $pdId; Name = $Name }
        }
        """
        + "\n" + Command("Set-CsCallQueue", Typed(new[] { "Identity" }.Concat(QueueParameters))) + """
            $pdQueue = $global:simQueues | Where-Object { $_.Identity -eq $Identity }
            if (-not $pdQueue) { throw "The call queue $Identity does not exist." }
            if ($global:simFailUpdate) { $global:simFailUpdate = $false; throw "Simulated failure of the update of $Identity." }
            foreach ($pdKey in $PSBoundParameters.Keys) { if ($pdKey -notin 'Identity', 'ErrorAction') { $pdQueue.Settings[$pdKey] = $PSBoundParameters[$pdKey] } }
        }
        """;
}
