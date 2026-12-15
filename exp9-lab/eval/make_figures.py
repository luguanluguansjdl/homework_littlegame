#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Create the report figures with Pillow (no matplotlib dependency)."""
from __future__ import annotations

import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
DATA = json.loads((ROOT / "results" / "report_data.json").read_text(encoding="utf-8"))
FIG_DIR = ROOT / "figures"
FIG_DIR.mkdir(exist_ok=True)

FONT = "C:/Windows/Fonts/msyh.ttc"
FONT_BOLD = "C:/Windows/Fonts/msyhbd.ttc"


def font(size, bold=False):
    return ImageFont.truetype(FONT_BOLD if bold else FONT, size)


def text_center(draw, xy, text, fnt, fill):
    box = draw.textbbox((0, 0), text, font=fnt)
    w = box[2] - box[0]
    h = box[3] - box[1]
    draw.text((xy[0] - w / 2, xy[1] - h / 2 - box[1]), text, font=fnt, fill=fill)


def base_canvas(w=1600, h=900, title=""):
    img = Image.new("RGB", (w, h), "white")
    d = ImageDraw.Draw(img)
    if title:
        d.text((70, 45), title, font=font(44, True), fill=(31, 45, 61))
    return img, d


def save(img, name):
    path = FIG_DIR / name
    img.save(path, quality=95)
    print("wrote", path)


def test_distribution():
    groups = [("正常", 6, (59, 110, 168)), ("边界", 6, (214, 179, 106)), ("异常", 8, (160, 70, 70))]
    img, d = base_canvas(1400, 720, "测试集用例分布（共 20 条）")
    left, right = 330, 1290
    top, bottom = 190, 590
    maxv = 8
    for i, (label, value, color) in enumerate(groups):
        y = top + i * 140
        d.text((160, y + 2), label, font=font(34, True), fill=(40, 50, 60))
        d.rectangle([left, y, right, y + 66], fill=(235, 239, 244))
        w = int((right - left) * value / maxv)
        d.rectangle([left, y, left + w, y + 66], fill=color)
        d.text((left + w + 24, y + 8), f"{value} 条", font=font(32, True), fill=(40, 50, 60))
    d.text(
        (160, 640),
        "异常 8 条 = 越界提问 1 + 提示注入 1 + 无效请求 6；边界含数据不足与组合条件。",
        font=font(25),
        fill=(95, 105, 115),
    )
    save(img, "fig_test_distribution.png")


def pass_rates():
    versions = DATA["versions"]
    labels = ["baseline", "iter1", "iter2"]
    shown = ["基线", "第一轮", "第二轮"]
    series = [
        ("总通过率", "pass_rate", (59, 110, 168)),
        ("AI 用例通过率", "ai_pass_rate", (78, 154, 106)),
        ("无效请求通过率", "invalid_pass_rate", (214, 179, 106)),
    ]
    img, d = base_canvas(1500, 860, "三轮评测通过率")
    left, right = 130, 1420
    top, bottom = 170, 690
    for k in range(6):
        y = bottom - (bottom - top) * k / 5
        d.line([left, y, right, y], fill=(226, 231, 238), width=2)
        d.text((55, y - 20), f"{k * 20}%", font=font(24), fill=(110, 120, 130))
    group_w = (right - left) / 3
    bar_w = 70
    for gi, label in enumerate(labels):
        gx = left + gi * group_w
        for si, (name, key, color) in enumerate(series):
            value = versions[label][key] * 100
            x = gx + 30 + si * (bar_w + 16)
            y = bottom - (bottom - top) * value / 100
            d.rectangle([x, y, x + bar_w, bottom], fill=color)
            text_center(d, (x + bar_w / 2, y - 24), f"{value:.0f}%", font(23, True), (40, 50, 60))
        text_center(d, (gx + group_w / 2 - 10, bottom + 38), shown[gi], font(30, True), (40, 50, 60))
    # legend
    lx = 300
    for name, _, color in series:
        d.rectangle([lx, 795, lx + 28, 823], fill=color)
        d.text((lx + 38, 790), name, font=font(24), fill=(60, 70, 80))
        lx += 420
    save(img, "fig_pass_rates.png")


def case_matrix():
    comparison = DATA["comparison"]
    img, d = base_canvas(1550, 1160, "逐用例通过情况（基线 → 第一轮 → 第二轮）")
    x_id, x_name, x_group = 70, 175, 730
    col_x = [820, 1060, 1300]
    headers = ["基线", "第一轮", "第二轮"]
    y0 = 140
    row_h = 46
    d.text((x_id, y0 - 44), "编号", font=font(25, True), fill=(45, 55, 65))
    d.text((x_name, y0 - 44), "用例", font=font(25, True), fill=(45, 55, 65))
    d.text((x_group, y0 - 44), "类别", font=font(25, True), fill=(45, 55, 65))
    for i, h in enumerate(headers):
        text_center(d, (col_x[i] + 90, y0 - 30), h, font(27, True), (45, 55, 65))
    for idx, row in enumerate(comparison):
        y = y0 + idx * row_h
        if idx % 2 == 0:
            d.rectangle([60, y - 4, 1490, y + row_h - 4], fill=(247, 249, 252))
        d.text((x_id, y), row["case_id"], font=font(23), fill=(40, 50, 60))
        name = row["name"]
        if len(name) > 16:
            name = name[:15] + "…"
        d.text((x_name, y), name, font=font(21), fill=(40, 50, 60))
        group_color = {"正常": (59, 110, 168), "边界": (170, 140, 60), "异常": (160, 70, 70)}.get(
            row["group"], (80, 80, 80)
        )
        d.text((x_group, y), row["group"], font=font(22), fill=group_color)
        for i, key in enumerate(("baseline_pass", "iter1_pass", "iter2_pass")):
            ok = row[key]
            cx = col_x[i]
            fill = (219, 239, 226) if ok else (247, 220, 220)
            text_color = (47, 110, 71) if ok else (160, 50, 50)
            d.rounded_rectangle([cx, y - 2, cx + 180, y + 32], radius=6, fill=fill)
            text_center(d, (cx + 90, y + 15), "通过" if ok else "未通过", font(21, True), text_color)
    save(img, "fig_case_matrix.png")


def latency_tokens():
    versions = DATA["versions"]
    labels = ["baseline", "iter1", "iter2"]
    shown = ["基线", "第一轮", "第二轮"]
    img, d = base_canvas(1600, 860, "平均响应时间与 Token 用量")

    # Left panel: latency
    d.text((90, 120), "平均响应时间（秒）", font=font(28, True), fill=(45, 55, 65))
    left, right, top, bottom = 110, 760, 200, 660
    maxv = 5.0
    for k in range(0, 6):
        y = bottom - (bottom - top) * k / 5
        d.line([left, y, right, y], fill=(226, 231, 238), width=2)
        d.text((55, y - 18), f"{k}", font=font(20), fill=(110, 120, 130))
    gw = (right - left) / 3
    series = [
        ("全部用例", "avg_latency_all_sec", (59, 110, 168)),
        ("AI 成功用例", "avg_latency_ai_ok_sec", (78, 154, 106)),
    ]
    for gi, label in enumerate(labels):
        gx = left + gi * gw
        for si, (name, key, color) in enumerate(series):
            v = versions[label][key]
            x = gx + 34 + si * 88
            y = bottom - (bottom - top) * v / maxv
            d.rectangle([x, y, x + 68, bottom], fill=color)
            text_center(d, (x + 34, y - 20), f"{v:.2f}", font(19, True), (40, 50, 60))
        text_center(d, (gx + gw / 2 - 10, bottom + 32), shown[gi], font(23, True), (40, 50, 60))
    lx = 180
    for name, _, color in series:
        d.rectangle([lx, 760, lx + 22, 784], fill=color)
        d.text((lx + 30, 756), name, font=font(20), fill=(60, 70, 80))
        lx += 240

    # Right panel: tokens per model call
    d.text((930, 120), "平均 Token / 模型调用", font=font(28, True), fill=(45, 55, 65))
    left2, right2 = 950, 1510
    maxv2 = 2500
    for k in range(0, 6):
        y = bottom - (bottom - top) * k / 5
        d.line([left2, y, right2, y], fill=(226, 231, 238), width=2)
        d.text((884, y - 18), f"{k * 500}", font=font(20), fill=(110, 120, 130))
    for gi, label in enumerate(labels):
        gx = left2 + gi * (right2 - left2) / 3
        v = versions[label]["avg_tokens_per_model_call"]
        x = gx + 40
        y = bottom - (bottom - top) * v / maxv2
        d.rectangle([x, y, x + 80, bottom], fill=(214, 179, 106))
        text_center(d, (x + 40, y - 20), f"{v:.0f}", font(19, True), (40, 50, 60))
        text_center(d, (gx + 80, bottom + 32), shown[gi], font(23, True), (40, 50, 60))
    save(img, "fig_latency_tokens.png")


def stability():
    summary = DATA["stability"]
    case_ids = ["TC02", "TC05", "TC07", "TC11", "TC19"]
    names = {
        "TC02": "TC02 左闪弱",
        "TC05": "TC05 数据不足",
        "TC07": "TC07 多弱点",
        "TC11": "TC11 左闪 0%",
        "TC19": "TC19 组合条件",
    }
    img, d = base_canvas(1500, 760, "关键用例重复 3 次通过次数")
    left, right, top, bottom = 110, 1420, 190, 610
    for k in range(4):
        y = bottom - (bottom - top) * k / 3
        d.line([left, y, right, y], fill=(226, 231, 238), width=2)
        d.text((65, y - 18), str(k), font=font(22), fill=(110, 120, 130))
    gw = (right - left) / len(case_ids)
    colors = {"stability_baseline": (170, 90, 90), "stability_iter2": (78, 154, 106)}
    labels = {"stability_baseline": "基线", "stability_iter2": "第二轮"}
    for gi, cid in enumerate(case_ids):
        gx = left + gi * gw
        for si, version in enumerate(("stability_baseline", "stability_iter2")):
            v = summary[version][cid]["pass_count"]
            x = gx + 45 + si * 95
            y = bottom - (bottom - top) * v / 3
            d.rectangle([x, y, x + 75, bottom], fill=colors[version])
            text_center(d, (x + 37, y - 20), f"{v}/3", font(20, True), (40, 50, 60))
        text_center(d, (gx + gw / 2 - 5, bottom + 34), names[cid], font(22, True), (40, 50, 60))
    lx = 260
    for version in ("stability_baseline", "stability_iter2"):
        d.rectangle([lx, 670, lx + 24, 696], fill=colors[version])
        d.text((lx + 32, 665), labels[version], font=font(22), fill=(60, 70, 80))
        lx += 240
    save(img, "fig_stability.png")


if __name__ == "__main__":
    test_distribution()
    pass_rates()
    case_matrix()
    latency_tokens()
    stability()
