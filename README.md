# MultiTerminal: the `myMultiterminal` branch

This is a personal branch of [MultiTerminal](https://github.com/ClarionLive/multiterminal), a Windows desktop app for running and coordinating several Claude Code terminals.

**For what MultiTerminal is, how to build it and how to use it, read the original README:**
**[ClarionLive/multiterminal README](https://github.com/ClarionLive/multiterminal/blob/main/README.md)**

Other starting points from the original project:

- [BUILDING.md](BUILDING.md): prerequisites, building, first run and tests
- [DEPLOYMENT-GUIDE.md](DEPLOYMENT-GUIDE.md): installing instead of building
- [Online documentation](https://clarionlive.github.io/multiterminal/html/index.html), also bundled with the app under `docs/html/`

## How this branch relates to the original

The branch contains everything on the original `main` (last merged: PR #111, December 2026), plus the changes below. Upstream changes are merged in; nothing from upstream has been removed.

## What is different in this branch

### Launching Claude terminals

- **Permission mode comes from Settings.** In the original, every Claude pane is launched with `--dangerously-skip-permissions`, and the command ticked in **Settings > Claude commands** is never read. Here, docked panes and spawned helpers run the ticked command's arguments. A plain `claude` adds no flags, so your own `permissions.defaultMode` (for example `auto`) applies. A fresh install still ticks the bypass preset, so nothing changes until you pick another command. Command lists saved before this change are not migrated. MT always chooses the session and terminal name itself, so session and name flags in a ticked command are dropped, as are arguments containing characters that would be unsafe on the PowerShell command line (logged).
- **Your Claude console status line still shows.** MT replaces every terminal's status line with its own script so it can feed the pane header, and in the original that left Claude's own status line blank. Here, MT's script runs your configured `statusLine` command afterwards, with enough time for git-heavy scripts.

### Helpers that stall at startup

A helper spawned into a folder Claude Code has not opened before waits at the folder-trust prompt. If that took longer than MT's 2-minute startup window, the original never started the helper's first turn, so it never collected its job. This branch:

- restarts the startup window when you press a key before the first prompt;
- starts the helper's first turn when its session starts, whether or not the startup banner was seen;
- also starts it when the helper's own MCP server registers with MT, for launches whose status line never reports;
- stands down if anyone types into the pane during the delay, so it never interrupts you;
- tells the spawning agent when a job it was told had failed was in fact collected late.

### Task worktrees

- **Optional `.worktrees` folder.** **Settings > Git** can put new task worktrees in `<repo>\.worktrees\<id>` instead of `<repo>\.claude\worktrees\<id>`. Existing worktrees stay where they are, and both locations are recognised everywhere (resume, cleanup, code graph, MCP project scope). With the option on, MT adds `/.worktrees/` to `.git\info\exclude` when git does not already ignore it. The [Git Worktrees](docs/html/worktrees.html) page explains the trade-off: Claude Code asks for permission each time an agent enters a worktree outside `.claude\worktrees`.
- **An untracked `.claude/project.json` no longer blocks agents.** Registering a git project left `project.json` untracked, so the agent rules' dirty-tree check refused to move agents into their task worktree. MT now adds it to `.git\info\exclude` when git reports it untracked and not ignored. Committed or ignored files are left alone, and only the repository's real `info\exclude` file is ever written, never a link.
- **Non-ASCII paths.** Git output is read as UTF-8, so repository paths with non-ASCII characters are no longer garbled.

### Window and pane headers

- **The main window title shows where you are:** `MultiTerminal — {project} · {pane}: {task}` for the focused pane.
- **The header bar no longer shows a project name and branch.** They often showed the wrong project or branch, and the window title and pane headers already show both.

### Documentation

- A new user guide, **[Project Agents & Prompts](docs/html/project-agents-prompts.html)**, explains the Agents and Prompts sections of project settings, including which of those settings MT stores but does not yet act on.

### Repository housekeeping

- The local `mt-staged` build mirror is ignored by git.
