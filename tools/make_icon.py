"""python -I tools/make_icon.py: draws release/icon.png (256x256): Company Armor's chest plate painted in Suit Tailor's
diagonal stripes (orange and cream, a teal trim), with a paint brush across it. Our own art, no game assets; no body
shape (gender neutral)."""
import os
from PIL import Image, ImageDraw, ImageFilter

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
S = 4 * 256
img = Image.new("RGB", (S, S), (8, 9, 11))


def plate(scale=1.0):
    cx, top = S * .5, S * .16
    w, h = S * .30 * scale, S * .70 * scale
    return [(cx - w, top + S * .06), (cx - w * .55, top), (cx - w * .18, top + S * .05), (cx + w * .18, top + S * .05),
            (cx + w * .55, top), (cx + w, top + S * .06), (cx + w * .92, top + h * .62), (cx, top + h), (cx - w * .92, top + h * .62)]


glow = Image.new("RGB", (S, S), (0, 0, 0))
ImageDraw.Draw(glow).polygon(plate(1.06), fill=(30, 200, 190))
glow = glow.filter(ImageFilter.GaussianBlur(S // 28))
img = Image.blend(img, glow, 0.5)
d = ImageDraw.Draw(img)
d.polygon(plate(1.0), fill=(30, 200, 190))                    # teal trim
# the plate in stripes: draw stripes on their own layer, keep them inside the plate
stripes = Image.new("RGB", (S, S), (235, 225, 200))
sd = ImageDraw.Draw(stripes)
step = S // 9
for k in range(-12, 24):
    x = k * step
    sd.polygon([(x, 0), (x + step // 2, 0), (x + step // 2 - S, S), (x - S, S)], fill=(255, 107, 0))
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).polygon(plate(0.93), fill=255)
img.paste(stripes, (0, 0), mask)
d = ImageDraw.Draw(img)
cx = S * .5
# shading down one side, so it reads as a plate
shade = Image.new("L", (S, S), 0)
ImageDraw.Draw(shade).polygon([(cx + S * .04, S * .23), (cx + S * .25, S * .22), (cx + S * .24, S * .58), (cx + S * .02, S * .80)], fill=70)
shade = Image.composite(shade, Image.new("L", (S, S), 0), mask)
img = Image.composite(Image.new("RGB", (S, S), (0, 0, 0)), img, shade)
d = ImageDraw.Draw(img)
for x, y in ((cx - S * .21, S * .27), (cx + S * .21, S * .27), (cx - S * .20, S * .55), (cx + S * .20, S * .55)):
    r = S * .018
    d.ellipse([x - r, y - r, x + r, y + r], fill=(60, 63, 70))
    d.ellipse([x - r * .5, y - r * .7, x + r * .3, y - r * .1], fill=(190, 195, 205))
# a paint brush across the lower right: handle, metal band, bristles dipped in teal
bx, by = S * .60, S * .62
d.line([(bx, by), (bx + S * .28, by + S * .28)], fill=(120, 72, 40), width=S // 26)
d.line([(bx - S * .015, by - S * .015), (bx + S * .03, by + S * .03)], fill=(190, 195, 205), width=S // 20)
d.polygon([(bx - S * .05, by - S * .085), (bx - S * .085, by - S * .05), (bx - S * .015, by + S * .02), (bx + S * .02, by - S * .015)], fill=(30, 200, 190))

img = img.resize((256, 256), Image.LANCZOS)
os.makedirs(os.path.join(R, "release"), exist_ok=True)
img.save(os.path.join(R, "release", "icon.png"))
print("release/icon.png")
