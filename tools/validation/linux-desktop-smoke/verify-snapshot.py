#!/usr/bin/env python3
import hashlib
import os
import pathlib
import subprocess
import sys

root = pathlib.Path(sys.argv[1]).resolve()
commit = sys.argv[2]
algorithm = subprocess.check_output(["git", "rev-parse", "--show-object-format"], text=True).strip()
entries = subprocess.check_output(["git", "ls-tree", "-rz", "--full-tree", commit])
expected = set()
errors = []
for entry in entries.split(b"\0"):
    if not entry:
        continue
    metadata, raw_name = entry.split(b"\t", 1)
    mode, kind, object_id = metadata.split()
    name = os.fsdecode(raw_name)
    expected.add(name)
    path = root / name
    if kind != b"blob" or mode == b"120000" or path.is_symlink() or not path.is_file():
        errors.append(name)
        continue
    content = path.read_bytes()
    digest = hashlib.new(algorithm, b"blob " + str(len(content)).encode() + b"\0" + content).hexdigest()
    if digest.encode() != object_id:
        errors.append(name)
actual = set()
for directory, dirs, files in os.walk(root, followlinks=False):
    for name in dirs + files:
        path = pathlib.Path(directory) / name
        if path.is_symlink():
            errors.append(str(path.relative_to(root)))
    for name in files:
        actual.add(str((pathlib.Path(directory) / name).relative_to(root)))
errors.extend(sorted(actual - expected))
if errors:
    print("Snapshot différent du commit : " + ", ".join(errors), file=sys.stderr)
    sys.exit(1)
print(f"Snapshot vérifié : {len(expected)} fichiers, commit {commit}, {algorithm}.")
