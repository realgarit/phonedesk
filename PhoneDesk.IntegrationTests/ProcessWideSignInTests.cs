using System.Text;
using PhoneDesk.Services;

namespace PhoneDesk.IntegrationTests;

/// <summary>
/// The fact the profile sign-in records rest on, shown with the real bundled modules and the app's
/// own PowerShell host: Microsoft Teams and Microsoft Graph keep their sign-in in static state, so
/// two sessions of one process share it. No tenant and no network is used; the Graph sign-in is a
/// token that nobody signed.
/// </summary>
/// <remarks>
/// The test needs the modules of scripts/download-modules in the Modules folder of the repository.
/// It is skipped when they are not there. When it fails after a module update, the modules changed
/// where they keep a sign-in: read <c>TenantIdentityGuard</c> again before you change the test.
/// </remarks>
[Collection("Teams module selection")]
public sealed class ProcessWideSignInTests
{
    private const string TeamsSession = "Microsoft.TeamsCmdlets.Powershell.Connect.TeamsPowerShellSession";
    private const string TenantOfContoso = "11111111-1111-1111-1111-111111111111";

    [Fact]
    public async Task TheSignInOfOneSessionIsTheSignInOfEverySession()
    {
        var modules = FindBundledModules();
        if (modules is null)
        {
            Assert.Skip("The bundled modules are not downloaded. Run scripts/download-modules first.");
        }

        var teams = Path.Combine(modules, "MicrosoftTeams", "netcoreapp3.1", "Microsoft.TeamsCmdlets.PowerShell.Connect.dll");
        var graph = Path.Combine(modules, "Microsoft.Graph.Authentication", "Microsoft.Graph.Authentication.psd1");
        Assert.True(File.Exists(teams), "The Microsoft Teams module no longer has " + teams);
        var import =
            $"Import-Module '{Quote(teams)}' -ErrorAction Stop\n" +
            $"Import-Module '{Quote(graph)}' -ErrorAction Stop\n";
        var token = TestContext.Current.CancellationToken;
        using var service = new PowerShellContextService(new TestLoggingService());
        try
        {
            // The session of the profile Contoso signs in.
            service.UseSession("contoso");
            var signedIn = await service.ExecuteCommandWithDetailsAsync(
                import +
                $"[{TeamsSession}]::InputTenantId = '{TenantOfContoso}'\n" +
                "$global:pdOwnVariable = 'contoso'\n" +
                $"Connect-MgGraph -AccessToken (ConvertTo-SecureString '{UnsignedToken()}' -AsPlainText -Force) -NoWelcome -ErrorAction Stop\n" +
                "Write-Host 'SUCCESS: signed in'",
                null, null, token);
            Assert.True(signedIn.Output.Contains("SUCCESS: signed in", StringComparison.Ordinal), Describe(signedIn));

            // The session of the profile Fabrikam never signed in, and finds the sign-ins of Contoso
            // through TenantIdentity.GetReadCommand() without importing any module manually first.
            service.UseSession("fabrikam");
            var identityRead = await service.ExecuteCommandWithDetailsAsync(
                PhoneDesk.Operations.TenantIdentity.GetReadCommand(), null, null, token);
            Assert.Contains("SUCCESS: Connection identity retrieved", identityRead.Output);
            var parsedIdentity = PhoneDesk.Operations.TenantIdentity.Parse(identityRead.Output);
            Assert.Equal(TenantOfContoso, parsedIdentity.GraphTenantId);
            Assert.Equal("admin@contoso.example", parsedIdentity.GraphAccount);

            var found = await service.ExecuteCommandWithDetailsAsync(
                import +
                "$pdContext = Get-MgContext\n" +
                $"Write-Host ('teams=[' + [{TeamsSession}]::InputTenantId + ']')\n" +
                "Write-Host ('graph=[' + $pdContext.TenantId + '|' + $pdContext.Account + ']')\n" +
                "Write-Host ('variable=[' + $global:pdOwnVariable + ']')",
                null, null, token);

            Assert.True(found.Output.Contains($"teams=[{TenantOfContoso}]", StringComparison.Ordinal), Describe(found));
            Assert.True(found.Output.Contains($"graph=[{TenantOfContoso}|admin@contoso.example]", StringComparison.Ordinal), Describe(found));
            // Only what PowerShell itself holds is kept for each session.
            Assert.Contains("variable=[]", found.Output, StringComparison.Ordinal);
        }
        finally
        {
            // The test process is shared with other tests: leave no sign-in behind.
            await service.ExecuteCommandWithDetailsAsync(
                "try { Disconnect-MgGraph -ErrorAction Stop | Out-Null } catch { }\n" +
                $"try {{ [{TeamsSession}]::InputTenantId = $null }} catch {{ }}",
                null, null, CancellationToken.None);
        }
    }

    /// <summary>The Modules folder of the repository, found from the test output upwards. A worktree uses the one of its main checkout.</summary>
    private static string? FindBundledModules()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var modules = Path.Combine(directory.FullName, "Modules");
            if (Directory.Exists(Path.Combine(modules, "MicrosoftTeams")) &&
                File.Exists(Path.Combine(modules, "Microsoft.Graph.Authentication", "Microsoft.Graph.Authentication.psd1")))
            {
                return modules;
            }
        }

        return null;
    }

    /// <summary>An access token with the claims Microsoft Graph PowerShell reads and no signature: it opens nothing.</summary>
    private static string UnsignedToken()
    {
        static string Part(string text)
            => Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var expires = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
        return Part("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "." +
               Part("{\"tid\":\"" + TenantOfContoso + "\",\"upn\":\"admin@contoso.example\",\"aud\":\"https://graph.microsoft.com\"," +
                    "\"scp\":\"User.Read\",\"exp\":" + expires + ",\"oid\":\"22222222-2222-2222-2222-222222222222\"," +
                    "\"appid\":\"33333333-3333-3333-3333-333333333333\"}") + "." +
               Part("unsigned");
    }

    private static string Quote(string path) => path.Replace("'", "''", StringComparison.Ordinal);

    private static string Describe(PowerShellExecutionResult result)
        => result.Output + Environment.NewLine + string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));
}
