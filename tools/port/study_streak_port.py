#!/usr/bin/env python3
"""
Python port of the study-streak and review-calendar logic, proven here before
any C#.

The feature: a streak counter ("current" and "longest") plus a month heatmap of
study activity. A day counts as a STUDY DAY if the person did ANY review
activity that day — a spaced-repetition card review OR a quiz sitting (decided).

Where the risk is, and why this is ported:

  1. DAY BUCKETING. Activity has to be bucketed into the person's LOCAL calendar
     day, not UTC. A quiz sat at 11pm and SR done at 1am are DIFFERENT days; a
     naive UTC bucket would merge or split days wrongly near midnight. The C#
     will bucket at the moment activity happens (local DateOnly), so this port
     reasons over a set of local dates and pins the two bucketing rules.

  2. CURRENT-STREAK GRACE. The subtle one. "Current streak" = the run of
     consecutive study days ending at today — BUT a streak that was alive
     yesterday must NOT read as zero just because today is not over and you
     have not studied yet. So:
        - studied today  -> streak counts back from today
        - not today, but studied yesterday -> streak counts back from yesterday
          (today is still "in progress", the streak is intact)
        - not today AND not yesterday -> current streak is 0 (broken)
     Getting this wrong either punishes someone at 9am for not having studied
     yet, or claims a streak that actually broke two days ago.

  3. LONGEST STREAK = the longest run of consecutive days anywhere in history,
     independent of today.

  4. CALENDAR BUCKETS for the heatmap: per day, how many activities (for shading
     intensity), over a given month window.

All dates here are LOCAL calendar dates (datetime.date), exactly what the C#
feeds in after bucketing. The port never touches time zones itself — that
conversion is the C#'s job at record time; here we prove the math on clean
local dates, which is where the logic lives.
"""

from __future__ import annotations

from dataclasses import dataclass
from datetime import date, timedelta


# --- 1. Bucketing (modelled; the C# does the real tz conversion) ----------- #
#
# We model the CONTRACT: an attempt's local date, and a review's local date,
# both collapse to a date. Duplicates within a day collapse to one "study day"
# for streak purposes, but the per-day COUNT is kept for heatmap intensity.

def study_days(activity_dates: list[date]) -> set[date]:
    """The distinct set of days on which anything happened."""
    return set(activity_dates)


def day_counts(activity_dates: list[date]) -> dict[date, int]:
    """How many activities per day (heatmap intensity)."""
    counts: dict[date, int] = {}
    for d in activity_dates:
        counts[d] = counts.get(d, 0) + 1
    return counts


# --- 2 + 3. Streaks --------------------------------------------------------- #

def current_streak(days: set[date], today: date) -> int:
    """
    Consecutive study days ending at today, with the "today not over yet" grace:
    anchor at today if studied today, else at yesterday if studied yesterday,
    else the streak is broken (0).
    """
    if not days:
        return 0

    if today in days:
        anchor = today
    elif (today - timedelta(days=1)) in days:
        anchor = today - timedelta(days=1)
    else:
        return 0

    count = 0
    cursor = anchor
    while cursor in days:
        count += 1
        cursor -= timedelta(days=1)
    return count


def longest_streak(days: set[date]) -> int:
    """The longest run of consecutive days anywhere in the set."""
    if not days:
        return 0

    best = 0
    for d in days:
        # Only start counting from the beginning of a run (no day before it),
        # so each run is measured once. O(n) over the set.
        if (d - timedelta(days=1)) in days:
            continue
        length = 0
        cursor = d
        while cursor in days:
            length += 1
            cursor += timedelta(days=1)
        best = max(best, length)
    return best


# --- 4. Calendar window ----------------------------------------------------- #

@dataclass
class CalendarCell:
    day: date
    count: int          # activities that day
    in_streak: bool     # part of the CURRENT streak (for highlight)


def month_cells(
    counts: dict[date, int],
    year: int,
    month: int,
    current_streak_days: set[date],
) -> list[CalendarCell]:
    """
    One cell per day of the given month, in order. count 0 = no activity.
    in_streak marks days that belong to the current streak, for the UI accent.
    """
    # First of the month.
    cursor = date(year, month, 1)
    cells: list[CalendarCell] = []
    while cursor.month == month:
        cells.append(CalendarCell(
            day=cursor,
            count=counts.get(cursor, 0),
            in_streak=cursor in current_streak_days,
        ))
        cursor += timedelta(days=1)
    return cells


def current_streak_day_set(days: set[date], today: date) -> set[date]:
    """The exact days that make up the current streak (for heatmap highlight)."""
    n = current_streak(days, today)
    if n == 0:
        return set()
    anchor = today if today in days else today - timedelta(days=1)
    return {anchor - timedelta(days=i) for i in range(n)}


# --- Tests ------------------------------------------------------------------ #

def _check(name, cond):
    print(("PASS " if cond else "FAIL ") + name)
    if not cond:
        raise SystemExit(1)


D = date  # alias


def test_current_streak_studied_today():
    today = D(2026, 10, 12)
    days = {D(2026, 10, 10), D(2026, 10, 11), D(2026, 10, 12)}
    _check("current: 3 consecutive ending today", current_streak(days, today) == 3)


def test_current_streak_grace_yesterday():
    # Haven't studied today yet, but studied yesterday and before.
    today = D(2026, 10, 12)
    days = {D(2026, 10, 10), D(2026, 10, 11)}
    _check("current: grace — counts from yesterday when today not yet done",
           current_streak(days, today) == 2)


def test_current_streak_broken_if_missed_yesterday_and_today():
    today = D(2026, 10, 12)
    days = {D(2026, 10, 9), D(2026, 10, 10)}  # last study was 2 days ago
    _check("current: broken when neither today nor yesterday",
           current_streak(days, today) == 0)


def test_current_streak_single_day_today():
    today = D(2026, 10, 12)
    _check("current: single day today", current_streak({today}, today) == 1)


def test_current_streak_single_day_yesterday():
    today = D(2026, 10, 12)
    _check("current: single day yesterday (grace)",
           current_streak({D(2026, 10, 11)}, today) == 1)


def test_current_streak_empty():
    _check("current: empty is 0", current_streak(set(), D(2026, 10, 12)) == 0)


def test_current_streak_stops_at_gap():
    today = D(2026, 10, 12)
    # studied 12, 11, then a gap at 10, then 9, 8
    days = {D(2026, 10, 12), D(2026, 10, 11), D(2026, 10, 9), D(2026, 10, 8)}
    _check("current: stops at the first gap", current_streak(days, today) == 2)


def test_longest_streak_basic():
    days = {
        D(2026, 10, 1), D(2026, 10, 2), D(2026, 10, 3),      # run of 3
        D(2026, 10, 10),                                      # run of 1
        D(2026, 10, 20), D(2026, 10, 21), D(2026, 10, 22), D(2026, 10, 23),  # run of 4
    }
    _check("longest: picks the 4-run", longest_streak(days) == 4)


def test_longest_streak_single():
    _check("longest: single day is 1", longest_streak({D(2026, 10, 5)}) == 1)


def test_longest_streak_empty():
    _check("longest: empty is 0", longest_streak(set()) == 0)


def test_longest_ge_current():
    today = D(2026, 10, 12)
    days = {D(2026, 10, 11), D(2026, 10, 12),                 # current run 2
            D(2026, 1, 1), D(2026, 1, 2), D(2026, 1, 3)}      # old run 3
    cur = current_streak(days, today)
    lng = longest_streak(days)
    _check("longest >= current", lng == 3 and cur == 2 and lng >= cur)


def test_day_counts_intensity():
    acts = [D(2026, 10, 1), D(2026, 10, 1), D(2026, 10, 2)]
    counts = day_counts(acts)
    _check("counts: two on day 1, one on day 2",
           counts[D(2026, 10, 1)] == 2 and counts[D(2026, 10, 2)] == 1)


def test_study_days_dedup():
    acts = [D(2026, 10, 1), D(2026, 10, 1), D(2026, 10, 2)]
    _check("study_days dedups to distinct days",
           study_days(acts) == {D(2026, 10, 1), D(2026, 10, 2)})


def test_month_cells_span_and_streak_flag():
    today = D(2026, 10, 12)
    acts = [D(2026, 10, 11), D(2026, 10, 12), D(2026, 10, 12), D(2026, 10, 3)]
    counts = day_counts(acts)
    streak_days = current_streak_day_set(set(acts), today)
    cells = month_cells(counts, 2026, 10, streak_days)

    _check("month: 31 cells for October", len(cells) == 31)
    oct12 = next(c for c in cells if c.day == D(2026, 10, 12))
    oct11 = next(c for c in cells if c.day == D(2026, 10, 11))
    oct3 = next(c for c in cells if c.day == D(2026, 10, 3))
    oct5 = next(c for c in cells if c.day == D(2026, 10, 5))

    _check("month: oct12 count 2, in streak", oct12.count == 2 and oct12.in_streak)
    _check("month: oct11 count 1, in streak", oct11.count == 1 and oct11.in_streak)
    _check("month: oct3 has activity but not in current streak",
           oct3.count == 1 and not oct3.in_streak)
    _check("month: oct5 empty", oct5.count == 0 and not oct5.in_streak)


def test_current_streak_day_set_matches_count():
    today = D(2026, 10, 12)
    days = {D(2026, 10, 10), D(2026, 10, 11), D(2026, 10, 12)}
    s = current_streak_day_set(days, today)
    _check("streak day set has the 3 days",
           s == {D(2026, 10, 10), D(2026, 10, 11), D(2026, 10, 12)})


def test_streak_day_set_uses_yesterday_anchor():
    today = D(2026, 10, 12)
    days = {D(2026, 10, 10), D(2026, 10, 11)}  # grace case
    s = current_streak_day_set(days, today)
    _check("streak day set anchors at yesterday under grace",
           s == {D(2026, 10, 10), D(2026, 10, 11)})


if __name__ == "__main__":
    test_current_streak_studied_today()
    test_current_streak_grace_yesterday()
    test_current_streak_broken_if_missed_yesterday_and_today()
    test_current_streak_single_day_today()
    test_current_streak_single_day_yesterday()
    test_current_streak_empty()
    test_current_streak_stops_at_gap()
    test_longest_streak_basic()
    test_longest_streak_single()
    test_longest_streak_empty()
    test_longest_ge_current()
    test_day_counts_intensity()
    test_study_days_dedup()
    test_month_cells_span_and_streak_flag()
    test_current_streak_day_set_matches_count()
    test_streak_day_set_uses_yesterday_anchor()
    print("\nAll study-streak / calendar port checks passed.")
