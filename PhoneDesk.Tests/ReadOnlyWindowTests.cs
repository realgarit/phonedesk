using System.Collections.ObjectModel;
using Moq;
using PhoneDesk.Models;
using PhoneDesk.Operations;
using PhoneDesk.Services;
using PhoneDesk.Services.Interfaces;
using PhoneDesk.Tests.TestSupport;
using PhoneDesk.ViewModels;

namespace PhoneDesk.Tests
{
    /// <summary>
    /// A window started with --read-only: it says what it is, does not take up the customer
    /// profile of the window that changes, and a window that changes can open one.
    /// </summary>
    public sealed class ReadOnlyWindowTests : IDisposable
    {
        private readonly string _file = Path.Combine(Path.GetTempPath(), "phonedesk-read-only-window-" + Guid.NewGuid().ToString("N"), "profiles.json");
        private readonly ViewModelTestHarness _harness = new();
        private readonly TenantIdentityGuard _guard = new();
        private readonly List<(string File, string Argument)> _started = new();
        private PhoneManagerVariables _variables = new();

        public ReadOnlyWindowTests()
        {
            _harness.LoggingService.SetupGet(log => log.LogEntries).Returns(new ObservableCollection<string>());
            _harness.SharedStateService.SetupProperty(state => state.ActiveProfileLabel, string.Empty);
            _harness.SharedStateService.SetupGet(state => state.Variables).Returns(() => _variables);
            _harness.SharedStateService.SetupSet(state => state.Variables = It.IsAny<PhoneManagerVariables>())
                .Callback<PhoneManagerVariables>(value => _variables = value);
        }

        public void Dispose()
        {
            var directory = Path.GetDirectoryName(_file)!;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        /// <summary>A profile with an expected tenant that was in use when the window that changes was closed.</summary>
        private TenantProfileService StoredProfile()
        {
            var profiles = new TenantProfileService(new FileTenantProfileStore(_file));
            var contoso = profiles.Create("Contoso", "contoso.com", "admin@contoso.com", string.Empty);
            profiles.Activate(contoso.Id, string.Empty);
            return new TenantProfileService(new FileTenantProfileStore(_file));
        }

        private MainWindowViewModel Window(TenantAccessMode mode, TenantProfileService profiles, bool packaged = false)
        {
            var update = new Mock<IUpdateCheckService>();
            update.Setup(check => check.CheckForUpdateAsync(It.IsAny<CancellationToken>())).ReturnsAsync((UpdateInfo?)null);
            return new MainWindowViewModel(
                _harness.PowerShellContextService.Object, _harness.PowerShellCommandService.Object, _harness.LoggingService.Object,
                _harness.SessionManager.Object, _harness.NavigationService.Object, _harness.ErrorHandlingService.Object,
                _harness.ValidationService.Object, _harness.SharedStateService.Object, _harness.DialogService.Object,
                Mock.Of<IPageViewModelFactory>(), update.Object, Mock.Of<IUpdateInstallerService>(), Mock.Of<IBundledModuleVersionService>(),
                translationService: _harness.TranslationService, profiles: profiles, identityGuard: _guard,
                tenantAsCode: new TenantAsCodeService(), accessMode: mode,
                installation: Mock.Of<IInstallationContext>(context => context.IsPackaged == packaged),
                startProcess: (file, argument) =>
                {
                    _started.Add((file, argument));
                    return true;
                });
        }

        [Fact]
        public void ReadOnlyWindow_SaysSoAndDoesNotTakeUpTheStoredProfile()
        {
            using var window = Window(new TenantAccessMode(ReadOnly: true), StoredProfile());

            Assert.True(window.IsReadOnly);
            Assert.Equal("PhoneDesk (read-only)", window.WindowTitle);
            // The stored profile belongs to the customer of the window that changes: no expected
            // tenant, no profile name and no profile session come from it.
            Assert.False(window.HasActiveProfile);
            Assert.True(string.IsNullOrEmpty(_guard.Expectation.Tenant));
            Assert.True(string.IsNullOrEmpty(_guard.Expectation.Account));
            _harness.PowerShellContextService.Verify(host => host.UseSession(It.IsAny<string>()), Times.Never);
            // A read-only window does not offer another read-only window.
            Assert.False(window.CanOpenReadOnlyWindow);
            window.OpenReadOnlyWindowCommand.Execute(null);
            Assert.Empty(_started);
        }

        [Fact]
        public void WindowThatChanges_TakesUpTheStoredProfileAndOpensAReadOnlyWindowWithTheStartArgument()
        {
            using var window = Window(TenantAccessMode.ReadWrite, StoredProfile());

            Assert.False(window.IsReadOnly);
            Assert.Equal("PhoneDesk", window.WindowTitle);
            Assert.True(window.HasActiveProfile);
            Assert.Equal("contoso.com", _guard.Expectation.Tenant);

            Assert.True(window.CanOpenReadOnlyWindow);
            window.OpenReadOnlyWindowCommand.Execute(null);

            var start = Assert.Single(_started);
            Assert.Equal(Environment.ProcessPath, start.File);
            Assert.Equal(TenantAccessMode.DesktopArgument, start.Argument);
            // The argument the button passes is the one the start of the program reads.
            Assert.True(TenantAccessMode.ForDesktop(new[] { start.Argument }, null).ReadOnly);
            Assert.False(TenantAccessMode.ForDesktop(Array.Empty<string>(), null).ReadOnly);
            Assert.True(TenantAccessMode.ForDesktop(Array.Empty<string>(), "1").ReadOnly);
        }

        [Fact]
        public void StoreInstall_DoesNotOfferTheButton()
        {
            using var window = Window(TenantAccessMode.ReadWrite, StoredProfile(), packaged: true);

            Assert.False(window.CanOpenReadOnlyWindow);
            window.OpenReadOnlyWindowCommand.Execute(null);
            Assert.Empty(_started);
        }
    }
}
