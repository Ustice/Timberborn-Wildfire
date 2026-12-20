"""Compare every ZIP member to staging in one pass without extracting any paths."""
import json
from pathlib import Path
import stat
import sys
from zipfile import BadZipFile, ZipFile


def verify(archive, staging, folder, files):
    expected = {folder + "/" + path: staging / path for path in files}
    seen = set()
    for member in archive.infolist():
        name = member.filename
        if name.startswith("__MACOSX/") or "/._" in name:
            raise ValueError(f"Release zip contains a macOS resource fork: {name}")
        if name in seen or name != member.orig_filename:
            raise ValueError(f"Unexpected or duplicate release zip entry: {name}")
        seen.add(name)
        kind = stat.S_IFMT(member.external_attr >> 16)
        if member.is_dir():
            # zip -r includes empty source folders as well as parents of files.
            parts = name[:-1].split("/")
            if (parts[0] != folder or "\\" in name or any(p in ("", ".", "..") for p in parts)
                    or kind not in (0, stat.S_IFDIR) or member.file_size
                    or not staging.joinpath(*parts[1:]).is_dir()):
                raise ValueError(f"Unexpected release zip directory: {name}")
            continue
        path = expected.pop(name, None)
        if path is None or kind not in (0, stat.S_IFREG):
            raise ValueError(f"Unexpected release zip entry: {name}")
        if member.file_size != path.stat().st_size:
            raise ValueError(f"Release zip differs from staged file: {name}")
        # Reading to EOF also checks the member CRC, including for empty files.
        with archive.open(member) as packed, path.open("rb") as source:
            while chunk := packed.read(256 * 1024):
                if chunk != source.read(len(chunk)):
                    raise ValueError(f"Release zip differs from staged file: {name}")
            if source.read(1):
                raise ValueError(f"Release zip differs from staged file: {name}")
    if expected:
        raise ValueError(f"Release zip is missing {next(iter(expected))}")


if __name__ == "__main__":
    try:
        with ZipFile(sys.argv[1]) as package:
            verify(package, Path(sys.argv[2]), sys.argv[3], json.load(sys.stdin))
    except (BadZipFile, OSError, RuntimeError, ValueError) as error:
        sys.exit(str(error))
