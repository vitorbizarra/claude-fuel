<div align="center">

<img src="docs/images/clawd-gas-pump.png" width="260" alt="Clawd filling up at a gas pump">

# ClaudeFuel

**Your Claude usage limits (5-hour and weekly), right in the Windows taskbar.**

[![Latest release](https://img.shields.io/github/v/release/vitorbizarra/claude-fuel?label=release)](https://github.com/vitorbizarra/claude-fuel/releases/latest)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

**English** · [Português](README.pt-BR.md)

<br>

<img src="docs/images/taskbar.png" width="460" alt="ClaudeFuel on the taskbar: 42% of the 5-hour session, 78% weekly and 93% weekly Opus, with the time until reset">

<br><br>

[**Download for Windows**](https://github.com/vitorbizarra/claude-fuel/releases/latest/download/ClaudeFuel-win-Setup.exe)

</div>

---

## Features

<table>
<tr>
<td width="50%" valign="top">

**On the taskbar**

- Percentage of each chosen limit, with a vertical gauge that changes color near the
  end (orange from 75%, red from 90%)
- Short caption (`5h`, `7d`) and, optionally, the time until reset (`5h · 2h13`)

**In the panel** (click the widget)

- Current session (5 hours), weekly and, when your plan has them, weekly per model (Opus, Sonnet)
- How much is used and when each limit resets ("Resets in 2h 13m · today at 6:40 PM")
- Extra usage, if enabled on the account, and the plan (Pro, Max...)
- Refresh button

</td>
<td width="50%" align="center">
<img src="docs/images/popup.png" alt="ClaudeFuel panel with the 5-hour, weekly and weekly Opus limits" width="340">
</td>
</tr>
<tr>
<td width="50%" align="center">
<img src="docs/images/config.png" alt="ClaudeFuel settings" width="300">
</td>
<td width="50%" valign="top">

**Settings** (gear in the panel)

- Which limits show on the taskbar
- Gauge, limit name and time until reset in the widget
- Percentage used or remaining (the "fuel")
- Refresh every 1, 2, 5 or 10 minutes
- Language: Portuguese, English or same as Windows
- Position: next to the notification area or on the left
- Panel theme and accent color
- Start with Windows and automatic updates

</td>
</tr>
</table>

## Install

1. Have [Claude Code](https://claude.com/claude-code) (`claude` in a terminal) or Claude
   Desktop signed in with your Claude account. Claude Code gives the most complete numbers.
2. Download [`ClaudeFuel-win-Setup.exe`](https://github.com/vitorbizarra/claude-fuel/releases/latest/download/ClaudeFuel-win-Setup.exe) and run it.
3. Windows SmartScreen may say *"Windows protected your PC"*, because the installer
   isn't signed. Click **More info → Run anyway**.

It installs per user, in `%LocalAppData%\ClaudeFuel`, without admin rights, and starts
with Windows. Updates download in the background and apply the next time it opens, or
right away from the widget's right-click menu.

To uninstall: **Settings → Apps → ClaudeFuel**.

### Where the numbers come from

ClaudeFuel reads the Claude Code login from `%USERPROFILE%\.claude\.credentials.json`
(or `%CLAUDE_CONFIG_DIR%`) and calls `https://api.anthropic.com/api/oauth/usage`, the
same endpoint Claude Code's `/usage` command uses. The token is only sent to Anthropic
and is never stored elsewhere or logged.

ClaudeFuel **doesn't renew** the login; Claude Code does. Without a valid login, ClaudeFuel
shows the last reading Claude Desktop saved in `%APPDATA%\Claude\plan-usage-history.json`,
without touching Desktop's login. In that mode:

- Claude Desktop has to be open; it saves a reading about every 15 minutes, and readings
  older than 30 minutes are ignored.
- Only the 5-hour and weekly limits show up, without per-model limits or extra usage.
- The reset time only shows if Claude Code's login already reported it since ClaudeFuel opened.

### Troubleshooting

- **"No usage found":** open Claude Desktop and wait a moment, or run `claude` and sign in with your Claude account
  (API-key logins don't have 5-hour/weekly limits).
- **The widget doesn't show up correctly in the taskbar:** turn on **Draw on top of the taskbar** in settings.
- **Log:** `%LOCALAPPDATA%\ClaudeFuel\claudefuel.log`

## Known limitations

- The usage endpoint **isn't a documented public API** and may change without notice.
  The same goes for the Claude Desktop file.
- Docking into the taskbar **isn't an official API** and may break with Windows updates.
- Vertical taskbars (Windows 10) aren't supported yet: the widget stays hidden.
- On Windows 11, the left position may cover the Windows Widgets button.

## Development

Requires Windows 10 1809+ or Windows 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/ClaudeFuel              # inside the taskbar
dotnet run --project src/ClaudeFuel -- --overlay # on top of the taskbar
dotnet run --project src/ClaudeFuel -- --demo    # fake numbers, no network (runs alongside the normal app)
```

### How it works

| Part | File | API |
|---|---|---|
| Taskbar docking | `Taskbar/TaskbarHost.cs` | Win32 `SetParent` into `Shell_TrayWnd` |
| Usage | `Services/UsageService.cs` | `GET /api/oauth/usage` with the Claude Code login |
| Claude Desktop fallback | `Services/DesktopUsage.cs` | `Claude/plan-usage-history.json` (read-only) |
| Credentials | `Services/ClaudeCredentials.cs` | `.claude/.credentials.json` (read-only) |
| UI | `Views/` | WPF |

On **Windows 10** the taskbar's app list (`MSTaskSwWClass`) is shrunk to make room and
restored on exit. On **Windows 11** the icons can't be pushed, so the widget sits in the
free space next to the notification area.

Other WPF widgets inside the taskbar (like [TinyDeck](https://github.com/vitorbizarra/tiny-deck))
are respected: ClaudeFuel places itself to their left. Widgets that tag their window with
the `TaskbarWidget.Coop` property follow the same rule: the one opened first sits closest
to the notification area.

### Gitflow and releases

The repository uses gitflow (`main`, `develop`, `feature/*`, `release/*`, `hotfix/*`).

- **`build.yml`** builds on `develop`, on gitflow branches and on pull requests. On
  `release/*` and `hotfix/*` it also checks that the `.csproj` `<Version>` is new.
- **`release.yml`** runs on every push to `main`. It reads `<Version>` from
  `src/ClaudeFuel/ClaudeFuel.csproj`; if release `v<version>` doesn't exist yet, it builds
  the self-contained app, packs it with [Velopack](https://velopack.io), creates the tag and
  publishes the release **already published** (never as a draft), with the installer,
  portable build, update packages and notes generated from the commits.

To ship a version:

```powershell
git flow release start 0.2.0
# bump <Version> in src/ClaudeFuel/ClaudeFuel.csproj to 0.2.0 and commit
git flow release finish 0.2.0
git push origin main develop --follow-tags
```

Hotfixes work the same with `git flow hotfix start/finish`. The git flow tag prefix
must be `v` (`git config gitflow.prefix.versiontag v`) so the tag from `finish` matches
the one the workflow expects.

The `Velopack` package version in the `.csproj` and the `vpk` version in the workflow must match.
