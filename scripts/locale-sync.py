#!/usr/bin/env python3
"""Keeps the thirty-one translated locale files level with the English source.

The app ships thirty-two JSON files in ``locales/`` and every one of them must carry the same
keys. Two things go wrong quietly, and neither shows up as a crash:

  * a new key lands in ``locales/en-US.json`` and nowhere else, so that one line reads English
    in all thirty-one other languages;
  * the English text of an existing key is reworded, the key name still matches everywhere, so
    thirty-one files now say something the interface no longer says.

The first is a missing key and is easy to see. The second is a *stale* key and is invisible
without a record of what the English used to be. ``scripts/locale-source-hashes.json`` is that
record: a twelve-character SHA-256 of each English value, refreshed only when the translations
for that key have actually been updated.

Commands
--------
    --diff                  JSON report of missing, stale and extra keys.
    --check                 Exit 0 only when the three lists are empty and placeholders match.
    --apply <patch.json>    Merge a delta ``{"<locale>": {"<key>": "<text>"}}``.
    --apply <patch.json> --locale <code>
                            Merge one locale's delta.
    --ack-unchanged a,b,c   Accept English edits that need no retranslation (punctuation only).

The script has no third-party dependencies, writes with ``ensure_ascii=False, indent=2`` and a
trailing newline, and replaces files atomically so a half-written locale can never be committed.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import tempfile
from collections import OrderedDict

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOCALES = os.path.join(ROOT, "locales")
HASHES = os.path.join(ROOT, "scripts", "locale-source-hashes.json")
ENGLISH = os.path.join(LOCALES, "en-US.json")
REGISTRY = os.path.join(LOCALES, "registry.json")

PLACEHOLDER = re.compile(r"\{([A-Za-z0-9_.]+)\}")

# The English the app is written in, and the language every other file is measured against.
SOURCE = "en-US"


# --------------------------------------------------------------------------- io


def read_json(path):
    with open(path, encoding="utf-8-sig") as handle:
        return json.load(handle, object_pairs_hook=OrderedDict)


def write_json(path, data):
    """Atomic, deterministic, and identical to how the locale files are already stored."""
    payload = json.dumps(data, ensure_ascii=False, indent=2) + "\n"
    directory = os.path.dirname(path)
    handle, temporary = tempfile.mkstemp(dir=directory, prefix=".locale-", suffix=".tmp")
    try:
        with os.fdopen(handle, "w", encoding="utf-8", newline="\n") as out:
            out.write(payload)
        os.replace(temporary, path)
    except BaseException:
        try:
            os.unlink(temporary)
        except OSError:
            pass
        raise


def hash_of(text):
    """Twelve hex characters: long enough that two English sentences never collide."""
    return hashlib.sha256(text.encode("utf-8")).hexdigest()[:12]


# ------------------------------------------------------------------ the corpus


def locale_codes():
    registry = read_json(REGISTRY)
    return [entry["code"] for entry in registry["locales"]]


def english_keys():
    return list(read_json(ENGLISH).keys())


def load_hashes():
    if not os.path.exists(HASHES):
        return {}
    return OrderedDict(read_json(HASHES).get("keys", {}))


def placeholders(text):
    return sorted(set(PLACEHOLDER.findall(text or "")))


def read_locale(code):
    path = os.path.join(LOCALES, "%s.json" % code)
    if not os.path.exists(path):
        return None
    return read_json(path)


# ------------------------------------------------------------------ analysis


def analyse():
    """One pass over every file: what is missing, what went stale, what is left over."""
    english = read_json(ENGLISH)
    keys = list(english.keys())
    recorded = load_hashes()
    codes = [code for code in locale_codes() if code != SOURCE]

    missing = OrderedDict()
    stale = OrderedDict()
    extra = OrderedDict()
    placeholder_mismatch = OrderedDict()

    for key in keys:
        wanted = placeholders(english[key])
        gone_from = []
        wrong_placeholders = []

        for code in codes:
            data = read_locale(code)
            if data is None:
                gone_from.append(code)
                continue
            value = data.get(key)
            if value is None or not str(value).strip():
                gone_from.append(code)
                continue
            if placeholders(value) != wanted:
                wrong_placeholders.append({"locale": code, "found": placeholders(value), "expected": wanted})

        if gone_from:
            missing[key] = OrderedDict([("english", english[key]), ("locales", gone_from)])
        if wrong_placeholders:
            placeholder_mismatch[key] = wrong_placeholders

        before = recorded.get(key)
        if before is not None and before != hash_of(english[key]):
            stale[key] = OrderedDict([("hash", before), ("english", english[key])])

    known = set(keys)
    for code in codes:
        data = read_locale(code)
        if data is None:
            continue
        for key in data.keys():
            if key not in known:
                extra.setdefault(key, []).append(code)
    extra = OrderedDict((key, OrderedDict([("locales", codes_with)])) for key, codes_with in extra.items())

    return OrderedDict(
        [
            ("keys", len(keys)),
            ("locales", len(codes)),
            ("missing", missing),
            ("stale", stale),
            ("extra", extra),
            ("placeholderMismatch", placeholder_mismatch),
        ]
    )


def summary_lines(report):
    lines = []

    for key, detail in report["missing"].items():
        shown = ", ".join(detail["locales"][:6])
        more = "" if len(detail["locales"]) <= 6 else " (+%d more)" % (len(detail["locales"]) - 6)
        lines.append("missing  %-50s %s%s" % (key, shown, more))

    for key, detail in report["stale"].items():
        lines.append(
            "stale    %-50s recorded %s, English now: %s"
            % (key, detail["hash"], detail["english"][:70])
        )

    for key, detail in report["extra"].items():
        lines.append("extra    %-50s %s" % (key, ", ".join(detail["locales"][:6])))

    for key, entries in report["placeholderMismatch"].items():
        for entry in entries:
            lines.append(
                "placeholders %-45s %s has %s, expected %s"
                % (key, entry["locale"], entry["found"], entry["expected"])
            )

    return lines


# --------------------------------------------------------------------- apply


def apply_patch(patch_path, only_locale=None):
    patch = read_json(patch_path)
    english = read_json(ENGLISH)
    order = list(english.keys())
    recorded = load_hashes()

    if only_locale is not None:
        # Either the patch is already keyed by locale and we keep one, or it is a bare
        # {key: text} map meant for that locale alone.
        if set(patch.keys()) <= set(order):
            patch = {only_locale: patch}
        else:
            patch = {only_locale: patch.get(only_locale, {})}

    touched = set()
    problems = []
    written = 0

    for code, updates in patch.items():
        path = os.path.join(LOCALES, "%s.json" % code)
        if not os.path.exists(path):
            problems.append("%s is not a bundled locale." % code)
            continue

        data = read_locale(code)
        for key, value in updates.items():
            if key not in english:
                problems.append("%s: '%s' is not a key in en-US.json." % (code, key))
                continue
            if str(value).strip() == "":
                problems.append("%s: '%s' was given an empty translation." % (code, key))
                continue
            wanted = placeholders(english[key])
            found = placeholders(value)
            if found != wanted:
                problems.append(
                    "%s: '%s' placeholders are %s, English wants %s." % (code, key, found, wanted)
                )
                continue
            data[key] = value
            touched.add(key)

        # Every file is rewritten in the source's key order, so a key deleted from en-US.json falls
        # away with the walk: en-US.json is the only list of keys there is.
        write_json(path, OrderedDict((key, data[key]) for key in order if key in data))
        written += 1

    if problems:
        for problem in problems:
            print("FAIL  " + problem, file=sys.stderr)
        print("Nothing hashed: fix the patch and run again.", file=sys.stderr)
        return 1

    codes = [code for code in locale_codes() if code != SOURCE]
    refreshed = []
    for key in sorted(touched):
        complete = True
        for code in codes:
            data = read_locale(code)
            if data is None or not str(data.get(key, "")).strip():
                complete = False
                break
        if complete:
            recorded[key] = hash_of(english[key])
            refreshed.append(key)

    recorded = OrderedDict((key, recorded[key]) for key in order if key in recorded)
    write_hashes(recorded)

    print("Applied %d key(s) across %d file(s)." % (len(touched), written))
    if refreshed:
        print("Hashes refreshed for: %s" % ", ".join(refreshed))
    return 0


def write_hashes(recorded):
    payload = OrderedDict()
    payload["note"] = (
        "SHA-256 of each English value in locales/en-US.json, first 12 hex characters. "
        "Refresh an entry only once all thirty-one translations for that key have been updated, "
        "which scripts/locale-sync.py --apply does for you."
    )
    payload["keys"] = recorded
    write_json(HASHES, payload)


def acknowledge(keys):
    english = read_json(ENGLISH)
    recorded = load_hashes()
    order = list(english.keys())
    changed = []

    for key in keys:
        key = key.strip()
        if not key:
            continue
        if key not in english:
            print("FAIL  '%s' is not a key in en-US.json." % key, file=sys.stderr)
            return 1
        recorded[key] = hash_of(english[key])
        changed.append(key)

    recorded = OrderedDict((key, recorded[key]) for key in order if key in recorded)
    write_hashes(recorded)
    print("Acknowledged %d key(s) as needing no retranslation: %s" % (len(changed), ", ".join(changed)))
    return 0


def seed():
    """Record the current English as translated: only correct when every locale is in parity."""
    english = read_json(ENGLISH)
    report = analyse()
    if report["missing"]:
        print(
            "Refusing to seed: %d key(s) are not translated yet. Run --diff."
            % len(report["missing"]),
            file=sys.stderr,
        )
        return 1
    write_hashes(OrderedDict((key, hash_of(english[key])) for key in english.keys()))
    print("Recorded %d key(s) from en-US.json." % len(english))
    return 0


# ---------------------------------------------------------------------- main


def main(argv=None):
    parser = argparse.ArgumentParser(
        description="Keep the 31 translated locale files level with locales/en-US.json.",
        epilog="Exit code 0 means the corpus is level; 1 means it is not.",
    )
    parser.add_argument("--diff", action="store_true", help="print a JSON report of what is out of date")
    parser.add_argument("--check", action="store_true", help="exit 1 unless every locale is level")
    parser.add_argument("--apply", metavar="PATCH", help="merge a delta patch into the locale files")
    parser.add_argument("--locale", metavar="CODE", help="with --apply, restrict the patch to one locale")
    parser.add_argument(
        "--ack-unchanged",
        metavar="KEYS",
        help="comma-separated keys whose English edit needs no retranslation (punctuation only)",
    )
    parser.add_argument("--seed", action="store_true", help="record the current English as translated")
    parser.add_argument("--quiet", action="store_true", help="print nothing when the corpus is level")

    args = parser.parse_args(argv)

    if args.seed:
        return seed()
    if args.ack_unchanged:
        return acknowledge(args.ack_unchanged.split(","))
    if args.apply:
        return apply_patch(args.apply, args.locale)

    report = analyse()
    failures = summary_lines(report)

    if args.diff:
        print(json.dumps(report, ensure_ascii=False, indent=2))
        return 0 if not failures else 1

    if failures:
        print("The locale files are not level with en-US.json:\n")
        for line in failures[:80]:
            print("  " + line)
        if len(failures) > 80:
            print("  ... %d more" % (len(failures) - 80))
        print("\nFix: python scripts/locale-sync.py --diff, then --apply with a delta patch.")
        return 1

    if not args.quiet:
        print(
            "%d keys, %d translated files, all level: no missing, no stale, no extra, "
            "placeholders match." % (report["keys"], report["locales"])
        )
    return 0


if __name__ == "__main__":
    sys.exit(main())
