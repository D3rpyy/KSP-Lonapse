#!/usr/bin/env python3
"""Upload a release zip to SpaceDock, with the CHANGELOG.md section of that version as raw Markdown.

Usage: python3 -I tools/spacedock_upload.py VERSION ZIP [--changelog CHANGELOG.md] [--avc Lonapse.version] [--dry-run]

The login comes from the environment variables SPACEDOCK_USERNAME and SPACEDOCK_PASSWORD.
A version that is already on SpaceDock is skipped, so running it again is safe.
--dry-run only prints what would be sent. It needs no login and no network.
"""
import argparse
import http.cookiejar
import json
import os
import pathlib
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid

MOD_ID = 4786
SITE = "https://spacedock.info"
# the upload form of SpaceDock sends chunks too, so one request never holds the whole zip
CHUNK = 2_000_000
CHANGELOG_LIMIT = 10_000
MORE = "\n\nThe full changelog is on [GitHub](https://github.com/D3rpyy/KSP-Lonapse/blob/main/CHANGELOG.md).\n"


def changelog_section(markdown, version):
    """Only the section of this version, heading included, with its Markdown untouched."""
    lines = markdown.splitlines()
    heading = re.compile(r"^## +v?" + re.escape(version) + r"(?:\s|$)")
    start = next((i for i, line in enumerate(lines) if heading.match(line)), None)
    if start is None:
        sys.exit(f"ERROR: the changelog has no entry for {version}")
    end = next((i for i in range(start + 1, len(lines)) if lines[i].startswith("## ")), len(lines))
    text = "\n".join(lines[start:end]).strip() + "\n"
    if len(text) > CHANGELOG_LIMIT:
        # cut on a whole line, because a missing upload breaks CKAN and a shorter changelog does not
        text = text[:CHANGELOG_LIMIT - len(MORE)].rsplit("\n", 1)[0].rstrip() + MORE
        print(f"WARNING: the changelog is over {CHANGELOG_LIMIT} characters, so the end is cut off")
    return text


def request(opener, url, body=None, content_type=None):
    headers = {"Accept": "application/json", "User-Agent": "spacedock-upload"}
    if content_type:
        headers["Content-Type"] = content_type
    try:
        # the last chunk can take a while, SpaceDock scans the zip before it answers
        with opener.open(urllib.request.Request(url, body, headers), timeout=600) as response:
            data = json.load(response)
    except urllib.error.HTTPError as error:
        raw = error.read().decode("utf-8", "replace")
        try:
            reason = json.loads(raw)["reason"]
        except (ValueError, KeyError, TypeError):
            reason = raw[:300]
        sys.exit(f"ERROR: SpaceDock answered {error.code}: {reason}")
    except (OSError, ValueError) as error:
        sys.exit(f"ERROR: no usable answer from SpaceDock: {error}")
    if isinstance(data, dict) and data.get("error"):
        sys.exit(f"ERROR: SpaceDock refused it: {data.get('reason')}")
    return data


def multipart(fields, filename, chunk):
    boundary = uuid.uuid4().hex
    parts = [f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode()
             for name, value in fields.items()]
    parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="zipball"; filename="{filename}"\r\n'
                 "Content-Type: application/zip\r\n\r\n".encode())
    return b"".join(parts) + chunk + f"\r\n--{boundary}--\r\n".encode(), f"multipart/form-data; boundary={boundary}"


def has_version(opener, site, version):
    mod = request(opener, f"{site}/api/mod/{MOD_ID}")
    return any(v["friendly_version"] == version for v in mod["versions"])


def main():
    parser = argparse.ArgumentParser(description="Upload a Lonapse release to SpaceDock")
    parser.add_argument("version")
    parser.add_argument("zip", type=pathlib.Path)
    parser.add_argument("--changelog", type=pathlib.Path, default=pathlib.Path("CHANGELOG.md"))
    parser.add_argument("--avc", type=pathlib.Path, default=pathlib.Path("GameData/Lonapse/Lonapse.version"))
    parser.add_argument("--site", default=SITE, help="another server, for testing")
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args()

    changelog = changelog_section(args.changelog.read_text(encoding="utf-8"), args.version)
    ksp = json.loads(args.avc.read_text(encoding="utf-8"))["KSP_VERSION"]
    game_version = f"{ksp['MAJOR']}.{ksp['MINOR']}.{ksp['PATCH']}"
    size = args.zip.stat().st_size
    print(f"Lonapse {args.version} for KSP {game_version}, {size} bytes, changelog of {len(changelog)} characters")
    if args.dry_run:
        print(changelog)
        return

    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    if has_version(opener, args.site, args.version):
        print("Already on SpaceDock, nothing to do")
        return

    username, password = os.environ.get("SPACEDOCK_USERNAME"), os.environ.get("SPACEDOCK_PASSWORD")
    if not username or not password:
        sys.exit("ERROR: SPACEDOCK_USERNAME and SPACEDOCK_PASSWORD are not set")
    request(opener, f"{args.site}/api/login",
            urllib.parse.urlencode({"username": username, "password": password}).encode(),
            "application/x-www-form-urlencoded")

    count = (size + CHUNK - 1) // CHUNK
    with args.zip.open("rb") as file:
        for index in range(count):
            # a failed chunk is not sent again, because SpaceDock could then add it to the zip twice
            fields = {"version": args.version, "game-version": game_version, "changelog": changelog,
                      "notify-followers": "true", "dztotalchunkcount": count, "dzchunkindex": index}
            body, content_type = multipart(fields, args.zip.name, file.read(CHUNK))
            request(opener, f"{args.site}/api/mod/{MOD_ID}/update", body, content_type)
            print(f"Sent chunk {index + 1} of {count}", flush=True)

    if not has_version(opener, args.site, args.version):
        sys.exit("ERROR: the upload finished, but SpaceDock does not list the version")
    print(f"Published on {args.site}/mod/{MOD_ID}")


if __name__ == "__main__":
    main()
