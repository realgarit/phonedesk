using Moq;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using PhoneDesk.TestShared;
using PhoneDesk.Tests.TestSupport;
using PhoneDesk.ViewModels;

namespace PhoneDesk.Tests
{
    /// <summary>
    /// The Migration page: its real read scripts run in a real PowerShell engine against the
    /// stand-in source tenant, behind the guard of a read-only window.
    /// </summary>
    public sealed class MigrationViewModelTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "phonedesk-migration-page-" + Guid.NewGuid().ToString("N"));
        private readonly ViewModelTestHarness _harness = new();
        private readonly Mock<IPortabilityFileService> _files = new();

        public MigrationViewModelTests()
        {
            Directory.CreateDirectory(_folder);
            _files.Setup(files => files.PickFolderAsync(It.IsAny<string>())).ReturnsAsync(_folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        private MigrationViewModel Page(
            IPowerShellContextService tenant, string sessionTenant = SimulatedMigrationSource.TenantId, bool connected = true, bool readOnly = false)
        {
            _harness.SessionManager.SetupGet(session => session.TeamsConnected).Returns(connected);
            _harness.SessionManager.SetupGet(session => session.GraphConnected).Returns(connected);
            _harness.SessionManager.SetupGet(session => session.TenantId).Returns(sessionTenant);
            return new MigrationViewModel(
                tenant, _harness.PowerShellCommandService.Object, _harness.LoggingService.Object,
                _harness.SessionManager.Object, _harness.NavigationService.Object, _harness.ErrorHandlingService.Object,
                _harness.ValidationService.Object, _harness.SharedStateService.Object, _harness.DialogService.Object,
                translationService: _harness.TranslationService, portabilityFileService: _files.Object,
                accessMode: new TenantAccessMode(readOnly));
        }

        /// <summary>The page connected to the stand-in target, with the package of the stand-in source chosen.</summary>
        private async Task<(MigrationViewModel Page, SimulatedTenantPowerShell Target)> ImportPageAsync(Action<System.Text.Json.Nodes.JsonNode>? editPackage = null)
        {
            var package = await SimulatedMigrationTarget.WritePackageAsync(_folder);
            if (editPackage is not null)
            {
                var path = Path.Combine(package, MigrationPackage.FileName);
                var document = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
                editPackage(document);
                File.WriteAllText(path, document.ToJsonString());
            }

            _files.Setup(files => files.PickFolderAsync(It.IsAny<string>())).ReturnsAsync(package);
            var target = new SimulatedTenantPowerShell(SimulatedMigrationTarget.Tenant);
            return (Page(target, sessionTenant: SimulatedMigrationTarget.TenantId), target);
        }

        [Fact]
        public async Task Import_LeavesTheTargetTheMcpToolLeaves()
        {
            // The desktop half of the both-heads check. The MCP half is
            // MigrationImportTests.McpTools_CompareThenPlanThenImport_LeaveTheExpectedTarget: both end
            // with SimulatedMigrationTarget.AssertExpectedStateAsync.
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;

            await page.ChooseImportPackageCommand.ExecuteAsync(null);

            Assert.True(page.HasComparison, page.StatusMessage);
            Assert.True(page.CanCreate, page.StatusMessage);
            Assert.Equal(new[] { "Create=13", "Use as it is=1" }, page.ImportCounts.Select(row => row.Label + "=" + row.Value));
            Assert.Contains("Fabrikam AG", page.ImportRoute);
            Assert.All(page.ImportPoints, point => Assert.False(string.IsNullOrWhiteSpace(point.Text) || point.Text.Contains('{', StringComparison.Ordinal), point.Text));

            await page.CreateCommand.ExecuteAsync(null);

            Assert.Contains("Created 13 objects", page.StatusMessage);
            await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
            // After the run the page shows the target as it is now: everything exists.
            Assert.False(page.CanCreate);
            Assert.Equal(new[] { "Use as it is=14" }, page.ImportCounts.Select(row => row.Label + "=" + row.Value));
        }

        [Fact]
        public async Task Import_AsksWithWhatChanges_AndCreatesNothing_WhenTheOperatorSaysNo()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            _harness.DialogService.Setup(dialog => dialog.ShowConfirmationAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(false);

            await page.CreateCommand.ExecuteAsync(null);

            _harness.DialogService.Verify(dialog => dialog.ShowConfirmationAsync(
                It.Is<string>(title => title.Contains("Migration import", StringComparison.Ordinal)),
                It.Is<string>(message => System.Text.RegularExpressions.Regex.IsMatch(message, @"^\d+ steps run\. They create 13 objects and add members, licenses, settings and associations, also to the 1 objects that exist\."))), Times.Once);
            Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(target));
            Assert.True(page.CanCreate);
        }

        [Fact]
        public async Task Import_SaysToCheckInTeams_WhenTeamsReportedAnErrorOnlyAfterItCreatedAnObject()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await target.ExecuteCommandAsync("$global:simFailQueueAfterCreate = 'Support CQ'", TestContext.Current.CancellationToken);
            await page.ChooseImportPackageCommand.ExecuteAsync(null);

            await page.CreateCommand.ExecuteAsync(null);

            Assert.StartsWith("Created 13 objects. Teams reported an error after it made 1 of them:", page.StatusMessage, StringComparison.Ordinal);
            Assert.EndsWith("Check those in Teams; nothing is left to create.", page.StatusMessage, StringComparison.Ordinal);
            await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
            Assert.False(page.CanCreate);
        }

        [Fact]
        public async Task Import_SaysWhyAResourceAccountIsLeftOut()
        {
            // The point names its reason through the sentence of the inner point.
            var (page, target) = await ImportPageAsync(document =>
                document["resourceAccounts"]!.AsArray()
                    .Single(account => account!["userPrincipalName"]!.GetValue<string>() == "spare@contoso.com")!["userPrincipalName"] = "spare@elsewhere.example");
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;

            await page.ChooseImportPackageCommand.ExecuteAsync(null);

            var point = Assert.Single(page.ImportPoints, row => row.ObjectName == "spare@elsewhere.example" && row.Text.StartsWith("The resource account", StringComparison.Ordinal));
            Assert.Equal(
                "The resource account is no auto attendant's or call queue's own account and is left out. " +
                "The domain elsewhere.example is not a domain of the target tenant. Give a domain map. Create it by hand if it is needed.",
                point.Text);
            Assert.True(page.CanCreate, page.StatusMessage);
        }

        [Fact]
        public async Task Import_FinishesALinkThatFailed_WhenNothingElseIsLeft()
        {
            // The desktop half of MigrationImportTests.Import_RunsAgain_WhenOnlyAnAssociationIsLeft_AndThenHasNothingLeft.
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await target.ExecuteCommandAsync("$global:simFailLink = $true", TestContext.Current.CancellationToken);
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            await page.CreateCommand.ExecuteAsync(null);
            Assert.True(page.CanCreate, page.StatusMessage);

            await page.CreateCommand.ExecuteAsync(null);

            Assert.Contains("Created 0 objects", page.StatusMessage);
            await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
            Assert.False(page.CanCreate);
        }

        [Fact]
        public async Task Import_SaysTheObjectsWereCreated_WhenTheJournalCannotBeWritten()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            // A folder where the journal file belongs: the journal cannot be written.
            Directory.CreateDirectory(Path.Combine(page.ImportFolder, MigrationImportJournal.FileName(SimulatedMigrationTarget.TenantId)));

            await page.CreateCommand.ExecuteAsync(null);

            Assert.StartsWith("The objects were created, but the import journal could not be written:", page.StatusMessage, StringComparison.Ordinal);
            await SimulatedMigrationTarget.AssertExpectedStateAsync(target);
        }

        [Fact]
        public async Task Import_DoesNotSayAnythingWasRecorded_WhenTheRunStoppedBeforeItsFirstStep()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            // Between the confirmation and the run, Graph is once in another tenant: the fence stops the script.
            _harness.DialogService.Setup(dialog => dialog.ShowConfirmationAsync(It.IsAny<string>(), It.IsAny<string>()))
                .Returns(async () =>
                {
                    await target.ExecuteCommandAsync("$global:simGraphElsewhereOnce = $true", TestContext.Current.CancellationToken);
                    return true;
                });

            await page.CreateCommand.ExecuteAsync(null);

            Assert.StartsWith("The run stopped before its first step ended:", page.StatusMessage, StringComparison.Ordinal);
            Assert.DoesNotContain("recorded", page.StatusMessage, StringComparison.Ordinal);
            Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(target));
            Assert.True(page.CanCreate);
        }

        [Fact]
        public async Task Import_KeepsTheResultOfTheRun_WhenTheCheckAfterItFails()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            // Both connections move to another tenant during the run: the run stops, and the check after it is refused.
            await target.ExecuteCommandAsync("$global:simSwitchTenantAfterAttendant = $true", TestContext.Current.CancellationToken);

            await page.CreateCommand.ExecuteAsync(null);

            Assert.StartsWith("The run stopped before its end:", page.StatusMessage, StringComparison.Ordinal);
            Assert.Contains("The target could not be compared:", page.StatusMessage, StringComparison.Ordinal);
            Assert.False(page.CanCreate);
            // What the run created before it stopped is in the journal.
            Assert.NotEmpty(MigrationImportJournal.Read(page.ImportFolder, SimulatedMigrationTarget.TenantId).Entries);
        }

        [Fact]
        public async Task Import_ShowsTheBlockers_AndCreatesNothing_WithoutADomainMap()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;

            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            await page.CreateCommand.ExecuteAsync(null);

            Assert.False(page.CanCreate);
            Assert.Contains("The import cannot run", page.StatusMessage);
            Assert.Contains(page.ImportPoints, point => point.Text.Contains("contoso.com is not a domain of the target tenant", StringComparison.Ordinal));
            Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(target));
        }

        [Fact]
        public async Task Import_RunsNothing_WhenTheTargetChangedAfterTheCheck()
        {
            var (page, target) = await ImportPageAsync();
            using var _ = target;
            page.DomainMap = SimulatedMigrationTarget.DomainMap;
            await page.ChooseImportPackageCommand.ExecuteAsync(null);
            await target.ExecuteCommandAsync(
                "$global:simUsers['carla@fabrikam.com'] = [pscustomobject]@{ Id = '73000000-0000-4000-8000-000000000003'; UserPrincipalName = 'carla@fabrikam.com'; UsageLocation = 'CH'; AssignedLicenses = @() }",
                TestContext.Current.CancellationToken);

            await page.CreateCommand.ExecuteAsync(null);

            Assert.Contains("The target changed after the check", page.StatusMessage);
            Assert.Equal(string.Empty, await SimulatedMigrationTarget.SummaryAsync(target));
            Assert.DoesNotContain(page.ImportPoints, point => point.Text.Contains("carla", StringComparison.Ordinal));
        }

        [Fact]
        public void ReadOnlyWindow_DoesNotOfferTheImport()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);

            Assert.False(Page(tenant, readOnly: true).CanImport);
            Assert.True(Page(tenant).CanImport);
        }

        [Fact]
        public async Task ReadOnlyWindow_WritesThePackageTheMcpToolWrites()
        {
            // The desktop half of the both-heads check. The MCP half is
            // MigrationExportTests.Export_WritesThePhoneSystemOfTheTenantWithItsAudioFiles: both end
            // with SimulatedMigrationSource.AssertExpectedPackage.
            using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
            var page = Page(new ReadOnlyPowerShellContextService(tenant));

            await page.ExportCommand.ExecuteAsync(null);

            Assert.True(page.HasPackage, page.StatusMessage);
            Assert.Equal(_folder, Path.GetDirectoryName(page.PackageFolder));
            SimulatedMigrationSource.AssertExpectedPackage(page.PackageFolder);
            Assert.Contains(SimulatedMigrationSource.TenantId, page.SourceTenant);
            Assert.Equal(
                new[] { "Auto attendants=2", "Call queues=2", "Resource accounts=3", "Schedules=2", "Groups=3", "Users=4", "Audio files=3 of 4" },
                page.Contents.Select(row => row.Label + "=" + row.Value));
            Assert.Equal(10, page.OpenPoints.Count);
            Assert.All(page.OpenPoints, point => Assert.False(string.IsNullOrWhiteSpace(point.Text) || point.Text.Contains('{', StringComparison.Ordinal), point.Text));
            Assert.Contains("Open points: 10", page.StatusMessage);
        }

        [Fact]
        public async Task Export_WritesNothing_WhenTheSessionBelongsToAnotherTenantThanTheOneThatWasRead()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
            var page = Page(tenant, sessionTenant: SimulatedMigrationSource.OtherTenantId);

            await page.ExportCommand.ExecuteAsync(null);

            Assert.False(page.HasPackage);
            Assert.Contains("No migration package was written", page.StatusMessage);
            Assert.Contains(SimulatedMigrationSource.OtherTenantId, page.StatusMessage);
            Assert.Empty(Directory.GetFileSystemEntries(_folder));
        }

        [Fact]
        public async Task Export_AsksForNoFolderAndReadsNothing_WithoutBothConnections()
        {
            using var tenant = new SimulatedTenantPowerShell(SimulatedMigrationSource.Tenant);
            var page = Page(tenant, connected: false);

            await page.ExportCommand.ExecuteAsync(null);

            Assert.True(page.ShowConnectHint);
            Assert.Contains("Connect to Microsoft Teams and Microsoft Graph", page.StatusMessage);
            _files.Verify(files => files.PickFolderAsync(It.IsAny<string>()), Times.Never);
            Assert.Empty(Directory.GetFileSystemEntries(_folder));
        }
    }
}
