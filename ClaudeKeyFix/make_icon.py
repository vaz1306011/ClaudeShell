# 產生 ClaudeKeyFix 圖示:python make_icon.py app.ico mac/AppIcon.png preview.png
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out_ico, out_png, preview = sys.argv[1:4]
FONT = "C:/Windows/Fonts/segoeuib.ttf"

def grad(size, c1, c2):
    g = Image.new("RGBA", (1, 256))
    for y in range(256):
        t = y / 255
        g.putpixel((0, y), tuple(int(c1[i] + (c2[i] - c1[i]) * t) for i in range(3)) + (255,))
    return g.resize(size)

def rr_mask(size, box, r):
    m = Image.new("L", size, 0); ImageDraw.Draw(m).rounded_rectangle(box, r, fill=255); return m

def paste(base, layer, mask):
    base.paste(layer, (0, 0), mask) if layer.size == base.size else None

def render(px, mac=False):
    S = 4; N = px * S
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    u = N / 100  # 以 100 為單位
    # 底:圓角方塊
    m0 = 10 if mac else 3
    box = (m0*u, m0*u, N - m0*u, N - m0*u); r = (18 if mac else 20) * u
    if mac:  # Mac 圖示底下的陰影
        sh = Image.new("RGBA", (N, N), (0,0,0,0)); ImageDraw.Draw(sh).rounded_rectangle((box[0], box[1]+1.5*u, box[2], box[3]+1.5*u), r, fill=(0,0,0,90))
        img = Image.alpha_composite(img, sh.filter(ImageFilter.GaussianBlur(2*u)))
    bg = grad((N, N), (92, 112, 245), (112, 72, 220))
    img.paste(bg, (0, 0), rr_mask((N, N), box, r))
    d = ImageDraw.Draw(img)
    simple = px <= 24
    inner = box[2] - box[0]
    cx = (box[0] + box[2]) / 2; cy = (box[1] + box[3]) / 2
    if simple:
        f = ImageFont.truetype(FONT, int(inner * 0.78))
        d.text((cx - inner*0.06, cy - inner*0.04), "Q", font=f, fill="white", anchor="mm")
    else:
        # 鍵帽:底部厚度 + 頂面
        k = inner * 0.62; kx = cx - k/2 - inner*0.04; ky = cy - k/2 - inner*0.07; kr = k * 0.2
        d.rounded_rectangle((kx, ky + k*0.10, kx + k, ky + k + k*0.10), kr, fill=(196, 201, 226))
        top = grad((N, N), (255, 255, 255), (232, 235, 248))
        img.paste(top, (0, 0), rr_mask((N, N), (kx, ky, kx + k, ky + k), kr))
        d = ImageDraw.Draw(img)
        f = ImageFont.truetype(FONT, int(k * 0.66))
        d.text((kx + k/2, ky + k/2 - k*0.03), "Q", font=f, fill=(52, 50, 110), anchor="mm")
    # 打勾徽章
    br = inner * (0.20 if simple else 0.17)
    bx = box[2] - br - inner*(0.0 if simple else 0.05); by = box[3] - br - inner*(0.0 if simple else 0.05)
    ring = inner * 0.035
    d.ellipse((bx-br-ring, by-br-ring, bx+br+ring, by+br+ring), fill=(255, 255, 255))
    d.ellipse((bx-br, by-br, bx+br, by+br), fill=(34, 178, 92))
    w = max(br * 0.28, S * 1.2)
    d.line([(bx - br*0.48, by + br*0.02), (bx - br*0.12, by + br*0.38), (bx + br*0.52, by - br*0.36)], fill="white", width=int(w), joint="curve")
    return img.resize((px, px), Image.LANCZOS)

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
imgs = [render(s) for s in sizes]
imgs[-1].save(out_ico, sizes=[(s, s) for s in sizes], append_images=imgs[:-1])
render(1024, mac=True).save(out_png)
# 預覽:各尺寸並排(淺、深底)
W = sum(s for s in sizes) + 10 * len(sizes) + 10
pv = Image.new("RGBA", (W + 300, 560), (243, 243, 243, 255))
x = 10
for s, im in zip(sizes, imgs):
    pv.alpha_composite(im, (x, 10)); pv.alpha_composite(im, (x, 280)) ; x += s + 10
dark = Image.new("RGBA", (W, 270), (32, 32, 32, 255)); pv.paste(dark, (0, 270))
x = 10
for s, im in zip(sizes, imgs): pv.alpha_composite(im, (x, 280)); x += s + 10
pv.alpha_composite(render(256, mac=True), (W + 20, 10))
pv.save(preview)
