using System.Management.Automation.Language;

namespace PhoneDesk.Services;

/// <summary>
/// Decides whether a script may run in a process that only reads a tenant. The script is parsed
/// with the PowerShell parser and passes only when every command in it is on a list of commands
/// that read: deny by default.
///
/// It is a guard against PhoneDesk's own scripts in the wrong process: a script that creates,
/// changes or deletes a tenant object never runs there. It is not a sandbox against a hostile
/// script: .NET method calls are not judged, and a command that only reads the tenant can still
/// write a local file.
/// </summary>
public static class ReadOnlyScriptCheck
{
    /// <summary>The commands a read-only process may run beside every <c>Get-</c> command.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        // The two sign-ins and their ends.
        "Connect-MicrosoftTeams", "Connect-MgGraph", "Disconnect-MicrosoftTeams", "Disconnect-MgGraph",

        // Downloads from the tenant.
        "Export-CsOnlineAudioFile", "Export-CsAutoAttendantHolidays",

        // Local helpers: they work on values of the session, not on the tenant.
        "Import-Module", "Join-Path", "Split-Path", "Test-Path", "Resolve-Path",
        "Out-Null", "Out-String", "Select-Object", "Sort-Object", "Where-Object", "ForEach-Object",
        "Group-Object", "Measure-Object", "Compare-Object", "New-Object", "Add-Member",
        "ConvertTo-Json", "ConvertFrom-Json", "ConvertTo-SecureString",
        "Write-Host", "Write-Output", "Write-Warning", "Write-Error", "Write-Verbose", "Write-Progress",
        "Set-ExecutionPolicy", "Set-Variable", "Remove-Variable", "Set-StrictMode",
        "Start-Sleep", "New-TimeSpan",

        // The aliases of the helpers above.
        "%", "?", "select", "where", "foreach", "sort"
    };

    /// <summary>Types that turn text into a script, which then cannot be checked.</summary>
    private static readonly string[] ForbiddenTypes =
    {
        "scriptblock", "System.Management.Automation.ScriptBlock",
        "powershell", "System.Management.Automation.PowerShell",
        "runspacefactory", "System.Management.Automation.Runspaces.RunspaceFactory"
    };

    private static readonly string[] ForbiddenMembers = { "InvokeScript", "NewScriptBlock" };

    /// <summary>Null when the script only reads; otherwise the reason why it is refused.</summary>
    public static string? FindRefusal(string? script)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            return null;
        }

        var ast = Parser.ParseInput(script, out _, out var errors);
        if (errors.Length > 0)
        {
            return $"the script cannot be read (line {errors[0].Extent.StartLineNumber}: {errors[0].Message}).";
        }

        // An alias wins over a function, and a function can hide a command: a name then proves nothing.
        if (ast.Find(node => node is FunctionDefinitionAst, searchNestedScriptBlocks: true) is FunctionDefinitionAst function)
        {
            return $"it defines the function '{function.Name}'.";
        }

        var filters = FilterTexts(ast);
        foreach (var node in ast.FindAll(_ => true, searchNestedScriptBlocks: true))
        {
            if (IsInside(node, filters))
            {
                continue;
            }

            var reason = node switch
            {
                CommandAst command => CheckCommand(ast, command),
                TypeExpressionAst type when IsForbiddenType(type.TypeName) => $"it uses the type [{type.TypeName.FullName}], which runs text as a script.",
                ConvertExpressionAst convert when IsForbiddenType(convert.Type.TypeName) => $"it uses the type [{convert.Type.TypeName.FullName}], which runs text as a script.",
                MemberExpressionAst { Member: StringConstantExpressionAst member } when IsForbiddenMember(member.Value) => $"it calls '{member.Value}', which runs text as a script.",
                MemberExpressionAst { Member: not StringConstantExpressionAst } and InvokeMemberExpressionAst => "it calls a method whose name is not written in the script.",
                _ => null
            };
            if (reason is not null)
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>
    /// The blocks given to the <c>-Filter</c> parameter of a <c>Get-</c> command, as in
    /// <c>Get-CsOnlineUser -Filter {EnterpriseVoiceEnabled -eq $true}</c>. Such a block is the filter
    /// text of that command and is sent as text; its words are property names, not commands.
    /// </summary>
    private static HashSet<Ast> FilterTexts(Ast script)
    {
        var filters = new HashSet<Ast>();
        foreach (var command in script.FindAll(node => node is CommandAst, searchNestedScriptBlocks: true).Cast<CommandAst>())
        {
            var name = command.GetCommandName();
            if (name is null || !name[(name.LastIndexOf('\\') + 1)..].StartsWith("Get-", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            for (var index = 1; index < command.CommandElements.Count; index++)
            {
                if (command.CommandElements[index] is not CommandParameterAst parameter ||
                    !string.Equals(parameter.ParameterName, "Filter", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = parameter.Argument ?? (index + 1 < command.CommandElements.Count ? command.CommandElements[index + 1] : null);
                if (value is ScriptBlockExpressionAst block)
                {
                    filters.Add(block);
                }
            }
        }

        return filters;
    }

    private static bool IsInside(Ast node, HashSet<Ast> blocks)
    {
        if (blocks.Count == 0)
        {
            return false;
        }

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (blocks.Contains(parent))
            {
                return true;
            }
        }

        return false;
    }

    private static string? CheckCommand(Ast script, CommandAst command)
    {
        if (command.InvocationOperator == TokenKind.Dot)
        {
            return "it runs a script file or a script block in the current scope (dot operator).";
        }

        var name = command.GetCommandName();
        if (name is not null)
        {
            // "Module\Command" names the command of one module.
            var plain = name[(name.LastIndexOf('\\') + 1)..];
            return IsAllowed(plain) ? null : $"it runs '{name}', which is not on the list of commands that only read.";
        }

        return command.CommandElements[0] switch
        {
            // The commands inside the block are checked like all others.
            ScriptBlockExpressionAst => null,
            VariableExpressionAst variable when HoldsOnlyCheckedCommands(script, variable) => null,
            VariableExpressionAst variable => $"it runs the command in ${variable.VariablePath.UserPath}, which the script does not name.",
            _ => "it runs a command whose name is not written in the script."
        };
    }

    private static bool IsAllowed(string name)
        => name.StartsWith("Get-", StringComparison.OrdinalIgnoreCase) || Allowed.Contains(name);

    /// <summary>
    /// True when the script shows what the variable runs: every assignment to it is a script block
    /// written in the script (its commands are checked like all others), or
    /// <c>&lt;expression&gt;.ExportedCommands['&lt;constant&gt;']</c> with a command that is on the list,
    /// which is how the sign-in script takes Connect-MicrosoftTeams from the bundled module.
    /// There must be at least one assignment, and no other way the variable gets a value.
    /// </summary>
    private static bool HoldsOnlyCheckedCommands(Ast script, VariableExpressionAst variable)
    {
        var name = variable.VariablePath.UserPath;
        var assignments = script
            .FindAll(node => node is AssignmentStatementAst, searchNestedScriptBlocks: true)
            .Cast<AssignmentStatementAst>()
            .Where(assignment => Targets(assignment.Left).Any(target => string.Equals(target, name, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        // A variable can also get its value from a loop, a parameter or a cmdlet such as Set-Variable.
        var setElsewhere = script
            .FindAll(node => node is ForEachStatementAst or ParameterAst, searchNestedScriptBlocks: true)
            .Any(node => string.Equals(
                (node as ForEachStatementAst)?.Variable.VariablePath.UserPath ?? (node as ParameterAst)?.Name.VariablePath.UserPath,
                name,
                StringComparison.OrdinalIgnoreCase));
        return assignments.Count > 0 && !setElsewhere && assignments.All(assignment => IsScriptBlock(assignment) || IsAllowedExportedCommand(assignment));
    }

    private static IEnumerable<string> Targets(ExpressionAst left)
        => left.FindAll(node => node is VariableExpressionAst, searchNestedScriptBlocks: false)
            .Cast<VariableExpressionAst>()
            .Select(target => target.VariablePath.UserPath);

    private static bool IsScriptBlock(AssignmentStatementAst assignment)
        => assignment is
        {
            Operator: TokenKind.Equals,
            Left: VariableExpressionAst,
            Right: CommandExpressionAst { Expression: ScriptBlockExpressionAst }
        };

    private static bool IsAllowedExportedCommand(AssignmentStatementAst assignment)
        => assignment.Operator == TokenKind.Equals &&
           assignment.Left is VariableExpressionAst &&
           assignment.Right is CommandExpressionAst
           {
               Expression: IndexExpressionAst
               {
                   Target: MemberExpressionAst { Member: StringConstantExpressionAst { Value: var member } } and not InvokeMemberExpressionAst,
                   Index: StringConstantExpressionAst { Value: var command }
               }
           } &&
           string.Equals(member, "ExportedCommands", StringComparison.OrdinalIgnoreCase) &&
           IsAllowed(command);

    private static bool IsForbiddenType(ITypeName type)
        => ForbiddenTypes.Contains(type.FullName, StringComparer.OrdinalIgnoreCase);

    private static bool IsForbiddenMember(string member)
        => ForbiddenMembers.Contains(member, StringComparer.OrdinalIgnoreCase);
}
