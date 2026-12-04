using PhoneDesk.Operations;

namespace PhoneDesk.Mcp;

/// <summary>
/// The state of the migration export of this server. An export takes minutes in a large tenant, and
/// an AI client can give up waiting before it ends: session_status then shows that it is still
/// running, or where the last package was written, or why it failed.
/// </summary>
internal sealed class MigrationExportState
{
    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private DateTimeOffset? _startedUtc;
    private MigrationExportStage? _stage;
    private DateTimeOffset? _endedUtc;
    private string? _folder;
    private string? _error;

    public MigrationExportState(TimeProvider time) => _time = time;

    public async Task<MigrationExportResult> RunAsync(Func<Action<MigrationExportStage>, Task<MigrationExportResult>> export)
    {
        lock (_gate)
        {
            if (_startedUtc is not null && _endedUtc is null)
            {
                throw new InvalidOperationException("A migration export is running already. session_status shows its progress.");
            }

            _startedUtc = _time.GetUtcNow();
            _stage = null;
            _endedUtc = null;
            _folder = null;
            _error = null;
        }

        try
        {
            var result = await export(stage => { lock (_gate) { _stage = stage; } });
            lock (_gate)
            {
                _folder = result.Folder;
                _endedUtc = _time.GetUtcNow();
            }

            return result;
        }
        catch (Exception error)
        {
            lock (_gate)
            {
                _error = error.Message;
                _endedUtc = _time.GetUtcNow();
            }

            throw;
        }
    }

    /// <summary>Null before the first export of this server.</summary>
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
                state = _endedUtc is null ? "running" : _error is null ? "written" : "failed",
                startedAtUtc = _startedUtc,
                stage = _endedUtc is null ? _stage?.ToString() : null,
                endedAtUtc = _endedUtc,
                folder = _folder,
                error = _error
            };
        }
    }
}
