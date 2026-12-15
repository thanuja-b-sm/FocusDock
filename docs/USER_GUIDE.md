# FocusDock User Guide

Welcome to **FocusDock** — a lightweight Windows 11 desktop task dashboard designed to keep your daily tasks, deadlines, and reminders one glance away.

---

## 1. Opening FocusDock

- Launch **FocusDock** from the Start Menu, Desktop shortcut, or directly via `FocusDock.exe`.
- On your first launch, FocusDock opens as a compact panel near the right edge of your primary desktop work area.
- If FocusDock is already running in the background, launching it again immediately brings the existing dashboard to the front rather than starting a second copy.

---

## 2. Dashboard Navigation

From top to bottom, the main dashboard gives you:

- **Header bar:**
  - Drag anywhere on the header to move FocusDock across monitors.
  - **Pin icon:** Toggles **Always on top** so FocusDock floats above other windows.
  - **`?` icon:** Opens **Help & Getting Started**.
  - **Gear icon:** Opens **Settings**.
  - **`—` button:** Minimizes FocusDock to the taskbar.
  - **`×` button:** Hides FocusDock to the system tray (or exits the app if configured in Settings).
- **Progress summary card:** Shows how many tasks with deadlines due **Today** are completed, plus your open-task total.
- **Inline quick entry:** A single-line input box for adding quick tasks without deadlines.
- **Filter tabs:** Switch between **Today**, **Upcoming**, **Overdue**, **All Open**, and **Completed**.
- **Task list:** Scrollable cards showing title, notes preview, deadline badge, priority badge, and action icons.

---

## 3. Creating Tasks

FocusDock offers two fast ways to add tasks:

### Inline Dashboard Quick Entry
1. Click the **Add a quick task...** text box near the top of the dashboard.
2. Type a task title and press **Enter** (or click **Add**).
3. The task is added immediately without a deadline using `Medium` priority and appears under **Today** and **All Open**.

### Detailed Task Creation (`+ New task`)
1. Click **`+ New task`** on the dashboard.
2. Enter a **Task Title** (up to 200 characters) and an optional **Description** (up to 2,000 characters).
3. Optionally check **Set a deadline**, pick a date, and type a time (such as `08:00 PM` or `20:00`).
4. Choose a **Priority** (`Low`, `Medium`, or `High`) and a **Reminder** option.
5. Click **Save Task**.

---

## 4. Editing Tasks

1. Hover or locate any task card in the dashboard.
2. Click the **pencil (`✎`)** button on the card.
3. Update the title, description, deadline date/time, priority, or reminder setting.
4. Click **Save Changes**.

Editing a task's deadline or reminder automatically updates its scheduled reminder in the background.

---

## 5. Setting Deadlines

- Deadlines consist of a **local calendar date** and an **optional local time**.
- Supported time formats include 12-hour (`8:00 PM`, `08:00 PM`) and 24-hour (`20:00`, `8:30`).
- If you select a date without entering a time in Quick Add, FocusDock uses the default `08:00 PM` convention (unless cleared where allowed).
- How views classify deadlines:
  - **Today:** Open tasks with **no deadline**, or with a deadline later today.
  - **Upcoming:** Open tasks due on a future calendar date.
  - **Overdue:** Open tasks whose deadline has passed.
  - **All Open:** Every incomplete task.
  - **Completed:** Finished tasks.

---

## 6. Priorities

Each task has one of three priority levels:

- **Low**
- **Medium** (default)
- **High**

Inside each filter view, tasks are ordered by earliest deadline first, with higher-priority tasks appearing ahead of lower-priority ones when deadlines match (or among tasks without deadlines).

You can set your preferred default priority under **Settings → Task Defaults**.

---

## 7. Reminders and Notifications

When a task has a deadline, you can choose when FocusDock reminds you:

- **No reminder**
- **At deadline**
- **5 minutes before**
- **10 minutes before**
- **15 minutes before**
- **30 minutes before** (default for new deadline tasks)
- **60 minutes before**

When a reminder triggers, FocusDock displays a native Windows notification with interactive buttons:

- **Mark complete:** Completes the task right from the notification without needing to open the dashboard.
- **Snooze 10 min / Snooze 30 min:** Defers the reminder and schedules a new snoozed alert.
- **Click notification body / Open:** Brings FocusDock forward and highlights the relevant task.

Even if your PC goes to sleep or FocusDock was closed temporarily, FocusDock scans for missed upcoming deadlines (before the deadline passes) and reached deadlines when it resumes or restarts.

---

## 8. Completing and Deleting Tasks

- **Complete a task:** Click the circle (`○`) on the left side of the task card. Any pending reminders for that task are cancelled automatically.
- **Reopen a task:** Switch to **Completed** and click the checkmark (`✓`) on the card to reopen it.
- **Delete a task:** Click the delete (`×`) button on the task card to permanently remove it and cancel any pending reminders.

---

## 9. Quick Add Popup

When you want to capture a full task (including description, deadline, priority, and reminder) without opening the dashboard:

1. Press your global shortcut (**`Ctrl+Shift+Space`** by default), or right-click the FocusDock tray icon and choose **Quick Add Task**.
2. Type the title (focused automatically).
3. Optionally fill in notes, deadline date/time, priority, and reminder.
4. Press **Enter** (or **Ctrl+Enter** inside the notes box) or click **Save Task**.
5. Press **Esc** or click **Cancel** to close without saving.

Your dashboard stays exactly as it was (hidden in the tray or docked where you left it).

---

## 10. Global Keyboard Shortcut

- Default shortcut: **`Ctrl+Shift+Space`**.
- Works globally across Windows applications—even when FocusDock is hidden in the tray or started silently at sign-in.
- If another app already owns the shortcut on your PC, FocusDock shows a tray warning and displays `(Shortcut unavailable)` in the tray menu; you can still use Quick Add from the tray or assign a custom shortcut in **Settings → Keyboard Shortcut**.

---

## 11. System Tray

Look for the **FocusDock** icon in the Windows notification area (near the clock).

- **Double-click tray icon:** Restores and focuses the main dashboard.
- **Right-click tray icon:** Opens the tray menu:
  - **Open Dashboard**
  - **Quick Add Task**
  - **Today's Tasks** (restores dashboard directly to the Today filter)
  - **Startup** submenu (**Start with Windows**, **Show dashboard on startup**)
  - **Settings**
  - **Help & Getting Started**
  - **Exit FocusDock**

---

## 12. Application Settings

Click the header **gear icon** (or right-click the tray icon → **Settings**) to customize FocusDock:

- **General:** Toggle Windows auto-startup, start hidden in tray, close button behavior (**Minimize to tray** or **Exit application**), remember/restore window position, or reset placement to the right edge.
- **Appearance:** Switch instantly between **Dark** and **Light** themes and adjust dashboard opacity (`75%`–`100%`).
- **Task Defaults:** Set the default priority and reminder lead time pre-filled in new tasks.
- **Keyboard Shortcut:** Click **Change**, press your preferred `Modifier + Key` combination (for example `Ctrl+Alt+Q`), or click **Reset Default**.
- **Notifications & Reminders:** Toggle native notifications, background reminder scheduling, and notification sound.
- **About:** View FocusDock version and copy your local SQLite database path (`%LOCALAPPDATA%\FocusDock\data\focusdock.db`).

---

## 13. Windows Startup

You can enable **Start with Windows** from either **Settings → General** or the **Tray → Startup** submenu:

- **Start with Windows:** Registers FocusDock for your current Windows user only (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), no admin permissions required.
- **Show dashboard on startup / Start hidden in system tray:** Controls whether FocusDock opens its dashboard on sign-in or launches silently into the system tray (`--start-hidden`) with reminders and Quick Add active immediately.

---

## 14. Help System

Need a refresher anytime?

- Click the **`?`** button in the dashboard header, or right-click the tray icon and choose **Help & Getting Started**.
- Press **Esc** or click **Close** to dismiss the Help window.

---

## 15. Exiting the Application

- When **Close button behavior** is set to **Minimize to tray** (the default), clicking **`×`** or pressing **`Alt+F4`** hides FocusDock to the tray so reminders and `Ctrl+Shift+Space` keep working.
- To fully close FocusDock, right-click the FocusDock tray icon and click **Exit FocusDock** (or change **Close button behavior** to **Exit application** in Settings).
