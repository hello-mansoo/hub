#!/usr/bin/env python3
"""Which system a change must be tried on: scripts/sides.py [base]

Prints mac=true|false and windows=true|false for .github/workflows/check.yml.
It goes by the files that changed, not by the words in a commit message. A file that is not listed here is tried on both, and so is everything
when there is no base to compare with, which is how scripts/release.sh asks for the full check.
"""
import subprocess, sys

MAC = ("Sources/", "Tests/", "Resources/", "Package.swift", "Package.resolved", "scripts/build.sh", "scripts/sign.sh", "scripts/test.sh", "scripts/get.sh",
       "scripts/dmg-back.swift", "scripts/dmg-layout.py", "scripts/render.swift", "scripts/try-banks.sh", "scripts/try-download.sh", "scripts/try-lid.sh")
WINDOWS = ("windows/", "scripts/try-install.ps1")
NEITHER = ("docs/", "README.md", "AGENTS.md", "CLAUDE.md", "LICENSE")


def among(name, places):
    return any(name.startswith(p) if p.endswith("/") else name == p for p in places)


def sides(names):
    names = [n for n in names if not among(n, NEITHER)]
    return any(not among(n, WINDOWS) for n in names), any(not among(n, MAC) for n in names)


def changed(base):
    """None when it cannot be told"""
    if not base.strip("0"):
        return None
    # Without renames: a file that moved counts where it was and where it is
    said = subprocess.run(["git", "diff", "--name-only", "--no-renames", "-z", base, "HEAD"], capture_output=True, text=True, encoding="utf-8")
    return [n for n in said.stdout.split("\0") if n] or None if said.returncode == 0 else None


if __name__ == "__main__":
    names = changed(sys.argv[1] if len(sys.argv) > 1 else "")
    mac, windows = sides(names) if names else (True, True)
    print(f"mac={str(mac).lower()}\nwindows={str(windows).lower()}")
