using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using PhoneDesk.Operations;

namespace PhoneDesk.Mcp;

/// <summary>
/// The tools the server offers. A read-only server offers the tools that are marked as reading
/// and the four sign-in tools, and no other: a tool that changes a tenant, the configuration or a
/// profile is not listed there, so an AI client cannot call it.
/// </summary>
internal static class McpToolCatalog
{
    /// <summary>
    /// The tools a read-only server needs although they are not marked as reading: they start
    /// and end the sign-ins and change nothing in a tenant.
    /// </summary>
    public static readonly IReadOnlyList<string> SignInTools = new[] { "connect_teams", "connect_graph", "disconnect", "restart_sign_in" };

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
            ? All().Where(item => item.Tool.ReadOnly || SignInTools.Contains(item.Tool.Name, StringComparer.Ordinal)).ToList()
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
