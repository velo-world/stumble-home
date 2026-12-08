#!/usr/bin/env python3
"""C# 조각(partial) 파일의 정적 점검 — Unity 없이 돌린다.

verify_blockout_course.py 가 구문·코스 좌표를 보는 반면, 이 스크립트는
파일을 쪼갠 뒤에 자주 나는 컴파일 에러 3종을 잡는다.

  1) CS0246 : 다른 네임스페이스 타입을 쓰는데 using 이 빠짐
              (UnityEngine 계열 using 누락도 같은 방식으로 본다)
  2) CS0102 : 같은 partial 타입에서 같은 이름의 필드/프로퍼티가 두 번 선언됨
  3) CS0111 : 같은 이름 + 같은 매개변수인 메서드가 두 번 선언됨

사용: python3 tools/audit_partials.py
"""
import os
import re
import sys
from collections import defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "Assets"))

USING = re.compile(r"^\s*using\s+(?:static\s+)?([\w.]+)\s*;", re.M)
NS_DECL = re.compile(r"^\s*namespace\s+([\w.]+)", re.M)
TYPE_HEAD = re.compile(
    r"(?:^|[;}\s])(?:\[[^\]]*\]\s*)*"
    r"((?:(?:public|internal|private|protected|static|sealed|abstract|readonly|unsafe|partial|new)\s+)*)"
    r"(class|struct|interface|enum)\s+([A-Za-z_]\w*)",
    re.M,
)
IDENT = re.compile(r"[A-Za-z_]\w*")

# 파일이 쓰는 이름 → 그 이름을 제공하는 using. Unity/Mirror 어셈블리 타입은
# 여기 있는 대표 이름으로만 확인한다(실제 컴파일은 Unity 에디터가 한다).
FRAMEWORK_SYMBOLS = {
    "UnityEngine": [
        "MonoBehaviour", "GameObject", "Transform", "Vector3", "Vector2", "Quaternion",
        "Mathf", "Color", "Debug", "Physics", "Collider", "Rigidbody", "Renderer",
        "Material", "PrimitiveType", "Time", "Input", "Camera", "Light", "LayerMask",
        "CharacterController", "SerializeField", "Tooltip", "Header", "RequireComponent",
        "DisallowMultipleComponent", "Gizmos", "Collision", "RaycastHit", "AnimationCurve",
        "Space", "Range", "ScriptableObject", "AudioSource", "AudioClip", "Screen",
        "Cursor", "Application", "Resources", "TextMesh", "Font", "Texture2D",
    ],
    "System.Collections.Generic": ["List", "Dictionary", "HashSet", "IEnumerable", "IReadOnlyList"],
    "System": ["Action", "Func", "Array", "Math", "Exception", "StringComparison"],
    "System.Collections": ["IEnumerator", "IEnumerable"],
    "UnityEngine.Rendering": ["AmbientMode", "FogMode"],
}


def strip_code(text):
    """주석과 문자열 리터럴을 같은 길이의 공백으로 바꾼다(줄 번호 유지)."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i)); i = j
        elif c == "/" and nxt == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append("".join(ch if ch == "\n" else " " for ch in text[i:j])); i = j
        elif c == "@" and nxt == '"':
            j = i + 2
            while j < n:
                if text[j] == '"' and text[j + 1:j + 2] == '"':
                    j += 2; continue
                if text[j] == '"':
                    j += 1; break
                j += 1
            out.append('"' + " " * max(0, j - i - 2) + '"'); i = j
        elif c == '"':
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2; continue
                if text[j] == '"':
                    j += 1; break
                if text[j] == "\n":
                    break
                j += 1
            out.append('"' + " " * max(0, j - i - 2) + '"'); i = j
        elif c == "'":
            j = i + 1
            while j < n:
                if text[j] == "\\":
                    j += 2; continue
                if text[j] == "'":
                    j += 1; break
                j += 1
            out.append("'" + " " * max(0, j - i - 2) + "'"); i = j
        else:
            out.append(c); i += 1
    return "".join(out)


def match_brace(code, open_idx):
    depth = 0
    for i in range(open_idx, len(code)):
        if code[i] == "{":
            depth += 1
        elif code[i] == "}":
            depth -= 1
            if depth == 0:
                return i
    return len(code) - 1


def line_of(code, idx):
    return code.count("\n", 0, idx) + 1


def split_members(body):
    """클래스 본문을 깊이 1 멤버 단위로 자른다. [(seg_text, start_idx)]"""
    members = []
    i, n, seg_start, depth = 0, len(body), 0, 0
    while i < n:
        c = body[i]
        if c == "{":
            depth += 1; i += 1; continue
        if c == "}":
            depth -= 1
            i += 1
            if depth == 0:
                j = i
                while j < n and body[j] in " \t\r\n":
                    j += 1
                if j < n and body[j] == ";":      # `};`
                    i = j + 1
                members.append((body[seg_start:i], seg_start))
                seg_start = i
            continue
        if c == ";" and depth == 0:
            members.append((body[seg_start:i + 1], seg_start))
            seg_start = i + 1
            i += 1
            continue
        i += 1
    if body[seg_start:].strip():
        members.append((body[seg_start:], seg_start))
    return members


def classify(seg):
    """멤버 조각을 (종류, 이름, 매개변수, 선언머리)로 읽는다."""
    head = re.sub(r"\[[^\]]*\]", " ", seg).strip()
    if not head:
        return None
    if re.match(r"^(?:this|operator)\b", head):
        return None
    m = re.search(r"\b(class|struct|interface|enum)\s+([A-Za-z_]\w*)", head)
    if m and not re.search(r"[()=]", head[: m.start()]):
        return ("nested", m.group(2), "", "")
    cut = len(head)
    for token in ("(", "=", ";", "{", "=>"):
        idx = head.find(token)
        if idx >= 0:
            cut = min(cut, idx)
    if cut == len(head):
        return None
    before = head[:cut].strip()
    nm = re.search(r"([A-Za-z_]\w*)\s*(?:<[^>]*>)?\s*(?:\[\s*,?\s*\])*\s*$", before)
    if not nm:
        return None
    name = nm.group(1)
    rest = head[cut:]
    if rest.startswith("("):
        depth, params, close = 0, "", -1
        for k, ch in enumerate(rest):
            if ch == "(":
                depth += 1
                if depth == 1:
                    continue
            elif ch == ")":
                depth -= 1
                if depth == 0:
                    close = k
                    break
            if close < 0 and depth >= 1:
                params += ch
        # 기본값은 시그니처가 아니다(같은 형이면 CS0111).
        sig = re.sub(r"=\s*[^,]*", "", params)
        return ("method", name, re.sub(r"\s+", "", sig), before)
    if rest.startswith("{") or rest.startswith("=>") or rest.startswith("="):
        return ("property", name, "", before)
    return ("field", name, "", before)


def field_names(seg, fallback):
    """`private CourseSegment _l1, _l2;` 처럼 한 줄에 여러 이름을 선언한 경우까지 이름을 모은다."""
    head = re.sub(r"\[[^\]]*\]", " ", seg)
    head = head.split("(", 1)[0]
    names = re.findall(r"(?<![\w.<])([A-Za-z_]\w*)\s*(?=[,;=])", head)
    return names or [fallback]


def load():
    infos = []
    for base, _, files in os.walk(ROOT):
        for f in sorted(files):
            if not f.endswith(".cs"):
                continue
            path = os.path.join(base, f)
            raw = open(path, encoding="utf-8").read()
            code = strip_code(raw)
            ns = NS_DECL.search(code)
            infos.append(
                dict(
                    rel=os.path.relpath(path, HERE),
                    code=code,
                    ns=ns.group(1) if ns else "",
                    usings=set(USING.findall(code)),
                )
            )
    return infos


def visible_namespaces(info):
    ok = set(info["usings"])
    parts = info["ns"].split(".") if info["ns"] else []
    for i in range(len(parts) + 1):
        ok.add(".".join(parts[:i]))
    return ok


def check_usings(infos):
    """using 이 빠진 타입 참조를 찾는다."""
    index = defaultdict(set)          # 타입 이름 -> {네임스페이스}
    for info in infos:
        for m in TYPE_HEAD.finditer(info["code"]):
            index[m.group(3)].add(info["ns"])
    for ns, names in FRAMEWORK_SYMBOLS.items():
        for name in names:
            index.setdefault(name, set()).add(ns)

    problems = []
    for info in infos:
        visible = visible_namespaces(info)
        code = info["code"]
        reported = set()
        for m in IDENT.finditer(code):
            name = m.group(0)
            if name in reported or name not in index:
                continue
            before = code[: m.start()].rstrip()
            if before.endswith(".") or before.endswith("::"):
                continue                      # 한정해서 쓴 이름
            candidates = index[name]
            if any(c in visible for c in candidates):
                continue
            reported.add(name)
            line = line_of(code, m.start())
            text = code.splitlines()[line - 1].strip()
            problems.append((info["rel"], line, name, sorted(candidates), text))
    return problems


def check_duplicates(infos):
    """같은 partial 타입 안에서 이름이 겹치는 멤버 선언을 찾는다."""
    per_type = defaultdict(list)
    for info in infos:
        code = info["code"]
        for m in TYPE_HEAD.finditer(code):
            if m.group(2) not in ("class", "struct"):
                continue
            brace = code.find("{", m.end())
            if brace < 0:
                continue
            end = match_brace(code, brace)
            body = code[brace + 1:end]
            base_line = line_of(code, brace)
            for seg, start in split_members(body):
                info_m = classify(seg)
                if not info_m or info_m[0] == "nested":
                    continue
                kind, name, sig, before = info_m
                lead = len(seg) - len(seg.lstrip())
                ln = base_line + body[: start + lead].count("\n")
                names = field_names(seg, name) if kind == "field" else [name]
                for declared in names:
                    per_type[(info["ns"], m.group(3))].append((kind, declared, sig, before, info["rel"], ln))

    dupes = []
    for (ns, tname), items in sorted(per_type.items()):
        by_name = defaultdict(list)
        for it in items:
            by_name[it[1]].append(it)
        for name, decls in sorted(by_name.items()):
            fields = [d for d in decls if d[0] in ("field", "property")]
            if len(fields) > 1:
                dupes.append(("CS0102", f"{ns}.{tname}.{name}", [(d[4], d[5]) for d in fields]))
            sigs = defaultdict(list)
            for d in decls:
                if d[0] == "method":
                    sigs[d[2]].append(d)
            for sig, ds in sigs.items():
                if len(ds) > 1:
                    dupes.append(("CS0111", f"{ns}.{tname}.{name}({sig})", [(d[4], d[5]) for d in ds]))
    return dupes


def main():
    infos = load()
    print(f"# C# 파일 {len(infos)}개 점검")

    problems = check_usings(infos)
    print("\n## using 누락(CS0246 후보)")
    if not problems:
        print("  없음")
    for rel, line, name, nss, text in problems:
        print(f"  {rel}:{line}  {name}  ← using {', '.join(nss)}\n      {text}")

    dupes = check_duplicates(infos)
    print("\n## 중복 멤버(CS0102 · CS0111 후보)")
    if not dupes:
        print("  없음")
    for code_name, target, locs in dupes:
        print(f"  [{code_name}] {target}")
        for rel, line in locs:
            print(f"      {rel}:{line}")

    return 1 if (problems or dupes) else 0


if __name__ == "__main__":
    sys.exit(main())
