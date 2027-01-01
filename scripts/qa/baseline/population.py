"""Compare native population counts at every tick of a local replay."""
import re


def read_population(folder, end=288):
    path = folder / "population.tsv"
    markers = [line for line in (folder / "game.log").read_text().splitlines()
               if line.startswith("BASELINE population")]
    if not markers and not path.exists():
        return None  # Recordings before the population check.
    if markers != [f"BASELINE population samples={end + 1}"] or not path.is_file():
        raise ValueError("Missing or invalid population recording")
    rows = []
    for tick, line in enumerate(path.read_text().splitlines()):
        if not re.fullmatch(r"[0-9]+(?:\t[0-9]+){3}", line):
            raise ValueError(f"Invalid population at tick {tick}")
        observed, adults, children, bots = map(int, line.split("\t"))
        if observed != tick:
            raise ValueError(f"Expected population at tick {tick}")
        rows.append((adults, children, bots))
    if len(rows) != end + 1:
        raise ValueError("Incomplete population recording")
    return rows


def paired_population(control, wildfire, end=288):
    a, b = read_population(control, end), read_population(wildfire, end)
    if a is None and b is None:
        return None
    if a is None or b is None:
        raise ValueError("Mixed population recording protocols")
    for tick, (left, right) in enumerate(zip(a, b, strict=True)):
        if left != right:
            raise ValueError(f"Different population at tick {tick} (adults, children, bots): {left} vs {right}")
    return history(a)


def history(rows):
    return [dict(tick=tick, adults=adults, children=children, bots=bots)
            for tick, (adults, children, bots) in enumerate(rows)
            if tick == 0 or tick == len(rows) - 1 or rows[tick] != rows[tick - 1]]
