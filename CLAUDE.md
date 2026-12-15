# CLAUDE.md

All project instructions live in AGENTS.md, which is imported below so there is one
source of truth for every agent. Read the feature file it points to before changing code.

@AGENTS.md

## Claude Code specifics

- **Quality review:** before you report a task as done, run the `quality-reviewer`
  subagent (`.claude/agents/quality-reviewer.md`) on your changes and fix what it
  reports as Blocker, Critical or Major. It is read-only and reports in Sonar's terms.
- **Plans:** keep the task list to real steps; name the feature file you followed.
- **UI testing:** follow [docs/agents/testing.md](docs/agents/testing.md) — back up
  `%AppData%\NexusShell` and the Explorer context-menu keys first, never run
  install/update/uninstall flows, restore both after.
