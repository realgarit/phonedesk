using System.Text;
using PhoneDesk.Operations;
using Xunit;

namespace PhoneDesk.TestShared;

/// <summary>
/// The source tenant of a migration, as stand-ins in a PowerShell session: two auto attendants,
/// two call queues, three resource accounts, two schedules, groups, users and audio files. The
/// stand-ins have the property names of the objects of the Microsoft Teams module. This file is
/// compiled into both test projects, so the desktop page and the MCP tool export the same tenant
/// and must write the same package.
/// </summary>
public static class SimulatedMigrationSource
{
    public const string TenantId = "0a000000-0000-4000-8000-000000000001";
    public const string OtherTenantId = "0b000000-0000-4000-8000-000000000002";

    public const string MainAttendant = "a1000000-0000-4000-8000-000000000001";
    public const string NightAttendant = "a2000000-0000-4000-8000-000000000002";
    public const string SupportQueue = "c1000000-0000-4000-8000-000000000001";
    public const string ChannelQueue = "c2000000-0000-4000-8000-000000000002";
    public const string AttendantAccount = "e1000000-0000-4000-8000-000000000001";
    public const string QueueAccount = "e2000000-0000-4000-8000-000000000002";
    public const string SpareAccount = "e3000000-0000-4000-8000-000000000003";
    public const string Anna = "b1000000-0000-4000-8000-000000000001";
    public const string Ben = "b2000000-0000-4000-8000-000000000002";
    public const string Carla = "b3000000-0000-4000-8000-000000000003";
    public const string GoneUser = "b9000000-0000-4000-8000-000000000009";
    public const string SupportGroup = "d1000000-0000-4000-8000-000000000001";
    public const string VoicemailGroup = "d2000000-0000-4000-8000-000000000002";
    public const string GoneGroup = "d9000000-0000-4000-8000-000000000009";
    public const string HoursSchedule = "51000000-0000-4000-8000-000000000001";
    public const string HolidaySchedule = "52000000-0000-4000-8000-000000000002";

    /// <summary>The content of each audio file the stand-in returns, by its ID.</summary>
    public static IReadOnlyDictionary<string, byte[]> Audio { get; } = new Dictionary<string, byte[]>
    {
        ["aa-audio-1"] = Encoding.ASCII.GetBytes("RIFF-welcome-of-the-auto-attendant"),
        ["cq-audio-1"] = Encoding.ASCII.GetBytes("ID3-welcome-of-the-call-queue"),
        ["cq-audio-2"] = Encoding.ASCII.GetBytes("RIFF-music-on-hold")
    };

    /// <summary>
    /// What the package of this tenant holds, as <see cref="Describe"/> writes it. Each head's test
    /// compares its own package with this one text.
    /// </summary>
    public const string ExpectedPackage =
        "source=0a000000-0000-4000-8000-000000000001|Contoso AG|contoso.com,contoso.onmicrosoft.com; module=8.1.0; " +
        "attendants=Main AA[flows=3,links=AfterHours+Holiday,accounts=1,targets=ApplicationEndpoint+User+ExternalPstn+SharedVoicemail+Operator],Night AA[flows=1,links=,accounts=0,targets=ConfigurationEndpoint]; " +
        "queues=Channel CQ[groups=0,users=0,accounts=0,overflow=DisconnectWithBusy,timeout=Forward,noAgent=Queue],Support CQ[groups=1,users=1,accounts=1,overflow=Forward,timeout=SharedVoicemail,noAgent=Forward]; " +
        "accounts=raaa-main@contoso.com[+41441110000|DirectRouting|CH|1],racq-support@contoso.com[||CH|1],spare@contoso.com[||DE|0]; " +
        "schedules=After Hours[WeeklyRecurrence|Monday=08:00-12:00,13:00-17:00|Tuesday=08:00-24:00],Christmas 2026[Fixed|2026-12-25T00:00:00..2026-12-26T00:00:00]; " +
        "groups=[missing d9000000-0000-4000-8000-000000000009],Support Team[members=3],Voicemail Box[members=0]; " +
        "users=[missing b9000000-0000-4000-8000-000000000009],anna@contoso.com,ben@contoso.com,carla@contoso.com; " +
        "audio=callqueue-cq-audio-1.mp3[29],callqueue-cq-audio-2.wav[18],cq-audio-broken[not downloaded],autoattendant-aa-audio-1.wav[34]; " +
        "open=audioNotDownloaded:cq-audio-broken,channelAgents:c2000000-0000-4000-8000-000000000002,externalNumber:a1000000-0000-4000-8000-000000000001,externalNumber:c1000000-0000-4000-8000-000000000001," +
        "groupNotFound:a1000000-0000-4000-8000-000000000001,phoneNumberNotCopied:e1000000-0000-4000-8000-000000000001,resourceAccountUnused:e3000000-0000-4000-8000-000000000003," +
        "settingsNotMigrated:a1000000-0000-4000-8000-000000000001,settingsNotMigrated:c1000000-0000-4000-8000-000000000001,userNotFound:a1000000-0000-4000-8000-000000000001";

    /// <summary>Fails with the whole text when the package is not <see cref="ExpectedPackage"/>, and checks the audio files on disk.</summary>
    public static void AssertExpectedPackage(string folder)
    {
        var document = MigrationPackage.ReadFolder(folder);
        var actual = Describe(document);
        Assert.True(string.Equals(ExpectedPackage, actual, StringComparison.Ordinal), "The package holds: " + actual);
        // ReadFolder has checked that every audio file is below the package folder.
        var root = Path.GetFullPath(folder);
        foreach (var file in document.AudioFiles.Where(file => file.Downloaded))
        {
            Assert.Equal(Audio[file.Id], File.ReadAllBytes(Path.Combine(root, file.PackageFile.Replace('/', Path.DirectorySeparatorChar))));
        }
    }

    /// <summary>The package as one line of text: every object with what decides how it is created again.</summary>
    public static string Describe(MigrationPackageDocument document)
    {
        static string Targets(MigrationAutoAttendant attendant)
            => string.Join("+", MigrationPackage.TargetsOf(attendant).Select(target => ReferenceEquals(target, attendant.Operator) ? "Operator" : target.Type)
                .OrderBy(type => type == "Operator" ? 1 : 0));

        var parts = new List<string>
        {
            $"source={document.Source.TenantId}|{document.Source.Name}|{string.Join(",", document.Source.Domains)}",
            $"module={document.TeamsModuleVersion}",
            "attendants=" + string.Join(",", document.AutoAttendants.Select(attendant =>
                $"{attendant.Name}[flows={MigrationPackage.FlowsOf(attendant).Count()},links={string.Join("+", attendant.CallHandlingAssociations.Select(link => link.Type))},accounts={attendant.ResourceAccountIds.Count},targets={Targets(attendant)}]")),
            "queues=" + string.Join(",", document.CallQueues.Select(queue =>
                $"{queue.Name}[groups={queue.DistributionLists.Count},users={queue.Users.Count},accounts={queue.ResourceAccountIds.Count},overflow={queue.Overflow.Action},timeout={queue.Timeout.Action},noAgent={queue.NoAgent.Action}]")),
            "accounts=" + string.Join(",", document.ResourceAccounts.Select(account =>
                $"{account.UserPrincipalName}[{account.PhoneNumber}|{account.PhoneNumberType}|{account.UsageLocation}|{account.Licenses.Count}]")),
            "schedules=" + string.Join(",", document.Schedules.Select(schedule =>
                $"{schedule.Name}[{schedule.Type}|" + string.Join("|", schedule.WeeklyHours
                    .Where(day => day.Value.Count > 0)
                    .Select(day => $"{day.Key}={string.Join(",", day.Value.Select(range => range.Start + "-" + range.End))}")
                    .Concat(schedule.DateRanges.Select(range => $"{range.Start:yyyy-MM-ddTHH:mm:ss}..{range.End:yyyy-MM-ddTHH:mm:ss}"))) + "]")),
            "groups=" + string.Join(",", document.Groups.Select(group =>
                group.Found ? $"{group.DisplayName}[members={group.MemberIds.Count}]" : $"[missing {group.Id}]")),
            "users=" + string.Join(",", document.Users.Select(user => user.Found ? user.UserPrincipalName : $"[missing {user.Id}]")),
            "audio=" + string.Join(",", document.AudioFiles.Select(file =>
                file.Downloaded ? $"{Path.GetFileName(file.PackageFile)}[{file.SizeBytes}]" : $"{file.Id}[not downloaded]")),
            "open=" + string.Join(",", document.OpenPoints.Select(point => point.Code + ":" + point.ObjectId).OrderBy(text => text, StringComparer.Ordinal))
        };
        return string.Join("; ", parts);
    }

    /// <summary>The stand-ins for Microsoft Graph. <c>$global:simGraphTenant</c> is the tenant Graph is connected to.</summary>
    public const string Graph = """
        $global:simGraphTenant = '0a000000-0000-4000-8000-000000000001'
        $global:simDirectoryUsers = @{
            'b1000000-0000-4000-8000-000000000001' = [pscustomobject]@{ Id = 'b1000000-0000-4000-8000-000000000001'; UserPrincipalName = 'anna@contoso.com'; DisplayName = 'Anna Muster'; Mail = 'anna@contoso.com'; AccountEnabled = $true }
            'b2000000-0000-4000-8000-000000000002' = [pscustomobject]@{ Id = 'b2000000-0000-4000-8000-000000000002'; UserPrincipalName = 'ben@contoso.com'; DisplayName = 'Ben Beispiel'; Mail = 'ben@contoso.com'; AccountEnabled = $false }
            'e1000000-0000-4000-8000-000000000001' = [pscustomobject]@{ Id = 'e1000000-0000-4000-8000-000000000001'; UsageLocation = 'CH'; AssignedLicenses = @([pscustomobject]@{ SkuId = '440eaaa8-b3e0-484b-a8be-62870b9ba70a' }) }
            'e2000000-0000-4000-8000-000000000002' = [pscustomobject]@{ Id = 'e2000000-0000-4000-8000-000000000002'; UsageLocation = 'CH'; AssignedLicenses = @([pscustomobject]@{ SkuId = '440eaaa8-b3e0-484b-a8be-62870b9ba70a' }) }
            'e3000000-0000-4000-8000-000000000003' = [pscustomobject]@{ Id = 'e3000000-0000-4000-8000-000000000003'; UsageLocation = 'DE'; AssignedLicenses = @() }
        }
        function global:Get-MgContext { [CmdletBinding()] param() [pscustomobject]@{ TenantId = $global:simGraphTenant; Account = 'admin@contoso.com' } }
        function global:Get-MgUser { [CmdletBinding()] param($UserId, $Property)
            if ($global:simDirectoryUsers.ContainsKey([string]$UserId)) { return $global:simDirectoryUsers[[string]$UserId] }
            throw "Resource '$UserId' does not exist or one of its queried reference-property objects are not present."
        }
        function global:Get-MgGroup { [CmdletBinding()] param($GroupId, $Property)
            if ($GroupId -eq 'd1000000-0000-4000-8000-000000000001') {
                return [pscustomobject]@{ Id = $GroupId; DisplayName = 'Support Team'; Mail = 'support@contoso.com'; MailNickname = 'support'; Description = 'Agents of the support'; Visibility = 'Private'; GroupTypes = @('Unified'); MailEnabled = $true; SecurityEnabled = $false }
            }
            if ($GroupId -eq 'd2000000-0000-4000-8000-000000000002') {
                return [pscustomobject]@{ Id = $GroupId; DisplayName = 'Voicemail Box'; Mail = 'voicemail@contoso.com'; MailNickname = 'voicemail'; Description = ''; Visibility = 'Private'; GroupTypes = @('Unified'); MailEnabled = $true; SecurityEnabled = $false }
            }
            throw "Resource '$GroupId' does not exist or one of its queried reference-property objects are not present."
        }
        function global:Get-MgGroupMember { [CmdletBinding()] param($GroupId, [switch]$All)
            if ($GroupId -eq 'd1000000-0000-4000-8000-000000000001') {
                return @(
                    [pscustomobject]@{ Id = 'b1000000-0000-4000-8000-000000000001'; AdditionalProperties = @{ '@odata.type' = '#microsoft.graph.user'; userPrincipalName = 'anna@contoso.com'; displayName = 'Anna Muster'; mail = 'anna@contoso.com' } },
                    [pscustomobject]@{ Id = 'b3000000-0000-4000-8000-000000000003'; AdditionalProperties = @{ '@odata.type' = '#microsoft.graph.user'; userPrincipalName = 'carla@contoso.com'; displayName = 'Carla Kunz'; mail = 'carla@contoso.com' } },
                    [pscustomobject]@{ Id = 'f1000000-0000-4000-8000-000000000001'; AdditionalProperties = @{ '@odata.type' = '#microsoft.graph.device'; displayName = 'Reception phone' } })
            }
            return @()
        }
        function global:Get-MgSubscribedSku { [CmdletBinding()] param([switch]$All)
            [pscustomobject]@{ SkuId = '440eaaa8-b3e0-484b-a8be-62870b9ba70a'; SkuPartNumber = 'PHONESYSTEM_VIRTUALUSER' }
        }
        """;

    /// <summary>
    /// The stand-ins for Microsoft Teams. A list of call queues returns only names and IDs, so an
    /// export that does not read each call queue by its ID gets no settings.
    /// </summary>
    public const string Teams = """
        $global:simTeamsTenant = '0a000000-0000-4000-8000-000000000001'
        $global:simExported = @()
        function global:Get-CsTenant { [CmdletBinding()] param()
            [pscustomobject]@{ TenantId = $global:simTeamsTenant; DisplayName = 'Contoso AG'; VerifiedDomains = @([pscustomobject]@{ Name = 'contoso.onmicrosoft.com' }, [pscustomobject]@{ Name = 'contoso.com' }) }
        }
        function global:Get-Module { [CmdletBinding()] param($Name, [switch]$ListAvailable)
            if ($Name -eq 'MicrosoftTeams') { [pscustomobject]@{ Name = 'MicrosoftTeams'; Version = [version]'8.1.0' } }
        }
        $simPrompt = { param($pdText, $pdAudioId, $pdAudioName)
            if ($pdAudioId) { [pscustomobject]@{ ActiveType = 'AudioFile'; TextToSpeechPrompt = $null; AudioFilePrompt = [pscustomobject]@{ Id = $pdAudioId; FileName = $pdAudioName } } }
            else { [pscustomobject]@{ ActiveType = 'TextToSpeech'; TextToSpeechPrompt = $pdText; AudioFilePrompt = $null } }
        }
        $simTarget = { param($pdId, $pdType) [pscustomobject]@{ Id = $pdId; Type = $pdType; EnableTranscription = $null; EnableSharedVoicemailSystemPromptSuppression = $null; CallPriority = [byte]0 } }
        $simOption = { param($pdKey, $pdAction, $pdCallTarget)
            [pscustomobject]@{ Action = $pdAction; DtmfResponse = $pdKey; VoiceResponses = @(); CallTarget = $pdCallTarget; Prompt = $null; Description = ''; MainlineAttendantTarget = $null; AgentTargetType = $null; AgentTarget = $null; AgentTargetTagTemplateId = $null }
        }
        $simVoicemail = (& $simTarget 'd2000000-0000-4000-8000-000000000002' 'SharedVoicemail')
        $simVoicemail.EnableTranscription = $true
        $global:simAttendants = @(
            [pscustomobject]@{
                Identity = 'a1000000-0000-4000-8000-000000000001'; Name = 'Main AA'; LanguageId = 'de-DE'; TimeZoneId = 'W. Europe Standard Time'; VoiceId = 'Female'
                VoiceResponseEnabled = $true; UserNameExtension = 'None'
                Operator = (& $simTarget 'b2000000-0000-4000-8000-000000000002' 'User')
                DefaultCallFlow = [pscustomobject]@{
                    Id = 'f0000000-0000-4000-8000-000000000001'; Name = 'Main AA Default Call Flow'; ForceListenMenuEnabled = $true
                    Greetings = @((& $simPrompt $null 'aa-audio-1' 'welcome.wav'))
                    Menu = [pscustomobject]@{
                        Name = 'Main menu'; DialByNameEnabled = $true; DirectorySearchMethod = 'ByName'
                        Prompts = @((& $simPrompt 'Drücken Sie 1 für den Support, "2" für Anna.' $null $null))
                        MenuOptions = @(
                            (& $simOption 'Tone1' 'TransferCallToTarget' (& $simTarget 'e2000000-0000-4000-8000-000000000002' 'ApplicationEndpoint')),
                            (& $simOption 'Tone2' 'TransferCallToTarget' (& $simTarget 'b1000000-0000-4000-8000-000000000001' 'User')),
                            (& $simOption 'Tone3' 'TransferCallToTarget' (& $simTarget 'tel:+41441112233' 'ExternalPstn')),
                            (& $simOption 'Tone4' 'TransferCallToTarget' $simVoicemail),
                            (& $simOption 'Tone0' 'TransferCallToOperator' $null))
                    }
                    RingResourceAccountDelegates = $null; TimeoutThreshold = $null; TimeoutDisconnectPromptType = $null; TimeoutDisconnectPromptCustomText = $null; AiDisclaimerType = $null; AiDisclaimerCustomText = $null
                }
                CallFlows = @(
                    [pscustomobject]@{
                        Id = 'f0000000-0000-4000-8000-000000000002'; Name = 'After hours'; ForceListenMenuEnabled = $false
                        Greetings = @((& $simPrompt 'Wir sind geschlossen.' $null $null))
                        Menu = [pscustomobject]@{ Name = 'Closed'; DialByNameEnabled = $false; DirectorySearchMethod = 'None'; Prompts = @(); MenuOptions = @((& $simOption 'Automatic' 'DisconnectCall' $null)) }
                    },
                    [pscustomobject]@{
                        Id = 'f0000000-0000-4000-8000-000000000003'; Name = 'Christmas'; ForceListenMenuEnabled = $false
                        Greetings = @((& $simPrompt 'Frohe Weihnachten, heute ist geschlossen.' $null $null))
                        Menu = [pscustomobject]@{ Name = 'Christmas'; DialByNameEnabled = $false; DirectorySearchMethod = 'None'; Prompts = @(); MenuOptions = @((& $simOption 'Automatic' 'DisconnectCall' $null)) }
                    })
                CallHandlingAssociations = @(
                    [pscustomobject]@{ Type = 'AfterHours'; ScheduleId = '51000000-0000-4000-8000-000000000001'; CallFlowId = 'f0000000-0000-4000-8000-000000000002'; Enabled = $true; Priority = 1 },
                    [pscustomobject]@{ Type = 'Holiday'; ScheduleId = '52000000-0000-4000-8000-000000000002'; CallFlowId = 'f0000000-0000-4000-8000-000000000003'; Enabled = $true; Priority = 2 })
                DirectoryLookupScope = [pscustomobject]@{
                    InclusionScope = [pscustomobject]@{ Type = 'GroupScope'; GroupScope = [pscustomobject]@{ GroupIds = @('d9000000-0000-4000-8000-000000000009') } }
                    ExclusionScope = $null
                }
                AuthorizedUsers = @([guid]'b1000000-0000-4000-8000-000000000001', [guid]'b9000000-0000-4000-8000-000000000009'); HideAuthorizedUsers = @()
                ApplicationInstances = @('e1000000-0000-4000-8000-000000000001')
                MainlineAttendantEnabled = $true; MainlineAttendantAgentVoiceId = $null; AutoRecordingTemplateId = $null; SpamDetectionTemplateId = $null; SharedVoicemailTriageSettingsTemplateId = $null
            },
            [pscustomobject]@{
                Identity = 'a2000000-0000-4000-8000-000000000002'; Name = 'Night AA'; LanguageId = 'en-US'; TimeZoneId = 'UTC'; VoiceId = 'Male'
                VoiceResponseEnabled = $false; UserNameExtension = 'Office'; Operator = $null
                DefaultCallFlow = [pscustomobject]@{
                    Id = 'f0000000-0000-4000-8000-000000000004'; Name = 'Night AA Default Call Flow'; ForceListenMenuEnabled = $false; Greetings = @()
                    Menu = [pscustomobject]@{ Name = 'Night'; DialByNameEnabled = $false; DirectorySearchMethod = 'None'; Prompts = @()
                        MenuOptions = @((& $simOption 'Automatic' 'TransferCallToTarget' (& $simTarget 'c1000000-0000-4000-8000-000000000001' 'ConfigurationEndpoint'))) }
                }
                CallFlows = @(); CallHandlingAssociations = @(); DirectoryLookupScope = $null
                AuthorizedUsers = @(); HideAuthorizedUsers = @(); ApplicationInstances = @()
                # The enum default: not a setting a person must migrate.
                MainlineAttendantEnabled = $false; MainlineAttendantAgentVoiceId = 'None'
            })
        function global:Get-CsAutoAttendant { [CmdletBinding()] param($Identity, $NameFilter, $First, $Skip)
            if ($Identity) { return @($global:simAttendants | Where-Object { $_.Identity -eq $Identity }) }
            if ([int]$Skip -gt 0) { return @() }
            return $global:simAttendants
        }

        $global:simQueues = @(
            [pscustomobject]@{
                Identity = 'c1000000-0000-4000-8000-000000000001'; Name = 'Support CQ'; Description = 'First level'; RoutingMethod = 'Attendant'; AgentAlertTime = [int16]30
                AllowOptOut = $true; ConferenceMode = $true; PresenceBasedRouting = $false; LanguageId = 'de-DE'
                DistributionLists = @([guid]'d1000000-0000-4000-8000-000000000001'); Users = @([guid]'b2000000-0000-4000-8000-000000000002')
                Agents = @([pscustomobject]@{ ObjectId = 'b1000000-0000-4000-8000-000000000001'; OptIn = $true }, [pscustomobject]@{ ObjectId = 'b2000000-0000-4000-8000-000000000002'; OptIn = $false })
                ChannelId = $null; ChannelUserObjectId = $null
                WelcomeTextToSpeechPrompt = $null; WelcomeMusicResourceId = 'cq-audio-1'; WelcomeMusicFileName = 'cq-welcome.mp3'
                UseDefaultMusicOnHold = $false; MusicOnHoldResourceId = 'cq-audio-2'; MusicOnHoldFileName = 'hold.wav'
                OverflowThreshold = [int16]50; OverflowAction = 'Forward'; OverflowActionTarget = [pscustomobject]@{ Id = 'b1000000-0000-4000-8000-000000000001'; Type = 'User' }; OverflowActionCallPriority = [byte]3
                OverflowDisconnectAudioFilePrompt = 'cq-audio-broken'; OverflowDisconnectAudioFilePromptFileName = 'busy.wav'
                OverflowRedirectPersonTextToSpeechPrompt = 'Sie werden mit Anna verbunden.'
                TimeoutThreshold = [int16]1200; TimeoutAction = 'SharedVoicemail'; TimeoutActionTarget = [pscustomobject]@{ Id = 'd2000000-0000-4000-8000-000000000002'; Type = 'Mailbox' }; TimeoutActionCallPriority = [byte]0
                TimeoutSharedVoicemailTextToSpeechPrompt = 'Bitte hinterlassen Sie eine Nachricht.'; EnableTimeoutSharedVoicemailTranscription = $true; EnableTimeoutSharedVoicemailSystemPromptSuppression = $false
                NoAgentAction = 'Forward'; NoAgentActionTarget = [pscustomobject]@{ Id = 'tel:+41445556677'; Type = 'Phone' }; NoAgentApplyTo = 'NewCalls'; NoAgentActionCallPriority = [byte]0
                OboResourceAccountIds = @([guid]'e1000000-0000-4000-8000-000000000001'); ApplicationInstances = @('e2000000-0000-4000-8000-000000000002')
                AuthorizedUsers = @(); HideAuthorizedUsers = @()
                IsCallbackEnabled = $true; CallbackRequestDtmf = 'Tone1'; WaitTimeBeforeOfferingCallbackInSecond = 60; NumberOfCallsInQueueBeforeOfferingCallback = $null; CallToAgentRatioThresholdBeforeOfferingCallback = $null
                CallbackOfferTextToSpeechPrompt = 'Drücken Sie 1 für einen Rückruf.'; CallbackOfferAudioFilePromptResourceId = $null; CallbackOfferAudioFilePromptFileName = $null
                CallbackEmailNotificationTarget = [pscustomobject]@{ Id = 'd1000000-0000-4000-8000-000000000001'; Type = 'Group' }
                ServiceLevelThresholdResponseTimeInSecond = 20
                ShiftsTeamId = 'team-1'; ShiftsSchedulingGroupId = $null; ComplianceRecordingForCallQueueTemplateId = @()
            },
            [pscustomobject]@{
                Identity = 'c2000000-0000-4000-8000-000000000002'; Name = 'Channel CQ'; Description = $null; RoutingMethod = 'LongestIdle'; AgentAlertTime = [int16]20
                AllowOptOut = $false; ConferenceMode = $true; PresenceBasedRouting = $true; LanguageId = 'en-US'
                DistributionLists = @(); Users = @(); Agents = @(); ChannelId = '19:channel@thread.tacv2'; ChannelUserObjectId = $null
                WelcomeTextToSpeechPrompt = 'Welcome'; WelcomeMusicResourceId = $null; WelcomeMusicFileName = $null; UseDefaultMusicOnHold = $true
                OverflowThreshold = [int16]50; OverflowAction = 'DisconnectWithBusy'; OverflowActionTarget = $null
                TimeoutThreshold = [int16]1200; TimeoutAction = 'Forward'; TimeoutActionTarget = [pscustomobject]@{ Id = 'a1000000-0000-4000-8000-000000000001'; Type = 'ConfigurationEndpoint' }
                NoAgentAction = 'Queue'; NoAgentActionTarget = $null; NoAgentApplyTo = 'AllCalls'
                OboResourceAccountIds = @(); ApplicationInstances = @(); AuthorizedUsers = @(); HideAuthorizedUsers = @(); IsCallbackEnabled = $null
            })
        function global:Get-CsCallQueue { [CmdletBinding()] param($Identity, $NameFilter, $First, $Skip)
            if ($Identity) { return @($global:simQueues | Where-Object { $_.Identity -eq $Identity }) }
            if ([int]$Skip -gt 0) { return @() }
            return @($global:simQueues | ForEach-Object { [pscustomobject]@{ Identity = $_.Identity; Name = $_.Name } })
        }

        $simRange = { param($pdStart, $pdEnd) [pscustomobject]@{ Start = [TimeSpan]$pdStart; End = [TimeSpan]$pdEnd } }
        $global:simSchedules = @(
            [pscustomobject]@{
                Id = '51000000-0000-4000-8000-000000000001'; Name = 'After Hours'; Type = 'WeeklyRecurrence'; FixedSchedule = $null
                AssociatedConfigurationIds = @('a1000000-0000-4000-8000-000000000001')
                WeeklyRecurrentSchedule = [pscustomobject]@{
                    MondayHours = @((& $simRange '08:00' '12:00'), (& $simRange '13:00' '17:00')); TuesdayHours = @((& $simRange '08:00' '1.00:00:00'))
                    WednesdayHours = @(); ThursdayHours = @(); FridayHours = @(); SaturdayHours = @(); SundayHours = @()
                    ComplementEnabled = $true; RecurrenceRange = $null
                }
            },
            [pscustomobject]@{
                Id = '52000000-0000-4000-8000-000000000002'; Name = 'Christmas 2026'; Type = 'Fixed'; WeeklyRecurrentSchedule = $null
                AssociatedConfigurationIds = @('a1000000-0000-4000-8000-000000000001')
                FixedSchedule = [pscustomobject]@{ DateTimeRanges = @([pscustomobject]@{ Start = [datetime]'2026-12-25T00:00:00'; End = [datetime]'2026-12-26T00:00:00' }) }
            })
        function global:Get-CsOnlineSchedule { [CmdletBinding()] param($Id) $global:simSchedules }

        $global:simAccounts = @(
            [pscustomobject]@{ ObjectId = 'e1000000-0000-4000-8000-000000000001'; UserPrincipalName = 'raaa-main@contoso.com'; DisplayName = 'Main AA account'; ApplicationId = 'ce933385-9390-45d1-9512-c8d228074e07'; PhoneNumber = 'tel:+41441110000' },
            [pscustomobject]@{ ObjectId = 'e2000000-0000-4000-8000-000000000002'; UserPrincipalName = 'racq-support@contoso.com'; DisplayName = 'Support CQ account'; ApplicationId = '11cd3e2e-fccb-42ad-ad00-878b93575e07'; PhoneNumber = $null },
            [pscustomobject]@{ ObjectId = 'e3000000-0000-4000-8000-000000000003'; UserPrincipalName = 'spare@contoso.com'; DisplayName = 'Spare account'; ApplicationId = '11cd3e2e-fccb-42ad-ad00-878b93575e07'; PhoneNumber = $null })
        function global:Get-CsOnlineApplicationInstance { [CmdletBinding()] param($Identity, $ResultSize, $Skip)
            if ([int]$Skip -gt 0) { return @() }
            return $global:simAccounts
        }
        function global:Get-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param($Identity)
            if ($Identity -eq 'e3000000-0000-4000-8000-000000000003') { throw 'The spare account serves nothing and must not be asked.' }
            [pscustomobject]@{ Id = $Identity; ConfigurationType = 'x'; ConfigurationId = 'y'; CallPriority = [byte]2 }
        }
        function global:Get-CsPhoneNumberAssignment { [CmdletBinding()] param($AssignedPstnTargetId)
            [pscustomobject]@{ TelephoneNumber = '+41441110000'; NumberType = 'DirectRouting'; AssignedPstnTargetId = $AssignedPstnTargetId }
        }
        $global:simAudio = @{ 'aa-audio-1' = 'RIFF-welcome-of-the-auto-attendant'; 'cq-audio-1' = 'ID3-welcome-of-the-call-queue'; 'cq-audio-2' = 'RIFF-music-on-hold' }
        function global:Export-CsOnlineAudioFile { [CmdletBinding()] param($Identity, $ApplicationId)
            $global:simExported += "$ApplicationId/$Identity"
            if (-not $global:simAudio.ContainsKey([string]$Identity)) { throw "The audio file $Identity cannot be downloaded." }
            if ($ApplicationId -ne $(if ("$Identity".StartsWith('aa-')) { 'OrgAutoAttendant' } else { 'HuntGroup' })) { throw "The audio file $Identity belongs to another application." }
            [System.Text.Encoding]::ASCII.GetBytes($global:simAudio[[string]$Identity])
        }
        """;

    /// <summary>The whole source tenant: Teams and Graph, connected to the same tenant.</summary>
    public const string Tenant = Teams + "\n" + Graph;
}
