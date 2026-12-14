param(
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath
)

$ErrorActionPreference = 'Stop'

function Invoke-Installer {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$LogFile,
        [int]$TimeoutSeconds = 120
    )

    $proc = Start-Process -FilePath $FilePath -ArgumentList ($Arguments + "/LOG=`"$LogFile`"") -PassThru
    if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
        try { $proc.Kill() } catch { }
        if (Test-Path -LiteralPath $LogFile) {
            Write-Host "=== Installer log (timed out) ==="
            Get-Content -LiteralPath $LogFile -Tail 60
        }
        throw "Installer timed out after ${TimeoutSeconds}s."
    }

    if ($proc.ExitCode -ne 0) {
        if (Test-Path -LiteralPath $LogFile) {
            Write-Host "=== Installer log (exit $($proc.ExitCode)) ==="
            Get-Content -LiteralPath $LogFile -Tail 60
        }
        throw "Installer exited with code $($proc.ExitCode)."
    }
}

$setupExe = (Resolve-Path -LiteralPath $InstallerPath).Path
$smokeDir = Join-Path ([System.IO.Path]::GetTempPath()) ("phonedesk-installer-smoke-" + [guid]::NewGuid().ToString('N'))
$firstLog = "$smokeDir-install.log"
$upgradeLog = "$smokeDir-upgrade.log"
$mcpProc = $null

try {
    Invoke-Installer -FilePath $setupExe -Arguments @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/DIR=`"$smokeDir`"") -LogFile $firstLog

    $mcpExe = Join-Path $smokeDir 'phonedesk-mcp.exe'
    if (-not (Test-Path -LiteralPath $mcpExe)) {
        throw "Expected $mcpExe after initial install."
    }

    # Keep stdin open so phonedesk-mcp.exe stays running and holds DLL locks in {app} (#339).
    $psi = [System.Diagnostics.ProcessStartInfo]::new($mcpExe)
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $mcpProc = [System.Diagnostics.Process]::Start($psi)
    Start-Sleep -Seconds 2
    if ($mcpProc.HasExited) {
        throw "phonedesk-mcp.exe exited unexpectedly before upgrade smoke test."
    }

    Invoke-Installer -FilePath $setupExe -Arguments @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/FORCECLOSEAPPLICATIONS", "/DIR=`"$smokeDir`"") -LogFile $upgradeLog

    if (-not $mcpProc.WaitForExit(5000)) {
        throw "Running phonedesk-mcp.exe in {app} was not stopped during upgrade."
    }

    if (Test-Path -LiteralPath $upgradeLog) {
        $matches = Select-String -LiteralPath $upgradeLog -Pattern "Stopping process locking install directory|DeleteFile failed"
        foreach ($m in $matches) {
            Write-Host $m.Line
        }
        if ($matches | Where-Object { $_.Line -like '*DeleteFile failed*' }) {
            throw "Installer log recorded a DeleteFile failure during upgrade."
        }
    }

    Write-Host "Windows installer upgrade smoke passed: stopped locking phonedesk-mcp.exe (PID $($mcpProc.Id)) and replaced files cleanly."
}
finally {
    if ($mcpProc -and -not $mcpProc.HasExited) {
        try { $mcpProc.Kill() } catch { }
    }
    if (Test-Path -LiteralPath $smokeDir) {
        $unins = Join-Path $smokeDir 'unins000.exe'
        if (Test-Path -LiteralPath $unins) {
            Start-Process -FilePath $unins -ArgumentList "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART" -Wait | Out-Null
        }
        Remove-Item -LiteralPath $smokeDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $firstLog, $upgradeLog -Force -ErrorAction SilentlyContinue
}
