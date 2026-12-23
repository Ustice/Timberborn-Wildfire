# Tools behind Forest Watch

[Play a trial](README.md) · [See the results](https://ustice.github.io/Timberborn-Wildfire/)

These are development tools for a private Timberborn test settlement on the Mac. The launcher, C# components and analysis scripts work together. They are still tied to this map, the installed game assemblies and local assets.

| Question | Where to look | What the tool checks |
| --- | --- | --- |
| Can I run an experiment without touching an existing settlement? | [Launcher](play.ts), [session guard](session.ts), [save selector](../field/GroveDrill.cs) | The launcher stages a disposable copy, locks the shared session, loads the specifically named save, then checks the restored mod against its original file inventory. |
| Which beaver actually did the work? | [Traffic recorder](../field/GroveTraffic.cs), [trip checker](../field/worker_paths.py) | Match positions, movement penalty, carried goods, workplace and inventory transfers. Worker numbers are local to one run. |
| Did a second job start after the fire? | [Storage observer](../field/RunnerOutage.cs), [haul checker](../field/check_haul.py) | Separate a fire assignment from an ordinary haul. Look for a matching unload near the entrance and a stock increase when that recording is available. |
| Are two results comparable? | [Paired trial checks](../field/compare_trials.py), [backup comparison](../field/backup_board.py) | Compare starting worlds, the spark, wind samples and individual tree readings up to the first water contact. Native jobs and pickup times can still vary. |
| What survived a restart? | [Checkpoint guard](bucket.ts), [delivery](../field/check_bucket.py), [return](../field/check_return.py), [backup policy](../field/check_backup_resume.py) and [full shift](../field/check_full_shift.py) checks | Compare cargo, route and settlement outcomes across actual game sessions. A matching fire outcome alone cannot establish identical walks. |
| How much does the simulation cost? | [Field probe](../field/README.md), [cost checks](../field/check_cost.py), [route selection](../field/RunnerRoutes.cs) | Keep frame and solver measurements separate from path counts and the time spent choosing a route. |
| How can I review a run on my phone? | [Film exporter](watch-film.ts), [public board](../../../docs/research/grove/index.html) | Review captured frames and publish only selected media and derived results. Keep the trial directories, logs and saves private. |

## What could move into Timberborn Lab?

Lab can own request IDs, transport, session identity and the queue for work on the game thread. Each mod should provide a small set of typed operations. For example, a readiness request needs a boolean reply. Lab should never forward arbitrary command text from a client. Wildfire still decides which operations the current build and access settings permit.

Wildfire's [command host](../../../src/Wildfire.Timberborn/Qa/TimberbornQaCommandHost.cs) can run without the file transport. The current scripts still use local files. The mod has no Lab dependency or network listener. A private experiment used Lab's SDK to request readiness, start a five-second frame capture and read its completed summary twice during a Fire Bell response. The adapter accepted only those three operations over the existing file transport. It rejected repeated request IDs, a different client ID, extra arguments and arbitrary command text before contacting the game. A live Lab connection still needs a handshake, command discovery, queuing and rejection of stale requests after a load.

The session guard and run recorder could also move to Lab. Expose an adapter for choosing the disposable input, collecting observations and checking the restored installation. A comparison tool can then match two recordings up to an event defined by each mod. Keep the meaning of a safe pour, reserve, flame and damaged tree in Wildfire.
