from PIL import Image, ImageDraw
import os

def draw_icon(size: int) -> Image.Image:
    scale = 4
    S = size * scale
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    pad = int(S * 0.08)
    rad = int(S * 0.18)
    # Neutral enterprise slate-blue rounded square (#334155 -> #2563EB subtle)
    bg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    bg_px = bg.load()
    for y in range(S):
        for x in range(S):
            t = (x + y) / float(2 * S)
            r = int(51 * (1 - t) + 37 * t)
            g = int(65 * (1 - t) + 99 * t)
            b = int(85 * (1 - t) + 235 * t)
            bg_px[x, y] = (r, g, b, 255)

    mask = Image.new("L", (S, S), 0)
    mdraw = ImageDraw.Draw(mask)
    mdraw.rounded_rectangle([pad, pad, S - pad, S - pad], radius=rad, fill=255)
    img.paste(bg, (0, 0), mask)

    # Minimalist Windows-like workspace panes / window layout icon
    lw = max(2, int(S * 0.06))
    outer = [int(S * 0.22), int(S * 0.24), int(S * 0.78), int(S * 0.76)]
    draw.rounded_rectangle(outer, radius=int(S * 0.07), outline=(255, 255, 255, 245), width=lw)

    # Top title bar divider + vertical split pane (classic productivity workspace glyph)
    bar_y = int(S * 0.40)
    draw.line([(outer[0], bar_y), (outer[2], bar_y)], fill=(255, 255, 255, 245), width=lw)
    split_x = int(S * 0.46)
    draw.line([(split_x, bar_y), (split_x, outer[3])], fill=(255, 255, 255, 220), width=max(2, int(S * 0.05)))

    return img.resize((size, size), Image.LANCZOS)

if __name__ == "__main__":
    out_dir = os.path.dirname(os.path.abspath(__file__))
    ico_path = os.path.join(out_dir, "deskfocus.ico")
    sizes = [16, 24, 32, 48, 64, 128, 256]
    imgs = [draw_icon(s) for s in sizes]
    imgs[-1].save(ico_path, format="ICO", sizes=[(s, s) for s in sizes])
    print("Generated:", ico_path)
