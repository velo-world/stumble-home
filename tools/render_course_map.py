#!/usr/bin/env python3
"""코스 평면도 + 고도표 이미지 생성.

tools/verify_blockout_course.py가 읽는 PrototypeBootstrap.cs의 코스·벽 선언을 그대로 써서
Unity 없이 평면도(PNG)를 그린다.

  python3 tools/render_course_map.py ../../downloads/stumble_home_817m_map.png
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib import font_manager
from matplotlib.patches import Polygon, Circle

# 한글이 깨지지 않게 설치된 CJK 글꼴을 고른다.
for candidate in ("Noto Sans CJK KR", "NanumGothic", "Malgun Gothic", "IPAGothic"):
    if any(f.name == candidate for f in font_manager.fontManager.ttflist):
        plt.rcParams["font.family"] = candidate
        break
plt.rcParams["axes.unicode_minus"] = False

from verify_blockout_course import (parse_course, chevrons, wall_runs, leg_corners,
                                    side_point, fnum, SRC)

WALL_COLOR = "#3b4757"
WALL_EDGE = "#0f172a"
FLOOR_COLOR = "#d8dade"
DOOR_COLOR = "#2a7d4f"
FAKE_DOOR_COLOR = "#8a5a2b"
CHECK_COLOR = "#1d4ed8"
LABELS = ["테헤란로1길", "강남대로100길", "언덕 진입", "봉은사로18길", "스위치백", "봉은사로6길",
          "언덕 중턱", "정상", "강남대로110길", "동쪽 횡단", "봉은사로24길", "테헤란로19길 진입",
          "빌라 꺾임", "도착 골목"]


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "stumble_home_817m_map.png"

    segments, src = parse_course()
    thickness = fnum(open(SRC, encoding="utf-8").read().split("WallThickness = ")[1].split("f")[0])
    quads = chevrons(segments)
    runs = wall_runs(segments, thickness)

    checkpoints = [fnum(v) for v in __import__("re").findall(
        r"[-\d.f]+", __import__("re").search(r"CheckpointDistances\s*=\s*\{([^}]*)\}", src).group(1))]
    door_distances = [fnum(v) for v in __import__("re").findall(
        r"[-\d.f]+", __import__("re").search(r"VillaDoorDistances\s*=\s*\{([^}]*)\}", src).group(1))]
    door_sides = [int(v) for v in __import__("re").findall(
        r"-?\d+", __import__("re").search(r"VillaDoorSides\s*=\s*\{([^}]*)\}", src).group(1))]
    real_index = int(fnum(__import__("re").search(r"RealDoorIndex\s*=\s*(\d+)f?", src).group(1)))

    fig = plt.figure(figsize=(19, 12.5), dpi=130)
    grid = fig.add_gridspec(2, 1, height_ratios=[3.1, 1.0], hspace=0.22,
                            left=0.04, right=0.98, top=0.93, bottom=0.06)
    ax = fig.add_subplot(grid[0])
    elev = fig.add_subplot(grid[1])

    # 바닥
    for q in quads:
        ax.add_patch(Polygon(q, closed=True, facecolor=FLOOR_COLOR, edgecolor="none", zorder=1))

    # 벽
    for run in runs:
        o, u, n = run["origin"], run["u"], run["n"]
        d0, d1 = run["d0"], run["d1"]
        a = (o[0] + u[0] * d0, o[1] + u[1] * d0)
        b = (o[0] + u[0] * d1, o[1] + u[1] * d1)
        quad = [a, b, (b[0] + n[0] * thickness, b[1] + n[1] * thickness),
                (a[0] + n[0] * thickness, a[1] + n[1] * thickness)]
        ax.add_patch(Polygon(quad, closed=True, facecolor=WALL_COLOR, edgecolor=WALL_EDGE,
                             linewidth=0.3, zorder=3))

    # 구간 이름 — 좁은 빌라 골목(12~14구간)은 한 번에 묶어 적는다.
    for i, seg in enumerate(segments):
        if i >= 11:
            continue
        mid = side_point(seg, seg["length"] * 0.5, 0.0)
        ax.text(mid[0], mid[1], LABELS[i] if i < len(LABELS) else seg["name"],
                fontsize=8, color="#111827", ha="center", va="center", zorder=6,
                bbox=dict(boxstyle="round,pad=0.2", facecolor="white", edgecolor="none", alpha=0.8))

    # 체크포인트
    acc = 0.0
    for i, seg in enumerate(segments):
        for d in checkpoints:
            if acc <= d <= acc + seg["length"]:
                local = d - acc
                p = side_point(seg, local, 0.0)
                half = seg["width"] * 0.5
                l = side_point(seg, local, -half)
                r = side_point(seg, local, half)
                ax.plot([l[0], r[0]], [l[1], r[1]], color=CHECK_COLOR, linewidth=2.2, zorder=5)
                ax.add_patch(Circle(p, 0.9, color=CHECK_COLOR, zorder=6))
                ax.text(p[0], p[1] + 1.6, f"CP{i + 1}", fontsize=7, color=CHECK_COLOR,
                        ha="center", va="bottom", zorder=7)
        acc += seg["length"]

    # 현관문 — 좁은 골목이라 점만 찍고 한 번에 설명한다.
    last = segments[-1]
    for i, (d, side) in enumerate(zip(door_distances, door_sides)):
        p = side_point(last, d, side * (last["width"] * 0.5 - 0.15))
        real = i == real_index
        ax.add_patch(Circle(p, 1.6, color=DOOR_COLOR if real else FAKE_DOOR_COLOR, zorder=7))
        if real:
            ax.annotate("우리 집(진짜 문)", xy=p, xytext=(p[0] + 6, p[1] - 12), fontsize=8,
                        color=DOOR_COLOR, zorder=8,
                        arrowprops=dict(arrowstyle="-", color=DOOR_COLOR, lw=0.9))

    villa_mid = side_point(segments[12], segments[12]["length"] * 0.5, -segments[12]["width"] * 0.5 - 4)
    ax.annotate("테헤란로19길 빌라촌\n현관문 4개 (가짜 3 · 진짜 1)", xy=villa_mid,
                xytext=(villa_mid[0] - 26, villa_mid[1] - 26), fontsize=8.5, color="#111827",
                ha="center", zorder=8,
                arrowprops=dict(arrowstyle="-", color="#475569", lw=0.9),
                bbox=dict(boxstyle="round,pad=0.3", facecolor="white", edgecolor="#cbd5e1", alpha=0.9))

    # 시작·도착
    start = side_point(segments[0], 0.0, 0.0)
    end = side_point(last, last["length"], 0.0)
    ax.add_patch(Circle(start, 2.4, color="#111827", zorder=8))
    ax.annotate("출발 — 강남역 먹자골목", xy=start, xytext=(start[0] - 17, start[1] - 21), fontsize=9,
                ha="center", zorder=8, arrowprops=dict(arrowstyle="-", color="#111827", lw=0.9),
                bbox=dict(boxstyle="round,pad=0.25", facecolor="white", edgecolor="#cbd5e1", alpha=0.9))
    ax.add_patch(Circle(end, 2.4, color="#b91c1c", zorder=8))
    ax.annotate("도착 817m", xy=end, xytext=(end[0] + 12, end[1] + 14), fontsize=9, color="#b91c1c",
                ha="center", zorder=8, arrowprops=dict(arrowstyle="-", color="#b91c1c", lw=0.9))

    ax.set_aspect("equal")
    ax.set_title("취중귀가 STUMBLE HOME · 817m 블록아웃 — 강남역 먹자골목 → 역삼동 빌라촌",
                 fontsize=13, fontweight="bold", pad=10)
    ax.set_xlabel("동쪽 (m)", fontsize=9)
    ax.set_ylabel("북쪽 (m)", fontsize=9)
    ax.grid(True, linewidth=0.25, alpha=0.35)
    ax.tick_params(labelsize=8)

    xs_all = [p[0] for q in quads for p in q]
    zs_all = [p[1] for q in quads for p in q]
    ax.set_xlim(min(xs_all) - 26, max(xs_all) + 26)
    ax.set_ylim(min(zs_all) - 26, max(zs_all) + 26)

    # 축척 막대 + 방위 (왼쪽 아래 빈 자리)
    from matplotlib.lines import Line2D
    bar_x = max(xs_all) - 130
    bar_y = min(zs_all) - 12
    ax.add_line(Line2D([bar_x, bar_x + 100], [bar_y, bar_y], color="#111827", linewidth=3.4,
                       solid_capstyle="butt", zorder=9))
    ax.text(bar_x + 50, bar_y - 3.4, "100 m", fontsize=8.5, ha="center", va="top", zorder=9)
    ax.annotate("", xy=(bar_x + 150, bar_y + 16), xytext=(bar_x + 150, bar_y),
                arrowprops=dict(arrowstyle="-|>", color="#111827", lw=1.5), zorder=9)
    ax.text(bar_x + 150, bar_y + 18, "N", fontsize=10, ha="center", va="bottom", zorder=9)

    # 범례
    handles = [
        Line2D([], [], color=CHECK_COLOR, linewidth=2.4, label="체크포인트 게이트 7개"),
        Line2D([], [], marker="o", color="none", markerfacecolor=DOOR_COLOR, markersize=8, label="진짜 현관문"),
        Line2D([], [], marker="o", color="none", markerfacecolor=FAKE_DOOR_COLOR, markersize=8, label="가짜 현관문 3개"),
        Line2D([], [], color=WALL_COLOR, linewidth=6, label="골목 벽 (전 구간 3.8m 한 높이)"),
    ]
    ax.legend(handles=handles, loc="upper left", fontsize=8.5, framealpha=0.92)

    # 고도
    xs, ys = [0.0], [segments[0]["start"][1]]
    acc = 0.0
    for seg in segments:
        acc += seg["length"]
        xs.append(acc)
        ys.append(seg["end"][1])
    elev.fill_between(xs, 0, ys, color="#c7d2fe", alpha=0.85, step=None)
    elev.plot(xs, ys, color="#1d4ed8", linewidth=2.2)
    for x, y in zip(xs[1:-1], ys[1:-1]):
        elev.axvline(x, color="#94a3b8", linewidth=0.6, linestyle="--", alpha=0.7)
    elev.set_xlim(0, acc)
    elev.set_ylim(0, max(ys) + 4)
    elev.set_xlim(0, acc)
    elev.set_xlabel("코스 거리 (m)", fontsize=9)
    elev.set_ylabel("지면 고도 (m)", fontsize=9)
    dips = [(i, seg) for i, seg in enumerate(segments) if seg["start"][1] - seg["end"][1] > 0.5]
    dip_text = ", ".join(f"{LABELS[i]} {seg['start'][1] - seg['end'][1]:.1f}m" for i, seg in dips)
    elev.set_title(f"고도 — 시작 {ys[0]:.0f}m · 정상 {max(ys[:-1]):.1f}m · 내리막 {len(dips)}곳({dip_text}) · 도착 {ys[-1]:.0f}m",
                   fontsize=10)
    elev.grid(True, linewidth=0.25, alpha=0.35)
    elev.tick_params(labelsize=8)
    for x, y, label in ((0.0, ys[0], " 출발 0m"), (xs[3], ys[3], f"{ys[3]:.1f}m"),
                        (xs[8], ys[8], f"정상 {ys[8]:.1f}m"), (xs[9], ys[9], f"{ys[9]:.1f}m"),
                        (xs[-1], ys[-1], f"도착 {ys[-1]:.1f}m")):
        elev.annotate(label, (x, y), textcoords="offset points", xytext=(0, 7),
                      fontsize=8, ha="center", color="#1e3a8a")

    fig.savefig(out, bbox_inches="tight", facecolor="white")
    print(f"saved {out}")


if __name__ == "__main__":
    main()
