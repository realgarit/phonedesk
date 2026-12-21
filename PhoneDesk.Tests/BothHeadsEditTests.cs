using Moq;
using PhoneDesk.TestShared;
using PhoneDesk.Tests.TestSupport;
using PhoneDesk.ViewModels;

namespace PhoneDesk.Tests
{
    /// <summary>
    /// The desktop half of the both-heads check: the Edit Settings page runs its real scripts in a
    /// real PowerShell engine against the simulated tenant, and the tenant must end in the state the
    /// MCP tools leave too (<see cref="SimulatedTenant.ExpectedState"/>; the MCP half is in
    /// PhoneDesk.IntegrationTests).
    /// </summary>
    public class BothHeadsEditTests
    {
        private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

        [Fact]
        public async Task DesktopPage_LeavesTheTenantInTheStateTheMcpToolsLeave()
        {
            using var tenant = new SimulatedTenantPowerShell();
            var harness = new ViewModelTestHarness();
            var page = new EditSettingsViewModel(
                tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                translationService: harness.TranslationService);

            await EditAsync(page, kindIndex: 0, SimulatedTenant.QueueName, SimulatedTenant.QueueChanges);
            await EditAsync(page, kindIndex: 1, SimulatedTenant.AttendantName, SimulatedTenant.AttendantChanges);

            await SimulatedTenant.AssertExpectedStateAsync(tenant, Cancellation);
        }

        [Fact]
        public async Task DesktopPage_AnnouncementFollowsTheActionAndIsSentOnlyWhenChanged()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.Teams + Environment.NewLine +
                "$global:pdFakeQueue | Add-Member -NotePropertyName OverflowDisconnectAudioFilePrompt -NotePropertyValue 'audio-1' -Force" + Environment.NewLine +
                "$global:pdFakeQueue.TimeoutAction = 'Forward'; $global:pdFakeQueue.TimeoutActionTarget = [pscustomobject]@{ Id = 'eeeeeeee-1111-2222-3333-444444444444'; Type = 'User' }" + Environment.NewLine +
                "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectPersonTextToSpeechPrompt -NotePropertyValue 'Ich verbinde mit Anna.' -Force" + Environment.NewLine +
                "$global:pdFakeQueue | Add-Member -NotePropertyName TimeoutRedirectVoiceAppAudioFilePrompt -NotePropertyValue 'audio-2' -Force");
            var harness = new ViewModelTestHarness();
            var page = new EditSettingsViewModel(
                tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                translationService: harness.TranslationService);
            page.KindIndex = 0;
            page.ObjectName = SimulatedTenant.QueueName;
            await page.LoadCommand.ExecuteAsync(null);
            EditFieldRow Row(string key) => page.Fields.Single(field => field.Key == key);

            // A new target alone sends no announcement, and the audio file of a voice app does not block it.
            Row("timeoutTarget").NewValue = "carla@contoso.com";
            page.CheckCommand.Execute(null);
            Assert.True(page.CanApply, page.Summary);
            Assert.DoesNotContain("Ich verbinde mit Anna.", page.Summary);
            Row("timeoutTarget").NewValue = Row("timeoutTarget").Current;

            // The busy signal plays an audio file; shared voicemail has its own announcement, which can be typed.
            Assert.True(Row("overflowPrompt").IsLocked);
            Row("overflowAction").NewValue = "SharedVoicemail";
            Row("overflowTarget").NewValue = "dddddddd-1111-2222-3333-444444444444";
            Assert.False(Row("overflowPrompt").IsLocked);
            Row("overflowPrompt").NewValue = "Hinterlassen Sie eine Nachricht.";
            page.CheckCommand.Execute(null);
            Assert.True(page.CanApply, page.Summary);
            await page.ApplyCommand.ExecuteAsync(null);
            Assert.Equal("Hinterlassen Sie eine Nachricht.", Row("overflowPrompt").Current);

            // Back to the busy signal: its audio file locks the field again.
            Row("overflowAction").NewValue = "DisconnectWithBusy";
            Assert.True(Row("overflowPrompt").IsLocked);
        }

        [Fact]
        public async Task DesktopPhoneNumbersPage_LeavesTheInventoryInTheStateTheMcpToolsLeave()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.PhoneTenant);
            var harness = new ViewModelTestHarness();
            var page = new PhoneNumbersViewModel(
                tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                translationService: harness.TranslationService);

            await page.LoadCommand.ExecuteAsync(null);
            page.SelectedNumber = page.Numbers.Single(row => row.Number == SimulatedTenant.FreeNumber);
            page.OpenAssignCommand.Execute(null);
            page.DialogTarget = SimulatedTenant.Ben;
            await page.CheckCommand.ExecuteAsync(null);
            Assert.True(page.CanApply, page.DialogPreview + " " + page.StatusMessage);
            await page.ApplyCommand.ExecuteAsync(null);

            await page.LoadCommand.ExecuteAsync(null);
            page.SelectedNumber = page.Numbers.Single(row => row.Number == SimulatedTenant.AnnaNumber);
            page.OpenUnassignCommand.Execute(null);
            await page.CheckCommand.ExecuteAsync(null);
            Assert.True(page.CanApply, page.DialogPreview + " " + page.StatusMessage);
            await page.ApplyCommand.ExecuteAsync(null);

            await SimulatedTenant.AssertExpectedPhoneStateAsync(tenant, Cancellation);
        }

        [Fact]
        public async Task DesktopGroupMembersDialog_LeavesTheGroupInTheStateTheMcpToolsLeave()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.GroupTenant);
            var harness = new ViewModelTestHarness();
            var page = new M365GroupsViewModel(
                tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                translationService: harness.TranslationService);

            await page.OpenMembersCommand.ExecuteAsync(null);
            page.MembersGroup = SimulatedTenant.GroupName;
            await page.LoadMembersCommand.ExecuteAsync(null);
            Assert.True(page.MembersLoaded, page.MembersStatus);
            foreach (var row in page.MemberRows.Where(row => SimulatedTenant.GroupRemove.Contains(row.UserPrincipalName, StringComparer.OrdinalIgnoreCase)))
            {
                row.Remove = true;
            }

            page.MembersToAdd = string.Join(Environment.NewLine, SimulatedTenant.GroupAdd);
            await page.CheckMembersCommand.ExecuteAsync(null);
            Assert.True(page.CanApplyMembers, page.MembersSummary + " " + page.MembersStatus);
            await page.ApplyMembersCommand.ExecuteAsync(null);

            await SimulatedTenant.AssertExpectedGroupStateAsync(tenant, Cancellation);
        }

        [Fact]
        public async Task DesktopCallerIdPage_LeavesTheAssignmentsInTheStateTheMcpToolsLeave()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.CallerIdTenant);
            var harness = new ViewModelTestHarness();
            var page = new CallerIdViewModel(
                tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                translationService: harness.TranslationService);

            await page.LoadCommand.ExecuteAsync(null);
            Assert.Equal(5, page.Policies.Count);
            Assert.True(page.HasFindings, page.StatusMessage);

            foreach (var (kind, target, policy, rank) in SimulatedTenant.CallerIdChanges)
            {
                page.OpenAssignCommand.Execute(null);
                page.TargetKindIndex = kind == "group" ? 1 : 0;
                page.DialogTarget = target;
                page.PolicyIndex = policy.Length == 0 ? 0 : page.PolicyChoices.IndexOf(policy);
                page.DialogRank = rank?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                await page.CheckCommand.ExecuteAsync(null);
                Assert.True(page.CanApply, page.DialogPreview + " " + page.StatusMessage);
                await page.ApplyCommand.ExecuteAsync(null);
            }

            await SimulatedTenant.AssertExpectedCallerIdStateAsync(tenant, Cancellation);

            page.EffectiveUser = "anna@contoso.com";
            await page.ShowEffectiveCommand.ExecuteAsync(null);
            Assert.Contains("Hotline", page.EffectiveResult);
        }

        [Fact]
        public async Task DesktopSetupRunsPage_LeavesTheTenantInTheStateTheMcpRollbackLeaves()
        {
            var directory = Path.Combine(Path.GetTempPath(), "phonedesk-bothheads-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.RunTenant);
                var harness = new ViewModelTestHarness();
                harness.SessionManager.SetupGet(session => session.TenantId).Returns(SimulatedTenant.RunTenantId);
                harness.SessionManager.SetupGet(session => session.TenantName).Returns("Contoso");
                var sanitizer = new PhoneDesk.Services.PowerShellSanitizationService();
                var commands = new PhoneDesk.Services.PowerShellCommandService(
                    new PhoneDesk.Services.ScriptBuilders.CommonScriptBuilder(sanitizer),
                    new PhoneDesk.Services.ScriptBuilders.CallQueueScriptBuilder(sanitizer),
                    new PhoneDesk.Services.ScriptBuilders.AutoAttendantScriptBuilder(sanitizer),
                    new PhoneDesk.Services.ScriptBuilders.HolidayScriptBuilder(sanitizer),
                    new PhoneDesk.Services.ScriptBuilders.ResourceAccountScriptBuilder(sanitizer),
                    new PhoneDesk.Services.ScriptBuilders.DashboardScriptBuilder());
                var journal = new PhoneDesk.Operations.RunJournalService(new PhoneDesk.Services.FileRunJournalStore(directory), commands);
                var record = SimulatedTenant.SeedRun(journal);
                var page = new SetupRunsViewModel(
                    tenant, commands, harness.LoggingService.Object,
                    harness.SessionManager.Object, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                    harness.ValidationService.Object, harness.SharedStateService.Object, harness.DialogService.Object,
                    translationService: harness.TranslationService, journal: journal);

                Assert.Equal(record.Id, page.SelectedRun?.Id);
                await page.CheckRollbackCommand.ExecuteAsync(null);
                Assert.True(page.CanRollBack, page.Details + " " + page.StatusMessage);
                await page.RollBackCommand.ExecuteAsync(null);

                Assert.Equal(PhoneDesk.Operations.RunState.RolledBack, journal.Find(record.Id)!.State);
                await SimulatedTenant.AssertExpectedRollbackStateAsync(tenant, Cancellation);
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
        public async Task DesktopProfileSwitch_CountsOnlyTheSignInsTheProfileMade()
        {
            var file = Path.Combine(Path.GetTempPath(), "phonedesk-bothheads-" + Guid.NewGuid().ToString("N"), "profiles.json");
            try
            {
                using var tenant = new SimulatedTenantPowerShell(SimulatedTenant.ProfileTenant);
                // The pages' own connect commands run; only the script that opens a browser is replaced.
                tenant.StandIn(script => script == "CONNECT TEAMS", SimulatedTenant.ConnectTeamsStandIn);
                tenant.StandIn(script => script == "CONNECT GRAPH", SimulatedTenant.ConnectGraphStandIn);
                var harness = new ViewModelTestHarness();
                harness.PowerShellCommandService.Setup(commands => commands.GetConnectTeamsCommand()).Returns("CONNECT TEAMS");
                harness.PowerShellCommandService
                    .Setup(commands => commands.GetConnectGraphWithTokenCommand(Moq.It.IsAny<string>()))
                    .Returns("CONNECT GRAPH");
                var variables = new PhoneDesk.Models.PhoneManagerVariables { Customer = "contoso", CustomerGroupName = "reception" };
                harness.SharedStateService.SetupGet(state => state.Variables).Returns(() => variables);
                harness.SharedStateService
                    .SetupSet(state => state.Variables = Moq.It.IsAny<PhoneDesk.Models.PhoneManagerVariables>())
                    .Callback<PhoneDesk.Models.PhoneManagerVariables>(value => variables = value);
                var graphSignIn = new Moq.Mock<PhoneDesk.Services.Interfaces.IMsalGraphAuthenticationService>();
                graphSignIn
                    .Setup(msal => msal.AuthenticateAsync(Moq.It.IsAny<IntPtr?>()))
                    .ReturnsAsync((true, "test-token", "admin@example.com", null));
                var session = new PhoneDesk.Services.SessionManager(harness.LoggingService.Object);
                session.UpdateModulesChecked(true);
                var identity = new PhoneDesk.Operations.TenantIdentityGuard();
                // The real check every page asks before it sends a command.
                var validation = new PhoneDesk.Services.ValidationService(session, identity);
                var profiles = new PhoneDesk.Operations.TenantProfileService(new PhoneDesk.Services.FileTenantProfileStore(file));
                var page = new ProfilesViewModel(
                    tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                    session, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                    validation, harness.SharedStateService.Object, harness.DialogService.Object,
                    translationService: harness.TranslationService, profiles: profiles,
                    tenantAsCode: new PhoneDesk.Services.TenantAsCodeService(), identityGuard: identity);
                foreach (var (customer, expected) in new[] { ("Contoso", "contoso.com"), ("Fabrikam", "fabrikam.com"), ("Northwind", string.Empty) })
                {
                    page.ProfileName = customer;
                    page.ExpectedTenant = expected;
                    page.CreateCommand.Execute(null);
                }

                // The Readiness Check page is made anew each time the operator opens it.
                GetStartedViewModel Readiness() => new(
                    tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                    session, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                    validation, graphSignIn.Object, translationService: harness.TranslationService, identityGuard: identity);
                var anyPage = new TenantReadPage(
                    tenant, harness.PowerShellCommandService.Object, harness.LoggingService.Object,
                    session, harness.NavigationService.Object, harness.ErrorHandlingService.Object,
                    validation, harness.TranslationService);

                await SimulatedTenant.RunProfileScenarioAsync(
                    tenant,
                    new ProfileHead(
                        session,
                        identity,
                        Switch: async name =>
                        {
                            page.SelectedProfile = page.Profiles.Single(row => row.Name == name);
                            await page.SwitchCommand.ExecuteAsync(null);
                            Assert.Equal(name, profiles.Active?.Name);
                        },
                        ConnectTeams: async () =>
                        {
                            var readiness = Readiness();
                            Assert.True(readiness.CanConnectTeams);
                            await readiness.ConnectTeamsCommand.ExecuteAsync(null);
                            Assert.True(readiness.TeamsConnected, readiness.SetupGuidance);
                            // Ready only with both sign-ins of the profile in use.
                            Assert.Equal(readiness.GraphConnected && !readiness.HasIdentityProblem, readiness.CanProceed);
                        },
                        ConnectGraph: async () =>
                        {
                            var readiness = Readiness();
                            Assert.True(readiness.CanConnectGraph);
                            await readiness.ConnectGraphCommand.ExecuteAsync(null);
                            Assert.True(readiness.GraphConnected, readiness.SetupGuidance);
                            Assert.True(readiness.CanProceed, readiness.IdentityProblemText);
                        },
                        ReadTenant: anyPage.ReadAsync),
                    profiles.Find("Contoso")!.Id);
            }
            finally
            {
                var directory = Path.GetDirectoryName(file)!;
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }

        /// <summary>Any page of the app: it sends a read of the tenant the way every page does.</summary>
        private sealed class TenantReadPage : ViewModelBase
        {
            public TenantReadPage(
                PhoneDesk.Services.Interfaces.IPowerShellContextService host,
                PhoneDesk.Services.Interfaces.IPowerShellCommandService commands,
                PhoneDesk.Services.Interfaces.ILoggingService logging,
                PhoneDesk.Services.Interfaces.ISessionManager session,
                PhoneDesk.Services.Interfaces.INavigationService navigation,
                PhoneDesk.Services.Interfaces.IErrorHandlingService errorHandling,
                PhoneDesk.Services.Interfaces.IValidationService validation,
                PhoneDesk.Localization.ITranslationService translation)
                : base(host, commands, logging, session, navigation, errorHandling, validation, translationService: translation)
            {
            }

            public async Task<bool> ReadAsync()
                => (await ExecutePowerShellCommandAsync(SimulatedTenant.TenantRead, "ReadTenant")).IsSuccess;
        }

        private static async Task EditAsync(EditSettingsViewModel page, int kindIndex, string name, IReadOnlyDictionary<string, string> changes)
        {
            page.KindIndex = kindIndex;
            page.ObjectName = name;
            await page.LoadCommand.ExecuteAsync(null);
            Assert.True(page.IsLoaded, page.StatusMessage);
            foreach (var change in changes)
            {
                page.Fields.Single(field => field.Key == change.Key).NewValue = change.Value;
            }

            page.CheckCommand.Execute(null);
            Assert.True(page.CanApply, page.Summary);
            await page.ApplyCommand.ExecuteAsync(null);
            Assert.DoesNotContain("not confirmed", page.StatusMessage);
            // Nothing is left to save: the page read the tenant again and it shows every new value.
            Assert.False(page.CanApply);
            foreach (var change in changes)
            {
                var field = page.Fields.Single(row => row.Key == change.Key);
                Assert.Equal(field.NewValue, field.Current, ignoreCase: true);
            }
        }
    }
}
