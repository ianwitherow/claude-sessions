#!/usr/bin/env python3
"""Renders a demo page (windows.html or macos.html) to an MP4.

    python3 demo/render.py windows            -> demo/windows.mp4
    python3 demo/render.py macos --still 12.5 -> demo/macos-12.5.png (one frame)

Each page draws itself for a given time with window.render(t) and says how
long it runs in window.DURATION. This steps through it frame by frame in
headless Chromium (Playwright) and pipes the frames to ffmpeg, so the result
doesn't depend on how fast the machine is.

The pages use fonts that can't be shipped here: Segoe UI and Cascadia Mono
from Windows, Helvetica, and Meslo. Put them in demo/fonts (see FONTS
below); missing ones fall back to whatever is installed.
"""
import argparse
import functools
import glob
import http.server
import os
import subprocess
import sys
import threading
from pathlib import Path

from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
FONTS = {  # file in demo/fonts: places to copy it from
    "segoeui.ttf": ["/mnt/c/Windows/Fonts/segoeui.ttf"],
    "seguisb.ttf": ["/mnt/c/Windows/Fonts/seguisb.ttf"],
    "segoeuib.ttf": ["/mnt/c/Windows/Fonts/segoeuib.ttf"],
    "seguisym.ttf": ["/mnt/c/Windows/Fonts/seguisym.ttf"],
    "seguiemj.ttf": ["/mnt/c/Windows/Fonts/seguiemj.ttf"],
    "CascadiaMono.ttf": ["/mnt/c/Windows/Fonts/CascadiaMono.ttf"],
    "SegoeIcons.ttf": ["/mnt/c/Windows/Fonts/SegoeIcons.ttf"],
    "Helvetica.ttf": ["/mnt/c/Users/*/AppData/Local/Microsoft/Windows/Fonts/Helvetica.ttf"],
    "Helvetica-Bold.ttf": ["/mnt/c/Users/*/AppData/Local/Microsoft/Windows/Fonts/Helvetica-Bold.ttf"],
    "Meslo.ttf": ["/mnt/c/Users/*/AppData/Local/Microsoft/Windows/Fonts/MesloLGSNerdFontMono-Regular.ttf",
                  os.path.expanduser("~/Library/Fonts/MesloLGSNerdFontMono-Regular.ttf")],
}
W, H, SCALE = 1280, 720, 1.5  # CSS pixels, rendered at 1920x1080


def gather_fonts():
    out = HERE / "fonts"
    out.mkdir(exist_ok=True)
    for name, sources in FONTS.items():
        if (out / name).exists():
            continue
        found = [p for s in sources for p in sorted(glob.glob(s))]
        if found:
            (out / name).write_bytes(Path(found[0]).read_bytes())
        else:
            print(f"note: {name} not found, using a fallback font", file=sys.stderr)


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass


def serve():
    handler = functools.partial(Quiet, directory=str(HERE))
    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("page", help="windows or macos")
    ap.add_argument("--fps", type=int, default=30)
    ap.add_argument("--still", type=float, action="append", help="write one frame at this time instead")
    ap.add_argument("--start", type=float, default=0)
    ap.add_argument("--end", type=float)
    ap.add_argument("--zoom", type=float, help="how much to zoom in, from 0 (not at all) to 1")
    ap.add_argument("-o", "--output")
    args = ap.parse_args()

    gather_fonts()
    server = serve()
    url = f"http://127.0.0.1:{server.server_address[1]}/{args.page}.html"
    with sync_playwright() as pw:
        browser = pw.chromium.launch()
        page = browser.new_page(viewport={"width": W, "height": H}, device_scale_factor=SCALE)
        page.goto(url)
        page.evaluate("document.fonts.ready.then(() => true)")
        page.wait_for_function("window.render && window.DURATION")
        if args.zoom is not None:
            page.evaluate(f"window.ZOOM_AMOUNT = {args.zoom}")
        if args.still:
            for t in args.still:
                page.evaluate(f"render({t})")
                out = args.output or str(HERE / f"{args.page}-{t:g}.png")
                page.screenshot(path=out)
                print(out)
            browser.close()
            return
        duration = page.evaluate("window.DURATION")
        end = args.end if args.end is not None else duration
        out = args.output or str(HERE / f"{args.page}.mp4")
        ffmpeg = subprocess.Popen(
            ["ffmpeg", "-y", "-loglevel", "error", "-f", "image2pipe", "-framerate", str(args.fps),
             "-c:v", "png", "-i", "-", "-c:v", "libx264", "-preset", "slow", "-crf", "20",
             "-pix_fmt", "yuv420p", "-movflags", "+faststart", out],
            stdin=subprocess.PIPE)
        n = int(round((end - args.start) * args.fps))
        for i in range(n):
            page.evaluate(f"render({args.start + i / args.fps})")
            ffmpeg.stdin.write(page.screenshot(type="png"))
            if i % args.fps == 0:
                print(f"\r{i / args.fps:5.1f}s of {end - args.start:.1f}s", end="", file=sys.stderr, flush=True)
        ffmpeg.stdin.close()
        ffmpeg.wait()
        browser.close()
        print(f"\r{out}{' ' * 20}")
    server.shutdown()


if __name__ == "__main__":
    main()
