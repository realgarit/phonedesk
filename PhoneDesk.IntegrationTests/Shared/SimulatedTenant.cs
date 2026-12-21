using System.Management.Automation;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using Xunit;

namespace PhoneDesk.TestShared;

/// <summary>
/// A tenant that exists only in a PowerShell session: stand-ins for the Teams cmdlets that keep one
/// call queue, one auto attendant and its schedule, and change them like Teams does. This file is
/// compiled into both test projects, so the desktop page and the MCP tool run the same scenario
/// against the same stand-ins and must leave the same state.
/// </summary>
public static class SimulatedTenant
{
    public const string QueueName = "Support CQ";
    public const string QueueId = "aaaaaaaa-1111-2222-3333-444444444444";
    public const string AttendantName = "Main AA";
    public const string AttendantId = "bbbbbbbb-1111-2222-3333-444444444444";

    /// <summary>The change to the call queue that both heads make.</summary>
    public static IReadOnlyDictionary<string, string> QueueChanges { get; } = new Dictionary<string, string>
    {
        ["routingMethod"] = "Serial",
        ["agentAlertTime"] = "45",
        ["greetingText"] = "Guten Tag, Contoso's Hotline",
        ["allowOptOut"] = "false",
        ["timeoutAction"] = "Forward",
        ["timeoutTarget"] = "support@contoso.com",
        ["overflowAction"] = "Forward",
        ["overflowTarget"] = "+41 44 555 01 00",
        ["overflowPrompt"] = "Sie werden mit dem Pikett verbunden."
    };

    /// <summary>The change to the auto attendant that both heads make.</summary>
    public static IReadOnlyDictionary<string, string> AttendantChanges { get; } = new Dictionary<string, string>
    {
        ["businessHours"] = "Mon 08:00-17:00",
        ["afterHoursGreetingText"] = "Geschlossen."
    };

    /// <summary>
    /// What the tenant holds after both changes, as the read script of the edit feature shows it.
    /// Each head's test compares its own result with this one text.
    /// </summary>
    public const string ExpectedState =
        "CallQueue.agentAlertTime=45; CallQueue.agentGroups=dddddddd-1111-2222-3333-444444444444; CallQueue.allowOptOut=false; CallQueue.conferenceMode=true; CallQueue.greetingText=Guten Tag, Contoso's Hotline; CallQueue.language=de-DE; CallQueue.overflowAction=Forward; CallQueue.overflowPrompt=Sie werden mit dem Pikett verbunden.; CallQueue.overflowTarget=tel:+41445550100; CallQueue.overflowThreshold=50; CallQueue.presenceBasedRouting=false; CallQueue.routingMethod=Serial; CallQueue.timeoutAction=Forward; CallQueue.timeoutPrompt=; CallQueue.timeoutTarget=cccccccc-1111-2222-3333-444444444444; CallQueue.timeoutThreshold=1200; " +
        "AutoAttendant.afterHoursAction=Disconnect; AutoAttendant.afterHoursGreetingText=Geschlossen.; AutoAttendant.afterHoursTarget=; AutoAttendant.businessHours=Mon 08:00-17:00; Tue closed; Wed closed; Thu closed; Fri closed; Sat closed; Sun closed; AutoAttendant.greetingText=Willkommen; AutoAttendant.language=de-DE; AutoAttendant.timeZone=W. Europe Standard Time";

    /// <summary>Fails with the whole state text when the tenant does not hold <see cref="ExpectedState"/>.</summary>
    public static async Task AssertExpectedStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var actual = await ReadStateAsync(tenant, cancellationToken);
        Assert.True(string.Equals(ExpectedState, actual, StringComparison.Ordinal), "The tenant holds: " + actual);
    }

    /// <summary>Reads both objects from the simulated tenant and returns every setting as sorted text.</summary>
    public static async Task<string> ReadStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        foreach (var (kind, id) in new[] { (EditObjectKind.CallQueue, QueueId), (EditObjectKind.AutoAttendant, AttendantId) })
        {
            var result = await tenant.ExecuteCommandWithDetailsAsync(ObjectEdit.GetReadCommand(kind, id), null, null, cancellationToken);
            var state = ObjectEdit.Parse(kind, result.Output);
            Assert.False(string.IsNullOrEmpty(state.Id), result.Output);
            lines.AddRange(state.Values.OrderBy(value => value.Key, StringComparer.Ordinal).Select(value => $"{kind}.{value.Key}={value.Value}"));
        }

        return string.Join("; ", lines);
    }

    public const string GroupName = "Support Agents";
    public const string GroupId = "dddddddd-1111-2222-3333-444444444444";

    /// <summary>The members both heads add to <see cref="GroupName"/>: one user and one that does not exist.</summary>
    public static IReadOnlyList<string> GroupAdd { get; } = new[] { "ben@contoso.com", "nobody@contoso.com" };

    /// <summary>The member both heads remove.</summary>
    public static IReadOnlyList<string> GroupRemove { get; } = new[] { "anna@contoso.com" };

    /// <summary>The members of the group after both changes, by sign-in name.</summary>
    public const string ExpectedGroupState = "ben@contoso.com; carla@contoso.com";

    /// <summary>Stand-ins for the Graph group cmdlets. They keep the members of one Microsoft 365 group.</summary>
    public const string GroupTenant = """
        $global:pdFakeGroup = [pscustomobject]@{ Id = 'dddddddd-1111-2222-3333-444444444444'; DisplayName = 'Support Agents'; GroupTypes = @('Unified'); MailEnabled = $true; SecurityEnabled = $false; OnPremisesSyncEnabled = $null; IsAssignableToRole = $null }
        $global:pdFakeDirectory = @(
            [pscustomobject]@{ Id = 'eeeeeeee-1111-2222-3333-444444444444'; DisplayName = 'Anna Muster'; UserPrincipalName = 'anna@contoso.com' },
            [pscustomobject]@{ Id = '22222222-bbbb-0000-0000-000000000002'; DisplayName = 'Ben Beispiel'; UserPrincipalName = 'ben@contoso.com' },
            [pscustomobject]@{ Id = '33333333-cccc-0000-0000-000000000003'; DisplayName = 'Carla Test'; UserPrincipalName = 'carla@contoso.com' },
            [pscustomobject]@{ Id = '44444444-dddd-0000-0000-000000000004'; DisplayName = 'Gast Extern'; UserPrincipalName = "gast_fabrikam.com#EXT#@contoso.onmicrosoft.com" })
        $global:pdFakeMembers = [System.Collections.Generic.List[string]]::new()
        $global:pdFakeMembers.Add('eeeeeeee-1111-2222-3333-444444444444')
        $global:pdFakeMembers.Add('33333333-cccc-0000-0000-000000000003')
        function Get-MgGroup { [CmdletBinding()] param($GroupId, $Filter, [switch]$All, $Property)
            if ($GroupId -eq $global:pdFakeGroup.Id -or $Filter -eq "displayName eq 'Support Agents'") { return $global:pdFakeGroup }
            if ($Filter -eq "displayName eq 'O''Brien Team'") { return [pscustomobject]@{ Id = '44444444-dddd-0000-0000-000000000004'; DisplayName = "O'Brien Team"; GroupTypes = @(); MailEnabled = $true; SecurityEnabled = $false } }
            if ($GroupId) { throw "Resource '$GroupId' does not exist." }
        }
        function Get-MgGroupMember { [CmdletBinding()] param($GroupId, [switch]$All)
            if ($GroupId -ne $global:pdFakeGroup.Id) { return }
            foreach ($pdId in @($global:pdFakeMembers)) {
                $pdUser = $global:pdFakeDirectory | Where-Object { $_.Id -eq $pdId }
                [pscustomobject]@{ Id = $pdId; AdditionalProperties = @{ displayName = $pdUser.DisplayName; userPrincipalName = $pdUser.UserPrincipalName; '@odata.type' = '#microsoft.graph.user' } }
            }
        }
        function Get-MgUser { [CmdletBinding()] param($UserId, $Filter, $Property)
            if ($Filter) {
                if ($Filter -notmatch "^userPrincipalName eq '(.*)'$") { throw "Unsupported filter: $Filter" }
                $pdUpn = $Matches[1].Replace("''", "'")
                return $global:pdFakeDirectory | Where-Object { $_.UserPrincipalName -eq $pdUpn }
            }
            # Like the SDK, a # in the path is not encoded, so a guest's sign-in name is not found by -UserId.
            if ("$UserId".Contains('#')) { throw "Resource '$UserId' does not exist or one of its queried reference-property objects are not present." }
            $pdUser = $global:pdFakeDirectory | Where-Object { $_.Id -eq $UserId -or $_.UserPrincipalName -eq $UserId }
            if (-not $pdUser) { throw "Resource '$UserId' does not exist or one of its queried reference-property objects are not present." }
            return $pdUser
        }
        function New-MgGroupMember { [CmdletBinding()] param($GroupId, $DirectoryObjectId)
            if ($global:pdFakeMembers.Contains($DirectoryObjectId)) { throw 'One or more added object references already exist for the following modified properties: members.' }
            $global:pdFakeMembers.Add($DirectoryObjectId)
        }
        function Remove-MgGroupMemberDirectoryObjectByRef { [CmdletBinding()] param($GroupId, $DirectoryObjectId)
            if (-not $global:pdFakeMembers.Remove($DirectoryObjectId)) { throw "Resource '$DirectoryObjectId' does not exist." }
        }
        """;

    /// <summary>Fails with the member list when the group does not hold <see cref="ExpectedGroupState"/>.</summary>
    public static async Task AssertExpectedGroupStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var result = await tenant.ExecuteCommandWithDetailsAsync(GroupMembers.GetReadCommand(GroupId), null, null, cancellationToken);
        var state = GroupMembers.Parse(result.Output);
        var actual = string.Join("; ", state.Members.Select(member => member.UserPrincipalName).Order(StringComparer.Ordinal));
        Assert.True(string.Equals(ExpectedGroupState, actual, StringComparison.Ordinal), "The group holds: " + actual);
    }

    public const string SalesGroupId = "ffffffff-1111-2222-3333-444444444444";

    /// <summary>What both heads change: Ben loses his direct policy, and the Sales group gets Hotline at rank 1.</summary>
    public static IReadOnlyList<(string Kind, string Target, string Policy, int? Rank)> CallerIdChanges { get; } = new[]
    {
        ("user", "ben@contoso.com", string.Empty, (int?)null),
        ("group", "Sales", "Hotline", (int?)1)
    };

    /// <summary>The group assignments and direct assignments after both changes.</summary>
    public const string ExpectedCallerIdState =
        "dddddddd-1111-2222-3333-444444444444=Hotline@2; ffffffff-1111-2222-3333-444444444444=Hotline@1 | ben=";

    /// <summary>
    /// Stand-ins for the Teams caller ID cmdlets and the Graph group lookup. Policies: Global (the
    /// user's number), Hotline (a resource account with a number), Anonym, NoNumber (a resource
    /// account without a number) and OldService (the retired Service substitute). Support Agents has
    /// Hotline at rank 1 and Sales Anonym at rank 2; Anna and Carla are in Support Agents; Ben has
    /// Anonym directly.
    /// </summary>
    public const string CallerIdTenant = """
        $global:pdClidPolicies = @(
            [pscustomobject]@{ Identity = 'Global'; Description = ''; CallingIDSubstitute = 'LineUri'; EnableUserOverride = $false; BlockIncomingPstnCallerID = $false; ResourceAccount = $null; CompanyName = ''; ServiceNumber = '' },
            [pscustomobject]@{ Identity = 'Tag:Hotline'; Description = 'Shows the hotline'; CallingIDSubstitute = 'Resource'; EnableUserOverride = $false; BlockIncomingPstnCallerID = $false; ResourceAccount = 'aaaaaaaa-1111-2222-3333-444444444444'; CompanyName = 'Contoso'; ServiceNumber = '' },
            [pscustomobject]@{ Identity = 'Tag:Anonym'; Description = ''; CallingIDSubstitute = 'Anonymous'; EnableUserOverride = $false; BlockIncomingPstnCallerID = $false; ResourceAccount = $null; CompanyName = ''; ServiceNumber = '' },
            [pscustomobject]@{ Identity = 'Tag:NoNumber'; Description = ''; CallingIDSubstitute = 'Resource'; EnableUserOverride = $false; BlockIncomingPstnCallerID = $false; ResourceAccount = 'bbbbbbbb-1111-2222-3333-444444444444'; CompanyName = ''; ServiceNumber = '' },
            [pscustomobject]@{ Identity = 'Tag:OldService'; Description = ''; CallingIDSubstitute = 'Service'; EnableUserOverride = $false; BlockIncomingPstnCallerID = $false; ResourceAccount = $null; CompanyName = ''; ServiceNumber = '41445550199' })
        $global:pdClidUsers = @(
            [pscustomobject]@{ Identity = 'eeeeeeee-1111-2222-3333-444444444444'; DisplayName = 'Anna Muster'; UserPrincipalName = 'anna@contoso.com'; LineUri = 'tel:+41441110001' },
            [pscustomobject]@{ Identity = '22222222-bbbb-0000-0000-000000000002'; DisplayName = 'Ben Beispiel'; UserPrincipalName = 'ben@contoso.com'; LineUri = '' },
            [pscustomobject]@{ Identity = '33333333-cccc-0000-0000-000000000003'; DisplayName = 'Carla Test'; UserPrincipalName = 'carla@contoso.com'; LineUri = '' },
            [pscustomobject]@{ Identity = 'aaaaaaaa-1111-2222-3333-444444444444'; DisplayName = 'Hotline'; UserPrincipalName = 'ra-hotline@contoso.com'; LineUri = 'tel:+41445550100' },
            [pscustomobject]@{ Identity = 'bbbbbbbb-1111-2222-3333-444444444444'; DisplayName = 'No Number'; UserPrincipalName = 'ra-nonumber@contoso.com'; LineUri = '' })
        $global:pdClidGroups = [System.Collections.Generic.List[object]]::new()
        $global:pdClidGroups.Add([pscustomobject]@{ GroupId = 'dddddddd-1111-2222-3333-444444444444'; PolicyType = 'CallingLineIdentity'; PolicyName = 'Hotline'; Priority = 1 })
        $global:pdClidGroups.Add([pscustomobject]@{ GroupId = 'ffffffff-1111-2222-3333-444444444444'; PolicyType = 'CallingLineIdentity'; PolicyName = 'Anonym'; Priority = 2 })
        $global:pdClidDirect = @{ '22222222-bbbb-0000-0000-000000000002' = 'Anonym' }
        $global:pdClidMembership = @{ 'dddddddd-1111-2222-3333-444444444444' = @('eeeeeeee-1111-2222-3333-444444444444', '33333333-cccc-0000-0000-000000000003'); 'ffffffff-1111-2222-3333-444444444444' = @() }
        $global:pdClidGroupNames = @{ 'dddddddd-1111-2222-3333-444444444444' = 'Support Agents'; 'ffffffff-1111-2222-3333-444444444444' = 'Sales' }
        function Get-CsCallingLineIdentity { [CmdletBinding()] param() $global:pdClidPolicies }
        function Get-CsOnlineUser { [CmdletBinding()] param($Identity)
            $pdUser = $global:pdClidUsers | Where-Object { $_.Identity -eq $Identity -or $_.UserPrincipalName -eq $Identity }
            if (-not $pdUser) { throw "Management object not found for identity '$Identity'." }
            return $pdUser
        }
        function Get-CsGroupPolicyAssignment { [CmdletBinding()] param($GroupId, $PolicyType)
            @($global:pdClidGroups | Where-Object { $_.PolicyType -eq $PolicyType -and (-not $GroupId -or $_.GroupId -eq $GroupId) })
        }
        function Get-CsUserPolicyAssignment { [CmdletBinding()] param($Identity, $PolicyType)
            if ($PolicyType -ne 'CallingLineIdentity') { return }
            $pdUser = Get-CsOnlineUser -Identity $Identity
            $pdSources = @()
            if ($global:pdClidDirect.ContainsKey($pdUser.Identity)) { $pdSources += [pscustomobject]@{ AssignmentType = 'Direct'; PolicyName = $global:pdClidDirect[$pdUser.Identity]; Reference = $null } }
            foreach ($pdAssignment in @($global:pdClidGroups | Sort-Object Priority)) {
                if (@($global:pdClidMembership[$pdAssignment.GroupId]) -contains $pdUser.Identity) { $pdSources += [pscustomobject]@{ AssignmentType = 'Group'; PolicyName = $pdAssignment.PolicyName; Reference = $pdAssignment.GroupId } }
            }
            if ($pdSources.Count -eq 0) { return }
            [pscustomobject]@{ PolicyType = 'CallingLineIdentity'; PolicyName = $pdSources[0].PolicyName; PolicySource = $pdSources }
        }
        function Get-MgGroup { [CmdletBinding()] param($GroupId, $Filter, [switch]$All, $Property)
            foreach ($pdKey in @($global:pdClidGroupNames.Keys)) {
                if ($GroupId -eq $pdKey -or $Filter -eq "displayName eq '$($global:pdClidGroupNames[$pdKey])'") { return [pscustomobject]@{ Id = $pdKey; DisplayName = $global:pdClidGroupNames[$pdKey] } }
            }
            if ($GroupId) { throw "Resource '$GroupId' does not exist." }
        }
        function Grant-CsCallingLineIdentity { [CmdletBinding()] param($Identity, $PolicyName)
            $pdUser = Get-CsOnlineUser -Identity $Identity
            if ($PolicyName) {
                if (-not ($global:pdClidPolicies | Where-Object { $_.Identity -eq "Tag:$PolicyName" })) { throw "Policy '$PolicyName' not found." }
                $global:pdClidDirect[$pdUser.Identity] = $PolicyName
            }
            else { $global:pdClidDirect.Remove($pdUser.Identity) }
        }
        function Remove-CsGroupPolicyAssignment { [CmdletBinding()] param($GroupId, $PolicyType)
            $pdOld = $global:pdClidGroups | Where-Object { $_.GroupId -eq $GroupId -and $_.PolicyType -eq $PolicyType }
            if (-not $pdOld) { throw "No assignment for group '$GroupId'." }
            [void]$global:pdClidGroups.Remove($pdOld)
            foreach ($pdItem in $global:pdClidGroups) { if ($pdItem.Priority -gt $pdOld.Priority) { $pdItem.Priority-- } }
        }
        function New-CsGroupPolicyAssignment { [CmdletBinding()] param($GroupId, $PolicyType, $PolicyName, $Rank)
            if ($PolicyType -ne 'CallingLineIdentity') { throw "Unknown policy type '$PolicyType'." }
            if (-not ($global:pdClidPolicies | Where-Object { $_.Identity -eq "Tag:$PolicyName" })) { throw "Policy '$PolicyName' not found." }
            if ([int]$Rank -lt 1 -or [int]$Rank -gt $global:pdClidGroups.Count + 1) { throw "Rank $Rank is out of range." }
            if ($global:pdClidGroups | Where-Object { $_.GroupId -eq $GroupId }) { throw "The group already has a $PolicyType assignment." }
            foreach ($pdItem in $global:pdClidGroups) { if ($pdItem.Priority -ge $Rank) { $pdItem.Priority++ } }
            $global:pdClidGroups.Add([pscustomobject]@{ GroupId = $GroupId; PolicyType = $PolicyType; PolicyName = $PolicyName; Priority = [int]$Rank })
        }
        """;

    /// <summary>Fails with what the tenant holds when it is not <see cref="ExpectedCallerIdState"/>.</summary>
    public static async Task AssertExpectedCallerIdStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var result = await tenant.ExecuteCommandWithDetailsAsync(CallerIdPolicies.GetReadCommand(CallerIdPolicies.User, "ben@contoso.com"), null, null, cancellationToken);
        var state = CallerIdPolicies.Parse(result.Output);
        var actual = string.Join("; ", state.GroupAssignments.OrderBy(item => item.GroupId, StringComparer.Ordinal).Select(item => $"{item.GroupId}={item.PolicyName}@{item.Rank}")) +
                     " | ben=" + state.Target?.DirectPolicy;
        Assert.True(string.Equals(ExpectedCallerIdState, actual, StringComparison.Ordinal), "The tenant holds: " + actual);
    }

    public const string FreeNumber = "+41441110002";
    public const string AnnaNumber = "+41441110001";
    public const string Ben = "ben@contoso.com";

    /// <summary>
    /// What the number inventory holds after both heads gave the free number to Ben and took
    /// Anna's number off her: number, status and owner per row.
    /// </summary>
    public const string ExpectedPhoneState =
        "+41441110001|Unassigned|; +41441110002|UserAssigned|22222222-bbbb-0000-0000-000000000002; +41441110003|Unassigned|";

    /// <summary>Fails with the whole inventory text when it is not <see cref="ExpectedPhoneState"/>.</summary>
    public static async Task AssertExpectedPhoneStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var result = await tenant.ExecuteCommandWithDetailsAsync(PhoneNumbers.GetListCommand(), null, null, cancellationToken);
        var actual = string.Join("; ", PhoneNumbers.ParseList(result.Output)
            .OrderBy(row => row.Number, StringComparer.Ordinal)
            .Select(row => $"{row.Number}|{row.Status}|{row.AssignedToId}"));
        Assert.True(string.Equals(ExpectedPhoneState, actual, StringComparison.Ordinal), "The inventory holds: " + actual);
    }

    public const string RunTenantId = "tenant-1";
    public const string RunGroup = "ttgrp-contoso-reception";
    public const string RunGroupId = "11111111-2222-3333-4444-555555555555";
    public const string RunAccount = "racq-contoso-reception@contoso.onmicrosoft.com";
    public const string RunAccountId = "66666666-2222-3333-4444-555555555555";
    public const string RunQueue = "cq-contoso-reception";
    public const string RunQueueId = "77777777-2222-3333-4444-555555555555";

    /// <summary>
    /// What is left after both heads rolled the run back: the objects that were in the tenant before
    /// the run, and none of the three the run created.
    /// </summary>
    public const string ExpectedRollbackState = "groups=ttgrp-fabrikam-sales; accounts=racq-fabrikam-sales@contoso.onmicrosoft.com; queues=cq-fabrikam-sales";

    /// <summary>A failed Guided Setup run that created an agent group, a resource account and a call queue.</summary>
    public static RunRecord SeedRun(RunJournalService journal)
    {
        var record = journal.Begin(RunKind.GuidedSetup, "test", RunTenantId, "Contoso", "contoso - reception");
        record.Objects.Add(new RunObject { Type = RunObjectType.M365Group, Name = RunGroup, ObjectId = RunGroupId, Step = 1 });
        record.Objects.Add(new RunObject { Type = RunObjectType.ResourceAccount, Name = RunAccount, ObjectId = RunAccountId, Step = 2 });
        record.Objects.Add(new RunObject { Type = RunObjectType.CallQueue, Name = RunQueue, ObjectId = RunQueueId, Step = 4 });
        record.State = RunState.Failed;
        journal.Save(record);
        return record;
    }

    /// <summary>Fails with what the tenant holds when it is not <see cref="ExpectedRollbackState"/>.</summary>
    public static async Task AssertExpectedRollbackStateAsync(IPowerShellContextService tenant, CancellationToken cancellationToken)
    {
        var result = await tenant.ExecuteCommandWithDetailsAsync(
            "Write-Host ('groups=' + (@($global:pdRunGroups | ForEach-Object { $_.DisplayName }) -join ',') + '; accounts=' + (@($global:pdRunAccounts | ForEach-Object { $_.UserPrincipalName }) -join ',') + '; queues=' + (@($global:pdRunQueues | ForEach-Object { $_.Name }) -join ','))",
            null, null, cancellationToken);
        Assert.True(string.Equals(ExpectedRollbackState, result.Output.Trim(), StringComparison.Ordinal), "The tenant holds: " + result.Output);
    }

    /// <summary>
    /// A tenant with the three objects of the run and three that were there before it. The stand-ins
    /// remove what the delete scripts of the pages remove, and nothing else.
    /// </summary>
    public const string RunTenant = """
        $global:pdRunGroups = @(
            [pscustomobject]@{ Id = '11111111-2222-3333-4444-555555555555'; DisplayName = 'ttgrp-contoso-reception' },
            [pscustomobject]@{ Id = '11111111-0000-0000-0000-00000000000f'; DisplayName = 'ttgrp-fabrikam-sales' })
        $global:pdRunAccounts = @(
            [pscustomobject]@{ Id = '66666666-2222-3333-4444-555555555555'; UserPrincipalName = 'racq-contoso-reception@contoso.onmicrosoft.com'; Queue = '77777777-2222-3333-4444-555555555555' },
            [pscustomobject]@{ Id = '66666666-0000-0000-0000-00000000000f'; UserPrincipalName = 'racq-fabrikam-sales@contoso.onmicrosoft.com'; Queue = '77777777-0000-0000-0000-00000000000f' })
        $global:pdRunQueues = @(
            [pscustomobject]@{ Identity = '77777777-2222-3333-4444-555555555555'; Name = 'cq-contoso-reception'; ApplicationInstances = @('66666666-2222-3333-4444-555555555555') },
            [pscustomobject]@{ Identity = '77777777-0000-0000-0000-00000000000f'; Name = 'cq-fabrikam-sales'; ApplicationInstances = @('66666666-0000-0000-0000-00000000000f') })
        function global:Get-MgGroup { [CmdletBinding()] param($Filter, [switch]$All, $GroupId)
            if ($GroupId) {
                $pdFound = $global:pdRunGroups | Where-Object { $_.Id -eq $GroupId }
                if (-not $pdFound) { throw "Group $GroupId does not exist." }
                return $pdFound
            }
            $global:pdRunGroups | Where-Object { $Filter -eq ("displayName eq '" + $_.DisplayName + "'") }
        }
        function global:Remove-MgGroup { [CmdletBinding()] param($GroupId)
            if (-not ($global:pdRunGroups | Where-Object { $_.Id -eq $GroupId })) { throw "Group $GroupId does not exist." }
            $global:pdRunGroups = @($global:pdRunGroups | Where-Object { $_.Id -ne $GroupId })
        }
        function global:Get-MgUser { [CmdletBinding()] param($Filter, $Property)
            $global:pdRunAccounts | Where-Object { $Filter -eq ("userPrincipalName eq '" + $_.UserPrincipalName + "'") }
        }
        function global:Remove-MgUser { [CmdletBinding()] param($UserId)
            if (-not ($global:pdRunAccounts | Where-Object { $_.Id -eq $UserId })) { throw "User $UserId does not exist." }
            $global:pdRunAccounts = @($global:pdRunAccounts | Where-Object { $_.Id -ne $UserId })
        }
        function global:Get-CsOnlineApplicationInstance { [CmdletBinding()] param($Identity)
            $pdFound = $global:pdRunAccounts | Where-Object { $_.UserPrincipalName -eq $Identity }
            if (-not $pdFound) { throw "Application instance $Identity was not found." }
            [pscustomobject]@{ ObjectId = $pdFound.Id; UserPrincipalName = $pdFound.UserPrincipalName }
        }
        function global:Get-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param($Identity)
            $pdFound = $global:pdRunAccounts | Where-Object { $_.Id -eq $Identity }
            if (-not $pdFound -or -not $pdFound.Queue) { throw "No association." }
            [pscustomobject]@{ Id = $pdFound.Id; ConfigurationId = $pdFound.Queue }
        }
        function global:Remove-CsOnlineApplicationInstanceAssociation { [CmdletBinding()] param($Identities)
            foreach ($pdId in @($Identities)) {
                foreach ($pdAccount in @($global:pdRunAccounts | Where-Object { $_.Id -eq $pdId })) { $pdAccount.Queue = $null }
                foreach ($pdQueue in $global:pdRunQueues) { $pdQueue.ApplicationInstances = @($pdQueue.ApplicationInstances | Where-Object { $_ -ne $pdId }) }
            }
        }
        function global:Get-CsCallQueue { [CmdletBinding()] param($NameFilter, $Identity)
            $global:pdRunQueues | Where-Object { (-not $NameFilter -or $_.Name -like "*$NameFilter*") -and (-not $Identity -or $_.Identity -eq $Identity) }
        }
        function global:Remove-CsCallQueue { [CmdletBinding()] param($Identity)
            if (-not ($global:pdRunQueues | Where-Object { $_.Identity -eq $Identity })) { throw "Call queue $Identity does not exist." }
            $global:pdRunQueues = @($global:pdRunQueues | Where-Object { $_.Identity -ne $Identity })
        }
        function global:Get-CsAutoAttendant { [CmdletBinding()] param($NameFilter, $Identity) }
        """;

    /// <summary>
    /// Stand-ins for the commands that say who is signed in. Like the real Microsoft Teams and
    /// Microsoft Graph modules they keep ONE sign-in for the whole process: every session reads
    /// the same <c>$global:pdProcess</c>, whatever profile it belongs to.
    /// </summary>
    public const string ProfileTenant = """
        function global:Get-CsTenant { [CmdletBinding()] param()
            if (-not $global:pdProcess.Teams) { throw 'You must call the Connect-MicrosoftTeams cmdlet before calling any other cmdlets.' }
            [pscustomobject]@{ TenantId = $global:pdProcess.Teams.Id; DisplayName = $global:pdProcess.Teams.Name; VerifiedDomains = @([pscustomobject]@{ Name = $global:pdProcess.Teams.Domain }) }
        }
        function global:Get-MgContext { [CmdletBinding()] param()
            if (-not $global:pdProcess.Graph) { return $null }
            [pscustomobject]@{ TenantId = $global:pdProcess.Graph.Id; Account = $global:pdProcess.Graph.Account }
        }
        function global:Get-CsCallQueue { [CmdletBinding()] param($NameFilter, $First)
            if (-not $global:pdProcess.Teams) { throw 'You must call the Connect-MicrosoftTeams cmdlet before calling any other cmdlets.' }
            $global:pdProcess.Reads = [int]$global:pdProcess.Reads + 1
        }
        """;

    /// <summary>
    /// Runs in place of a head's connect script for Microsoft Teams: the customer who is at the
    /// browser (<see cref="SimulatedTenantPowerShell.AtTheBrowser"/>) becomes the Teams sign-in of
    /// the process, and the output is the one the real script writes.
    /// </summary>
    public const string ConnectTeamsStandIn = """
        $global:pdProcess.Teams = $global:pdProcess.Browser
        Write-Host ("Connected to tenant: " + $global:pdProcess.Teams.Name + " (" + $global:pdProcess.Teams.Id + ")")
        Write-Host "SUCCESS: Connected to Microsoft Teams"
        """;

    /// <summary>The same for Microsoft Graph.</summary>
    public const string ConnectGraphStandIn = """
        $global:pdProcess.Graph = $global:pdProcess.Browser
        Write-Host "SUCCESS: Connected to Microsoft Graph"
        """;

    /// <summary>A read of the tenant that a head must not send while the sign-in in place is not the profile's own.</summary>
    public const string TenantRead = "Get-CsCallQueue -First 1 | Out-Null; Write-Host 'SUCCESS: read'";

    /// <summary>The profile has no connection and nothing blocks a sign-in: the state before the first sign-in of the process.</summary>
    public static void AssertNotSignedIn(ISessionManager session, TenantIdentityGuard identity)
    {
        Assert.False(session.TeamsConnected);
        Assert.False(session.GraphConnected);
        Assert.Empty(identity.Problems);
    }

    /// <summary>
    /// The state after a switch to a profile while the sign-ins of another profile are in place:
    /// the profile is not connected, the guard names both sign-ins, and the head sends nothing.
    /// It is the same for a profile with an expected tenant and for one without.
    /// </summary>
    public static void AssertSignInsOfAnotherProfile(ISessionManager session, TenantIdentityGuard identity)
    {
        Assert.False(session.TeamsConnected);
        Assert.False(session.GraphConnected);
        Assert.Equal(
            new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile },
            identity.Problems.Select(problem => problem.Code));
    }

    /// <summary>The profile signed in to Microsoft Teams, and Microsoft Graph still has the sign-in of another profile.</summary>
    public static void AssertOnlyTeamsIsOwn(ISessionManager session, TenantIdentityGuard identity)
    {
        Assert.True(session.TeamsConnected);
        Assert.Equal(TenantIdentity.GraphSignInOfOtherProfile, Assert.Single(identity.Problems).Code);
    }

    /// <summary>The profile in use made both sign-ins that are in place: it is connected and nothing is blocked.</summary>
    public static void AssertConnectedAs(string customer, ISessionManager session, TenantIdentityGuard identity)
    {
        Assert.True(session.TeamsConnected);
        Assert.True(session.GraphConnected);
        Assert.Equal(customer + " AG", session.TenantName);
        Assert.Equal(customer + "-tenant-id", session.TenantId);
        Assert.Empty(identity.Problems);
    }

    /// <summary>
    /// The end of the profile scenario in both heads. Contoso signed in, Fabrikam signed in,
    /// Contoso signed in again, and a profile that never signed in was looked at in between: the
    /// session of Contoso is in use, the sign-ins in place are its own, and the tenant was read
    /// only while that was so.
    /// </summary>
    public static void AssertBackOnContoso(SimulatedTenantPowerShell tenant, ISessionManager session, TenantIdentityGuard identity, string contosoProfileId)
    {
        Assert.Equal(contosoProfileId, tenant.SessionKey);
        AssertConnectedAs("Contoso", session, identity);
        Assert.Equal("contoso.com", identity.Expectation.Tenant);
        Assert.Equal("Contoso-tenant-id", ((System.Collections.Hashtable)tenant.Process["Teams"]!)["Id"]);
        Assert.Equal(ExpectedTenantReads, tenant.TenantReads);
    }

    /// <summary>How often the scenario reads the tenant: once after each of its three complete sign-ins and once at its end.</summary>
    public const int ExpectedTenantReads = 4;

    /// <summary>
    /// The profile scenario, the same for both heads. Three customers share one process, and so one
    /// Microsoft Teams sign-in and one Microsoft Graph sign-in: a profile is connected only with
    /// the sign-ins it made itself, and a head sends nothing to a tenant while that is not so.
    /// Contoso and Fabrikam name the organization they expect; Northwind names none and never
    /// signs in, which is the case that reached the tenant of another customer before.
    /// </summary>
    public static async Task RunProfileScenarioAsync(SimulatedTenantPowerShell tenant, ProfileHead head, string contosoProfileId)
    {
        async Task NothingIsSentAsync()
        {
            var executed = tenant.Executed.Count;
            Assert.False(await head.ReadTenant());
            Assert.Equal(executed, tenant.Executed.Count);
        }

        // The first customer of the process: no sign-in is in place.
        await head.Switch("Contoso");
        AssertNotSignedIn(head.Session, head.Identity);
        tenant.AtTheBrowser("Contoso");
        await head.ConnectTeams();
        await head.ConnectGraph();
        AssertConnectedAs("Contoso", head.Session, head.Identity);
        Assert.True(await head.ReadTenant());

        // Fabrikam finds the sign-ins of Contoso. They are not its own, although it has its own session.
        await head.Switch("Fabrikam");
        AssertSignInsOfAnotherProfile(head.Session, head.Identity);
        await NothingIsSentAsync();
        tenant.AtTheBrowser("Fabrikam");
        await head.ConnectTeams();
        // One sign-in is not enough: Microsoft Graph is still signed in for Contoso.
        AssertOnlyTeamsIsOwn(head.Session, head.Identity);
        await NothingIsSentAsync();
        await head.ConnectGraph();
        AssertConnectedAs("Fabrikam", head.Session, head.Identity);
        Assert.True(await head.ReadTenant());

        // Back on Contoso: its session is in use again, but the sign-ins are now the ones of Fabrikam.
        await head.Switch("Contoso");
        AssertSignInsOfAnotherProfile(head.Session, head.Identity);
        await NothingIsSentAsync();
        tenant.AtTheBrowser("Contoso");
        await head.ConnectTeams();
        AssertOnlyTeamsIsOwn(head.Session, head.Identity);
        await NothingIsSentAsync();
        await head.ConnectGraph();
        AssertConnectedAs("Contoso", head.Session, head.Identity);
        Assert.True(await head.ReadTenant());

        // A profile that expects no organization and never signed in: nothing tells it apart from
        // Contoso except the record of who signed in.
        await head.Switch("Northwind");
        AssertSignInsOfAnotherProfile(head.Session, head.Identity);
        await NothingIsSentAsync();

        // Nobody signed in since Contoso did: its sign-ins are still in place and are used again.
        await head.Switch("Contoso");
        Assert.True(await head.ReadTenant());
        AssertBackOnContoso(tenant, head.Session, head.Identity, contosoProfileId);
    }

    /// <summary>A tenant with two employees, one resource account and three numbers.</summary>
    public const string PhoneTenant = """
        $global:pdFakeUsers = @(
            [pscustomobject]@{ Identity = '11111111-aaaa-0000-0000-000000000001'; UserPrincipalName = 'anna@contoso.com'; DisplayName = 'Anna Muster'; AccountType = 'User'; LineUri = 'tel:+41441110001'; FeatureTypes = @('Teams', 'PhoneSystem') },
            [pscustomobject]@{ Identity = '22222222-bbbb-0000-0000-000000000002'; UserPrincipalName = 'ben@contoso.com'; DisplayName = 'Ben Beispiel'; AccountType = 'User'; LineUri = ''; FeatureTypes = @('Teams', 'PhoneSystem') },
            [pscustomobject]@{ Identity = '33333333-cccc-0000-0000-000000000003'; UserPrincipalName = 'raaa-contoso-main@contoso.com'; DisplayName = 'raaa-contoso-main'; AccountType = 'ResourceAccount'; LineUri = ''; FeatureTypes = @('VoiceApp') }
        )
        $global:pdFakeNumbers = @(
            [pscustomobject]@{ TelephoneNumber = '+41441110001'; NumberType = 'CallingPlan'; PstnAssignmentStatus = 'UserAssigned'; AssignedPstnTargetId = '11111111-aaaa-0000-0000-000000000001'; City = 'Zürich'; Capability = @('UserAssignment') },
            [pscustomobject]@{ TelephoneNumber = '+41441110002'; NumberType = 'CallingPlan'; PstnAssignmentStatus = 'Unassigned'; AssignedPstnTargetId = $null; City = 'Zürich'; Capability = @('UserAssignment') },
            [pscustomobject]@{ TelephoneNumber = '+41441110003'; NumberType = 'OperatorConnect'; PstnAssignmentStatus = 'Unassigned'; AssignedPstnTargetId = $null; City = ''; Capability = @('VoiceApplicationAssignment') }
        )
        $global:pdFailSetFor = @()
        function global:Get-CsOnlineUser {
            [CmdletBinding()] param([string]$Identity)
            $pdFound = $global:pdFakeUsers | Where-Object { $_.Identity -eq $Identity -or $_.UserPrincipalName -eq $Identity } | Select-Object -First 1
            if (-not $pdFound) { throw "User $Identity not found" }
            $pdFound
        }
        function global:Get-CsPhoneNumberAssignment {
            # The parameters of the real cmdlet: an unknown name fails the call, as it does in Teams.
            [CmdletBinding(PositionalBinding = $false)] param([string]$TelephoneNumber, [string]$TelephoneNumberContain, [string]$PstnAssignmentStatus, [int]$Top = 500, [int]$Skip = 0)
            if ($Top -gt 1000) { throw "Top cannot be greater than 1000." }
            $pdResult = @($global:pdFakeNumbers)
            if ($TelephoneNumber) { $pdResult = @($pdResult | Where-Object { $_.TelephoneNumber -eq $TelephoneNumber }) }
            if ($TelephoneNumberContain) { $pdResult = @($pdResult | Where-Object { ($_.TelephoneNumber -replace '\D', '') -like "*$TelephoneNumberContain*" }) }
            if ($PstnAssignmentStatus) { $pdResult = @($pdResult | Where-Object { $_.PstnAssignmentStatus -eq $PstnAssignmentStatus }) }
            $pdResult | Select-Object -Skip $Skip -First $Top
        }
        function global:Set-CsPhoneNumberAssignment {
            [CmdletBinding()] param([string]$Identity, [string]$PhoneNumber, [string]$PhoneNumberType)
            if ($global:pdFailSetFor -contains $Identity) { throw "The user lacks appropriate licenses." }
            $pdUser = $global:pdFakeUsers | Where-Object { $_.Identity -eq $Identity }
            $pdRow = $global:pdFakeNumbers | Where-Object { $_.TelephoneNumber -eq $PhoneNumber }
            if (-not $pdRow) {
                $pdRow = [pscustomobject]@{ TelephoneNumber = $PhoneNumber; NumberType = $PhoneNumberType; PstnAssignmentStatus = 'Unassigned'; AssignedPstnTargetId = $null; City = ''; Capability = @() }
                $global:pdFakeNumbers += $pdRow
            }
            $pdRow.AssignedPstnTargetId = $Identity
            $pdRow.PstnAssignmentStatus = if ($pdUser.AccountType -eq 'User') { 'UserAssigned' } else { 'VoiceApplicationAssigned' }
            $pdUser.LineUri = "tel:$PhoneNumber"
        }
        function global:Remove-CsPhoneNumberAssignment {
            [CmdletBinding()] param([string]$Identity, [string]$PhoneNumber, [string]$PhoneNumberType)
            $pdRow = $global:pdFakeNumbers | Where-Object { $_.TelephoneNumber -eq $PhoneNumber }
            $pdRow.AssignedPstnTargetId = $null
            $pdRow.PstnAssignmentStatus = 'Unassigned'
            ($global:pdFakeUsers | Where-Object { $_.Identity -eq $Identity }).LineUri = ''
        }
        """;

    /// <summary>Stand-ins for the Teams cmdlets. They keep one call queue and one auto attendant and change them like Teams does.</summary>
    public const string Teams = """
        $global:pdFakeQueue = [pscustomobject]@{
            Identity = 'aaaaaaaa-1111-2222-3333-444444444444'; Name = 'Support CQ'; RoutingMethod = 'Attendant'; AgentAlertTime = 30; LanguageId = 'de-DE'
            WelcomeTextToSpeechPrompt = 'Willkommen'; WelcomeMusicResourceId = $null; AllowOptOut = $true; PresenceBasedRouting = $false; ConferenceMode = $true
            DistributionLists = @('dddddddd-1111-2222-3333-444444444444'); OverflowThreshold = 50; OverflowAction = 'DisconnectWithBusy'; OverflowActionTarget = $null
            TimeoutThreshold = 1200; TimeoutAction = 'Disconnect'; TimeoutActionTarget = $null
        }
        function Get-CsCallQueue { [CmdletBinding()] param($Identity, $NameFilter)
            if ($Identity -eq $global:pdFakeQueue.Identity -or $NameFilter -eq 'Support CQ') { return $global:pdFakeQueue }
            if ($NameFilter -eq 'Twin CQ') { return @([pscustomobject]@{ Name = 'Twin CQ'; Identity = '1' }, [pscustomobject]@{ Name = 'Twin CQ'; Identity = '2' }) }
        }
        function Set-CsCallQueue { [CmdletBinding()] param($Identity, $RoutingMethod, $AgentAlertTime, $LanguageId, $WelcomeTextToSpeechPrompt, $AllowOptOut, $PresenceBasedRouting, $ConferenceMode, $DistributionLists, $OverflowThreshold, $OverflowAction, $OverflowActionTarget, $TimeoutThreshold, $TimeoutAction, $TimeoutActionTarget,
                $OverflowDisconnectTextToSpeechPrompt, $OverflowRedirectPersonTextToSpeechPrompt, $OverflowRedirectVoiceAppTextToSpeechPrompt, $OverflowRedirectPhoneNumberTextToSpeechPrompt, $OverflowRedirectVoicemailTextToSpeechPrompt, $OverflowSharedVoicemailTextToSpeechPrompt,
                $TimeoutDisconnectTextToSpeechPrompt, $TimeoutRedirectPersonTextToSpeechPrompt, $TimeoutRedirectVoiceAppTextToSpeechPrompt, $TimeoutRedirectPhoneNumberTextToSpeechPrompt, $TimeoutRedirectVoicemailTextToSpeechPrompt, $TimeoutSharedVoicemailTextToSpeechPrompt)
            if ($PSBoundParameters.ContainsKey('AgentAlertTime') -and $AgentAlertTime -eq 99) { throw 'The agent alert time 99 is not accepted.' }
            # Like Teams: a shared voicemail without any announcement is refused.
            foreach ($pdExit in @('Overflow', 'Timeout')) {
                if ($PSBoundParameters["${pdExit}Action"] -eq 'SharedVoicemail' -and -not $PSBoundParameters["${pdExit}SharedVoicemailTextToSpeechPrompt"] -and -not $global:pdFakeQueue."${pdExit}SharedVoicemailTextToSpeechPrompt" -and -not $global:pdFakeQueue."${pdExit}SharedVoicemailAudioFilePrompt") {
                    throw "$pdExit shared voicemail needs a greeting."
                }
            }
            $global:pdFakeQueueCalls += , @($PSBoundParameters.Keys | Where-Object { $_ -notin @('Identity', 'WarningAction', 'ErrorAction') } | Sort-Object)
            foreach ($pdKey in @($PSBoundParameters.Keys)) {
                if ($pdKey -in @('Identity', 'WarningAction', 'ErrorAction')) { continue }
                $pdNew = $PSBoundParameters[$pdKey]
                if ($pdKey -like '*ActionTarget') {
                    $pdText = [string]$pdNew
                    $pdType = if ($pdText -match '^tel:') { 'Phone' } elseif ($pdText -eq 'cccccccc-1111-2222-3333-444444444444') { 'ApplicationEndpoint' } elseif ($pdText -eq 'dddddddd-1111-2222-3333-444444444444') { 'Group' } else { 'User' }
                    $pdNew = [pscustomobject]@{ Id = $pdText; Type = $pdType }
                }
                $global:pdFakeQueue | Add-Member -NotePropertyName $pdKey -NotePropertyValue $pdNew -Force
            }
        }
        $global:pdFakeQueueCalls = @()
        function Get-CsOnlineUser { [CmdletBinding()] param($Identity)
            if ($Identity -in @('support@contoso.com', 'cccccccc-1111-2222-3333-444444444444')) {
                return [pscustomobject]@{ Identity = 'cccccccc-1111-2222-3333-444444444444'; UserPrincipalName = 'support@contoso.com'; AccountType = 'ResourceAccount' }
            }
            if ($Identity -in @('anna@contoso.com', 'eeeeeeee-1111-2222-3333-444444444444')) {
                return [pscustomobject]@{ Identity = 'eeeeeeee-1111-2222-3333-444444444444'; UserPrincipalName = 'anna@contoso.com'; AccountType = 'User' }
            }
            throw "The account '$Identity' was not found."
        }
        function New-CsAutoAttendantPrompt { [CmdletBinding()] param($TextToSpeechPrompt, $AudioFilePrompt) [pscustomobject]@{ TextToSpeechPrompt = $TextToSpeechPrompt; AudioFilePrompt = $AudioFilePrompt } }
        function New-CsAutoAttendantCallableEntity { [CmdletBinding()] param($Identity, $Type) [pscustomobject]@{ Id = $Identity; Type = $Type } }
        function New-CsAutoAttendantMenuOption { [CmdletBinding()] param($Action, $DtmfResponse, $CallTarget) [pscustomobject]@{ Action = $Action; DtmfResponse = $DtmfResponse; CallTarget = $CallTarget } }
        function New-CsAutoAttendantMenu { [CmdletBinding()] param($Name, $MenuOptions) [pscustomobject]@{ Name = $Name; MenuOptions = @($MenuOptions) } }
        function New-CsOnlineTimeRange { [CmdletBinding()] param($Start, $End) [pscustomobject]@{ Start = [TimeSpan]$Start; End = [TimeSpan]$End } }
        $global:pdFakeSchedule = [pscustomobject]@{
            Id = 'sched-1'; Name = 'After Hours Schedule'; AssociatedConfigurationIds = @('bbbbbbbb-1111-2222-3333-444444444444', 'another-attendant')
            WeeklyRecurrentSchedule = [pscustomobject]@{
                MondayHours = @((New-CsOnlineTimeRange -Start '08:00' -End '12:00'), (New-CsOnlineTimeRange -Start '13:00' -End '17:00'))
                TuesdayHours = @((New-CsOnlineTimeRange -Start '08:00' -End '17:00'))
                WednesdayHours = @(); ThursdayHours = @(); FridayHours = @(); SaturdayHours = @(); SundayHours = @()
            }
        }
        function Get-CsOnlineSchedule { [CmdletBinding()] param($Id) $global:pdFakeSchedule }
        function Set-CsOnlineSchedule { [CmdletBinding()] param($Instance) $global:pdFakeSchedule = $Instance }
        $global:pdFakeAttendant = [pscustomobject]@{
            Identity = 'bbbbbbbb-1111-2222-3333-444444444444'; Name = 'Main AA'; LanguageId = 'de-DE'; TimeZoneId = 'W. Europe Standard Time'
            DefaultCallFlow = [pscustomobject]@{
                Id = 'flow-default'; Greetings = @((New-CsAutoAttendantPrompt -TextToSpeechPrompt 'Willkommen'))
                Menu = [pscustomobject]@{ Name = 'Main menu'; MenuOptions = @(
                    (New-CsAutoAttendantMenuOption -Action TransferCallToTarget -DtmfResponse Tone1 -CallTarget ([pscustomobject]@{ Id = 'x' })),
                    (New-CsAutoAttendantMenuOption -Action TransferCallToTarget -DtmfResponse Tone2 -CallTarget ([pscustomobject]@{ Id = 'y' }))) }
            }
            CallFlows = @([pscustomobject]@{ Id = 'flow-after'; Greetings = @(); Menu = [pscustomobject]@{ Name = 'Closed'; MenuOptions = @((New-CsAutoAttendantMenuOption -Action DisconnectCall -DtmfResponse Automatic)) } })
            CallHandlingAssociations = @([pscustomobject]@{ Type = 'AfterHours'; ScheduleId = 'sched-1'; CallFlowId = 'flow-after' })
        }
        function Get-CsAutoAttendant { [CmdletBinding()] param($Identity, $NameFilter)
            if ($Identity -eq $global:pdFakeAttendant.Identity -or $NameFilter -eq 'Main AA') { return $global:pdFakeAttendant }
        }
        function Set-CsAutoAttendant { [CmdletBinding()] param($Instance) $global:pdFakeAttendant = $Instance }
        """;
}

/// <summary>
/// What the profile scenario needs from a head: its own switch, its own two sign-ins, and a read
/// of the tenant that answers false when the head did not send it.
/// </summary>
public sealed record ProfileHead(
    ISessionManager Session,
    TenantIdentityGuard Identity,
    Func<string, Task> Switch,
    Func<Task> ConnectTeams,
    Func<Task> ConnectGraph,
    Func<Task<bool>> ReadTenant);

/// <summary>
/// Runs every script in a real PowerShell engine that holds the simulated tenant. It returns what
/// the script wrote, like the app's own host does, so a head that works with it runs its real
/// scripts and reads their real output. Like the app's host it keeps one engine per session key:
/// a variable of one session is not there in another. What the real modules keep for the whole
/// process (the sign-ins) is in <see cref="Process"/>, which every session sees.
/// </summary>
public sealed class SimulatedTenantPowerShell : IPowerShellContextService
{
    private readonly Dictionary<string, PowerShell> _sessions = new(StringComparer.Ordinal);
    private readonly List<(Func<string, bool> Matches, string Script)> _standIns = new();

    /// <summary>The state of the whole process, as <c>$global:pdProcess</c> in every session.</summary>
    public System.Collections.Hashtable Process { get; } = System.Collections.Hashtable.Synchronized(new System.Collections.Hashtable());

    /// <summary>How often a head read the tenant with <see cref="SimulatedTenant.TenantRead"/>.</summary>
    public int TenantReads => Process["Reads"] is int reads ? reads : 0;

    /// <summary>The customer whose account the operator uses at the next sign-in in the browser.</summary>
    public void AtTheBrowser(string customer)
        => Process["Browser"] = new System.Collections.Hashtable
        {
            ["Id"] = customer + "-tenant-id",
            ["Name"] = customer + " AG",
            ["Domain"] = customer.ToLowerInvariant() + ".com",
            ["Account"] = "admin@" + customer.ToLowerInvariant() + ".com"
        };

    /// <summary>
    /// Runs another script in place of one a head sends. A head's connect scripts import the real
    /// modules by path and open a browser; the stand-in does what a finished sign-in does.
    /// </summary>
    public void StandIn(Func<string, bool> matches, string script) => _standIns.Add((matches, script));
    private readonly string _tenant;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PowerShell _shell;

    /// <param name="tenant">The stand-ins to load. Without it: the call queue and auto attendant of <see cref="SimulatedTenant.Teams"/>.</param>
    public SimulatedTenantPowerShell(string? tenant = null)
    {
        _tenant = tenant ?? SimulatedTenant.Teams;
        _shell = Open(string.Empty);
    }

    public string SessionKey { get; private set; } = string.Empty;

    public void UseSession(string key)
    {
        SessionKey = key ?? string.Empty;
        _shell = _sessions.TryGetValue(SessionKey, out var existing) ? existing : Open(SessionKey);
    }

    public void CloseSession(string key)
    {
        if (!string.Equals(key, SessionKey, StringComparison.Ordinal) && _sessions.Remove(key ?? string.Empty, out var closed))
        {
            closed.Dispose();
        }
    }

    private PowerShell Open(string key)
    {
        var shell = PowerShell.Create();
        shell.AddScript("param($process) $global:pdProcess = $process").AddArgument(Process).Invoke();
        shell.Commands.Clear();
        shell.AddScript(_tenant).Invoke();
        Assert.True(shell.Streams.Error.Count == 0, string.Join("; ", shell.Streams.Error.Select(error => error.ToString())));
        _sessions[key] = shell;
        return shell;
    }

    /// <summary>Every script a head sent, in order.</summary>
    public List<string> Executed { get; } = new();

    public async Task<string> ExecuteCommandAsync(string command, CancellationToken cancellationToken = default)
        => (await ExecuteCommandWithDetailsAsync(command, null, null, cancellationToken)).Output;

    public async Task<string> ExecuteCommandAsync(string command, Dictionary<string, string>? environmentVariables, CancellationToken cancellationToken = default)
        => (await ExecuteCommandWithDetailsAsync(command, environmentVariables, null, cancellationToken)).Output;

    public async Task<PowerShellExecutionResult> ExecuteCommandWithDetailsAsync(
        string command,
        Dictionary<string, string>? environmentVariables,
        IProgress<PowerShellProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Executed.Add(command);
            _shell.Commands.Clear();
            _shell.Streams.ClearStreams();
            var output = new List<string>();
            var script = _standIns.FirstOrDefault(standIn => standIn.Matches(command)).Script ?? command;
            foreach (var item in _shell.AddScript(script).Invoke())
            {
                if (item is not null)
                {
                    output.Add(item.ToString() ?? string.Empty);
                }
            }

            // The app's host stops a script when its caller cancels, and its output is lost.
            cancellationToken.ThrowIfCancellationRequested();

            // Like the app's host, a warning is part of the output.
            var written = _shell.Streams.Information.Select(record => record.MessageData?.ToString() ?? string.Empty).Concat(output)
                .Concat(_shell.Streams.Warning.Select(warning => "WARNING: " + warning));
            var errors = _shell.Streams.Error
                .Select(error => new PowerShellErrorInfo { Message = error.ToString() })
                .ToList();
            return new PowerShellExecutionResult
            {
                Output = string.Join("\n", written.Concat(errors.Select(error => "ERROR: " + error.Message))),
                HadErrors = errors.Count > 0,
                Errors = errors
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> IsConnectedAsync(string service, CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task<string> GetConnectionStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult("Connected");

    public void Dispose()
    {
        foreach (var shell in _sessions.Values)
        {
            shell.Dispose();
        }

        _gate.Dispose();
    }
}
