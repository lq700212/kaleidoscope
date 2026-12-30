#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
kx_ui_index.py — Kaleidoscope.UI 控件语义索引（零第三方依赖，Python 3.7+）

【干什么】
   把库里 60+ 个控件类与 70+ 个样式键，编译成三层"给 Agent 查"的索引：
     agent-index/UI_INDEX.md          单页速查（Agent 一次读完，约 200 行）
     agent-index/ui-index.json        机器数据（意图 / 中文别名 / 依赖属性 / 示例）
     agent-index/cards/<栈>/<名字>.md  按需详情卡（命中后再读，平均 25 行）
   并提供一条命令把"中文需求"映射到"英文标识符"：
     python kx_ui_index.py --find "环形进度图 各工位占比"

【为什么需要它】
   库内标识符是英文（KxStatusDot / BrandGridHeader），宿主需求是中文（"状态灯""表格列头"），
   中间缺一张别名表。没有别名表时，Agent 只能 grep 英文名 + 通读 500 行 AGENT_UI_GUIDE，
   而且分不清"库里有"与"库里没有"（会把 KxChip 当成任意标签）。
   索引把这一步成本前移成一次建卡，之后每次查询只花 ~300 tokens。
   语义优先从源码注释抽取（库内约定【干什么】【怎么用】【为什么】），
   overrides.json 只放源码里没有的信息（中文别名 / 不要用于 / 一句话意图）——这是唯一手改文件。

【怎么用】
   python kx_ui_index.py --build              # 重建索引（改控件或 overrides 后跑）
   python kx_ui_index.py --find "<需求>"      # 检索，输出 Top 命中 + 分数 + 卡片路径
   python kx_ui_index.py --check              # 防腐烂门禁：别名覆盖率 / 悬空条目 / 注释过时
   python kx_ui_index.py --stats              # 只要数量统计

【维护】
   新增控件：源码写完 → overrides.json 补一条（别名 + 一句话）→ --build → --check 全绿。
   改名/删除控件：--check 会报"overrides 指向不存在的类/键"。
   不要手改 agent-index/ 下的生成物（UI_INDEX.md / ui-index.json / cards/）。

【复用】
   控件/样式键清单不在这里另写解析器：直接复用 kx_ui_audit.py 的
   collect_library_classes() / collect_library_styles()，避免两套正则漂移。
   本脚本只负责"语义层"（注释抽取 + 别名 + 检索 + 校验）。
"""

from __future__ import annotations

import json
import re
import sys
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import kx_ui_audit as audit  # noqa: E402  同目录的清单解析（单一事实来源）

LIB_WPF = audit.LIB_ROOT                 # <Kaleidoscope.UI>/WPF
LIB_UI = LIB_WPF.parent                  # <Kaleidoscope.UI>
WINFORMS_DIR = LIB_UI / "WinForms"
AGENT_DIR = LIB_UI / "agent-index"
OUT = AGENT_DIR
OVERRIDES = AGENT_DIR / "overrides.json"

DP_RE = re.compile(r"public\s+static\s+readonly\s+DependencyProperty\s+(\w+)Property")
EVENT_RE = re.compile(r"public\s+event\s+[\w.]+\s+(\w+)\s*;")
NS_RE = re.compile(r"^\s*namespace\s+([\w.]+)", re.M)


# ---------------------------------------------------------------------------
# 语义抽取：库内注释约定 【干什么】【怎么用】【为什么】
# ---------------------------------------------------------------------------
def clean(line: str) -> str:
    s = line.strip()
    s = re.sub(r"^(///|//|/\*|\*)\s?", "", s)
    return s.rstrip("*/ ").strip()


def section(text: str, tags, max_lines: int = 6, keep_blank: bool = False) -> str:
    """取注释里【tag】段的正文，到下一个【 或注释结束为止。

    keep_blank=False：遇空注释行即停（"干什么"这种首段摘要）；
    keep_blank=True ：允许段内空行（"怎么用"的 XAML 片段块之间常有空行）。
    """
    lines = text.splitlines()
    for i, raw in enumerate(lines):
        s = clean(raw)
        if any(s.startswith("【" + t) for t in tags):
            body = re.sub(r"^【[^】]+】\s*", "", s)
            out = [body] if body else []
            for nxt in lines[i + 1: i + 1 + max_lines + 6]:
                t = clean(nxt)
                if not t:
                    if out and not keep_blank:
                        break
                    continue
                if t.startswith("【") or not re.match(r"^(//|/\*|\*)", nxt.strip()):
                    break
                out.append(t)
            if out:
                return "\n".join(out) if keep_blank else " ".join(out)
    return ""


def summary_of(text: str) -> str:
    m = re.search(r"///\s*<summary>(.*?)</summary>", text, re.S)
    if not m:
        return ""
    body = re.sub(r"<[^>]+>", " ", m.group(1))
    body = " ".join(clean(x) for x in body.splitlines() if clean(x))
    return body.split("。")[0].strip()


def comment_block(lines, decl_index: int) -> str:
    """取类声明正上方的连续注释块。

    不能用"最近的 // ==== 分隔"当起点：同一文件常有 enum 在 class 之前，
    那样会把枚举的【干什么】错挂到类上（实测 KxIconButton 抽成"点击动效类型"）。
    """
    i = decl_index - 1
    block = []
    while i >= 0:
        s = lines[i].strip()
        if not s:
            block.append("")
        elif s.startswith(("//", "///", "/*", "*")):
            block.append(lines[i])
        else:
            break
        i -= 1
    return "\n".join(reversed(block))


def enrich(cs: Path, name: str) -> dict:
    """从单个 .cs 抽类注释语义（purpose / why / example / props / events / namespace）。"""
    text = audit.read_text(cs)
    m = re.search(r"^\s*(?:public|internal)\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+)*class\s+"
                  + re.escape(name) + r"\b", text, re.M)
    if not m:
        return {}
    lines = text.splitlines()
    ctx = comment_block(lines, text.count("\n", 0, m.start()))
    body = text[m.end(): m.end() + 20000].split("\npublic ")[0]
    nm = NS_RE.search(text)
    return {
        "purpose": section(ctx, ["干什么", "用途", "它是什么"]) or summary_of(ctx),
        "why": section(ctx, ["为什么"], max_lines=4),
        "example": section(ctx, ["怎么用", "怎么接", "用法"], max_lines=20, keep_blank=True),
        "props": DP_RE.findall(body),
        "events": EVENT_RE.findall(body),
        "namespace": nm.group(1) if nm else "",
    }


def collect(stack: str, rows) -> list:
    out = []
    for r in rows:
        cs = LIB_UI / r["_file"]
        if not cs.is_file():
            continue
        e = enrich(cs, r["name"])
        out.append({
            "name": r["name"], "base": r["base"], "kind": "class", "stack": stack,
            "file": r["_file"], "line": r.get("line", 0),
            "purpose": e.get("purpose", ""), "why": e.get("why", ""),
            "example": e.get("example", ""), "props": e.get("props", []),
            "events": e.get("events", []), "namespace": e.get("namespace", ""),
        })
    return out


def collect_winforms() -> list:
    """WinForms 清单：kx_ui_audit 只覆盖 WPF（Views/），这里用同一个 CLASS_RE 补齐。"""
    rows = []
    if not WINFORMS_DIR.is_dir():
        return rows
    for cs in sorted(WINFORMS_DIR.glob("*.cs")):
        text = audit.read_text(cs)
        for m in audit.CLASS_RE.finditer(text):
            tail = text[m.end(): m.end() + 200]
            bm = re.search(r":\s*([\w.<>]+)", tail)
            rows.append({
                "name": m.group(1), "base": bm.group(1) if bm else "",
                "_file": audit.rel(cs, LIB_UI),
                "line": audit.line_of(text, m.start()),
            })
    return rows


def load_overrides() -> dict:
    if not OVERRIDES.is_file():
        return {}
    try:
        return json.loads(audit.read_text(OVERRIDES))
    except json.JSONDecodeError as exc:
        print(f"FAIL overrides.json 不是合法 JSON：{exc}")
        sys.exit(1)


def build() -> dict:
    wpf = [dict(r, _file=f"WPF/Views/{r['file']}") for r in audit.collect_library_classes()]
    data = {"classes": collect("wpf", wpf) + collect("winforms", collect_winforms()),
            "keys": [], "version": _library_version()}

    ov = load_overrides()
    seen_keys = set()
    for k in audit.collect_library_styles():
        # DefaultDark / DefaultLight 同名同类型各一份，去重（宿主用 DynamicResource 引用，值随主题）
        if (k["key"], k["target"]) in seen_keys:
            continue
        seen_keys.add((k["key"], k["target"]))
        data["keys"].append({
            "key": k["key"], "target": k["target"], "kind": "style",
            "file": f"WPF/Themes/{k['file']}",
        })

    # 给类挂语义（stack:Name 可精确覆盖同名两栈类）
    for c in data["classes"]:
        meta = ov.get(f"{c['stack']}:{c['name']}") or ov.get(c["name"]) or {}
        c["intent"] = meta.get("intent") or c["purpose"]
        c["aliases"] = list(meta.get("aliases") or [])
        c["not_for"] = meta.get("not_for", "")
        c["category"] = meta.get("category", "")

    # 只有"写了别名"的样式键进需求检索——否则 400 多个主题 Brush 会把结果淹掉。
    # 未写别名的键仍在 ui-index.json 的 keys 里可 grep，只是不进 --find 排序。
    searchable_keys = []
    for k in data["keys"]:
        meta = ov.get(k["key"]) or {}
        if not meta.get("aliases"):
            continue
        searchable_keys.append(dict(k, **{
            "name": k["key"], "kind": "style", "stack": "wpf", "line": 0,
            "base": k["target"], "purpose": "", "props": [], "events": [], "example": "",
            "intent": meta.get("intent", ""),
            "aliases": list(meta.get("aliases") or []),
            "not_for": meta.get("not_for", ""),
            "category": meta.get("category", "样式键"),
        }))
    data["searchable"] = data["classes"] + searchable_keys

    OUT.mkdir(parents=True, exist_ok=True)
    with open(OUT / "ui-index.json", "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(data, ensure_ascii=False, indent=2))
    write_index_md(data)
    write_cards(data)
    return data


def _library_version() -> str:
    csproj = LIB_WPF / "Kaleidoscope.UI.csproj"
    if not csproj.is_file():
        return "unknown"
    m = re.search(r"<Version>([^<]+)</Version>", audit.read_text(csproj))
    return m.group(1).strip() if m else "unknown"


def write_index_md(data: dict) -> None:
    lines = [
        "# Kaleidoscope.UI 控件索引（自动生成，勿手改）",
        "",
        f"> 库版本 {data['version']}｜类 {len(data['classes'])}｜可检索样式键 "
        f"{len(data['searchable']) - len(data['classes'])}｜生成命令 `python WPF/tools/kx_ui_index.py --build`",
        ">",
        "> **Agent 用法**：先 `--find \"<需求>\"` → 命中后读 `cards/<栈>/<名字>.md` 拿最小示例 →",
        "> 完整源码与调用方用 codegraph。本页是兜底：`--find` 未命中时才从头扫一遍。",
        "",
    ]
    for stack, title in (("wpf", "WPF 控件类（Kaleidoscope.UI.Views）"),
                         ("winforms", "WinForms 控件类（Kaleidoscope.UI.WinForms）")):
        rows = [c for c in data["classes"] if c["stack"] == stack]
        lines += [f"## {title}（{len(rows)}）", ""]
        for c in rows:
            alias = ("｜别名：" + " / ".join(c["aliases"])) if c["aliases"] else "｜**缺别名**"
            lines.append(f"- **{c['name']}** `{c['base'] or '-'}` — {c['intent'] or '(缺描述)'}{alias}  ")
            lines.append(f"  `{c['file']}:{c['line']}`")
        lines.append("")
    styles = [k for k in data["searchable"] if k["kind"] == "style"]
    lines += [f"## 样式键（可检索 {len(styles)} 个，用在 `Style=\"{{StaticResource 键}}\"`）", ""]
    for k in styles:
        lines.append(f"- `{k['key']}` → {k['target']} — {k['intent']}｜别名：{' / '.join(k['aliases'])}")
    lines.append("")
    rest = len(data["keys"]) - len(styles)
    lines += [f"## 未收录进检索的样式键 / 主题常量（{rest} 个）", "",
              "主题 Brush、圆角、投影等，见 `ui-index.json` 的 `keys`；"
              "同 key 在 DefaultDark/DefaultLight 各一份，宿主用 DynamicResource 引用。", ""]
    with open(OUT / "UI_INDEX.md", "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


def write_cards(data: dict) -> None:
    # 类与"可检索样式键"都出卡：--find 的输出要能直接指向一个存在的文件
    for c in data["searchable"]:
        sd = OUT / "cards" / c["stack"]
        sd.mkdir(parents=True, exist_ok=True)
        fm = {"name": c["name"], "kind": c["kind"], "stack": c["stack"], "base": c["base"],
              "category": c["category"], "aliases": c["aliases"],
              "namespace": c.get("namespace", ""), "file": c["file"], "line": c.get("line", 0)}
        body = ["---"] + [f"{k}: {json.dumps(v, ensure_ascii=False)}" for k, v in fm.items()]
        body += ["---", "", f"# {c['name']}", "",
                 c["intent"] or c["purpose"] or "(缺用途描述)", ""]
        if c["kind"] == "style":
            body += [f"这是**样式键**（不是控件类）：用在 `Style=\"{{StaticResource {c['name']}}}\"`，"
                     f"目标类型 `{c['target']}`。", ""]
        if c["not_for"]:
            body += ["**不要用于**：" + c["not_for"], ""]
        if c.get("why"):
            body += ["## 为什么库里这么实现", "", c["why"], ""]
        if c.get("props"):
            body += ["## 主要依赖属性", "", ", ".join(f"`{p}`" for p in c["props"]), ""]
        if c.get("events"):
            body += ["## 事件", "", ", ".join(f"`{e}`" for e in c["events"]), ""]
        if c.get("example"):
            body += ["## 最小用法（摘自源码注释）", "", "```xml", c["example"], "```", ""]
            m = re.search(r"clr-namespace:([\w.]+)", c["example"])
            if m and c.get("namespace") and m.group(1) != c["namespace"]:
                body += [f"> 注意：源码注释写的命名空间 `{m.group(1)}` 与实际程序集命名空间 "
                         f"`{c['namespace']}` 不一致（注释已过时），编码时以 `{c['namespace']}` 为准。", ""]
        body += ["## 源码", "", f"`{c['file']}" + (f":{c['line']}" if c.get("line") else "") + "`", ""]
        with open(sd / f"{c['name']}.md", "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(body))


# ---------------------------------------------------------------------------
# 检索：最长公共子串 + 双向覆盖 + 壳词剔除
# ---------------------------------------------------------------------------
STOP = ["控件", "组件", "做一个", "做个", "一个", "需要", "想要", "实现", "页面", "界面",
        "功能", "支持", "可以", "怎么", "如何", "我要", "帮我", "显示", "用于", "用来"]

_LCS = {}


def lcs(a: str, b: str) -> int:
    if not a or not b:
        return 0
    key = a + "\x00" + b
    if key in _LCS:
        return _LCS[key]
    best, prev = 0, [0] * (len(b) + 1)
    for i in range(1, len(a) + 1):
        cur = [0] * (len(b) + 1)
        ai = a[i - 1]
        for j in range(1, len(b) + 1):
            if ai == b[j - 1]:
                cur[j] = prev[j - 1] + 1
                if cur[j] > best:
                    best = cur[j]
        prev = cur
    _LCS[key] = best
    return best


def norm(s: str) -> str:
    return re.sub(r"[\s\W_]+", "", s.lower())


def match_strength(query: str, field: str) -> float:
    """字段被查询覆盖 × 查询被字段覆盖^0.5；单字匹配判 0（"图""页"全是噪声）。"""
    q, f = norm(query), norm(field)
    if not q or not f:
        return 0.0
    n = lcs(q, f)
    if n < 2:
        return 0.0
    return (n / len(f)) * ((n / len(q)) ** 0.5)


def find(query: str, top: int = 5, threshold: float = 0.9):
    data = json.loads((OUT / "ui-index.json").read_text(encoding="utf-8"))
    qtext = query
    for w in STOP:
        qtext = qtext.replace(w, " ")
    scored = []
    for c in data.get("searchable", data["classes"]):
        best = 3.0 * match_strength(qtext, c["name"])
        for a in c.get("aliases") or []:
            best = max(best, 3.0 * match_strength(qtext, a))
        best = max(best, 1.0 * match_strength(qtext, c.get("intent") or c.get("purpose") or ""))
        best = max(best, 0.8 * match_strength(qtext, c.get("category") or ""))
        for p in (c.get("props") or [])[:12]:
            # 英文需求（"datagrid column width"）靠依赖属性名兜底
            best = max(best, 0.5 * match_strength(qtext, re.sub(r"(?<!^)(?=[A-Z])", " ", p)))
        if best >= threshold:
            scored.append((best, c))
    scored.sort(key=lambda x: -x[0])
    return scored[:top]


# ---------------------------------------------------------------------------
# 校验：防索引腐烂
# ---------------------------------------------------------------------------
def check() -> int:
    data = build()
    ov = load_overrides()
    live = {c["name"] for c in data["classes"]} | {k["key"] for k in data["keys"]}
    problems, warns = [], []

    for name in ov:
        if name.startswith("_"):
            continue
        base = name.split(":", 1)[-1]
        if base not in live:
            problems.append(f"overrides 指向不存在的类/键：{name}")

    no_alias = [c["name"] for c in data["classes"] if not c["aliases"]]
    no_intent = [c["name"] for c in data["classes"] if not (c["intent"] or c["purpose"])]
    if no_intent:
        problems.append("缺意图描述（Agent 无法判断该不该用）：" + ", ".join(no_intent))
    if no_alias:
        warns.append(f"缺中文别名 {len(no_alias)}/{len(data['classes'])}："
                     + ", ".join(no_alias[:12]) + (" ..." if len(no_alias) > 12 else ""))

    for c in data["classes"]:
        if not (LIB_UI / c["file"]).is_file():
            problems.append(f"索引指向的源码不存在：{c['name']} -> {c['file']}")
        m = re.search(r"clr-namespace:([\w.]+)", c["example"] or "")
        if m and c.get("namespace") and m.group(1) != c["namespace"]:
            warns.append(f"源码注释命名空间过时：{c['name']} 注释写 {m.group(1)}，"
                         f"实际 {c['namespace']}")

    covered = len([k for k in data["keys"]
                   if (ov.get(k["key"]) or {}).get("aliases")])
    print(f"类 {len(data['classes'])}｜样式键 {len(data['keys'])}（可检索 {covered}）"
          f"｜别名覆盖 {len(data['classes']) - len(no_alias)}/{len(data['classes'])}")
    for w in warns:
        print("WARN", w)
    for p in problems:
        print("FAIL", p)
    return 1 if problems else 0


if __name__ == "__main__":
    audit._force_utf8_console()
    if "--build" in sys.argv:
        d = build()
        print(f"classes={len(d['classes'])} keys={len(d['keys'])} "
              f"searchable={len(d['searchable'])} -> {OUT}")
    elif "--find" in sys.argv:
        i = sys.argv.index("--find")
        q = sys.argv[i + 1] if len(sys.argv) > i + 1 else ""
        hits = find(q)
        if not hits:
            print("[无命中] 库内没有对应控件/样式键：按 AGENT_UI_GUIDE §6 自绘，"
                  "并在 agent-index/overrides.json 补一条。")
            sys.exit(0)
        if hits[0][0] < 1.4:
            print("[弱匹配] 无精确对应，下列只是最接近的近似物，先确认再复用。")
        for score, c in hits:
            loc = f"{c['file']}:{c['line']}" if c.get("line") else c["file"]
            tier = "精确" if score >= 1.4 else "近似"
            print(f"{score:.2f} [{tier}] [{c.get('kind', 'class'):5}] {c['name']}  {loc}")
            print(f"      {c.get('intent') or c.get('purpose') or ''}")
            if c.get("not_for"):
                print(f"      [不要用于] {c['not_for']}")
            print(f"      卡片：agent-index/cards/{c['stack']}/{c['name']}.md")
    elif "--check" in sys.argv:
        sys.exit(check())
    elif "--stats" in sys.argv:
        d = build()
        print(Counter(c["stack"] for c in d["classes"]))
        print(Counter(k["kind"] for k in d["keys"]))
    else:
        print(__doc__)
