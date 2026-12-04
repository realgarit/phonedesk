using PhoneDesk.Portability;
using PhoneDesk.Services;

namespace PhoneDesk.Tests;

public sealed class TenantDocumentationSnapshotParserTests
{
    private readonly TenantDocumentationSnapshotParser _parser = new();

    [Fact]
    public void ParseCapturesEveryTenantReportDatasetAndNestedRelationship()
    {
        var snapshot = _parser.Parse(CreateRawData());

        Assert.Equal("tenant-1", snapshot.Tenant.Id);

        var resourceAccount = Assert.Single(snapshot.ResourceAccounts);
        Assert.Equal("ra-1", resourceAccount.ObjectId);
        var association = Assert.Single(resourceAccount.Associations);
        Assert.Equal("cq-1", association.ConfigurationId);
        Assert.Equal(0, association.Occurrence);

        var autoAttendant = Assert.Single(snapshot.AutoAttendants);
        Assert.Equal("aa-1", autoAttendant.Identity);
        var menuOption = Assert.Single(snapshot.AutoAttendantMenuOptions);
        Assert.Equal("aa-1", menuOption.AutoAttendantIdentity);
        Assert.Equal("cq-1", menuOption.TargetId);
        Assert.Equal("After hours", Assert.Single(snapshot.AutoAttendantCallFlows).FlowName);
        Assert.Equal("schedule-1", Assert.Single(snapshot.AutoAttendantScheduleAssociations).ScheduleId);
        Assert.Equal("operator-1", Assert.Single(snapshot.AutoAttendantOperators).TargetId);

        var callQueue = Assert.Single(snapshot.CallQueues);
        Assert.Equal("agent-1", Assert.Single(snapshot.CallQueueAgents).ObjectId);
        Assert.Equal("group-1", Assert.Single(snapshot.CallQueueDistributionLists).GroupId);
        Assert.Equal("voicemail-1", Assert.Single(snapshot.CallQueueActions, action => action.Kind == "overflow").TargetId);
        Assert.Equal("disconnect-1", Assert.Single(snapshot.CallQueueActions, action => action.Kind == "timeout").TargetId);

        var schedule = Assert.Single(snapshot.Schedules);
        Assert.Equal("schedule-1", schedule.Id);
        Assert.Single(snapshot.ScheduleDateRanges);
        Assert.Single(snapshot.ScheduleWeeklyRanges);

        Assert.Equal("+41440000000", Assert.Single(snapshot.PhoneNumbers).Number);
        Assert.Equal("user@contoso.example", Assert.Single(snapshot.VoiceUsers).UserPrincipalName);
    }

    [Fact]
    public void ParseRejectsNestedRowsWhoseParentWasNotCaptured()
    {
        var raw = CreateRawData() with
        {
            AutoAttendants =
                "DOCDATA_AA_START\n" +
                "DOCDATA_AA_MENU: Missing AA|DefaultCallFlow|1|Transfer|cq-1\n" +
                "DOCDATA_AA_END"
        };

        var error = Assert.Throws<InvalidDataException>(() => _parser.Parse(raw));

        Assert.Contains("unknown parent", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParsePreservesDuplicateParentNamesWithoutDuplicatingChildRows()
    {
        var raw = CreateRawData() with
        {
            AutoAttendants =
                "DOCDATA_AA_START\n" +
                "DOCDATA_AA: Reception|aa-1|de-DE|Europe/Zurich|Female|Default\n" +
                "DOCDATA_AA: Reception|aa-2|en-US|Europe/London|Male|Default\n" +
                "DOCDATA_AA_MENU: Reception|DefaultCallFlow|1|Transfer|cq-1\n" +
                "DOCDATA_AA_END"
        };

        var snapshot = _parser.Parse(raw);

        Assert.Equal(new[] { "aa-1", "aa-2" }, snapshot.AutoAttendants.Select(item => item.Identity));
        var menu = Assert.Single(snapshot.AutoAttendantMenuOptions);
        Assert.Equal("Reception", menu.AutoAttendantName);
        Assert.Null(menu.AutoAttendantIdentity);
        Assert.Equal(0, menu.Occurrence);
    }

    [Fact]
    public void ParseKeepsAPipeInADisplayNameInsideTheName()
    {
        // Found in a live migration: "Name | Company" moved every field one place, so the company
        // became the sign-in name of every voice user and the backup failed as a duplicate.
        var raw = CreateRawData() with
        {
            Tenant = "DOCDATA_TENANT: Contoso | Holding|tenant-1|CH|de-CH",
            ResourceAccounts =
                "DOCDATA_RA_START\n" +
                "DOCDATA_RA: Reception | Zurich|reception@contoso.example|ra-1|cq-app|+41440000000\n" +
                "DOCDATA_RA_END\n" +
                "DOCDATA_ASSOC_START\n" +
                "DOCDATA_ASSOC: Reception | Zurich|ra-1|cq-1|CallQueue\n" +
                "DOCDATA_ASSOC_END",
            VoiceUsers =
                "DOCDATA_USER_START\n" +
                "DOCDATA_USER: Ada Lovelace | Contoso|ada@contoso.example|tel:+41440000001|Swiss|AllowCalling|Global\n" +
                "DOCDATA_USER: Alan Turing | Contoso|alan@contoso.example||Global|Global|Global\n" +
                "DOCDATA_USER_END"
        };

        var snapshot = _parser.Parse(raw);

        Assert.Equal("Contoso | Holding", snapshot.Tenant.Name);
        Assert.Equal("tenant-1", snapshot.Tenant.Id);
        var account = Assert.Single(snapshot.ResourceAccounts);
        Assert.Equal(("Reception | Zurich", "reception@contoso.example", "ra-1"), (account.Name, account.UserPrincipalName, account.ObjectId));
        Assert.Equal("cq-1", Assert.Single(account.Associations).ConfigurationId);
        Assert.Equal(new[] { "ada@contoso.example", "alan@contoso.example" }, snapshot.VoiceUsers.Select(user => user.UserPrincipalName));
        Assert.Equal("Ada Lovelace | Contoso", snapshot.VoiceUsers[0].Name);
        Assert.Equal("tel:+41440000001", snapshot.VoiceUsers[0].LineUri);
    }

    [Fact]
    public void ParseKeepsAPipeInTheNamesOfCallQueuesSchedulesAndAgents()
    {
        var raw = CreateRawData() with
        {
            CallQueues =
                "DOCDATA_CQ_START\n" +
                "DOCDATA_CQ: Support | Zurich|cq-1|LongestIdle|20|de-DE|1|10|30|Voicemail|Disconnect\n" +
                "DOCDATA_CQ_AGENT: Support | Zurich|0b1c2d3e-0000-4000-8000-000000000001|True|Ada Lovelace | Contoso|ada@contoso.example\n" +
                "DOCDATA_CQ_DL: Support | Zurich|group-1\n" +
                "DOCDATA_CQ_OVERFLOW: Support | Zurich|Voicemail|voicemail-1|10\n" +
                "DOCDATA_CQ_TIMEOUT: Support | Zurich|Disconnect|disconnect-1|30\n" +
                "DOCDATA_CQ_END",
            Schedules =
                "DOCDATA_SCHED_START\n" +
                "DOCDATA_SCHED: Business hours | Zurich|schedule-1|Weekly|1\n" +
                "DOCDATA_SCHED_DR: Business hours | Zurich|2026-12-24T12:00:00|2026-12-27T08:00:00\n" +
                "DOCDATA_SCHED_WK: Business hours | Zurich|Monday|08:00:00|17:00:00\n" +
                "DOCDATA_SCHED_END"
        };

        var snapshot = _parser.Parse(raw);

        var queue = Assert.Single(snapshot.CallQueues);
        Assert.Equal(("Support | Zurich", "cq-1", 1), (queue.Name, queue.Identity, queue.AgentCount));
        var agent = Assert.Single(snapshot.CallQueueAgents);
        Assert.Equal(
            ("cq-1", "0b1c2d3e-0000-4000-8000-000000000001", "True", "Ada Lovelace | Contoso", "ada@contoso.example"),
            (agent.CallQueueIdentity, agent.ObjectId, agent.OptIn, agent.DisplayName, agent.UserPrincipalName));
        Assert.Equal("cq-1", Assert.Single(snapshot.CallQueueDistributionLists).CallQueueIdentity);
        Assert.All(snapshot.CallQueueActions, action => Assert.Equal("cq-1", action.CallQueueIdentity));
        Assert.Equal(("Business hours | Zurich", "schedule-1"), (Assert.Single(snapshot.Schedules).Name, snapshot.Schedules[0].Id));
        Assert.Equal("schedule-1", Assert.Single(snapshot.ScheduleDateRanges).ScheduleId);
        Assert.Equal(("schedule-1", "Monday"), (Assert.Single(snapshot.ScheduleWeeklyRanges).ScheduleId, snapshot.ScheduleWeeklyRanges[0].Day));
    }

    [Fact]
    public void ParseKeepsAPipeInTheNamesOfAutoAttendantsAndTheirRows()
    {
        // Two auto attendants "Main | Contoso" and "Night | Contoso" both got the identity "Contoso",
        // and the full backup stopped as a duplicate.
        const string main = "a1000000-0000-4000-8000-000000000001";
        const string night = "a2000000-0000-4000-8000-000000000002";
        var raw = CreateRawData() with
        {
            AutoAttendants =
                "DOCDATA_AA_START\n" +
                $"DOCDATA_AA: Main | Contoso|{main}|de-CH|W. Europe Standard Time|Female|Main | Contoso Default\n" +
                $"DOCDATA_AA_MENU: Main | Contoso|DefaultCallFlow|1|TransferCallToTarget|cq-1\n" +
                $"DOCDATA_AA_CF: Main | Contoso|Holidays | 2027|Holidays | 2027\n" +
                $"DOCDATA_AA_MENU: Main | Contoso|Holidays | 2027|Automatic|DisconnectCall|\n" +
                $"DOCDATA_AA_CHA: Main | Contoso|Holiday|schedule-1|flow-1\n" +
                $"DOCDATA_AA_OP: Main | Contoso|User|ben@contoso.example\n" +
                $"DOCDATA_AA: Night | Contoso|{night}|en-US|UTC|Male|Night\n" +
                "DOCDATA_AA_END"
        };

        var snapshot = _parser.Parse(raw);

        Assert.Equal(
            new[] { ("Main | Contoso", main, "de-CH", "Main | Contoso Default"), ("Night | Contoso", night, "en-US", "Night") },
            snapshot.AutoAttendants.Select(item => (item.Name, item.Identity, item.Language, item.DefaultFlow)));
        Assert.Equal(
            new[] { ("DefaultCallFlow", "1", "cq-1"), ("Holidays | 2027", "Automatic", "") },
            snapshot.AutoAttendantMenuOptions.Select(item => (item.FlowName, item.Key, item.TargetId)));
        Assert.All(snapshot.AutoAttendantMenuOptions, item => Assert.Equal(main, item.AutoAttendantIdentity));
        var flow = Assert.Single(snapshot.AutoAttendantCallFlows);
        Assert.Equal((main, "Holidays | 2027", "Holidays | 2027"), (flow.AutoAttendantIdentity, flow.FlowName, flow.MenuName));
        Assert.Equal((main, "schedule-1"), (Assert.Single(snapshot.AutoAttendantScheduleAssociations).AutoAttendantIdentity, snapshot.AutoAttendantScheduleAssociations[0].ScheduleId));
        Assert.Equal((main, "ben@contoso.example"), (Assert.Single(snapshot.AutoAttendantOperators).AutoAttendantIdentity, snapshot.AutoAttendantOperators[0].TargetId));
    }

    [Fact]
    public void ParseGivesAMenuRowToTheAutoAttendantWhoseCallFlowItNames()
    {
        // Auto attendants "A" and "A|B": a menu row of "A" with call flow "B|C" also starts with "A|B".
        const string first = "a1000000-0000-4000-8000-000000000001";
        const string second = "a2000000-0000-4000-8000-000000000002";
        var raw = CreateRawData() with
        {
            AutoAttendants =
                "DOCDATA_AA_START\n" +
                $"DOCDATA_AA: A|{first}|de-CH|UTC|Female|A Default\n" +
                "DOCDATA_AA_MENU: A|DefaultCallFlow|1|DisconnectCall|\n" +
                "DOCDATA_AA_CF: A|B|C|B|C\n" +
                "DOCDATA_AA_MENU: A|B|C|Automatic|DisconnectCall|\n" +
                $"DOCDATA_AA: A|B|{second}|en-US|UTC|Male|Night\n" +
                "DOCDATA_AA_MENU: A|B|DefaultCallFlow|Automatic|DisconnectCall|\n" +
                "DOCDATA_AA_END"
        };

        var snapshot = _parser.Parse(raw);

        var flow = Assert.Single(snapshot.AutoAttendantCallFlows);
        Assert.Equal((first, "B|C", "B|C"), (flow.AutoAttendantIdentity, flow.FlowName, flow.MenuName));
        Assert.Equal(
            new[] { (first, "B|C", "Automatic"), (first, "DefaultCallFlow", "1"), (second, "DefaultCallFlow", "Automatic") },
            snapshot.AutoAttendantMenuOptions.Select(item => (item.AutoAttendantIdentity ?? string.Empty, item.FlowName, item.Key)).Order());
    }

    [Fact]
    public void SplitMenuOptionRowTakesTheLongestName_WhenNoKnownCallFlowDecides()
        => Assert.Equal(
            new[] { "A|B", "C", "1", "DisconnectCall", "" },
            TenantDocumentationSnapshotParser.SplitMenuOptionRow("A|B|C|1|DisconnectCall|", new[] { "A", "A|B" }));

    [Theory]
    [InlineData("Night | Zurich|Closed | weekend|Closed menu", "Closed | weekend", "Closed menu")]
    [InlineData("Night | Zurich|Closed | weekend|Closed | weekend", "Closed | weekend", "Closed | weekend")]
    [InlineData("Night | Zurich|Closed|Menu", "Closed", "Menu")]
    public void SplitCallFlowRowKeepsTheMenuNameLast_UnlessBothNamesAreTheSame(string payload, string flow, string menu)
    {
        var fields = TenantDocumentationSnapshotParser.SplitCallFlowRow(payload, new[] { "Night | Zurich" });

        Assert.Equal(new[] { "Night | Zurich", flow, menu }, fields);
    }

    [Theory]
    [InlineData("Support | Zurich|0b1c2d3e-0000-4000-8000-000000000001|False|0b1c2d3e-0000-4000-8000-000000000001|", "Support | Zurich", "0b1c2d3e-0000-4000-8000-000000000001", "")]
    [InlineData("Support|agent-1|True", "Support", "agent-1", null)]
    [InlineData("Support | Zurich|agent-1|True|Ada|ada@contoso.example", "Support", " Zurich", null)]
    public void SplitAgentRowHandlesAnUnresolvedAgentTheOlderFormAndARowWithoutAMark(string payload, string queue, string agent, string? upn)
    {
        var fields = TenantDocumentationSnapshotParser.SplitAgentRow(payload);

        // An unresolved agent has its object ID as its name and no sign-in name. The three-field form and a
        // row whose agent is not a GUID followed by True or False are split at every '|'.
        Assert.Equal(queue, fields[0]);
        Assert.Equal(agent.Trim(), fields[1]);
        if (upn is not null)
        {
            Assert.Equal(upn, fields[^1]);
        }
    }

    internal static TenantDocumentationRawData CreateRawData()
        => new(
            "DOCDATA_TENANT: Contoso|tenant-1|CH|de-CH\nSUCCESS: Tenant info exported",
            "DOCDATA_RA_START\n" +
            "DOCDATA_RA: Reception RA|reception@contoso.example|ra-1|cq-app|+41440000000\n" +
            "DOCDATA_RA_END\n" +
            "DOCDATA_ASSOC_START\n" +
            "DOCDATA_ASSOC: Reception RA|ra-1|cq-1|CallQueue\n" +
            "DOCDATA_ASSOC_END",
            "DOCDATA_AA_START\n" +
            "DOCDATA_AA: Reception|aa-1|de-DE|Europe/Zurich|Female|Default\n" +
            "DOCDATA_AA_MENU: Reception|DefaultCallFlow|1|Transfer|cq-1\n" +
            "DOCDATA_AA_CF: Reception|After hours|After-hours menu\n" +
            "DOCDATA_AA_CHA: Reception|AfterHours|schedule-1|flow-1\n" +
            "DOCDATA_AA_OP: Reception|ExternalPstn|operator-1\n" +
            "DOCDATA_AA_END",
            "DOCDATA_CQ_START\n" +
            "DOCDATA_CQ: Support|cq-1|LongestIdle|20|de-DE|1|10|30|Voicemail|Disconnect\n" +
            "DOCDATA_CQ_AGENT: Support|agent-1|True|Ada Lovelace|ada@contoso.example\n" +
            "DOCDATA_CQ_DL: Support|group-1\n" +
            "DOCDATA_CQ_OVERFLOW: Support|Voicemail|voicemail-1|10\n" +
            "DOCDATA_CQ_TIMEOUT: Support|Disconnect|disconnect-1|30\n" +
            "DOCDATA_CQ_END",
            "DOCDATA_SCHED_START\n" +
            "DOCDATA_SCHED: Business hours|schedule-1|Weekly|1\n" +
            "DOCDATA_SCHED_DR: Business hours|2026-12-24T12:00:00|2026-12-27T08:00:00\n" +
            "DOCDATA_SCHED_WK: Business hours|Monday|08:00:00|17:00:00\n" +
            "DOCDATA_SCHED_END",
            "DOCDATA_PHONE_START\n" +
            "DOCDATA_PHONE: +41440000000|DirectRouting|ra-1|Assigned|Activated|Zurich|Voice\n" +
            "DOCDATA_PHONE_END",
            "DOCDATA_USER_START\n" +
            "DOCDATA_USER: Ada Lovelace|user@contoso.example|tel:+41440000001|Swiss|AllowCalling|Global\n" +
            "DOCDATA_USER_END");
}
