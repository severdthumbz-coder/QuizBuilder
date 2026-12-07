#!/usr/bin/env python3
"""Port: quiz analytics -- per-section accuracy and the blended time-to-pass
estimate. Proving the math here before the C# in QuizStatisticsService.

Mirrors the intended C#:

  section_accuracy(records):
    group graded (is_correct is not None) question-records by section;
    accuracy = correct / graded. Sections below the pass fraction are the
    "areas to improve", worst (lowest accuracy) first.

  project_to_pass(trend, pass_pct, weak_question_count, minutes_per_question):
    trend = list of attempt percentages, oldest..newest.
    - already passing (latest >= pass) -> attempts 0, minutes 0.
    - slope via least-squares over attempt index; if slope > small eps and
      improving, attempts_to_pass = ceil((pass - latest) / slope), capped.
    - study minutes from the WEAK-AREA gap: weak_question_count *
      minutes_per_question, scaled up by how far below pass they are.
    - BLEND: if we have a positive trend, nudge the minutes estimate down a bit
      (they're already improving); if flat/declining, attempts is None and we
      rely on the weak-area minutes alone.
  Everything is a rough projection and labelled as such in the UI.

Run: python3 -I tools/port/analytics_port.py
"""

import math


def section_accuracy(records, pass_fraction):
    """records: list of dicts {section, is_correct(bool|None)}.
    Returns list of (section, accuracy, graded, correct) for sections with >=1
    graded question, worst-accuracy first; and the subset below pass_fraction."""
    by = {}
    order = []
    for r in records:
        if r["is_correct"] is None:
            continue  # ungraded (essay/awaiting review) doesn't count
        s = r["section"]
        if s not in by:
            by[s] = {"graded": 0, "correct": 0}
            order.append(s)
        by[s]["graded"] += 1
        if r["is_correct"]:
            by[s]["correct"] += 1

    rows = []
    for s in order:
        g = by[s]["graded"]; c = by[s]["correct"]
        rows.append((s, c / g, g, c))
    rows.sort(key=lambda t: t[1])  # worst first
    weak = [r for r in rows if r[1] < pass_fraction]
    return rows, weak


def _slope(ys):
    """Least-squares slope of ys against index 0..n-1. 0 if <2 points."""
    n = len(ys)
    if n < 2:
        return 0.0
    xs = list(range(n))
    mx = sum(xs) / n
    my = sum(ys) / n
    num = sum((xs[i] - mx) * (ys[i] - my) for i in range(n))
    den = sum((xs[i] - mx) ** 2 for i in range(n))
    return num / den if den else 0.0


def project_to_pass(trend, pass_pct, weak_question_count, minutes_per_question=3.0,
                    max_attempts=20):
    """Returns dict: attempts_to_pass (int|None), study_minutes (int|None),
    already_passing (bool)."""
    if not trend:
        return {"attempts_to_pass": None, "study_minutes": None, "already_passing": False}

    latest = trend[-1]
    if latest >= pass_pct:
        return {"attempts_to_pass": 0, "study_minutes": 0, "already_passing": True}

    gap = pass_pct - latest                      # percentage points to make up
    slope = _slope(trend)                        # pct per attempt

    # Trend component.
    eps = 0.5  # need at least half a point per attempt to count as improving
    if slope > eps:
        attempts = math.ceil(gap / slope)
        attempts = max(1, min(attempts, max_attempts))
    else:
        attempts = None  # flat/declining: can't project an attempt count

    # Weak-area component: base study minutes on the number of weak questions,
    # scaled by how far below the pass mark they are (bigger gap => more work).
    gap_factor = 1.0 + (gap / 100.0)             # 1.0 .. ~2.0
    minutes = weak_question_count * minutes_per_question * gap_factor

    # Blend: if they're already improving, shave the estimate a little (they have
    # momentum); never below a floor when there's any gap at all.
    if slope > eps:
        minutes *= 0.85
    minutes = int(round(minutes))
    if weak_question_count > 0:
        minutes = max(minutes, 5)

    return {"attempts_to_pass": attempts, "study_minutes": minutes,
            "already_passing": False}


def main():
    checks = []

    def ok(name, cond):
        checks.append((name, cond)); print(("PASS " if cond else "FAIL ") + name)

    # ---- section accuracy ----
    recs = [
        {"section": "Law", "is_correct": True},
        {"section": "Law", "is_correct": False},
        {"section": "Agency", "is_correct": True},
        {"section": "Agency", "is_correct": True},
        {"section": "Finance", "is_correct": False},
        {"section": "Finance", "is_correct": False},
        {"section": "Essay", "is_correct": None},   # ungraded -> excluded
    ]
    rows, weak = section_accuracy(recs, pass_fraction=0.7)
    acc = {r[0]: r[1] for r in rows}
    ok("law 50%", abs(acc["Law"] - 0.5) < 1e-9)
    ok("agency 100%", abs(acc["Agency"] - 1.0) < 1e-9)
    ok("finance 0%", abs(acc["Finance"] - 0.0) < 1e-9)
    ok("essay excluded (ungraded)", "Essay" not in acc)
    ok("worst first", rows[0][0] == "Finance")
    ok("weak = below 70%", {w[0] for w in weak} == {"Finance", "Law"})

    # ---- already passing ----
    p = project_to_pass([72, 80, 85], pass_pct=70, weak_question_count=0)
    ok("already passing -> 0 attempts", p["attempts_to_pass"] == 0 and p["already_passing"])
    ok("already passing -> 0 minutes", p["study_minutes"] == 0)

    # ---- improving trend ----
    p = project_to_pass([40, 50, 60], pass_pct=70, weak_question_count=8)
    ok("improving -> finite attempts", isinstance(p["attempts_to_pass"], int) and p["attempts_to_pass"] >= 1)
    ok("improving slope ~10/attempt, gap 10 -> ~1 attempt", p["attempts_to_pass"] == 1)
    ok("improving -> some study minutes", p["study_minutes"] >= 5)

    # ---- flat trend ----
    p = project_to_pass([55, 55, 55], pass_pct=70, weak_question_count=6)
    ok("flat -> attempts None", p["attempts_to_pass"] is None)
    ok("flat -> still gives study minutes", p["study_minutes"] >= 5)

    # ---- declining trend ----
    p = project_to_pass([70, 60, 50], pass_pct=70, weak_question_count=10)
    ok("declining -> attempts None", p["attempts_to_pass"] is None)

    # ---- single attempt (no slope) ----
    p = project_to_pass([50], pass_pct=70, weak_question_count=5)
    ok("single attempt -> attempts None", p["attempts_to_pass"] is None)
    ok("single attempt -> minutes from weak areas", p["study_minutes"] >= 5)

    # ---- no data ----
    p = project_to_pass([], pass_pct=70, weak_question_count=0)
    ok("no data -> all None", p["attempts_to_pass"] is None and p["study_minutes"] is None)

    # ---- attempts capped: small-but-real slope, huge gap ----
    p = project_to_pass([10, 12], pass_pct=100, weak_question_count=50)
    ok("small slope (2/attempt) huge gap -> capped at 20", p["attempts_to_pass"] == 20)

    # ---- slope at the eps boundary does NOT count as improving ----
    p = project_to_pass([10, 10.5], pass_pct=100, weak_question_count=50)
    ok("slope == eps -> not improving -> attempts None", p["attempts_to_pass"] is None)

    print()
    if all(c for _, c in checks):
        print("All analytics port checks passed."); return 0
    print("SOME CHECKS FAILED."); return 1


if __name__ == "__main__":
    raise SystemExit(main())
