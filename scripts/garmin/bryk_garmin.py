"""Bryk <-> Garmin Connect bridge (demo-grade, personal account).

Uses the community `garminconnect` library (unofficial Garmin Connect API) until Bryk is approved for
Garmin's official Health/Activity API. Credentials are typed by the athlete into this terminal only;
what is kept on disk is the OAuth token pair Garmin issues, in %USERPROFILE%\\.bryk\\garmin-tokens.

  login                      interactive: prompts for email, password (hidden) and MFA code if asked
  status                     prints {"connected": bool, "displayName": str|null}
  fetch --days N --out DIR   downloads the ORIGINAL (.fit) file of every activity in the last N days
                             into DIR and prints a JSON manifest on stdout
  logout                     deletes the saved tokens

Every non-interactive command prints exactly one JSON document on stdout; diagnostics go to stderr.
"""

from __future__ import annotations

import argparse
import getpass
import io
import json
import os
import sys
import zipfile
from datetime import date, timedelta
from pathlib import Path

TOKEN_DIR = Path(os.environ.get("BRYK_GARMIN_TOKENS", Path.home() / ".bryk" / "garmin-tokens"))


def _emit(payload: dict) -> None:
    sys.stdout.write(json.dumps(payload))
    sys.stdout.flush()


def _client():
    from garminconnect import Garmin

    if not (TOKEN_DIR / "garmin_tokens.json").is_file():
        return None
    api = Garmin()
    api.login(str(TOKEN_DIR))
    return api


def cmd_login(_: argparse.Namespace) -> int:
    from garminconnect import Garmin

    print("Sign in to Garmin Connect for Bryk. Your password is sent to Garmin only and is not stored.")
    email = input("Garmin email: ").strip()
    password = getpass.getpass("Garmin password: ")
    TOKEN_DIR.mkdir(parents=True, exist_ok=True)
    api = Garmin(email, password, prompt_mfa=lambda: input("Garmin verification code: ").strip())
    api.login(str(TOKEN_DIR))
    print(f"Connected as {api.get_full_name() or email}. Tokens saved to {TOKEN_DIR}")
    return 0


def cmd_status(_: argparse.Namespace) -> int:
    try:
        api = _client()
        if api is None:
            _emit({"connected": False, "displayName": None})
            return 0
        _emit({"connected": True, "displayName": api.get_full_name()})
    except Exception as exc:  # expired/revoked tokens, network
        print(f"status failed: {exc}", file=sys.stderr)
        _emit({"connected": False, "displayName": None, "error": str(exc)})
    return 0


def cmd_fetch(args: argparse.Namespace) -> int:
    from garminconnect import Garmin

    api = _client()
    if api is None:
        _emit({"error": "not_connected", "activities": []})
        return 2

    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    end = date.today()
    start = end - timedelta(days=args.days)
    activities = api.get_activities_by_date(start.isoformat(), end.isoformat())

    manifest = []
    for a in activities:
        activity_id = str(a.get("activityId"))
        entry = {
            "activityId": activity_id,
            "name": a.get("activityName"),
            "type": (a.get("activityType") or {}).get("typeKey"),
            "startTimeLocal": a.get("startTimeLocal"),
            "durationSeconds": a.get("duration"),
            "distanceMeters": a.get("distance"),
            "file": None,
            "error": None,
        }
        try:
            blob = api.download_activity(activity_id, dl_fmt=Garmin.ActivityDownloadFormat.ORIGINAL)
            # ORIGINAL is a zip holding the device's .fit (occasionally a raw .fit).
            if blob[:2] == b"PK":
                with zipfile.ZipFile(io.BytesIO(blob)) as zf:
                    fit_names = [n for n in zf.namelist() if n.lower().endswith(".fit")]
                    if not fit_names:
                        raise ValueError("no .fit inside the download")
                    blob = zf.read(fit_names[0])
            target = out / f"garmin-{activity_id}.fit"
            target.write_bytes(blob)
            entry["file"] = str(target)
        except Exception as exc:
            entry["error"] = str(exc)
            print(f"download {activity_id} failed: {exc}", file=sys.stderr)
        manifest.append(entry)

    _emit({"from": start.isoformat(), "to": end.isoformat(), "activities": manifest})
    return 0


def cmd_logout(_: argparse.Namespace) -> int:
    for name in ("garmin_tokens.json", "oauth1_token.json", "oauth2_token.json"):
        (TOKEN_DIR / name).unlink(missing_ok=True)
    _emit({"connected": False})
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("login").set_defaults(func=cmd_login)
    sub.add_parser("status").set_defaults(func=cmd_status)
    fetch = sub.add_parser("fetch")
    fetch.add_argument("--days", type=int, default=7)
    fetch.add_argument("--out", required=True)
    fetch.set_defaults(func=cmd_fetch)
    sub.add_parser("logout").set_defaults(func=cmd_logout)
    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
