# PhoneDesk MCP server

PhoneDesk has two heads over the same code:

- **PhoneDesk Desktop** is the app with a window, for people.
- **PhoneDesk MCP** (`phonedesk-mcp`) is a local server for AI clients. It speaks the
  [Model Context Protocol](https://modelcontextprotocol.io/) over standard input and output.

Both run the same scripts, the same validation and the same audit log. The server is installed
with the app; there is nothing extra to download.

## What an AI client can do

| Area | Tools |
| --- | --- |
| Session | `session_status`, `check_modules`, `connect_teams`, `connect_graph`, `disconnect` |
| Configuration (local) | `configuration_get`, `configuration_options`, `configuration_update`, `configuration_replace`, `configuration_reset`, `configuration_export`, `configuration_import`, `swiss_holidays`, `swiss_holidays_apply`, `public_holidays`, `public_holidays_apply`, `import_holiday_calendar` |
| Read the tenant | `tenant_overview`, `list_auto_attendants`, `list_call_queues`, `list_resource_accounts`, `list_m365_groups`, `tenant_details`, `audit_history` |
| Groups and caller ID | `list_group_members`, `change_group_members`, `list_caller_id_policies`, `caller_id_effective_policy`, `assign_caller_id_policy` |
| Health check | `run_health_check`, `health_rules`, `health_rule_set`, `health_finding_set_suppressed` |
| Backup and comparison | `backup_tenant`, `list_backups`, `compare_with_backup`, `created_objects` |
| Migration to another tenant | `export_migration_package`, `import_migration_package` |
| Guided Setup | `guided_setup_status`, `guided_setup_preview`, `guided_setup_run_step`, `guided_setup_skip_step`, `guided_setup_reset`, `guided_setup_resume` |
| Setup runs | `list_setup_runs`, `rollback_setup_run` |
| Single operations | `create_m365_group`, `lookup_m365_group_id`, `create_resource_account`, `set_resource_account_usage_location`, `assign_resource_account_license`, `assign_phone_number`, `create_call_queue`, `create_auto_attendant`, `associate_resource_account`, `create_holiday_schedule`, `verify_auto_attendant`, `attach_holiday_schedule`, `import_audio_file` |
| Holiday schedules that exist | `list_holiday_schedules`, `holiday_call_handling`, `copy_holiday_call_handling`, `rename_holiday_schedule` |
| Bulk | `bulk_setup_template`, `bulk_setup_preview`, `bulk_setup` |
| Delete | `delete_call_queue`, `delete_auto_attendant`, `delete_holiday_schedule`, `delete_resource_account`, `delete_m365_group`, `release_phone_number` |

`release_phone_number` removes an unassigned Direct Routing number from the tenant's number inventory. Teams
keeps a Direct Routing number there after the resource account it was assigned to is deleted.
The server records a number that `assign_phone_number`, Guided Setup step 6 or `bulk_setup` added
to the inventory, and releases only such a number. An assigned number, and a number from an operator or from Microsoft, is never released.

`bulk_setup` can fail on its first run, because a new resource account is not visible to Microsoft
Graph for some seconds, and complete on a second run. The server records every object a run
created from that object's own line in the output, also when the run failed later, so
`created_objects` lists the objects of all runs.

`swiss_holidays` lists the public holidays of a Swiss canton and year, and `swiss_holidays_apply`
writes them to the holiday entries of the configuration, like the holiday picker of the desktop app.
In Aargau, Fribourg and Solothurn the holidays depend on the region. Without a region both tools
return the regions of the canton and the localities each one covers, and write nothing. An unknown
region is an error; the server never falls back to a shorter list. The years are 2025 to 2030, and
`includeAdditionalRestDays: false` leaves out the additional cantonal rest days.

Each holiday carries the label the desktop picker shows. An additional cantonal rest day is not a
statutory holiday under Art. 20a ArG, but the canton treats it as a rest day and most businesses
are closed. The result names these days in `review` and tells the client to confirm them with the
customer. Customary days without a legal basis, such as Sechseläuten or Knabenschiessen in Zurich,
are in neither head; add them as own entries when the customer is closed.

### Holidays of a new year

A holiday schedule holds dates only. What callers get on those dates is a call flow on each auto
attendant that uses the schedule, so one schedule can send the callers of one number to voicemail
and the callers of another number to an external number. The three tools work per auto attendant
and take every object by its ID, never by its name.

- `list_holiday_schedules` reads the schedules only: ID, date ranges, whether all dates have
  passed, and the auto attendants that use each one.
- `holiday_call_handling` shows, for one auto attendant or for all, what callers get on each
  holiday schedule: the greeting (text, or audio file with its ID), the menu action, the transfer
  target, the voicemail options and the priority. It also lists holiday schedules of the auto
  attendant that overlap and the number of call flows against the limit.
- `copy_holiday_call_handling` attaches a schedule to one auto attendant with the call handling
  another schedule has there. For a new year: create the new schedule, then copy last year's call
  handling, once per auto attendant. The new call flow uses the greetings and the menu of the
  source call flow as they are, so a transfer without a greeting, an audio file and the voicemail
  options are all kept. The new call flow is named like the new schedule, and its menu gets a
  name that follows the schedule: where the menu name of the source holds the name of the source
  schedule, the name of the new schedule replaces it; in another name only the year changes
  (`Feiertage 2026` becomes `Feiertage 2027`). The preview shows the name (`newCallFlow`), and the
  verification reports the name Teams holds (`menuNameAsPlanned`). The menu of the source call
  flow keeps its name. When Teams gives no copy of the menu, the schedule is attached with the
  source menu name and the output says so; `rename_holiday_schedule` corrects the name later.

Before a plan is made the server reads the auto attendant and refuses the plan when Teams would
not save it. The result names the cause and changes nothing:

- **Same start time.** Two holidays of one auto attendant that start at the same time. Teams
  refuses that; there is no switch for it.
- **Overlap.** The new schedule overlaps a holiday that is attached already, for example a single
  holiday inside a closure of several days. The result shows both date ranges and the call
  handling of the other schedule. `acceptOverlaps: true` allows it.
- **Call flow limit.** An auto attendant can have 21 call flows beside its default call flow.
  At the limit the result lists the attached schedules whose dates have all passed.
  `replaceScheduleId` takes one of them off the auto attendant in the same save; the schedule
  itself stays in the tenant. A schedule with a date that has not passed is not accepted.
- **Authorized users that no longer exist.** Teams does not save an auto attendant that lists
  one. The result names the user IDs; `removeMissingAuthorizedUsers: true` takes these entries
  off in the same save.

The copy script holds IDs only and reads the call flow when it runs. The plan is therefore also
bound to what the preview showed: the source call flow, and the names and dates of the
schedules. When one of these changes in Teams between the preview and the apply call, the plan
is refused, nothing is changed, and a new preview is needed.

After the save the server reads the auto attendant again. `verification` says whether the
schedule is attached and whether the call flow is the same as the source, compared value by
value; a greeting text is compared character by character. When Teams reports an error but the
schedule is attached, the change counts as made. A schedule that is attached already is
reported as `alreadyAttached` and nothing is changed, so a call can be repeated.

`attach_holiday_schedule` (a spoken greeting, then the call ends) has the same checks before the
plan and the same read-back. Its `verification.greetingAsSent` is false when Teams holds another
text than the one that was sent. The script builder removes the characters that can end or
expand a double-quoted PowerShell string from a spoken text: the double quote, the dollar sign
and the backtick. Apostrophes, plain and typographic, arrive unchanged (before 3.37.2 an
apostrophe was written twice, so `aujourd'hui` arrived as `aujourd''hui`; correct such a greeting
in Teams, or attach the schedule again).

### Changes to holiday schedules that exist

The desktop app has these on the **Holiday Manager** page; the server has one tool for each. Both
use the same checks, scripts and read-back (`HolidayScheduleOperations`).

| Change | Tool | What the check shows |
|---|---|---|
| Other dates (add, remove, half day, across a year) | `edit_holiday_schedule_dates` | Added, removed and kept ranges; every auto attendant that uses the schedule; overlaps of a new date |
| Another greeting (text or audio file by ID) | `replace_holiday_greeting` | The old greeting with its audio file ID; other schedules on the same call flow |
| One schedule for several auto attendants | `rollout_holiday_call_handling` | Each auto attendant as verified, planned or blocked |
| Retire a schedule (take it off and delete it) | `retire_holiday_schedules` | Every link that comes off; whether its call flow goes too |
| Another name for a schedule, its call flows and their menus | `rename_holiday_schedule` | The old and the new name of the schedule, and of the call flow and menu on each auto attendant |

Rules that hold for all five:

- The first call (or **Check** in the app) reads the tenant and sends nothing.
- An approval is bound to what the check showed. When the tenant changed before the second call
  (or before **Apply**), nothing runs and the new check is shown.
- After the change the tenant is read again. The result is taken from that read, not from the
  last line of the script: a script can print a success line and a Teams error together.
- A rollout that stopped in the middle is continued by running it again. Auto attendants that
  have the schedule are skipped, so no call flow or link is made twice.
- `retire_holiday_schedules` deletes schedules the server did not create. It needs the IDs, shows
  every link first, refuses a schedule with a date that has not passed (unless
  `allowNotExpired`), and never touches a schedule that is not named.
- An authorized user is removed only when the lookup confirmed that the user is missing or
  disabled. A lookup that failed (no permission, or another error) proves nothing, so that user
  stays (`uncheckedAuthorizedUsers` with its `kind`).
- When an expired schedule is taken off an auto attendant at the call flow limit, its call flow
  goes only when no other link of the auto attendant uses it.
- `rename_holiday_schedule` changes names only: callers do not hear them, and greetings, menu
  options and targets stay as they are. Without `callFlowName` the call flows and menus follow
  the schedule name as described for the copy; with it, every call flow of the schedule and its
  menu get that name (use it for a menu that still carries last year). Omit `newName` to leave the
  schedule name and correct the call flows only. `renameCallFlows: false` renames the schedule
  only. A name that another schedule has is refused. A call flow that a second schedule of the
  auto attendant uses keeps its names. The script saves the auto attendants first and the
  schedule last: when one auto attendant fails, the schedule keeps its name and the same call
  can run again. A second run does not change a name the first run set: a name follows the
  schedule only while it still holds the old schedule name, or a number that only the old
  schedule name has. The preview holds `warnings` that do not stop the change: an auto attendant
  with an authorized user that no longer exists (Teams can refuse to save it), and a call flow
  name that another call flow of the same auto attendant has already. A short year is not
  followed: `2026/27` becomes `2027/27`; give `callFlowName` for such a name.

### Customer profiles

An operator who works for several customers keeps one profile per customer: the organization the
sign-ins must reach, the sign-in account, and the configuration of that customer.

- `list_profiles` lists them and names the one in use.
- `save_profile` saves the current configuration as a profile, or updates one.
- `switch_profile` saves the current configuration into the profile that was in use, loads the
  configuration of the other profile, sets the expected organization and account, clears the
  Guided Setup progress, and takes up the profile's own PowerShell session.
- `remove_profile` removes a profile from this computer. No tenant is touched.

**One sign-in for the whole server.** The Microsoft Teams and Microsoft Graph PowerShell modules
keep their sign-in for the process, not for a PowerShell session. A profile has its own session
(its variables), but after a switch the sign-in in place is the last one that was made, whatever
profile made it. The server records which profile made each sign-in:

- A sign-in the profile in use did not make is not used. `switch_profile` returns it in
  `signInOfOtherProfile`, the profile is not connected, and every read and change is refused with
  "Nothing is sent to the tenant" until `connect_teams` and `connect_graph` ran for this profile.
  This also holds for a profile that names no expected organization.
- So expect a new sign-in after most switches. Only when nobody signed in since the profile made
  its sign-ins (for example a switch to another profile and straight back) are they still in
  place and in use.
- Two profiles of the same tenant and the same account use the same sign-in.
- When the connections cannot be read after a switch, nothing is sent until a sign-in or a
  `disconnect`.
- `disconnect` signs the whole server out, for every profile.
- A sign-in that reaches another organization than the profile expects blocks every read and
  change, as before.

To read one tenant while you work in another, start a second server in read-only mode (see "A
read-only server for a tenant that must not change"): a second process has its own sign-ins.

Every plan of a change names the tenant it is for (`tenant`). A profile holds no password and no
token; the sessions and sign-ins live in memory only and end with the server.

`restart_sign_in teams` gives up a Microsoft Teams sign-in that hangs: the PowerShell session that
holds it is replaced by a new one. Both connections of that session are lost; connect Teams and
then Graph again (the Graph sign-in is usually silent). A sign-in that was given up can still be
finished in its old browser window and then replaces the Teams sign-in of the server: no profile
counts a Teams sign-in as its own after a restart, so sign in again and do not finish the old
window. The desktop app has the same profiles on its **Profiles** page and the same rule for
sign-ins on its **Readiness Check** page, shows the profile in use in the sidebar, and names the
tenant in the title of every confirmation.

### Changing a call queue or an auto attendant that exists

`get_call_queue_settings` and `get_auto_attendant_settings` read the settings that can be changed,
with their current values, allowed values and ranges. `edit_call_queue` and `edit_auto_attendant`
take a map of setting to new value:

- Call queue: routing method, agent alert time, language, greeting text, opt-out, presence-based
  routing, conference mode, agent groups, and the overflow and timeout thresholds, actions,
  announcements (`overflowPrompt`, `timeoutPrompt`) and targets.
- Auto attendant: language, time zone, greeting text and action with target in opening hours, the
  opening hours (`Mon 08:00-12:00,13:00-17:00; Sat closed`), and greeting text and action after hours.

A target can be an external phone number in international form (`+41 44 123 45 67`, `0041…` or
`tel:+41…`). It is saved as Teams keeps it, `tel:+41441234567`: for a call queue with `Forward`, for an
auto attendant as an `ExternalPstn` transfer. A number with `Voicemail` or `SharedVoicemail` is refused.
The call then leaves through the resource account of the queue or auto attendant, which needs a way to the
phone network (a Calling Plan or Operator Connect number, or a voice routing policy for Direct Routing).
Nothing checks that; the plan warns, and a test call shows it.

The announcement of a queue exit is what callers hear before the overflow or timeout action. Teams keeps
one text per action and kind of target (hang up, forward to a person, to a call queue or auto attendant,
to a phone number, to voicemail, to a shared voicemail). The settings show the one of the current action.
When the action or the kind of target changes, the plan compares the given text with the one Teams keeps
for the new one and lists the change, so nothing is written that the plan did not show; a forward to a
sign-in name that is not the current target is a person or a voice app only when the script looks it up,
and the plan says so. An announcement is sent only when it is a listed change, so an audio announcement
is never cleared. `SharedVoicemail` needs an announcement. An audio announcement locks only the
action it belongs to: another action has its own announcement, which can be given with it. A new
action without an announcement plays the one Teams keeps for it, and the plan warns with that text
(`storedPrompt`, or `storedPromptAudio` for an audio file). An object ID or sign-in name that starts
with a digit is an account, not a phone number.

Only a setting that differs from the tenant is sent. The first call returns each change with its
old and new value; the second call with the `planId` saves them, one setting at a time, and a
setting that fails does not stop the others. The object is read again before the save (a changed
object refuses the plan) and after it, and the result says for each setting whether it was saved
and whether the tenant shows it. Not changed by these tools: a menu with keys, a greeting or an
announcement that is an audio file, and holidays (use the holiday tools). The opening hours are in a schedule; when it
is shared, the new hours apply to every auto attendant that uses it, and the tools say so.

The desktop app has the same on the **Edit Settings** page, and an **Edit** button on the call
queue and auto attendant lists. Like the tool, the page sends only the fields the operator changed,
and the announcement field shows the announcement (or lock) of the action and target it shows.

### The readable report

`export_tenant_report` writes the documentation of a tenant from a snapshot file, without reading
the tenant: `report.html` (one file with its styles and diagrams inside, a section per kind of
object and links between related objects), `report.xlsx` (one sheet per kind of object, with a
header row that stays in view and a filter on every column) and one call-flow diagram per auto
attendant as SVG and as PNG. The diagram shows the menu in opening hours, the other call flows with their
options, and the after-hours and holiday schedules; a target that is a resource account is shown
as the call queue or auto attendant it serves. The same snapshot gives the same files. Take a
snapshot with `backup_tenant` first when the current state is wanted.

The desktop app writes the same report on the Tenant Report page (from the tenant, or from a
snapshot file) and writes the same files.

### The migration package

A migration moves a phone system from one tenant to another in two parts:
`export_migration_package` reads the source tenant and writes a migration package, and
`import_migration_package` creates it in the target tenant. Run the
export on a read-only server that is connected to the source tenant (see "A read-only server for a
tenant that must not change"); the export only reads the tenant.

The package is a new folder `phonedesk-migration-<tenant>-<time>` under `migration` in the data
folder of the server:

- `migration-package.json`, with a schema version and the ID of the source tenant. It holds the
  auto attendants (every call flow with its greetings, menu, menu options and targets, the links
  to schedules, the operator, the directory search scope), the call queues (routing, agents,
  greeting and music, what happens on overflow, timeout and no agents, callback), the resource
  accounts (application, usage location, licenses, phone number), the schedules (weekly hours and
  fixed dates), and the groups and users these objects name, with the members of each group.
- `audio\`, with the audio files: greetings, music on hold and announcements. The package file
  has the size and the SHA-256 value of each file, and the package is refused later when a file
  is missing or changed.

The export stops and leaves no folder when a read fails or gives a warning that can mean missing
data (a throttled or refused lookup of a user or group included, and a list that Teams returns
the same page of again), when Microsoft Teams and Microsoft Graph are connected to different tenants, or when the
tenant that was read is not the tenant of the session. A package is therefore complete, or it
does not exist.

What a person must decide is in `openPoints`, in the tool result and in the package file:

| Code | Meaning |
| --- | --- |
| `phoneNumberNotCopied` | A resource account has a phone number. A number is never copied. |
| `externalNumber` | Calls go to an external phone number. Check it for the target tenant. |
| `userNotFound`, `groupNotFound` | A user or group that an object names does not exist. It is left out. |
| `audioNotDownloaded` | An audio file could not be downloaded. The objects that use it are created without it. |
| `channelAgents` | A call queue takes its agents from a Teams channel. A voice-enabled channel is not created. |
| `settingsNotMigrated` | An object has settings that this version does not create again, for example a recording template. A setting that holds `None`, the default of an enum setting, is not named; a free-text setting (its name holds `Text`) is named also when its text is `None`. |
| `targetNotInPackage` | Calls go to an object that is not in the package. |
| `resourceAccountUnused` | A resource account serves no auto attendant and no call queue. |
| `resourceAccountDetailsNotRead` | A resource account was not found in the directory, so its usage location and licenses are not known. |

Not in the package: Direct Routing configuration, dial plans, policies and voice-enabled channels.

The package holds names, sign-in names and phone numbers of the tenant. Treat the folder as
customer data.

The desktop app has the same export on the **Migration** page (Tools), also in a read-only
window. It asks for the folder and writes the same package.

#### Create the package in the target tenant

Connect a server that is not read-only to the target tenant. `import_migration_package` is a change
in two calls like every other. The first call reads the package and the target and says, for each
object, what the import does: **create** it, **reuse** an object that is there, or **blocked**. It
changes nothing and returns a `planId` when the import can run. The second call with the `planId`
runs it. The plan is refused when the target changed after the comparison.

The tool takes the package folder (the full path, or the folder name under `migration`) and two
optional values:

- `namePrefix` is put in front of every auto attendant, call queue, schedule and group name, for
  a target where a name is taken.
- `domainMap`, for example `contoso.com=fabrikam.com`, moves sign-in names of a source domain to a
  domain of the target. Several pairs are separated by commas.

What the import does:

- It refuses a target that is the source tenant, and Teams and Graph connected to different
  tenants. The script checks the tenant of both connections before every step and stops when the
  connection moved to another tenant after the plan or during the run.
- The comparison lists every step the run takes (`steps`): new objects, and members, licenses,
  usage locations, queue exits and associations that are added, also to objects that exist. Show
  them to the user before the run.
- Users are never created. A user is found by the mapped sign-in name; a user that is not there is
  left out (an agent, a transfer target, an authorized user) and named as an open point.
- A group with the same name is used as it is; otherwise it is created with the members found.
  Microsoft Graph cannot create a distribution list, a mail-enabled security group or a dynamic
  group: create such a group by hand, and the import uses it by name.
- A resource account with the same sign-in name and application is used; otherwise it is created
  with its usage location and, while free ones last, its license. An account the import did not
  create keeps its usage location, and one that serves another object blocks the import. Phone
  numbers are never copied.
- An auto attendant, call queue or schedule name that is taken blocks the import, and so does a
  resource account whose domain the target does not have. Give a prefix or a domain map. Objects
  that a run of 3.44.0 or earlier left in the target are not in its journal and block in the same
  way: remove them in Teams, or give a prefix.
- An exit whose target is not created falls back to the Teams default; a menu option whose target
  is missing hangs up. Auto attendants that send calls to each other are created one after the
  other, and the call that closes the circle is left out with a point.
- The description of a call queue is not created again: `New-CsCallQueue` has no such setting.
- The dial-by-name setting of an auto attendant (`UserNameExtension`) is not sent with
  `New-CsAutoAttendant`, because MicrosoftTeams 8.1.0 then fails after the auto attendant is made.
  A value other than `None` is saved in its own step right after.
- When a create step of an auto attendant, call queue or schedule reports an error, or Teams
  answers without an ID, the import reads the tenant for an object of that name the run has not
  recorded yet. One such object is recorded as created, with a failure line, so a second run does
  not make it again; two such objects record nothing. A name whose search found nothing is not
  searched again later in the run, and the waits of all searches together are at most one minute.
  When every failed step made its object this way, the result says so: check those objects in
  Teams, nothing is left to run (`session_status` shows `completeCheckInTeams`). A step that made
  a resource account or group and then failed at a license, usage location or member is still to
  do, and the next run does it.
- When the search after a failed create finds nothing, the journal keeps the name the step used.
  When Teams shows the object later, the next comparison uses the only object of that name, with
  the point `createdAfterError`, when no other failed create of the import used the name, no
  object of the same kind in the journal has its ID, and a few of its settings are the package's
  (language and time zone of an auto attendant, language and routing method of a call queue, type
  of a schedule). The run writes it to the journal and to `created_objects`, so it is the import's
  own from then on. Otherwise the comparison blocks with `nameTakenAfterError`: check the object
  in Teams. An object a person made by hand under that name with the same settings is taken as the
  import's own.
- Two objects of the package with one name (such as two "After Hours Schedule") are both created.
  When an earlier run made only one of them, the next run creates the other: the name is held by
  the import itself.
- A resource account that is no auto attendant's or call queue's own account is created too: the
  caller-ID account of a queue, and an auto attendant or call queue account that serves nothing
  (the point `accountUnused` says so; such an account gets a license when the source account had
  one, and can be deleted afterwards).
  The caller ID is set after the queue exists, in its own step, so a caller ID that Teams does not
  take yet, or an account whose create failed, holds back only that step and not the queue's exits.
  A caller ID that becomes possible later (a domain map given, the account created) is set by the
  next run, also when a run could set only some of a queue's caller-ID accounts. The import copies
  no phone numbers; whether Teams takes a caller-ID account without a number is not verified, and
  the step's error then says to assign a number and run again. Such an account never blocks the import: when it cannot be
  created it is left out with the point `accountLeftOut`, and its queue is created without that
  caller ID. Accounts of other applications are left out with the same point. The own accounts
  get the free licenses first, then the caller-ID accounts.
- New resource accounts take a while to be visible: a step that fails with "does not exist", "not found"
  or "invalid usage location" is tried again for up to two minutes. Any other error fails the step
  at once. A group member that is there already counts as added.

The import keeps `import-<target tenant>.json` in the package folder with the IDs of what it
created and the call queue exits it set. When a run stops part of the way, call the tool again:
what the earlier run created is reused, nothing is made twice, and what is left (group members,
queue exits, account settings, links) is done. The comparison finds such objects by the ID in the
journal, so a new prefix or domain map, a rename in Teams or a new group that Graph does not find by
its name yet does not create them again; the point `createdEarlier` names the name they have. An
audio file of an earlier run that Teams deleted meanwhile (an unused upload is deleted after 48 to
72 hours) is uploaded again. A client that stops waiting does not stop the run; `session_status`
shows it under `migrationImport`. A plan the server refuses (used, expired, the target changed) does
not replace that state. A run that stops because the connection moved keeps the record of what it
created. A plan is bound to what the comparison read, of the licenses only to the Phone System
license of the resource accounts.

Open points of the comparison:

| Code | Meaning |
| --- | --- |
| `userLeftOut`, `groupLeftOut`, `targetLeftOut`, `memberLeftOut` | A user, group, call target or group member is not in the target and is left out. |
| `attendantCycle` | Auto attendants send calls to each other; the call that closes the circle is left out. |
| `callbackOff` | The callback of a call queue stays off: its e-mail group is not created. |
| `licenseMissing` | No free license for a resource account. Assign it by hand. |
| `accountLeftOut` | A caller-ID account, an account that serves nothing or one of another application is not created. The detail is the reason and its value, for example `domainMissing:contoso.com` or `otherApplication:<application ID>`. |
| `createdEarlier` | An earlier run created the object under the name in the point. It is used under that name. |
| `createdAfterError` | An earlier run reported an error while it created the object, and the object appeared afterwards. It is used; check it in Teams. |
| `accountUnused` | A resource account that serves no auto attendant or call queue of the package is created, with a license when the source account had one. |
| `nameTaken`, `nameTakenAfterError`, `accountTaken`, `accountInUse`, `domainMissing`, `groupAmbiguous`, `groupNotCreatable`, `scheduleType` | Blocked: the import does not run until these are fixed. |

The desktop app has the same import on the **Migration** page: **Import a package**, then the
same prefix and domain map, **Check again** and **Create in this tenant**. A read-only window does
not offer it.

### Setup runs: resume and rollback

Every Guided Setup and every bulk run writes a record to this computer after each step: what the
run was for, how far it got, and which objects it created. An object is recorded only when the
output of the script has its own "created" line, so an object the run reused is never in a record.

- `list_setup_runs` shows the records. A run in the state `running` was interrupted; `failed`
  names the step.
- `guided_setup_resume` takes an unfinished Guided Setup up again, also in a new session. A step
  counts as completed again when its script is the one the current configuration gives.
- `rollback_setup_run` removes what one run created, in reverse order: auto attendant, call queue,
  resource accounts, agent group. The schedules of a removed auto attendant stay in the tenant,
  because a schedule attached to it can be older than the run. It reads the tenant first and removes an object only while the
  tenant shows exactly one object with the name and that object has the ID the run recorded. A
  run is rolled back only in its own tenant. The first call returns the plan; the second call
  with the `planId` runs it, and a tenant that changed in between refuses the plan.
- A phone number is never removed by a rollback. Removing the resource account takes the number
  off it; a Direct Routing number this server added is released with `release_phone_number`.

The desktop app has the same records on its **Setup Runs** page, an offer to resume in Guided
Setup, and **Roll back this run** after a failed step. Each head keeps its own records.

### Holidays of other countries and calendar files

`public_holidays` lists the public holidays of a country and year, and `public_holidays_apply`
adds them to the holiday entries of the configuration. The dates are computed from the legal
rules:

| Country | Regions | Notes |
| --- | --- | --- |
| Germany (DE) | the sixteen states; Bayern, Sachsen and Thüringen have a second region where a holiday applies to a part of the state | region needed |
| Austria (AT) | none | the thirteen statutory holidays |
| France (FR) | métropole, Alsace-Moselle | Alsace-Moselle has Good Friday and 26 December |
| United Kingdom (GB) | England and Wales, Scotland, Northern Ireland | region needed; a holiday on a weekend is listed with its substitute day |
| United States (US) | none | federal holidays; a holiday on a weekend is listed with its observed day |

Days a business closes without a law (24 December, the day after Thanksgiving, a local custom,
a bank holiday proclaimed for one occasion) are not in a list. Ask the user, and pass the dates
the customer is open on as `excludeDates`.

`import_holiday_calendar` reads an `.ics` file for everything else. It lists the events first
(`apply=false`) and adds them with `apply=true`. An all-day event is a whole day or a range of
days, a timed event keeps its times as written, and a repeating event is read with its first
date only. The desktop holiday picker has the same countries, a check box per suggested date,
and **Import a calendar file (.ics)**.

### The preview against the tenant

`guided_setup_preview` and `bulk_setup_preview` return the dry-run plan from the configuration or
the CSV alone. With `checkTenant=true` they also read the tenant, for every entry:

- which agent group, call queue, auto attendant and resource accounts exist already. The setup
  uses what exists, so this is a warning, not a failure;
- whether enough licenses are free, counted over all entries of the plan. An account that has
  the license already needs none;
- whether the phone number is in the tenant, has the configured type, and is free.

A check with the status `Fail` means that step would fail. What could not be read is reported as
`NotChecked` with the reason, never as a pass. The desktop app has the same check as **Check
tenant** in Guided Setup and on the Bulk Operations page. The script only reads.

### A customer's holiday list and the change table

A customer sends a list of closed days. Two steps use it, in the desktop app (Holiday Manager,
**Compare a customer list**) and in the server.

The list has one entry per line: a day or a range, then the customer's wording.

```
25.12.2027 Weihnachten
24.12.2027 12:00-24:00 Heiligabend Nachmittag
27.12. bis 02.01. Betriebsferien
G 01.08. Bundesfeier
```

A leading letter marks the kind of day: G statutory holiday, B business closure, R additional
rest day, H half day. Without a letter, a part of a day is H and several days are B. An entry
without a year takes the year you give and is flagged.

- `compare_holiday_list` compares every entry with the holidays each auto attendant has, whatever
  the schedules are called: match, covered (a longer range of a schedule contains it), sameStart
  (Teams refuses a second holiday with this start), partialOverlap, disabled (attached but
  switched off, so callers do not get it), or missing. It also lists
  ranges only the tenant has, lines it could not read, and whether the list spans several years.
- `holiday_change_table` writes the table for the customer record after the work. It compares a
  holiday backup from before the work with the tenant now: `done` only when the tenant did not
  have the range before and has it now, `no change` when it was there already, `pending` when it
  is still missing. Rows keep the customer's wording; a range that a longer existing schedule
  covers gets the marker W. The table also comes as tab-separated text.
- Take the backup before the work with `backup_holiday_call_handling`. In the desktop app the
  "before" is what the page read first in the session.

### The right tenant, and a sign-in that hangs

A sign-in can report success and still be wrong: the browser kept the session of the previous
customer, so the connection is to another tenant, or Microsoft Teams and Microsoft Graph are
in different tenants. Both heads now read who the connections are and stop on a problem.

- After each sign-in the tenant of Microsoft Teams (ID, name, domains) and the tenant and account
  of Microsoft Graph are read from the tenant.
- `connect_teams` and `connect_graph` take `expectedTenant` (tenant ID, a domain, or the exact
  name) and `expectedAccount`. In the desktop app the Readiness Check page has a field for the
  expected organization.
- With a problem (two tenants, another tenant, another account) the connect call reports a
  failure although the sign-in worked, `session_status` and `tenant_identity` show the problem,
  and the server sends no read and no change until the user signs out and signs in correctly.
  In the desktop app the page is not ready and every operation that checks its prerequisites
  stops.
- `restart_sign_in` with `graph` drops a Microsoft Graph sign-in that hangs (the browser window
  was closed). The next `connect_graph` opens a new window; a sign-in that is finished later in
  the old window connects nothing; the Microsoft Teams connection stays. The desktop app has
  **Start sign-in again** on the Microsoft Graph card while the sign-in is open.
- A Microsoft Teams sign-in cannot be given up: it holds the PowerShell session until it ends.
  `restart_sign_in` with `teams` says what the user can do. This part of the request is open.

### A read-only server for a tenant that must not change

The Microsoft Teams and Microsoft Graph PowerShell modules keep one sign-in for each process. One
server therefore works for one tenant at a time. For work with two tenants, for example a
migration from one tenant to another, start a second server in read-only mode for the tenant that
must stay as it is:

```powershell
claude mcp add phonedesk-source --env PHONEDESK_MCP_READ_ONLY=1 -- "C:\Users\anna\AppData\Local\Programs\PhoneDesk\phonedesk-mcp.exe"
```

In a JSON configuration, add a second entry with the same command and
`"env": { "PHONEDESK_MCP_READ_ONLY": "1" }`. Give it a name that says what it is, for example
`phonedesk-source`. The two servers are two processes with two separate sign-ins.

A read-only server:

- offers 28 of the 90 tools: the tools that read its tenant (the `list_*` tools, `tenant_overview`,
  `tenant_details`, `tenant_identity`, `holiday_call_handling`, `get_call_queue_settings`,
  `get_auto_attendant_settings`, `run_health_check`, `backup_tenant`, `export_tenant_report` and a
  few others), `export_migration_package`, `session_status`, `check_modules`, `audit_history` and
  the four sign-in tools `connect_teams`, `connect_graph`, `disconnect` and `restart_sign_in`. A
  tool that changes a tenant, the configuration or a profile is not in its tool list, nor are the
  setup previews, templates, profile lists and holiday catalogs;
- reports `mode: "readOnly"` in `session_status`;
- makes no plan: a change request is refused before a script is built;
- checks every script before it reaches PowerShell and runs it only when all its commands are on
  a list of reading commands (`Get-*`, the sign-in commands, the two export commands for audio
  files and holidays, and local helpers such as `Where-Object` and `ConvertTo-Json`);
- keeps its files in its own folder (`mcp-read-only` instead of `mcp`), and does not take up the
  customer profile of the server that changes.

Pass `expectedTenant` to its `connect_teams` and `connect_graph`, so that a sign-in to another
organization is reported.

The script check is a guard against a PhoneDesk script that reaches the wrong process. It is not
a sandbox: it reads the script text and does not limit what the signed-in account is allowed to
do. An account with a reading role only is the stronger protection where the organization can
give one.

### Phone numbers

The desktop app has these on the **Phone Numbers** page; the server has one tool for each. Both
use the same read scripts, checks and change scripts (`PhoneNumbers`).

| Task | Tool |
|---|---|
| See the inventory: number, type, free or assigned, who has it | `list_phone_numbers` |
| Give a number to an employee or a resource account, or move it | `set_phone_number_assignment` |
| Take a number off an account (it stays in the inventory) | `remove_phone_number_assignment` |

- The target is a user principal name or an object ID. The server also takes the ID or exact name
  of an auto attendant and uses its one resource account.
- The check shows the number with its type and owner, the account that gets it with the number it
  has now, and what stops the change: a number that is not in the inventory (only a Direct Routing
  number can be new), a number that cannot be used for this kind of account (`UserAssignment` for
  an employee, `VoiceApplicationAssignment` for a resource account), or a number another account
  has.
- A number another account has is moved only after a confirmation (`reassign=true`, or the
  checkbox in the app). The check then shows both accounts.
- A move takes the number off the old account and gives it to the new one. When the new account
  does not take it, the script gives it back to the old account and says so; when that fails too,
  it says that the number has no account now.
- After a change the number is read again, and the result says who has it.
- Nothing here releases a number from the inventory. `release_phone_number` is the separate,
  destructive tool for an unassigned Direct Routing number.

### Members of a group

The desktop app has this in the **Members** dialog of the **M365 Groups** page; the server has
`list_group_members` (read-only) and `change_group_members`. Both use `GroupMembers`.

- The group is given by object ID or exact display name; a name that several groups have is
  refused. Users to add are given by sign-in name or object ID; members to remove by sign-in name
  or object ID.
- The check looks up every user and lists what is added, removed and skipped with the reason (not
  found, a member already, not a member, given to add and to remove). The plan is bound to the
  members at the check: a group that changed after it refuses the plan.
- Microsoft Graph changes only Microsoft 365 groups and cloud security groups. A dynamic, synced,
  mail-enabled security, distribution or role-assignable group is refused with the reason.
- Each member is changed on its own step; one that fails does not stop the others. A new read of
  the group confirms each member. A call queue that takes its agents from the group follows after
  some minutes.

### Caller ID policies

The desktop app has these on the **Caller ID** page; the server has `list_caller_id_policies` and
`caller_id_effective_policy` (both read-only) and `assign_caller_id_policy`. Both use
`CallerIdPolicies`.

| Task | Tool |
|---|---|
| What each policy shows (anonymous, the user's number, a resource account's number), its resource account with sign-in name and number, the groups with their rank, and findings | `list_caller_id_policies` |
| Which policy one user gets, and from where (direct, a group with its rank, or Global) | `caller_id_effective_policy` |
| Give a policy to a user or a group at a rank, or take it away | `assign_caller_id_policy` |

- Findings: `resourceAccountMissing`, `resourceAccountWithoutNumber`, `legacyServiceSubstitute`
  (the retired Service substitute; Teams supports Anonymous, LineUri and Resource) and
  `policyMissing` (a group assignment of a policy that does not exist).
- A direct assignment wins over every group; among groups rank 1 wins over 2. The effective policy
  is what `Get-CsUserPolicyAssignment` reports; an empty answer is the Global policy, and the tool
  says so.
- Teams has no command that changes a group assignment: a change removes it
  (`Remove-CsGroupPolicyAssignment`) and adds the new one (`New-CsGroupPolicyAssignment`). The
  rank defaults to the group's rank now (never past the last place), or after the last one. Until
  the new assignment reaches the members they get another group's policy or Global; the plan warns
  (`groupGap`). When the add fails, the script gives the group its old policy and rank back and
  `stepResults` says whether that worked (`oldAssignmentRestored`); when it did not,
  `groupHasNoPolicy` says the group has none now. A rank change is confirmed only when the new read
  shows the new rank. The Global policy cannot be given to a group.
- Taking a user's direct assignment away (`Global` or no policy) while the user is in a group with
  a policy gives that group's policy, not Global; the plan warns (`groupPolicyApplies`).
- A group assignment reaches the members in the background and can take several hours; the
  result says so. A new read confirms the assignment itself.
- Creating and changing policies stays in the Teams admin center.

### Audio files and the application they belong to

Teams keeps an audio file for one application, and only that application finds it:
`OrgAutoAttendant` for a greeting of an auto attendant, `HuntGroup` for a greeting, the music on
hold or a shared voicemail greeting of a call queue. Before 3.39.0 the desktop app and the server
uploaded every file for call queues, so an audio greeting of an auto attendant was not found when
the auto attendant was created.

- `import_audio_file` needs the application (`autoAttendant` or `callQueue`). Its plan shows the
  application, the file, its size and the SHA-256 of its content.
- The same content for the same application is not uploaded twice: the call returns the ID of the
  earlier upload. A file with the same name and other content is a new upload.
- `list_audio_files` lists the files of one application with their IDs, also when two have the
  same name. Use an ID to take a file that exists.
- Teams converts an upload. A file cannot be recognised by downloading and comparing it; the ID
  identifies it. After a change, `replace_holiday_greeting` reads the call flow again and reports
  whether it has the audio file ID that was sent.
- In the desktop app the greeting of an auto attendant is uploaded for auto attendants, and the
  audio file fields take an ID that is typed in.

### A backup of only what a holiday change touches

The full backup reads the whole phone system and stops when one query warns, for example about a
call queue without agents. A holiday change then no longer stops:

- When the full backup fails, the server writes a backup of the auto attendants and schedules the
  change touches (call flows, links, dates) and runs the change. The result names the file, says
  that the full backup failed and why (`fullBackup`), and that the rest of the tenant is not in it.
- When that backup misses an object the change touches, nothing runs.
- `create_holiday_schedule` runs too: a new schedule changes no object that exists, so the list
  of the schedules the tenant holds is written as the backup, as `phonedesk-schedule-list-*.json`
  (not as a holiday backup: it holds no auto attendant, so `holiday_change_table` does not take
  it as its "before"). The same list proves that the schedule is new, so it is recorded as
  created by the server. The tool also reads the schedules before the plan and creates nothing
  when one has the name already (`alreadyExists`). It compares and records the name as the
  script writes it: the script takes `&`, `;`, `|`, `<`, `>`, `"`, `$` and the backtick out of
  the configured name and doubles an apostrophe.
- Other changes (creating other objects, deleting them) still need the full backup.
- Two warnings of the Teams module do not stop the full backup, because they say nothing about a
  partial read: the call queue `ConferenceMode` note, and "No Distribution Lists or Users added
  to callqueue" for a call queue without agents (for example one that sends every call to a
  shared voicemail). Any other warning still stops it.
- `backup_holiday_call_handling` writes such a backup on request and reports what it captured.
- The desktop app writes the same backup before every change of the Holiday Manager page, to
  `backups` in its local data folder, and runs nothing when the file cannot be written.

### Opening hours, caller ID and the agent delay

Three points from a customer's report after a Guided Setup. They apply to the desktop app and to
the server.

- **Opening hours go to the call queue.** `autoAttendantTemplate.defaultAction` has the value
  `TransferToCallQueue` in a new configuration: during opening hours the auto attendant sends the
  calls to the call queue of the same configuration. An empty value means the same. Before 3.38.0
  an empty value made the auto attendant hang up. `Disconnect` is still there for an auto
  attendant that must hang up; `TransferToTarget` takes the UPN of another resource account. When
  the call queue resource account does not exist, the step stops with an error and builds
  nothing.
- **Outbound caller ID.** With `callQueueTemplate.useAutoAttendantNumberAsCallerId` set to `true`,
  Guided Setup step 8 also sets the auto attendant resource account as caller ID of the call
  queue, so the agents can call out with the main number. It is step 8 and not the call queue
  step because the account and its number exist only from step 6 on. The configuration document
  shows the value only when it is `true`; `configuration_options` lists it under `switches`.
- **Agents from the group wait for calls.** Microsoft documents that new users of a group can
  wait up to eight hours for their first call. The call queue step says so; pass it on to the
  user. It is not an error of the setup.

### Checks the desktop app does with its controls

The desktop app keeps many values right through its controls: a dropdown offers only valid
texts, a number box has a minimum, a delete button works on the selected row. An AI client sends
free text, so the server checks these values itself:

- **Fixed texts.** Greeting types, music on hold and the actions of the call queue and the auto
  attendant take one of a fixed set of texts. `configuration_options` lists them. A change with
  another text is refused and nothing is saved. Without this check the script would use another
  behaviour (hang up, no greeting) and report success.
- **Complete choices.** An action that transfers the call needs its target, and a greeting from
  an audio file or from text needs the file ID or the text. While one is missing the
  configuration is not valid, and `create_call_queue`, `create_auto_attendant` and the Guided
  Setup steps do not run.
- **Limits.** A call queue timeout under 30 seconds is refused, and a holiday entry has an end
  date and an end time, or neither.
- **Known values.** A language, time zone, usage location or phone number type outside the known
  lists is saved, and the result carries a warning.
- **Agent group of the call queue.** The call queue script reuses the group ID an earlier step
  left in the PowerShell session. The server puts a check in front of the unchanged script, so
  the ID is used only when it belongs to the group the configuration names.
- **Resource accounts only.** Usage location, license and phone number go to a resource account:
  the one of the configuration, one the server created, or one the tenant lists.
- **Unknown filter values are errors.** A misspelled audit outcome, health finding ID or region
  gives an error with the valid values, never an empty result.

`tenant_details` reads the snapshot again after a change the server made, and every row list
gives `retrievedAtUtc`. Long lists are read in parts with `offset` and `nextOffset`.
`list_backups` shows every snapshot file of the tenant, so `compare_with_backup` can compare with
an older state than the newest backup.

The agents of a call queue are the users set on it plus the agents Teams lists for it (Teams fills
its agent list some time after users are set). A backup written by 3.44.0 or earlier has only
the agents Teams listed, so a comparison with such a backup can show agents that nobody added. The
health rule "call queue without agents" counts the same agents: a queue with users set is not
reported, also when Teams has not listed them yet. The documentation part of a backup,
`tenant_details` and the tenant report still count only the agents Teams lists (their script is
unchanged), so right after a queue is created they can show fewer agents than `list_call_queues`.

The health rule "auto attendants without after-hours handling" looks at how such an auto attendant
answers. One that transfers every call to a person or an external number around the clock is the usual
on-call (Pikett) flow: it is reported as a note (`…:around-the-clock:<id>`, Information) to confirm and
suppress, not as a warning. One that transfers every call to a call queue or auto attendant stays a
warning (`…:missing:<id>`), and its text says that it transfers around the clock and when to suppress it.
A suppression of the warning that an older version reported for an auto attendant also hides its note,
and restoring the note drops both. The desktop Health Check page uses the same rules.

The scripts write each object as one line of fields separated by `|`, and a name can hold a `|` too
("Support | Zurich"). A snapshot and the list tools find where a name ends from the other fields
(an ID, a fixed number of fields after the name, an auto attendant name read before). One case has
no sure answer: when one auto attendant's name is another's followed by `|` and more ("A" and
"A|B"), a call flow or menu row is given to the auto attendant whose call flow it names, else to the
longer name; and a call flow whose menu name holds a `|` and differs from the call flow name can be
split at the wrong `|`.

The desktop Tenant Report is not a separate tool. `tenant_details` returns the same data in
structured form, and the AI client writes the report in the language and layout you ask for.

## Safety rules the server enforces

The server enforces these rules itself. It does not rely on the AI client to follow them.

1. **Plan first.** Every tool that changes the tenant must be called twice. The first call
   returns the exact script and a plan ID, and changes nothing. The second call, with the plan
   ID, runs it. A plan works once, expires after 15 minutes, and is refused when the arguments or
   the configuration changed in between. The answer of the second call has `success` and
   `status`: `failed` when the script failed or did not print its success line, also when it
   caught the error itself and printed `ERROR:`. Read those, not the output.
2. **Backup first.** Before the first change of a session the server reads the complete phone
   system of the tenant and writes it to a snapshot file. If the backup fails, the change does
   not run, unless a backup of what the change touches can be written instead: holiday changes
   back up the auto attendants and schedules they touch, the create tools and
   `create_holiday_schedule` read whether an object of the name exists (a read with a warning
   stops the change, as it stops the full backup), and
   `import_migration_package` writes what its comparison read of the target
   (`phonedesk-migration-target-*.json`). These are written also when the backup is switched off. The snapshot is a record for comparison (`compare_with_backup`) and manual restore.
   It is not an automatic restore.
3. **Delete only what the server created.** A delete tool accepts an object only when the server
   created it. The server counts an object as its own only when the backup taken before the change
   proves it did not exist. The server stores the immutable object ID of each object it created
   as soon as the tenant shows the object (a new resource account is not visible for some
   seconds, so `created_objects` can list it without an ID at first) and compares it before a delete, so another object that later gets the same name is not
   deleted. A delete by name also runs only when the name is unique in the tenant.
4. **Same audit log.** Every read and change goes to the audit log the desktop app shows on its
   History page.
5. **Sign-in is yours.** The server opens the same browser sign-in as the desktop app and keeps
   no sign-in between sessions. Use an account with the roles the desktop app needs.

Environment variables change these rules. Set them only when you understand the effect.

| Variable | Effect |
| --- | --- |
| `PHONEDESK_MCP_SKIP_BACKUP=1` | Changes run without the automatic full backup. The create tools, `create_holiday_schedule` and `import_migration_package` still read the names in the tenant right before the change: that read is their backup and the proof that an object is new. Guided Setup steps and `bulk_setup` record no created objects without the full backup, and the delete tools refuse those. |
| `PHONEDESK_MCP_ALLOW_DELETE_EXISTING=1` | Delete tools also accept objects the server did not create. The plan step and the unique-name check still apply. |
| `PHONEDESK_MCP_DATA_DIR=<folder>` | Stores the server's files in another folder. |
| `PHONEDESK_MCP_READ_ONLY=1` | The server only reads a tenant. See [A read-only server](#a-read-only-server-for-a-tenant-that-must-not-change). |

## Where the server is

| Install | Command |
| --- | --- |
| Windows installer | `%LOCALAPPDATA%\Programs\PhoneDesk\phonedesk-mcp.exe` |
| Microsoft Store | `phonedesk-mcp.exe` (an app execution alias; no path needed) |
| macOS | `/Applications/PhoneDesk.app/Contents/MacOS/phonedesk-mcp` |
| Linux | `phonedesk-mcp` in the folder where you unpacked the zip |

## Quick start

1. Install PhoneDesk 3.35 or later. The server is in the app's folder (see the table above).
2. Add the server to your AI client (see [Connect an AI client](#connect-an-ai-client)), or
   let the client do it with the [setup prompt](#setup-prompt-for-an-ai-client).
3. Start a new session in the AI client. A session that is already open does not load a
   server that was added later.
4. Ask in plain words (see [First session](#first-session)).

## Setup prompt for an AI client

Use this prompt in an AI client that can run commands on your computer, for example Claude
Code, Codex, or GitHub Copilot in agent mode. Copy the whole block. The prompt tells the client
to ask you before it downloads or installs anything.

```text
Set up the PhoneDesk MCP server on this computer and connect yourself to it.

1. Look for an installed server first:
   - Windows installer: %LOCALAPPDATA%\Programs\PhoneDesk\phonedesk-mcp.exe
     (or the folder that was chosen for an all-users install)
   - Microsoft Store: the command phonedesk-mcp.exe
   - macOS: /Applications/PhoneDesk.app/Contents/MacOS/phonedesk-mcp
   - Linux: phonedesk-mcp in the folder where PhoneDesk was unpacked
2. If there is no server, or the installed PhoneDesk is older than 3.35 (3.44 for a migration
   between two tenants), tell me, and ask me before you download anything. Then get the latest release from
   https://github.com/realgarit/phonedesk/releases/latest :
   - Windows: phonedesk-win-x64-setup.exe (start it and let me click through the installer)
   - macOS: brew tap realgarit/tap, brew trust realgarit/tap, then brew install --cask phonedesk
   - Linux: phonedesk-linux-x64.zip, unpacked completely into a folder of its own;
     make phonedesk-mcp executable
   Compare the SHA-256 of a downloaded file with the SHA256SUMS file of the same release
   before you use it. Stop if they differ.
3. Register the server in your own MCP configuration under the name "phonedesk", as a local
   stdio server whose command is the full path from step 1 or 2, with no arguments.
   Do not set PHONEDESK_MCP_SKIP_BACKUP or PHONEDESK_MCP_ALLOW_DELETE_EXISTING.
4. Ask me whether I want to move a phone system from one tenant to another. If yes, register a
   second server under the name "phonedesk-source" with the same command and the environment
   variable PHONEDESK_MCP_READ_ONLY=1. It is for the tenant the phone system comes from and
   can only read it; "phonedesk" is for the target tenant. Each server keeps its own sign-in.
5. Tell me the paths you registered, and tell me to start a new session: a running session
   does not load a server that was added later.
6. In the new session, call session_status and check_modules on each server and report the
   result, with the version and, for phonedesk-source, the read-only mode. Do not call
   connect_teams or connect_graph, and do not change anything in a tenant, until I ask.
```

After the new session has started, continue with [First session](#first-session).

## Connect an AI client

Replace the command with the one for your install. On Windows, write the full path with your
user name, for example `C:\Users\anna\AppData\Local\Programs\PhoneDesk\phonedesk-mcp.exe`.

**Visual Studio Code (GitHub Copilot, agent mode).** Create `.vscode/mcp.json` in a folder, or
run *MCP: Open User Configuration* for all folders:

```json
{
  "servers": {
    "phonedesk": {
      "type": "stdio",
      "command": "C:\\Users\\anna\\AppData\\Local\\Programs\\PhoneDesk\\phonedesk-mcp.exe"
    }
  }
}
```

With a company Copilot license, an administrator must allow MCP servers in the organization's
Copilot policies.

**Claude Desktop.** Open *Settings > Developer > Edit Config* and add:

```json
{
  "mcpServers": {
    "phonedesk": {
      "command": "C:\\Users\\anna\\AppData\\Local\\Programs\\PhoneDesk\\phonedesk-mcp.exe"
    }
  }
}
```

**Claude Code.**

```powershell
claude mcp add phonedesk -- "C:\Users\anna\AppData\Local\Programs\PhoneDesk\phonedesk-mcp.exe"
```

**Codex.** Add to `~/.codex/config.toml`:

```toml
[mcp_servers.phonedesk]
command = 'C:\Users\anna\AppData\Local\Programs\PhoneDesk\phonedesk-mcp.exe'
```

Microsoft 365 Copilot and Copilot Studio agents accept only remote servers over HTTPS. A local
server such as this one cannot be connected to them.

## First session

Ask the AI client in plain words, for example:

- "Connect to my tenant and tell me what is wrong with the phone system."
- "Show the call flow of the auto attendant for the main number."
- "Set up a call queue and an auto attendant for the reception of Contoso. Show me the plan first."
- "Export the phone system of the source tenant with phonedesk-source, then compare the package
  with the target tenant on phonedesk, with the name prefix 'NEW ' and the domain map
  contoso.com=fabrikam.com. Show me the comparison and every step before anything is created."

The client then calls `session_status`, `check_modules`, `connect_teams` and `connect_graph`.
Two browser windows open, one after the other. Sign in to both with the same organization.
When the browser still has a session for that account, a sign-in can complete without a
visible page.

A step right after a new resource account was created can fail once or twice, because the
account is not visible to all Microsoft services for some minutes. The result then carries a
`retryHint`; the client waits and applies a new plan.

## Files

The server keeps its files in `%LOCALAPPDATA%\PhoneDesk\mcp` on Windows
(`~/.local/share/PhoneDesk/mcp` on Linux, `~/Library/Application Support/PhoneDesk/mcp` on macOS).
The Microsoft Store install redirects this folder into the package's own data folder.
A read-only server uses the folder `mcp-read-only` beside it, or the subfolder `read-only` of the
folder that `PHONEDESK_MCP_DATA_DIR` names.

Two server entries in an MCP client that start the same program, both not read-only and without
`PHONEDESK_MCP_DATA_DIR`, share this folder: the configuration, the list of created objects, the
setup runs and the backups. Backups are kept per tenant and each created object is recorded with
its tenant, but the configuration is one file. Give each entry its own
`PHONEDESK_MCP_DATA_DIR` to keep them apart.

| File or folder | Content |
| --- | --- |
| `configuration.json` | The configuration, kept between sessions. Same format as the desktop export. |
| `backups\<tenant ID>\` | Tenant snapshots, one file for each backup. |
| `exports\` | Files written by `configuration_export`. |
| `migration\` | Migration packages, one folder for each export. |
| `created-objects.json` | The objects the server created, for each tenant. |

Backups and migration packages contain names, phone numbers and user principal names from the
tenant. Treat the folders like other administrative exports.

## For developers

- Project: `src/PhoneDesk.Mcp`. It references Domain, Application and Infrastructure, never
  Presentation or a UI framework.
- Shared operation logic lives in `src/PhoneDesk.Application/Operations`. The desktop ViewModels
  and the server both call it. Add new operations there, not in a ViewModel or a tool class.
- Standard output carries the protocol. Nothing in the server may write to it; logs go to
  standard error.
- The server is published into the app's folder by `scripts/publish-mcp-server.sh`, which fails
  when a file both publishes contain differs. Keep `Microsoft.Extensions.Hosting` on 10.0.x and
  `Microsoft.Extensions.DependencyInjection` on the app's version.
- Tests: `PhoneDesk.IntegrationTests/Mcp` runs every tool group against the real service graph
  with scripted PowerShell output. `scripts/smoke-test-mcp-server.py` starts a published server.
- Run a local build: `dotnet build src/PhoneDesk.Mcp`, then point a client at
  `src/PhoneDesk.Mcp/bin/Debug/net10.0/phonedesk-mcp.exe`. Run `scripts/download-modules.ps1`
  once so the bundled PowerShell modules exist.
