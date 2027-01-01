"""Day 216 fan saves and player dispatches for the synthetic replay tests."""
import base64
import struct


def state(update, tick, phase):
    header = struct.pack("<7I", 4, 1, 128, 128, 33, tick, 2651073017)
    snapshot = "WF\t2\nOWNED\t" + base64.b64encode(header).decode()
    return dict(DayNightCycle=dict(DayNumber=216, DayProgress=update / 768),
                WildfireRuntime=dict(Snapshot=snapshot, FirePhaseTicks=phase))


def dispatches(first, count):
    return "".join(f"{(i * 5 + 2) // 3}\t{first + i}\n" for i in range(1, count + 1))
