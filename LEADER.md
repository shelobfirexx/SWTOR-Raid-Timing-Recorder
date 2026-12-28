# SWTOR Raid Timing 1.6.5 • Raid leader notes

Give each consenting participant the **player ZIP**. The recorder has a different name and folder from the Rapid Shots recorder. Run just one recorder per PC. A shared raid label is optional. Players can use their own alacrity and queue settings. Ask them to record from just before the first pull to about ten seconds after the last combat. There is no countdown or need to start simultaneously.

## Suggested message for the raid

**SWTOR Raid Timing Recorder v1.6.5 | Volunteers wanted**

I'm comparing the same fights across several PCs to improve how SWTORSim models Alacrity and the GCD. This helps us see whether longer gaps between abilities coincide with network delays, frame drops or timing changes across the raid.

**What it records**
Enter your alias, Alacrity rating, level and queue. Tick Zeal if the +5% perk applies. Your +25% procs are detected from the combat log. It records timestamps, game focus and network timing when available. Combat logs and frame times are on by default. Logs can identify you and other players even if you use an alias.

**Optional combat keybinds • off by default**
Choose a preset or use **Find XML** to locate your exported SWTOR keybindings. Remove non-combat buttons and approve the list once per session. After the raid, the recorder compares press times with your combat log to infer likely ability matches.

Sampling requires SWTOR in the foreground and recent combat events. **Pause before typing in game and resume afterwards.** Enter and / can pause sampling, but other ways of opening chat may go undetected. After closing chat use Ctrl+Alt+F10 in SWTOR or Resume keybinds in the tray. Keep frame capture on for clock checks. The ZIP includes timestamped capture status and pause reasons.

The ZIP uses random button IDs. It can include unmatched presses for other buttons. Raw letter, modified Space and OEM key presses are excluded, though matched timings can reveal when they occurred. A press can't prove server acceptance, and a missing press can't prove late input.

The recorder doesn't inspect gear, read game memory, save chat text, automate gameplay or upload anything.

**Optional ground targeting • off by default**
If you use a targeting circle, you can also tick **Include left-click times** in Combat keybinds. This shares timestamps of all monitored left clicks in combat, including unrelated ones. No mouse positions or movement are recorded. A second key press or a click may confirm the action. You can optionally assign a ground ability to its keybind. No need to change how you play.

**How to help**
Read START HERE in the Windows ZIP. The app is unsigned. Enable SWTOR combat logging and start recording before the first pull. Wait 10 seconds after the last fight, then click **Stop & create ZIP**. Review the ZIP and send it to me privately. It includes the combat log if enabled. You can help with keybinds off.

**Source code and releases**
https://github.com/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases/latest

## Volunteer setup in 1.6.5

Ask players to read PRIVACY.md and START HERE.txt. Explain who can see a ZIP and how long you intend to keep it. Run Check setup and an optional private 30-second test before the raid. Each player must start a separate recording. A test does not save a ZIP. The recording report separates non-ground activation coverage from matching. Do not treat a high percentage as evidence of accuracy. Use Show ZIPs after reviewing the report.

## Zeal in 1.5.0

The unchecked default records 0. Tick the box only when the +5% passive applies, then use Update setup if eligibility changes. The checkbox never changes the gear rating or gates proc capture. It does not detect difficulty. Leave it off in Master Mode operations and PvP.

With combat logs enabled, zeal_procs.csv records applications and removals of player effect 4218388029112598 targeting the identified owner of each log part. Other players and companion effect 4218388029112610 are excluded from the index. See [Zeal effect data](https://swtor.jedipedia.net/en/abl/zeal-set-bonus). The live count is cumulative. Use event_utc, part and line to compare these events to local activations. Keep incomplete windows flagged if either boundary is missing. A recording started mid-boost can have only a removal. No duration is assumed.

compare_raid.py exports the events by archive in zeal_procs.csv and adds zeal_5pct to setups.csv. Older archives have a blank checkbox field. Timestamps remain in the originating observer's UTC clock. Use coverage and offsets before comparing observers.

## Ground targeting in 1.6.0

The optional click stream uses the existing opted-in foreground combat sampler. It samples button-down transitions without mouse coordinates. It cannot see a targeting circle. A combat-state lease is renewed by owner log events and expires after eight seconds. Pausing keybinds pauses clicks. A new focus span, a gap over 25 ms or a clock discontinuity establishes a fresh baseline. No synthetic down is inferred for a button already held. A log delay can lose the opener or extend the apparent combat window. Raw clicks may include non-ability clicks within that monitored window. Clicks are never learnt as an ability keybind.

The client-derived list in Ground.cs contains 38 explicit ground-target families, including both variants of several mirrored abilities. The snapshot came from the StatTrace discipline extract, using ablTargetRule equal to tgtRuleGround. The rule is looked up by the high 32 bits of the activation ID. Self-centred effects stay separate. An area damage tag or shared display name alone is insufficient. The list may need revisiting after a patch. Optional selections use the local rule table and can help with low-frequency abilities. Check player labels privately before interpretation.

**Matching.** Read ground_targets.csv alongside activations.csv using part and line. For ground skills the binding learner compares the same 2,000 ms lookback on both ground and control activations. Only binding learning has 100 ms of forward tolerance. The opening candidate is the first matching keybind from 2,000 ms before the printed activation up to the first log read. This is a search window. It has no bearing on the actual queue setting. One subsequent matching keybind or one left click gives a candidate. Extra possibilities, overlapping ground activations, simultaneous edges, incomplete coverage, weak mappings and clock conflicts prevent a unique match. Post-log candidates are flagged for clock review. The read time is an upper bound, never an activation estimate. A lone unrelated click, repeated attempts, quick targeting and an opener outside the window can still give a false match. Missing clicks cannot be reconstructed from other players' logs.

**Analysis.** In press_evidence.csv these events are marked ground_target with blank press leads. Never treat a selection as an eligible command. The leader's check_ready.py also recognises the same ID families from older ZIPs and abstains without the separate evidence. For ground events the deadline CSV needs an independently aligned activation_local_utc column in addition to the ready bounds. Estimate all three in the input clock. Do not set this to the file read time. Check uncertainty by varying the bounds and alignment. The classifier requires a mapped binding with raw timing, click capture on, distinct recorded edges, continuous coverage, consistent times and a unique candidate. It checks only the possible confirmation against the bounds. The ground_candidate_ prefix marks conditional evidence even when only seen after the latest plausible ready time. This is not proof of late play. Keep unknowns separate, retain observed activation intervals and use a sensitivity analysis. The raid recorder does not estimate a server-ready timestamp.

## Automatic matching in 1.6.0

Ability labelling is optional for ground targets. Ordinary abilities use automatic matching. Choose letter presets and the relevant modifiers, or optionally import SWTOR XML. Each preset adds only the displayed group. Review the combined list before session consent. Check modifiers and remove non-combat buttons before confirming. There is no distinct-letter limit for supported imported quickbar bindings. Pause before chat, including mouse-opened chat. An accidental press can still affect a match.

Letter, modified Space and OEM key presses are analysed in memory. The raw stream excludes all three. The legacy letter_summary flag covers all three groups. Matched activations can reveal first and last press times via offsets. The timing_only column in press_evidence.csv marks those mappings. Use the bundled check_ready.py, which reports summary_only for these mappings. They cannot be independently rescored from presses.csv. A missing match provides no evidence of late input.

## Wheel timing in 1.6.2

WHEEL AND SPACE. Under Combat keybinds, import your own SWTOR XML or choose Wheel Up, Wheel Down or Space with a modifier from the presets. For an XML import with wheel bindings, compare the slots with your quickbars. Choose Yes to keep the directions or No to swap both for that import. If replacing an earlier selection, clear the list first. Remove any non-combat bindings and review the list before opting in. Plain Space and horizontal scrolling are excluded. Pressing the wheel is Middle mouse.

Only approved vertical wheel combinations are timed while SWTOR is in front with recent combat events. The ZIP can include unrelated scrolls, such as camera zoom using the same combination. Windows Raw Input supplies mouse packets. The recorder keeps wheel timing under anonymous IDs and does not save pointer positions, movement or device IDs. Scrolls near modifier changes can be missed. Pause before typing.

The worker registers for raw mouse input only when a wheel binding is selected and combat sampling is eligible. Vertical wheel packets are grouped in 120-unit steps. A coalesced packet produces at most one observation at the sampling time. Partial steps reset on reversal, coverage gaps and modifier changes. Scrolls on modifier transitions are discarded. Timestamps are approximate. Missing observations do not establish late input.

## Keyboard layouts in 1.6.1

Select the same Windows layout you use in SWTOR before importing. On French AZERTY, 2 · é means the key labelled é on the number row. Shift is shown separately. OEM numbers identify layout-dependent keys such as punctuation and the extra ISO key. If a symbol is unavailable, check the OEM number against your layout. Verify the list before opting in.

The import report lists each skipped quickbar entry with its slot, key or unknown code, XML value when numeric, and reason. Scroll or select and copy just the affected lines for troubleshooting. Unassigned slots and non-quickbar actions are ignored. Duplicate combinations appear once. Enter and the chat pause key (VK 191) remain reserved. Letters, modified Space and OEM keys share matched timing only. Pause before typing.

## Finding an XML export

Combat keybinds → Find XML opens the file picker at %LOCALAPPDATA%\SWTOR\swtor\settings\Keybindings for the current Windows account. It suggests a sole XML file and lets players browse elsewhere. Open folder uses Explorer. Both use the last successfully imported folder until the recorder exits. No Steam library scan or automatic approval occurs.

## Presets

Under Combat keybinds, choose a preset and click Add preset. The first preset adds 1 through 0 with four separate modifier choices (plain, Shift, Ctrl, Alt). Other presets add one group with the selected modifier. Review and remove non-combat keybinds before consenting. No XML or names are required. Unmatched presses may still be shared. Only approved keybinds are sampled. Review matches after stopping. Test with several repeated abilities because the analysis needs comparison events.

## Combat keybinds

The player EXE is separate from the controlled test tool. It cannot send game inputs. Keybind capture is off by default. The app requires the player's approval of a limited set of keybinds and the combat log. The controls cover letter groups, number keys, supported OEM punctuation, navigation keys, F1–F24, numpad digits and operators, middle mouse and two side buttons with exact modifiers. Vertical wheel bindings and modified Space are supported. Horizontal scrolling and ordinary left/right clicks are excluded from the keybind list. The optional local version 1 XML import decodes selected quickbar entries provisionally. Confirm all exported modifiers and layout-dependent keys. The app never writes the import or a physical binding map. A new random ordering assigns button IDs at start.

The player must pause before typing. Enter or slash during sampling latches a pause until explicit resume. Chat opened by mouse or another binding is not reliably detectable. A selected keybind can still be counted in that situation. Foreground checks, an identified local actor and a logged combat entry gate the sampler. The first press and short pulls may be missed. It times out after eight seconds without a fresh local actor event and resumes as events return. Changing setup resets the combat gate. It needs a new pull. Coverage is clipped to confirmed combat time. Logging delays and clock errors affect boundaries.

Except for wheel events, press times are rising edges with a nominal four millisecond polling interval. Very short taps and modifier transitions may be missed. An already held button creates no new press after a pause, switch of focus or a polling gap above 25 ms. A sustained hold is one press. Stop ends sampling and writes the input files below. An interrupted session may lack them. Players can inspect the private keybind review before the next session. No physical button name is written to these files.

| File | Meaning |
|---|---|
| shortcut_status.csv | UTC, setup, pull and sampling state changes. Pauses include guard or manual origin. No chat contents or physical keybind names. |
| input_clock.csv | Frame alignment quality by combat file and UTC quarter hour. Blank values lack support. |
| input_alignment.csv | Per activation raw UTC, UTC used for matching, signed correction and clock state. Join raw events by part and line. |
| left_clicks.csv | Only if explicitly enabled. Combat left-button downs with UTC, QPC, poll spacing, actor, setup, part and fight. Includes unrelated clicks. |
| ground_targets.csv | One row per recognised ground activation under keybind capture. Selection, possible confirmation, time between them, method, status, clock flag and click availability. |
| presses.csv | Anonymous button, fight, setup, UTC, QPC and preceding poll interval. Excludes letters, modified Space and OEM keys, including repeats that never produced an activation. |
| coverage.csv | Contiguous sampling spans. Use UTC bounds for joins. The final clipped QPC endpoint can be interpolated. |
| ability_matches.csv | Local ability, test half, button ID when supported, evidence counts and reason for abstaining. |
| press_evidence.csv | Activation and line, matched press count and leads in ms. Missing combat segments can be found by joining self rows in activations.csv on part and line. |

### Clock and coverage checks in 1.6.3

Start with SUMMARY.txt and shortcut_status.csv. A guard pause stays latched across pulls. Quiet (default) warns once per keybind sampler failure or stale combat log incident. Normal adds missing-press warnings and a single silent chat reminder per pause after 15 seconds of active foreground combat. Silent leaves only status in the recorder and tray. The warning count tracks conditions, regardless of which notices appeared. Ctrl+Alt+F10 is registered only during a foreground pause, when available. Use the tray if another program has the keybind. The monitor checks the sampler heartbeat, stale log events, missing coverage and a run of at least four local activations over at least 15 seconds without an approved press. These warnings can also arise when a player uses unselected abilities. A sampler failure calls for a fresh session. Loss of focus and a stale combat lease recover when eligible. A pause always needs explicit resume. The recorder cannot guarantee that Windows displays a warning over an exclusive fullscreen game.

The game clock may lead or trail the PC clock even after conversion to UTC. Original timestamps remain in the combat text and activations.csv. For keybind analysis, join by part and line. In press_evidence.csv and ground_targets.csv, event_utc is the clock used for input matching. Do not apply the correction twice. These estimates cannot identify server receipt time, eligibility or acceptance.

The estimator groups consecutive lines with at most 35 ms between them. It fits only bursts without activations. Every UTC quarter hour needs at least 90 training bursts and 40 separate bursts containing activations. It scans ±1,000 ms at 1 ms resolution for the strongest concentration between frame presentations, using the mean distance to the nearest frame capped at 4 ms. Within a log it estimates linear drift by median pairwise slope, rejects residuals of 12 ms or more and refits a line. One or two usable windows support only a constant correction. Bounds include ±250 ms per hour and a ±40 ms local validation scan. A window needs a validation peak within 4 ms of prediction, at least 0.10 ms contrast over the local scan mean and a score within 0.025 ms of the raw score or better. More than half of fitted windows must pass. These thresholds are empirical safeguards. They do not establish absolute timestamp precision.

Only validated windows receive an adjustment. Within those windows, corrected activations outside the observed frames or inside a frame gap longer than 250 ms are excluded from matching. A remaining conflicting activation, unsupported window in a fitted series, failed fit or detected clock jump is excluded from matching. Without sufficient data, raw associations can remain when no conflict was detected. Treat raw_unverified and frame_error as uncalibrated. Exclude those rows for precise input delay analysis. Retain the combat log for average GCD analysis. Ground confirmations still require independent timing checks. Never infer a missed press from absent coverage.

### Interpreting a match

For each log part, character and setup, associate a keybind using the opposite chronological half, dividing the activations at the median covered training example. An uncovered tail cannot consume a whole fold. A two-second separation excludes the neighbourhood of the split. Training uses covered windows from the queue setting plus 250 ms before the event through 100 ms after. If queue is unknown, use a 1,250 ms lookback for association only. Each keybind votes at most once per activation. The post-event allowance is for identifying buttons only. Evidence counts exclude all presses after the logged activation.

Require at least six examples, twelve other activations, hits in 70% of examples, 45 percentage points above other activations and a 20-point advantage over the runner-up. Suppress duplicate matches, conflicting halves and detected clock conflicts.  The thresholds are exploratory. The same rotation can repeatedly correlate the wrong ability. Ask players to review both halves. A future-dated local event over 100 ms triggers a conflict. Only a validated frame alignment may clear it. Detected clock jumps stay blocked. Unverified raw times may include lag or smaller offsets.

A recorded press establishes only local input. It cannot establish eligibility, server acceptance, which press won, resource state, cooldown expiry or that the player caused a delay. No match can also mean a missed tap, click, changed hotbar, short coverage, unsupported key or a clock offset. Never remove a raid gap solely on this flag. Keep the controlled tests separate.

### Optional deadline analysis

Run `python check_ready.py Raid-....zip deadlines.csv evidence.csv` with Python 3.11+. Use the columns `part,line,ready_low_utc,ready_high_utc` with ISO timestamps and offsets. Supply independent estimates in the same observer's wall clock from the preceding eligible action, GCD, cast or channel, cooldown, observer delay and uncertainty. Do not work backwards from the outcome being explained. The script joins logged activations and checks the complete plausible window including polling uncertainty. It distinguishes a press inside every candidate window, presses seen only after the latest deadline, uncertain edges and unknowns. Clock conflicts block scoring. This check is conditional on your bounds. It supplies no probability of delayed input. Run `python test_ready.py` for the standalone tests.

## Folder detection and delayed writes in 1.1.0

The recorder checks the Windows Documents location, then local Documents and OneDrive Documents for the account running it. The first matching folder with a combat log wins. An existing empty CombatLogs folder also works if there are no matches. It does not search other profiles. A stale log can give a Found indication. Confirm that counts rise after an ability. Use Choose log folder before recording to select a different folder. The choice expires when the app closes. Log in with the same Windows account as SWTOR. If Windows requests a different administrator account, stay in standard mode and check which streams are available.

Stop sets an event-time cutoff. During finalisation the app allows five seconds for late lines from the tracked logs. A row with a game timestamp after Stop is excluded during that wait. An incomplete line or a later flush may still be missed. Leave ten seconds after combat before pressing Stop. The summary identifies recovered rows and incomplete fragments. Use its final counts and activations.csv for coverage. The last timeline sample can precede a recovered row. Batches record observed file growth, so a final byte range can include data excluded from the saved rows. The network format is unchanged.

## Finding a saved ZIP

Version 1.0.2 corrected the File Explorer location for Stop, Show ZIPs, recovery and Log folder. The program checks the Windows directory and falls back to opening the folder through the system shell. If both fail, it shows the saved path. Players who already recorded with 1.0.1 can use Win + R and enter `%LOCALAPPDATA%\SWTOR Raid Timing\To share` to retrieve their existing ZIP. The capture format is unchanged.

## Collection and alignment

Keep the returned ZIPs intact. A single session can have several game processes or combat files. Separately preserve any mid-raid corrections, missing coverage and unexpected buffs. The original notes and cross-client reports remain in the research workspace.

For a quick local check with Python 3.10 or later, run one of the following from this extracted leader kit. Players do not need Python.

~~~text
python -B compare_raid.py "path/to/returned-zips"
python -B compare_raid.py "Raid-your.zip" "Raid-other.zip" "Raid-third.zip" --out raid-check
~~~

A directory search uses Raid-*.zip in filename order. Passing individual paths lets you put your own ZIP first. Choose an output directory that does not already exist. The script reads known CSV files in the ZIP directly. No extraction or network access is needed. Keep outputs private. Use a CSV reader that preserves long numeric IDs as strings.

- **coverage.csv** counts player activations, one-to-one matches, contributing characters and timestamp spread. **setups.csv** records player-supplied stat changes. Review these before combining fights.
- **streams.csv** reports separate TCP and frame summaries by game segment and anonymous flow or swap chain. No-flow and no-frame sessions have no corresponding rows. For gameplay choose a sustained, high-sample stream in the fight window and check alternatives. The tool makes no automatic server attribution.
- **matches-*.csv** links each observed event in the reference log to a partner in another recording. **drift.csv** groups residuals by minute from the first match. Actor and skill must agree. The algorithm estimates a constant offset by voting with less frequent actor/skill combinations. It refines the result with a median of mutually unique matches within 300 ms, then requires mutual uniqueness within 150 ms. Fewer than 15 matches or fewer than two actors yields no reliable overlap. The limited fallback assumes clocks within five seconds. A large clock jump can break the match. Check each fight separately before inference. The offset includes wall-clock differences and systematic reporting delay. Removing it does not measure absolute network latency.
- Matches span the available recording, including downtime. Repeated encounters, unseen actors and visibility differences can produce missing or false matches. Verify actor IDs and coverage against the log slices. The utility does not produce an authoritative server clock, predict GCDs, or classify every activation as on-GCD.

## Data dictionary

| File | Meaning |
|---|---|
| SUMMARY.txt | Session counts, permissions and coverage warnings. Recovery may lack this file. |
| zeal_procs.csv | Local player +25% application and removal events with source line references. Only with log capture. |
| setup.csv | Zeal checkbox (zeal_5pct, 1 or 0). Player label, raid label, optional discipline, level, manually entered rating and queue in ms. Unknown queue is blank. Zero is explicit. Each change is timestamped at the click. |
| timeline.csv | About five samples per second. Local time with offset, UTC, Windows performance counter (QPC), frequency, game segment, foreground flag, poll gap, wall-clock movement relative to QPC and running counts. Zero segment means no game process. |
| game-NN/network.csv | Windows TCP path estimates on established connections owned by swtor.exe. Fresh rows require a rise in RTT sample count. sample_ms is the last available RTT, interval_mean_ms uses the sum and count changes. jitter_ms is the absolute change in consecutive fresh last-RTT values on that flow, omitted after long gaps. Windows RTT variation, smoothed RTT and retransmission deltas are separate. Rows without a new sample are preserved. |
| game-NN/frames.csv and clock.csv | PresentMon 2.6.1 per-present QPC and interval with numbered swap chains. Periodic clock samples and cumulative frame counts. A present is not a simulation update. |
| combat/ | Timestamped combat lines from the capture window in their original encoding, with numbered parts. No older combat file is copied in full. A final unterminated fragment may be absent. These are log slices and can start mid-fight. |
| batches.csv | Observed file growth, original byte offsets, saved line ranges, last event time and read duration. Polling is approximately every 200 ms plus file discovery and scheduling delays. It cannot time packet arrival or resolve single 100 ms server steps. |
| characters.csv | Local character inferred from the opening area/discipline header when available, plus area and discipline changes during recording. |
| activations.csv | Player AbilityActivate event times in local clock and reconstructed UTC, numeric actor and ability IDs, part and line, and observer's own actor flag. Companions are excluded from this index. The raw log still contains them. |

Game log event UTC assumes the log uses the local clock. The date nearest each observation is used, accounting for midnight. Compare QPC only within one machine. Reconstruct clock changes from timeline.csv before attributing timing shifts to the server. Timestamps on TCP polls, frame presents and log growth have different meanings. Do not subtract half the RTT from every combat event.

The manual gear rating remains separate from the Zeal checkbox and the observed +25% events. The Saved rating row updates when that entry has been written to disk. Changes to a text field take effect when the player clicks Update setup. For cross-checks after the raid, use the original effect and discipline events in the included log slices. The optional comparison tool reads the manual rating column across these releases.

## Build and test

Windows x64 with .NET Framework 4.8 is the intended target. The WinForms app bundles the existing Intel PresentMon helper and licence. The executable is unsigned. No external download is performed. From PowerShell in the source folder run `./build.ps1` then `./Checks.exe`. The build checks the helper hash. The offline checks simulate input files, saved setups and capture counters in a new test directory. They do not launch the game or monitor real connections. Optional replay arguments are the original local Landing Party text file, 1336089.zip, and a previous raid combat file. Use private folders for any replays.

## Private verification in 1.5.0

After Stop & create ZIP, each player can open My button IDs, check the session name against the ZIP and search for the predicted ID. The list includes all approved keybinds, including those with no presses or ability matches. It reflects the keys the mouse or keyboard sends to Windows. A remapped mouse button may therefore appear as a number. The list does not establish that a particular press activated an ability. Report corrections by anonymous ID and ability, keeping the physical keybinds private.

The player can choose Save on this PC before closing or starting another run. It uses Windows data protection for the current account. Only the static keybind order is saved, outside the shared folder. The session name is visible in the filename. Prior recordings cannot be relabelled using a subsequent session. The ZIP schema and analysis are unchanged. A recovered ZIP never contains the private file.

Offline checks cover zero inferred matches, matching the first exported ID to its labelled keybind, modifiers and mouse keys, ID search, local save and reload, session isolation, and exclusion from shared ZIPs.

## Validation for 1.6.5

Offline checks cover chat, manual pauses, focus changes, new pulls, alert suppression and recovery. They also exercise private tests without session output, consent text, report calculations, settings and update URL handling. The notification changes follow feedback from the 1.6.4 pilot. They still need testing in a live raid.

## Validation for 1.6.3

The offline suite covers frame outages, missing frame tails, both offset signs, an explicit UTC offset, rejection of a clock jump or disagreement on validation, pause across pulls, explicit resume, missing samples, stale logs, worker failure warnings, repeat reminder timing and coverage-aware inference. On a synthetic run with 80 covered activations followed by 240 uncovered ones, all 80 matches survived and all 240 later rows stayed marked as partial coverage. The click-through banner and in-game hotkey still need a live game check. A 45-second reminder cannot guarantee a visible notification on every PC.

## Validation for 1.6.2

A synthetic export with four previously skipped quickbar entries imported all four. Simulated checks cover signed wheel deltas, high-resolution steps, focus and modifier changes, chat pause and anonymous export. Live wheel behaviour in SWTOR remains unverified.

## Validation for 1.6.1

Offline tests cover the expanded import, skipped entries, simulated AZERTY labels and raw timing exclusions. Live testing with French Windows and a real SWTOR export remains outstanding.

## Validation for 1.6.0

Run the C# checks, then python -m unittest -q. Run python test_ground.py followed by the path of the newly generated checks folder for nine end-to-end ZIP checks. Offline coverage includes a second press, a click, ambiguous inputs, opt-out, focus loss, pauses, late log arrival, letter privacy, time offsets and the two Toxic Haze target types. Validate on a new volunteer recording before drawing conclusions about real late inputs.

## Validation for 1.5.0

116 recorder checks including button IDs, 113 keybind checks and 10 Python tests passed. An offline replay excluded two boosts belonging to a different player. Replaying with that player assigned as the log owner detected both applications and both removals. No live raid test of this release has been performed.

## Validation for 1.4.3

SWTOR repeats the current discipline when combat starts. Previously the recorder treated this as a spec change and closed the new fight immediately. Version 1.4.3 compares class and discipline IDs within the local character's log. A repeated report leaves combat unchanged, even across log batches. An initial declaration can establish the spec at entry. Changes, invalid declarations, area transitions and exits still close the active context. A discipline report by itself cannot open combat or resume paused sampling.

The offline replay kept all 571 and 1,586 in-combat owner actions in their respective fight records across two pilot exports. These are 40 observed starts covering 26 distinct encounters. The pilot files contained no presses. A synthetic test checked input coverage and export separately. The live test is still outstanding. Before relying on a new run, check that the count rises during a short pull and that SUMMARY.txt reports keybind coverage. Neither a zero count nor missing coverage implies late input.

With the source build, run `Checks.exe --pilot path-to-private-zip` to replay a complete, single-file pilot with batches and a single identified owner. The test reconstructs anonymised combat events, uses simulated focus and supplies no real button states. It does not recover original input, prove capture rate or identify physical keys. No private archives are included.

## Validation for 1.4.2

Fixed a Windows tray tooltip exception after ZIP creation when coverage warnings were present. Tests use the .NET Framework tray control and synthetic exports with logging disabled, empty logs, enabled or paused keybinds, and activations without presses.

93 recorder checks, 84 keybind checks and 10 Python tests passed offline. A synthetic import accepted 12 distinct quickbar letters and excluded a chat binding. Simulated letter presses were tested with and without number presets, including ambiguous pairs. Live raid validation and real XML layout verification remain outstanding.

## Validation for 1.2.0

70 recorder checks, 45 keybind checks and 9 Python tests passed offline. The simulated multi-ability test also ran with the 40-keybind preset, including ambiguous button pairs. Live raid validation remains outstanding.

## Validation for 1.1.0

70 original and export checks, 31 keybind checks and 9 Python checks passed. Development replays fed historical button down/up times and combat-log growth snapshots to a simulated four millisecond poller with uninterrupted focus. The cast recording on 24 December gave correct associations for Affliction, Demolish and Lightning Strike in both halves, with 150 of 204 activations showing a preceding match. The 25 December recording exposed an incorrect match before the clock guard. The final build suppresses its 306 activations for timing analysis. In the 26 December Rapid Shots replay, a known label gave 841 matched activations and 76 with partial coverage. Without a label, the single-ability run correctly offered no control group. These are development checks on reused data. No live raid accuracy or universal capture rate has been established. Run a brief multi-ability check before distributing widely.

The optional offline mixed replay uses Checks.exe --mixed folder against one private historical recording containing inputs.csv, logs.csv and the corresponding combat text through the last logged byte. The harness expects the numeric button format used by the controlled cast recordings. No private recording is bundled.
