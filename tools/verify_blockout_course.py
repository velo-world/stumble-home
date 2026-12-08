#!/usr/bin/env python3
"""취중귀가 블록아웃 코스 정적 검증.

PrototypeBootstrap.cs의 코스 선언(AddRoute 호출)과 벽·체크포인트·현관문 상수를 그대로 읽어
Unity 없이 검사한다.

  python3 tools/verify_blockout_course.py

검사 항목
  1. 구간 연결: 시작점 (0,0,0), 각 구간이 직전 구간 EndPoint에서 시작, 총 길이 817m
  2. 실제 궤적: 카카오맵 스크린샷에서 뜬 15개 꼭짓점(px)과 구간의 방향·길이가 일치
  3. 꺾임: 인접 구간 사이 각도가 8~120도(곧은 길·되돌아가는 구간 없음)
  4. 구간 겹침: 인접하지 않은 구간 사각형 교차 0, 골목 사이 최소 여유
  5. 고도: 시작 0 → 도착 27m, 정상 25m(언덕) · 내리막 · 다시 오르막
  6. 벽: 마이터로 이은 벽 목록 — 골목 안으로 들어온 벽 0, 같은 선 위 겹친 벽 0,
     벽으로 둘러싸인 통로의 빈틈(밖에서 안이 보이는 곳) 0
  7. 체크포인트: 구간 안쪽(양 끝 5m 이상), 게이트 폭이 골목 폭 이하
  8. 현관문 4개: 마지막 구간 안, 진짜 1개(가장 안쪽), 가짜 문 판정이 골목 한가운데서 걸리지 않음
  9. C# 구문: Assets 아래 모든 .cs를 tree-sitter C# 문법으로 파싱해 오류 노드 0 (없으면 건너뜀)
"""

import math
import re
import sys

SRC = "Assets/_Project/Scripts/Core/PrototypeBootstrap.cs"
FAKE = "Assets/_Project/Scripts/Obstacles/FakeHomeDoor.cs"
HOME = "Assets/_Project/Scripts/Obstacles/HomeDoor.cs"

TOL = 1e-3
MAX_MITER = 12.0

# 카카오맵 스크린샷(attachments/2026-12-08/IMG_0052)에서 뽑은 파란 실선 꼭짓점.
# x는 동쪽, y는 남쪽 픽셀. 위에서 아래로 걸은 순서.
TRACE_PX = [
    (127, 570),   # 출발 — 강남역 먹자골목, 테헤란로1길
    (96, 505),
    (233, 503),   # 강남대로100길 동쪽
    (317, 376),   # 언덕 진입
    (351, 342),   # 봉은사로18길 스위치백 위
    (392, 367),   # 스위치백 아래
    (543, 307),   # 봉은사로6길 긴 오르막
    (622, 193),
    (659, 156),   # 정상 부근
    (759, 221),   # 강남대로110길 내리막
    (971, 189),   # 동쪽 횡단
    (1044, 361),  # 봉은사로24길 남하
    (1117, 360),  # 테헤란로19길 진입
    (1130, 383),  # 빌라 골목 꺾임
    (1195, 383),  # 도착
]

failures = []
notes = []


def fail(msg):
    failures.append(msg)


def fnum(text):
    return float(text.replace("f", ""))


def parse_course():
    src = open(SRC, encoding="utf-8").read()
    pattern = re.compile(
        r"(_l\d+)\s*=\s*AddRoute\(\s*"
        r"(new Vector3\(\s*([-\d.f]+),\s*([-\d.f]+),\s*([-\d.f]+)\s*\)|_l\d+\.EndPoint)\s*,\s*"
        r"new Vector3\(\s*([-\d.f]+),\s*([-\d.f]+),\s*([-\d.f]+)\s*\)\s*,\s*"
        r"([-\d.f]+)\s*,\s*([-\d.f]+)\s*,\s*([-\d.f]+)\s*\)"
    )
    segments = []
    for m in pattern.finditer(src):
        (name, origin_expr, ox, oy, oz, dx, dy, dz, length, width, end_y) = m.groups()
        segments.append({
            "name": name,
            "origin_expr": origin_expr,
            "origin_literal": None if ox is None else (fnum(ox), fnum(oy), fnum(oz)),
            "dir_raw": (fnum(dx), fnum(dz)),
            "length": fnum(length),
            "width": fnum(width),
            "end_y": fnum(end_y),
        })

    if len(segments) != len(TRACE_PX) - 1:
        fail(f"AddRoute 호출이 {len(TRACE_PX) - 1}개가 아니라 {len(segments)}개입니다")
        return None, src

    x = z = 0.0
    y = 0.0
    for i, seg in enumerate(segments):
        if i == 0:
            if seg["origin_literal"] != (0.0, 0.0, 0.0):
                fail(f"{seg['name']} 시작점이 (0,0,0)이 아닙니다: {seg['origin_literal']}")
            if abs(seg["end_y"] - y) > 2.0:
                fail(f"{seg['name']}가 평지여야 하는데 끝 높이가 {seg['end_y']}입니다")
            seg["start"] = (0.0, 0.0, 0.0)
        else:
            expect = f"_l{i}.EndPoint"
            if seg["origin_expr"] != expect:
                fail(f"{seg['name']} 시작점이 {expect}가 아니라 {seg['origin_expr']}입니다")
            seg["start"] = (x, y, z)

        dx, dz = seg["dir_raw"]
        norm = math.hypot(dx, dz)
        if norm < 1e-6:
            fail(f"{seg['name']} 진행 방향이 0입니다")
            return None, src
        fx, fz = dx / norm, dz / norm
        seg["forward"] = (fx, fz)
        seg["yaw"] = math.degrees(math.atan2(fx, fz))
        x += fx * seg["length"]
        z += fz * seg["length"]
        y = seg["end_y"]
        seg["end"] = (x, y, z)

    return segments, src


def check_trace(segments):
    """카카오맵 스크린샷 궤적과 구간 방향·길이가 맞는지."""
    px = 0.0
    for i in range(len(TRACE_PX) - 1):
        (x0, y0), (x1, y1) = TRACE_PX[i], TRACE_PX[i + 1]
        px += math.hypot(x1 - x0, y1 - y0)
    scale = 817.0 / px

    for i in range(len(TRACE_PX) - 1):
        (x0, y0), (x1, y1) = TRACE_PX[i], TRACE_PX[i + 1]
        dx = (x1 - x0) * scale
        dz = -(y1 - y0) * scale
        length = math.hypot(dx, dz)
        fx, fz = dx / length, dz / length
        seg = segments[i]
        dot = fx * seg["forward"][0] + fz * seg["forward"][1]
        if dot < 0.9995:
            fail(f"{seg['name']} 방향이 궤적과 {math.degrees(math.acos(max(-1.0, min(1.0, dot)))):.1f}도 어긋납니다")
        if abs(length - seg["length"]) > 0.12:
            fail(f"{seg['name']} 길이가 궤적 {length:.2f}m와 {seg['length']}m로 다릅니다")

    notes.append(f"궤적 일치: 스크린샷 {len(TRACE_PX)}개 꼭짓점 · 축척 {scale:.4f}m/px · 구간 방향·길이 오차 ≤ 0.12m")


def check_turns(segments):
    turns = []
    for i in range(len(segments) - 1):
        ax, az = segments[i]["forward"]
        bx, bz = segments[i + 1]["forward"]
        cross = ax * bz - az * bx
        dot = ax * bx + az * bz
        angle = math.degrees(math.atan2(cross, dot))
        turns.append(angle)
        if abs(angle) < 8.0:
            fail(f"{segments[i]['name']} → {segments[i + 1]['name']} 꺾임이 {abs(angle):.1f}도로 거의 곧습니다(구간을 합치세요)")
        if abs(angle) > 120.0:
            fail(f"{segments[i]['name']} → {segments[i + 1]['name']} 꺾임이 {abs(angle):.1f}도로 너무 급합니다")

    words = " / ".join(f"{a:+.0f}°" for a in turns)
    notes.append(f"꺾임 {len(turns)}번: {words}")


def right_normal(seg):
    fx, fz = seg["forward"]
    return (fz, -fx)


def rect(seg, half_width=None):
    fx, fz = seg["forward"]
    rx, rz = right_normal(seg)
    sx, _, sz = seg["start"]
    return {
        "center": (sx + fx * seg["length"] * 0.5, sz + fz * seg["length"] * 0.5),
        "forward": (fx, fz),
        "right": (rx, rz),
        "half_length": seg["length"] * 0.5,
        "half_width": seg["width"] * 0.5 if half_width is None else half_width,
    }


def obb_overlap(a, b, margin=0.0):
    ax, az = a["center"]
    bx, bz = b["center"]
    d = (bx - ax, bz - az)
    for axis in (a["forward"], a["right"], b["forward"], b["right"]):
        dist = abs(d[0] * axis[0] + d[1] * axis[1])
        ra = (a["half_length"] * abs(a["forward"][0] * axis[0] + a["forward"][1] * axis[1])
              + a["half_width"] * abs(a["right"][0] * axis[0] + a["right"][1] * axis[1]))
        rb = ((b["half_length"] + margin) * abs(b["forward"][0] * axis[0] + b["forward"][1] * axis[1])
              + (b["half_width"] + margin) * abs(b["right"][0] * axis[0] + b["right"][1] * axis[1]))
        if dist > ra + rb:
            return False
    return True


def point_segment_distance(p, a, b):
    px, pz = p
    ax, az = a
    bx, bz = b
    dx, dz = bx - ax, bz - az
    denom = dx * dx + dz * dz
    t = 0.0 if denom <= 1e-12 else max(0.0, min(1.0, ((px - ax) * dx + (pz - az) * dz) / denom))
    cx, cz = ax + dx * t, az + dz * t
    return math.hypot(px - cx, pz - cz)


def check_clearance(segments):
    worst = 1e9
    worst_pair = None
    for i in range(len(segments)):
        for j in range(i + 1, len(segments)):
            if j == i + 1:
                continue
            a = rect(segments[i])
            b = rect(segments[j])
            if obb_overlap(a, b):
                fail(f"인접하지 않은 구간 {segments[i]['name']}/{segments[j]['name']}가 겹칩니다")
                continue
            ai = (segments[i]["start"][0], segments[i]["start"][2])
            ae = (segments[i]["end"][0], segments[i]["end"][2])
            bi = (segments[j]["start"][0], segments[j]["start"][2])
            be = (segments[j]["end"][0], segments[j]["end"][2])
            gap = min(point_segment_distance(ai, bi, be), point_segment_distance(ae, bi, be),
                      point_segment_distance(bi, ai, ae), point_segment_distance(be, ai, ae))
            gap -= segments[i]["width"] * 0.5 + segments[j]["width"] * 0.5
            if gap < worst:
                worst = gap
                worst_pair = f"{segments[i]['name']}-{segments[j]['name']}"
    if worst < 6.0:
        fail(f"인접하지 않은 골목 사이 여유가 {worst:.1f}m({worst_pair})로 좁습니다")
    else:
        notes.append(f"인접하지 않은 골목 최소 여유: {worst:.1f}m ({worst_pair})")


def check_elevation(segments):
    start_y = segments[0]["start"][1]
    end_y = segments[-1]["end"][1]
    peak = max(seg["end"][1] for seg in segments[:-1])
    dips = [(segments[i]["name"], seg["start"][1] - seg["end"][1])
            for i, seg in enumerate(segments) if seg["start"][1] - seg["end"][1] > 0.5]
    if abs(start_y) > TOL:
        fail(f"시작 지면이 {start_y}입니다(0이어야 합니다)")
    if abs(end_y - 27.0) > TOL:
        fail(f"도착 지면이 {end_y}입니다(27m)")
    if not 24.0 <= peak <= 26.0:
        fail(f"가장 높은 지점이 {peak}m입니다(정상 24~26m)")
    if len(dips) < 2:
        fail("내리막 구간이 2개 미만입니다 — 오르막만 있는 평면 코스가 됐습니다")
    notes.append(f"고도 0 → 정상 {peak:.1f}m → 도착 {end_y:.1f}m, 내리막 {len(dips)}곳 ("
                 + ", ".join(f"{name} −{drop:.1f}m" for name, drop in dips) + ")")


def height_at(seg, distance):
    t = 0.0 if seg["length"] <= 1e-6 else max(0.0, min(1.0, distance / seg["length"]))
    return seg["start"][1] + (seg["end"][1] - seg["start"][1]) * t


def cross2(a, b):
    return a[0] * b[1] - a[1] * b[0]


def side_point(seg, distance, lateral):
    fx, fz = seg["forward"]
    rx, rz = right_normal(seg)
    sx, _, sz = seg["start"]
    return (sx + fx * distance + rx * lateral, sz + fz * distance + rz * lateral)


def miter(segments, a, b, side):
    """a·b 구간의 같은 쪽 벽선 교점을 각 구간 진행 거리로."""
    sa, sb = segments[a], segments[b]
    oa = side_point(sa, 0.0, side * sa["width"] * 0.5)
    ob = side_point(sb, 0.0, side * sb["width"] * 0.5)
    den = cross2(sa["forward"], sb["forward"])
    if abs(den) < 1e-5:
        return None
    w = (ob[0] - oa[0], ob[1] - oa[1])
    da = cross2(w, sb["forward"]) / den
    db = cross2(w, sa["forward"]) / den
    if abs(da - sa["length"]) > MAX_MITER or abs(db) > MAX_MITER:
        return None
    return da, db


def leg_corners(segments, index):
    seg = segments[index]
    starts = [0.0, 0.0]
    ends = [seg["length"], seg["length"]]
    if index > 0:
        for side in (-1, 1):
            m = miter(segments, index - 1, index, side)
            if m:
                starts[0 if side < 0 else 1] = m[1]
    if index < len(segments) - 1:
        for side in (-1, 1):
            m = miter(segments, index, index + 1, side)
            if m:
                ends[0 if side < 0 else 1] = m[0]
    return starts[0], starts[1], ends[0], ends[1]


def check_floor_seams(segments):
    """꺾임에서 앞뒤 구간 바닥 높이가 얼마나 벌어지는지. 0.45m를 넘으면 발밑이 꺾인다."""
    worst = 0.0
    worst_at = ""
    for i in range(len(segments) - 1):
        for side in (-1, 1):
            m = miter(segments, i, i + 1, side)
            if not m:
                continue
            da, db = m
            step = abs(height_at(segments[i], da) - height_at(segments[i + 1], db))
            if step > worst:
                worst = step
                worst_at = f"{segments[i]['name']}-{segments[i + 1]['name']} {'좌' if side < 0 else '우'}"
            if step > 0.45:
                fail(f"바닥 이음매 {segments[i]['name']}-{segments[i + 1]['name']} {'좌' if side < 0 else '우'}에서 "
                     f"높이가 {step:.2f}m 벌어집니다")
    notes.append(f"바닥 이음매: 꺾임마다 두 구간 지면 높이 차 최대 {worst:.2f}m({worst_at}) — 평균 높이로 맞물림")


def chevrons(segments):
    quads = []
    for i, seg in enumerate(segments):
        half = seg["width"] * 0.5
        sl, sr, el, er = leg_corners(segments, i)
        quads.append([side_point(seg, sl, -half), side_point(seg, sr, half),
                      side_point(seg, er, half), side_point(seg, el, -half)])
    return quads


def wall_runs(segments, thickness, wall_seam=0.0):
    """PrototypeBootstrap.BuildAlleyWalls와 같은 순서로 벽 줄을 만든다."""
    runs = []
    for i, seg in enumerate(segments):
        sl, sr, el, er = leg_corners(segments, i)
        for side in (-1, 1):
            d0 = sl if side < 0 else sr
            d1 = el if side < 0 else er
            if i > 0 and d0 < 0.0:
                d0 -= thickness * 0.5
            if i < len(segments) - 1 and d1 > seg["length"]:
                d1 += thickness * 0.5
            if d1 - d0 <= 0.05:
                continue
            origin = side_point(seg, 0.0, side * seg["width"] * 0.5)
            runs.append({
                "owner": i,
                "kind": "side",
                "side": side,
                "origin": origin,
                "u": seg["forward"],
                "n": (right_normal(seg)[0] * side, right_normal(seg)[1] * side),
                "d0": d0,
                "d1": d1,
            })

    first, last = segments[0], segments[-1]
    for seg, distance, normal_sign in ((first, 0.0, -1.0), (last, last["length"], 1.0)):
        half = seg["width"] * 0.5
        runs.append({
            "owner": 0 if normal_sign < 0 else len(segments) - 1,
            "kind": "cap",
            "side": 0,
            "origin": side_point(seg, distance, -half - thickness),
            "u": right_normal(seg),
            "n": (seg["forward"][0] * normal_sign, seg["forward"][1] * normal_sign),
            "d0": 0.0,
            "d1": seg["width"] + thickness * 2.0,
        })
    return runs


def quad_inset(quad, point):
    """사변형 안쪽으로 들어간 깊이(m). 밖이면 음수."""
    depth = 1e9
    for i in range(4):
        a = quad[i]
        b = quad[(i + 1) % 4]
        cr = cross2((b[0] - a[0], b[1] - a[1]), (point[0] - a[0], point[1] - a[1]))
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        if length <= 1e-9:
            continue
        depth = min(depth, cr / length)
    return depth


def check_walls(segments, thickness):
    runs = wall_runs(segments, thickness)
    quads = chevrons(segments)

    # 1) 벽이 골목 안으로 들어오지 않는지 (안쪽 면이 보행 영역 안쪽에 있으면 안 된다)
    #    폭이 바뀌는 꺾임 모서리에서는 몇 cm가 겹치는 것이 정상이라 15cm까지만 봐준다.
    intrude = 0
    deepest = 0.0
    for run in runs:
        length = run["d1"] - run["d0"]
        steps = max(2, int(length / 0.5))
        for s in range(steps + 1):
            d = run["d0"] + length * s / steps
            p = (run["origin"][0] + run["u"][0] * d, run["origin"][1] + run["u"][1] * d)
            for q in quads:
                depth = quad_inset(q, p)
                if depth > deepest:
                    deepest = depth
                if depth > 0.15:
                    intrude += 1
                    break
    if intrude:
        fail(f"벽 {intrude}줄이 골목 안쪽으로 {deepest:.2f}m 들어와 있습니다")
    else:
        notes.append(f"벽 안쪽 면이 골목으로 들어온 최대 깊이 {max(0.0, deepest) * 100:.0f}cm (꺾임 모서리 여유)")

    # 2) 같은 선 위에서 두 벽이 겹치지 않는지
    duplicates = 0
    for i in range(len(runs)):
        for j in range(i + 1, len(runs)):
            a, b = runs[i], runs[j]
            cross = abs(cross2(a["u"], b["u"]))
            if cross > 1e-6:
                continue
            px = b["origin"][0] - a["origin"][0]
            pz = b["origin"][1] - a["origin"][1]
            perpendicular = abs(px * a["u"][1] - pz * a["u"][0])
            if perpendicular > 0.02:
                continue
            tb0 = px * a["u"][0] + pz * a["u"][1]
            tb1 = tb0 + (b["d1"] - b["d0"])
            overlap = min(a["d1"], tb1) - max(a["d0"], tb0)
            if overlap > 0.05:
                duplicates += 1
                fail(f"벽 {a['owner']}({a['kind']}{a['side']:+d})와 {b['owner']}({b['kind']}{b['side']:+d})가 "
                     f"{overlap:.2f}m 겹칩니다")
    if duplicates == 0:
        notes.append(f"벽 {len(runs)}줄: 골목 침범 0, 같은 선 위 겹침 0")

    # 3) 통로가 벽으로 닫혀 있는지 (바깥에서 안이 보이는 빈틈 0)
    leaks, clusters = leak_cells(quads, runs, thickness, 0.2)
    if leaks:
        fail(f"벽 빈틈 {leaks}칸({len(clusters)}곳): " + ", ".join(f"({x:.1f}, {z:.1f})" for x, z in clusters[:6]))
    else:
        notes.append("벽 닫힘: 바깥에서 골목 안이 보이는 빈틈 0칸 (0.2m 격자)")


def leak_cells(quads, runs, thickness, res):
    import numpy as np

    xs = [p[0] for q in quads for p in q]
    zs = [p[1] for q in quads for p in q]
    x0, x1 = min(xs) - 4, max(xs) + 4
    z0, z1 = min(zs) - 4, max(zs) + 4
    nx = int((x1 - x0) / res) + 2
    nz = int((z1 - z0) / res) + 2
    X = (x0 + np.arange(nx, dtype=np.float32) * res)[None, :]
    Z = (z0 + np.arange(nz, dtype=np.float32) * res)[:, None]

    walk = np.zeros((nz, nx), bool)
    for q in quads:
        inside = np.ones((nz, nx), bool)
        for i in range(4):
            a = q[i]
            b = q[(i + 1) % 4]
            cr = (b[0] - a[0]) * (Z - a[1]) - (b[1] - a[1]) * (X - a[0])
            inside &= cr >= -1e-6
        walk |= inside

    wall = np.zeros((nz, nx), bool)
    for run in runs:
        o = run["origin"]
        u = run["u"]
        n = run["n"]
        sd = (X - o[0]) * u[0] + (Z - o[1]) * u[1]
        nd = (X - o[0]) * n[0] + (Z - o[1]) * n[1]
        wall |= (sd >= run["d0"] - 1e-4) & (sd <= run["d1"] + 1e-4) & (nd >= -1e-4) & (nd <= thickness + 1e-4)

    blocked = walk | wall
    seen = np.zeros((nz, nx), bool)
    stack = []
    for i in range(nx):
        for j in (0, nz - 1):
            if not blocked[j, i]:
                seen[j, i] = True
                stack.append((j, i))
    for j in range(nz):
        for i in (0, nx - 1):
            if not blocked[j, i] and not seen[j, i]:
                seen[j, i] = True
                stack.append((j, i))
    while stack:
        j, i = stack.pop()
        for dj, di in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nj, ni = j + dj, i + di
            if 0 <= nj < nz and 0 <= ni < nx and not blocked[nj, ni] and not seen[nj, ni]:
                seen[nj, ni] = True
                stack.append((nj, ni))

    leak = np.zeros((nz, nx), bool)
    leak[1:-1, 1:-1] = walk[1:-1, 1:-1] & (seen[:-2, 1:-1] | seen[2:, 1:-1] | seen[1:-1, :-2] | seen[1:-1, 2:])
    ys, xsi = np.nonzero(leak)
    points = [(x0 + float(i) * res, z0 + float(j) * res) for j, i in zip(ys, xsi)]

    clusters = []
    for p in points:
        for c in clusters:
            if math.hypot(p[0] - c[0], p[1] - c[1]) < 3.0:
                break
        else:
            clusters.append(p)
    return len(points), clusters


def check_checkpoints(segments, src):
    distances = [fnum(v) for v in re.findall(r"[-\d.f]+", re.search(r"CheckpointDistances\s*=\s*\{([^}]*)\}", src).group(1))]
    starts = []
    acc = 0.0
    for seg in segments:
        starts.append((acc, acc + seg["length"], seg))
        acc += seg["length"]

    for d in distances:
        for start, end, seg in starts:
            if start <= d <= end:
                margin = min(d - start, end - d)
                if margin < 5.0:
                    fail(f"체크포인트 {d}m가 {seg['name']} 끝단에서 {margin:.1f}m밖에 안 떨어졌습니다")
                if seg["width"] < 4.0:
                    fail(f"체크포인트 {d}m가 폭 {seg['width']}m 골목에 서 게이트가 길을 막습니다")
                break
        else:
            fail(f"체크포인트 {d}m가 코스 밖입니다")
    notes.append(f"체크포인트 {len(distances)}개: 모두 구간 안쪽 5m 이상")


def check_doors(segments, src):
    count = int(fnum(re.search(r"VillaDoorCount\s*=\s*(\d+)f?", src).group(1)))
    real = int(fnum(re.search(r"RealDoorIndex\s*=\s*(\d+)f?", src).group(1)))
    distances = [fnum(v) for v in re.findall(r"[-\d.f]+", re.search(r"VillaDoorDistances\s*=\s*\{([^}]*)\}", src).group(1))]
    sides = [int(v) for v in re.findall(r"-?\d+", re.search(r"VillaDoorSides\s*=\s*\{([^}]*)\}", src).group(1))]
    door_width = fnum(re.search(r"DoorWidth\s*=\s*([\d.f]+)", src).group(1))
    last = segments[-1]

    if count != 4:
        fail(f"현관문이 4개가 아니라 {count}개입니다")
    if not 0 <= real < count:
        fail(f"진짜 문 인덱스 {real}가 범위를 벗어났습니다")
    if len(distances) != count or len(sides) != count:
        fail("현관문 거리/방향 배열 길이가 문 개수와 다릅니다")
        return

    for i in range(count):
        if distances[i] < 2.0 or distances[i] > last["length"] - 2.0:
            fail(f"현관문 {i}번이 마지막 골목 끝단에 너무 가깝습니다({distances[i]}m)")
        if sides[i] not in (-1, 1):
            fail(f"현관문 {i}번 방향이 {sides[i]}입니다")

    order = sorted(range(count), key=lambda i: distances[i])
    if order[-1] != real:
        fail("가장 안쪽 문이 진짜 문이 아닙니다")
    for i in range(count):
        for j in range(i + 1, count):
            if abs(distances[i] - distances[j]) < door_width + 0.5:
                fail(f"현관문 {i}번과 {j}번이 {abs(distances[i] - distances[j])}m 간격으로 겹칩니다")

    notes.append(f"현관문 4개(진짜 {real}번, {distances[real]}m) — 간격 {sorted(distances)}")


def check_fake_door_judgement(segments, src, fake_src):
    reach = fnum(re.search(r"reachDistance\s*=\s*([\d.f]+)", fake_src).group(1))
    lateral = fnum(re.search(r"lateralRange\s*=\s*([\d.f]+)", fake_src).group(1))
    door_distances = [fnum(v) for v in re.findall(r"[-\d.f]+", re.search(r"VillaDoorDistances\s*=\s*\{([^}]*)\}", src).group(1))]
    last_half = segments[-1]["width"] * 0.5
    if reach >= last_half:
        fail(f"가짜 문 판정 거리 {reach}m가 골목 반폭 {last_half}m 이상이라 길 한가운데서도 걸립니다")
    spacing = min(b - a for a, b in zip(sorted(door_distances), sorted(door_distances)[1:]))
    if lateral * 2 >= spacing:
        fail(f"가짜 문 좌우 판정 폭이 문 간격 {spacing}m를 넘어 이웃 문과 겹칩니다")
    notes.append(f"가짜 문: 정면 {reach}m/좌우 {lateral}m → 한가운데(반폭 {last_half}m)에서는 미작동, 문 간격 {spacing}m")


def check_prop_placement(segments, src):
    """더미·고양이·경찰·오토바이·체크포인트가 모두 자기 구간 안, 골목 폭 안에 있는지."""
    placements = []
    for m in re.finditer(r"_l(\d+)\.SidePoint\(\s*([-\d.f]+)f?\s*,\s*([-\d.f]+)f?\s*\)", src):
        placements.append(("SidePoint", int(m.group(1)), fnum(m.group(2)), fnum(m.group(3))))
    for m in re.finditer(r"SpawnPatrol\(_world,\s*_l(\d+)\s*,\s*([-\d.f]+)f?\s*,", src):
        placements.append(("SpawnPatrol", int(m.group(1)), 0.0, fnum(m.group(2))))

    for kind, leg, distance, lateral in placements:
        seg = segments[leg - 1]
        if not -0.001 <= distance <= seg["length"] + 0.001:
            fail(f"{kind} {seg['name']} 거리 {distance}m가 구간 길이 {seg['length']:.1f}m를 벗어납니다")
        if abs(lateral) > seg["width"] * 0.5 - 0.5:
            fail(f"{kind} {seg['name']} 옆 {lateral}m가 골목 반폭 {seg['width'] * 0.5:.2f}m에서 벽에 붙습니다")

    notes.append(f"소품·게이트 배치 {len(placements)}곳: 모두 자기 구간 진행 축·골목 폭 안")


def check_csharp_syntax():
    try:
        import glob
        from tree_sitter import Language, Parser
        import tree_sitter_c_sharp
    except ImportError:
        notes.append("C# 구문 검사: tree-sitter 없음(건너뜀)")
        return

    parser = Parser(Language(tree_sitter_c_sharp.language()))
    files = sorted(glob.glob("Assets/**/*.cs", recursive=True))
    bad = 0
    for path in files:
        source = open(path, "rb").read()
        tree = parser.parse(source)
        stack = [tree.root_node]
        errors = 0
        while stack:
            node = stack.pop()
            if node.type == "ERROR" or node.is_missing:
                errors += 1
            stack.extend(node.children)
        if errors:
            bad += 1
            fail(f"{path}: C# 구문 오류 노드 {errors}개")

    if bad == 0:
        notes.append(f"C# 구문: {len(files)}개 파일 오류 0")


def main():
    segments, src = parse_course()
    if segments is None:
        print("\n".join(failures))
        return 1

    total = sum(seg["length"] for seg in segments)
    if abs(total - 817.0) > TOL:
        fail(f"총 길이가 {total}m입니다(설계 817m)")
    course_length = fnum(re.search(r"CourseLength\s*=\s*([\d.f]+)", src).group(1))
    if abs(course_length - total) > TOL:
        fail(f"CourseLength 상수 {course_length}가 실제 합 {total}과 다릅니다")

    thickness = fnum(re.search(r"WallThickness\s*=\s*([\d.f]+)", src).group(1))
    height_match = [fnum(v) for v in re.findall(r"WallHeight\s*=\s*([\d.f]+)", src)]
    if len(height_match) != 1:
        fail("WallHeight 상수가 하나가 아닙니다 — 구간마다 다른 벽 높이가 남아 있습니다")

    check_trace(segments)
    check_turns(segments)
    check_clearance(segments)
    check_elevation(segments)
    check_floor_seams(segments)
    check_walls(segments, thickness)
    check_checkpoints(segments, src)
    check_doors(segments, src)
    check_prop_placement(segments, src)
    check_fake_door_judgement(segments, src, open(FAKE, encoding="utf-8").read())
    check_csharp_syntax()

    home = open(HOME, encoding="utf-8").read()
    home_reach = fnum(re.search(r"reachDistance\s*=\s*([\d.f]+)", home).group(1))
    if home_reach >= segments[-1]["width"] * 0.5:
        fail("진짜 문 판정 거리가 골목 반폭 이상이라 지나가기만 해도 클리어됩니다")

    print("── 코스 요약 ──")
    acc = 0.0
    for i, seg in enumerate(segments):
        print(f"  {i + 1:2d}. {seg['name']}  {acc:6.1f}~{acc + seg['length']:6.1f}m  "
              f"길이 {seg['length']:6.1f}m  폭 {seg['width']:4.1f}m  "
              f"yaw {seg['yaw']:7.1f}°  지면 {seg['start'][1]:5.1f}→{seg['end'][1]:5.1f}m")
        acc += seg["length"]
    print(f"  총 연장 {total:.1f}m\n")

    for note in notes:
        print(f"  ✓ {note}")
    print()
    if failures:
        print("── 실패 ──")
        for f in failures:
            print(f"  ✗ {f}")
        return 1

    print("정적 검증 통과: 궤적·구간 연결·꺾임·겹침·고도·벽 닫힘·체크포인트·현관문 0건 문제")
    return 0


if __name__ == "__main__":
    sys.exit(main())
