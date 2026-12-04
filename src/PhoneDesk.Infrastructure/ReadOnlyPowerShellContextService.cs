using PhoneDesk.Operations;
using PhoneDesk.Services.Interfaces;

namespace PhoneDesk.Services;

/// <summary>
/// The PowerShell host of a process that only reads a tenant. Every script passes
/// <see cref="ReadOnlyScriptCheck"/> before it reaches the real host; a script that could change
/// the tenant is not run, and its result is a failure that names the reason. Both heads send all
/// their scripts through <see cref="IPowerShellContextService"/>, so this one place covers every
/// page and every tool.
/// </summary>
public sealed class ReadOnlyPowerShellContextService : IPowerShellContextService
{
    private readonly IPowerShellContextService _inner;
    private readonly ILoggingService? _log;

    public ReadOnlyPowerShellContextService(IPowerShellContextService inner, ILoggingService? log = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _log = log;
    }

    public async Task<string> ExecuteCommandAsync(string command, CancellationToken cancellationToken = default)
        => (await ExecuteCommandWithDetailsAsync(command, null, null, cancellationToken)).Output;

    public async Task<string> ExecuteCommandAsync(string command, Dictionary<string, string>? environmentVariables, CancellationToken cancellationToken = default)
        => (await ExecuteCommandWithDetailsAsync(command, environmentVariables, null, cancellationToken)).Output;

    public Task<PowerShellExecutionResult> ExecuteCommandWithDetailsAsync(
        string command,
        Dictionary<string, string>? environmentVariables,
        IProgress<PowerShellProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (ReadOnlyScriptCheck.FindRefusal(command) is not { } reason)
        {
            return _inner.ExecuteCommandWithDetailsAsync(command, environmentVariables, progress, cancellationToken);
        }

        _log?.Log("A script was refused in read-only mode: " + reason, LogLevel.Warning);
        var message = TenantAccessMode.Refused(reason);
        return Task.FromResult(new PowerShellExecutionResult
        {
            Output = message,
            HadErrors = true,
            Errors = new List<PowerShellErrorInfo>
            {
                new()
                {
                    ExceptionType = nameof(InvalidOperationException),
                    Message = message,
                    FailingCommand = string.Empty,
                    CategoryInfo = string.Empty,
                    RawText = message
                }
            }
        });
    }

    public Task<bool> IsConnectedAsync(string service, CancellationToken cancellationToken = default)
        => _inner.IsConnectedAsync(service, cancellationToken);

    public Task<string> GetConnectionStatusAsync(CancellationToken cancellationToken = default)
        => _inner.GetConnectionStatusAsync(cancellationToken);

    public string SessionKey => _inner.SessionKey;

    public void UseSession(string key) => _inner.UseSession(key);

    public bool AbandonSession() => _inner.AbandonSession();

    public void CloseSession(string key) => _inner.CloseSession(key);

    public void Dispose() => _inner.Dispose();
}
