#!/usr/bin/env python3
"""Backend availability from the "Uptime check" workflow runs.

Usage: python3 tools/uptime_report.py [FROM_DATE] [TO_DATE]   (dates as YYYY-MM-DD, Vietnam time)

Counts only scheduled runs that started between 06:00 and 22:00 Vietnam time. Manual runs are left
out so a check run by hand cannot raise the figure. Needs the GitHub CLI (gh), signed in.
"""
import json
import subprocess
import sys
from datetime import datetime, timedelta, timezone

VN = timezone(timedelta(hours=7))


def main() -> None:
    start = datetime.fromisoformat(sys.argv[1]).replace(tzinfo=VN) if len(sys.argv) > 1 else None
    end = datetime.fromisoformat(sys.argv[2]).replace(tzinfo=VN) + timedelta(days=1) if len(sys.argv) > 2 else None
    raw = subprocess.run(
        ["gh", "run", "list", "--workflow", "uptime.yml", "--limit", "5000",
         "--json", "conclusion,createdAt,event,status,url"],
        check=True, capture_output=True, text=True).stdout
    up, down = 0, []
    for run in json.loads(raw):
        if run["event"] != "schedule" or run["status"] != "completed":
            continue
        at = datetime.fromisoformat(run["createdAt"].replace("Z", "+00:00")).astimezone(VN)
        if not 6 <= at.hour < 22 or (start and at < start) or (end and at >= end):
            continue
        if run["conclusion"] == "success":
            up += 1
        elif run["conclusion"] == "failure":
            down.append((at, run["url"]))
        # cancelled or skipped runs say nothing about the backend and are not counted
    total = up + len(down)
    if total == 0:
        print("No completed scheduled checks in this period.")
        return
    print(f"Checks: {total}  up: {up}  down: {len(down)}  availability: {100 * up / total:.2f}%")
    for at, url in sorted(down):
        print(f"  down at {at:%Y-%m-%d %H:%M} (UTC+7)  {url}")


if __name__ == "__main__":
    main()
