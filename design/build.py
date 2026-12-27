#!/usr/bin/env python3
"""Draws every icon of the plugin.

Glyphs are 64x64 SVG fragments with two colour slots, {main} and {accent}. From them this makes:
  src/Icons/*.svg                    the glyphs, which the plugin colours and places while it runs
  plugin/.../images/                 the action list, category, plugin and starting key images
  <pack folder>/{png,svg}/*          standalone 288 px icons on black, if a folder is given
  <pack folder>/store-icon.png       the plugin icon for Elgato's Marketplace, also 288 px
Only simple shapes are used in the glyphs, because Stream Deck draws SVG with a small subset of the format.
The plugin icon is separate, in plugin-icon.svg, and the plugin only uses it as PNG.

Usage: build.py [pack folder]      (needs Google Chrome and Pillow for the PNG files)
"""
import math, pathlib, shutil, subprocess, sys, tempfile
from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent.parent
PLUGIN = ROOT / "plugin" / "com.skyloftsoftworks.inzone-controller.sdPlugin" / "images"
WHITE, BLUE, GREY = "#F4F5F7", "#7AA2FF", "#80838D"

def line(d, slot="main", w=4):
    return f'<path d="{d}" fill="none" stroke="{{{slot}}}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
def fill(d, slot="main"): return f'<path d="{d}" fill="{{{slot}}}"/>'
def dot(x, y, r, slot="main"): return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{{{slot}}}"/>'
def ring(x, y, r, slot="main", w=4): return f'<circle cx="{x}" cy="{y}" r="{r}" fill="none" stroke="{{{slot}}}" stroke-width="{w}"/>'
def box(x, y, w, h, r, slot="main", sw=4): return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="none" stroke="{{{slot}}}" stroke-width="{sw}"/>'
def bar(x, y, w, h, r, slot="main"): return f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" rx="{r:g}" fill="{{{slot}}}"/>'
def plus(x, y, s=7): return line(f"M{x-s} {y}H{x+s}M{x} {y-s}V{y+s}", "accent", 5)
def minus(x, y, s=7): return line(f"M{x-s} {y}H{x+s}", "accent", 5)
def arc(cx, cy, r, a, b, slot="accent", w=4):
    """An arc from angle a to b in degrees, clockwise, 0 to the right."""
    p = lambda t: (cx + r * math.cos(math.radians(t)), cy + r * math.sin(math.radians(t)))
    (x1, y1), (x2, y2) = p(a), p(b)
    return line(f"M{x1:.1f} {y1:.1f}A{r} {r} 0 {int(b - a > 180)} 1 {x2:.1f} {y2:.1f}", slot, w)
# The dark line beside the slash separates it from the drawing behind it.
SLASH = ('<path d="M11 7L59 55" fill="none" stroke="#000000" stroke-width="5" stroke-linecap="round"/>'
         + line("M7 9L55 57"))
# The handset lies along the usual slash, so it gets one the other way.
BACKSLASH = ('<path d="M53 7L5 55" fill="none" stroke="#000000" stroke-width="5" stroke-linecap="round"/>'
             + line("M57 9L9 57"))

SPEAKER = fill("M6 24H15L28 12V52L15 40H6Z") + line("M6 24H15L28 12V52L15 40H6Z", w=3)
MIC = box(17, 5, 18, 32, 9) + line("M8 30A18 18 0 0 0 44 30M26 48V58M17 58H35")
PAD = line("M20 18H44C54 18 59 32 59 42C59 52 49 52 45 45L42 40H22L19 45C15 52 5 52 5 42C5 32 10 18 20 18Z")
PAD_KEYS = line("M17 29H27M22 24V34", "accent") + dot(40, 32, 3, "accent") + dot(47, 26, 3, "accent")
BUBBLE = line("M14 10H50A7 7 0 0 1 57 17V37A7 7 0 0 1 50 44H32L20 55V44H14A7 7 0 0 1 7 37V17A7 7 0 0 1 14 10Z")
PHONES = line("M12 40V32A20 20 0 0 1 52 32V40") + bar(6, 36, 13, 20, 5) + bar(45, 36, 13, 20, 5)
EAR = line("M12 26A16 16 0 0 1 44 24C44 36 33 37 32 47C31 56 20 58 16 50") + line("M20 27A8 8 0 0 1 36 26C36 33 27 33 26 40")
HANDSET = fill("M14 10L22 8L28 22L22 27C25 34 30 39 37 42L42 36L56 42L54 50C52 55 48 57 43 56C25 52 12 39 8 21C7 16 9 12 14 10Z")
BELL = line("M32 9C21 9 17 17 17 27C17 38 11 41 11 46H53C53 41 47 38 47 27C47 17 43 9 32 9Z") + line("M26 53A6.5 6.5 0 0 0 38 53")
POWER = line("M18 15A20 20 0 1 0 42 15M30 6V28")
HEAD = ring(32, 25, 8) + line("M17 49A15 13 0 0 1 47 49")
CORNERS = line("M6 18V11A5 5 0 0 1 11 6H18M46 6H53A5 5 0 0 1 58 11V18M58 46V53A5 5 0 0 1 53 58H46M18 58H11A5 5 0 0 1 6 53V46", "accent")
CARD = box(8, 7, 48, 50, 8)

def wave(heights, x0, step, w, slot="main", cy=32):
    return "".join(bar(x0 + i * step, cy - h / 2, w, h, w / 2, slot) for i, h in enumerate(heights))

def curve(gains):
    """The ten bands of a preset as bars above and below the middle. Small steps are drawn larger than they are, to be seen."""
    out = line("M4 32H60", "main", 2)
    for i, g in enumerate(gains):
        h = 6 if g == 0 else 4 + 24 * (abs(g) / 12) ** 0.7
        out += bar(3.6 + i * 5.9, 33 - h if g > 0 else 31 if g < 0 else 29, 4.2, h, 2.1, "accent")
    return out

def bud(mirror):
    body = ('<circle cx="27" cy="23" r="15" fill="none" stroke="{main}" stroke-width="4"/>'
            + line("M36 35L42 53A5 5 0 0 1 32 57L24 38") + dot(27, 23, 5, "accent"))
    return f'<g transform="translate(64 0) scale(-1 1)">{body}</g>' if mirror else body

GLYPHS = {
    "profile": CARD + wave([10, 24, 34, 18, 28, 10], 16, 5.8, 3.4, "accent"),
    "profile-cycle": line("M16 8H46A8 8 0 0 1 54 16V44") + box(6, 16, 40, 42, 7) + wave([8, 20, 28, 16, 8], 13.5, 5.6, 3.4, "accent", 37),
    "eq": line("M14 7V57M32 7V57M50 7V57") + "".join(
        f'<circle cx="{x}" cy="{y}" r="7" fill="#000000"/>' + dot(x, y, 6, "accent") for x, y in ((14, 40), (32, 20), (50, 34))),
    "eq-flat": curve([0] * 10),
    "eq-fps1": curve([-6, -2, 2, 3, 2, 0, 2, 3, 1, -2]),
    "eq-fps2": curve([-6, -3, -1, 0, 1, 2, 3, 1, -1, -3]),
    "eq-fps3": curve([-6, -1, 1, 2, 1, 0, -1, -5, -9, -9]),
    "eq-adventure": ring(32, 32, 25) + fill("M44 20L37 37L27 27Z", "accent") + fill("M20 44L27 27L37 37Z"),
    "eq-bass": curve([12, 12, 8, 0, 0, 0, 0, 0, 0, 0]),
    "eq-music": curve([3, 2, 2, 1, 0, -1, -2, -2, -9, -9]),
    "eq-custom": line("M12 7V57M28 7V30M28 46V57M44 7V24") + dot(12, 38, 6, "accent") + dot(28, 20, 6, "accent")
                 + line("M36 57L38 48L53 33L60 40L45 55Z", "accent"),
    "drc-high": line("M6 13H58M6 51H58", "accent", 3) + wave([22, 26, 24, 26, 22, 26, 24], 8, 7.4, 4.4),
    "drc-low": line("M6 10H58M6 54H58", "accent", 3) + wave([14, 26, 20, 34, 16, 30, 20], 8, 7.4, 4.4),
    "drc-off": wave([8, 28, 14, 52, 10, 38, 18], 8, 7.4, 4.4),
    "volume": SPEAKER + arc(28, 32, 13, -50, 50) + arc(28, 32, 24, -50, 50),
    "volume-up": SPEAKER + plus(48, 32, 9),
    "volume-down": SPEAKER + minus(48, 32, 9),
    "balance": line("M6 32H58") + line("M32 24V40", "main", 3) + '<circle cx="32" cy="32" r="10" fill="#000000"/>' + dot(32, 32, 8, "accent")
               + line("M12 24L4 32L12 40M52 24L60 32L52 40", "main"),
    "balance-game": PAD + PAD_KEYS,
    "balance-chat": BUBBLE + dot(21, 27, 3.4, "accent") + dot(32, 27, 3.4, "accent") + dot(43, 27, 3.4, "accent"),
    "spatial-on": ring(32, 32, 9) + arc(32, 32, 18, -60, 60) + arc(32, 32, 18, 120, 240) + arc(32, 32, 27, -50, 50) + arc(32, 32, 27, 130, 230),
    "spatial-off": ring(32, 32, 9) + arc(32, 32, 18, -60, 60) + arc(32, 32, 18, 120, 240) + SLASH,
    "mic": MIC + arc(30, 21, 20, -40, 40) + arc(30, 21, 29, -36, 36),
    "mic-up": MIC + plus(52, 18),
    "mic-down": MIC + minus(52, 18),
    "autogain-on": MIC + line("M45 26L52.5 6L60 26M47.5 19H57.5", "accent"),
    "autogain-off": MIC + line("M45 26L52.5 6L60 26M47.5 19H57.5", "accent") + SLASH,
    "noise-cancelling": PHONES + wave([8, 16, 8], 25.5, 5, 3, "accent", 42),
    "ambient": PHONES + arc(32, 46, 6, 180, 360) + arc(32, 46, 13, 200, 340) + dot(32, 50, 3, "accent"),
    "noise-off": PHONES + SLASH,
    "ambient-level": EAR + arc(42, 26, 11, -45, 45) + arc(42, 26, 19, -42, 42),
    "ambient-up": EAR + plus(54, 44),
    "ambient-down": EAR + minus(54, 44),
    "focus-on": HEAD + CORNERS,
    "focus-off": HEAD + CORNERS + SLASH,
    "poweroff-on": POWER + '<circle cx="48" cy="46" r="15" fill="#000000"/>' + ring(48, 46, 11, "accent") + line("M48 40V46L52 49", "accent", 3),
    "poweroff-off": POWER.replace("M18", "M20").replace("42 15", "44 15").replace("M30", "M32") + SLASH,
    "guide-on": BELL + arc(32, 27, 24, -35, 25) + arc(32, 27, 24, 155, 215),
    "guide-off": BELL + SLASH,
    "calls-on": HANDSET + line("M36 14H56M50 7L57 14L50 21", "accent") + line("M58 29H40M45 23L39 29L45 35", "accent"),
    "calls-off": HANDSET + BACKSLASH,
    "battery-left": bud(False),
    "battery-right": bud(True),
    "battery-case": box(6, 16, 52, 36, 13) + line("M6 31H25M39 31H58") + bar(25, 27, 14, 8, 4, "accent"),
    "battery": box(5, 18, 48, 28, 7) + bar(57, 26, 4, 12, 2) + bar(11, 24, 24, 16, 3, "accent"),
    "battery-headset": PHONES + bar(27, 38, 10, 16, 2.5, "accent"),
}
# The action list shows one small white icon for each action.
ACTIONS = {
    "profile": "profile", "equalizer": "eq", "drc": "drc-high", "volume": "volume", "balance": "balance",
    "spatial": "spatial-on", "micvolume": "mic", "autogain": "autogain-on", "noise": "noise-cancelling",
    "ambientlevel": "ambient-level", "focus": "focus-on", "poweroff": "poweroff-on", "guide": "guide-on",
    "calls": "calls-on", "battery": "battery",
}

def silhouette():
    """The plugin icon in one color for the action list: two earbuds in a key whose edge is cut by a slash."""
    edge = "M23.5 3H46A15 15 0 0 1 61 18V46A15 15 0 0 1 46 61H18A15 15 0 0 1 3 46V31.5L7.6 25.1V46A10.4 10.4 0 0 0 18 56.4H46A10.4 10.4 0 0 0 56.4 46V18A10.4 10.4 0 0 0 46 7.6H20.2Z"
    rest = "M18.5 3L14.8 8.1A10.4 10.4 0 0 0 7.7 18L3 24.5V18A15 15 0 0 1 18 3Z"
    left = dot(20.5, 25.5, 7.2) + bar(13.3, 23, 7, 24, 3.5) + '<ellipse cx="27" cy="25" rx="2.8" ry="4.6" fill="{main}"/>'
    return fill(edge) + fill(rest).replace("/>", ' fill-opacity="0.45"/>') + left + f'<g transform="translate(64 0) scale(-1 1)">{left}</g>'

def paint(body, main, accent): return body.replace("{main}", main).replace("{accent}", accent)
def small(body, size=20):
    # A cut-out painted black would show as a blot on the list's own background.
    body = "".join(p for p in body.replace("/>", "/>\n").splitlines() if "#000000" not in p)
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 64 64">{paint(body, "#FFFFFF", "#FFFFFF")}</svg>\n'
def key(body, size, main=WHITE, accent=BLUE):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" viewBox="0 0 144 144">'
            f'<rect width="144" height="144" fill="#000000"/><g transform="translate(40 40)">{paint(body, main, accent)}</g></svg>\n')
def logo(size, corner=0):
    """The plugin's icon. The store gets it square, and the Stream Deck app gets it with round corners."""
    art = (ROOT / "design" / "plugin-icon.svg").read_text()
    return art.replace('width="512" height="512"', f'width="{size}" height="{size}" style="display:block;border-radius:{corner:.0%}"', 1)

def pngs(jobs, size):
    """Renders (svg, file) pairs in one go: Chrome draws them side by side and the picture is cut up."""
    across = 8
    rows = -(-len(jobs) // across)
    with tempfile.TemporaryDirectory() as tmp:
        page, shot = pathlib.Path(tmp) / "icons.html", pathlib.Path(tmp) / "icons.png"
        page.write_text('<body style="margin:0;background:transparent">' + "".join(
            f'<div style="position:absolute;left:{i % across * size}px;top:{i // across * size}px">{svg}</div>' for i, (svg, _) in enumerate(jobs)))
        subprocess.run(["google-chrome", "--headless", "--no-sandbox", "--disable-gpu", "--hide-scrollbars", "--default-background-color=00000000",
                        f"--window-size={across * size},{rows * size}", f"--screenshot={shot}", page.as_uri()], check=True, capture_output=True)
        sheet = Image.open(shot)
        for i, (_, out) in enumerate(jobs):
            x, y = i % across * size, i // across * size
            sheet.crop((x, y, x + size, y + size)).save(out)

def write(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text)

def main():
    for folder in (ROOT / "src" / "Icons", PLUGIN):
        shutil.rmtree(folder, ignore_errors=True)
    for name, body in GLYPHS.items(): write(ROOT / "src" / "Icons" / f"{name}.svg", body)
    for action, glyph in ACTIONS.items():
        write(PLUGIN / "actions" / f"{action}.svg", small(GLYPHS[glyph]))
        write(PLUGIN / "keys" / f"{action}.svg", key(GLYPHS[glyph], 144))
    write(PLUGIN / "category.svg", small(silhouette(), 28))
    pngs([(logo(256, .21), PLUGIN / "plugin.png")], 256)
    pngs([(logo(512, .21), PLUGIN / "plugin@2x.png")], 512)
    if len(sys.argv) > 1:
        pack = pathlib.Path(sys.argv[1])
        (pack / "png").mkdir(parents=True, exist_ok=True)
        jobs = []
        for name, body in GLYPHS.items():
            off = name.endswith("-off")
            svg = key(body, 288, GREY if off else WHITE, GREY if off else BLUE)
            write(pack / "svg" / f"{name}.svg", svg)
            jobs.append((svg, pack / "png" / f"{name}.png"))
        pngs(jobs, 288)
        pngs([(logo(288), pack / "store-icon.png")], 288)

if __name__ == "__main__":
    main()
