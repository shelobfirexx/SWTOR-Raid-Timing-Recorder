# Privacy and verification • v1.6.5

Participation is voluntary. You can leave keybinds and left clicks off. Read the review screen before each test or recording. Only send a session ZIP after inspecting it. Ask the organiser about access, storage, retention and deletion before sharing. Never post recordings, combat logs or XML in a public issue.

## What leaves this PC?

The recorder does not upload sessions. The optional update check is off by default. Enabling it requests the latest release URL from GitHub immediately and once per launch using an HTTPS HEAD request. GitHub sees normal connection metadata including your IP and a generic recorder user agent. No session data, preferences, player names, local paths, keybinds or installed version are included. The recorder reads the redirect locally. It only opens the fixed GitHub release page if you agree. It never installs updates. Untick the option and save to stop future checks. See [Volunteer.cs](Volunteer.cs).

## Before a raid

**Check setup** inspects the game process, setup, log file modification times and available space. It tests the output folders with temporary files. A recent write cannot confirm usable combat events. Use the **30-second test** to check actual samples. It processes the selected streams using memory and discard streams, creates no recorder session folder or ZIP and displays detected keybinds privately. SWTOR still writes its normal game log. The bundled frame helper may run from a temporary file. Review and confirm the separate recording after testing.

## What the recording can contain

- Setup and changes, alias, raid label, level, discipline, queue, manual rating and guild perk selection, local timestamps, game focus and available network statistics. TCP statistics omit IP addresses and packet contents.
- Optional combat log slices contain names, IDs, actions, effects and positions of visible players. An alias does not anonymise the log. Optional frame timing uses the bundled PresentMon helper.
- Keybind timing needs the combat log, an approved list, foreground SWTOR and recent combat events. Pause before typing. Enter and slash are safeguards, but other ways of opening chat can escape detection. A selected control can register during typing. Close chat before resuming. Timing cannot prove server acceptance or player delay.
- The ZIP uses random button IDs and includes coverage, pause reasons, match estimates and timing. Raw letters, OEM keys and modified Space are excluded from the press list. Matched offsets can reveal their timing. Other approved buttons and scrolls can include unmatched actions. Separate left-click consent includes unrelated combat clicks. Neither pointer positions nor XML are exported.

## Local files and removal

Under %LOCALAPPDATA%\SWTOR Raid Timing, Sessions holds working data and To share holds ZIPs. Delete both copies after reviewing your retention needs. Local diagnostic files stay out of the share ZIP. Use My button IDs to delete optional private mappings saved under your Windows account. Preferences saves only numeric setup choices, notification mode and the optional update flag in preferences-v1.txt. Select Quiet, untick both options and save to remove it. Deleting local copies cannot remove copies already shared.

## Verify the build

This Windows x64 build is unsigned. Keep antivirus protection enabled. Standard mode supports log and keybind timing. TCP and frame collection can be restricted by Windows. Only elevate a build you trust under your own account. If a security tool flags it, stop and report the exact version and detection privately without sending your session.

Compare the ZIP and extracted EXE hashes with [README.md](README.md). Matching hashes establish file identity. They do not certify safety. To review the code, start with [Session.cs](Session.cs) for the export allowlist, [Logs.cs](Logs.cs) for combat rows, [CombatInput.cs](CombatInput.cs) and [ShortcutHealth.cs](ShortcutHealth.cs) for input safeguards, [Evidence.cs](Evidence.cs) for matching, [Capture.cs](Capture.cs) for frame and network collection, [Volunteer.cs](Volunteer.cs) for settings and reports, and [package.py](package.py) for release contents. Follow the README to rebuild and run offline checks.
