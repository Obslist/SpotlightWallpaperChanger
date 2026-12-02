# -*- coding: utf-8 -*-
"""生成 Spotlight Wallpaper Changer 的应用图标。

- 大尺寸：深蓝底 + 聚光光束 + 白色"壁纸画面"（山峦 + 太阳）
- 小尺寸(16/24)：去掉光束，只留画面，保证高辨识度
- 输出：icon-1024.png / icon-256.png / app.ico（多尺寸，PNG 压缩条目）
"""
import io
import os
import struct
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Assets")
os.makedirs(OUT_DIR, exist_ok=True)

MASTER = 1024
SS = 3
S = MASTER * SS


def lerp(c1, c2, t):
    return tuple(int(round(c1[i] + (c2[i] - c1[i]) * t)) for i in range(3))


def vertical_gradient(w, h, top, bottom):
    col = np.zeros((h, 1, 3), dtype=np.uint8)
    for y in range(h):
        t = y / max(1, h - 1)
        col[y, 0] = lerp(top, bottom, t)
    return Image.fromarray(np.repeat(col, w, axis=1), "RGB")


def rounded_mask(w, h, radius):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, w - 1, h - 1], radius=radius, fill=255)
    return m


def radial_glow(size, center, radius, color, max_alpha):
    layer = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(layer)
    steps = 56
    for i in range(steps, 0, -1):
        r = radius * i / steps
        a = int(max_alpha * (1 - i / steps) ** 1.8)
        d.ellipse([center[0] - r, center[1] - r, center[0] + r, center[1] + r], fill=a)
    glow = Image.new("RGBA", (size, size), color + (0,))
    glow.putalpha(layer.filter(ImageFilter.GaussianBlur(radius * 0.05)))
    return glow


def build(with_beam: bool) -> Image.Image:
    canvas = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # 背景
    canvas.paste(vertical_gradient(S, S, (29, 84, 148), (9, 28, 54)).convert("RGBA"), (0, 0))
    # 顶部光晕
    canvas.alpha_composite(radial_glow(S, (int(S * 0.5), int(S * 0.02)), int(S * 0.60),
                                       (120, 185, 255), 110 if with_beam else 70))

    # 光束
    if with_beam:
        d = ImageDraw.Draw(canvas, "RGBA")
        apex = (S * 0.5, S * 0.055)
        end = S * 0.575
        d.polygon([apex, (S * 0.2525, end), (S * 0.7475, end)], fill=(150, 200, 255, 30))
        d.polygon([apex, (S * 0.3780, end), (S * 0.6220, end)], fill=(205, 232, 255, 34))

    # 画面几何
    if with_beam:
        fx0, fy0, fx1, fy1 = int(S * 0.175), int(S * 0.545), int(S * 0.825), int(S * 0.905)
    else:
        fx0, fy0, fx1, fy1 = int(S * 0.125), int(S * 0.285), int(S * 0.875), int(S * 0.715)
    fw, fh = fx1 - fx0, fy1 - fy0
    radius = int(S * 0.030)

    # 投影
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle(
        [fx0 + int(S * 0.012), fy0 + int(S * 0.022), fx1 + int(S * 0.012), fy1 + int(S * 0.022)],
        radius=radius, fill=(0, 10, 26, 130))
    canvas.alpha_composite(sh.filter(ImageFilter.GaussianBlur(S * 0.015)))

    # 画面 + 内容
    frame = vertical_gradient(fw, fh, (255, 255, 255), (206, 225, 246)).convert("RGBA")
    content = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
    cd = ImageDraw.Draw(content)

    sun_c = (int(fw * 0.745), int(fh * 0.315))
    sun_r = int(fh * 0.150)
    cd.ellipse([sun_c[0] - sun_r, sun_c[1] - sun_r, sun_c[0] + sun_r, sun_c[1] + sun_r],
               fill=(255, 190, 66, 255))

    deep = (24, 71, 124, 255)
    mid = (44, 104, 170, 255)
    cd.polygon([(-int(fw * 0.02), fh), (int(fw * 0.31), int(fh * 0.40)),
                (int(fw * 0.53), int(fh * 0.88)), (int(fw * 0.67), int(fh * 0.60)),
                (int(fw * 0.88), int(fh * 0.94)), (int(fw * 1.02), fh)], fill=deep)
    cd.polygon([(int(fw * 0.18), fh), (int(fw * 0.075), int(fh * 0.70)),
                (int(fw * 0.32), fh)], fill=mid)

    layer = Image.alpha_composite(frame, content)
    clipped = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
    clipped.paste(layer, (0, 0), rounded_mask(fw, fh, radius))
    canvas.paste(clipped, (fx0, fy0), clipped)

    # 受光高光
    hm = Image.new("L", (S, S), 0)
    ImageDraw.Draw(hm).rounded_rectangle(
        [fx0, fy0, fx1, fy0 + int(fh * 0.34)], radius=radius, fill=80)
    hl = Image.new("RGBA", (S, S), (255, 255, 255, 0))
    hl.putalpha(hm)
    canvas.alpha_composite(hl.filter(ImageFilter.GaussianBlur(S * 0.018)))

    # 描边
    ImageDraw.Draw(canvas, "RGBA").rounded_rectangle(
        [fx0, fy0, fx1, fy1], radius=radius,
        outline=(255, 255, 255, 210), width=int(S * 0.0075))

    # 外框圆角
    canvas.putalpha(rounded_mask(S, S, int(S * 0.225)))
    return canvas.resize((MASTER, MASTER), Image.LANCZOS)


def write_ico(path, entries):
    """entries: [(size, RGBA image)] —— 手写 ICO 容器，每档用不同美术。"""
    blobs = []
    for size, im in entries:
        buf = io.BytesIO()
        im.save(buf, format="PNG")
        blobs.append((size, buf.getvalue()))

    n = len(blobs)
    out = struct.pack("<HHH", 0, 1, n)
    offset = 6 + 16 * n
    dirs, data = b"", b""
    for size, blob in blobs:
        d = 0 if size >= 256 else size
        dirs += struct.pack("<BBBBHHII", d, d, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
        data += blob
    with open(path, "wb") as f:
        f.write(out + dirs + data)


full = build(with_beam=True)
simple = build(with_beam=False)

full.save(os.path.join(OUT_DIR, "icon-1024.png"))
full.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT_DIR, "icon-256.png"))

entries = [
    (16, simple.resize((16, 16), Image.LANCZOS)),
    (24, simple.resize((24, 24), Image.LANCZOS)),
    (32, full.resize((32, 32), Image.LANCZOS)),
    (48, full.resize((48, 48), Image.LANCZOS)),
    (64, full.resize((64, 64), Image.LANCZOS)),
    (128, full.resize((128, 128), Image.LANCZOS)),
    (256, full.resize((256, 256), Image.LANCZOS)),
]
write_ico(os.path.join(OUT_DIR, "app.ico"), entries)

# 小尺寸对照图：上排=实际使用（16/24 简化版），下排=全尺寸版对照
prev = Image.new("RGBA", (480, 150), (238, 240, 243, 255))
x = 10
for s in (16, 24, 32, 48, 64, 128):
    im = simple.resize((s, s), Image.LANCZOS) if s <= 24 else full.resize((s, s), Image.LANCZOS)
    prev.paste(im, (x, 8), im)
    x += s + 10
x = 10
for s in (16, 24, 32, 48, 64, 128):
    im = full.resize((s, s), Image.LANCZOS)
    prev.paste(im, (x, 8 + 70), im)
    x += s + 10
prev.save(os.path.join(OUT_DIR, "_small_preview.png"))

print("written:", OUT_DIR)
for f in ("icon-1024.png", "icon-256.png", "app.ico"):
    print(f"  {f}  {os.path.getsize(os.path.join(OUT_DIR, f))/1024:.1f} KB")
