# SWTOR Raid Timing Recorder 1.5.0

A Windows x64 recorder for comparing ability timing across raid perspectives. It collects local timing data for SWTORSim research. There is no automatic upload. The Windows build is unsigned.

> [!WARNING]
> **Distribution paused pending a Microsoft Defender review.** Defender flagged the v1.5.0 Windows recorder as Wacatac. The cause is unconfirmed. Please do not download or run the recorder, including older builds, or bypass antivirus protection. If you ran it, close it, review Windows Security → Protection history and run a full scan. Keep session files private.


## Before recording (reference only while distribution is paused)

Read the player instructions before running the program. Combat log and frame capture are enabled by default. Combat logs may identify other players. Review each session ZIP privately. **Do not post session ZIPs, combat logs or keybinding files in this repository or in issues.**

Combat shortcut timing is optional and off by default. Review the selection for each session. Pause before typing in game. A selected button can register during chat if the automatic pause misses it. The export omits raw letter press rows, but inferred matches can disclose timings. Other selected buttons can have unmatched presses in the ZIP.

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
Get-FileHash .\SWTOR-Raid-Timing-1.5.0-Players.zip -Algorithm SHA256
Get-FileHash .\SWTOR-Raid-Timing.exe -Algorithm SHA256
```

| Published file | SHA-256 |
| --- | --- |
| Player ZIP | `84698a9d90f6240802988636fa12b5d1d3554a4a79376a5f3ac6bdc7dee8783c` |
| Extracted recorder EXE | `bc3914a8775ef9ff234afbfc30e4519c0bc4a14873242023e4343bf43570903b` |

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

The expected offline results are 116 recorder checks, 113 shortcut checks and 10 Python tests. No private replays are required. Version 1.5.0 adds a separate Zeal checkbox and detects the player’s +25% boost from the combat log.
