using System.Management.Automation.Language;
using System.Text.Json;
using PhoneDesk.Mcp.Tools;
using PhoneDesk.Operations;

namespace PhoneDesk.IntegrationTests.Mcp;

/// <summary>
/// Changes to a call queue or an auto attendant that exists. The read and the save scripts run in
/// a real PowerShell engine against stand-ins that keep the object, so a save is checked by a new read.
/// </summary>
public sealed class ObjectEditTests
{
    private const string QueueId = "aaaaaaaa-1111-2222-3333-444444444444";
    private const string AttendantId = "bbbbbbbb-1111-2222-3333-444444444444";
    private const string AccountId = "cccccccc-1111-2222-3333-444444444444";
    private const string GroupId = "dddddddd-1111-2222-3333-444444444444";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Run(params string[] scripts) => McpHolidayCallHandlingTests.RunPowerShell(scripts.Prepend(PhoneDesk.TestShared.SimulatedTenant.Teams).ToArray());

    private static Dictionary<string, string?> Wanted(params (string Key, string Value)[] values)
        => values.ToDictionary(value => value.Key, value => (string?)value.Value);

    [Fact]
    public void CallQueue_SendsOnlyWhatDiffersAndReportsEachSetting()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, "Support CQ")));
        Assert.Equal(QueueId, state.Id);
        Assert.Equal("Attendant", state.Values["routingMethod"]);
        Assert.Equal("true", state.Values["allowOptOut"]);
        Assert.Equal("DisconnectWithBusy", state.Values["overflowAction"]);

        // The same value, in another case, is not a change. The alert time the stand-in refuses is one.
        var assessment = ObjectEdit.Assess(state, Wanted(
            ("routingMethod", "longestidle"), ("language", "de-DE"), ("agentAlertTime", "99"),
            ("greetingText", "Guten Tag, \"Contoso\" & $Partner's Hotline"),
            ("timeoutAction", "Forward"), ("timeoutTarget", "support@contoso.com"), ("allowOptOut", "no")));
        Assert.Empty(assessment.Blockers);
        Assert.Equal(new[] { "routingMethod", "agentAlertTime", "greetingText", "allowOptOut", "timeoutAction", "timeoutTarget" }, assessment.Changes.Select(change => change.Key));
        Assert.Equal("LongestIdle", assessment.Changes[0].New);
        // An action and its target are one step.
        Assert.Equal(new[] { "routingMethod", "agentAlertTime", "greetingText", "allowOptOut", "timeoutAction" }, ObjectEdit.Steps(assessment));

        var script = ObjectEdit.GetApplyCommand(assessment);
        Parser.ParseInput(script, out _, out var errors);
        Assert.Empty(errors);
        // No value is part of the script text.
        Assert.DoesNotContain("Partner", script);
        Assert.DoesNotContain("support@contoso.com", script);

        var output = Run(script, ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId));
        var outcomes = ObjectEdit.ParseOutcome(assessment, output).ToDictionary(outcome => outcome.Key, outcome => outcome);
        Assert.True(outcomes["routingMethod"].Saved);
        Assert.True(outcomes["greetingText"].Saved);
        Assert.True(outcomes["timeoutAction"].Saved);
        Assert.True(outcomes["timeoutTarget"].Saved);
        // One setting failed: the others were saved all the same, and this one says why.
        Assert.False(outcomes["agentAlertTime"].Saved);
        Assert.Contains("not accepted", outcomes["agentAlertTime"].Message);

        var after = ObjectEdit.Parse(EditObjectKind.CallQueue, output);
        Assert.Equal("LongestIdle", after.Values["routingMethod"]);
        Assert.Equal("Guten Tag, \"Contoso\" & $Partner's Hotline", after.Values["greetingText"]);
        Assert.Equal("false", after.Values["allowOptOut"]);
        Assert.Equal("Forward", after.Values["timeoutAction"]);
        // The sign-in name was resolved to the ID of the account.
        Assert.Equal(AccountId, after.Values["timeoutTarget"]);
        Assert.Equal("30", after.Values["agentAlertTime"]);
        Assert.Equal(new[] { "agentAlertTime", "timeoutTarget" }, ObjectEdit.NotAsWanted(assessment, after).Select(change => change.Key));
        // With the script output the resolved ID is known: the target was saved as wanted, and only
        // the alert time the stand-in refused is still open.
        Assert.Equal(AccountId, ObjectEdit.ResolvedTargets(output)["support@contoso.com"]);
        Assert.Equal(new[] { "agentAlertTime" }, ObjectEdit.NotAsWanted(assessment, after, output).Select(change => change.Key));
    }

    [Fact]
    public void CallQueue_WithAnAudioGreeting_LocksTheGreetingText()
    {
        // Teams names the audio file of the greeting WelcomeMusicResourceId on the call queue object.
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(
            "$global:pdFakeQueue.WelcomeMusicResourceId = 'e5c4b2a0-0000-4000-8000-000000000001'",
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));

        Assert.Contains("audio file", state.Locked["greetingText"]);
        Assert.Equal("locked", Assert.Single(ObjectEdit.Assess(state, Wanted(("greetingText", "Hallo"))).Blockers).Code);
    }

    [Fact]
    public void Values_AreCheckedBeforeAnythingIsSent()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));

        var bad = ObjectEdit.Assess(state, Wanted(
            ("routingMethod", "Fastest"), ("agentAlertTime", "5"), ("allowOptOut", "maybe"), ("agentGroups", "the support group"),
            ("overflowAction", "Forward"), ("colour", "blue")));
        Assert.Equal(new[] { "unknownField", "invalid", "invalid", "invalid", "invalid", "targetMissing" }, bad.Blockers.Select(blocker => blocker.Code));
        Assert.False(bad.CanApply);
        Assert.Throws<InvalidOperationException>(() => ObjectEdit.GetApplyCommand(bad));

        // Nothing differs: there is nothing to save.
        var same = ObjectEdit.Assess(state, Wanted(("routingMethod", "Attendant"), ("agentGroups", GroupId.ToUpperInvariant())));
        Assert.Empty(same.Changes);
        Assert.False(same.CanApply);

        // A name two objects have, and a name none has.
        var twice = Assert.Throws<InvalidDataException>(() => ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, "Twin CQ"))));
        Assert.Contains("2 call queues are named", twice.Message);
        Assert.Contains("No call queue", Assert.Throws<InvalidDataException>(() => ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, "Nobody")))).Message);
    }

    [Fact]
    public void AutoAttendant_ChangesHoursGreetingsAndTheAfterHoursAction()
    {
        var state = ObjectEdit.Parse(EditObjectKind.AutoAttendant, Run(ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, "Main AA")));
        Assert.Equal("Mon 08:00-12:00,13:00-17:00; Tue 08:00-17:00; Wed closed; Thu closed; Fri closed; Sat closed; Sun closed", state.Values["businessHours"]);
        Assert.Equal("Willkommen", state.Values["greetingText"]);
        Assert.Equal(ObjectEdit.Disconnect, state.Values["afterHoursAction"]);
        // The call flow in opening hours has a menu with keys: its action is not changed here.
        Assert.Contains("menu with keys", state.Locked["defaultAction"]);
        Assert.Contains(state.Notes, note => note.Contains("shared", StringComparison.Ordinal));

        var locked = ObjectEdit.Assess(state, Wanted(("defaultAction", "Disconnect")));
        Assert.Equal("locked", Assert.Single(locked.Blockers).Code);

        var assessment = ObjectEdit.Assess(state, Wanted(
            ("businessHours", "mon 08:00-17:00; Sat 09:00-12:00; Sun 00:00-24:00"),
            ("timeZone", "UTC"), ("afterHoursGreetingText", "Wir sind geschlossen."),
            ("afterHoursAction", "Transfer"), ("afterHoursTarget", "support@contoso.com")));
        Assert.Empty(assessment.Blockers);
        // The hours changed for Monday, Tuesday, Saturday and Sunday; the warning says the schedule is shared.
        Assert.Contains("Mon 08:00-17:00; Tue closed", assessment.Changes.Single(change => change.Key == "businessHours").New);
        Assert.Contains("more than one auto attendant", Assert.Single(assessment.Warnings));

        var script = ObjectEdit.GetApplyCommand(assessment);
        Parser.ParseInput(script, out _, out var errors);
        Assert.Empty(errors);
        var output = Run(script, ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AttendantId));

        Assert.All(ObjectEdit.ParseOutcome(assessment, output), outcome => Assert.True(outcome.Saved, outcome.Message));
        var after = ObjectEdit.Parse(EditObjectKind.AutoAttendant, output);
        Assert.Equal("Mon 08:00-17:00; Tue closed; Wed closed; Thu closed; Fri closed; Sat 09:00-12:00; Sun 00:00-24:00", after.Values["businessHours"]);
        Assert.Equal("UTC", after.Values["timeZone"]);
        Assert.Equal("Wir sind geschlossen.", after.Values["afterHoursGreetingText"]);
        Assert.Equal(ObjectEdit.Transfer, after.Values["afterHoursAction"]);
        Assert.Equal(AccountId, after.Values["afterHoursTarget"]);
        // The greeting in opening hours was not part of the change and is as it was.
        Assert.Equal("Willkommen", after.Values["greetingText"]);
    }

    [Theory]
    [InlineData("+41 44 123 45 67", "tel:+41441234567")]
    [InlineData("0041-44-123.45.67", "tel:+41441234567")]
    [InlineData("tel:+41441234567", "tel:+41441234567")]
    [InlineData("TEL:+1 (425) 555-0100", "tel:+14255550100")]
    [InlineData("044 123 45 67", null)]
    [InlineData("+0441234567", null)]
    [InlineData("+41 44 12x", null)]
    public void PhoneTarget_IsKeptAsTeamsKeepsIt(string text, string? expected)
        => Assert.Equal(expected, ObjectEdit.PhoneTarget.Normalize(text));

    [Theory]
    [InlineData("+41 44 123 45 67", true)]
    [InlineData("044 123 45 67", true)]
    [InlineData("0041-44-123.45.67", true)]
    [InlineData("tel:+41441234567", true)]
    [InlineData("22222222-bbbb-0000-0000-000000000002", false)]
    [InlineData("1stline@contoso.com", false)]
    [InlineData("anna@contoso.com", false)]
    public void PhoneTarget_TellsANumberFromAnAccount(string text, bool number)
        => Assert.Equal(number, ObjectEdit.PhoneTarget.LooksLikeNumber(text));

    [Fact]
    public void CallQueue_ForwardsToAnExternalNumberWithItsAnnouncement()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        Assert.Equal(string.Empty, state.Values["overflowPrompt"]);

        var assessment = ObjectEdit.Assess(state, Wanted(
            ("overflowAction", "Forward"), ("overflowTarget", "+41 44 123 45 67"), ("overflowPrompt", "Sie werden mit dem Pikett verbunden.")));
        Assert.Empty(assessment.Blockers);
        Assert.Equal(new[] { "overflowAction", "overflowPrompt", "overflowTarget" }, assessment.Changes.Select(change => change.Key));
        Assert.Equal("tel:+41441234567", assessment.Changes.Single(change => change.Key == "overflowTarget").New);
        // The way to the phone network is not checked: the warning says so.
        Assert.Contains(assessment.Warnings, warning => warning.Contains("phone network", StringComparison.Ordinal));
        // Action, target and announcement are one step.
        Assert.Equal(new[] { "overflowAction" }, ObjectEdit.Steps(assessment));

        var script = ObjectEdit.GetApplyCommand(assessment);
        Parser.ParseInput(script, out _, out var errors);
        Assert.Empty(errors);
        var output = Run(script, "Write-Host ('CALLS: ' + (($global:pdFakeQueueCalls | ForEach-Object { $_ -join ',' }) -join ' / '))", ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId));

        Assert.All(ObjectEdit.ParseOutcome(assessment, output), outcome => Assert.True(outcome.Saved, outcome.Message));
        // The number went as it is, without an account lookup, and the announcement of a forward to a number was written.
        Assert.Contains("CALLS: OverflowAction,OverflowActionTarget,OverflowRedirectPhoneNumberTextToSpeechPrompt", output);
        Assert.DoesNotContain(ObjectEdit.TargetMarker, output);
        var after = ObjectEdit.Parse(EditObjectKind.CallQueue, output);
        Assert.Equal("tel:+41441234567", after.Values["overflowTarget"]);
        Assert.Equal("Sie werden mit dem Pikett verbunden.", after.Values["overflowPrompt"]);
        Assert.Equal("Phone", after.Scope["overflowTargetType"]);
        Assert.Empty(ObjectEdit.NotAsWanted(assessment, after, output));
    }

    private const string TimeoutToNumber =
        "$global:pdFakeQueue.TimeoutAction = 'Forward'; " +
        "$global:pdFakeQueue.TimeoutActionTarget = [pscustomobject]@{ Id = 'tel:+41441234567'; Type = 'Phone' }; " +
        "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectPhoneNumberTextToSpeechPrompt -NotePropertyValue 'Bitte warten.' -Force; " +
        "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutDisconnectTextToSpeechPrompt -NotePropertyValue 'Auf Wiederhören.' -Force; " +
        "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectVoicemailAudioFilePrompt -NotePropertyValue 'audio-1' -Force";

    [Fact]
    public void CallQueue_AnnouncementOnly_SendsActionAndTargetAgainButNoOtherAnnouncement()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(TimeoutToNumber, ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        Assert.Equal("Bitte warten.", state.Values["timeoutPrompt"]);

        var assessment = ObjectEdit.Assess(state, Wanted(("timeoutPrompt", "Einen Moment bitte."), ("timeoutTarget", "tel:+41441234567")));
        Assert.Equal("timeoutPrompt", Assert.Single(assessment.Changes).Key);
        var output = Run(TimeoutToNumber, ObjectEdit.GetApplyCommand(assessment),
            "Write-Host ('CALLS: ' + (($global:pdFakeQueueCalls | ForEach-Object { $_ -join ',' }) -join ' / '))",
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId));
        Assert.Contains("CALLS: TimeoutAction,TimeoutActionTarget,TimeoutRedirectPhoneNumberTextToSpeechPrompt", output);
        Assert.Equal("Einen Moment bitte.", ObjectEdit.Parse(EditObjectKind.CallQueue, output).Values["timeoutPrompt"]);

        // A change of the target alone sends no announcement, so none is overwritten or cleared.
        var target = ObjectEdit.Assess(state, Wanted(("timeoutTarget", "+41 44 999 99 99")));
        var targetOutput = Run(TimeoutToNumber, ObjectEdit.GetApplyCommand(target), "Write-Host ('CALLS: ' + (($global:pdFakeQueueCalls | ForEach-Object { $_ -join ',' }) -join ' / '))");
        Assert.Equal("CALLS: TimeoutAction,TimeoutActionTarget", CallsLine(targetOutput));
    }

    [Fact]
    public void CallQueue_AnotherAction_ComparesWithTheAnnouncementTeamsKeepsForIt()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(TimeoutToNumber, ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));

        // The desktop page sends the announcement it shows. For Disconnect Teams keeps another one:
        // the plan lists the change from that one, so nothing is written unseen.
        var carried = ObjectEdit.Assess(state, Wanted(("timeoutAction", "Disconnect"), ("timeoutTarget", ""), ("timeoutPrompt", "Bitte warten.")));
        var change = carried.Changes.Single(item => item.Key == "timeoutPrompt");
        Assert.Equal("Auf Wiederhören.", change.Old);
        Assert.Equal("Bitte warten.", change.New);

        // The stored text of the new action is kept when it is given.
        var kept = ObjectEdit.Assess(state, Wanted(("timeoutAction", "Disconnect"), ("timeoutPrompt", "Auf Wiederhören.")));
        Assert.DoesNotContain(kept.Changes, item => item.Key == "timeoutPrompt");
        Assert.Contains("\"timeoutPromptSend\":\"false\"", DecodedValues(ObjectEdit.GetApplyCommand(kept)));

        // The new action has an audio announcement: a text cannot replace it here.
        var audio = ObjectEdit.Assess(state, Wanted(("timeoutAction", "Voicemail"), ("timeoutTarget", "anna@contoso.com"), ("timeoutPrompt", "Text")));
        Assert.Contains(audio.Blockers, blocker => blocker.Code == "promptAudio");

        // A new action with no announcement given plays what Teams keeps for it: the plan says what.
        var stored = Assert.Single(ObjectEdit.Assess(state, Wanted(("timeoutAction", "Disconnect"), ("timeoutTarget", ""))).WarningDetails, warning => warning.Code == "storedPrompt");
        Assert.Equal("timeoutPrompt", stored.Field);
        Assert.Contains("\"Auf Wiederhören.\"", stored.Message, StringComparison.Ordinal);
        Assert.Contains(ObjectEdit.Assess(state, Wanted(("timeoutAction", "Voicemail"), ("timeoutTarget", "anna@contoso.com"))).WarningDetails,
            warning => warning.Code == "storedPromptAudio");
    }

    [Fact]
    public void CallQueue_AnAudioAnnouncementLocksOnlyItsOwnAction()
    {
        const string AudioDisconnect = "$global:pdFakeQueue | Add-Member -NotePropertyName OverflowDisconnectAudioFilePrompt -NotePropertyValue 'audio-1' -Force";
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(AudioDisconnect, ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        Assert.True(state.Locked.ContainsKey("overflowPrompt"));

        // The audio file belongs to the busy signal: an announcement for that action stays refused.
        Assert.Contains(ObjectEdit.Assess(state, Wanted(("overflowPrompt", "Text"))).Blockers, blocker => blocker.Code == "locked");

        // Shared voicemail has its own announcement, so it can be given with the new action.
        var shared = ObjectEdit.Assess(state, Wanted(("overflowAction", "SharedVoicemail"), ("overflowTarget", GroupId), ("overflowPrompt", "Hinterlassen Sie eine Nachricht.")));
        Assert.Empty(shared.Blockers);
        Assert.Equal("Hinterlassen Sie eine Nachricht.", shared.Changes.Single(change => change.Key == "overflowPrompt").New);

        // The page shows the announcement of the action it shows.
        Assert.NotNull(ObjectEdit.PromptFor(state, "overflow", "DisconnectWithBusy", string.Empty).LockReason);
        Assert.Null(ObjectEdit.PromptFor(state, "overflow", "SharedVoicemail", GroupId).LockReason);
    }

    [Fact]
    public void CallQueue_AVoiceAppTargetOfTypeApplicationInstance_ShowsItsAnnouncement()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(
            "$global:pdFakeQueue.TimeoutAction = 'Forward'; " +
            "$global:pdFakeQueue.TimeoutActionTarget = [pscustomobject]@{ Id = '" + GroupId + "'; Type = 'ApplicationInstance' }; " +
            "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectVoiceAppTextToSpeechPrompt -NotePropertyValue 'Sie werden verbunden.' -Force",
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        Assert.False(state.Locked.ContainsKey("timeoutPrompt"));
        Assert.Equal("Sie werden verbunden.", state.Values["timeoutPrompt"]);
    }

    [Fact]
    public void CallQueue_ForwardToANewAccount_IsRefusedWhenTheAnnouncementForAPersonIsAnAudioFile()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(
            TimeoutToNumber + "; $global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectPersonAudioFilePrompt -NotePropertyValue 'audio-2' -Force",
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        Assert.Contains(ObjectEdit.Assess(state, Wanted(("timeoutTarget", "anna@contoso.com"), ("timeoutPrompt", "Text"))).Blockers,
            blocker => blocker.Code == "promptAudio");
        // Without an announcement the forward itself is fine.
        Assert.Empty(ObjectEdit.Assess(state, Wanted(("timeoutTarget", "anna@contoso.com"))).Blockers);
    }

    [Fact]
    public void CallQueue_RefusesWhatTeamsWouldRefuse()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));

        Assert.Contains(ObjectEdit.Assess(state, Wanted(("overflowAction", "SharedVoicemail"), ("overflowTarget", GroupId))).Blockers,
            blocker => blocker.Code == "announcementMissing");
        Assert.Empty(ObjectEdit.Assess(state, Wanted(("overflowAction", "SharedVoicemail"), ("overflowTarget", GroupId), ("overflowPrompt", "Hinterlassen Sie eine Nachricht."))).Blockers);
        Assert.Contains(ObjectEdit.Assess(state, Wanted(("overflowAction", "Voicemail"), ("overflowTarget", "+41441234567"))).Blockers,
            blocker => blocker.Code == "targetKind");
        Assert.Contains(ObjectEdit.Assess(state, Wanted(("overflowAction", "Forward"), ("overflowTarget", "044 123 45 67"))).Blockers,
            blocker => blocker.Code == "phoneNumber" && blocker.Field == "overflowTarget" && blocker.Message.Contains("international form", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("22222222-bbbb-0000-0000-000000000002")]
    [InlineData("4f1c2d3e-1111-2222-3333-444444444444")]
    [InlineData("1stline@contoso.com")]
    public void CallQueue_TakesAnObjectIdOrSignInNameThatStartsWithADigit(string target)
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        var forward = ObjectEdit.Assess(state, Wanted(("overflowAction", "Forward"), ("overflowTarget", target)));
        Assert.Empty(forward.Blockers);
        Assert.Equal(target, forward.Changes.Single(change => change.Key == "overflowTarget").New);
        Assert.Empty(ObjectEdit.Assess(state, Wanted(("overflowAction", "SharedVoicemail"), ("overflowTarget", target), ("overflowPrompt", "Hinterlassen Sie eine Nachricht."))).Blockers);
    }

    [Fact]
    public void CallQueue_ForwardToAPerson_WritesTheAnnouncementForAPerson()
    {
        var state = ObjectEdit.Parse(EditObjectKind.CallQueue, Run(ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId)));
        var assessment = ObjectEdit.Assess(state, Wanted(("timeoutAction", "Forward"), ("timeoutTarget", "anna@contoso.com"), ("timeoutPrompt", "Ich verbinde mit Anna.")));
        Assert.Empty(assessment.Blockers);
        // Person or voice app is known when the script looks the account up; the plan says so.
        Assert.Contains(assessment.Warnings, warning => warning.Contains("known when the change runs", StringComparison.Ordinal));

        var output = Run(ObjectEdit.GetApplyCommand(assessment),
            "Write-Host ('CALLS: ' + (($global:pdFakeQueueCalls | ForEach-Object { $_ -join ',' }) -join ' / '))",
            ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId));
        Assert.Contains("TimeoutRedirectPersonTextToSpeechPrompt", output);
        var after = ObjectEdit.Parse(EditObjectKind.CallQueue, output);
        Assert.Equal("Ich verbinde mit Anna.", after.Values["timeoutPrompt"]);
        Assert.Empty(ObjectEdit.NotAsWanted(assessment, after, output));
    }

    [Fact]
    public void AutoAttendant_TransfersToAnExternalNumber()
    {
        var state = ObjectEdit.Parse(EditObjectKind.AutoAttendant, Run(ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AttendantId)));
        var assessment = ObjectEdit.Assess(state, Wanted(("afterHoursAction", "Transfer"), ("afterHoursTarget", "0041 79 123 45 67")));
        Assert.Empty(assessment.Blockers);
        Assert.Contains(assessment.Warnings, warning => warning.Contains("phone network", StringComparison.Ordinal));

        var output = Run(ObjectEdit.GetApplyCommand(assessment),
            "Write-Host ('TYPE: ' + $global:pdFakeAttendant.CallFlows[0].Menu.MenuOptions[0].CallTarget.Type)",
            ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AttendantId));
        Assert.All(ObjectEdit.ParseOutcome(assessment, output), outcome => Assert.True(outcome.Saved, outcome.Message));
        Assert.Contains("TYPE: ExternalPstn", output);
        var after = ObjectEdit.Parse(EditObjectKind.AutoAttendant, output);
        Assert.Equal("tel:+41791234567", after.Values["afterHoursTarget"]);
        Assert.Empty(ObjectEdit.NotAsWanted(assessment, after, output));

        // The number read back in another form is no change, and does not block another setting.
        var again = ObjectEdit.Assess(after, Wanted(("afterHoursTarget", "TEL:+41791234567"), ("timeZone", "UTC")));
        Assert.Equal("timeZone", Assert.Single(again.Changes).Key);
    }

    private static string CallsLine(string output)
        => output.Split('\n').Select(line => line.Trim()).Last(line => line.StartsWith("CALLS: ", StringComparison.Ordinal));

    private static string DecodedValues(string script)
    {
        var start = script.IndexOf("FromBase64String('", StringComparison.Ordinal) + "FromBase64String('".Length;
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(script[start..script.IndexOf('\'', start)]));
    }

    [Fact]
    public void AutoAttendant_ApprovalHoldsOnlyForTheScheduleAndItsUsersThatWereChecked()
    {
        var state = ObjectEdit.Parse(EditObjectKind.AutoAttendant, Run(ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AttendantId)));
        Assert.Equal("sched-1", state.Scope["scheduleId"]);
        Assert.Equal("flow-after", state.Scope["callFlowId"]);
        Assert.Contains("another-attendant", state.Scope["scheduleUsers"]);
        var wanted = Wanted(("businessHours", "Mon 08:00-17:00"), ("afterHoursGreetingText", "Geschlossen."));
        var assessment = ObjectEdit.Assess(state, wanted);
        var approved = ObjectEdit.ApprovedState(assessment);
        var script = ObjectEdit.GetApplyCommand(assessment);

        // Another auto attendant starts to use the schedule: the same hours are another change now.
        const string OneMoreUser = "$global:pdFakeSchedule.AssociatedConfigurationIds += 'third-attendant'";
        var widened = ObjectEdit.Parse(EditObjectKind.AutoAttendant, Run(OneMoreUser, ObjectEdit.GetReadCommand(EditObjectKind.AutoAttendant, AttendantId)));
        Assert.NotEqual(approved, ObjectEdit.ApprovedState(ObjectEdit.Assess(widened, wanted)));
        // And a script that was approved before does not write to the schedule.
        var refused = ObjectEdit.ParseOutcome(assessment, Run(OneMoreUser, script)).ToDictionary(outcome => outcome.Key, outcome => outcome);
        Assert.False(refused["businessHours"].Saved);
        Assert.Contains("Other auto attendants use the schedule", refused["businessHours"].Message);
        Assert.True(refused["afterHoursGreetingText"].Saved);

        // The auto attendant was given another schedule and call flow with the same hours.
        const string OtherSchedule = "$global:pdFakeAttendant.CallHandlingAssociations = @([pscustomobject]@{ Type = 'AfterHours'; ScheduleId = 'sched-2'; CallFlowId = 'flow-other' })";
        var moved = ObjectEdit.ParseOutcome(assessment, Run(OtherSchedule, script));
        Assert.All(moved, outcome => Assert.False(outcome.Saved));
        Assert.Contains(moved, outcome => outcome.Message.Contains("another schedule", StringComparison.Ordinal));
        Assert.Contains(moved, outcome => outcome.Message.Contains("another after-hours call flow", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Mon 08:00-17:10", "steps of 15 minutes")]
    [InlineData("Mon 17:00-08:00", "ends before it starts")]
    [InlineData("Mon 08:00-12:00,11:00-13:00", "overlap")]
    [InlineData("Montag 08:00-12:00 Uhr", "not a time range")]
    [InlineData("08:00-12:00", "does not start with a day")]
    public void OpeningHours_AreRefusedWhenTeamsWouldNotTakeThem(string text, string reason)
        => Assert.Contains(reason, Assert.Throws<ArgumentException>(() => ObjectEdit.BusinessHours.Parse(text)).Message);

    [Fact]
    public async Task Tools_PlanTheChangeReadAgainAndRefuseAPlanForAnObjectThatChanged()
    {
        using var host = new McpTestHost().Connected();
        var tools = host.Tool<EditTools>();
        var read = ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, "Support CQ");
        var readById = ObjectEdit.GetReadCommand(EditObjectKind.CallQueue, QueueId);
        string State(string routing) => ObjectEdit.ReadMarker + JsonSerializer.Serialize(new
        {
            id = QueueId,
            name = "Support CQ",
            values = new Dictionary<string, string> { ["routingMethod"] = routing, ["agentAlertTime"] = "30" },
            locked = new Dictionary<string, string>(),
            notes = Array.Empty<string>()
        });
        host.PowerShell.Respond(read, State("Attendant"));

        var settings = McpTestHost.Parse(await tools.GetCallQueueSettings("Support CQ", Cancellation));
        Assert.Equal("Attendant", settings.GetProperty("settings")[0].GetProperty("value").GetString());

        var changes = new Dictionary<string, string> { ["routingMethod"] = "Serial", ["agentAlertTime"] = "30" };
        var planned = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", changes, cancellationToken: Cancellation));
        Assert.Equal("planned", planned.GetProperty("status").GetString());
        // The alert time is already 30: one change.
        Assert.Equal("routingMethod", Assert.Single(planned.GetProperty("changes").EnumerateArray()).GetProperty("setting").GetString());

        // Someone changed the routing in Teams after the plan.
        host.PowerShell.Respond(read, State("RoundRobin"));
        var stale = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", changes, planned.GetProperty("planId").GetString(), Cancellation));
        Assert.Contains("changed", stale.GetProperty("error").GetString());

        // A new plan runs, and the result is taken from a new read.
        host.PowerShell.Respond(read, State("Attendant"));
        var again = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", changes, cancellationToken: Cancellation));
        host.PowerShell.DefaultResult = new() { Output = ObjectEdit.PropertyMarker + "routingMethod\nSUCCESS: saved" };
        host.PowerShell.Respond(readById, State("Serial"));
        var applied = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", changes, again.GetProperty("planId").GetString(), Cancellation));
        Assert.Equal("applied", applied.GetProperty("status").GetString());
        var setting = applied.GetProperty("settings")[0];
        Assert.True(setting.GetProperty("saved").GetBoolean());
        Assert.True(setting.GetProperty("shownByTenant").GetBoolean());
        Assert.Equal("Serial", setting.GetProperty("now").GetString());

        // The save went through, but the object cannot be read afterwards: nothing is reported as confirmed.
        host.PowerShell.Respond(read, State("Serial"));
        var third = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", new() { ["routingMethod"] = "RoundRobin" }, cancellationToken: Cancellation));
        host.PowerShell.Respond(readById, "ERROR: The service did not answer.");
        var unconfirmed = McpTestHost.Parse(await tools.EditCallQueue("Support CQ", new() { ["routingMethod"] = "RoundRobin" }, third.GetProperty("planId").GetString(), Cancellation));
        Assert.Contains("no setting is confirmed", unconfirmed.GetProperty("notConfirmed").GetString());
        Assert.False(unconfirmed.GetProperty("settings")[0].TryGetProperty("shownByTenant", out _));
        host.PowerShell.Respond(read, State("Attendant"));

        Assert.Contains("not one of", McpTestHost.Parse(await tools.EditCallQueue("Support CQ", new() { ["routingMethod"] = "Fastest" }, cancellationToken: Cancellation)).GetProperty("error").GetString());
        Assert.True(McpTestHost.Parse(await tools.EditCallQueue("Support CQ", new() { ["routingMethod"] = "Attendant" }, cancellationToken: Cancellation)).GetProperty("nothingToChange").GetBoolean());
    }
}
