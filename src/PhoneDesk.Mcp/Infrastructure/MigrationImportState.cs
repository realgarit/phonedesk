using PhoneDesk.Operations;

namespace PhoneDesk.Mcp;

/// <summary>
/// The state of the migration import of this server. A run can take minutes, and an AI client can
/// give up waiting before it ends. The run goes on, and session_status shows that it is running,
/// what it created, and whether it reached its end.
/// </summary>
internal sealed class MigrationImportState
{
    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private DateTimeOffset? _startedUtc;
    private DateTimeOffset? _endedUtc;
    private string? _target;
    private string? _journal;
    private MigrationImportOutcome? _outcome;
    private string? _error;

    public MigrationImportState(TimeProvider time) => _time = time;

    /// <exception cref="InvalidOperationException">An import is running.</exception>
    public void Start(MigrationImportPlan plan)
    {
        lock (_gate)
        {
            if (_startedUtc is not null && _endedUtc is null)
            {
                throw new InvalidOperationException("A migration import is running already. session_status shows when it ends.");
            }

            _startedUtc = _time.GetUtcNow();
            _endedUtc = null;
            _target = plan.TargetTenantId;
            _journal = Path.Combine(plan.PackageFolder, MigrationImportJournal.FileName(plan.TargetTenantId));
            _outcome = null;
            _error = null;
        }
    }

    public void End(MigrationImportOutcome? outcome, string? error)
    {
        lock (_gate)
        {
            _outcome = outcome;
            _error = error;
            _endedUtc = _time.GetUtcNow();
        }
    }

    /// <summary>Null before the first import of this server.</summary>
    public object? Describe()
    {
        lock (_gate)
        {
            if (_startedUtc is null)
            {
                return null;
            }

            return new
            {
                state = _endedUtc is null ? "running" : _outcome is null ? "failed" : _outcome.Succeeded ? "complete" : _outcome.OnlyErrorsAfterCreate ? "completeCheckInTeams" : "incomplete",
                startedAtUtc = _startedUtc,
                endedAtUtc = _endedUtc,
                targetTenant = _target,
                journal = _journal,
                created = _outcome?.Created.Count,
                failed = _outcome?.Failed.Count,
                skipped = _outcome?.Skipped.Count,
                reachedEnd = _outcome?.Completed,
                error = _error
            };
        }
    }
}
