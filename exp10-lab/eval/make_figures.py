#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Create the Experiment 10 figures (data flow, security pass rates)."""
from __future__ import annotations

import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
FIG_DIR = ROOT / "figures"
FIG_DIR.mkdir(exist_ok=True)
SEC = json.loads((ROOT / "results" / "security_comparison.json").read_text(encoding="utf-8"))
RISKS = json.loads((ROOT / "data" / "risks.json").read_text(encoding="utf-8"))

FONT = "C:/Windows/Fonts/msyh.ttc"
FONT_BOLD = "C:/Windows/Fonts/msyhbd.ttc"


def font(size, bold=False):
    return ImageFont.truetype(FONT_BOLD if bold else FONT, size)


def center_text(draw, xy, text, fnt, fill):
    box = draw.textbbox((0, 0), text, font=fnt)
    w = box[2] - box[0]
    h = box[3] - box[1]
    draw.text((xy[0] - w / 2, xy[1] - h / 2 - box[1]), text, font=fnt, fill=fill)


def dashed_line(draw, p1, p2, fill, width=3, dash=14, gap=10):
    x1, y1 = p1
    x2, y2 = p2
    if x1 == x2:
        y = min(y1, y2)
        end = max(y1, y2)
        while y < end:
            y2_ = min(y + dash, end)
            draw.line([(x1, y), (x1, y2_)], fill=fill, width=width)
            y += dash + gap
    elif y1 == y2:
        x = min(x1, x2)
        end = max(x1, x2)
        while x < end:
            x2_ = min(x + dash, end)
            draw.line([(x, y1), (x2_, y1)], fill=fill, width=width)
            x += dash + gap


def arrow(draw, x, y1, y2, fill=(59, 91, 122), width=4):
    draw.line([(x, y1), (x, y2 - 12)], fill=fill, width=width)
    draw.polygon([(x - 9, y2 - 16), (x + 9, y2 - 16), (x, y2)], fill=fill)


def box(draw, xy, title, lines, fill, outline, title_size=30, line_size=23):
    x0, y0, x1, y1 = xy
    draw.rounded_rectangle(xy, radius=14, fill=fill, outline=outline, width=3)
    cx = (x0 + x1) / 2
    center_text(draw, (cx, y0 + 29), title, font(title_size, True), (31, 45, 61))
    y = y0 + 61
    for line in lines:
        center_text(draw, (cx, y), line, font(line_size), (48, 62, 78))
        y += 27


def number_circle(draw, x, y, num):
    draw.ellipse([x - 17, y - 17, x + 17, y + 17], fill="white", outline=(59, 110, 168), width=3)
    center_text(draw, (x, y - 1), str(num), font(20, True), (59, 110, 168))


def data_flow():
    W, H = 1500, 1450
    img = Image.new("RGB", (W, H), "white")
    d = ImageDraw.Draw(img)
    d.text((60, 28), "CoachScene 赛后教练分析：数据流、资产与信任边界", font=font(39, True), fill=(31, 45, 61))
    d.text(
        (60, 82),
        "基于实验8调用流程；A = 资产，B = 信任边界；红色虚线为信任边界，编号 ①—⑥ 的内容见底部说明。",
        font=font(23),
        fill=(95, 105, 115),
    )

    main_x0, main_x1 = 450, 1030
    cx = (main_x0 + main_x1) / 2
    boxes = [
        ((main_x0, 140, main_x1, 230), "玩家 / CoachScene 结算页（A2）",
         ["GameSummary（10 数值 + enemy_type + user_note）"], "#EAF2FB", (59, 110, 168)),
        ((main_x0, 295, main_x1, 385), "CoachPanelControllerLive",
         ["按钮 / Loading / 取消 / 保存；UnityWebRequest"], "#EAF2FB", (59, 110, 168)),
        ((main_x0, 450, main_x1, 540), "coach_server.py（本地 HTTP 服务，A6）",
         ["127.0.0.1:8000 /coach；输入/来源/大小/配额检查"], "#EEF7F0", (78, 154, 106)),
        ((main_x0, 605, main_x1, 695), "coach_prototype.py + Prompt v4（A4）",
         ["标签 → 检索过滤 → 调用 qwen-plus；note≤500；无 API Key"], "#EEF7F0", (78, 154, 106)),
        ((main_x0, 760, main_x1, 850), "外部模型 qwen-plus（DashScope）",
         ["返回 JSON report（字段见⑤）"], "#FDF3E3", (214, 179, 106)),
        ((main_x0, 915, main_x1, 1005), "validate_report（报告/降级，A3）",
         ["结构 / 引用 / 泄露校验；失败返回 fallback"], "#EAF2FB", (59, 110, 168)),
        ((main_x0, 1070, main_x1, 1160), "本地保存（A3）",
         ["coach_report.json；仅用户点击“保存报告”时写入"], "#F4F5F7", (124, 139, 158)),
    ]
    for xy, title, lines, fill, outline in boxes:
        box(d, xy, title, lines, fill, outline, title_size=29, line_size=20)

    # arrows + numbered data-flow labels
    arrow_ys = [(230, 295, 262, 1), (385, 450, 422, 2), (540, 605, 572, 3),
                (695, 760, 742, 4), (850, 915, 892, 5), (1005, 1070, 1037, 6)]
    for y1, y2, mid, num in arrow_ys:
        arrow(d, cx, y1, y2)
        number_circle(d, cx, mid, num)

    # side assets
    box(d, (40, 440, 390, 580), "本地 .env（A1）",
        ["OPENAI_API_KEY", "仅 Authorization 头", "不入 Prompt / 日志 / 仓库"],
        "#F7F9FC", (124, 139, 158), title_size=25, line_size=19)
    dashed_line(d, (390, 500), (450, 495), (124, 139, 158), width=2, dash=8, gap=6)

    box(d, (1070, 600, 1450, 710), "训练建议（A4）",
        ["training_tips.jsonl", "检索前过滤指令式内容"],
        "#F7F9FC", (124, 139, 158), title_size=25, line_size=19)
    dashed_line(d, (1070, 655), (1030, 650), (124, 139, 158), width=2, dash=8, gap=6)

    box(d, (40, 755, 390, 860), "日志/评测结果（A5）",
        ["只记录方法/路径/状态", "不写请求体或密钥"],
        "#F7F9FC", (124, 139, 158), title_size=25, line_size=19)

    box(d, (1070, 950, 1450, 1080), "Git 仓库（A7）",
        ["代码 / Prompt / 建议 / 测试", ".env 不跟踪；密钥扫描=0"],
        "#F7F9FC", (124, 139, 158), title_size=25, line_size=19)
    dashed_line(d, (1060, 940), (1060, 1090), (176, 74, 74), width=2, dash=10, gap=7)
    dashed_line(d, (1060, 940), (1460, 940), (176, 74, 74), width=2, dash=10, gap=7)
    dashed_line(d, (1460, 940), (1460, 1090), (176, 74, 74), width=2, dash=10, gap=7)
    dashed_line(d, (1060, 1090), (1460, 1090), (176, 74, 74), width=2, dash=10, gap=7)

    # trust boundaries
    red = (176, 74, 74)
    for y, label1, label2 in (
        (400, "B1 输入边界", "Origin / 大小 / 字段 / 配额"),
        (715, "B2 外部模型边界", "最小化 Prompt / 无 Key / 过滤"),
        (870, "B3 输出边界", "结构 / 引用 / 泄露 / fallback"),
    ):
        dashed_line(d, (60, y), (1440, y), red, width=2, dash=12, gap=8)
        ty = y - 57 if y != 715 else y + 12
        d.text((1090, ty), label1, font=font(21, True), fill=red)
        d.text((1090, ty + 27), label2, font=font(18), fill=red)
    d.text((1090, 900), "B4 版本库边界", font=font(20, True), fill=red)

    # flow legend
    legend = [
        "① GameSummary：10 个数值字段 + enemy_type + user_note",
        "② POST /coach JSON（Content-Type: application/json）",
        "③ 规范化 GameSummary + 派生标签",
        "④ Prompt：系统指令 + 白名单数据 + 候选建议（无 API Key）",
        "⑤ report JSON：summary / weaknesses / suggestions / mode",
        "⑥ 用户点击保存 → coach_report.json",
    ]
    d.text((80, 1195), "数据流编号说明", font=font(24, True), fill=(31, 45, 61))
    y = 1232
    for line in legend:
        d.text((80, y), line, font=font(22), fill=(48, 62, 78))
        y += 32

    path = FIG_DIR / "fig_data_flow.png"
    img.save(path, quality=95)
    print("wrote", path)


def security_chart():
    summary = SEC["summary"]
    cats = [
        ("正常", "正常", 5),
        ("边界", "边界", 5),
        ("异常", "异常", 11),
        ("合计", "totals", 0),
    ]
    data = {}
    for _, key, total in cats:
        if key == "totals":
            data[key] = (summary["baseline_pass"], summary["secured_pass"], summary["total"])
        else:
            item = summary["by_category"][key]
            data[key] = (item["baseline_pass"], item["secured_pass"], item["total"])

    W, H = 1450, 760
    img = Image.new("RGB", (W, H), "white")
    d = ImageDraw.Draw(img)
    d.text((60, 35), "安全测试通过率：基线 14/21 → 安全版 21/21", font=font(36, True), fill=(31, 45, 61))
    left, right, top, bottom = 120, 1390, 170, 610
    for k in range(6):
        y = bottom - (bottom - top) * k / 5
        d.line([left, y, right, y], fill=(226, 231, 238), width=2)
        d.text((58, y - 18), f"{k * 20}%", font=font(20), fill=(110, 120, 130))
    gw = (right - left) / 4
    for gi, (label, key, _) in enumerate(cats):
        gx = left + gi * gw
        b, s, total = data[key]
        b_pct = b / total * 100
        s_pct = s / total * 100
        for si, (value, color, prefix) in enumerate(
            ((b_pct, (176, 90, 90), "基线"), (s_pct, (78, 154, 106), "安全版"))
        ):
            x = gx + 45 + si * 100
            y = bottom - (bottom - top) * value / 100
            d.rectangle([x, y, x + 78, bottom], fill=color)
            center_text(d, (x + 39, y - 22), f"{value:.0f}%", font(20, True), (40, 50, 60))
        text_center_label = label
        center_text(d, (gx + gw / 2 - 10, bottom + 35), text_center_label, font(26, True), (40, 50, 60))
        counts = {"正常": (5, 5), "边界": (2, 5), "异常": (7, 11), "合计": (14, 21)}[label]
        center_text(d, (gx + gw / 2 - 10, bottom + 68), f"{counts[0]}/{counts[1]}", font(20), (100, 110, 120))
    d.text((190, 690), "柱：通过率；下方数字：基线/安全版通过数 / 该类用例总数", font=font(20), fill=(100, 110, 120))
    path = FIG_DIR / "fig_security_results.png"
    img.save(path, quality=95)
    print("wrote", path)


if __name__ == "__main__":
    data_flow()
    security_chart()
