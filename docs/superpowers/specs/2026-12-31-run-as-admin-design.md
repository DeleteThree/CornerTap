# Run as administrator

A check box below "Start CornerTap when I sign in to Windows". It lets input reach elevated windows, such as Task Manager.

## Behaviour

- Ticking or unticking acts at once, through one UAC prompt. Unsaved changes are saved first, after asking.
- Cancelled or failed: the box goes back and a plain message says nothing changed.
- On: CornerTap restarts elevated and reopens Settings. Off: it restarts as the user.
- The box is checked only when the mode is on and this process is elevated. Otherwise it reads "off for now: tick to retry".
- Sign-in works in both modes. In admin mode it is the task's logon trigger, not the Run entry.

## Parts (CornerTap.cs)

- `AdminMode`: the protected copy, the task, the state file, the helper and the startup plan.
- `Launch`: every open goes through it. Elevated, it uses the desktop's `IShellDispatch2.ShellExecute`. It never falls back to an elevated start.
- `AsUser`: elevated writes to user folders happen under a `LUA_TOKEN` restricted token.

## On disk

- `%ProgramFiles%\CornerTap\CornerTap.exe`: the only file that runs elevated without a prompt.
- `%ProgramFiles%\CornerTap\admin-<SID>.txt`: `signin=0|1` and `origin=<the user's exe>`.
- Task `CornerTap <SID>`: highest privileges, interactive token, no battery or time limit. The user may run it, not change it.
- Settings, log and icons do not move.

## Helper

`CornerTap.exe --admin on|off 0|1 <SID>`. It refuses any other shape, a SID other than its own, and running without elevation. It copies only its own image.

## Startup, when the mode is on

| This process | Result |
| --- | --- |
| Not elevated, same bytes as the copy | Run the task and exit |
| Not elevated, differs | One prompt to update, then run the task. Declined: run as the user |
| Elevated copy, user's exe differs | Start the user's exe as the user and exit |
| Elevated otherwise | Run |

## Residual risk

- The enable and update prompts trust the exe in a user-writable folder. A planted DLL or `.config` beside it, or a swap during the prompt, gets those rights.
- User environment variables (for example `COR_PROFILER`) reach elevated .NET processes.
- Anyone who can edit the ini decides what a gesture types into elevated windows.
- The file dialogs behind Browse are elevated. Right-clicking in them can start programs elevated.
- A second, different copy of the exe asks to replace the protected one.
