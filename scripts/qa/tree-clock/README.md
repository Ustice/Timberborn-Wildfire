# Native tick experiment

Timberborn 1.1.2.9 on the M2 Pro. The shared tree rule ran in the game, fed by the same prescribed contact schedule as the [Unity replay](../../../docs/research/tree/README.md). There was no GPU plume, world mutation or visible flame in this probe. We measured scheduling and tree state only.

Each native tick granted 0.6 seconds, enough for 24 fuel steps at 25 ms. Both speed settings reached 720 steps in 30 native ticks. At normal speed, after ten ticks, 90 paused update frames passed with zero additional ticks. Fuel stayed at 9 units. The 36 sampled states were identical between 1× and 3×. Maximum absolute difference from the rounded Unity table was 0.000000496. The capture took about 17.43 and 6.00 wall seconds excluding the mid-burn pause. Startup phase affects elapsed time. Do not infer a benchmark from these two durations.

Putting all 24 GPU steps on the tick thread could create spikes. Keep heat exchange at a fixed step count and measure the burst in the game before adopting that scheduling strategy. Render interpolation must not advance combustion. The simple elapsed accumulator here has no save state or long-term drift correction.

Build with dotnet build in this directory. Only use in a separate development mod on an isolated copy named QA-Clock90-Disposable. It will change speeds and end paused. The recorded run used a unique disposable name with a temporary menu loader and automatic exit. Neither is included in the reusable probe. Keep the normal installation and saves outside the experiment. The game may create an autosave on exit.

Run python3 verify.py to check [the captured readings](clock.trace). An optional file argument accepts another trace or Player.log from a single probe run.
