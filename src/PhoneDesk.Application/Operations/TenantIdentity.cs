using System.Text.Json;

namespace PhoneDesk.Operations;

/// <summary>Who the two connections are signed in as, read from the tenant after the sign-ins.</summary>
public sealed class TenantIdentityInfo
{
    public string TeamsTenantId { get; init; } = string.Empty;

    public string TeamsTenantName { get; init; } = string.Empty;

    /// <summary>The verified domains of the tenant Microsoft Teams is connected to.</summary>
    public IReadOnlyList<string> TeamsDomains { get; init; } = Array.Empty<string>();

    public string GraphTenantId { get; init; } = string.Empty;

    public string GraphAccount { get; init; } = string.Empty;

    public bool TeamsKnown => !string.IsNullOrWhiteSpace(TeamsTenantId);

    public bool GraphKnown => !string.IsNullOrWhiteSpace(GraphTenantId);
}

/// <summary>
/// What the operator expects to be connected to: a tenant (its ID, one of its domains, or its name)
/// and, optionally, the account of the Microsoft Graph sign-in.
/// </summary>
public sealed record TenantExpectation(string? Tenant, string? Account)
{
    public static TenantExpectation None { get; } = new(null, null);

    public bool IsEmpty => string.IsNullOrWhiteSpace(Tenant) && string.IsNullOrWhiteSpace(Account);
}

/// <summary>
/// What one profile signed in to while the application runs. Microsoft Teams and Microsoft Graph
/// keep one sign-in for the whole process, so a sign-in that is in place can be the one of another
/// profile. A part is empty when the profile did not sign in to it.
/// </summary>
public sealed record ProfileSignIns(string TeamsTenantId, string GraphTenantId, string GraphAccount)
{
    public static ProfileSignIns None { get; } = new(string.Empty, string.Empty, string.Empty);

    /// <summary>True when the Teams sign-in that was read is one this profile made.</summary>
    public bool OwnsTeams(TenantIdentityInfo identity)
        => identity.TeamsKnown && string.Equals(TeamsTenantId, identity.TeamsTenantId.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the Graph sign-in that was read is one this profile made: the same tenant and, where both are known, the same account.</summary>
    public bool OwnsGraph(TenantIdentityInfo identity)
        => identity.GraphKnown &&
           string.Equals(GraphTenantId, identity.GraphTenantId.Trim(), StringComparison.OrdinalIgnoreCase) &&
           (string.IsNullOrWhiteSpace(GraphAccount) || string.IsNullOrWhiteSpace(identity.GraphAccount) ||
            string.Equals(GraphAccount.Trim(), identity.GraphAccount.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reads and checks the identity of the two connections. Three things can be wrong after a sign-in
/// that reported success: Microsoft Teams and Microsoft Graph are connected to different tenants
/// (the browser kept the session of another customer), the tenant is not the one the operator
/// meant, or the sign-in in place was made for another profile. All are found here, before
/// anything is changed.
/// </summary>
public static class TenantIdentity
{
    public const string JsonMarker = "PDIDENTITY_JSON: ";

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the tenant of each connection. A connection that does not exist is left empty. The script only reads.</summary>
    public static string GetReadCommand() => ReadTemplate;

    public static TenantIdentityInfo Parse(string? output)
    {
        var lines = (output ?? string.Empty).Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var json = lines.LastOrDefault(line => line.StartsWith(JsonMarker, StringComparison.Ordinal));
        if (json is null)
        {
            var error = lines.FirstOrDefault(line => line.StartsWith("ERROR:", StringComparison.Ordinal));
            throw new InvalidDataException(error ?? "The identity of the connections could not be read.");
        }

        return JsonSerializer.Deserialize<TenantIdentityInfo>(json[JsonMarker.Length..], Options) ?? new TenantIdentityInfo();
    }

    public const string TeamsSignInOfOtherProfile = "teamsSignInOfOtherProfile";
    public const string GraphSignInOfOtherProfile = "graphSignInOfOtherProfile";
    public const string IdentityUnknown = "identityUnknown";

    /// <summary>The problem while it is not known what the connections of the process reach.</summary>
    public static HolidayBlocker UnknownProblem { get; } = new(IdentityUnknown,
        "The connections could not be read, so it is not known which organization Microsoft Teams and Microsoft Graph reach. " +
        "Sign in to Microsoft Teams and Microsoft Graph again.");

    /// <summary>The reasons why nothing may be changed with these connections. Empty when all is as expected.</summary>
    public static IReadOnlyList<HolidayBlocker> Check(TenantIdentityInfo identity, TenantExpectation expectation)
        => Check(identity, expectation, null);

    /// <param name="own">
    /// What the profile in use signed in to. A sign-in that is in place but was not made for this
    /// profile is a problem of its own, and it is not used for the other checks. Null leaves this
    /// check out.
    /// </param>
    public static IReadOnlyList<HolidayBlocker> Check(TenantIdentityInfo identity, TenantExpectation expectation, ProfileSignIns? own)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(expectation);
        var problems = new List<HolidayBlocker>();
        if (own is not null)
        {
            var otherTeams = identity.TeamsKnown && !own.OwnsTeams(identity);
            var otherGraph = identity.GraphKnown && !own.OwnsGraph(identity);
            if (otherTeams)
            {
                problems.Add(new(TeamsSignInOfOtherProfile,
                    $"Microsoft Teams is signed in to '{identity.TeamsTenantName}' ({identity.TeamsTenantId}), but that sign-in was not made for the profile in use. " +
                    "Microsoft Teams keeps one sign-in for the whole application, so a sign-in made for another profile stays in place after a switch. " +
                    "Sign in to Microsoft Teams again."));
            }

            if (otherGraph)
            {
                problems.Add(new(GraphSignInOfOtherProfile,
                    $"Microsoft Graph is signed in to the tenant {identity.GraphTenantId} as {identity.GraphAccount}, but that sign-in was not made for the profile in use. " +
                    "Microsoft Graph keeps one sign-in for the whole application, so a sign-in made for another profile stays in place after a switch. " +
                    "Sign in to Microsoft Graph again."));
            }

            if (otherTeams || otherGraph)
            {
                // What another profile signed in to says nothing about this profile's connections.
                identity = new TenantIdentityInfo
                {
                    TeamsTenantId = otherTeams ? string.Empty : identity.TeamsTenantId,
                    TeamsTenantName = otherTeams ? string.Empty : identity.TeamsTenantName,
                    TeamsDomains = otherTeams ? Array.Empty<string>() : identity.TeamsDomains,
                    GraphTenantId = otherGraph ? string.Empty : identity.GraphTenantId,
                    GraphAccount = otherGraph ? string.Empty : identity.GraphAccount
                };
            }
        }

        if (identity.TeamsKnown && identity.GraphKnown &&
            !string.Equals(identity.TeamsTenantId, identity.GraphTenantId, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(new("tenantsDiffer",
                $"Microsoft Teams is connected to '{identity.TeamsTenantName}' ({identity.TeamsTenantId}), but Microsoft Graph is signed in to another tenant " +
                $"({identity.GraphTenantId}) as {identity.GraphAccount}. Sign out and sign in to both with an account of the same organization."));
        }

        var tenant = expectation.Tenant?.Trim();
        if (!string.IsNullOrEmpty(tenant))
        {
            if (identity.TeamsKnown && !MatchesTenant(identity, tenant))
            {
                problems.Add(new("unexpectedTenant",
                    $"Expected the tenant '{tenant}', but Microsoft Teams is connected to '{identity.TeamsTenantName}' ({identity.TeamsTenantId}). " +
                    "Sign out and sign in with an account of the expected tenant."));
            }
            else if (!identity.TeamsKnown && identity.GraphKnown && Guid.TryParse(tenant, out _) &&
                     !string.Equals(tenant, identity.GraphTenantId, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(new("unexpectedTenant",
                    $"Expected the tenant '{tenant}', but Microsoft Graph is signed in to the tenant {identity.GraphTenantId} as {identity.GraphAccount}."));
            }
        }

        var account = expectation.Account?.Trim();
        if (!string.IsNullOrEmpty(account) && identity.GraphKnown && !string.IsNullOrWhiteSpace(identity.GraphAccount) &&
            !string.Equals(account, identity.GraphAccount.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(new("unexpectedAccount",
                $"Expected the account '{account}', but Microsoft Graph is signed in as {identity.GraphAccount}."));
        }

        return problems;
    }

    private static bool MatchesTenant(TenantIdentityInfo identity, string expected)
        => string.Equals(expected, identity.TeamsTenantId, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(expected, identity.TeamsTenantName.Trim(), StringComparison.OrdinalIgnoreCase) ||
           identity.TeamsDomains.Any(domain => string.Equals(expected, domain.Trim(), StringComparison.OrdinalIgnoreCase));

    // Guard Get-CsTenant and Get-MgContext so reading connection identity never triggers PowerShell
    // module auto-loading before a service has been loaded in this process. When another session
    // (profile) in this process already loaded the module assembly, import that same module manifest
    // so the current session reads the process-wide sign-in without pulling a foreign copy from
    // PSModulePath.
    private const string ReadTemplate = """
        try {
            $pdTeamsId = ''
            $pdTeamsName = ''
            $pdDomains = @()
            try {
                $pdTeamsCommand = (Get-Module -Name MicrosoftTeams) -or (Test-Path Function:\Get-CsTenant)
                $pdTeamsAssembly = if (-not $pdTeamsCommand) {
                    [System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'Microsoft.TeamsCmdlets.PowerShell.Connect' } | Select-Object -First 1
                } else {
                    $null
                }
                if ($pdTeamsCommand -or $pdTeamsAssembly) {
                    if (-not $pdTeamsCommand -and $pdTeamsAssembly -and $pdTeamsAssembly.Location) {
                        $pdTeamsDir = Split-Path -Path (Split-Path -Path $pdTeamsAssembly.Location -Parent) -Parent
                        if ($pdTeamsDir) {
                            $pdTeamsManifest = Join-Path $pdTeamsDir 'MicrosoftTeams.psd1'
                            if (Test-Path -LiteralPath $pdTeamsManifest -PathType Leaf) {
                                $null = Import-Module -Name $pdTeamsManifest -ErrorAction Stop
                            }
                        }
                    }
                    $pdTenant = Get-CsTenant -ErrorAction Stop
                    if ($pdTenant) {
                        $pdTeamsId = [string]$pdTenant.TenantId
                        $pdTeamsName = [string]$pdTenant.DisplayName
                        $pdDomains = @(@($pdTenant.VerifiedDomains) | Where-Object { $_ } | ForEach-Object { if ($_.Name) { [string]$_.Name } else { [string]$_ } })
                    }
                }
            }
            catch {
                $pdTeamsId = ''
            }
            $pdGraphId = ''
            $pdGraphAccount = ''
            try {
                $pdGraphCommand = (Get-Module -Name Microsoft.Graph.Authentication) -or (Test-Path Function:\Get-MgContext)
                $pdGraphAssembly = if (-not $pdGraphCommand) {
                    [System.AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'Microsoft.Graph.Authentication' } | Select-Object -First 1
                } else {
                    $null
                }
                if ($pdGraphCommand -or $pdGraphAssembly) {
                    if (-not $pdGraphCommand -and $pdGraphAssembly -and $pdGraphAssembly.Location) {
                        $pdGraphDir = Split-Path -Path $pdGraphAssembly.Location -Parent
                        if ($pdGraphDir) {
                            $pdGraphManifest = Join-Path $pdGraphDir 'Microsoft.Graph.Authentication.psd1'
                            if (Test-Path -LiteralPath $pdGraphManifest -PathType Leaf) {
                                $null = Import-Module -Name $pdGraphManifest -ErrorAction Stop
                            }
                        }
                    }
                    $pdContext = Get-MgContext -ErrorAction Stop
                    if ($pdContext) {
                        $pdGraphId = [string]$pdContext.TenantId
                        $pdGraphAccount = [string]$pdContext.Account
                    }
                }
            }
            catch {
                $pdGraphId = ''
            }
            $pdDocument = [ordered]@{
                teamsTenantId = $pdTeamsId
                teamsTenantName = $pdTeamsName
                teamsDomains = @($pdDomains)
                graphTenantId = $pdGraphId
                graphAccount = $pdGraphAccount
            }
            Write-Host ("PDIDENTITY_JSON: " + (ConvertTo-Json -InputObject $pdDocument -Depth 4 -Compress))
            Write-Host "SUCCESS: Connection identity retrieved"
        }
        catch {
            Write-Host "ERROR: Failed to read the identity of the connections: $_"
        }
        """;
}

/// <summary>
/// Holds what the operator expects, what the connections are, and which profile made each sign-in.
/// Every change asks it first: with a problem nothing is sent to the tenant. Both heads register
/// one instance.
/// </summary>
/// <remarks>
/// The Microsoft Teams and Microsoft Graph PowerShell modules keep their sign-in in static state:
/// one for the whole process, whatever PowerShell session a command runs in. After a profile
/// switch the sign-in in place is therefore the last one of the process, not the one of the
/// profile. The guard records what each profile signed in to, and a sign-in the profile in use did
/// not make counts as a problem.
/// </remarks>
public sealed class TenantIdentityGuard
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, ProfileSignIns> _signIns = new(StringComparer.Ordinal);
    private TenantExpectation _expectation = TenantExpectation.None;
    private TenantIdentityInfo? _identity;
    private string _profileKey = string.Empty;
    private bool _teamsSignInToRecord;
    private bool _graphSignInToRecord;
    private bool _signedInOnce;
    private bool _unknown;

    /// <summary>The key of the profile in use; empty when the application works without profiles.</summary>
    public string ProfileKey
    {
        get
        {
            lock (_gate)
            {
                return _profileKey;
            }
        }
    }

    /// <summary>What the profile in use signed in to while the application runs.</summary>
    public ProfileSignIns OwnSignIns
    {
        get
        {
            lock (_gate)
            {
                return Own();
            }
        }
    }

    private ProfileSignIns Own() => _signIns.TryGetValue(_profileKey, out var own) ? own : ProfileSignIns.None;

    public TenantExpectation Expectation
    {
        get
        {
            lock (_gate)
            {
                return _expectation;
            }
        }
    }

    /// <summary>The identity that was read last, or null when it was not read since the last sign-in.</summary>
    public TenantIdentityInfo? Identity
    {
        get
        {
            lock (_gate)
            {
                return _identity;
            }
        }
    }

    public IReadOnlyList<HolidayBlocker> Problems
    {
        get
        {
            lock (_gate)
            {
                var problems = new List<HolidayBlocker>();
                if (_unknown)
                {
                    problems.Add(TenantIdentity.UnknownProblem);
                }

                if (_identity is not null)
                {
                    problems.AddRange(TenantIdentity.Check(_identity, _expectation, Own()));
                }

                return problems;
            }
        }
    }

    /// <summary>
    /// Makes a profile the one the sign-ins are counted for, and forgets the identity that was
    /// read: it is read again for this profile. A sign-in of the profile before that was not
    /// read yet is not recorded for it.
    /// </summary>
    public void UseProfile(string? key)
    {
        lock (_gate)
        {
            _profileKey = key ?? string.Empty;
            _identity = null;
            _teamsSignInToRecord = false;
            _graphSignInToRecord = false;
            _unknown = false;
        }
    }

    /// <summary>
    /// Call right after a Microsoft Teams sign-in of the profile in use reported success, before
    /// the identity is read: the tenant the next read shows is recorded as this profile's.
    /// </summary>
    public void AcceptTeamsSignIn()
    {
        lock (_gate)
        {
            _signedInOnce = true;
            _teamsSignInToRecord = true;
        }
    }

    /// <summary>The same for a Microsoft Graph sign-in: tenant and account of the next read are recorded as this profile's.</summary>
    public void AcceptGraphSignIn()
    {
        lock (_gate)
        {
            _signedInOnce = true;
            _graphSignInToRecord = true;
        }
    }

    /// <summary>
    /// Call after a sign-out, or when a sign-in was given up: the process then holds no sign-in to
    /// that service that any profile can count as its own, so every profile signs in again.
    /// </summary>
    public void ForgetSignIns(bool teams = true, bool graph = true)
    {
        lock (_gate)
        {
            foreach (var key in _signIns.Keys.ToList())
            {
                var record = _signIns[key];
                _signIns[key] = new ProfileSignIns(
                    teams ? string.Empty : record.TeamsTenantId,
                    graph ? string.Empty : record.GraphTenantId,
                    graph ? string.Empty : record.GraphAccount);
            }

            _teamsSignInToRecord &= !teams;
            _graphSignInToRecord &= !graph;
            if (teams && graph)
            {
                _unknown = false;
            }
        }
    }

    /// <summary>
    /// Call when the connections could not be read after a profile switch. When a sign-in was made
    /// in this process before, it can still be in place, so nothing is sent until a read works or
    /// both services are signed out.
    /// </summary>
    public void MarkUnknown()
    {
        lock (_gate)
        {
            _unknown = _signedInOnce;
        }
    }

    public void SetExpectation(string? tenant, string? account)
    {
        lock (_gate)
        {
            _expectation = new TenantExpectation(
                string.IsNullOrWhiteSpace(tenant) ? null : tenant.Trim(),
                string.IsNullOrWhiteSpace(account) ? null : account.Trim());
        }
    }

    public void Update(TenantIdentityInfo identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        lock (_gate)
        {
            // A sign-in the profile in use just made: what this read shows is its own.
            var own = Own();
            if (_teamsSignInToRecord && identity.TeamsKnown)
            {
                own = own with { TeamsTenantId = identity.TeamsTenantId.Trim() };
                _teamsSignInToRecord = false;
            }

            if (_graphSignInToRecord && identity.GraphKnown)
            {
                own = own with { GraphTenantId = identity.GraphTenantId.Trim(), GraphAccount = identity.GraphAccount.Trim() };
                _graphSignInToRecord = false;
            }

            _signIns[_profileKey] = own;
            _identity = identity;
            _unknown = false;
        }
    }

    /// <summary>Forgets the identity that was read, after a sign-out. The expectation stays until it is set again.</summary>
    public void ClearIdentity()
    {
        lock (_gate)
        {
            _identity = null;
        }
    }

    /// <summary>Throws when the connections are not what they must be.</summary>
    public void RequireMatch()
    {
        var problems = Problems;
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "Nothing is sent to the tenant: " + string.Join(" ", problems.Select(problem => problem.Message)));
        }
    }
}
