using System.Text;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using Xunit;

namespace PhoneDesk.TestShared;

/// <summary>
/// The target tenant of a migration, as stand-ins in a PowerShell session. The stand-ins of the
/// create commands take only the parameters the real commands of the Microsoft Teams and Microsoft
/// Graph modules have, so a wrong parameter name fails the test. They keep what was created, and
/// <see cref="Summary"/> describes it with names in place of IDs. This file is compiled into both
/// test projects, so the desktop page and the MCP tool import the same package into the same
/// tenant and must leave the same state.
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
        SIM audio cq-welcome.mp3 [HuntGroup,29]
        SIM audio hold.wav [HuntGroup,18]
        SIM audio welcome.wav [OrgAutoAttendant,34]
        SIM schedule After Hours [Monday=08:00-12:00,13:00-17:00|Tuesday=08:00-24:00|complement]
        SIM schedule Christmas 2026 [fixed=25/12/2026 0:00..26/12/2026 0:00]
        SIM queue Channel CQ [AgentAlertTime=20; AllowOptOut=False; ConferenceMode=True; LanguageId=en-US; NoAgentAction=QueueCall; NoAgentApplyTo=AllCalls; OverflowAction=DisconnectWithBusy; OverflowThreshold=50; PresenceBasedRouting=True; RoutingMethod=LongestIdle; TimeoutAction=Disconnect; TimeoutThreshold=1200; UseDefaultMusicOnHold=True; WelcomeTextToSpeechPrompt=Welcome]
        SIM queue Support CQ [AgentAlertTime=30; AllowOptOut=True; CallbackEmailNotificationTarget=Support Team; CallbackOfferTextToSpeechPrompt=Drücken Sie 1 für einen Rückruf.; CallbackRequestDtmf=Tone1; ConferenceMode=True; Description=First level; DistributionLists=Support Team; EnableTimeoutSharedVoicemailTranscription=True; IsCallbackEnabled=True; LanguageId=de-DE; MusicOnHoldAudioFileId=hold.wav; NoAgentAction=Forward; NoAgentActionTarget=tel:+41445556677; NoAgentApplyTo=NewCalls; OboResourceAccountIds=raaa-main@fabrikam.com; OverflowAction=Forward; OverflowActionCallPriority=3; OverflowActionTarget=anna@fabrikam.com; OverflowRedirectPersonTextToSpeechPrompt=Sie werden mit Anna verbunden.; OverflowThreshold=50; PresenceBasedRouting=False; RoutingMethod=Attendant; ServiceLevelThresholdResponseTimeInSecond=20; TimeoutAction=SharedVoicemail; TimeoutActionTarget=Voicemail Box; TimeoutSharedVoicemailTextToSpeechPrompt=Bitte hinterlassen Sie eine Nachricht.; TimeoutThreshold=1200; Users=ben@fabrikam.com; WaitTimeBeforeOfferingCallbackInSecond=60; WelcomeMusicAudioFileId=cq-welcome.mp3]
        SIM attendant Main AA [de-DE,Female,W. Europe Standard Time,voice | default flow Main AA Default Call Flow{greet=audio:welcome.wav menu Main menu[Tone1=TransferCallToTarget>ApplicationEndpoint:racq-support@fabrikam.com,Tone2=TransferCallToTarget>User:anna@fabrikam.com,Tone3=TransferCallToTarget>ExternalPstn:tel:+41441112233,Tone4=TransferCallToTarget>SharedVoicemail:Voicemail Box(transcription),Tone0=TransferCallToOperator] prompts=say:Drücken Sie 1 für den Support, "2" für Anna. dialByName} | flow After hours{greet=say:Wir sind geschlossen. menu Closed[Automatic=DisconnectCall]} | flow Christmas{greet=say:Frohe Weihnachten, heute ist geschlossen. menu Christmas[Automatic=DisconnectCall]} | AfterHours@After Hours->After hours | Holiday@Christmas 2026->Christmas | operator=User:ben@fabrikam.com | authorized=anna@fabrikam.com]
        SIM attendant Night AA [en-US,Male,UTC | default flow Night AA Default Call Flow{menu Night[Automatic=TransferCallToTarget>ConfigurationEndpoint:Support CQ]}]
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

    private static string Command(string name, params string[] parameters)
    {
        var builder = new StringBuilder();
        builder.Append("function global:").Append(name).Append(" { [CmdletBinding()] param(")
            .Append(string.Join(", ", parameters.Select(parameter => parameter.StartsWith("[switch]", StringComparison.Ordinal) ? parameter : "$" + parameter)))
            .Append(")\n");
        return builder.ToString();
    }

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

    private static readonly string[] QueueParameters = new[]
        {
            "Name", "Description", "RoutingMethod", "AgentAlertTime", "AllowOptOut", "ConferenceMode", "PresenceBasedRouting", "LanguageId",
            "DistributionLists", "Users", "WelcomeTextToSpeechPrompt", "WelcomeMusicAudioFileId", "UseDefaultMusicOnHold", "MusicOnHoldAudioFileId",
            "IsCallbackEnabled", "CallbackRequestDtmf", "WaitTimeBeforeOfferingCallbackInSecond", "NumberOfCallsInQueueBeforeOfferingCallback",
            "CallToAgentRatioThresholdBeforeOfferingCallback", "CallbackOfferTextToSpeechPrompt", "CallbackOfferAudioFilePromptResourceId",
            "CallbackEmailNotificationTarget", "ServiceLevelThresholdResponseTimeInSecond", "OboResourceAccountIds", "AuthorizedUsers", "HideAuthorizedUsers"
        }
        .Concat(QueueExitParameters)
        .ToArray();

    /// <summary>The stand-ins of the target tenant: Teams and Graph, connected to the same tenant.</summary>
    public static string Tenant { get; } = """
        $global:simTargetTenant = '0c000000-0000-4000-8000-000000000003'
        $global:simGraphTargetTenant = '0c000000-0000-4000-8000-000000000003'
        $global:simNames = @{}
        $global:simCounter = 0
        $global:simNewId = { param($pdPrefix) $global:simCounter++; '{0}{1:D7}-0000-4000-8000-000000000000' -f $pdPrefix, $global:simCounter }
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
        function global:Start-Sleep { [CmdletBinding()] param($Seconds) $global:simSlept += [int]$Seconds }
        # The name of an auto attendant whose creation fails, to test a run that stops part of the way.
        $global:simFailAttendant = ''

        function global:Get-CsTenant { [CmdletBinding()] param()
            [pscustomobject]@{ TenantId = $global:simTargetTenant; DisplayName = 'Fabrikam AG'; VerifiedDomains = @([pscustomobject]@{ Name = 'fabrikam.onmicrosoft.com' }, [pscustomobject]@{ Name = 'fabrikam.com' }) }
        }
        function global:Get-MgContext { [CmdletBinding()] param() [pscustomobject]@{ TenantId = $global:simGraphTargetTenant; Account = 'admin@fabrikam.com' } }
        function global:Get-MgSubscribedSku { [CmdletBinding()] param([switch]$All)
            [pscustomobject]@{ SkuId = '440eaaa8-b3e0-484b-a8be-62870b9ba70a'; SkuPartNumber = 'PHONESYSTEM_VIRTUALUSER'; PrepaidUnits = [pscustomobject]@{ Enabled = 3 }; ConsumedUnits = 2 + @($global:simAccountLicenses.Values | Where-Object { $_ }).Count }
        }
        function global:Get-MgUser { [CmdletBinding()] param($UserId, $Property)
            if ($global:simUsers.ContainsKey(([string]$UserId).ToLowerInvariant())) { return $global:simUsers[([string]$UserId).ToLowerInvariant()] }
            $pdAccount = $global:simAccounts | Where-Object { $_.UserPrincipalName -eq [string]$UserId -or $_.ObjectId -eq [string]$UserId } | Select-Object -First 1
            if ($pdAccount) { return [pscustomobject]@{ Id = $pdAccount.ObjectId; UserPrincipalName = $pdAccount.UserPrincipalName; UsageLocation = $global:simAccountUsage[$pdAccount.ObjectId]; AssignedLicenses = @($global:simAccountLicenses[$pdAccount.ObjectId] | Where-Object { $_ } | ForEach-Object { [pscustomobject]@{ SkuId = $_ } }) } }
            throw "Resource '$UserId' does not exist or one of its queried reference-property objects are not present."
        }
        function global:Get-MgGroup { [CmdletBinding()] param($Filter, [switch]$All, $Property)
            $pdName = ([regex]::Match([string]$Filter, "^displayName eq '(.*)'$").Groups[1].Value).Replace("''", "'")
            @($global:simGroups | Where-Object { $_.DisplayName -eq $pdName })
        }
        function global:Get-CsOnlineApplicationInstance { [CmdletBinding()] param($Identity, $ResultSize, $Skip)
            if ([int]$Skip -gt 0) { return @() }
            $global:simAccounts
        }
        function global:Get-CsAutoAttendant { [CmdletBinding()] param($Identity, $NameFilter)
            @($global:simAttendants | Where-Object { "$($_.Name)".Contains([string]$NameFilter) } | ForEach-Object { [pscustomobject]@{ Identity = $_.Identity; Name = $_.Name } })
        }
        function global:Get-CsCallQueue { [CmdletBinding()] param($Identity, $NameFilter, $First)
            @($global:simQueues | Where-Object { "$($_.Name)".Contains([string]$NameFilter) } | ForEach-Object { [pscustomobject]@{ Identity = $_.Identity; Name = $_.Name } })
        }
        function global:Get-CsOnlineSchedule { [CmdletBinding()] param($Id) @($global:simSchedules) }

        function global:New-MgGroup { [CmdletBinding()] param($DisplayName, $MailNickname, $MailEnabled, $SecurityEnabled, $Description, $GroupTypes, $Visibility)
            $pdId = & $global:simNewId '76'
            $global:simGroups += @([pscustomobject]@{ Id = $pdId; DisplayName = $DisplayName; Members = @(); Created = $true; Detail = "$MailNickname,mail=$MailEnabled,security=$SecurityEnabled,types=$($GroupTypes -join '+'),$Visibility,$Description" })
            $global:simNames[$pdId] = $DisplayName
            [pscustomobject]@{ Id = $pdId; DisplayName = $DisplayName }
        }
        function global:New-MgGroupMember { [CmdletBinding()] param($GroupId, $DirectoryObjectId)
            $pdGroup = $global:simGroups | Where-Object { $_.Id -eq $GroupId }
            if (-not $pdGroup) { throw "Group $GroupId does not exist." }
            $pdGroup.Members += @([string]$DirectoryObjectId)
        }
        function global:New-CsOnlineApplicationInstance { [CmdletBinding()] param($UserPrincipalName, $ApplicationId, $DisplayName)
            $pdId = & $global:simNewId '77'
            $global:simAccounts += @([pscustomobject]@{ ObjectId = $pdId; UserPrincipalName = $UserPrincipalName; ApplicationId = $ApplicationId; DisplayName = $DisplayName })
            $global:simNames[$pdId] = $UserPrincipalName
            [pscustomobject]@{ ObjectId = $pdId; UserPrincipalName = $UserPrincipalName }
        }
        # A new account is not visible to Graph at the first call, like in a real tenant.
        $global:simLate = {
            param($pdId)
            if (-not $global:simGraphSeen.ContainsKey($pdId)) { $global:simGraphSeen[$pdId] = $true; throw "Resource '$pdId' does not exist or one of its queried reference-property objects are not present." }
        }
        function global:Update-MgUser { [CmdletBinding()] param($UserId, $UsageLocation)
            & $global:simLate ([string]$UserId)
            $global:simAccountUsage[[string]$UserId] = $UsageLocation
        }
        function global:Set-MgUserLicense { [CmdletBinding()] param($UserId, $AddLicenses, $RemoveLicenses)
            & $global:simLate ([string]$UserId)
            $global:simAccountLicenses[[string]$UserId] = @($AddLicenses | ForEach-Object { [string]$_.SkuId })
            [pscustomobject]@{ Id = $UserId }
        }
        function global:Import-CsOnlineAudioFile { [CmdletBinding()] param($ApplicationId, $FileName, $Content)
            $pdId = 'audio-' + (& $global:simNewId '78')
            $global:simAudioFiles += @([pscustomobject]@{ Id = $pdId; ApplicationId = $ApplicationId; FileName = $FileName; Length = $Content.Length })
            $global:simNames[$pdId] = "$FileName"
            [pscustomobject]@{ Id = $pdId; FileName = $FileName; ApplicationId = $ApplicationId }
        }
        function global:Get-CsOnlineAudioFile { [CmdletBinding()] param($Identity, $ApplicationId)
            $global:simAudioFiles | Where-Object { $_.Id -eq $Identity } | ForEach-Object { [pscustomobject]@{ Id = $_.Id; FileName = $_.FileName; ApplicationId = $_.ApplicationId } }
        }
        function global:New-CsOnlineTimeRange { [CmdletBinding()] param($Start, $End) "$Start-$End" }
        function global:New-CsOnlineDateTimeRange { [CmdletBinding()] param($Start, $End) "$Start..$End" }
        function global:New-CsOnlineSchedule { [CmdletBinding()] param($Name, [switch]$WeeklyRecurrentSchedule, $MondayHours, $TuesdayHours, $WednesdayHours, $ThursdayHours, $FridayHours, $SaturdayHours, $SundayHours, [switch]$Complement, [switch]$FixedSchedule, $DateTimeRanges)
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
            $global:simSchedules += @([pscustomobject]@{ Id = $pdId; Name = $Name; Detail = ($pdParts -join '|') })
            $global:simNames[$pdId] = $Name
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
        function global:New-CsAutoAttendantPrompt { [CmdletBinding()] param($TextToSpeechPrompt, $AudioFilePrompt, $ActiveType)
            @{ Kind = 'Prompt'; Text = $TextToSpeechPrompt; Audio = $AudioFilePrompt }
        }
        function global:New-CsAutoAttendantCallableEntity { [CmdletBinding()] param($Identity, $Type, [switch]$EnableTranscription, [switch]$EnableSharedVoicemailSystemPromptSuppression, $CallPriority)
            $pdFlags = @()
            if ($EnableTranscription) { $pdFlags += 'transcription' }
            if ($EnableSharedVoicemailSystemPromptSuppression) { $pdFlags += 'noSystemPrompt' }
            if ($CallPriority) { $pdFlags += "priority=$CallPriority" }
            @{ Kind = 'Entity'; Identity = $Identity; Type = $Type; Flags = ($pdFlags -join ',') }
        }
        function global:New-CsAutoAttendantMenuOption { [CmdletBinding()] param($Action, $DtmfResponse, $VoiceResponses, $CallTarget, $Prompt, $Description)
            @{ Kind = 'Option'; Action = $Action; DtmfResponse = $DtmfResponse; CallTarget = $CallTarget }
        }
        function global:New-CsAutoAttendantMenu { [CmdletBinding()] param($Name, $MenuOptions, $Prompts, [switch]$EnableDialByName, $DirectorySearchMethod)
            @{ Kind = 'Menu'; Name = $Name; MenuOptions = $MenuOptions; Prompts = $Prompts; DialByName = [bool]$EnableDialByName }
        }
        function global:New-CsAutoAttendantCallFlow { [CmdletBinding()] param($Name, $Menu, $Greetings, [switch]$ForceListenMenuEnabled)
            $pdId = & $global:simNewId '7a'
            $global:simFlows[$pdId] = $Name
            [pscustomobject]@{ Id = $pdId; Part = @{ Kind = 'Flow'; Name = $Name; Menu = $Menu; Greetings = $Greetings } }
        }
        function global:New-CsAutoAttendantCallHandlingAssociation { [CmdletBinding()] param($Type, $ScheduleId, $CallFlowId, [switch]$Disable)
            if (-not $global:simFlows.ContainsKey([string]$CallFlowId)) { throw "The call flow $CallFlowId does not exist." }
            @{ Kind = 'Link'; Type = $Type; ScheduleId = $ScheduleId; FlowName = $global:simFlows[[string]$CallFlowId]; Disabled = [bool]$Disable }
        }
        function global:New-CsAutoAttendantDialScope { [CmdletBinding()] param([switch]$GroupScope, $GroupIds)
            @{ Kind = 'Scope'; GroupIds = $GroupIds }
        }
        function global:New-CsAutoAttendant { [CmdletBinding()] param($Name, $LanguageId, $VoiceId, $TimeZoneId, $DefaultCallFlow, $CallFlows, $CallHandlingAssociations, $Operator, [switch]$EnableVoiceResponse, $InclusionScope, $ExclusionScope, $AuthorizedUsers, $HideAuthorizedUsers, $UserNameExtension)
            if ($Name -eq $global:simFailAttendant) { throw "Simulated failure of $Name." }
            $pdId = & $global:simNewId '7b'
            $pdParts = @("$LanguageId,$VoiceId,$TimeZoneId$(if ($EnableVoiceResponse) { ',voice' })")
            $pdParts += 'default ' + (Get-SimPart $DefaultCallFlow.Part)
            foreach ($pdFlow in @($CallFlows)) { if ($pdFlow) { $pdParts += Get-SimPart $pdFlow.Part } }
            foreach ($pdLink in @($CallHandlingAssociations)) { if ($pdLink) { $pdParts += Get-SimPart $pdLink } }
            if ($Operator) { $pdParts += 'operator=' + (Get-SimPart $Operator) }
            if ($InclusionScope) { $pdParts += 'include ' + (Get-SimPart $InclusionScope) }
            if ($ExclusionScope) { $pdParts += 'exclude ' + (Get-SimPart $ExclusionScope) }
            if ($AuthorizedUsers) { $pdParts += 'authorized=' + (Get-SimName $AuthorizedUsers) }
            $global:simAttendants += @([pscustomobject]@{ Identity = $pdId; Name = $Name; Detail = ($pdParts -join ' | ') })
            $global:simNames[$pdId] = $Name
            [pscustomobject]@{ Identity = $pdId; Name = $Name }
        }
        function global:Get-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param($Identity)
            $global:simLinks | Where-Object { $_.Id -eq $Identity } | Select-Object -First 1
        }
        function global:New-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param($Identities, $ConfigurationId, $ConfigurationType, $CallPriority)
            foreach ($pdId in @($Identities)) {
                $global:simLinks += @([pscustomobject]@{ Id = [string]$pdId; ConfigurationId = [string]$ConfigurationId; ConfigurationType = $ConfigurationType; CallPriority = $CallPriority })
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
            foreach ($pdAttendant in @($global:simAttendants | Sort-Object Name)) { Write-Output "SIM attendant $($pdAttendant.Name) [$($pdAttendant.Detail)]" }
            foreach ($pdLink in @($global:simLinks | Sort-Object { Get-SimName $_.Id })) {
                Write-Output "SIM link $(Get-SimName $pdLink.Id) -> $(Get-SimName $pdLink.ConfigurationId) [$($pdLink.ConfigurationType)$(if ($pdLink.CallPriority) { ',priority=' + $pdLink.CallPriority })]"
            }
        }
        """
        + "\n" + Command("New-CsCallQueue", QueueParameters) + """
            $pdId = & $global:simNewId '7c'
            $pdSettings = [ordered]@{}
            foreach ($pdKey in $PSBoundParameters.Keys) { if ($pdKey -notin 'Name', 'ErrorAction') { $pdSettings[$pdKey] = $PSBoundParameters[$pdKey] } }
            $global:simQueues += @([pscustomobject]@{ Identity = $pdId; Name = $Name; Settings = $pdSettings })
            $global:simNames[$pdId] = $Name
            [pscustomobject]@{ Identity = $pdId; Name = $Name }
        }
        """
        + "\n" + Command("Set-CsCallQueue", new[] { "Identity" }.Concat(QueueParameters).ToArray()) + """
            $pdQueue = $global:simQueues | Where-Object { $_.Identity -eq [string]$Identity }
            if (-not $pdQueue) { throw "The call queue $Identity does not exist." }
            foreach ($pdKey in $PSBoundParameters.Keys) { if ($pdKey -notin 'Identity', 'ErrorAction') { $pdQueue.Settings[$pdKey] = $PSBoundParameters[$pdKey] } }
        }
        """;
}
