#!/usr/bin/env python3
"""Write a deterministic zip archive: sorted entries, fixed timestamps, fixed compression.

Usage: make_zip.py <source_dir> <destination.zip> <timestamp YYYY-MM-DDTHH:MM:SSZ>
"""

import sys
import zipfile
from datetime import datetime
from pathlib import Path


def main() -> int:
    if len(sys.argv) != 4:
        print(
            "usage: make_zip.py <source_dir> <destination.zip> <timestamp>",
            file=sys.stderr,
        )
        return 2

    source = Path(sys.argv[1]).resolve()
    destination = Path(sys.argv[2]).resolve()
    stamp = datetime.strptime(sys.argv[3].rstrip("Z"), "%Y-%m-%dT%H:%M:%S")
    date_time = (
        stamp.year,
        stamp.month,
        stamp.day,
        stamp.hour,
        stamp.minute,
        stamp.second,
    )

    files = sorted(
        (p for p in source.rglob("*") if p.is_file()),
        key=lambda p: p.relative_to(source).as_posix(),
    )

    destination.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(
        destination, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9
    ) as zf:
        for path in files:
            info = zipfile.ZipInfo(
                path.relative_to(source).as_posix(), date_time=date_time
            )
            info.create_system = 0
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0
            zf.writestr(info, path.read_bytes(), compresslevel=9)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
