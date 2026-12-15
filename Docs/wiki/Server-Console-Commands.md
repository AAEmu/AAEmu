# Server Console Commands

- Audience: Server operators and contributors
- Last verified against: `develop` on December 16, 2026
- Prerequisites: The AAEmu game server is running from a console or terminal.

## Overview

When the game server is started from a terminal, its standard input is available
for running GM commands without switching to the in-game chat. The console is
local to the server host: anyone who can write to that terminal can run these
commands, so protect access to the host and its console accordingly.

Console input begins after the game server has started. Type `@help` to list the
console commands. Console commands use the command name **without** the in-game
`/` prefix.

Use the existing `online` GM command to list characters that are currently
online; it also supports partial-name filtering in the console. Use
`@server online *` to print names regardless of which character is selected
(or `online *` when a character is selected), since `online` without arguments
only prints a count.

## Console commands

| Command | Description |
| --- | --- |
| `@help` or `@?` | List the console commands. |
| `@selected` or `@who` | Show the currently selected character. |
| `@use <character>` or `@select <character>` | Select an online character for subsequent commands. |
| `@unuse` or `@clear` | Clear the selected character. |
| `@run <character> <command> [args]` or `@exec ...` | Run a GM command once as the named online character. |
| `@server <command> [args]` or `@servercmd ...` | Run a command that does not need a target character. |

With a character selected, entering a command directly runs it as that
character. With no character selected, the console tries the input as a server
command first; commands that need a target character must be run with `@use`
or `@run`.

## Examples

```text
@server online *
@use Alice
online *
@run Bob kick_player Bob 1 reason
@server scripts save
@server reloadconfig
```

The in-game `/` prefix is not used in console input. For example, run
`@server reloadconfig` rather than `@server /reloadconfig`.

## Access and command requirements

- Character commands still run through the selected character, so their
  existing GM access checks remain in effect.
- `@server` only runs commands that support a character-less execution path
  (`IServerCommand`), such as `scripts`, `reloadconfig`, and `online`.
- The local console itself has no in-game character access check. Restrict
  server-host access as you would for any administrative console.

## Reload recovery

If a script reload fails to compile, the command list can be empty. The console
keeps the same hardcoded recovery path as the in-game `/scripts reload force`
command: enter `@server scripts reload force` (or `scripts reload force` with
no character selected) after fixing the script errors to compile the commands
again. A normal `scripts reload` runs the `scripts` command and is only
available when commands have already been loaded.

During shutdown, a console command that is already running is allowed to finish
before the console input service completes its stop.

## Related

- [Home](Home)
- [Server](Server)
- [Installation & Setup](Installation-&-Setup)
- [Developer Notes](Developer-Notes)
