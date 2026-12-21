using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp;

/// <summary>
/// The tools the server offers. A read-only server offers the tools that read its tenant, the
/// migration export and the four sign-in tools, and no other: a tool that changes a tenant, the
/// configuration or a profile is not listed there, so an AI client cannot call it. A new tool is
/// not offered there until it is named in <see cref="ReadOnlyServerTools"/>.
/// </summary>
internal static class McpToolCatalog
{
    /// <summary>
    /// The tools a read-only server needs although they are not marked as reading: they start
    /// and end the sign-ins and change nothing in a tenant.
    /// </summary>
    public static readonly IReadOnlyList<string> SignInTools = new[] { "connect_teams", "connect_graph", "disconnect", "restart_sign_in" };

    /// <summary>
    /// The reading tools of a read-only server: they read its tenant or its own files. Setup
    /// previews, templates, the configuration, profiles and holiday catalogs belong to the server
    /// that changes. Each tool named here must be marked as reading.
    /// </summary>
    public static readonly IReadOnlyList<string> ReadOnlyServerTools = new[]
    {
        "audit_history",
        "backup_holiday_call_handling",
        "backup_tenant",
        "caller_id_effective_policy",
        "check_modules",
        "compare_holiday_list",
        "compare_with_backup",
        "export_migration_package",
        "export_tenant_report",
        "get_auto_attendant_settings",
        "get_call_queue_settings",
        "holiday_call_handling",
        "list_audio_files",
        "list_auto_attendants",
        "list_backups",
        "list_call_queues",
        "list_caller_id_policies",
        "list_group_members",
        "list_holiday_schedules",
        "list_phone_numbers",
        "list_resource_accounts",
        "run_health_check",
        "session_status",
        "tenant_details",
        "tenant_identity",
        "tenant_overview",
        "verify_auto_attendant"
    };

    /// <summary>Every tool method of the server with its attribute.</summary>
    public static IReadOnlyList<(MethodInfo Method, McpServerToolAttribute Tool)> All()
        => typeof(McpToolCatalog).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Select(method => (Method: method, Tool: method.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(item => item.Tool is not null)
            .Select(item => (item.Method, item.Tool!))
            .OrderBy(item => item.Item2.Name, StringComparer.Ordinal)
            .ToList();

    /// <summary>The tools a server in this mode offers.</summary>
    public static IReadOnlyList<(MethodInfo Method, McpServerToolAttribute Tool)> For(TenantAccessMode mode)
        => mode.ReadOnly
            ? All().Where(item => (item.Tool.ReadOnly && ReadOnlyServerTools.Contains(item.Tool.Name, StringComparer.Ordinal)) ||
                                  SignInTools.Contains(item.Tool.Name, StringComparer.Ordinal)).ToList()
            : All();

    /// <summary>Registers the tools of the mode. Each call of a tool gets its own instance of the tool class, with the services of the server.</summary>
    public static IMcpServerBuilder WithPhoneDeskTools(this IMcpServerBuilder builder, TenantAccessMode mode)
    {
        foreach (var (method, _) in For(mode))
        {
            builder.Services.AddSingleton(services => method.IsStatic
                ? McpServerTool.Create(method, target: null, new McpServerToolCreateOptions { Services = services })
                : McpServerTool.Create(
                    method,
                    request => ActivatorUtilities.CreateInstance(request.Services ?? services, method.DeclaringType!),
                    new McpServerToolCreateOptions { Services = services }));
        }

        return builder;
    }
}
