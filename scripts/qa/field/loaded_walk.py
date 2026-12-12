"""Export the paired, post-save distance trace. Never emit names, IDs, or save content."""
import json
import sys
from pathlib import Path

from check_bucket import compare
from worker_paths import require


if __name__ == '__main__':
    control, automatic, panel, output = map(Path, sys.argv[1:])
    first = compare(control, automatic)
    second = compare(control, panel)
    require(first == second, 'The two reloads did not take the same walk')
    distances = [[step, round(error, 6)] for step, _, _, error in second]
    output.write_text('const drift=' + json.dumps(distances, separators=(',', ':')) + '\n')
