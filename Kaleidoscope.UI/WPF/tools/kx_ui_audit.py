#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
kx_ui_audit.py — Kaleidoscope.UI 控件复用审计（零第三方依赖，Python 3.7+）

【干什么】
   扫描宿主项目的 XAML / C#，找出"库内已有现成实现、宿主却又手搓一遍"的高置信信号，
   让 Agent 与人在提交前就能发现"重复造轮子"。

【为什么】
   Kaleidoscope.UI 沉淀了胶囊圆角、圆形图标按钮、圆角弹窗、开关/勾选、通用转换器、
   环形图、高频帧呈现等资产。历史返工全部源于"没查库就自绘"（HJVision/AIris/Sinan 三次
   胶囊圆角返工、AIris 主窗焦点虚线框）。本脚本把"该查库"变成一条命令。

【怎么用】
   python kx_ui_audit.py <宿主扫描目录>            # 只报告，退出码 0
   python kx_ui_audit.py <宿主扫描目录> --strict   # 高置信命中 → 退出码 1（CI/提交前）
   python kx_ui_audit.py <宿主扫描目录> --json     # 供 Agent 解析
   python kx_ui_audit.py --list-controls           # 打印库内全部样式键/控件类（自动读源码）

   豁免：在扫描根放 .kx-ui-audit.json
     { "allowRules": ["KX004"], "ignore": ["**/Legacy/**"], "note": "为什么豁免" }

【规则与置信度】
   KX001 高  超大圆角字面值（CornerRadius>=90）        → KxCapsuleBorder
   KX002 中  CornerRadius 绑定 ActualHeight/ActualWidth → KxCapsuleBorder
   KX003 高  自写 InverseBool/BoolToVisibility/CapsuleRadius 转换器 → 库转换器
   KX004 中  自定义 CheckBox ControlTemplate          → KxCheckBox / KxSwitch
   KX005 低  自定义 RadioButton 模板且含圆角           → KxLangButton / KxNavButton
   KX006 低  WindowStyle=None + AllowsTransparency 自绘窗 → ChromeDialogWindow/ChromeBorderlessWindow
   KX007 低  同文件手写 —/▢/✕ 三系统钮                → KxTitleMin/Max/CloseButton
   KX008 高  手写 WriteableBitmap 帧呈现               → KxFrameSurface
   KX009 高  KxThemeSwitchButton 同时绑 Command/Click  → 只绑 IsDarkTheme

   低置信规则用于提醒，不参与 --strict 失败判定（避免误报卡住提交）。

【维护】
   库新增样式键 / 控件类后无需改本脚本：--list-controls 直接读 Themes/*.xaml 与 Views/*.cs。
   只有新增"反模式规则"时才在 RULES 区加一条。
"""

from __future__ import annotations

import argparse
import fnmatch
import json
import re
import sys
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Tuple

# ---------------------------------------------------------------------------
# 控制台 UTF-8：Windows PowerShell 默认 GBK，直接 print 中文会乱码。
# 先切代码页再重配 stdout；失败不影响扫描（只是显示乱码，JSON 仍正确）。
# ---------------------------------------------------------------------------
def _force_utf8_console() -> None:
    if sys.platform == "win32":
        try:
            import ctypes

            ctypes.windll.kernel32.SetConsoleOutputCP(65001)
        except Exception:
            pass
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")  # type: ignore[attr-defined]
    except Exception:
        pass


# ---------------------------------------------------------------------------
# 库自身位置：脚本在 <Kaleidoscope.UI>/tools/ 下
# ---------------------------------------------------------------------------
LIB_ROOT = Path(__file__).resolve().parent.parent
THEMES_DIR = LIB_ROOT / "Themes"
VIEWS_DIR = LIB_ROOT / "Views"
CONVERTERS_DIR = LIB_ROOT / "Converters"

SKIP_DIRS = {"bin", "obj", ".git", ".vs", "node_modules", "packages"}
DEFAULT_IGNORE = ["**/bin/**", "**/obj/**", "**/.git/**"]

# 高置信规则：--strict 只看这些
HIGH_CONFIDENCE = {"KX001", "KX003", "KX008", "KX009"}

RULE_TEXT = {
    "KX001": ("超大圆角字面值", "ui:KxCapsuleBorder（禁止 CornerRadius=99）"),
    "KX002": ("CornerRadius 绑定 ActualHeight/ActualWidth", "优先 ui:KxCapsuleBorder"),
    "KX003": ("自写通用转换器", "Kaleidoscope.UI.Converters 里的库转换器"),
    "KX004": ("自定义 CheckBox 模板", "KxCheckBox / KxSwitch"),
    "KX005": ("自定义 RadioButton 圆角模板", "KxLangButton / KxNavButton"),
    "KX006": ("自绘无边框窗", "ChromeDialogWindow / ChromeBorderlessWindow"),
    "KX007": ("手写系统三钮", "KxTitleMinButton / KxTitleMaxButton / KxTitleCloseButton"),
    "KX008": ("手写 WriteableBitmap 帧呈现", "KxFrameSurface"),
    "KX009": ("KxThemeSwitchButton 同时绑 Command/Click", "只绑 IsDarkTheme（TwoWay）"),
}


# ---------------------------------------------------------------------------
# 文件读取：XAML 可能是 UTF-8 无 BOM / 带 BOM / 旧文件 GBK
# ---------------------------------------------------------------------------
def read_text(path: Path) -> str:
    raw = path.read_bytes()
    for enc in ("utf-8-sig", "utf-8", "gbk"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            continue
    return raw.decode("utf-8", errors="replace")


def line_of(text: str, index: int) -> int:
    return text.count("\n", 0, index) + 1


def rel(path: Path, root: Path) -> str:
    try:
        return path.resolve().relative_to(root.resolve()).as_posix()
    except ValueError:
        return path.as_posix()


# ---------------------------------------------------------------------------
# 库清单（--list-controls）
# ---------------------------------------------------------------------------
STYLE_ELEMENT_RE = re.compile(r"<(?![/!])([A-Za-z][\w:.]*)\b([^>]*?)/?>", re.S)
ATTR_RE = re.compile(r'([\w:]+)\s*=\s*"([^"]*)"')


def _attrs(blob: str) -> Dict[str, str]:
    return {k: v for k, v in ATTR_RE.findall(blob)}


def collect_library_styles() -> List[Dict[str, str]]:
    """从 Themes/*.xaml 提取全部 keyed 资源（样式键 + 键板 Brush + CornerRadius 常量）。

    注意：不能只匹配 <Style>，否则 DefaultLight/DefaultDark 的几十个 Brush.* 键会被漏掉，
    Agent 会误以为"库里没有这个键"。
    """
    rows: List[Dict[str, str]] = []
    if not THEMES_DIR.is_dir():
        return rows
    for xaml in sorted(THEMES_DIR.glob("*.xaml")):
        text = read_text(xaml)
        for m in STYLE_ELEMENT_RE.finditer(text):
            attrs = _attrs(m.group(2))
            key = attrs.get("x:Key")
            if not key:
                continue
            rows.append(
                {
                    "key": key,
                    "target": attrs.get("TargetType", m.group(1)),
                    "file": xaml.name,
                }
            )
    # 去重（同一 key 可能基于条件重复定义）
    seen = set()
    out = []
    for r in rows:
        sig = (r["key"], r["target"], r["file"])
        if sig in seen:
            continue
        seen.add(sig)
        out.append(r)
    return out


CLASS_RE = re.compile(r"^\s*public\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+)*class\s+(\w+)", re.M)


def collect_library_classes() -> List[Dict[str, object]]:
    """从 Views/*.cs 提取公开类与基类（控件清单）。

    附带行号：语义索引（kx_ui_index.py）要用它生成"源码定位"，避免卡片指向漂移。
    partial 类（如 KxThemeRevealTransition.cs / .Bitmap.cs / .Native.cs）只保留一条，
    优先主文件 `Name.cs`；基类只在类声明头（到 `{` 之前）解析，避免误抓声明体里的嵌套类。
    """
    if not VIEWS_DIR.is_dir():
        return []
    by_name: Dict[str, Dict[str, object]] = {}
    for cs in sorted(VIEWS_DIR.glob("*.cs")):
        text = read_text(cs)
        for m in CLASS_RE.finditer(text):
            name = m.group(1)
            head_end = text.find("{", m.end())
            if head_end < 0:
                head_end = m.end() + 200
            head = text[m.end():head_end]
            base = ""
            bm = re.search(r":\s*([\w.<>]+)", head)
            if bm:
                base = bm.group(1)
            row = {"name": name, "base": base, "file": cs.name,
                   "line": line_of(text, m.start())}
            prev = by_name.get(name)
            if prev is None or (prev["file"] != name + ".cs" and cs.name == name + ".cs"):
                by_name[name] = row
    rows = list(by_name.values())
    rows.sort(key=lambda r: (r["file"], r["line"]))
    return rows


def print_library_controls(as_json: bool) -> int:
    styles = collect_library_styles()
    classes = collect_library_classes()
    if as_json:
        print(json.dumps({"version": _library_version(), "styles": styles, "classes": classes},
                         ensure_ascii=False, indent=2))
        return 0

    print("Kaleidoscope.UI 控件/样式清单（自动读取源码，库版本 %s）" % _library_version())
    print("=" * 72)
    print("\n[公开类] %d 个（Views/*.cs，含控件与辅助类）" % len(classes))
    for c in classes:
        base = (" : " + c["base"]) if c["base"] else ""
        print("  - %-24s%s  (%s)" % (c["name"], base, c["file"]))

    print("\n[资源键] %d 条（Themes/*.xaml：样式 + 键板 Brush + 圆角常量）" % len(styles))
    by_file: Dict[str, List[Dict[str, str]]] = {}
    for s in styles:
        by_file.setdefault(s["file"], []).append(s)
    for fname in sorted(by_file):
        print("\n  %s" % fname)
        for s in by_file[fname]:
            print("    %-26s -> %s" % (s["key"], s["target"]))
    print("\n提示：新建控件前先跑 `python tools/kx_ui_index.py --find \"<中文需求>\"`（含中文别名的语义索引）；"
          "确无对应物才自绘。场景表见 AGENT_UI_GUIDE.md 第 3 节。")
    return 0


def _library_version() -> str:
    csproj = LIB_ROOT / "Kaleidoscope.UI.csproj"
    if not csproj.is_file():
        return "unknown"
    m = re.search(r"<Version>([^<]+)</Version>", read_text(csproj))
    return m.group(1).strip() if m else "unknown"


# ---------------------------------------------------------------------------
# 规则
# ---------------------------------------------------------------------------
Finding = Dict[str, object]


def _finding(rule: str, path: Path, root: Path, text: str, index: int, detail: str) -> Finding:
    return {
        "rule": rule,
        "title": RULE_TEXT[rule][0],
        "fix": RULE_TEXT[rule][1],
        "severity": "high" if rule in HIGH_CONFIDENCE else "low",
        "file": rel(path, root),
        "line": line_of(text, index),
        "detail": detail,
    }


CORNER_ATTR_RE = re.compile(r'CornerRadius\s*=\s*"([^"]*)"')
NUMBER_RE = re.compile(r"-?\d+(?:\.\d+)?")


def check_kx001(path: Path, root: Path, text: str) -> Iterable[Finding]:
    for m in CORNER_ATTR_RE.finditer(text):
        raw = m.group(1).strip()
        if "{" in raw:  # 绑定表达式交给 KX002
            continue
        nums = [float(n) for n in NUMBER_RE.findall(raw)]
        if nums and max(nums) >= 90:
            yield _finding("KX001", path, root, text, m.start(), 'CornerRadius="%s"' % raw)


def check_kx002(path: Path, root: Path, text: str) -> Iterable[Finding]:
    for m in CORNER_ATTR_RE.finditer(text):
        raw = m.group(1)
        if "ActualHeight" in raw or "ActualWidth" in raw:
            yield _finding("KX002", path, root, text, m.start(),
                           'CornerRadius="%s"' % raw.strip())


CONVERTER_NAME_RE = re.compile(
    r"\bclass\s+(\w*(?:InverseBool|BoolToVisibility|BooleanToVisibility|CapsuleRadius)\w*)\s*:\s*IValueConverter",
)


def check_kx003(path: Path, root: Path, text: str) -> Iterable[Finding]:
    for m in CONVERTER_NAME_RE.finditer(text):
        yield _finding("KX003", path, root, text, m.start(), "自写转换器 %s" % m.group(1))


TEMPLATE_TARGET_RE = re.compile(r"<ControlTemplate\b([^>]*)>", re.S)


def _template_targets(text: str) -> Iterable[Tuple[int, str]]:
    for m in TEMPLATE_TARGET_RE.finditer(text):
        attrs = _attrs(m.group(1))
        target = attrs.get("TargetType", "")
        if target:
            yield m.start(), target


def check_kx004(path: Path, root: Path, text: str) -> Iterable[Finding]:
    for idx, target in _template_targets(text):
        if target.endswith("CheckBox}") or target == "CheckBox":
            yield _finding("KX004", path, root, text, idx, "ControlTemplate TargetType=%s" % target)


def check_kx005(path: Path, root: Path, text: str) -> Iterable[Finding]:
    has_radius = "CornerRadius" in text
    if not has_radius:
        return
    for idx, target in _template_targets(text):
        if target.endswith("RadioButton}") or target == "RadioButton":
            yield _finding("KX005", path, root, text, idx,
                           "ControlTemplate TargetType=%s 且同文件含 CornerRadius" % target)


SELF_DRAWN_WINDOW_RE = re.compile(r"<Window\b[^>]*>", re.S)
LIB_WINDOW_BASES = ("ChromeDialogWindow", "ChromeBorderlessWindow")


def check_kx006(path: Path, root: Path, text: str) -> Iterable[Finding]:
    if any(b in text for b in LIB_WINDOW_BASES):
        return
    for m in SELF_DRAWN_WINDOW_RE.finditer(text):
        attrs = _attrs(m.group(0))
        style_none = attrs.get("WindowStyle", "").strip() == "None"
        transparent = attrs.get("AllowsTransparency", "").strip().lower() == "true"
        if style_none and transparent:
            yield _finding("KX006", path, root, text, m.start(),
                           'WindowStyle="None" + AllowsTransparency="True"')


SYS_GLYPHS = ("✕", "—", "▢", "□", "－", "×")


def check_kx007(path: Path, root: Path, text: str) -> Iterable[Finding]:
    # 命令式/样式化写法不算手抄：只有 glyph 直接进 Content/Text 才提示
    hits = [g for g in SYS_GLYPHS if ('Content="%s"' % g) in text or ('Text="%s"' % g) in text]
    if len(hits) >= 3:
        idx = text.find('Content="%s"' % hits[0]) if ('Content="%s"' % hits[0]) in text else text.find('Text="%s"' % hits[0])
        yield _finding("KX007", path, root, text, max(idx, 0),
                       "同文件出现 glyph：%s" % " ".join(hits))


WRITEABLE_RE = re.compile(r"new\s+WriteableBitmap\s*\(")


def check_kx008(path: Path, root: Path, text: str) -> Iterable[Finding]:
    if not WRITEABLE_RE.search(text):
        return
    if "Lock()" in text or "WritePixels" in text or "AddDirtyRect" in text:
        m = WRITEABLE_RE.search(text)
        assert m is not None
        yield _finding("KX008", path, root, text, m.start(), "手写 WriteableBitmap 帧缓冲")


THEME_BUTTON_RE = re.compile(r"<(?:ui:|views:)?KxThemeSwitchButton\b([^>]*)>", re.S)


def check_kx009(path: Path, root: Path, text: str) -> Iterable[Finding]:
    for m in THEME_BUTTON_RE.finditer(text):
        blob = m.group(1)
        bad = []
        if re.search(r"\bCommand\s*=", blob):
            bad.append("Command")
        if re.search(r"\bClick\s*=", blob):
            bad.append("Click")
        if bad:
            yield _finding("KX009", path, root, text, m.start(),
                           "KxThemeSwitchButton 同时绑了 %s" % "/".join(bad))


CHECKS = {
    "KX001": check_kx001,
    "KX002": check_kx002,
    "KX003": check_kx003,
    "KX004": check_kx004,
    "KX005": check_kx005,
    "KX006": check_kx006,
    "KX007": check_kx007,
    "KX008": check_kx008,
    "KX009": check_kx009,
}


# ---------------------------------------------------------------------------
# 扫描与配置
# ---------------------------------------------------------------------------
def find_config(scan_root: Path) -> Optional[Path]:
    """从扫描根逐级向上找 .kx-ui-audit.json。

    为什么向上找：宿主通常把配置放仓库根，而扫描的是 src/ 子目录；
    只认扫描根会让"仓库根一份配置"失效，Agent 会以为豁免没生效。
    """
    current = scan_root.resolve()
    for _ in range(16):  # 防御性上限，避免异常路径死循环
        candidate = current / ".kx-ui-audit.json"
        if candidate.is_file():
            return candidate
        if current.parent == current:
            break
        current = current.parent
    return None


def load_config(scan_root: Path, explicit: Optional[str]) -> Dict[str, object]:
    cfg_path = Path(explicit) if explicit else find_config(scan_root)
    if cfg_path is None or not cfg_path.is_file():
        return {"allowRules": [], "ignore": [], "note": ""}
    try:
        data = json.loads(read_text(cfg_path))
    except Exception as exc:  # 配置坏掉要明确报错，不能静默放行
        print("[WARN] 无法解析 %s：%s（按无豁免处理）" % (cfg_path, exc), file=sys.stderr)
        return {"allowRules": [], "ignore": [], "note": ""}
    return {
        "allowRules": [str(x).upper() for x in data.get("allowRules", [])],
        "ignore": list(data.get("ignore", [])) + DEFAULT_IGNORE,
        "note": str(data.get("note", "")),
    }


def iter_source_files(root: Path, ignore: List[str]) -> Iterable[Path]:
    for p in root.rglob("*"):
        if not p.is_file():
            continue
        if p.suffix.lower() not in (".xaml", ".cs"):
            continue
        parts = {x.lower() for x in p.parts}
        if parts & SKIP_DIRS:
            continue
        r = rel(p, root)
        if any(fnmatch.fnmatch(r, pat) or fnmatch.fnmatch("/" + r, pat) for pat in ignore):
            continue
        yield p


def run_scan(scan_root: Path, cfg: Dict[str, object], as_json: bool) -> int:
    allow = set(cfg["allowRules"])  # type: ignore[arg-type]
    ignore = list(cfg["ignore"])  # type: ignore[arg-type]
    findings: List[Finding] = []

    for path in iter_source_files(scan_root, ignore):
        # 扫描目录若包含库自身，跳过库源码（库当然会写 WriteableBitmap/KxCapsuleBorder）
        try:
            path.resolve().relative_to(LIB_ROOT.resolve())
            continue
        except ValueError:
            pass
        text = read_text(path)
        for rule, fn in CHECKS.items():
            if rule in allow:
                continue
            findings.extend(fn(path, scan_root, text))

    findings.sort(key=lambda f: (str(f["file"]), int(f["line"]), str(f["rule"])))  # type: ignore[arg-type]

    if as_json:
        print(json.dumps(
            {
                "scanRoot": str(scan_root),
                "libraryVersion": _library_version(),
                "allowRules": sorted(allow),
                "findings": findings,
                "highCount": sum(1 for f in findings if f["severity"] == "high"),
                "lowCount": sum(1 for f in findings if f["severity"] == "low"),
            },
            ensure_ascii=False, indent=2))
    else:
        _print_report(scan_root, findings, allow, str(cfg.get("note", "")))

    high = [f for f in findings if f["severity"] == "high"]
    return len(high)


def _print_report(scan_root: Path, findings: List[Finding], allow: set, note: str) -> None:
    high = [f for f in findings if f["severity"] == "high"]
    low = [f for f in findings if f["severity"] == "low"]

    print("Kaleidoscope.UI 复用审计 — %s" % scan_root)
    print("库版本 %s　命中 %d 条（高置信 %d / 提示 %d）" % (_library_version(), len(findings), len(high), len(low)))
    if allow:
        print("豁免规则：%s" % ", ".join(sorted(allow)))
    if note:
        print("豁免说明：%s" % note)
    print("=" * 72)

    if not findings:
        print("PASS：未发现重复造轮子的高置信信号。")
        return

    current = None
    for f in findings:
        if f["file"] != current:
            current = f["file"]
            print("\n%s" % current)
        tag = "HIGH" if f["severity"] == "high" else "info"
        print("  [%s] %s:%s  %s — %s" % (tag, f["rule"], f["line"], f["title"], f["detail"]))
        print("         → 改用：%s" % f["fix"])

    print("\n" + "=" * 72)
    if high:
        print("有 %d 条高置信问题：请改用库内实现，或在 .kx-ui-audit.json 说明豁免理由。" % len(high))
    else:
        print("无高置信问题；上面 %d 条提示请人工判断。" % len(low))


# ---------------------------------------------------------------------------
# main
# ---------------------------------------------------------------------------
def main(argv: Optional[List[str]] = None) -> int:
    _force_utf8_console()
    parser = argparse.ArgumentParser(
        description="Kaleidoscope.UI 控件复用审计（找重复造轮子）",
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog="示例：\n  python kx_ui_audit.py src\n  python kx_ui_audit.py src --strict\n  python kx_ui_audit.py --list-controls",
    )
    parser.add_argument("path", nargs="?", help="宿主扫描目录（.xaml/.cs）")
    parser.add_argument("--strict", action="store_true", help="有高置信命中时退出码 1")
    parser.add_argument("--json", action="store_true", help="机器可读输出")
    parser.add_argument("--list-controls", action="store_true", help="列出库内全部样式键与控件类")
    parser.add_argument("--config", help="豁免配置路径（默认 <扫描根>/.kx-ui-audit.json）")
    args = parser.parse_args(argv)

    if args.list_controls:
        return print_library_controls(args.json)

    if not args.path:
        parser.print_help()
        return 2

    scan_root = Path(args.path)
    if not scan_root.exists():
        print("[ERROR] 路径不存在：%s" % scan_root, file=sys.stderr)
        return 2
    if not scan_root.is_dir():
        print("[ERROR] 需要一个目录：%s" % scan_root, file=sys.stderr)
        return 2

    cfg = load_config(scan_root, args.config)
    high = run_scan(scan_root, cfg, args.json)
    if args.strict and high:
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
