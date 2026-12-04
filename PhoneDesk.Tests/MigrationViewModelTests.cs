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

        private MigrationViewModel Page(IPowerShellContextService tenant, string sessionTenant = SimulatedMigrationSource.TenantId, bool connected = true)
        {
            _harness.SessionManager.SetupGet(session => session.TeamsConnected).Returns(connected);
            _harness.SessionManager.SetupGet(session => session.GraphConnected).Returns(connected);
            _harness.SessionManager.SetupGet(session => session.TenantId).Returns(sessionTenant);
            return new MigrationViewModel(
                tenant, _harness.PowerShellCommandService.Object, _harness.LoggingService.Object,
                _harness.SessionManager.Object, _harness.NavigationService.Object, _harness.ErrorHandlingService.Object,
                _harness.ValidationService.Object, _harness.SharedStateService.Object, _harness.DialogService.Object,
                translationService: _harness.TranslationService, portabilityFileService: _files.Object);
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
