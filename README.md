# SWTOR Raid Timing Recorder 1.6.2

A Windows x64 recorder for comparing ability timing across raid perspectives. It collects local timing data for SWTORSim research. There is no automatic upload. The Windows build is unsigned.

[Download v1.6.2 for Windows x64](https://github.com/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases/download/v1.6.2/SWTOR-Raid-Timing-1.6.2-Players.zip) · [All releases](https://github.com/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases) · [Read the player instructions](START%20HERE.txt) · [Raid leader and analysis guide](LEADER.md)

## Changes in 1.6.2

Import vertical mouse wheel keybinds from your own SWTOR XML or use separate Wheel Up and Wheel Down presets. Review the directions during import and swap them if needed. Shift, Ctrl and Alt combinations work with the wheel and Space. Plain Space stays excluded. Pressing the wheel remains Middle mouse.

Opted-in wheel timing can include unrelated scrolls with the same keybind. The recorder discards pointer movement and device information. Raw modified Space presses stay out of the ZIP. See [START HERE](START%20HERE.txt) for setup and limitations.

## Changes in 1.6.1

Quickbar XML imports now accept more punctuation and ISO keys, arrows, Home, End, Page Up/Down, Insert, Delete, numpad operators and F13–F24. Number-row and punctuation labels use the active Windows layout. The scrollable import report identifies each skipped slot, key or code, and reason. Raw OEM key presses now have the same export restrictions as letters.

## Before recording

Read the player instructions before running the program. Combat log and frame capture are enabled by default. Combat logs may identify other players. Review each session ZIP privately. **Do not post session ZIPs, combat logs or keybinding files in this repository or in issues.**

Combat shortcut timing is optional and off by default. Review the selection for each session. Pause before typing in game. A selected button can register during chat if the automatic pause misses it. The export omits raw letter, modified Space and OEM key press rows, but inferred matches can disclose timings. Other selected buttons can have unmatched presses in the ZIP.

## Optional left-click timing

Under Combat shortcuts, add the shortcuts you use and opt in to left-click timing separately. Review consent again after changes. The ZIP can include timestamps for all monitored combat clicks, including unrelated ones. No mouse positions or movement are collected. The first key can open a targeting circle. [Ground.cs](Ground.cs) separates it from a possible second key or click. Uncertain cases stay unresolved. The leader guide covers interpretation and clock alignment.

## Zeal guild perk

Tick the +5% checkbox only when the passive applies. With combat log capture enabled the recorder independently indexes your +25% boost applications and removals in zeal_procs.csv. The checkbox and the observed events do not alter your recorded gear rating.

## Verify a prediction privately

After stopping, open **My button IDs** to see the approved shortcuts for the recording. IDs change each run. Choose **Save on this PC** before exiting or starting again if you want to keep the list for later. The optional copy uses Windows user protection. No key names go into the shared ZIP. See [ButtonMap.cs](ButtonMap.cs) for the private list and [Session.cs](Session.cs) for the ZIP allowlist.

## Review the code

| Review area | Files |
| --- | --- |
| Session consent, presets and optional XML import | [Recorder.cs](Recorder.cs), [Quickbars.cs](Quickbars.cs) |
| Foreground and combat checks, pause, input sampling | [CombatInput.cs](CombatInput.cs), [Session.cs](Session.cs) |
| Ability inference, uncertainty and timing exports | [Evidence.cs](Evidence.cs) |
| Combat log slices and ZIP contents | [Logs.cs](Logs.cs), [Session.cs](Session.cs) |
| Frame helper and TCP timing | [Capture.cs](Capture.cs), [PathStats.cs](PathStats.cs) |
| Release file allowlist | [package.py](package.py) |

A local press cannot prove server acceptance. Missing evidence cannot establish late input. The default tests use synthetic data. The optional pilot replay uses the owner’s recorded combat events with simulated focus and no live inputs. Live multi-ability raid validation is still outstanding.

## Verify a download

Run these PowerShell commands in the download folder. Run the second command in the extracted player folder.

```powershell
Get-FileHash .\SWTOR-Raid-Timing-1.6.2-Players.zip -Algorithm SHA256
Get-FileHash .\SWTOR-Raid-Timing.exe -Algorithm SHA256
```

| Locally built file | SHA-256 |
| --- | --- |
| Player ZIP | `d4c816c987223f051dd5b53eefe61b45d68997f76893820a999da9be5fc7a125` |
| Extracted recorder EXE | `a7cb05ba3778c808d1666015d5ceb14ea61128b2915400f627ca3bdfbad7e3ea` |

These hashes identify the distributed files. They do not establish that a binary was built from a particular source tree. Independent reviewers can build and run their own copy. 

## Build and test locally

Use Windows x64 with .NET Framework 4.8, Windows PowerShell and Python 3.11 or later. Review the scripts first. From the repository root run the following commands.

```powershell
.\build.ps1
.\Checks.exe
python -m unittest -q
python .\package.py .\dist
```

The build checks the SHA-256 of the bundled Intel PresentMon helper before embedding it. See [PresentMon-LICENSE.txt](PresentMon-LICENSE.txt). The helper is a third-party binary. Its source is outside this repository.

The expected offline results are 116 recorder checks, 145 shortcut checks, 113 ground timing checks and 21 Python tests. No private replays are required. French key legends and wheel input were tested with synthetic examples. No live raid validation is included.
