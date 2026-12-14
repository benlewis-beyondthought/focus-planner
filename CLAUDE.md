# Focus

A time-blocking app for Windows (C# and WPF), with a Claude plugin that plans the day. README.md says what it does.

## Commands

```powershell
.\build.ps1 -Test    # build, run all tests, write pictures of every view to bin\shots (dark ones start with "dark-")
.\tests\drive.ps1    # live check: runs the real app off the screen, with a throwaway plan
```

Run both before a commit. After a change to the look, also view the pictures, in light and in dark.

## Rules

- **Never test on the user's real plan.** Start test copies with `FocusPlanner.exe --aside --data bin\try`.
- **Never run `install.ps1` while a session is running.** It restarts the app. Check with `get_plan` first.
- **C# 5 only.** The compiler is the one that is part of Windows: no `$""`, `?.`, `nameof` or expression bodies.
- **No packages.** Only what is part of Windows.
- **The version is in three places:** `src/App.cs`, `connector/Connector.cs` and `plugin.json`. `build.ps1` checks that they agree.

## How the app behaves

`plugin/plugins/focus/skills/plan/method.md` is the planning method. It settles any question about behaviour. In short:

- Say "session". The other common name for it is never used; a test checks this.
- A running session is never reset. Breaks are never skipped or made longer.
- Accuracy is always shown next to the time balance. No streaks, and no praise for speed.
- Unfinished tasks are never moved to another day without asking.
- Claude proposes; it saves only after the user approves.

## How it looks and reads

- Calm, like the Now view: capsules, one ring, no boxes or tables. Every button must be needed.
- Labels are plain and literal. One name for one thing: "finish time", "time balance", "carry over".
- Everything is inside one island in the taskbar. There are no other windows.
- In the taskbar, every state is the same pill, in the same place and never taller than the taskbar. A break or a session is announced by a soft colour behind it.
- Colours are in `C`, and building blocks for the views in `U` (both in `src/Ui.cs`). Use these, so that light and dark both work.

## Where things are

| File | What it does |
|---|---|
| `src/Model.cs` | The plan, and how it is saved and backed up |
| `src/Engine.cs` | The session clock, and every change to the plan |
| `src/Planner.cs` | Where tasks fit, the time balance and accuracy |
| `src/Api.cs`, `src/History.cs` | What Claude can read and do |
| `src/Island.cs`, `src/BarPill.cs` | The island and its place in the taskbar |
| `src/*Page.cs` | One view each |
