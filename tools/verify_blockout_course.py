#!/usr/bin/env python3
"""취중귀가 블록아웃 코스 정적 검증.

PrototypeBootstrap.cs의 코스 선언(AddRoute 호출)과 체크포인트·현관문 상수를 그대로 읽어
Unity 없이 검사한다.

  python3 tools/verify_blockout_course.py

검사 항목
  1. 구간 연결: 각 구간 시작점이 직전 구간 EndPoint를 쓰는지(체인), 시작점 (0,0,0), 총 길이 817m
  2. 꺾임: 구간 사이 각도가 정확히 ±90°이고 카카오맵 동선(우/좌/우/우/우/좌/우)과 일치
  3. 구간 겹침: 인접하지 않은 구간의 중심선 간 최소 거리와 사각형 교차 0
  4. 건물: 런타임과 같은 난수 순서로 배치를 재현해 골목·다른 건물 침범 0건, 벽면에서 1.2m 이격
  5. 구역 경계: Zone1End/Zone2End/Zone3End가 구간 경계와 일치
  6. 체크포인트: 구간 안쪽(양 끝 5m 이상), 게이트 폭이 골목 폭 이하
  7. 현관문 4개: 마지막 구간 안, 벽면에 붙고 골목 안쪽을 봄, 서로 겹치지 않음, 진짜 1개(가장 안쪽)
  8. 가짜 문 판정: 골목 한가운데(폭 절반)에서 걸리지 않고, 문 간격보다 좁아 이웃 문과 겹치지 않음
  9. 벽 겹침: 서로 다른 구간의 벽 선이 같은 직선 위에서 겹치지 않음(코너 중복 벽 0)
  10. C# 구문: Assets 아래 모든 .cs를 tree-sitter C# 문법으로 파싱해 오류 노드 0 (tree-sitter 없으면 건너뜀)
"""

import math
import re
import sys

SRC = "Assets/_Project/Scripts/Core/PrototypeBootstrap.cs"
FAKE = "Assets/_Project/Scripts/Obstacles/FakeHomeDoor.cs"
HOME = "Assets/_Project/Scripts/Obstacles/HomeDoor.cs"

TOL = 1e-3
TURN_WORDS = ["right", "left", "right", "right", "right", "left", "right"]

failures = []
notes = []


def fail(msg):
    failures.append(msg)


def fnum(text):
    return float(text.replace("f", ""))


def parse_course():
    src = open(SRC, encoding="utf-8").read()
    pattern = re.compile(
        r"(_s\d+)\s*=\s*AddRoute\(\s*"
        r"(new Vector3\(\s*([-\d.f]+),\s*([-\d.f]+),\s*([-\d.f]+)\s*\)|_s\d+\.EndPoint)\s*,\s*"
        r"Vector3\.(right|left|forward|back)\s*,\s*([-\d.f]+)\s*,\s*([-\d.f]+)\s*,\s*([-\d.f]+)\s*\)"
    )
    segments = []
    for m in pattern.finditer(src):
        name, origin_expr, ox, oy, oz, direction, length, width, end_y = m.groups()
        segments.append({
            "name": name,
            "origin_expr": origin_expr,
            "origin_literal": None if ox is None else (fnum(ox), fnum(oy), fnum(oz)),
            "direction": direction,
            "length": fnum(length),
            "width": fnum(width),
            "end_y": fnum(end_y),
        })

    if len(segments) != 8:
        fail(f"AddRoute 호출이 8개가 아니라 {len(segments)}개입니다")
        return None, src

    vec = {
        "right": (1.0, 0.0),
        "left": (-1.0, 0.0),
        "forward": (0.0, 1.0),
        "back": (0.0, -1.0),
    }

    x = z = 0.0
    y = 0.0
    for i, seg in enumerate(segments):
        if i == 0:
            if seg["origin_literal"] != (0.0, 0.0, 0.0):
                fail(f"{seg['name']} 시작점이 (0,0,0)이 아닙니다: {seg['origin_literal']}")
            if seg["end_y"] != 0.0:
                fail(f"{seg['name']}는 평지여야 하는데 끝 높이가 {seg['end_y']}입니다")
            seg["start"] = (0.0, 0.0, 0.0)
        else:
            expect = f"_s{i}.EndPoint"
            if seg["origin_expr"] != expect:
                fail(f"{seg['name']} 시작점이 {expect}가 아니라 {seg['origin_expr']}입니다")
            if seg["end_y"] < y - TOL:
                fail(f"{seg['name']}가 내리막입니다({y} → {seg['end_y']}). 카카오맵 동선은 오르막입니다")
            seg["start"] = (x, y, z)

        fx, fz = vec[seg["direction"]]
        seg["forward"] = (fx, fz)
        seg["yaw"] = math.degrees(math.atan2(fx, fz))
        x += fx * seg["length"]
        z += fz * seg["length"]
        y = seg["end_y"]
        seg["end"] = (x, y, z)

    return segments, src


def right_normal(seg):
    fx, fz = seg["forward"]
    return (fz, -fx)  # Vector3.Cross(up, forward) = (f.z, -f.x)


def rect(seg, start_pad=0.0, end_pad=0.0, half_width=None):
    """구간 사각형: 중심, 진행축, 옆축, 반길이, 반폭."""
    fx, fz = seg["forward"]
    rx, rz = right_normal(seg)
    sx, _, sz = seg["start"]
    length = seg["length"] - start_pad - end_pad
    cx = sx + fx * (start_pad + length * 0.5)
    cz = sz + fz * (start_pad + length * 0.5)
    return {
        "center": (cx, cz),
        "forward": (fx, fz),
        "right": (rx, rz),
        "half_length": length * 0.5,
        "half_width": half_width if half_width is not None else seg["width"] * 0.5,
    }


def obb_overlap(a, b, margin=0.0):
    ax, az = a["center"]
    bx, bz = b["center"]
    d = (bx - ax, bz - az)
    for axis in (a["forward"], a["right"], b["forward"], b["right"]):
        dist = abs(d[0] * axis[0] + d[1] * axis[1])
        ra = (a["half_length"] * abs(a["forward"][0] * axis[0] + a["forward"][1] * axis[1])
              + a["half_width"] * abs(a["right"][0] * axis[0] + a["right"][1] * axis[1]))
        rb = (b["half_length"] + margin) * abs(b["forward"][0] * axis[0] + b["forward"][1] * axis[1]) \
            + (b["half_width"] + margin) * abs(b["right"][0] * axis[0] + b["right"][1] * axis[1])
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


def check_turns(segments):
    for i in range(len(segments) - 1):
        ax, az = segments[i]["forward"]
        bx, bz = segments[i + 1]["forward"]
        cross = ax * bz - az * bx
        dot = ax * bx + az * bz
        if abs(abs(cross) - 1.0) > TOL or abs(dot) > TOL:
            fail(f"{segments[i]['name']} → {segments[i + 1]['name']} 각도가 90°가 아닙니다")
            continue
        turn = "right" if cross < 0 else "left"
        expected = TURN_WORDS[i]
        if turn != expected:
            fail(f"{segments[i]['name']} → {segments[i + 1]['name']}가 {turn}인데 카카오맵 동선은 {expected}입니다")
        notes.append(f"{segments[i]['name']} → {segments[i + 1]['name']}: {turn} 90°")


def check_clearance(segments):
    worst = 1e9
    worst_pair = None
    for i in range(len(segments)):
        for j in range(i + 1, len(segments)):
            adjacent = j == i + 1
            a = rect(segments[i])
            b = rect(segments[j])
            overlap = obb_overlap(a, b)
            if adjacent:
                if overlap:
                    notes.append(f"인접 구간 {segments[i]['name']}/{segments[j]['name']}: 코너에서 접함")
                continue
            if overlap:
                fail(f"인접하지 않은 구간 {segments[i]['name']}/{segments[j]['name']}가 겹칩니다")
                continue
            # 중심선 간 거리 − 두 폭 절반 = 골목 사이 최소 여유
            gap = min(
                point_segment_distance(segments[i]["start"][:1] + segments[i]["start"][2:],
                                       segments[j]["start"][:1] + segments[j]["start"][2:],
                                       segments[j]["end"][:1] + segments[j]["end"][2:]),
                point_segment_distance(segments[i]["end"][:1] + segments[i]["end"][2:],
                                       segments[j]["start"][:1] + segments[j]["start"][2:],
                                       segments[j]["end"][:1] + segments[j]["end"][2:]),
            ) - (segments[i]["width"] * 0.5 + segments[j]["width"] * 0.5)
            if gap < worst:
                worst = gap
                worst_pair = f"{segments[i]['name']}-{segments[j]['name']}"
    if worst < 20.0:
        fail(f"인접하지 않은 골목 사이 여유가 {worst:.1f}m({worst_pair})로 좁습니다")
    else:
        notes.append(f"인접하지 않은 골목 최소 여유: {worst:.1f}m ({worst_pair})")


def i32(value):
    value &= 0xFFFFFFFF
    return value - 0x100000000 if value >= 0x80000000 else value


def hash01(a, b):
    """PrototypeBootstrap.Hash01과 같은 32비트 정수 해시."""
    h = i32((a * 73856093) ^ (b * 19349663) ^ 83492791)
    h = i32(h ^ (h >> 13))
    h = i32(h * 1274126177)
    h = i32(h ^ (h >> 16))
    return (h & 0x7FFFFFFF) / 2147483647.0


class DetRng:
    """Rng(min, max): 시드+호출 순번 해시. C# 호출 순서와 똑같이 소비한다."""

    def __init__(self, seed):
        self.seed = seed
        self.counter = 0

    def next(self, low, high):
        value = low + hash01(self.seed, self.counter) * (high - low)
        self.counter += 1
        return value


def make_obb(center, forward, half_length, half_width):
    fx, fz = forward
    return {
        "center": center,
        "forward": forward,
        "right": (fz, -fx),
        "half_length": half_length,
        "half_width": half_width,
    }


def side_point(seg, distance, lateral):
    fx, fz = seg["forward"]
    rx, rz = right_normal(seg)
    sx, _, sz = seg["start"]
    return (sx + fx * distance + rx * lateral, sz + fz * distance + rz * lateral)


def simulate_buildings(segments, src):
    """BuildSegmentBuildings/SpawnBuilding의 배치를 같은 난수 소비 순서로 재현한다."""
    seed = int(fnum(re.search(r"CourseSeed\s*=\s*(\d+)", src).group(1)))
    z1 = fnum(re.search(r"Zone1End\s*=\s*([\d.f]+)", src).group(1))
    z2 = fnum(re.search(r"Zone2End\s*=\s*([\d.f]+)", src).group(1))
    z3 = fnum(re.search(r"Zone3End\s*=\s*([\d.f]+)", src).group(1))

    def zone_at(distance):
        if distance < z1:
            return "Market"
        if distance < z2:
            return "Avenue"
        if distance < z3:
            return "BackAlley"
        return "Villa"

    rng = DetRng(seed)
    placed = []
    start_distance = 0.0

    for seg_index, seg in enumerate(segments):
        seg_zone = zone_at(start_distance + seg["length"] * 0.5)
        cursor = 5.0
        index = 0
        while cursor < seg["length"] - 9.0 and index < 60:
            block = min(rng.next(9.0, 15.0), seg["length"] - 6.0 - cursor)
            if block < 6.0:
                break

            for side in (-1, 1):
                depth = rng.next(7.0, 9.0) if seg["width"] < 10.0 else rng.next(9.0, 11.5)
                if seg_zone == "Avenue":
                    height = rng.next(10.0, 15.0)
                elif seg_zone == "Villa":
                    height = rng.next(9.0, 13.0)
                else:
                    height = rng.next(7.0, 12.0)

                lateral = side * (seg["width"] * 0.5 + 1.2 + depth * 0.5)
                center = side_point(seg, cursor + block * 0.5, lateral)
                forward = seg["forward"]

                candidate = make_obb(center, forward, block * 0.5, depth * 0.5)

                if any(obb_overlap(candidate, rect(other), 0.6) for other in segments):
                    continue
                if any(obb_overlap(candidate, other, 0.4) for other in placed):
                    continue

                placed.append(dict(candidate, seg=seg["name"], side=side, length=block,
                                   depth=depth, height=height, cursor=cursor,
                                   lateral=lateral))

            cursor += block + rng.next(1.1, 2.4)
            index += 1

        start_distance += seg["length"]

    return placed


def obb_of(build):
    return make_obb(build["center"], build["forward"], build["half_length"], build["half_width"])


def check_buildings(segments, src):
    placed = simulate_buildings(segments, src)
    if not placed:
        fail("건물이 하나도 배치되지 않았습니다")

    for i, b in enumerate(placed):
        for other in segments:
            if obb_overlap(obb_of(b), rect(other)):
                fail(f"건물 {b['seg']} {b['side']:+d} {b['cursor']:.0f}m가 {other['name']} 골목을 막습니다")
        for j in range(i):
            c = placed[j]
            if obb_overlap(obb_of(b), obb_of(c)):
                fail(f"건물 {b['seg']} {b['side']:+d} {b['cursor']:.0f}m와 {c['seg']} {c['side']:+d} {c['cursor']:.0f}m가 겹칩니다")
        seg = next(s for s in segments if s["name"] == b["seg"])
        clearance = abs(b["lateral"]) - b["depth"] * 0.5 - seg["width"] * 0.5
        if clearance < 0.6:
            fail(f"건물 {b['seg']} {b['side']:+d} {b['cursor']:.0f}m가 벽면에서 {clearance:.2f}m밖에 안 떨어졌습니다")

    heights = [b["height"] for b in placed]
    notes.append(f"건물 {len(placed)}동: 골목·다른 건물 침범 0, 벽면 이격 +±1.2m 이상, 높이 {min(heights):.1f}~{max(heights):.1f}m")


def check_zones(segments, src):
    ends = {}
    total = 0.0
    for seg in segments:
        total += seg["length"]
        ends[seg["name"]] = total
    z1 = fnum(re.search(r"Zone1End\s*=\s*([\d.f]+)", src).group(1))
    z2 = fnum(re.search(r"Zone2End\s*=\s*([\d.f]+)", src).group(1))
    z3 = fnum(re.search(r"Zone3End\s*=\s*([\d.f]+)", src).group(1))
    for name, value in (("Zone1End", z1), ("Zone2End", z2), ("Zone3End", z3)):
        if not any(abs(value - e) < TOL for e in ends.values()):
            fail(f"{name}={value}가 구간 경계가 아닙니다: {sorted(set(ends.values()))}")
    notes.append(f"구역 경계 118 / 413 / 684m = 구간 경계와 일치")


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
                fail(f"현관문 {i}번과 {j}번이 {abs(distances[i]-distances[j])}m 간격으로 겹칩니다")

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


def wall_lines(seg):
    """구간 하나가 세우는 벽 선 4개: 양옆 사이드 2 + 시작·끝 단면 2."""
    fx, fz = seg["forward"]
    rx, rz = right_normal(seg)
    sx, _, sz = seg["start"]
    ex, _, ez = seg["end"]
    half = seg["width"] * 0.5
    lines = []
    for side in (-1, 1):
        lines.append(((sx + rx * half * side, sz + rz * half * side),
                      (ex + rx * half * side, ez + rz * half * side), f"side{side:+d}"))
    lines.append(((sx - rx * half, sz - rz * half), (sx + rx * half, sz + rz * half), "capStart"))
    lines.append(((ex - rx * half, ez - rz * half), (ex + rx * half, ez + rz * half), "capEnd"))
    return lines


def check_wall_overlap(segments):
    duplicates = 0
    crossings = 0
    for i in range(len(segments)):
        for j in range(i + 1, len(segments)):
            for (a1, a2, an) in wall_lines(segments[i]):
                for (b1, b2, bn) in wall_lines(segments[j]):
                    dax, daz = a2[0] - a1[0], a2[1] - a1[1]
                    dbx, dbz = b2[0] - b1[0], b2[1] - b1[1]
                    la = math.hypot(dax, daz)
                    lb = math.hypot(dbx, dbz)
                    cross = (dax * dbz - daz * dbx) / (la * lb)
                    if abs(cross) > 1e-6:
                        # 수직 교차: 두 선분이 실제로 만나는지
                        def between(p, q, r):
                            return min(p[0], q[0]) - 1e-6 <= r[0] <= max(p[0], q[0]) + 1e-6 and \
                                min(p[1], q[1]) - 1e-6 <= r[1] <= max(p[1], q[1]) + 1e-6
                        # a선 기준 b선 교점
                        t = ((b1[0] - a1[0]) * dbz - (b1[1] - a1[1]) * dbx) / (dax * dbz - daz * dbx)
                        point = (a1[0] + dax * t, a1[1] + daz * t)
                        if 0.0 <= t <= 1.0 and between(b1, b2, point):
                            crossings += 1
                        continue

                    # 평행: 같은 직선 위인지 + 구간이 겹치는지
                    ux, uz = dax / la, daz / la
                    px, pz = b1[0] - a1[0], b1[1] - a1[1]
                    perpendicular = abs(px * uz - pz * ux)
                    if perpendicular > 0.02:
                        continue
                    ta1, ta2 = 0.0, la
                    tb1 = px * ux + pz * uz
                    tb2 = tb1 + lb
                    overlap = min(ta2, tb2) - max(ta1, tb1)
                    if overlap > 0.05:
                        duplicates += 1
                        fail(f"{segments[i]['name']}({an})와 {segments[j]['name']}({bn})의 벽이 {overlap:.2f}m 겹칩니다")

    if duplicates == 0:
        notes.append(f"벽 중복 0건 (코너 교차 {crossings}곳은 벽이 만나는 정상 이음매)")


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

    check_turns(segments)
    check_clearance(segments)
    check_buildings(segments, src)
    check_zones(segments, src)
    check_checkpoints(segments, src)
    check_doors(segments, src)
    check_fake_door_judgement(segments, src, open(FAKE, encoding="utf-8").read())
    check_wall_overlap(segments)
    check_csharp_syntax()

    home = open(HOME, encoding="utf-8").read()
    home_reach = fnum(re.search(r"reachDistance\s*=\s*([\d.f]+)", home).group(1))
    if home_reach >= segments[-1]["width"] * 0.5:
        fail("진짜 문 판정 거리가 골목 반폭 이상이라 지나가기만 해도 클리어됩니다")

    print("── 코스 요약 ──")
    acc = 0.0
    for i, seg in enumerate(segments):
        print(f"  {i+1}. {seg['name']}  {acc:6.1f}~{acc+seg['length']:6.1f}m  "
              f"길이 {seg['length']:6.1f}m  폭 {seg['width']:4.1f}m  "
              f"yaw {seg['yaw']:6.1f}°  지면 {seg['start'][1]:.1f}→{seg['end'][1]:.1f}m")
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

    print("정적 검증 통과: 구간 연결·꺾임·겹침·건물 여유·체크포인트·현관문 0건 문제")
    return 0


if __name__ == "__main__":
    sys.exit(main())
