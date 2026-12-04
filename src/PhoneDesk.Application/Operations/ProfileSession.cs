using PhoneDesk.Services.Interfaces;

namespace PhoneDesk.Operations;

/// <summary>What a profile finds when it is taken into use.</summary>
/// <param name="IdentityRead">False when the connections could not be read.</param>
/// <param name="TeamsConnected">True when the Microsoft Teams sign-in in place is one this profile made.</param>
/// <param name="GraphConnected">True when the Microsoft Graph sign-in in place is one this profile made.</param>
/// <param name="OtherTeamsTenant">The tenant of a Microsoft Teams sign-in that is in place but was made for another profile, or null.</param>
/// <param name="OtherGraphAccount">The account of a Microsoft Graph sign-in that is in place but was made for another profile, or null.</param>
public sealed record ProfileSessionState(
    bool IdentityRead,
    bool TeamsConnected,
    bool GraphConnected,
    string? OtherTeamsTenant,
    string? OtherGraphAccount)
{
    /// <summary>True when a sign-in of another profile is still in place.</summary>
    public bool HasSignInOfOtherProfile => OtherTeamsTenant is not null || OtherGraphAccount is not null;
}

/// <summary>
/// Takes a profile into use: its PowerShell session, its Graph sign-in client, and the check of
/// who the connections are. Both heads switch through this method.
/// </summary>
/// <remarks>
/// Each profile has its own PowerShell session (its variables and loaded modules), but Microsoft
/// Teams and Microsoft Graph keep one sign-in for the whole process. The sign-in a profile finds
/// after a switch is the last one of the process. It counts as connected only when this profile
/// made it (<see cref="TenantIdentityGuard"/> keeps the record); a sign-in of another profile is
/// reported as a problem, and nothing is sent until the operator signs in for this profile.
/// </remarks>
public static class ProfileSession
{
    /// <param name="read">Runs a read-only script in the session in use and returns its output.</param>
    /// <param name="forgetTenantReads">Clears what was read from the tenant before (topology, health check).</param>
    public static async Task<ProfileSessionState> UseAsync(
        string profileKey,
        IPowerShellContextService? host,
        IMsalGraphAuthenticationService? graphAuthentication,
        ISessionManager session,
        TenantIdentityGuard identity,
        Func<string, Task<string?>> read,
        Action? forgetTenantReads)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(read);
        host?.UseSession(profileKey);
        graphAuthentication?.UseProfile(profileKey);

        var modulesChecked = session.ModulesChecked;
        session.ResetSession();
        session.UpdateModulesChecked(modulesChecked);
        forgetTenantReads?.Invoke();
        identity.UseProfile(profileKey);

        TenantIdentityInfo info;
        try
        {
            info = TenantIdentity.Parse(await read(TenantIdentity.GetReadCommand()));
        }
        catch (InvalidDataException)
        {
            // The connections could not be read: both stay off. A sign-in of the process can still
            // be in place, so the guard blocks until the operator signs in or out.
            identity.MarkUnknown();
            return new ProfileSessionState(false, false, false, null, null);
        }

        var own = identity.OwnSignIns;
        var teams = own.OwnsTeams(info);
        var graph = own.OwnsGraph(info);
        if (teams)
        {
            session.UpdateTeamsConnection(true);
            session.UpdateTenantInfo(info.TeamsTenantId, info.TeamsTenantName);
        }

        if (graph)
        {
            session.UpdateGraphConnection(true, info.GraphAccount);
        }

        // Also when a part belongs to another profile: the guard then reports it and blocks.
        if (info.TeamsKnown || info.GraphKnown)
        {
            identity.Update(info);
        }

        return new ProfileSessionState(
            true,
            teams,
            graph,
            info.TeamsKnown && !teams ? (string.IsNullOrWhiteSpace(info.TeamsTenantName) ? info.TeamsTenantId : info.TeamsTenantName) : null,
            info.GraphKnown && !graph ? (string.IsNullOrWhiteSpace(info.GraphAccount) ? info.GraphTenantId : info.GraphAccount) : null);
    }
}
