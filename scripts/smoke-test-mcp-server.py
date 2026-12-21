#!/usr/bin/env python3
"""Starts the published MCP server and checks that it answers over stdio.

Usage: smoke-test-mcp-server.py <publish dir>

The test needs no tenant and no sign-in: it runs the protocol handshake, lists the tools, and
calls two tools that work offline. It fails when the server does not start, writes anything
except protocol messages to stdout, or lists fewer tools than expected. It then starts the
server a second time in read-only mode (PHONEDESK_MCP_READ_ONLY) and fails when that server
lists a tool that changes.
"""
import json
import os
import subprocess
import sys
import tempfile

EXPECTED_TOOLS = {
    "session_status", "check_modules", "connect_teams", "connect_graph", "disconnect",
    "configuration_get", "configuration_update", "tenant_overview", "run_health_check",
    "backup_tenant", "compare_with_backup", "guided_setup_status", "guided_setup_run_step",
    "create_call_queue", "create_auto_attendant", "delete_call_queue", "bulk_setup", "bulk_setup_preview", "list_profiles", "save_profile", "switch_profile", "remove_profile", "get_call_queue_settings", "get_auto_attendant_settings", "edit_call_queue", "edit_auto_attendant", "export_tenant_report", "list_setup_runs", "guided_setup_resume", "rollback_setup_run", "public_holidays", "public_holidays_apply", "import_holiday_calendar", "audit_history",
    "list_holiday_schedules", "holiday_call_handling", "copy_holiday_call_handling",
    "backup_holiday_call_handling", "list_audio_files",
    "tenant_identity", "restart_sign_in", "compare_holiday_list", "holiday_change_table",
    "list_phone_numbers", "set_phone_number_assignment", "remove_phone_number_assignment",
    "edit_holiday_schedule_dates", "replace_holiday_greeting", "retire_holiday_schedules", "rollout_holiday_call_handling",
    "export_migration_package", "import_migration_package",
    "list_group_members", "change_group_members",
    "list_caller_id_policies", "caller_id_effective_policy", "assign_caller_id_policy",
}

# What a read-only server must offer, and what it must never offer.
READ_ONLY_TOOLS = {
    "session_status", "check_modules", "connect_teams", "connect_graph", "disconnect", "restart_sign_in",
    "tenant_overview", "tenant_identity", "run_health_check", "backup_tenant", "export_tenant_report",
    "list_holiday_schedules", "holiday_call_handling", "list_phone_numbers", "list_audio_files",
    "get_call_queue_settings", "get_auto_attendant_settings", "export_migration_package",
    "list_group_members", "list_caller_id_policies", "caller_id_effective_policy",
}
CHANGING_TOOLS = {
    "configuration_update", "guided_setup_run_step", "create_call_queue", "create_auto_attendant",
    "delete_call_queue", "bulk_setup", "save_profile", "switch_profile", "remove_profile",
    "edit_call_queue", "edit_auto_attendant", "rollback_setup_run", "copy_holiday_call_handling",
    "set_phone_number_assignment", "remove_phone_number_assignment", "edit_holiday_schedule_dates",
    "replace_holiday_greeting", "retire_holiday_schedules", "rollout_holiday_call_handling",
    "import_migration_package", "change_group_members", "assign_caller_id_policy",
}


def main() -> int:
    publish_dir = sys.argv[1]
    executable = next(
        (path for path in (os.path.join(publish_dir, name) for name in ("phonedesk-mcp.exe", "phonedesk-mcp"))
         if os.path.isfile(path)),
        None)
    if executable is None:
        print(f"No MCP server executable in {publish_dir}", file=sys.stderr)
        return 1

    # Both modes run, so a failure of the first does not hide the second.
    results = [run(executable, read_only=False), run(executable, read_only=True)]
    return max(results)


def run(executable: str, read_only: bool) -> int:
    environment = dict(os.environ, PHONEDESK_MCP_DATA_DIR=tempfile.mkdtemp(prefix="phonedesk-mcp-smoke-"))
    environment.pop("PHONEDESK_MCP_READ_ONLY", None)
    if read_only:
        environment["PHONEDESK_MCP_READ_ONLY"] = "1"
    server = subprocess.Popen(
        [os.path.abspath(executable)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
        env=environment)

    def send(message):
        server.stdin.write((json.dumps(message) + "\n").encode())
        server.stdin.flush()

    def read(expected_id):
        while True:
            line = server.stdout.readline()
            if not line:
                raise RuntimeError("The server closed stdout before it answered.")
            try:
                message = json.loads(line)
            except json.JSONDecodeError:
                raise RuntimeError(f"Non-protocol output on stdout: {line[:200]!r}")
            if message.get("id") == expected_id:
                return message

    def call(request_id, tool):
        send({"jsonrpc": "2.0", "id": request_id, "method": "tools/call", "params": {"name": tool, "arguments": {}}})
        response = read(request_id)
        if "result" not in response:
            raise RuntimeError(f"{tool} returned an error: {response.get('error')}")
        result = response["result"]
        return json.loads("".join(item.get("text", "") for item in result["content"]))

    try:
        send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {
            "protocolVersion": "2025-06-18", "capabilities": {},
            "clientInfo": {"name": "phonedesk-smoke-test", "version": "1"}}})
        initialize = read(1)["result"]
        send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        send({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
        tools = {tool["name"] for tool in read(2)["result"]["tools"]}

        missing = (READ_ONLY_TOOLS if read_only else EXPECTED_TOOLS) - tools
        if missing:
            raise RuntimeError(f"Tools missing from the server: {sorted(missing)}")
        if read_only and tools & CHANGING_TOOLS:
            raise RuntimeError(f"A read-only server lists tools that change: {sorted(tools & CHANGING_TOOLS)}")

        status = call(3, "session_status")
        if status.get("teamsConnected") is not False:
            raise RuntimeError(f"Unexpected session status: {status}")
        if status.get("mode") != ("readOnly" if read_only else "readWrite"):
            raise RuntimeError(f"Unexpected mode in the session status: {status.get('mode')}")
        # A read-only server does not offer the configuration tools.
        if not read_only:
            configuration = call(4, "configuration_get")
            if configuration["document"]["kind"] != "phonedesk.configuration":
                raise RuntimeError("configuration_get did not return a configuration document.")

        print(f"MCP server {initialize['serverInfo']['name']} {initialize['serverInfo']['version']}"
              f"{' (read-only)' if read_only else ''}: {len(tools)} tools, handshake and offline calls OK.")
        return 0
    except Exception as error:  # the smoke test reports any failure as a failed step
        print(f"MCP server smoke test failed: {error}", file=sys.stderr)
        return 1
    finally:
        try:
            server.stdin.close()
            server.wait(timeout=30)
        except Exception:
            server.kill()


if __name__ == "__main__":
    sys.exit(main())
