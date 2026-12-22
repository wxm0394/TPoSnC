"""Generate data/calendar/lunar-months.json.

Runtime never uses these floats. The Qing 时宪历 (from 1645) numbers months
from the winter-solstice month and marks the first month without a 中气 as leap.
New moons follow Meeus, Astronomical Algorithms; ΔT is the NASA polynomial.
Checked anchors: 康熙三十三年闰五月, 乾隆五年闰六月.
"""

from __future__ import annotations

import json
import math
from datetime import date, timedelta
from pathlib import Path


def delta_t_seconds(year: float) -> float:
    # NASA polynomials. t is years after the century mark, not centuries.
    if year < 1700:
        t = year - 1600
        return 120 - 0.9808 * t - 0.01532 * t * t + t * t * t / 7129
    t = year - 1700
    return (
        8.83
        + 0.1603 * t
        - 0.0059285 * t * t
        + 0.00013336 * t * t * t
        - t * t * t * t / 1174000
    )


def sin_deg(degrees: float) -> float:
    return math.sin(math.radians(degrees))


def new_moon_jde(k: int) -> float:
    t = k / 1236.85
    jde = (
        2451550.09765
        + 29.530588853 * k
        + 0.0001337 * t * t
        - 0.000000150 * t * t * t
        + 0.00000000073 * t * t * t * t
    )
    e = 1 - 0.002516 * t - 0.0000074 * t * t
    m = 2.5534 + 29.10535669 * k - 0.0000218 * t * t - 0.00000011 * t * t * t
    mp = (
        201.5643
        + 385.81693528 * k
        + 0.0107438 * t * t
        + 0.00001239 * t * t * t
        - 0.000000058 * t * t * t * t
    )
    f = (
        160.7108
        + 390.67050274 * k
        - 0.0016341 * t * t
        - 0.00000227 * t * t * t
        + 0.000000011 * t * t * t * t
    )
    omega = 124.7746 - 1.56375580 * k + 0.0020691 * t * t + 0.00000215 * t * t * t
    correction = (
        -0.40720 * sin_deg(mp)
        + 0.17241 * e * sin_deg(m)
        + 0.01608 * sin_deg(2 * mp)
        + 0.01039 * sin_deg(2 * f)
        + 0.00739 * e * sin_deg(mp - m)
        - 0.00514 * e * sin_deg(mp + m)
        + 0.00208 * e * e * sin_deg(2 * m)
        - 0.00111 * sin_deg(mp - 2 * f)
        - 0.00057 * sin_deg(mp + 2 * f)
        + 0.00056 * e * sin_deg(2 * mp + m)
        - 0.00042 * sin_deg(3 * mp)
        + 0.00042 * e * sin_deg(m + 2 * f)
        + 0.00038 * e * sin_deg(m - 2 * f)
        - 0.00024 * e * sin_deg(2 * mp - m)
        - 0.00017 * sin_deg(omega)
        - 0.00007 * sin_deg(mp + 2 * m)
        + 0.00004 * sin_deg(2 * mp - 2 * f)
        + 0.00004 * sin_deg(3 * m)
        + 0.00003 * sin_deg(mp + m - 2 * f)
        + 0.00003 * sin_deg(2 * mp + 2 * f)
        - 0.00003 * sin_deg(mp + m + 2 * f)
        + 0.00003 * sin_deg(mp - m + 2 * f)
        - 0.00002 * sin_deg(mp - m - 2 * f)
        - 0.00002 * sin_deg(3 * mp + m)
        + 0.00002 * sin_deg(4 * mp)
    )
    a1 = 299.77 + 0.107408 * k - 0.009173 * t * t
    a2 = 251.88 + 0.016321 * k
    a3 = 251.83 + 26.651886 * k
    a4 = 349.42 + 36.412478 * k
    a5 = 84.66 + 18.206239 * k
    a6 = 141.74 + 53.303771 * k
    a7 = 207.14 + 2.453732 * k
    a8 = 154.84 + 7.306860 * k
    a9 = 34.52 + 27.261239 * k
    a10 = 207.19 + 0.121824 * k
    a11 = 291.34 + 1.844379 * k
    a12 = 161.72 + 24.198154 * k
    a13 = 239.56 + 25.513099 * k
    a14 = 331.55 + 3.592518 * k
    correction += (
        0.000325 * sin_deg(a1)
        + 0.000165 * sin_deg(a2)
        + 0.000164 * sin_deg(a3)
        + 0.000126 * sin_deg(a4)
        + 0.000110 * sin_deg(a5)
        + 0.000062 * sin_deg(a6)
        + 0.000060 * sin_deg(a7)
        + 0.000056 * sin_deg(a8)
        + 0.000047 * sin_deg(a9)
        + 0.000042 * sin_deg(a10)
        + 0.000040 * sin_deg(a11)
        + 0.000037 * sin_deg(a12)
        + 0.000035 * sin_deg(a13)
        + 0.000023 * sin_deg(a14)
    )
    return jde + correction


def jd_to_date(jd: float) -> date:
    z = math.floor(jd + 0.5)
    f = jd + 0.5 - z
    if z < 2299161:
        a = z
    else:
        alpha = math.floor((z - 1867216.25) / 36524.25)
        a = z + 1 + alpha - math.floor(alpha / 4)
    b = a + 1524
    c = math.floor((b - 122.1) / 365.25)
    d = math.floor(365.25 * c)
    e = math.floor((b - d) / 30.6001)
    day = b - d - math.floor(30.6001 * e) + f
    month = e - 1 if e < 14 else e - 13
    year = c - 4716 if month > 2 else c - 4715
    return date(int(year), int(month), int(math.floor(day)))


def china_date(jde: float) -> date:
    year_guess = 2000 + (jde - 2451545.0) / 365.25
    ut = jde - delta_t_seconds(year_guess) / 86400.0
    return jd_to_date(ut + 8.0 / 24.0)


def solar_apparent_longitude(jde: float) -> float:
    t = (jde - 2451545.0) / 36525.0
    l0 = 280.46646 + 36000.76983 * t + 0.0003032 * t * t
    m = 357.52911 + 35999.05029 * t - 0.0001537 * t * t
    mr = math.radians(m)
    c = (
        (1.914602 - 0.004817 * t - 0.000014 * t * t) * math.sin(mr)
        + (0.019993 - 0.000101 * t) * math.sin(2 * mr)
        + 0.000289 * math.sin(3 * mr)
    )
    omega = 125.04 - 1934.136 * t
    lam = l0 + c - 0.00569 - 0.00478 * math.sin(math.radians(omega))
    return lam % 360.0


def solar_term_jde(year: int, longitude: int) -> float:
    # Rough start near the mean date, then refine. Winter solstice ~ Dec 21.
    month_guess = {270: 12, 300: 1, 330: 2, 0: 3, 30: 4, 60: 5, 90: 6, 120: 7, 150: 8, 180: 9, 210: 10, 240: 11}[
        longitude
    ]
    guess_year = year if longitude != 270 else year
    if longitude in (300, 330):
        guess_year = year + 1
    approx = date(guess_year, month_guess, 15)
    # Convert civil date at China noon to JDE-ish UT noon.
    jd = _date_to_jd(approx) - 8.0 / 24.0 + 0.5
    for _ in range(8):
        lam = solar_apparent_longitude(jd)
        delta = (longitude - lam + 180) % 360 - 180
        jd += delta / 360.0 * 365.2422
    return jd


def _date_to_jd(day: date) -> float:
    y, m, d = day.year, day.month, day.day
    if m <= 2:
        y -= 1
        m += 12
    a = y // 100
    b = 2 - a + a // 4
    return math.floor(365.25 * (y + 4716)) + math.floor(30.6001 * (m + 1)) + d + b - 1524.5


ZHONGQI = (270, 300, 330, 0, 30, 60, 90, 120, 150, 180, 210, 240)


def build(first_year: int, last_year: int) -> dict:
    k0 = int((first_year - 2000) * 12.3685) - 4
    k1 = int((last_year - 2000) * 12.3685) + 18
    moons = []
    for k in range(k0, k1 + 1):
        jde = new_moon_jde(k)
        moons.append(china_date(jde))
    moons = sorted(set(moons))

    zhongqi_days: set[date] = set()
    solstice_days: set[date] = set()
    for year in range(first_year - 1, last_year + 2):
        for longitude in ZHONGQI:
            instant = solar_term_jde(year if longitude != 270 else year, longitude)
            # solar_term_jde already searches in UT-ish; convert with China offset and ΔT.
            yguess = 2000 + (instant - 2451545.0) / 365.25
            ut = instant - delta_t_seconds(yguess) / 86400.0
            term_day = jd_to_date(ut + 8.0 / 24.0)
            zhongqi_days.add(term_day)
            if longitude == 270:
                solstice_days.add(term_day)

    raw_months = []
    for start, end in zip(moons, moons[1:]):
        days = (end - start).days
        contains_solstice = any(start <= s < end for s in solstice_days)
        contains_zhongqi = any(start <= s < end for s in zhongqi_days)
        raw_months.append(
            {
                "start": start,
                "days": days,
                "solstice": contains_solstice,
                "zhongqi": contains_zhongqi,
            }
        )

    solstice_indexes = [i for i, month in enumerate(raw_months) if month["solstice"]]
    numbered = []
    for left, right in zip(solstice_indexes, solstice_indexes[1:]):
        span = raw_months[left:right]
        leap_at = None
        if len(span) == 13:
            for offset, month in enumerate(span):
                if not month["zhongqi"]:
                    leap_at = offset
                    break
            if leap_at is None:
                raise SystemExit(f"13 months without a leap candidate at {span[0]['start']}")
        elif len(span) != 12:
            raise SystemExit(f"unexpected span {len(span)} at {span[0]['start']}")
        number = 11
        for offset, month in enumerate(span):
            leap = leap_at == offset
            if leap:
                # A leap month takes the number of the preceding month
                # (闰五月 follows month 5), so it is number - 1 here.
                numbered.append({**month, "month": number - 1, "leap": True})
            else:
                numbered.append({**month, "month": number, "leap": False})
                number = 1 if number == 12 else number + 1

    # A lunar year is month 1 (not leap) through the day before the next month 1.
    years: dict[int, list] = {}
    current_year = None
    for month in numbered:
        if month["month"] == 1 and not month["leap"]:
            current_year = month["start"].year
        if current_year is None:
            continue
        if not (first_year <= current_year <= last_year):
            continue
        years.setdefault(current_year, []).append(month)

    flat = []
    for year in range(first_year, last_year + 1):
        for month in years[year]:
            flat.append(
                {
                    "year": year,
                    "month": month["month"],
                    "leap": month["leap"],
                    "days": month["days"],
                }
            )
    return {
        "system": "shixian",
        "atomicDay": 1,
        "epoch": {"year": first_year, "month": 1, "leap": False, "day": 1},
        "months": flat,
    }


def main() -> None:
    table = build(1645, 1795)
    anchors = {
        (1694, 5, True),
        (1740, 6, True),
    }
    found = {(m["year"], m["month"], m["leap"]) for m in table["months"]}
    missing = anchors - found
    if missing:
        raise SystemExit(f"anchors missing: {sorted(missing)}")
    for month in table["months"]:
        if month["days"] not in (29, 30):
            raise SystemExit(f"bad length {month}")
    root = Path(__file__).resolve().parents[1]
    destination = root / "data" / "calendar" / "lunar-months.json"
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_text(json.dumps(table, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    leaps = [m for m in table["months"] if m["leap"]]
    print(f"months={len(table['months'])} leaps={len(leaps)} -> {destination}")


if __name__ == "__main__":
    main()
