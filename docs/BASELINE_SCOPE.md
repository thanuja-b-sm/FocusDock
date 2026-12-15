# FocusDock baseline scope — 0.1.0 (historical)

This document records the deliberately limited initial 0.1.0 baseline. It is not a description of the current v1.0.0 feature set; see the [user guide](USER_GUIDE.md) and [architecture guide](ARCHITECTURE.md) for the current application.

## Included

| Capability | Baseline behaviour |
|---|---|
| Dashboard | Compact WPF window positioned near the right side of the primary work area |
| Quick Add | Adds a task with a title and no deadline |
| Task editor | Title, description, optional date/time deadline, priority |
| Task actions | Complete/reopen, edit, delete |
| Views | Today, Upcoming, Overdue, All Open, Completed |
| Progress | Percentage of tasks with a deadline today that are completed |
| Persistence | SQLite database under the current user's LocalAppData |
| Architecture | Small MVVM structure with separate data and service layers |

## Not included yet

- Windows sign-in startup setting
- System tray / hide-to-tray behaviour
- Global Quick Add keyboard shortcut
- Always-on-top toggle
- Native Windows notifications (Windows App SDK will be added in that phase)
- Reminder scheduler and snooze
- Settings screen, themes, backup UI, cloud sync
- Final signed installer or auto-updater

These are intentionally deferred so the initial baseline stays straightforward and can be built on safely.

## Behaviour notes

- A task with no deadline appears under Today and All Open.
- A task whose deadline has passed appears under Overdue and All Open until completed.
- Upcoming contains pending tasks with a deadline on a future local calendar date.
- Today contains pending tasks with no deadline or a deadline later today.
- Completed contains all completed tasks.
- Deleting a task removes it from the local database immediately.
- Deadline timestamps are stored in UTC and shown in the Windows local time zone.
