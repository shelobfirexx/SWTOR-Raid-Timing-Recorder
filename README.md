# SWTOR Raid Timing Recorder 1.4.2

A Windows x64 recorder for comparing ability timing across raid perspectives. It collects local timing data for SWTORSim research. There is no automatic upload. The Windows build is unsigned.

[Download the player ZIP](SWTOR-Raid-Timing-1.4.2-Players.zip) · [Read the player instructions](START%20HERE.txt) · [Raid leader and analysis guide](LEADER.md)

## Before recording

Read the player instructions before running the program. Combat log and frame capture are enabled by default. Combat logs may identify other players. Review each session ZIP privately. **Do not post session ZIPs, combat logs or keybinding files in this repository or in issues.**

Combat shortcut timing is optional and off by default. Review the selection for each session. Pause before typing in game. A selected button can register during chat if the automatic pause misses it. The export omits raw letter press rows, but inferred matches can disclose timings. Other selected buttons can have unmatched presses in the ZIP.

## Review the code

| Review area | Files |
| --- | --- |
| Session consent, presets and optional XML import | [Recorder.cs](Recorder.cs), [Quickbars.cs](Quickbars.cs) |
| Foreground and combat checks, pause, input sampling | [CombatInput.cs](CombatInput.cs), [Session.cs](Session.cs) |
| Ability inference, uncertainty and timing exports | [Evidence.cs](Evidence.cs) |
| Combat log slices and ZIP contents | [Logs.cs](Logs.cs), [Session.cs](Session.cs) |
| Frame helper and TCP timing | [Capture.cs](Capture.cs), [PathStats.cs](PathStats.cs) |
| Release file allowlist | [package.py](package.py) |

A local press cannot prove server acceptance. Missing evidence cannot establish late input. The checks use synthetic data. Live multi-ability raid validation is still outstanding.

## Verify a download

Run these PowerShell commands in the download folder. Run the second command in the extracted player folder.

```powershell
Get-FileHash .\SWTOR-Raid-Timing-1.4.2-Players.zip -Algorithm SHA256
Get-FileHash .\SWTOR-Raid-Timing.exe -Algorithm SHA256
```

| Published file | SHA-256 |
| --- | --- |
| Player ZIP | `7f1d1dd86ffa5ba61a900eca98a720395fab72384cfd9c1a5f9e8b47ae815535` |
| Extracted recorder EXE | `6cd33444ff38a652cf1af96a5d1408be29faa90d8c3152c6c5bfd1fdd3468ac6` |

These hashes identify the distributed files. They do not establish that a binary was built from a particular source tree. Independent reviewers can build and run their own copy. In a clean local rebuild of 1.4.2, the only differences in the recorder executable were the PE timestamp and the compiler-generated module identifier in its binary and text forms. Other compiler versions can yield additional differences. This comparison has not been independently audited.

## Build and test locally

Use Windows x64 with .NET Framework 4.8, Windows PowerShell and Python 3.11 or later. Review the scripts first. From the repository root run the following commands.

```powershell
.\build.ps1
.\Checks.exe
python -m unittest -q
python .\package.py .\dist
```

The build checks the SHA-256 of the bundled Intel PresentMon helper before embedding it. See [PresentMon-LICENSE.txt](PresentMon-LICENSE.txt). The helper is a third-party binary. Its source is outside this repository.

The expected offline results are 93 recorder checks, 84 shortcut checks and 10 Python tests. No private replays are required. Version 1.4.2 fixes an overlong tray message that could interrupt the UI after saving a ZIP with coverage warnings.
