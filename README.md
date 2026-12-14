# Focus

[![Tests](https://github.com/benlewis-beyondthought/focus-planner/actions/workflows/test.yml/badge.svg)](https://github.com/benlewis-beyondthought/focus-planner/actions/workflows/test.yml)

Focus is a time-blocking app for Windows that lives in the taskbar. You plan your day in a chat with Claude, or by hand. Focus then runs it: one task at a time, in focus sessions with breaks.

<p align="center"><img src="docs/now.png" width="420" alt="The Now view: the current task, the time left in the session, and the day as one line"></p>

## What it does

- **Now** shows the current task, the time left in the session, and what comes next.
- **Day** and **Week** show your time blocks. Click a time to add a task, or drag a task to move it.
- **Stats** shows how close your estimates are to the time tasks really take.
- **Time balance** is the time you have won back or spent today against your estimates.
- **Finish time** is when you want to stop. Focus and Claude plan only until then.
- **Pauses** are recorded and shown in amber, so you can see where the time went.
- **Time wasted** counts the minutes you spend on sites you choose, and shows the total in the taskbar. It is off until you add a site.
- **End the day** puts unfinished tasks in your inbox, for you to plan again.

| Day | Week |
|---|---|
| <img src="docs/day.png" width="380" alt="The Day view: the blocks of one day"> | <img src="docs/week.png" width="420" alt="The Week view: the blocks of seven days"> |

## Install

You need Windows 11 and [Git](https://git-scm.com). To plan with Claude, you also need [Claude Code](https://claude.com/claude-code).

```powershell
git clone https://github.com/benlewis-beyondthought/focus-planner.git
cd focus-planner
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

This builds the app from the source, installs it for your Windows user, starts it, and adds the plugin to Claude Code if you have it. No administrator rights are needed.

- **Focus opens when Windows starts.** To turn that off, go to Windows Settings > Apps > Startup.
- **To update:** run `git pull`, then `install.ps1` again. This restarts Focus, so do it between sessions.
- **To remove:** run `install.ps1 -Uninstall`. Your plan stays.

## Plan with Claude

Open a new chat in Claude Code and ask, for example:

- "Plan my day"
- "Plan next week"
- "Add a task: send the invoice"
- "Review my week"

Claude reads your plan, and your calendar and email if they are connected. It proposes a plan, and saves it only when you say yes.

## Your data

- **Your plan stays on your computer**, in `%APPDATA%\FocusPlanner\plan.json`, with daily backups beside it.
- **Time wasted is off until you add a site.** Focus then reads the address of the browser tab in front, only to compare it with your list. It saves the minutes for each site, never an address.
- **The app never uses the internet.** It has no account, no tracking and no ads.
- **When you plan with Claude,** Claude reads your plan, so it becomes part of that chat.
- **Only your own Windows account** can connect to the running app.

To report a security problem, see [SECURITY.md](SECURITY.md).

## Keyboard

With Focus open:

| Keys | Action |
|---|---|
| Ctrl+1, 2, 3, 4 | Now, Day, Week, Stats |
| Ctrl+N | Add a task |
| Ctrl+Z | Undo |
| Esc | Back, or close |

## Develop

```powershell
.\build.ps1          # build the app and the Claude connector
.\build.ps1 -Test    # also run the tests, and write a picture of every view to bin\shots
.\tests\drive.ps1    # use the real app, off the screen and with a throwaway plan
```

The app is C# and WPF, built with the compiler that is part of Windows.

| Folder | What is in it |
|---|---|
| `src` | The app |
| `connector` | The small program that Claude talks to, and the list of its tools |
| `plugin` | The Claude plugin: how to plan, how to review, and the planning method |
| `tests` | The tests |

How it fits together: Claude starts the connector, the connector talks to the running app, and the app checks and saves every change.

## Contributing

Focus is a personal project. Issues and pull requests are welcome, but an answer may take a while. Please run the tests before you open a pull request.

## Licence

[MIT](LICENSE). Focus is an independent project. It is not made or endorsed by Anthropic.
