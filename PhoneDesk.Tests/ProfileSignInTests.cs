using PhoneDesk.Operations;

namespace PhoneDesk.Tests
{
    /// <summary>
    /// Microsoft Teams and Microsoft Graph keep one sign-in for the whole application. The guard
    /// records which profile made each sign-in, and a sign-in the profile in use did not make is a
    /// problem: nothing is sent with it.
    /// </summary>
    public sealed class ProfileSignInTests
    {
        private const string Contoso = "00000000-0000-0000-0000-0000000000c0";
        private const string Fabrikam = "00000000-0000-0000-0000-0000000000fa";

        private static TenantIdentityInfo Identity(string teams, string graph, string account = "") => new()
        {
            TeamsTenantId = teams,
            TeamsTenantName = teams == Contoso ? "Contoso AG" : teams == Fabrikam ? "Fabrikam Inc" : string.Empty,
            TeamsDomains = teams == Contoso ? new[] { "contoso.com" } : teams == Fabrikam ? new[] { "fabrikam.com" } : Array.Empty<string>(),
            GraphTenantId = graph,
            GraphAccount = account.Length > 0 ? account : graph == Contoso ? "admin@contoso.com" : graph == Fabrikam ? "admin@fabrikam.com" : string.Empty
        };

        private static string[] Codes(TenantIdentityGuard guard) => guard.Problems.Select(problem => problem.Code).ToArray();

        /// <summary>The profile in use signs in to both services of a customer, and the identity is read.</summary>
        private static void SignIn(TenantIdentityGuard guard, string tenant, string account = "")
        {
            guard.AcceptTeamsSignIn();
            guard.AcceptGraphSignIn();
            guard.Update(Identity(tenant, tenant, account));
        }

        [Fact]
        public void ASignIn_BelongsToTheProfileThatMadeIt()
        {
            var guard = new TenantIdentityGuard();
            guard.UseProfile("contoso");
            SignIn(guard, Contoso);
            Assert.Empty(guard.Problems);

            // The next profile reads the same sign-ins, because the application has only one of each.
            guard.UseProfile("fabrikam");
            guard.Update(Identity(Contoso, Contoso));
            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));
            Assert.Throws<InvalidOperationException>(guard.RequireMatch);

            // Back without a sign-in in between: they are still the ones Contoso made.
            guard.UseProfile("contoso");
            guard.Update(Identity(Contoso, Contoso));
            Assert.Empty(guard.Problems);

            // Fabrikam signs in, which replaces the sign-ins of the application. Contoso lost its own.
            guard.UseProfile("fabrikam");
            SignIn(guard, Fabrikam);
            Assert.Empty(guard.Problems);
            guard.UseProfile("contoso");
            guard.Update(Identity(Fabrikam, Fabrikam));
            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));
        }

        [Fact]
        public void ASignInOfAnotherProfile_IsNotJudgedAgainstWhatThisProfileExpects()
        {
            var guard = new TenantIdentityGuard();
            guard.UseProfile("contoso");
            SignIn(guard, Contoso);
            guard.UseProfile("fabrikam");
            guard.SetExpectation("fabrikam.com", "admin@fabrikam.com");

            // Only Microsoft Teams is signed in for Fabrikam so far.
            guard.AcceptTeamsSignIn();
            guard.Update(Identity(Fabrikam, Contoso));

            // One problem, and it names the sign-in to do. The Graph sign-in of Contoso is neither
            // "another tenant than Teams" nor "another account than expected" for this profile.
            var problem = Assert.Single(guard.Problems);
            Assert.Equal(TenantIdentity.GraphSignInOfOtherProfile, problem.Code);
            Assert.Contains("Sign in to Microsoft Graph again", problem.Message);

            guard.AcceptGraphSignIn();
            guard.Update(Identity(Fabrikam, Fabrikam));
            Assert.Empty(guard.Problems);
        }

        [Fact]
        public void ASignInThatWasNotReadYet_IsNotRecordedForTheNextProfile()
        {
            var guard = new TenantIdentityGuard();
            guard.UseProfile("contoso");
            // The sign-in reported success, but the profile was changed before the identity was read.
            guard.AcceptTeamsSignIn();
            guard.AcceptGraphSignIn();

            guard.UseProfile("fabrikam");
            guard.Update(Identity(Contoso, Contoso));

            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));
        }

        [Fact]
        public void AfterASignOut_NoProfileOwnsTheSignInOfThatService()
        {
            var guard = new TenantIdentityGuard();
            guard.UseProfile("contoso");
            SignIn(guard, Contoso);

            // Microsoft Teams was signed out, or its sign-in was given up. A Teams sign-in that is
            // in place later was made by something the guard did not see.
            guard.ForgetSignIns(teams: true, graph: false);
            guard.Update(Identity(Contoso, Contoso));
            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile }, Codes(guard));

            guard.ForgetSignIns();
            guard.Update(Identity(Contoso, Contoso));
            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));
        }

        [Fact]
        public void AReadThatFailsAfterASwitch_BlocksOnlyWhenASignInCanBeInPlace()
        {
            var guard = new TenantIdentityGuard();
            // Nobody signed in since the application started: there is nothing to protect.
            guard.UseProfile("contoso");
            guard.MarkUnknown();
            Assert.Empty(guard.Problems);

            SignIn(guard, Contoso);
            guard.UseProfile("fabrikam");
            guard.MarkUnknown();
            Assert.Equal(new[] { TenantIdentity.IdentityUnknown }, Codes(guard));

            // A read that works replaces "unknown" with what is known.
            guard.Update(Identity(Contoso, Contoso));
            Assert.Equal(new[] { TenantIdentity.TeamsSignInOfOtherProfile, TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));

            // So does a sign-out of both services.
            guard.UseProfile("northwind");
            guard.MarkUnknown();
            guard.ForgetSignIns();
            Assert.Empty(guard.Problems);
        }

        [Fact]
        public void TwoProfilesOfOneTenant_UseTheSameSignIn_ButNotTheSignInOfAnotherAccount()
        {
            var guard = new TenantIdentityGuard();
            guard.UseProfile("contoso-production");
            SignIn(guard, Contoso);
            guard.UseProfile("contoso-test");
            SignIn(guard, Contoso);

            // The same tenant and the same account: the sign-ins in place are what this profile made too.
            guard.UseProfile("contoso-production");
            guard.Update(Identity(Contoso, Contoso));
            Assert.Empty(guard.Problems);

            // Another account of the same tenant can have other rights: it is not this profile's sign-in.
            guard.UseProfile("contoso-test");
            SignIn(guard, Contoso, "helpdesk@contoso.com");
            guard.UseProfile("contoso-production");
            guard.Update(Identity(Contoso, Contoso, "helpdesk@contoso.com"));
            Assert.Equal(new[] { TenantIdentity.GraphSignInOfOtherProfile }, Codes(guard));
        }
    }
}
