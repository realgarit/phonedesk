namespace PhoneDesk.Operations;

/// <summary>
/// Puts PhoneDesk's bundled PowerShell <c>Modules</c> folder at the front of the process
/// <c>PSModulePath</c> before any command runs. Without this, a command executed before
/// <c>check_modules</c> (such as <c>switch_profile</c>) can auto-load a user-scope
/// <c>Microsoft.Graph.Authentication</c> assembly into the process, causing the later bundled
/// manifest import to fail with "Assembly with same name is already loaded".
/// </summary>
public static class BundledModuleSearchPath
{
    private static readonly string[] CandidateRelativePaths =
    {
        "Modules",
        Path.Combine("win-x64", "Modules"),
        Path.Combine("osx-x64", "Modules"),
        Path.Combine("osx-arm64", "Modules"),
        Path.Combine("linux-x64", "Modules"),
        Path.Combine("..", "Modules"),
        Path.Combine("..", "win-x64", "Modules"),
        Path.Combine("..", "osx-x64", "Modules"),
        Path.Combine("..", "osx-arm64", "Modules"),
        Path.Combine("..", "linux-x64", "Modules")
    };

    /// <summary>
    /// Locates the bundled <c>Modules</c> directory beside the running executable (or one folder up),
    /// using the same search order as the PowerShell setup script.
    /// </summary>
    public static string? FindBundledModulesDirectory(string? baseDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        foreach (var relative in CandidateRelativePaths)
        {
            var candidate = Path.GetFullPath(Path.Combine(root, relative));
            if (Directory.Exists(candidate))
            {
                return Normalize(candidate);
            }
        }

        return null;
    }

    /// <summary>
    /// Returns a <c>PSModulePath</c> value with <paramref name="bundledModulesPath"/> placed first,
    /// removing any later duplicate of the same directory. On first runspace initialization,
    /// PowerShell 7 prepends its default user/shared <c>Modules</c> directories when they are absent
    /// from <c>PSModulePath</c> — which would otherwise push them ahead of the bundle. Including them
    /// after <paramref name="bundledModulesPath"/> keeps the bundle at index 0.
    /// </summary>
    public static string Prepend(string bundledModulesPath, string? currentPsModulePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundledModulesPath);

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var entries = new List<string>();

        void AddIfNew(string path)
        {
            var trimmed = path.Trim();
            if (trimmed.Length == 0)
            {
                return;
            }

            var normalized = Normalize(trimmed);
            if (seen.Add(normalized))
            {
                entries.Add(trimmed);
            }
        }

        var normalizedBundled = Normalize(bundledModulesPath);
        seen.Add(normalizedBundled);
        entries.Add(normalizedBundled);

        if (!string.IsNullOrWhiteSpace(currentPsModulePath))
        {
            foreach (var segment in currentPsModulePath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = segment.Trim();
                if (trimmed.Length == 0 || string.Equals(Normalize(trimmed), normalizedBundled, comparison))
                {
                    continue;
                }

                AddIfNew(trimmed);
            }
        }

        foreach (var defaultDir in DefaultPowerShellModuleDirectories())
        {
            AddIfNew(defaultDir);
        }

        return string.Join(Path.PathSeparator, entries);
    }

    /// <summary>
    /// Finds the bundled <c>Modules</c> folder and moves it to the front of the current process's
    /// <c>PSModulePath</c>. Returns the bundled path when found, or <c>null</c> when running without
    /// bundled modules.
    /// </summary>
    public static string? PrependToProcess(string? baseDirectory = null)
    {
        var bundled = FindBundledModulesDirectory(baseDirectory);
        if (bundled is null)
        {
            return null;
        }

        var updated = Prepend(bundled, Environment.GetEnvironmentVariable("PSModulePath"));
        Environment.SetEnvironmentVariable("PSModulePath", updated, EnvironmentVariableTarget.Process);
        return bundled;
    }

    private static IEnumerable<string> DefaultPowerShellModuleDirectories()
    {
        if (OperatingSystem.IsWindows())
        {
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrWhiteSpace(documents))
            {
                yield return Path.Combine(documents, "PowerShell", "Modules");
            }

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(programFiles))
            {
                yield return Path.Combine(programFiles, "PowerShell", "Modules");
            }

            yield break;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            yield return Path.Combine(home, ".local", "share", "powershell", "Modules");
        }

        yield return "/usr/local/share/powershell/Modules";
    }

    private static string Normalize(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception)
        {
            return Path.TrimEndingDirectorySeparator(path);
        }
    }
}
