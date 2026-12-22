"""Draw the Thirdkey logo ("chain reaction") and write it to assets/.

Keys 1 and 2 topple into the third key, which watches them come: one press sets off the rest.
The small icon shows only the last two keys, because three do not survive at tray size.
Sizes of 24 px and below have their own simplified drawing. One .ico serves both the light and
the dark taskbar, so its grey key is mid-toned when small and has a white outline when large.

The .ico is committed, because MSBuild's ApplicationIcon needs a file on disk and the tray icon
embeds the same one. Run this only when the logo changes.

Usage: python tools/icon/make_icon.py [repo-root]   (needs Pillow and headless Chrome)
"""
import math
import pathlib
import shutil
import struct
import subprocess
import sys
import tempfile

from PIL import Image

SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
INK, KEY, HOT, HOT_LIP, WHITE = "#17181C", "#3A3E49", "#FF5A1F", "#C2400E", "#FFFFFF"
SILVER_LIP, GREY = "#A4AAB8", "#6E7585"
W, H = 92, 112
CHROME = [r"C:\Program Files\Google\Chrome\Application\chrome.exe",
          r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
          "/usr/bin/google-chrome", "/usr/bin/chromium"]
# "Thirdkey" in Bricolage Grotesque ExtraBold (SIL Open Font License), as outlines, 100 units per em.
WORDMARK, WORDMARK_WIDTH = "M20.8 0V-66H37V0ZM1.6 -52.6V-66H56.4V-52.6ZM62.1 0V-33.6V-72H78.2V-55.5Q78.2 -53.5 78.1 -51.4Q77.9 -49.2 77.6 -47Q77.2 -44.7 76.8 -42.4Q76.5 -40.1 76 -37.9H78.4Q79.8 -42.8 81.9 -46.5Q84 -50.1 87.4 -52.2Q90.8 -54.2 96.1 -54.2Q105.5 -54.2 110.2 -47.7Q114.8 -41.1 114.8 -27.5V0H98.6V-24.8Q98.6 -32.9 96.2 -37Q93.9 -41 89.1 -41Q85.4 -41 83 -38.7Q80.6 -36.4 79.4 -32.5Q78.2 -28.7 78.2 -24V0ZM124.4 0V-52.8H140.5V0ZM132.5 -60.2Q127.9 -60.2 125.5 -62.1Q123 -64.1 123 -67.7Q123 -71.5 125.5 -73.4Q127.9 -75.4 132.5 -75.4Q137.2 -75.4 139.6 -73.4Q142.1 -71.5 142.1 -67.8Q142.1 -64.1 139.6 -62.1Q137.2 -60.2 132.5 -60.2ZM151 0V-24.5V-52.8H164.2L164.5 -34.9H166.5Q167.2 -41.9 169.2 -46.1Q171.1 -50.2 174.8 -52.1Q178.4 -54 183.8 -54Q184.6 -54 185.6 -54Q186.6 -53.9 187.9 -53.7L187.3 -36.5Q185.7 -37.3 183.9 -37.6Q182 -37.8 180.6 -37.8Q176.7 -37.8 173.9 -36.3Q171 -34.8 169.4 -31.7Q167.7 -28.6 167.2 -23.9V0ZM212.9 1.4Q206.3 1.4 201.4 -2Q196.4 -5.3 193.6 -11.6Q190.8 -17.8 190.8 -26.5Q190.8 -34.5 193.2 -40.7Q195.6 -46.9 200.3 -50.5Q205.1 -54 212.1 -54Q217.1 -54 220.6 -52.2Q224 -50.4 226.3 -46.8Q228.6 -43.2 230 -37.7H232.5Q231.8 -41.1 231.2 -44.2Q230.6 -47.2 230.2 -49.9Q229.9 -52.5 229.9 -54.5V-72H246.1V-25.8V0H232.9L232.7 -15.6H230.5Q229.4 -9.6 227.1 -5.9Q224.7 -2.1 221.2 -0.3Q217.6 1.4 212.9 1.4ZM218.7 -11.6Q221.8 -11.6 224 -13Q226.1 -14.3 227.4 -16.4Q228.7 -18.5 229.3 -20.9Q229.9 -23.3 229.9 -25.4V-27.5Q229.9 -29.4 229.4 -31.3Q228.9 -33.2 227.9 -35Q227 -36.8 225.6 -38.2Q224.2 -39.6 222.4 -40.4Q220.5 -41.2 218.3 -41.2Q215 -41.2 212.7 -39.4Q210.3 -37.6 209.1 -34.3Q207.8 -31 207.8 -26.5Q207.8 -22 209.1 -18.6Q210.4 -15.3 212.9 -13.5Q215.4 -11.6 218.7 -11.6ZM256.5 0V-72.1H272.3V-32.3Q275.2 -34.4 277.8 -36.8Q280.3 -39.2 282.5 -41.8Q284.6 -44.4 286.4 -47.2Q288.1 -49.9 289.4 -52.8H307.8Q306.5 -48.9 304.2 -45.1Q301.9 -41.2 298.6 -38Q295.3 -34.7 290.8 -32.4Q286.2 -30.1 280.5 -29.3V-27.5Q287.7 -28.9 292.4 -27.6Q297 -26.2 299.8 -23.2Q302.6 -20.2 304.1 -16.2Q305.6 -12.2 306.6 -8.3L308.7 0H291.2L290.2 -5Q289.2 -9.9 287.9 -13.4Q286.5 -16.9 284 -18.9Q281.5 -20.8 276.8 -20.8H272.3V0ZM340.1 1.4Q333.5 1.4 328.3 -0.3Q323.1 -2.1 319.5 -5.5Q315.8 -8.9 313.9 -13.9Q312 -18.9 312 -25.4Q312 -31.7 313.9 -37Q315.7 -42.3 319.1 -46.2Q322.6 -50 327.6 -52.1Q332.7 -54.2 339 -54.2Q345.4 -54.2 350.2 -52.2Q355.1 -50.1 358.2 -46.1Q361.4 -42.1 362.9 -36.4Q364.4 -30.6 363.9 -23.2L322.6 -22.9V-31.3L354.7 -31.6L349 -27.7Q349.7 -32.7 348.4 -35.9Q347.1 -39 344.6 -40.5Q342.1 -41.9 339.2 -41.9Q335.7 -41.9 333.1 -40Q330.4 -38.1 328.9 -34.5Q327.4 -30.9 327.4 -25.7Q327.4 -17.5 331 -13.8Q334.5 -10.1 340 -10.1Q342.7 -10.1 344.5 -10.9Q346.3 -11.6 347.5 -12.8Q348.6 -13.9 349.2 -15.3Q349.9 -16.7 350.3 -18L364.3 -15Q363.5 -11.3 361.8 -8.3Q360 -5.3 357.1 -3.1Q354.1 -0.9 350 0.3Q345.8 1.4 340.1 1.4ZM392 18.4Q388 18.4 383.8 17.7Q379.6 17 375.9 15.7Q372.1 14.3 369.4 12.1L373.3 -2.2Q376.8 1.1 381.8 2.7Q386.7 4.3 391.3 4.3Q396.6 4.3 400.1 2.2Q403.5 0.2 405.4 -4.1Q407.2 -8.3 407.5 -14.6L408 -23.3H405.6Q404.7 -16.8 402.4 -12.7Q400.2 -8.6 396.8 -6.7Q393.3 -4.7 388.6 -4.7Q382.8 -4.7 378.9 -7.6Q375 -10.5 373.1 -16.4Q371.1 -22.2 371.1 -30.9V-52.8H387.3V-34.9Q387.3 -25.7 389.1 -21.8Q391 -17.8 395 -17.8Q397.1 -17.8 398.8 -19Q400.5 -20.2 401.7 -22.4Q402.9 -24.6 403.5 -27.8Q404.2 -30.9 404.2 -34.8V-52.8H420.3V-14Q420.3 -7.7 419.1 -2.5Q418 2.7 415.8 6.6Q413.5 10.5 410.1 13.2Q406.7 15.8 402.2 17.1Q397.7 18.4 392 18.4Z", 424.3


def place(angles, gap):
    """Pivot (bottom-right corner) of each key, so each leaning key just touches the next."""
    at = [0.0]
    for a, b in zip(angles, angles[1:]):
        t, u = math.radians(a), math.radians(b)
        touch = H * math.cos(t)
        at.append(at[-1] + H * math.sin(t) + gap + W * math.cos(u)
                  - (touch - W * math.sin(u)) * math.tan(u))
    return at


def bounds(angles, at):
    xs, ys = [], []
    for p, a in zip(at, angles):
        t = math.radians(a)
        for x, y in ((0, 0), (-W, 0), (0, -H), (-W, -H)):
            xs.append(p + x * math.cos(t) - y * math.sin(t))
            ys.append(x * math.sin(t) + y * math.cos(t))
    return min(xs), min(ys), max(xs), max(ys)


def line(d, colour, width):
    return (f'<path fill="none" stroke="{colour}" stroke-width="{width}" stroke-linecap="round" '
            f'stroke-linejoin="round" d="{d}"/>')


def key(x, outer, inner):
    return (f'<rect fill="{outer}" x="{x:.2f}" y="{-H}" width="{W}" height="{H}" rx="20"/>'
            + (f'<rect fill="{inner}" x="{x + 9:.2f}" y="{-H + 6}" width="{W - 18}" height="{H - 25}" rx="14"/>'
               if inner else ""))


def digit(n, cx, colour):
    d = {1: "M-10 -13L2 -22V22", 2: "M-15 -10C-14 -28 15 -28 15 -9C15 4 -8 10 -15 22H16"}[n]
    return f'<g transform="translate({cx:.2f} {-H + 49}) scale(1.05)">{line(d, colour, 10)}</g>'


def face(cx, mood, ink, white, pupils):
    y = -H + 38
    if mood == "happy":
        return (line(f"M{cx-23:.2f} {y+2}Q{cx-14:.2f} {y-10} {cx-5:.2f} {y+2}M{cx+5:.2f} {y+2}Q{cx+14:.2f} {y-10} {cx+23:.2f} {y+2}", ink, 7)
                + line(f"M{cx-13:.2f} {y+20}Q{cx:.2f} {y+34} {cx+13:.2f} {y+20}", ink, 7))
    look = -5 if mood == "worry" else 0
    out = "".join(f'<ellipse fill="{white}" cx="{cx+d:.2f}" cy="{y}" rx="13" ry="16"/>' for d in (-14, 14))
    if pupils:
        out += "".join(f'<ellipse fill="{ink}" cx="{cx+d+look:.2f}" cy="{y+2}" rx="6" ry="8"/>' for d in (-14, 14))
    mouth = ink if pupils else white
    if mood == "worry":
        return out + f'<ellipse fill="{mouth}" cx="{cx-1:.2f}" cy="{y+30}" rx="7" ry="9"/>'
    return out + line(f"M{cx-10:.2f} {y+26}Q{cx:.2f} {y+36} {cx+10:.2f} {y+26}", mouth, 7)


def chain(labels, angles, mood, theme="light", gap=8, outline=0):
    """The keys plus their bounding box. theme: light, dark, black or white (one colour)."""
    at = [n * (W + 12) for n in range(len(angles))] if not any(angles) else place(angles, gap)
    outer, inner, mark = (INK, KEY, WHITE) if theme == "light" else (SILVER_LIP, WHITE, INK)
    mono = {"black": "#000000", "white": "#FFFFFF"}.get(theme)
    back, front, cut = [], [], []
    for p, a, n in zip(at, angles, labels):
        x, cx, turn = p - W, p - W / 2, f'<g transform="rotate({a} {p:.2f} 0)">'
        if outline:
            back.append(f'{turn}<rect fill="{WHITE}" x="{x-outline:.2f}" y="{-H-outline}" width="{W+2*outline}" height="{H+2*outline}" rx="{20+outline}"/></g>')
        art = digit(n, cx, "#000000" if mono else mark) if n else face(cx, mood, "#000000" if mono else INK, "#000000" if mono else WHITE, not mono)
        if mono:
            front.append(f'{turn}{key(x, mono, None)}</g>')
            cut.append(f'{turn}{art}</g>')
        else:
            front.append(turn + key(x, *((HOT_LIP, HOT) if not n else (outer, inner))) + art + "</g>")
    x0, y0, x1, y1 = bounds(angles, at)
    box = (x0 - outline, y0 - outline, x1 + outline, y1 + outline)
    body = "".join(back + front)
    if mono:  # face and digit are real holes, so any background shows through
        full = f'x="{x0-9:.2f}" y="{y0-9:.2f}" width="{x1-x0+18:.2f}" height="{y1-y0+18:.2f}"'
        body = (f'<mask id="m" maskUnits="userSpaceOnUse" {full}><rect fill="#FFFFFF" {full}/>{"".join(cut)}</mask>'
                f'<g mask="url(#m)">{body}</g>')
    return body, box


def svg(body, box, pad=6, square=False, title="Thirdkey"):
    x0, y0, x1, y1 = box
    w, h = x1 - x0 + 2 * pad, y1 - y0 + 2 * pad
    x, y = x0 - pad, y0 - pad
    if square:
        side = max(w, h)
        x, y, w, h = x - (side - w) / 2, y - (side - h) / 2, side, side
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{x:.2f} {y:.2f} {w:.2f} {h:.2f}" '
            f'width="{w:.0f}" height="{h:.0f}" role="img"><title>{title}</title>{body}</svg>')


RUN, ICON = (44, 26, 5), (22, 0)


def logo(theme="light", angles=RUN, mood="worry"):
    return svg(*chain((1, 2, 0), angles, mood, theme))


def lockup(theme):
    body, (x0, y0, x1, y1) = chain((1, 2, 0), RUN, "worry", theme)
    scale = 1.5
    text_x, mid = x1 + 44, (y0 + y1) / 2
    fill = {"light": INK, "dark": WHITE}[theme]
    body += f'<path fill="{fill}" transform="translate({text_x:.2f} {mid + 0.35 * 100 * scale:.2f}) scale({scale})" d="{WORDMARK}"/>'
    return svg(body, (x0, y0, text_x + WORDMARK_WIDTH * scale, y1), pad=16)


def small_icon(n):
    """n <= 24: drawn on the pixel grid."""
    w, lip = n // 2, max(1, round(n / 11))
    x, eye, eh, ey = n - w, (n // 2 - 3) / 2, round(n / 4), round(n / 4)
    pw = round(eye * 0.55 * 2) / 2
    lean_w, lean_h = n * 0.33, n * 0.68
    out = (f'<rect fill="{GREY}" x="{lean_w*0.08:.2f}" y="{n-lean_h-0.2:.2f}" width="{lean_w:.2f}" height="{lean_h:.2f}" '
           f'rx="{n*0.09:.2f}" transform="rotate(23 {lean_w*1.08:.2f} {n})"/>'
           f'<rect fill="{HOT_LIP}" x="{x}" y="1" width="{w}" height="{n-1}" rx="{n/8:.2f}"/>'
           f'<rect fill="{HOT}" x="{x}" y="1" width="{w}" height="{n-1-lip}" rx="{n/8:.2f}"/>')
    for ex in (x + 1, x + 2 + eye):
        out += (f'<rect fill="{WHITE}" x="{ex}" y="{ey}" width="{eye}" height="{eh}" rx="{eye*0.4:.2f}"/>'
                f'<rect fill="{INK}" x="{ex}" y="{ey+1}" width="{pw}" height="{max(2, eh-2)}" rx="{pw*0.3:.2f}"/>')
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {n} {n}" width="{n}" height="{n}">{out}</svg>'


def icon(theme="light", outline=0):
    return svg(*chain((2, 0), ICON, "worry", theme, gap=6, outline=outline), pad=2, square=True)


def rasterise(source, px, work):
    chrome = next((c for c in CHROME if pathlib.Path(c).exists()), None) or shutil.which("chrome")
    if not chrome:
        sys.exit("Chrome not found; it is needed only to redraw the logo.")
    big = 512 if px <= 256 else px
    page, shot = work / f"{px}.html", work / f"{px}.png"
    page.write_text(f'<style>html,body{{margin:0;background:transparent}}svg{{display:block;width:{big}px;height:{big}px}}</style>{source}', "utf-8")
    subprocess.run([chrome, "--headless", "--no-sandbox", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                    "--default-background-color=00000000", f"--user-data-dir={work / f'profile{px}'}", f"--window-size={big},{big}",
                    f"--screenshot={shot}", page.as_uri()], check=True, capture_output=True, timeout=60)
    with Image.open(shot) as im:
        return im.convert("RGBA").resize((px, px), Image.LANCZOS)


def write_ico(path, images, work):
    blobs = []
    for im in images:
        p = work / "entry.png"
        im.save(p)
        blobs.append(p.read_bytes())
    offset, head, body = 6 + 16 * len(blobs), struct.pack("<HHH", 0, 1, len(blobs)), b""
    for im, blob in zip(images, blobs):
        head += struct.pack("<BBBBHHII", im.width % 256, im.height % 256, 0, 0, 1, 32, len(blob), offset + len(body))
        body += blob
    path.write_bytes(head + body)


def main():
    assets = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".") / "assets"
    (assets / "logo.svg").write_text(logo() + "\n", "utf-8")
    (assets / "logo-with-name.svg").write_text(lockup("light") + "\n", "utf-8")
    (assets / "logo-with-name-on-dark.svg").write_text(lockup("dark") + "\n", "utf-8")
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        work = pathlib.Path(tmp)
        images = [rasterise(small_icon(n) if n <= 24 else icon(outline=7), n, work) for n in SIZES]
        write_ico(assets / "thirdkey.ico", images, work)
        images[-1].save(assets / "thirdkey.png")


if __name__ == "__main__":
    main()
