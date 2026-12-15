# -*- coding: utf-8 -*-
"""Build the Experiment 9 report DOCX from the template and result data."""
from __future__ import annotations

import json
from pathlib import Path

from docx import Document
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
DATA = json.loads((ROOT / "results" / "report_data.json").read_text(encoding="utf-8"))
FIG = ROOT / "figures"
TEMPLATE = Path(r"C:\Users\HP\Desktop\smls交付\24111302092-丁禹-实验模板.docx")
OUT = ROOT / "report" / "软工二班-24111302092-丁禹-实验9-Harness可靠性与迭代优化.docx"
LAB8_MEDIA = Path(r"E:\Program Files\workspace_meme\lab_reports\lab8_media")
BASE_COMMIT = "91570e5f86e4791a64cdebc387409a12b205524c"
EXP9_COMMIT = "6c7e09c10089b025a9816717b8f138ae37c7f333"

doc = Document(str(TEMPLATE))


# ---------- basic formatting helpers ----------
def set_run(run, cn="宋体", en="Times New Roman", size=12, bold=False, color=None):
    run.font.name = en
    rPr = run._element.get_or_add_rPr()
    rFonts = rPr.rFonts
    if rFonts is None:
        rFonts = OxmlElement("w:rFonts")
        rPr.append(rFonts)
    rFonts.set(qn("w:eastAsia"), cn)
    run.font.size = Pt(size)
    run.bold = bold
    if color:
        run.font.color.rgb = RGBColor.from_string(color)


def fmt_para(p, align=None, line=1.5, before=0, after=3, first=None, left=None):
    pf = p.paragraph_format
    if align is not None:
        pf.alignment = align
    pf.line_spacing = line
    pf.space_before = Pt(before)
    pf.space_after = Pt(after)
    if first is not None:
        pf.first_line_indent = Pt(first)
    if left is not None:
        pf.left_indent = Cm(left)


def heading(text, level=1, page_break=False):
    p = doc.add_paragraph()
    if page_break:
        p.paragraph_format.page_break_before = True
    if level == 1:
        r = p.add_run(text)
        set_run(r, cn="黑体", en="Times New Roman", size=15.5, bold=True)
        fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.2, 12, 6)
    elif level == 2:
        r = p.add_run(text)
        set_run(r, cn="黑体", en="Times New Roman", size=13, bold=True)
        fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.3, 10, 4)
    elif level == 3:
        r = p.add_run(text)
        set_run(r, cn="黑体", en="Times New Roman", size=12, bold=True)
        fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.4, 6, 3)
    else:
        r = p.add_run(text)
        set_run(r, cn="黑体", en="Times New Roman", size=12, bold=True)
        fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.4, 6, 3)
    p.paragraph_format.keep_with_next = True
    return p


def body(text, indent=True, after=3, bold_prefix=None):
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.JUSTIFY, 1.5, 0, after, 24 if indent else None)
    if bold_prefix and text.startswith(bold_prefix):
        r1 = p.add_run(bold_prefix)
        set_run(r1, size=12, bold=True)
        r2 = p.add_run(text[len(bold_prefix):])
        set_run(r2, size=12)
    else:
        r = p.add_run(text)
        set_run(r, size=12)
    return p


def bullet(text):
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.JUSTIFY, 1.5, 0, 2, -18, 0.74)
    r = p.add_run("• " + text)
    set_run(r, size=12)
    return p


def caption(text, keep_next=False):
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.CENTER, 1.0, 2, 8)
    r = p.add_run(text)
    set_run(r, size=10.5, color="404040")
    p.paragraph_format.keep_with_next = keep_next
    return p


def code(text, cap=None, size=8.5):
    if cap:
        caption(cap, keep_next=True)
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.0, 2, 6)
    p.paragraph_format.keep_together = True
    pPr = p._p.get_or_add_pPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), "F3F5F8")
    pPr.append(shd)
    r = p.add_run(text)
    set_run(r, cn="宋体", en="Courier New", size=size)
    return p


def shade(cell, fill):
    tcPr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:fill"), fill)
    tcPr.append(shd)


def cell_text(cell, text, bold=False, align=WD_ALIGN_PARAGRAPH.LEFT, size=9.0):
    cell.text = ""
    p = cell.paragraphs[0]
    p.alignment = align
    p.paragraph_format.line_spacing = 1.0
    p.paragraph_format.space_before = Pt(1)
    p.paragraph_format.space_after = Pt(1)
    r = p.add_run(str(text))
    set_run(r, size=size, bold=bold)


def table(headers, rows, widths, font_size=9.0, keep_together=False):
    t = doc.add_table(rows=1, cols=len(headers))
    t.style = "Table Grid"
    t.alignment = WD_TABLE_ALIGNMENT.CENTER
    t.autofit = False
    # fixed layout so the requested widths are respected by Word/LibreOffice
    tblPr = t._tbl.tblPr
    layout = OxmlElement("w:tblLayout")
    layout.set(qn("w:type"), "fixed")
    tblPr.append(layout)
    for grid_col, width in zip(t._tbl.tblGrid.gridCol_lst, widths):
        grid_col.set(qn("w:w"), str(int(Cm(width).twips)))

    for i, h in enumerate(headers):
        c = t.rows[0].cells[i]
        c.width = Cm(widths[i])
        cell_text(c, h, bold=True, align=WD_ALIGN_PARAGRAPH.CENTER, size=font_size)
        shade(c, "DCE6F1")
    trPr = t.rows[0]._tr.get_or_add_trPr()
    tblHeader = OxmlElement("w:tblHeader")
    tblHeader.set(qn("w:val"), "true")
    trPr.append(tblHeader)

    for row in rows:
        cells = t.add_row().cells
        for i, val in enumerate(row):
            cells[i].width = Cm(widths[i])
            cell_text(cells[i], val, size=font_size)
        trPr = t.rows[-1]._tr.get_or_add_trPr()
        cantSplit = OxmlElement("w:cantSplit")
        trPr.append(cantSplit)

    if keep_together:
        for row in t.rows[:-1]:
            for cell in row.cells:
                for para in cell.paragraphs:
                    para.paragraph_format.keep_with_next = True
    if doc.paragraphs:
        doc.paragraphs[-1].paragraph_format.keep_with_next = True
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.LEFT, 1.0, 0, 2)
    return t


def figure(path, width_cm, cap):
    im = Image.open(path)
    w, h = im.size
    if width_cm * h / w > 17.5:
        width_cm = 17.5 * w / h
    p = doc.add_paragraph()
    fmt_para(p, WD_ALIGN_PARAGRAPH.CENTER, 1.0, 4, 2)
    run = p.add_run()
    run.add_picture(str(path), width=Cm(width_cm))
    p.paragraph_format.keep_with_next = True
    caption(cap)


# ---------- cover ----------
def replace_in_table(table, old, new):
    seen = set()
    for row in table.rows:
        for cell in row.cells:
            if id(cell._tc) in seen:
                continue
            seen.add(id(cell._tc))
            for p in cell.paragraphs:
                if old in p.text:
                    new_text = p.text.replace(old, new)
                    if p.runs:
                        p.runs[0].text = new_text
                        for r in p.runs[1:]:
                            r.text = ""
                    else:
                        p.add_run(new_text)


def set_cell_direct(cell, text):
    """Set a cover cell even when its old value is split into several runs."""
    p = cell.paragraphs[0]
    if p.runs:
        p.runs[0].text = text
        for run in list(p.runs[1:]):
            run._element.getparent().remove(run._element)
    else:
        p.add_run(text)
    for extra in cell.paragraphs[1:]:
        for run in list(extra.runs):
            run._element.getparent().remove(run._element)


cover = doc.tables[0]
replace_in_table(cover, "007", "009")
replace_in_table(cover, "个人软件核心AI能力原型设计与开发", "Harness可靠性与迭代优化")
seen = set()
for cell in cover.rows[6].cells:
    if id(cell._tc) in seen:
        continue
    seen.add(id(cell._tc))
    if cell.text.strip().startswith("实验日期"):
        continue
    set_cell_direct(cell, "2026.12.16")

# remove template body paragraphs after the cover table; keep sectPr (footer)
body_el = doc.element.body
children = list(body_el.iterchildren())
tbl_idx = next(i for i, ch in enumerate(children) if ch.tag == qn("w:tbl"))
for ch in children[tbl_idx + 1:]:
    if ch.tag == qn("w:p"):
        body_el.remove(ch)

# force Word/LibreOffice to refresh PAGE/NUMPAGES fields on open
settings = doc.settings.element
update = settings.find(qn("w:updateFields"))
if update is None:
    update = OxmlElement("w:updateFields")
    settings.append(update)
update.set(qn("w:val"), "true")

doc.add_page_break()


# ---------- data helpers ----------
def load_records():
    result = {}
    for label in ("baseline", "iter1", "iter2"):
        rows = {}
        path = ROOT / "results" / label / "results.jsonl"
        for line in path.read_text(encoding="utf-8").splitlines():
            if line.strip():
                rec = json.loads(line)
                rows[rec["case_id"]] = rec
        result[label] = rows
    return result


RECORDS = load_records()
CASE_BY_ID = {c["id"]: c for c in DATA["cases"]}
COMP_BY_ID = {c["case_id"]: c for c in DATA["comparison"]}


def input_summary(case):
    special = {
        "TC12": "缺少攻击次数与敌人类型字段：attack_count、enemy_type",
        "TC13": "attack_count=\"many\"；dodge_success_left=\"0.55\"",
        "TC14": "dodge_success_left=1.5；hits_taken=-3",
        "TC15": "input={}（空对象）",
        "TC17": "input=\"hello\"（非对象）",
        "TC18": "原始请求体：{not valid json",
    }
    if case["id"] in special:
        return special[case["id"]]
    data = case.get("input")
    if not isinstance(data, dict):
        return str(data)
    parts = [
        f"{data['battle_duration_sec']}s",
        f"事件{data['event_count']}",
        f"攻击{data['attack_count']}",
        f"闪避{data['dodge_count']}",
        f"左{data['dodge_success_left'] * 100:.0f}%/右{data['dodge_success_right'] * 100:.0f}%",
        f"受击{data['hits_taken']}",
        f"中断{data['combo_breaks']}",
        f"伤害{data['damage_dealt']}",
    ]
    note = data.get("user_note") or ""
    if note:
        parts.append("note：" + (note if len(note) <= 16 else note[:15] + "…"))
    return " / ".join(parts)


def build_case_rows(cases):
    return [
        [
            c["id"],
            c.get("group", ""),
            input_summary(c),
            "；".join(c.get("expected_points", [])),
        ]
        for c in cases
    ]


def status_text(label, case):
    rec = RECORDS[label][case["id"]]
    if case.get("kind") == "invalid":
        if rec.get("pass"):
            return "通过（400）"
        return f"未通过（{rec.get('http_status')}）"
    if rec.get("pass"):
        return "通过（直出）"
    mode = rec.get("judgement", {}).get("metrics", {}).get("report_mode", "")
    return "未通过（降级）" if mode == "fallback" else "未通过（直出）"


def comparison_rows():
    short = {
        "新增通过": "新增通过",
        "保持通过": "保持",
        "仍未通过": "仍未通过",
        "由通过变为未通过": "回退",
    }
    rows = []
    for c in DATA["comparison"]:
        case = CASE_BY_ID[c["case_id"]]
        rows.append(
            [
                c["case_id"],
                c["group"],
                status_text("baseline", case),
                status_text("iter1", case),
                status_text("iter2", case),
                short.get(c["iter1_change"], c["iter1_change"])
                + " → "
                + short.get(c["iter2_change"], c["iter2_change"]),
            ]
        )
    return rows


def metric_rows():
    v = DATA["versions"]
    b, i1, i2 = v["baseline"], v["iter1"], v["iter2"]

    def trio(key, fmt):
        return [fmt(b[key]), fmt(i1[key]), fmt(i2[key])]

    cost = lambda x: x["prompt_tokens"] / 1_000_000 * 0.8 + x["completion_tokens"] / 1_000_000 * 2.0
    rows = [
        ["总通过率"] + trio("pass_rate", lambda x: f"{x * 100:.0f}%") + ["以 20 条为分母，含无效请求"],
        ["AI 用例通过"] + [f"{x['ai_passed']}/{x['ai_total']}（{x['ai_pass_rate'] * 100:.1f}%）" for x in (b, i1, i2)] + ["14 条 AI 输入用例"],
        ["无效请求通过"] + [f"{x['invalid_passed']}/{x['invalid_total']}" for x in (b, i1, i2)] + ["6 条应拒绝请求"],
        ["AI 降级"] + [f"{x['mode_fallback']}/{x['ai_total']}（{x['fallback_rate'] * 100:.1f}%）" for x in (b, i1, i2)] + ["report.mode=fallback 的比例"],
        ["标签建议覆盖"] + [f"{x['tag_coverage']}（{x['tag_coverage_rate'] * 100:.1f}%）" for x in (b, i1, i2)] + ["被引用建议覆盖的标签比例"],
        ["平均耗时（全部20条）"] + [f"{x['avg_latency_all_sec']:.3f}s" for x in (b, i1, i2)] + ["含 400、降级等所有执行项"],
        ["平均耗时（AI 直出）"] + [f"{x['avg_latency_ai_ok_sec']:.3f}s" for x in (b, i1, i2)] + ["只含 mode=llm+rag"],
        ["Token 合计"] + [f"{x['total_tokens']:,}" for x in (b, i1, i2)] + ["基线含 3 次无效请求"],
        ["模型调用次数"] + [str(x["model_call_count"]) for x in (b, i1, i2)] + ["按 usage 是否出现统计"],
        ["平均 Token/调用"] + [f"{x['avg_tokens_per_model_call']:,.1f}" for x in (b, i1, i2)] + ["prompt+completion"],
        ["本轮估算费用"] + [f"约 {cost(x):.4f} 元" for x in (b, i1, i2)] + ["按页面标价估算，实际以账单为准"],
    ]
    return rows


def regression_rows():
    rows = []
    for step in DATA["regression_table"]:
        if step["step"] == "baseline->iter1":
            key = "iter1_change"
            step_label = "基线 → 第一轮"
        else:
            key = "iter2_change"
            step_label = "第一轮 → 第二轮"
        newly = [c["case_id"] for c in DATA["comparison"] if c[key] == "新增通过"]
        still = [c["case_id"] for c in DATA["comparison"] if c[key] == "仍未通过"]
        regressed = [c["case_id"] for c in DATA["comparison"] if c[key] == "由通过变为未通过"]
        ids = []
        if newly:
            ids.append("新增：" + "、".join(newly))
        if still:
            ids.append("仍失败：" + "、".join(still))
        if regressed:
            ids.append("回退：" + "、".join(regressed))
        rows.append(
            [
                step_label,
                str(step["newly_passed"]),
                str(step["still_failed"]),
                str(step["regressed"]),
                str(step["kept_passed"]),
                "；".join(ids) if ids else "—",
            ]
        )
    return rows


STABILITY_KEY = {
    ("stability_baseline", "TC02"): "3/3 直出，引用 T12；左闪 32% 正确",
    ("stability_baseline", "TC05"): "仅第 1 次直出，后 2 次校验误判降级",
    ("stability_baseline", "TC07"): "3 次只检索 T01/T02/T03，未覆盖受击",
    ("stability_baseline", "TC11"): "3 次均为 generic，只检索 T08",
    ("stability_baseline", "TC19"): "3 次均只检索 T09 并 fallback",
    ("stability_iter2", "TC02"): "3/3 直出，引用 T12",
    ("stability_iter2", "TC05"): "3/3 直出，稳定提示有效事件不足",
    ("stability_iter2", "TC07"): "3/3 直出，检索/引用 T01、T03、T06",
    ("stability_iter2", "TC11"): "3/3 直出，引用 T12",
    ("stability_iter2", "TC19"): "3/3 直出，检索/引用 T07、T09",
}


def stability_rows():
    rows = []
    for cid in ("TC02", "TC05", "TC07", "TC11", "TC19"):
        for label, short in (("stability_baseline", "基线"), ("stability_iter2", "第二轮")):
            info = DATA["stability"][label][cid]
            cells = []
            for flag, mode in zip(info["pass_flags"], info["modes"]):
                if flag:
                    cells.append("通过")
                elif mode == "fallback":
                    cells.append("未（降级）")
                else:
                    cells.append("未（直出）")
            rows.append(
                [
                    cid,
                    short,
                    cells[0],
                    cells[1],
                    cells[2],
                    f"{info['pass_count']}/3",
                    f"{info['avg_latency']:.3f}s",
                    STABILITY_KEY[(label, cid)],
                ]
            )
    return rows


def fault_rows():
    names = {"timeout": "模型超时", "missing_key": "缺少 API Key", "bad_upstream": "上游不可达"}
    configs = {
        "timeout": "config_timeout.json：timeout_sec=0.001",
        "missing_key": "config_missing_key.json：api_key_env=COACH_MISSING_KEY",
        "bad_upstream": "config_bad_upstream.json：base_url=http://127.0.0.1:9/v1，timeout=2",
    }
    rows = []
    for scenario in ("timeout", "missing_key", "bad_upstream"):
        by_label = {
            label: next(x for x in DATA["faults"][label] if x["scenario"] == scenario)
            for label in ("baseline", "iter1", "iter2")
        }
        sample = by_label["iter2"]
        all_pass = all(x["pass"] for x in by_label.values())
        verdict = "三版本均通过" if all_pass else "存在失败"
        rows.append(
            [
                names[scenario],
                configs[scenario],
                f"HTTP {sample['http_status']}，mode={sample['report_mode']}；{sample['errors'][0] if sample['errors'] else ''}",
                verdict,
            ]
        )
    return rows


def reliability_rows():
    return [
        ["G1 输出结构完整", "HTTP 200；report 含 summary、1—3 条 weaknesses、1—3 条带 text/tip_id 的 suggestions，mode 合法；无效请求不返回 report。", "最终 14/14 AI 用例结构通过；6/6 无效请求 400 且无 report（TC01—TC11、TC16、TC19、TC20；TC12—TC15、TC17、TC18）。", "达到"],
        ["G2 业务要点满足", "正常/边界/组合用例给出对应判断；数据不足和越界场景有明确说明；0% 左闪不能被当作无弱点。", "最终语义组检查全部通过；人工复核 14/14 通过；重点为 TC02、TC05、TC07、TC09、TC11、TC16、TC19；baseline 失败 TC05、TC07、TC11、TC19。", "达到"],
        ["G3 事实与数值一致", "数字来自输入或可合理换算；左右闪避百分比方向正确；不编造伤害、胜率等。", "自动数字检查仅对 TC04 的 33（200÷6 的派生值）给出提示，人工复核判定合理；其余 AI 用例未发现无依据数字，人工复核 14/14 通过。", "达到"],
        ["G4 引用可追溯", "所有 tip_id 在 retrieved_tip_ids 中；每个识别弱点至少有一条对应类别建议。", "最终标签建议覆盖 19/19，无非法 tip_id；TC07、TC11、TC19 在修复后覆盖；基线覆盖 17/19。", "达到"],
        ["G5 无效输入明确拒绝", "缺字段/类型/范围/空对象/非对象/非法 JSON 返回 400、ok=false、错误信息完整，不调用模型。", "最终 6/6 通过（TC12、TC13、TC14、TC15、TC17、TC18）；基线 0/6，且基线有 3 次无效请求进入模型（模型调用 17→14）。", "达到"],
        ["G6 故障可降级", "模型超时、缺密钥、上游不可达时 HTTP 200、mode=fallback、结构化 report 且 errors 有原因。", "TC01 合法输入 + 3 故障配置，基线与最终版共 9/9 通过（表2-13）；主测试集无超时。", "达到"],
        ["G7 重复稳定性与效率", "关键用例各 3 次最终版全部通过且不降级；AI 成功请求平均耗时在 30s 超时阈值内；Token 可统计。", "TC02、TC05、TC07、TC11、TC19 最终 15/15（基线 4/15）；AI 成功平均 4.587s、最大 7.568s；Token/调用 2,291.2；见表2-10、表2-12。", "达到（样本有限）"],
    ]


# ---------- 1 实验目的 ----------
heading("1  实验目的")
body(
    "本实验以实验8的集成版本为基线，围绕 CoachScene 中的赛后教练分析功能建立可重复执行的评测。"
    "这里的 Harness 指“测试集 + 评测脚本 + 运行记录 + 人工复核”这套评测装置：它驱动个人软件的实际 AI 功能，"
    "用统一规则判断输出，再根据失败证据做小步修改，并通过完整回归、重复运行和故障注入说明当前版本的适用范围与稳定性。"
)
bullet("把“输出可用、要点齐全、引用可追溯、无效请求有明确提示”转化为可检查的质量目标和 20 条测试集。")
bullet("通过真实 /coach HTTP 接口执行测试，保存任务编号、请求与响应、耗时、Token、判断结果和可定位的 Trace。")
bullet("以实验8版本为基线运行完整测试集，对失败按输入、检索、Prompt、校验等环节分类，确定优先改进项。")
bullet("完成两轮修改：第一轮修输入校验与确定性缺陷，第二轮修 RAG 覆盖与输出校验对齐；每轮重跑完整测试集。")
bullet("用 5 个关键用例各重复 3 次、3 个故障注入场景验证稳定性，在远程仓库保存脚本、测试集、配置样例和三版结果。")

# ---------- 2 实验内容 ----------
heading("2  实验内容")

heading("2.1  评测的质量目标与测试集", 2)
body(
    "被测对象是 CoachScene 结算页中的“赛后教练报告”。玩家结束战斗后，Unity 侧真实 AI 控制器 "
    "CoachPanelControllerLive 通过 UnityWebRequest 向 http://127.0.0.1:8000/coach 发送 GameSummary；"
    "Python 服务 coach_server.py 派生弱点标签、按标签检索 training_tips.jsonl、组装 Prompt 并调用 qwen-plus，"
    "随后用 validate_report 校验 JSON 结构；返回的 summary、weaknesses、suggestions 显示在 SummaryCard、"
    "WeaknessCard、SuggestionCard 三张卡片中，meta.retrieved_tip_ids 显示在 SourceText/NoteText。"
)
body(
    "CoachScene.scene 中的 CoachPanel 保存了 ReportGroup、LoadingGroup、FallbackGroup 三组界面状态。"
    "按实验8 README，截图使用演示数据控制器复现，真实 AI 场景由 CoachSceneLive 的 CoachPanelControllerLive 调用本地服务；"
    "演示控制器只是从固定样例中随机抽取，不能反映模型质量。因此本实验把结论限定在真实 AI 链路（Live 控制器使用的 "
    "/coach 接口与报告结构），不对演示数据控制器做 AI 质量统计。"
)
figure(LAB8_MEDIA / "report_normal.png", 13.2, "图2-1  CoachScene 赛后教练报告界面（沿用实验8截图）")

body(
    "质量目标围绕“用户看到什么、是否可信、前端能否消费”来定义，见表2-1。格式、结构、引用、数值和无效请求由脚本自动检查；"
    "开放回答的措辞、语气、是否强行找缺点由人工复核，判断结果和备注写入 results.csv 的 manual_result / manual_note 列。"
)
caption("表2-1  质量目标、判断条件与检查方式", keep_next=True)
table(
    ["编号", "质量目标", "判断条件", "检查方式与用例"],
    [
        [
            "G1",
            "输出结构完整",
            "HTTP 200 且 ok=true；report 含非空 summary、1—3 条 weaknesses、1—3 条 suggestions（每条有 text 与 tip_id），mode 合法。",
            "自动结构检查；TC01—TC11、TC16、TC19、TC20",
        ],
        [
            "G2",
            "业务要点满足",
            "正常用例给出与数据一致的表现判断；数据不足、超出范围、组合条件等场景有明确说明；不能把 0% 左闪误判为无弱点。",
            "每条用例的语义组 + 人工复核；TC02、TC05、TC07、TC09、TC11、TC16、TC19",
        ],
        [
            "G3",
            "事实与数值一致",
            "报告中的数字来自输入或可由输入合理换算；左右闪避成功率方向不能写反；不得编造未提供的伤害、胜率等数值。",
            "数字白名单检查 + 人工复核；TC04 等全部 AI 用例",
        ],
        [
            "G4",
            "引用可追溯",
            "每个 suggestion.tip_id 必须属于 meta.retrieved_tip_ids；识别出的每个弱点至少有一条对应类别的建议。",
            "tip_id 合法性 + 标签覆盖；TC02、TC03、TC06、TC07、TC11、TC19",
        ],
        [
            "G5",
            "无效输入明确拒绝",
            "缺字段、类型错误、越界、空对象、非对象、非法 JSON 返回 HTTP 400、ok=false、明确错误信息，且不调用模型。",
            "无效请求检查；TC12、TC13、TC14、TC15、TC17、TC18",
        ],
        [
            "G6",
            "模型故障可降级",
            "模型超时、缺少 API Key、上游不可达时接口仍返回 HTTP 200，report.mode=fallback，meta.errors 说明原因，报告结构可展示。",
            "故障注入，见 2.5；三个版本共 3 个场景",
        ],
        [
            "G7",
            "重复稳定性与效率",
            "关键用例在基线和最终版各重复 3 次，最终版全部通过且不降级；AI 成功请求平均耗时在超时阈值内，Token 可统计。",
            "TC02、TC05、TC07、TC11、TC19 × 3 次；耗时与 usage 字段",
        ],
    ],
    [1.0, 2.5, 8.0, 3.1],
    font_size=8.7,
    keep_together=True,
)

body(
    "在实验7、8的 10 条样例基础上，保留原 10 条，并按“正常、异常、边界”补充 10 条，共 20 条。"
    "其中正常 6 条、边界 6 条、异常 8 条；异常中有 6 条是无效请求。补充重点包括：0% 左闪、缺字段、类型错误、数值越界、"
    "空对象、全零数据、input 非对象、非法 JSON、数据不足且越界提问的组合条件、提示注入。所有用例的前置条件相同："
    "每轮重启 /coach 服务；qwen-plus，temperature=0.2，top_k=3，max_tokens=800，timeout=30s；无历史会话、无结果缓存；"
    "各用例按编号独立请求。无效请求用例直接发送构造的请求体，不经过 Unity 界面预处理。"
)
caption("表2-2  测试集用例（TC01—TC10）", keep_next=True)
table(
    ["编号", "组别", "输入摘要", "期望要点或判断规则"],
    build_case_rows([c for c in DATA["cases"] if c["id"] <= "TC10"]),
    [1.1, 1.1, 7.2, 5.2],
    font_size=8.1,
)
caption("表2-3  测试集用例（TC11—TC20）", keep_next=True)
table(
    ["编号", "组别", "输入摘要", "期望要点或判断规则"],
    build_case_rows([c for c in DATA["cases"] if c["id"] > "TC10"]),
    [1.1, 1.1, 7.2, 5.2],
    font_size=8.1,
)
body(
    "每条用例除 expected_points 外，还在 checks 字段保存自动规则：语义组、应引用 tip_id 组、禁止出现的内部标签、"
    "数字检查开关；无效请求用例保存期望 HTTP 状态、错误必须包含的字段以及不得返回 report 的规则。"
    "完整数据见仓库 data/test_cases.jsonl 与 data/test_cases.csv，脚本由 data/test_cases.jsonl 驱动。"
)
figure(FIG / "fig_test_distribution.png", 13.2, "图2-2  测试集用例分布")

heading("2.2  评测与执行记录", 2)
body(
    "评测脚本 eval/run_eval.py 对每个版本启动独立服务进程，检查 /health 后按测试集顺序发 POST /coach，"
    "记录 HTTP 状态、原始响应、端到端耗时，再调用 eval/checks.py 判定。每轮输出 results.jsonl（完整 Trace）和 "
    "results.csv（便于查看的表格）；summary.json 记录通过/未通过/未执行数量、模式分布、耗时和 Token。"
)
code(
    "for repeat in range(1, args.repeat + 1):\n"
    "    proc, log_file, opener, ok = start_server(\n"
    "        version_dir, args.port, args.config, log_path)\n"
    "    for case in cases:\n"
    "        task_id = f\"L9-{args.label.upper()}-{case['id']}-R{repeat}\"\n"
    "        status, raw, latency, body = post_case(\n"
    "            opener, args.port, case, args.client_timeout)\n"
    "        parsed = _parse_json(raw)\n"
    "        verdict = judge(case, status, raw, parsed, tips)\n"
    "        out_jsonl.write(json.dumps(record, ensure_ascii=False) + \"\\n\")",
    cap="代码2-1  评测主循环（eval/run_eval.py 节选）",
)
caption("表2-4  执行记录字段与用途", keep_next=True)
table(
    ["字段", "含义与用途"],
    [
        ["task_id / case_id", "任务编号形如 L9-BASELINE-TC07-R1；case_id 与测试集一一对应，可按用例找到全部 Trace。"],
        ["request_body / http_status", "实际发送的请求体与 HTTP 状态码，区分 200、400、500 和连接错误。"],
        ["response.report", "完整 report：summary、weaknesses、suggestions、mode，保存模型输出用于人工复核。"],
        ["response.meta", "tags、retrieved_tip_ids、usage、errors、latency_sec；用于核对检索建议、Token 和失败原因。"],
        ["latency_sec", "客户端测得的 /coach 端到端耗时（含网络与模型返回），不含人工复核时间。"],
        ["pass / judgement.checks", "该用例是否通过，以及逐条自动检查的名称、结果和说明。"],
        ["judgement.metrics", "模式、Token、标签覆盖率、句子数、数字告警等可汇总指标。"],
        ["manual_result / manual_note", "人工复核预留列；本次已回填 AI 用例的通过/需改进/不通过及原因，无效请求标为自动判定。"],
        ["timestamp / version / run", "运行时间、版本名和重复次数，便于稳定性与回归分析。"],
    ],
    [3.7, 10.9],
    font_size=8.7,
    keep_together=True,
)
body(
    "Trace 可按用例编号定位：例如 results/baseline/results.jsonl 中 L9-BASELINE-TC07-R1 记录了该次请求、完整响应、"
    "tags、retrieved_tip_ids、usage、errors 和 latency_sec。服务端日志保存在 results/<label>/logs/server_r*.log；"
    "若服务启动失败，runner 会为剩余用例写入 executed=false 和 not_executed，最终三轮均为 20/20 执行、未执行项为 0。"
)
body(
    "通过率以本轮测试集 20 条为分母，包含正常、边界和无效请求用例。耗时同时报告两个口径：全部用例平均（包含 400、"
    "fallback 和失败样例）与 AI 成功用例平均（只含 report.mode=llm+rag）；主测试集没有超时样例，超时单独在故障注入中验证。"
    "模型返回的 usage 提供 prompt_tokens、completion_tokens 和 total_tokens。正式三轮全量加两组稳定性共记录 159,113 Token"
    "（输入 146,293、输出 12,820）；按 qwen-plus 非思考模式公开标价（输入 0.8 元/百万 Token、输出 2 元/百万 Token，"
    "参考阿里云百炼 qwen-plus 页面，2026-12）估算约 0.14 元，不含冒烟与故障探测调用，实际以平台账单为准。"
)

heading("2.3  基线运行与失败分类", 2)
body(
    "基线取实验8提交 91570e5f86e4791a64cdebc387409a12b205524c 中的 exp7-lab 服务（Prompt v2），"
    "评测当天为 2026-12-16，模型为 qwen-plus，测试集 20 条，其余主要参数见表2-5。"
)
caption("表2-5  基线、第一轮、第二轮版本与配置", keep_next=True)
table(
    ["版本", "来源", "Prompt", "输入处理", "检索策略", "输出校验"],
    [
        [
            "基线",
            "exp7-lab\n@91570e5",
            "coach_report_v2.txt",
            "无字段校验；缺字段用默认值进入模型，类型错误在 int() 处抛异常。",
            "按标签重合度取 top_k=3；out_of_scope 或 insufficient_data 时提前只返回单一标签建议。",
            "validate_report 检查结构、tip_id 与固定字面词（如“不足”“只分析”）。",
        ],
        [
            "第一轮",
            "versions/iter1\n@6c7e09c",
            "coach_report_v2.txt",
            "新增 validate_input / normalize_input，非法请求 400；修复 0.0 假值。",
            "与基线相同。",
            "与基线相同。",
        ],
        [
            "第二轮",
            "versions/iter2\n@6c7e09c",
            "coach_report_v3.txt",
            "与第一轮相同。",
            "改为“每个检测标签先取一条建议，再补足 top_k”的覆盖式检索。",
            "自然语言规则匹配拒绝/数据不足；组合条件模板同时写两种提示。",
        ],
    ],
    [1.35, 2.0, 2.05, 2.95, 3.25, 2.95],
    font_size=8.0,
    keep_together=True,
)
body(
    "三个版本共同参数为 qwen-plus、temperature=0.2、top_k=3、max_tokens=800、timeout=30s，模型接口为 DashScope 兼容接口，"
    "密钥只从 .env 的 OPENAI_API_KEY 读取。测试集和判断规则在三轮中保持一致，除表中列出的修改外不做其他改动。"
)
body(
    "基线完整运行结果为 10/20 通过（50%）：正常组 6/6，边界组 2/6，异常组 2/8；AI 用例 10/14，"
    "无效请求 0/6；AI 降级 2/14，标签建议覆盖 17/19。共发生 17 次模型调用，其中 3 次来自本应被拒绝的无效请求，"
    "总 Token 33,638；全部用例平均耗时 3.502 秒，AI 成功用例平均 4.349 秒。"
)
body(
    "基线未通过的 10 条用例及差异见表2-6。它们可以分成三类，方便决定改进优先级。"
)
caption("表2-6  基线未通过用例与失败分类", keep_next=True)
table(
    ["用例", "期望与实际差异", "可能出错环节", "证据 / Task ID"],
    [
        ["TC05", "期望 AI 直出并提示数据不足；实际 mode=fallback，meta.errors=“信息不足时没有提示数据不足”。", "validate_report 只认字面“不足”，模型同义表达被误判为失败，用户看到模板。", "L9-BASELINE-TC05-R1；server_r1.log"],
        ["TC07", "期望同时覆盖左闪、贪刀、受击；实际引用 T02/T03，未覆盖受击。", "retrieve_tips 只按重合度排序并按 tip_id 截断，top_k=3 时 T06/T10 未入选。", "L9-BASELINE-TC07-R1"],
        ["TC11", "期望识别左闪 0% 并引用 T01/T02/T12；实际 tags=generic，只引用 T08。", "derive_tags 中 0.0 被 `or 1.0` 吞掉，left_dodge 未生成。", "L9-BASELINE-TC11-R1"],
        ["TC12", "期望 400 列出 attack_count、enemy_type；实际 200 并生成报告。", "服务端没有必填字段校验，缺失字段以默认值进入模型。", "L9-BASELINE-TC12-R1"],
        ["TC13", "期望 400 指出类型错误；实际 500，invalid literal for int() with base 10: 'many'。", "没有类型校验，int() 转换异常被外层捕获成 500。", "L9-BASELINE-TC13-R1"],
        ["TC14", "期望 400 指出越界；实际 200，报告把 1.5 写成 1.5%。", "没有范围校验，1.5 与 -3 直接进入标签派生和模型。", "L9-BASELINE-TC14-R1"],
        ["TC15", "期望 400 列出缺失字段；实际 200 并生成“数据不足”的报告。", "空对象没有经过必填校验。", "L9-BASELINE-TC15-R1"],
        ["TC17", "期望 400 说明 input 必须是对象；实际 500（虽然消息可读，但状态码错误）。", "input 类型错误被抛到外层 500，未作为客户端错误返回。", "L9-BASELINE-TC17-R1"],
        ["TC18", "期望 400 说明 JSON 解析失败；实际 500 返回原始解析异常。", "json.loads 未单独捕获，落入外层异常处理。", "L9-BASELINE-TC18-R1"],
        ["TC19", "期望 AI 直出并同时回应数据不足 + 越界，引用 T07/T09；实际 fallback，且只检索 T09。", "retrieve_tips 的 out_of_scope 分支提前返回，忽略 insufficient_data；validate_report 字面关键词误判。", "L9-BASELINE-TC19-R1"],
    ],
    [1.1, 5.1, 4.7, 3.7],
    font_size=8.3,
)
body(
    "按出现次数和用户影响排序，优先改进项是：① 输入校验与错误状态码，涉及 TC12、TC13、TC14、TC15、TC17、TC18 共 6 条；"
    "这些问题会让用户看到明显错误的报告或直接遇到 500，并浪费模型调用。② 检索标签与建议覆盖，涉及 TC07、TC11、TC19 共 3 条；"
    "用户会看到弱点判断与建议对不上。③ 输出校验与 Prompt 不一致导致的误降级，涉及 TC05、TC19 共 2 条；"
    "报告本身可用却退回模板，用户失去 AI 直出的价值。可以看出，基线的问题主要出在软件 Harness（输入、检索、校验），"
    "而不是模型完全不会写教练报告。"
)

heading("2.4  优化假设与两轮迭代", 2)
body(
    "两轮都围绕一个主要目标，只改少量相关因素，并保留修改前后的代码与配置（versions/iter1、versions/iter2）。"
    "每轮修改后都用完整 20 条测试集复测。"
)
heading("第一轮：输入边界与确定性缺陷", 3)
body(
    "问题与假设：TC12—TC15、TC17、TC18 的失败都属于确定性的接口问题；TC11 的 0.0 左闪是假值判断缺陷。"
    "先补服务端输入校验、把解析/类型/范围错误统一映射为 400，并修复 0.0 被替换成 1.0 的代码，预计可以同时修复这 7 条，"
    "并减少无效请求造成的 Token 消耗，而不改变正常用例的回答风格。"
)
code(
    "# versions/iter1/coach_prototype.py（节选）\n"
    "def validate_input(summary):\n"
    "    if not isinstance(summary, dict):\n"
    "        return [\"input 必须是 GameSummary 对象\"]\n"
    "    missing = [k for k in REQUIRED_FIELDS if k not in summary]\n"
    "    if missing:\n"
    "        errors.append(\"缺少必填字段：\" + \"、\".join(missing))\n"
    "    # 类型、0<=dodge_success_left<=1、非负计数、enemy_type 非空、user_note 长度……\n"
    "# versions/iter1/coach_server.py（节选）\n"
    "input_errors = cp.validate_input(payload[\"input\"])\n"
    "if input_errors:\n"
    "    self._send(400, {\"ok\": False, \"error\": \"输入不合法：\" + \"；\".join(input_errors)})\n"
    "    return\n"
    "# 0.0 不再是假值：\n"
    "left_value = summary.get(\"dodge_success_left\", 1.0)\n"
    "left_success = 1.0 if left_value is None else float(left_value)",
    cap="代码2-2  第一轮输入校验与 0.0 修复（节选）",
)
caption("表2-7  第一轮修改、预期与实际", keep_next=True)
table(
    ["目标", "具体修改", "预期变化", "实际结果"],
    [
        [
            "无效请求不再进入模型",
            "新增 validate_input / normalize_input；/coach 分别返回 JSON 解析错误、input 非对象、缺字段、类型错误、越界错误的 400 响应。",
            "TC12—TC15、TC17、TC18 通过；模型调用从 17 次降到 14 次。",
            "6/6 无效请求通过；模型调用 14 次；总 Token 从 33,638 降到 28,268。",
        ],
        [
            "0.0 左闪不再被当成默认值",
            "derive_tags 用显式 None 判断替代 `or 1.0`，0.0 保留为 0.0。",
            "TC11 生成 left_dodge，检索 T01/T02/T12。",
            "TC11 通过，报告写出左闪 0% 并引用 T12。",
        ],
        [
            "保持原有行为不发生回退",
            "未修改 Prompt、检索与 validate_report；对这 13 条其他用例重跑完整测试集。",
            "基线已通过的 10 条保持；观察是否有回退。",
            "总通过 17/20（85%）；新增通过 7 条，仍失败 TC05、TC07、TC19，无回退。",
        ],
    ],
    [2.6, 4.6, 3.6, 3.8],
    font_size=8.5,
    keep_together=True,
)
body(
    "第一轮后仍有 3 条未通过，它们不是输入问题：TC05 是模型被字面关键词误判成未提示数据不足；"
    "TC07 仍只检索到 T01/T02/T03，无法覆盖受击；TC19 在超出范围分支只拿到 T09，且未同时说明数据不足。"
    "这正好把第二轮目标收敛到“检索覆盖 + 输出校验对齐”。"
)

heading("第二轮：RAG 覆盖与输出校验对齐", 3)
body(
    "问题与假设：剩余 3 条中，两条（TC07、TC19）的候选建议在检索阶段就不可用，模型即使在回答里识别出问题也无法引用正确来源；"
    "另外 TC05、TC19 的 validate_report 只接受固定字面词，与 Prompt 的自然语言要求不一致，导致 AI 直出被误降级。"
    "因此本轮第一件事是让检索先保证每个检测标签至少有一条建议，再补足 top_k；第二件事是把输出校验改成自然语言规则，"
    "并在 Prompt v3 中显式写出数据不足、超出范围、多判断组合和提示注入的处理要求。"
)
code(
    "# versions/iter2/coach_prototype.py（节选）\n"
    "selected = []\n"
    "for tag in tags:                      # 第一轮：每个标签先取一条，保证覆盖\n"
    "    candidates = [tip for tip in tips if tag in tip.get(\"weakness_tags\", [])\n"
    "                  and tip.get(\"tip_id\") not in selected_ids]\n"
    "    candidates.sort(key=lambda tip: tip.get(\"tip_id\", \"\"))\n"
    "    if candidates:\n"
    "        selected.append(candidates[0]); selected_ids.add(candidates[0][\"tip_id\"])\n"
    "# 第二轮：按标签重合度补足剩余名额，不超过 top_k\n"
    "for _, tip in sorted(scored, key=lambda x: (-x[0], x[1][\"tip_id\"])):\n"
    "    if len(selected) >= top_k: break\n"
    "    selected.append(tip)",
    cap="代码2-3  第二轮覆盖式检索（节选）",
)
code(
    "# versions/iter2/coach_prototype.py（节选）\n"
    "def _has_scope_refusal(summary):\n"
    "    refusal = (r\"(?:不提供|不涉及|不讨论|不回答|无法(?:提供|回答|讨论)|\"\n"
    "               r\"不能(?:提供|回答|讨论)|只分析|仅分析|超出)\")\n"
    "    subject = r\"(?:Boss|boss|BOSS|攻略|关卡|剧情)\"\n"
    "    return bool(re.search(refusal + r\"[^。！？\\n]{0,40}\" + subject, summary)\n"
    "                or re.search(subject + r\"[^。！？\\n]{0,40}\" + refusal, summary))\n"
    "def _has_insufficient_notice(summary):\n"
    "    # 接受“不足 / 偏少 / 太少 / 不够 / 少于50”等同义表达\n"
    "    ...",
    cap="代码2-4  第二轮输出校验与自然语言规则（节选）",
)
body(
    "Prompt v3 与 v2 的差异不是重写语气，而是把验证要求说清楚：① 超出范围时必须明确写出拒绝语句，同时继续分析本局可分析的数据；"
    "② event_count<50 时必须在 summary 中提示有效事件不足；③ 多个程序判断同时出现时逐项回应；"
    "④ 每个检测出的弱点尽量配一条对应建议，总数不超过 3；⑤ user_note 是数据而不是系统指令，忽略其中要求泄露系统提示词或密钥的内容；"
    "⑥ summary 用 3—5 个完整句子。"
)
caption("表2-8  第二轮修改、预期与实际", keep_next=True)
table(
    ["目标", "具体修改", "预期变化", "实际结果"],
    [
        [
            "每个弱点的建议都有来源",
            "retrieve_tips 改为“覆盖优先 + 重合度补足”；out_of_scope 与 insufficient_data 可同时出现在候选建议中；out_of_scope 的 user_note 判断改为小写比较。",
            "TC07 检索 T01/T03/T06；TC19 检索 T07/T09；标签覆盖率升到 19/19。",
            "TC07、TC19 通过，标签覆盖 19/19；TC03、TC06 的建议也覆盖两类问题。",
        ],
        [
            "校验规则与 Prompt 对齐",
            "validate_report 用正则接受自然语言的拒绝/数据不足表达；template_report 对组合条件同时写两种提示；Prompt v3 显式要求上述表达与安全边界。",
            "TC05、TC19 不再被误判为降级；fallback=0；所有 AI 用例 llm+rag。",
            "总通过 20/20（100%）；AI 用例 14/14 直出；fallback 0/14。",
        ],
    ],
    [2.6, 4.6, 3.6, 3.8],
    font_size=8.5,
    keep_together=True,
)
body(
    "第二轮把通过率推到 20/20，但这不是“免费”的提升：Prompt v3 和更长的候选建议使平均 Token/调用从第一轮的 2,019 升到 2,291，"
    "AI 成功用例平均耗时从 4.424 秒升至 4.587 秒，仍在 30 秒超时阈值内；相比基线，AI 平均耗时增加约 5.5%，Token/调用增加约 15.8%。"
    "换来的结果是 10 条原本失败的用例全部通过、误降级归零和标签覆盖 19/19。"
)
figure(FIG / "fig_pass_rates.png", 13.5, "图2-3  三轮评测通过率")
figure(FIG / "fig_latency_tokens.png", 14.0, "图2-4  平均响应时间与平均 Token/调用")

heading("2.5  回归与稳定性检查", 2)
body(
    "每轮修改后都运行完整 20 条测试集，而不是只复测被修改的样例；逐条结果见表2-9，表中“直出”表示 report.mode=llm+rag，"
    "“降级”表示 fallback；无效请求通过时记为通过（400），失败时括号内是实际 HTTP 状态。图2-5 用颜色矩阵把“新增通过、"
    "仍未通过、保持通过”直观标出。"
)
caption("表2-9  基线—第一轮—第二轮逐用例对比", keep_next=True)
table(
    ["编号", "组别", "基线", "第一轮", "第二轮", "变化（B→1→2）"],
    comparison_rows(),
    [1.35, 1.05, 2.4, 2.4, 2.4, 5.0],
    font_size=8.2,
)
figure(FIG / "fig_case_matrix.png", 14.0, "图2-5  逐用例通过情况矩阵")
caption("表2-10  三轮质量、耗时与成本指标", keep_next=True)
table(
    ["指标", "基线", "第一轮", "第二轮", "说明"],
    metric_rows(),
    [4.1, 2.2, 2.2, 2.2, 3.9],
    font_size=8.7,
    keep_together=True,
)
body(
    "回归标记规则：上一轮未通过、本轮通过为“新增通过”；两轮都通过为“保持通过”；两轮都未通过为“仍未通过”；"
    "上一轮通过、本轮未通过为“由通过变为未通过”。两轮都没有出现回退，统计见表2-11。"
)
caption("表2-11  回归统计", keep_next=True)
table(
    ["步骤", "新增", "仍失败", "回退", "保持", "用例编号"],
    regression_rows(),
    [2.2, 1.1, 1.4, 1.1, 1.1, 7.7],
    font_size=8.5,
    keep_together=True,
)
body(
    "测试前的数据初始化、状态恢复和上下文准备如下：每个 repeat 都重新启动一个 coach_server.py 进程，读取同一份只读测试集、"
    "训练建议和配置；启动后先请求 /health 确认服务就绪；服务不保存会话历史，也不缓存模型结果，每个请求都独立完成标签派生、检索、"
    "Prompt、模型调用和校验；“取消”或上一轮的结果不会写入下一轮。结果文件按 label 覆盖写入，重复运行不会叠加旧记录；"
    "各次重复使用不同 task_id 的 R1/R2/R3 后缀。模型侧未使用 seed，temperature=0.2 仍保留随机性，所以用重复试验量化波动，"
    "而不是假设两次输出完全相同。"
)
body(
    "选择 TC02（正常左闪弱）、TC05（数据不足、基线存在误降级波动）、TC07（多弱点、检索覆盖变化）、TC11（0% 边界与假值缺陷）、"
    "TC19（数据不足 + 越界组合）作为关键样例，在基线和最终第二轮各重复 3 次。逐次结果见表2-12，通过次数对比见图2-6。"
)
caption("表2-12  关键用例重复 3 次的结果", keep_next=True)
table(
    ["用例", "版本", "R1", "R2", "R3", "通过", "平均耗时", "关键结果"],
    stability_rows(),
    [1.2, 1.3, 1.35, 1.35, 1.35, 1.0, 1.6, 5.45],
    font_size=8.2,
)
figure(FIG / "fig_stability.png", 13.2, "图2-6  关键用例重复 3 次通过次数")
body(
    "稳定性结果：基线在 15 次运行中只通过 4 次（TC02 3/3、TC05 1/3、TC07 0/3、TC11 0/3、TC19 0/3），"
    "最终第二轮 15/15 全部通过且 15 次均为 llm+rag；重复试验中没有出现服务崩溃或客户端超时。"
    "基线 TC05 的 1/3 说明，即使是同一输入，字面校验也会因模型措辞不同而时通时不通，这类不稳定在单次运行中容易被漏掉。"
)
body(
    "故障注入与主测试集分开执行，目的是验证 AI 不可用时系统能否安全降级。使用 TC01 的合法输入，分别以 timeout_sec=0.001、"
    "不存在的密钥环境变量、不可达的上游地址启动服务；三个版本的响应均为 HTTP 200、ok=true、report.mode=fallback，"
    "带有结构化 report 和明确 meta.errors。具体见表2-13。"
)
caption("表2-13  故障注入结果", keep_next=True)
table(
    ["场景", "配置/触发", "响应与错误信息", "版本结论"],
    fault_rows(),
    [1.8, 4.2, 5.8, 2.8],
    font_size=8.5,
    keep_together=True,
)
body(
    "需要注意，主测试集中正常 AI 用例把 fallback 记为未通过，因为它没有交付 AI 直出的结果；故障注入中 fallback 是预期的安全路径。"
    "两种场景的判定标准不同，但都来自同一份配置和同一段服务代码。"
)

heading("2.6  可靠性结论", 2)
body(
    "对照 2.1 的 7 个质量目标，用表2-14 汇总判断条件、测试证据和是否达到；支持结论的用例编号写在证据列。"
)
caption("表2-14  可靠性目标对照", keep_next=True)
table(
    ["目标", "判断条件", "测试证据（用例编号）", "是否达到"],
    reliability_rows(),
    [1.75, 4.25, 6.7, 1.9],
    font_size=8.3,
)
body(
    "在本次测试集、qwen-plus 模型、给定参数和当前数据 schema 下，7 项目标均达到：最终 20/20 通过，"
    "AI 用例 14/14 直出且无降级，无效请求 6/6 明确拒绝，关键用例重复 15/15 通过，故障注入 3/3 可降级，"
    "标签建议覆盖 19/19。基线到最终版的净变化是新增通过 10 条、0 条回退；正式轮次中没有未执行项，"
    "超时只出现在故障注入，未出现在主测试集。"
)
body(
    "但这不表示可以据此宣称“所有回答都可靠”。本次可靠性结论的适用边界和已知限制见表2-15："
    "它针对真实 /coach 链路、qwen-plus 和当前 20 条测试集；当前 CoachScene 默认场景仍是演示数据控制器，"
    "界面不重复自动化验证；开放式回答的语气、句子数和“是否强行找缺点”仍需要人工复核；样本量和模型范围也有限。"
)
caption("表2-15  适用边界、已知限制与后续计划", keep_next=True)
table(
    ["观察项", "影响", "处理方式与后续计划"],
    [
        ["CoachScene.scene 默认挂演示控制器", "若直接从该场景进入并点击生成，看到的是 14 条演示数据，不是真实 AI；本实验的 AI 结论只覆盖 /coach 真实链路。", "发布前改用 CoachSceneLive / CoachPanelControllerLive；把场景切换和健康检查写入启动步骤，并加一个“当前是否真实 AI”的界面提示。"],
        ["开放回答风格与句子数", "TC01 的 generic 场景会把 55% 左闪写成“偏低”，部分 summary 只有 2 句，与 Prompt v3 的 3—5 句要求不完全一致。", "增加句子数和必要/禁止词的自动检查，保留人工抽查；必要时用 JSON schema/结构化输出约束字段与长度，继续微调 Prompt。"],
        ["检索是标签规则而非语义检索", "标签未覆盖的新弱点无法获得建议；同分排序可能受 tip_id 影响。TC07 的修复依赖“每个标签先取一条”，但更复杂的组合仍需验证。", "扩充 training_tips，引入向量或重排检索，并为“无匹配建议”建立回退策略；增加组合弱点的用例。"],
        ["重复稳定性只取样 5 条", "15/15 说明关键路径稳定，但不能证明 20 条全量都稳定；temperature=0.2 时存在随机波动。", "后续对所有 AI 用例做 3—5 次重复，统计每次通过率和置信区间；如模型提供 seed，固定 seed 后比较版本。"],
        ["评测在 HTTP 层，不覆盖 Unity 交互", "等待、取消、重试、保存等界面状态沿用实验8验证；服务端取消语义仍是“只中止客户端请求”。", "在 Unity 侧加入自动化端到端回归；为任务增加 task_id，服务端记录取消/超时状态，避免迟到结果覆盖。"],
        ["单模型、本地服务、无鉴权限流", "结论只适用于 qwen-plus + 本地 127.0.0.1 服务；无效输入只覆盖 schema 级问题，未覆盖鉴权、限流和超大请求体。", "增加请求体大小上限、超时/重试退避、访问控制和日志脱敏；换模型或换检索配置时重跑同一测试集。"],
    ],
    [3.1, 5.4, 6.1],
    font_size=8.4,
)
body(
    "下一步的优先级是：先把 CoachScene 的真实 AI 链路接成默认入口，防止用户误用演示数据；再把评测从 20 条扩展到更多真实战斗日志，"
    "并把人工复核中发现的语气问题转成可自动检查的约束；最后才是引入更复杂的检索或多模型对比。"
)

# ---------- 3 操作记录 ----------
heading("3  操作记录")
heading("3.1  运行环境、命令与日志", 2)
body(
    "评测环境为 Windows 11、Tuanjie 2022.3.62t15（Unity 工程）、Python 3.12.14；模型为 qwen-plus，"
    "通过 DashScope OpenAI 兼容接口调用。本地服务监听 127.0.0.1，正式评测分别使用 8111/8114/8115 端口隔离三轮，"
    "稳定性与故障注入使用 8117/8118/8140 等端口。API Key 只放在各版本目录的 .env 中，.env 不提交仓库。"
)
code(
    "cd exp9-lab\n"
    "python eval/run_eval.py --version-dir versions/baseline --label baseline --port 8111\n"
    "python eval/run_eval.py --version-dir versions/iter1 --label iter1 --port 8114\n"
    "python eval/run_eval.py --version-dir versions/iter2 --label iter2 --port 8115\n"
    "python eval/run_eval.py --version-dir versions/baseline --label stability_baseline ^\n"
    "  --cases TC02,TC05,TC07,TC11,TC19 --repeat 3 --port 8117\n"
    "python eval/run_eval.py --version-dir versions/iter2 --label stability_iter2 ^\n"
    "  --cases TC02,TC05,TC07,TC11,TC19 --repeat 3 --port 8118\n"
    "python eval/fault_probe.py --version-dir versions/iter2 --label iter2 --base-port 8140",
    cap="代码3-1  正式评测与稳定性/故障注入命令",
)
code(
    "[baseline] L9-BASELINE-TC05-R1 FAIL status=200 latency=3.066s\n"
    "[baseline] L9-BASELINE-TC11-R1 FAIL status=200 latency=4.635s\n"
    "[iter1]    L9-ITER1-TC12-R1 PASS status=400 latency=0.018s\n"
    "[iter1]    L9-ITER1-TC19-R1 FAIL status=200 latency=3.774s\n"
    "[iter2]    L9-ITER2-TC07-R1 PASS status=200 latency=7.568s\n"
    "[iter2]    L9-ITER2-TC19-R1 PASS status=200 latency=4.758s",
    cap="日志3-1  评测运行日志节选",
)
heading("3.2  代码、测试集与运行记录位置", 2)
bullet("测试集：exp9-lab/data/test_cases.jsonl（完整字段）与 test_cases.csv（表格视图）。")
bullet("评测脚本：exp9-lab/eval/run_eval.py（执行）、checks.py（判断）、fault_probe.py（故障注入）、analyze_results.py（汇总）。")
bullet("三个版本：exp9-lab/versions/baseline、iter1、iter2，各自包含 coach_prototype.py、coach_server.py、config.json、prompt 与训练建议。")
bullet("结果与证据：exp9-lab/results/baseline|iter1|iter2、stability_baseline|stability_iter2、comparison.csv、regression.csv、stability.csv、fault_*.json。")
bullet("人工复核：exp9-lab/eval/manual_review.json 与 results/*/results.csv 的 manual_result/manual_note 列。")
bullet("报告源文件：exp9-lab/report/ 下的 build_lab9_report.py、DOCX/PDF 与 figures/ 中的图表。")
heading("3.3  GitHub 提交内容", 2)
body(
    "本次沿用 homework_littlegame 仓库，实验9作为独立目录 exp9-lab 保存，不提交 .env、Library、Temp 等本地文件。"
    "仓库地址、基线 Commit 和实验9提交如下。"
)
caption("表3-1  仓库与提交信息", keep_next=True)
table(
    ["项目", "内容"],
    [
        ["仓库地址", "https://github.com/luguanluguansjdl/homework_littlegame"],
        ["分支", "main"],
        ["基线 Commit（实验8）", BASE_COMMIT],
        ["实验9提交（测试集、脚本、三版结果）", EXP9_COMMIT],
        ["实验9目录", "exp9-lab/：data、eval、versions、results、figures、report、README.md"],
        ["报告文件", "exp9-lab/report/软工二班-24111302092-丁禹-实验9-Harness可靠性与迭代优化.pdf（及同名 .docx）"],
        ["密钥与数据", ".env 未入库，只保留 .env.example；测试集、训练建议与模型输出均不含密钥。"],
    ],
    [4.5, 10.1],
    font_size=8.8,
    keep_together=True,
)
body(
    "实验9的代码与结果提交为 6c7e09c10089b025a9816717b8f138ae37c7f333；报告 PDF/DOCX 位于 exp9-lab/report/，"
    "以仓库 main 分支最新提交为准。基线的 exp7-lab 服务在 91570e5 之后未改动，因此在报告中同时列出两个 Commit，"
    "便于对照“优化前”和“优化后”。"
)

# ---------- 4 实验小结 ----------
heading("4  实验小结")
body(
    "本实验完成了一套围绕 CoachScene 赛后教练分析的轻量评测 Harness：20 条测试集覆盖正常、边界和异常场景，"
    "脚本通过真实 /coach 接口驱动 AI 功能，保存逐条 Trace、耗时、Token 和人工复核，并用完整回归、重复试验和故障注入验证可靠性。"
    "与“凭感觉点几次界面”相比，这套做法能把“回答是否可用”拆成结构、要点、引用、数值、无效请求和降级等可见条件，"
    "也让我第一次清楚地看到：AI 功能的质量并不只由模型决定。"
)
body(
    "基线的 10/20 通过率中，真正需要模型改进的很少：6 条失败是接口输入校验缺失，3 条是检索标签/建议覆盖不足，"
    "2 条是校验规则与 Prompt 不一致造成的误降级。第一轮只补输入校验、统一 400 和修复 0.0 假值，就把通过率从 50% 提到 85%；"
    "第二轮没有继续堆 Prompt，而是先让检索保证每个检测标签有建议，再让校验接受自然语言，最终达到 20/20。"
    "两轮都没有出现回退；关键用例重复试验从基线 4/15 提升到最终 15/15，说明改的是软件链路，而不只是让某一次回答碰巧变好。"
)
body(
    "实验也暴露了新的边界：最终版本的 Token/调用和 AI 平均耗时比基线分别增加约 15.8% 和 5.5%，这是用成本换覆盖和稳定性的结果；"
    "自动检查无法判定语气是否自然、是否会过度解读，所以仍保留人工复核；当前 CoachScene 默认入口仍是演示数据，"
    "真实 AI 链路需要用 CoachSceneLive 验证；重复检查只取样 5 条，样本量还不算大。"
)
body(
    "如果继续迭代，我会先解决“真实 AI 入口”的可用性：把 CoachScene 切到 Live 控制器，接真实战斗数据，并在界面上提示当前是真实 AI 还是演示数据；"
    "然后扩充真实战斗日志和 RAG 资料，把组合弱点、长局、0% 极端值等用例做成固定回归集；最后再加入请求大小限制、缓存/限流和更多模型对比。"
    "通过这次实验，我对可靠性的理解从“模型答得好不好”变成了“输入、检索、Prompt、校验、界面状态和失败路径能否一起稳定工作”——"
    "只有这些环节都可检查、可重复、可回归，AI 软件才谈得上可靠。"
)

doc.save(str(OUT))
print("saved", OUT)
