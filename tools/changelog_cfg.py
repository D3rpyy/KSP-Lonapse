#!/usr/bin/env python3
"""Turn CHANGELOG.md into the Kerbal Changelog file (a KERBALCHANGELOG node), so CHANGELOG.md stays the only changelog
to edit. Without the Kerbal Changelog mod installed the file does nothing.

Usage: python3 -I tools/changelog_cfg.py [CHANGELOG.md] [OUT.cfg]
       defaults: CHANGELOG.md -> GameData/Lonapse/Lonapse-Changelog.cfg

"## x.y.z" (optionally "## x.y.z (YYYY-MM-DD)") starts a version, "### <section>" sets the change type of the bullets
under it, "- " is a change and an indented "- " a sub-point. "For modders" and "Notes" are left out: they don't
change anything for players.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[1]

# CHANGELOG.md section -> Kerbal Changelog type (Add, Change, Deprecate, Remove, Fix, Security, Performance, None)
TYPES = {"new": "Add", "added": "Add", "changed": "Change", "fixed": "Fix", "removed": "Remove",
         "deprecated": "Deprecate", "performance": "Performance", "security": "Security"}
SKIP = {"for modders", "notes"}

HEADER = [
    "\tshowChangelog = True",
    "\tmodName = Lonapse",
    "\tauthor = D3rpyy",
    "\tlicense = MIT (code), CC BY 4.0 (sounds and phrases)",
    "\twebsite = forum.kerbalspaceprogram.com/topic/232071-lonapse-dynamic-radio-chatter-for-crew-and-probes/",
]


def clean(text):
    text = re.sub(r"\*\*(.+?)\*\*", r"\1", text)            # bold
    text = re.sub(r"`([^`]*)`", r"\1", text)                # code
    text = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", text)    # links keep their text
    # a ConfigNode value can't hold braces (they open and close nodes) or // (starts a comment)
    text = text.replace("{", "(").replace("}", ")").replace("//", "/ /")
    return " ".join(text.split())


def parse(markdown):
    versions, version, kind, item = [], None, "Change", None
    for line in markdown.splitlines():
        line = line.rstrip()
        m = re.match(r"^## +v?(\d+(?:\.\d+){1,3})(?:\s*\((\d{4}-\d{2}-\d{2})\))?\s*$", line)
        if m:
            version = {"version": m.group(1), "date": m.group(2), "changes": []}
            versions.append(version)
            kind, item = "Change", None
            continue
        if version is None:
            continue
        m = re.match(r"^### +(.+?)\s*$", line)
        if m:
            section = m.group(1).lower()
            kind = None if section in SKIP else TYPES.get(section, "Change")
            item = None
            continue
        if kind is None:
            continue
        m = re.match(r"^- +(.+)$", line)
        if m:
            item = {"type": kind, "change": clean(m.group(1)), "sub": []}
            version["changes"].append(item)
            continue
        m = re.match(r"^ {2,}- +(.+)$", line)
        if m and item is not None:
            item["sub"].append(clean(m.group(1)))
            continue
        if line.startswith("  ") and line.strip() and item is not None:   # a wrapped bullet goes on
            if item["sub"]:
                item["sub"][-1] += " " + clean(line)
            else:
                item["change"] += " " + clean(line)
            continue
        if not line.strip():
            continue
        item = None   # a plain paragraph (a version's intro) ends the bullet before it
    return [v for v in versions if v["changes"]]


def render(versions):
    out = ["KERBALCHANGELOG", "{"] + HEADER
    for v in versions:
        out += ["\tVERSION", "\t{", "\t\tversion = " + v["version"], "\t\tversionKSP = 1.12"]
        if v["date"]:
            out.append("\t\tversionDate = " + v["date"])
        for c in v["changes"]:
            out += ["\t\tCHANGE", "\t\t{", "\t\t\tchange = " + c["change"], "\t\t\ttype = " + c["type"]]
            out += ["\t\t\tsubchange = " + s for s in c["sub"]]
            out.append("\t\t}")
        out.append("\t}")
    out.append("}")
    return "// Generated from CHANGELOG.md by tools/changelog_cfg.py, edit CHANGELOG.md instead.\n" + "\n".join(out) + "\n"


def main():
    src = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "CHANGELOG.md"
    dst = pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 else ROOT / "GameData/Lonapse/Lonapse-Changelog.cfg"
    versions = parse(src.read_text(encoding="utf-8"))
    if not versions:
        sys.exit("ERROR: no versions found in " + str(src))
    dst.write_text(render(versions), encoding="utf-8", newline="\n")
    print("Wrote %s: %d versions, %d changes" % (dst, len(versions), sum(len(v["changes"]) for v in versions)))


if __name__ == "__main__":
    main()
