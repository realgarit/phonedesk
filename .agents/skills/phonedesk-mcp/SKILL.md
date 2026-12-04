---
name: phonedesk-mcp
description: Use when working on the PhoneDesk MCP server (src/PhoneDesk.Mcp) or the operation logic it shares with the desktop app (src/PhoneDesk.Application/Operations) — adding or changing a tool, a shared operation, the safety gate, or the server's packaging.
---

# Working on the PhoneDesk MCP server

PhoneDesk has two heads: the Avalonia desktop app and `phonedesk-mcp`, a stdio MCP server for AI
clients. Read `docs/mcp-server.md` for what the server does and how users connect a client.

## Rules

1. **Shared logic goes below the heads.** Anything both heads need (script choice, success test,
   parsing of script output, sequencing) lives in `src/PhoneDesk.Application/Operations`. A
   ViewModel or a tool class only adapts it: the ViewModel adds dialogs and status text, the tool
   adds JSON. Do not copy logic from a ViewModel into a tool.
2. **The frozen surface stays frozen.** The server calls the same ScriptBuilders and auth
   services as the app. Do not change their output for the server. If a tool needs different
   script text, stop and ask.
3. **Every tenant change goes through `ChangeGate.PlanOrApplyAsync`.** Never call the command
   runner directly from a changing tool. The gate gives the plan step, the backup and the
   single-use plan ID.
4. **Every delete goes through `CreatedObjectGuard.RequireDeletableAsync`,** and every create
   reports to `CreatedObjectGuard.Claim`. The delete scripts match by name and take the first
   match; the guard is what makes that safe.
5. **Nothing writes to standard output.** It carries the protocol. Use `ILoggingService` or
   `ILogger`; both go to standard error.
6. **Tools return JSON text built with `McpJson`.** Expected failures return
   `{ "success": false, "error": "..." }`; they do not throw.
7. **A tool that reads or writes a file** takes the path from an AI client. Read only through
   `McpFiles.ReadJsonFile`; write only inside `McpEnvironment` folders.
8. **A sign-in belongs to the profile that made it.** The Teams and Graph modules keep one
   sign-in for the whole process, whatever PowerShell session a command runs in. Code that
   connects calls `TenantIdentityGuard.AcceptTeamsSignIn` or `AcceptGraphSignIn` before it reads
   the identity; code that signs out or gives up a sign-in calls `ForgetSignIns`. Never set a
   connection from an identity read alone: a profile is taken into use only through
   `ProfileSession.UseAsync`, in both heads.

9. **A migration package is complete or it does not exist.** `MigrationExport` stops and removes
   its folder when a read fails, warns, returns no data or comes from another tenant than the
   others. A setting that Microsoft Teams returns is exported or named in
   `MigrationExportCoverageTests.NotExported` with the reason; that test reads the property lists
   from the bundled Teams module, so it also fails when a module update brings a new setting.
   What a person must decide becomes an open point (`MigrationPackage.FindOpenPoints`), not a
   silent default.

## Adding a tool

1. Put the operation in `Application/Operations` if the desktop app has or will have it too.
2. Add the method to a class in `src/PhoneDesk.Mcp/Tools` with `[McpServerTool]` and a
   `[Description]` on the method and on every parameter. Names are `snake_case`.
3. Set the hints: `ReadOnly = true` for reads; `Destructive = true` only for `delete_*` tools.
   `ReadOnly = true` is also the list of a read-only server (`PHONEDESK_MCP_READ_ONLY`,
   `McpToolCatalog`): give it only to a tool that changes no tenant, no configuration and no
   profile. A new read script must pass `ReadOnlyScriptCheck`; add it to
   `ReadOnlyScriptCheckTests.ReadScripts`. A new changing script goes to `ChangeScripts` there.
4. Describe the two-call plan flow in the description of a changing tool (reuse `ChangeNote`).
5. Add a test in `PhoneDesk.IntegrationTests/Mcp/McpToolTests.cs` using `McpTestHost`.
6. Add the tool to the table in `docs/mcp-server.md` and, when it must exist in every release,
   to `EXPECTED_TOOLS` in `scripts/smoke-test-mcp-server.py`.

## Checks before a pull request

```powershell
dotnet build PhoneDesk.slnx -c Release
dotnet test PhoneDesk.Tests/PhoneDesk.Tests.csproj -c Release --no-build
dotnet test PhoneDesk.IntegrationTests/PhoneDesk.IntegrationTests.csproj -c Release --no-build
```

A change in `Application/Operations` also changes the desktop app: run the whole unit test
project, not only the MCP tests.

## Packaging

The server is published into the app's folder (`scripts/publish-mcp-server.sh`) and shares the
runtime, the PowerShell SDK and the bundled modules. The script fails when a shared file
differs, so a package bump in `src/PhoneDesk.Mcp` can break packaging: keep
`Microsoft.Extensions.Hosting` on 10.0.x and `Microsoft.Extensions.DependencyInjection` on the
app's version.

## Testing against a real tenant

The sign-in is a global administrator on a live tenant. Take a backup first (`backup_tenant`),
create only clearly named test objects, and delete only those. Deleted users and groups stay
restorable in Microsoft Entra for 30 days.
