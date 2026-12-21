namespace PhoneDesk.Mcp;

internal static class ServerInstructions
{
    /// <summary>Sent to the AI client at connect time: how to use the tools in the right order and safely.</summary>
    public const string Text = """
        PhoneDesk manages Microsoft Teams Phone for one tenant: auto attendants, call queues, resource accounts, agent groups, holiday schedules and their licenses and phone numbers.

        Order of work:
        1. session_status. If not connected: check_modules, then connect_teams, then connect_graph. Each sign-in opens a browser window on the user's computer; tell the user before you call it. A connect call returns after about 45 seconds; when it reports waitingForSignIn, ask the user to finish in the browser and call it again. Both sign-ins must use the same organization. When the user works for several customers, ask which organization is meant and pass it as expectedTenant; the server then reads who the connections are and sends nothing when it is another organization. When connect_graph keeps reporting waitingForSignIn after the user closed the browser window, call restart_sign_in with 'graph' and connect again.
        2. To look at a tenant: tenant_overview, the list_* tools, tenant_details, run_health_check. These only read.
        3. To build a phone system: fill the configuration (configuration_get, configuration_update; configuration_options lists the values that take a fixed text, such as actions and greeting types), then run the Guided Setup steps 1 to 8 in order (guided_setup_status, guided_setup_run_step). Single operations are available as separate tools.
        4. For the holidays of a new year in a tenant that has holidays already: list_holiday_schedules and holiday_call_handling show what callers get on each schedule, per auto attendant. Create the new schedule, then copy_holiday_call_handling attaches it to each auto attendant with last year's call handling; the new call flow and its menu are named after the new schedule. Report its verification to the user for every auto attendant. rename_holiday_schedule gives a schedule, its call flows and their menus another name; do not use PowerShell for that.
        5. Agent groups and caller ID: list_group_members and change_group_members read and change the members of a group; list_caller_id_policies, caller_id_effective_policy and assign_caller_id_policy read caller ID policies, say which one a user gets, and give one to a user or a group. Do not use PowerShell for these.
        6. To move a phone system from another tenant: the package comes from export_migration_package on a read-only server of the source tenant. import_migration_package without planId shows what it creates, reuses and what blocks it; ask the user for namePrefix or domainMap when something is blocked, never invent them. With the planId it creates it. Report every open point: users are never created and phone numbers are never copied.

        Changes:
        - Every tool that changes the tenant works in two calls. The first call (no planId) returns the exact script and a planId and changes nothing. Show the user what will happen and get their agreement. The second call, with the same arguments and the planId, runs it.
        - Before the first change of a session the server writes a full backup snapshot of the tenant's phone system to this computer. Report the backup file to the user. The snapshot is a record for comparison (compare_with_backup) and manual restore; it is not an automatic restore.
        - Delete tools accept only objects this server created (created_objects). The one exception is retire_holiday_schedules: it deletes holiday schedules that exist, by ID, after it showed every link that comes off; use it only for the schedules the user named. Do not look for another way to delete an object the server refuses.
        - Never invent names, phone numbers, domains or license IDs. Ask the user.

        The configuration is local to this computer and is kept between sessions. Sign-ins are not kept: each new session signs in again.
        """;

    /// <summary>Sent by a read-only server: it reads one tenant, the source of a migration, and changes nothing.</summary>
    public const string ReadOnlyText = """
        This PhoneDesk server is READ-ONLY. It reads Microsoft Teams Phone of one tenant: auto attendants, call queues, resource accounts, agent groups, holiday schedules, phone numbers. It cannot change a tenant: it has no tool that creates, changes or deletes, and it refuses every script that could. Use it for the tenant that must stay as it is, for example the source tenant of a migration. A second PhoneDesk server that is not read-only works for the tenant that is changed; the two servers are two processes with two separate sign-ins.

        Order of work:
        1. session_status shows mode "readOnly". If not connected: check_modules, then connect_teams, then connect_graph. Each sign-in opens a browser window on the user's computer; tell the user before you call it. A connect call returns after about 45 seconds; when it reports waitingForSignIn, ask the user to finish in the browser and call it again. Ask the user which organization this server is for and pass it as expectedTenant: the server then reads who the connections are and reads nothing when it is another organization. Both sign-ins must use the same organization.
        2. To look at the tenant: tenant_overview, the list_* tools, tenant_details, holiday_call_handling, list_phone_numbers, run_health_check.
        3. To keep what was read: backup_tenant writes a snapshot file, export_tenant_report a readable report. Both are written to this computer, in the folder of this server.
        4. For a migration to another tenant: export_migration_package writes the whole phone system with its audio files as a package folder. Tell the user where the folder is and report every open point: these are the things a person must decide. The package holds customer data.

        Say in every answer which tenant the values come from (tenant_identity). Do not use a value read here as if it were of another tenant. When the user asks for a change, say that this server is read-only and name the server that changes.
        """;

    public static string For(PhoneDesk.Operations.TenantAccessMode mode) => mode.ReadOnly ? ReadOnlyText : Text;
}
