"""Generates the README diagrams (docs/images/*.webp).

    pip install playwright pillow   (pillow is optional, it turns the PNGs into small WebP files)
    python -m playwright install chromium
    python Tools/docs/make_diagrams.py

Each diagram is written as SVG (dark background, Poppins, blue key boxes, dashed blue links,
white notes) and rendered to PNG at 2x with headless Chromium. Poppins ships in Tools/docs/fonts,
so the output looks the same on every machine.

Diagrams: system overview, module architecture, AR card pipeline,
and the "card -> view" figure built from the card images and app screenshots in docs/images.
"""
import os
import struct
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs" / "images"
FONTS = Path(__file__).resolve().parent / "fonts"
SCALE = 2

BLUE = "#1a5ef2"
LINK = "#4f86f5"

CSS = """
text{font-family:'Poppins',sans-serif}
.title{font-weight:700;font-size:44px;letter-spacing:3px;fill:#1f5ef0}
.subtitle{font-weight:500;font-size:17px;letter-spacing:4.6px;fill:#f2f2f7}
.section{font-weight:700;font-size:14.5px;letter-spacing:2.6px;fill:#1f5ef0}
.note{font-weight:400;font-size:12.5px;letter-spacing:0.6px;fill:#a3a6b6}
.nodelabel{font-weight:700;font-size:14px;letter-spacing:2.6px;fill:#9fb0d2}
.kt{font-weight:700;fill:#f0f1f6;text-anchor:middle}
.pt{font-weight:700;fill:#d6d8e2;text-anchor:middle}
.sub{font-weight:400;font-size:12.5px;letter-spacing:0.5px;fill:#a3a6b6;text-anchor:middle}
.gap{font-weight:500;font-size:12px;letter-spacing:1px;fill:#4f86f5;text-anchor:middle}
.ann{font-weight:400;font-size:17px;fill:#e9e9f1}
.cap{font-weight:400;font-size:12.5px;letter-spacing:0.5px;fill:#8d91a3}
.msg{font-weight:400;font-size:14px;fill:#e9e9f1;text-anchor:middle;paint-order:stroke;stroke:#13141f;stroke-width:7px;stroke-linejoin:round}
.ret{font-weight:400;font-size:14px;fill:#a3a6b6;text-anchor:middle;paint-order:stroke;stroke:#13141f;stroke-width:7px;stroke-linejoin:round}
.frame{font-weight:700;font-size:12.5px;letter-spacing:2px;fill:#f2f2f7}
"""


def esc(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


class Svg:
    def __init__(self, w, h, subtitle):
        self.w, self.h = w, h
        self.o = []
        self.subtitle = subtitle

    def add(self, s):
        self.o.append(s)

    # ---------------------------------------------------------------- shapes
    def box(self, x, y, w, h, title, sub=(), key=False, size=16, caps=True):
        """key=True: blue key component. Otherwise a plain grey-outlined box."""
        if key:
            self.add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="11" fill="#0f1d30" stroke="{BLUE}" stroke-width="3"/>')
        else:
            self.add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="11" fill="none" stroke="#cdd0da" stroke-width="2"/>')
        sub = [sub] if isinstance(sub, str) else list(sub)
        n = len(sub)
        cy = y + h / 2 - n * 10 + 6
        t = title.upper() if caps else title
        ls = "2px" if caps else "0.4px"
        cls = "kt" if key else "pt"
        self.add(f'<text class="{cls}" x="{x + w / 2}" y="{cy}" style="font-size:{size}px;letter-spacing:{ls}">{esc(t)}</text>')
        for i, s in enumerate(sub):
            self.add(f'<text class="sub" x="{x + w / 2}" y="{cy + 25 + i * 19}">{esc(s)}</text>')

    def outer(self, x, y, w, h, title, sub=(), size=18):
        """White-outlined box for things outside the system (like kubectl)."""
        self.add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="14" fill="none" stroke="#f2f2f7" stroke-width="3"/>')
        sub = [sub] if isinstance(sub, str) else list(sub)
        cy = y + h / 2 - len(sub) * 10 + 6
        self.add(f'<text class="kt" x="{x + w / 2}" y="{cy}" style="font-size:{size}px;letter-spacing:2px">{esc(title.upper())}</text>')
        for i, s in enumerate(sub):
            self.add(f'<text class="sub" x="{x + w / 2}" y="{cy + 26 + i * 19}">{esc(s)}</text>')

    def node(self, x, y, w, h, label):
        """Grey container with a small caps label (a node, a module)."""
        self.add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="14" fill="#16151f" fill-opacity="0.35" stroke="#626a80" stroke-width="2"/>')
        self.add(f'<text class="nodelabel" x="{x + 22}" y="{y + 34}">{esc(label.upper())}</text>')

    def group(self, x, y, w, h, label, note=None):
        """Main white frame with a blue section label above it."""
        if note:
            self.add(f'<text class="section" x="{x + 6}" y="{y - 36}">{esc(label.upper())}</text>')
            self.add(f'<text class="note" x="{x + 6}" y="{y - 16}">{esc(note)}</text>')
        else:
            self.add(f'<text class="section" x="{x + 6}" y="{y - 14}">{esc(label.upper())}</text>')
        self.add(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="16" fill="none" stroke="#f2f2f7" stroke-width="3"/>')

    def section(self, x, y, label):
        self.add(f'<text class="section" x="{x}" y="{y}">{esc(label.upper())}</text>')

    # ---------------------------------------------------------------- lines
    def line(self, x1, y1, x2, y2):
        self.add(f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{BLUE}" stroke-width="2"/>')

    def link(self, d, head=True):
        m = ' marker-end="url(#blueHead)"' if head else ""
        self.add(f'<path d="{d}" fill="none" stroke="{LINK}" stroke-width="2.2" stroke-dasharray="7 6"{m}/>')

    def solid(self, d, head=True):
        m = ' marker-end="url(#blueHead)"' if head else ""
        self.add(f'<path d="{d}" fill="none" stroke="{LINK}" stroke-width="2.2"{m}/>')

    def gap(self, x, y, *lines):
        for i, s in enumerate(lines):
            self.add(f'<text class="gap" x="{x}" y="{y + i * 16}">{esc(s.upper())}</text>')

    def ann(self, x, y, lines):
        sp = "".join(f'<tspan x="{x}" y="{y + i * 26}">{esc(s)}</tspan>' for i, s in enumerate(lines))
        self.add(f'<text class="ann">{sp}</text>')

    def warrow(self, d):
        self.add(f'<path d="{d}" fill="none" stroke="#f2f2f7" stroke-width="2" marker-end="url(#whiteHead)"/>')

    # ---------------------------------------------------------------- output
    def svg(self):
        w, h = self.w, self.h
        sq = ""
        bx, by = w - 200, h - 90
        for dx, dy, op in [(40, 0, .18), (80, 0, .12), (120, 0, .24), (0, 40, .14), (40, 40, .26), (80, 40, .26), (120, 40, .2)]:
            sq += f'<rect x="{bx + dx}" y="{by + dy}" width="30" height="30" rx="3" fill="#1a3a8a" opacity="{op}"/>'
        return f"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="{w}" height="{h}" viewBox="0 0 {w} {h}">
<defs>
 <linearGradient id="bg" x1="0" y1="0" x2="0.15" y2="1">
  <stop offset="0" stop-color="#1a1619"/><stop offset="0.45" stop-color="#15151f"/><stop offset="1" stop-color="#0a1530"/>
 </linearGradient>
 <filter id="grain" x="0" y="0" width="100%" height="100%">
  <feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves="2" stitchTiles="stitch"/>
  <feColorMatrix type="saturate" values="0"/>
  <feComponentTransfer><feFuncA type="table" tableValues="0 0.07"/></feComponentTransfer>
 </filter>
 <marker id="blueHead" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="9" markerHeight="9" orient="auto-start-reverse" markerUnits="userSpaceOnUse"><path d="M0,0 L10,5 L0,10 z" fill="{LINK}"/></marker>
 <marker id="greyHead" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="9" markerHeight="9" orient="auto-start-reverse" markerUnits="userSpaceOnUse"><path d="M0,0 L10,5 L0,10 z" fill="#8d91a3"/></marker>
 <marker id="whiteHead" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="16" markerHeight="16" orient="auto" markerUnits="userSpaceOnUse"><path d="M0,0 L10,5 L0,10 z" fill="#f2f2f7"/></marker>
</defs>
<rect width="{w}" height="{h}" fill="url(#bg)"/>
<rect width="{w}" height="{h}" filter="url(#grain)"/>
<text class="title" x="70" y="87">KUBEAR</text>
<text class="subtitle" x="70" y="124">{esc(self.subtitle.upper())}</text>
{chr(10).join(self.o)}
<g>{sq}</g>
</svg>"""


# =================================================================== diagrams

def overview():
    s = Svg(1600, 940, "System overview · from the cluster to the AR app")

    # AWS host with the three VMs
    s.group(60, 210, 380, 530, "AWS EC2 host", "KVM / libvirt · 3 RKE2 VMs")
    s.node(80, 240, 340, 150, "cp1")
    s.box(100, 292, 300, 78, "RKE2 server", ["control plane + etcd · :6443"], key=True)
    s.node(80, 410, 340, 150, "worker1")
    s.box(100, 462, 300, 78, "RKE2 agent", ["kubelet + containerd"])
    s.node(80, 580, 340, 140, "worker2")
    s.box(100, 628, 300, 74, "RKE2 agent", ["kubelet + containerd"])

    # Windows PC
    s.group(530, 210, 660, 530, "Windows PC", "everything below runs locally")
    s.box(560, 262, 230, 92, "SSH tunnel", ["localhost:6443 -> cp1:6443"])
    s.box(900, 262, 260, 92, "Express backend", ["GET /api/cluster · read-only"])
    s.box(560, 500, 170, 110, "Webcam", ["+ 3 printed cards"])
    s.box(800, 480, 360, 150, "K8s AR Explorer", ["Unity 6 · polls every 5 s", "differential updates"], key=True, size=19)

    s.gap(485, 262, "Kubernetes", "API")
    s.link("M400,331 L475,331 L475,308 L557,308")
    s.gap(845, 294, "kubeconfig")
    s.link("M790,308 L897,308")
    s.gap(1105, 412, "JSON")
    s.gap(1105, 428, "nodes + pods")
    s.link("M1030,354 L1030,477")
    s.gap(765, 538, "frames")
    s.link("M730,555 L797,555")

    # outputs
    s.section(1266, 410, "Output")
    for i, (t, sub) in enumerate([("3D desktop view", "overview / nodes / pods"),
                                  ("AR overlay", "cluster on the card"),
                                  ("Sound effects", "events + interactions")]):
        y = 428 + i * 104
        s.box(1260, y, 280, 80, t, [sub])
        s.link(f"M1160,555 L1210,555 L1210,{y + 40} L1257,{y + 40}")

    # notes
    s.ann(1260, 240, ["The app never talks to Kubernetes.", "It only reads JSON from a read-only", "backend, through an SSH tunnel."])
    s.warrow("M1250,320 Q1200,340 1166,326")
    s.ann(60, 800, ["Three RKE2 VMs on one EC2 host. They don't autostart;", "Tools/start-all.ps1 boots them, opens the tunnel and the backend."])
    return s


def architecture():
    s = Svg(1600, 1150, "Module architecture · Assets/Scripts")
    cols = [(80, "Data · Models, API, Managers"), (590, "Visualisation"), (1100, "AR module")]
    rows = [255, 365, 475, 585]
    W, H = 380, 84
    top, bottom = 200, 700
    for x, label in cols:
        s.node(x, top, 420, bottom - top, label)

    # data column
    x = 100
    s.box(x, rows[0], W, H, "ClusterApi", ["UnityWebRequest, timeout", "errors reported, never thrown"], caps=False)
    s.box(x, rows[1], W, H, "ClusterManager", ["polls every 5 s · -apiUrl", "events: ClusterChanged, SyncStatus"], key=True, caps=False)
    s.box(x, rows[2], W, H, "ClusterSync / ClusterDiff", ["UID-based diff, keeps the", "last valid state on errors"], caps=False)
    s.box(x, rows[3], W, H, "Models", ["ClusterData (JSON)", "HealthState, StatusMapper"], caps=False)
    for r in rows[:-1]:
        s.line(x + W / 2, r + H, x + W / 2, r + H + 26)

    # visualisation column
    x = 610
    s.box(x, rows[0], 185, H, "HudOverlay", ["status, log, help"], caps=False)
    s.box(x + 195, rows[0], 185, H, "CameraRig", ["orbit, zoom"], caps=False)
    s.box(x, rows[1], W, H, "VisualizationManager", ["input (1/2/3, Tab, mouse)", "view modes, card -> view"], key=True, caps=False)
    s.box(x, rows[2], W, H, "ClusterRenderer", ["applies diffs, layout", "overview / nodes / pods"], key=True, caps=False)
    s.box(x, rows[3], W, H, "Node / Pod / Connection", ["racks, containers, Bezier lines", "animations, status colours"], caps=False)
    s.line(x + 92, rows[0] + H, x + 92, rows[1])
    s.line(x + 287, rows[0] + H, x + 287, rows[1])
    for r in rows[1:-1]:
        s.line(x + W / 2, r + H, x + W / 2, r + H + 26)

    # AR column
    x = 1120
    s.box(x, rows[0], W, H, "WebcamManager", ["device selection (C), frames"], caps=False)
    s.box(x, rows[1], W, H, "ImageTracker", ["smooths detections over time", "event: CardChanged"], key=True, caps=False)
    s.box(x, rows[2], W, H, "CardDetector + Homography", ["pure C#, ~4 ms per frame", "card id + pose"], caps=False)
    s.box(x, rows[3], W, H, "ARModeController", ["webcam background", "anchors the scene on the card"], caps=False)
    for r in rows[:2]:
        s.line(x + W / 2, r + H, x + W / 2, r + H + 26)

    # events between modules
    cy = rows[1] + H / 2
    s.gap(545, cy - 30, "cluster", "changed")
    s.link(f"M480,{cy} L607,{cy}")
    s.gap(1055, cy - 30, "card", "changed")
    s.link(f"M1120,{cy} L993,{cy}")
    py = rows[3] + H / 2
    ry = rows[2] + H / 2
    s.gap(1055, ry - 14, "pose")
    s.link(f"M1120,{py} L1055,{py} L1055,{ry} L993,{ry}")

    # audio
    s.node(80, 790, 1440, 150, "Audio")
    s.box(220, 836, 380, 84, "SoundManager", ["self-creating, M = mute"], key=True, caps=False)
    s.box(670, 836, 380, 84, "SoundRules", ["event -> sound, one per update"], caps=False)
    s.box(1120, 836, 380, 84, "SfxSynth", ["12 procedural sounds"], caps=False)
    s.line(600, 878, 670, 878)
    s.line(1050, 878, 1120, 878)
    for cx in (290, 800, 1310):
        s.link(f"M{cx},700 L{cx},745 L410,745", head=False)
    s.link("M410,745 L410,833")
    s.gap(560, 735, "cluster · view · card events")

    s.ann(80, 1010, ["Solid lines: one module uses the next.", "Dashed lines: C# events crossing modules."])
    return s



def ar_pipeline():
    s = Svg(1600, 900, "AR card recognition · pure C#, about 4 ms per 480x270 frame")
    W, H = 252, 84
    xs = [70 + i * (W + 34) for i in range(5)]
    y1, y2, y3 = 200, 380, 570
    steps = [("Webcam frame", "grey 480x270"), ("Adaptive threshold", "integral image"),
             ("Components", "connected regions"), ("Quad fit", "convex hull + frame band"),
             ("Homography", "unit square -> quad")]
    for i, (t, sub) in enumerate(steps):
        s.box(xs[i], y1, W, H, t, [sub], key=(i == 4), size=15)
        if i:
            s.link(f"M{xs[i - 1] + W},{y1 + H / 2} L{xs[i] - 3},{y1 + H / 2}")

    hx = xs[4]
    s.box(hx, y2, W, H, "Rectified sample", ["24 x 24 pixels"], size=15)
    s.link(f"M{hx + W / 2},{y1 + H} L{hx + W / 2},{y2 - 3}")
    s.box(xs[3], y2, W, H, "Template match", ["NCC vs 3 cards x 4 rotations"], key=True, size=15)
    s.link(f"M{hx},{y2 + H / 2} L{xs[3] + W + 3},{y2 + H / 2}")

    # pose branch on the right edge
    s.box(hx, y3, W, H, "Pose", ["K^-1 H decomposition"], size=15)
    s.link(f"M{hx + W},{y1 + H / 2} L{hx + W + 40},{y1 + H / 2} L{hx + W + 40},{y3 + H / 2} L{hx + W + 3},{y3 + H / 2}")
    s.box(xs[3], y3, W, H, "Place cluster", ["positioned + tilted on card"], size=15)
    s.link(f"M{hx},{y3 + H / 2} L{xs[3] + W + 3},{y3 + H / 2}")

    # card -> view
    outs = [("Kubernetes card", "cluster overview"), ("Node card", "nodes view"), ("Pod card", "pods view")]
    bus = y2 + H / 2
    for i, (t, sub) in enumerate(outs):
        x = xs[i]
        s.outer(x, y3, W, H, t, [sub], size=15)
        s.link(f"M{x + W / 2},{bus} L{x + W / 2},{y3 - 3}")
    s.link(f"M{xs[3]},{bus} L{xs[0] + W / 2},{bus}", head=False)

    s.ann(70, 730, ["One homography does both jobs: the rectified sample tells which", "card it is, and the same matrix gives the card's 3D pose."])
    return s


def png_size(path):
    with open(path, "rb") as f:
        head = f.read(24)
    return struct.unpack(">II", head[16:24])


def cards_to_views():
    rows = [("Card_Cluster.png", "view-cluster.png", "Kubernetes card", "full cluster: racks, pods, connections"),
            ("Card_Node.png", "view-nodes.png", "Node card", "nodes only, with status, CPU, memory, pod count"),
            ("Card_Pod.png", "view-pods.png", "Pod card", "pods only, enlarged, grouped by node")]
    s = Svg(1600, 2080, "Three cards, three views · real 3-node RKE2 cluster")
    s.ann(70, 180, ["Show a card to the webcam (Tab), or press 1 / 2 / 3."])
    sw, sh = 1000, 540
    for i, (card, shot, title, sub) in enumerate(rows):
        y = 240 + i * 580
        cy = y + (sh - 300) / 2
        cpath = (ROOT / "Assets" / "Cards" / card).as_uri()
        s.add(f'<image x="70" y="{cy}" width="260" height="260" xlink:href="{cpath}"/>')
        s.add(f'<text class="kt" x="200" y="{cy + 300}" style="font-size:15px;letter-spacing:2px">{title.upper()}</text>')
        s.link(f"M360,{y + sh / 2} L{500},{y + sh / 2}")

        p = OUT / shot
        W, H = png_size(p)  # centre crop without the HUD panels, same aspect as the frame
        cw = int(W * 0.66); ch = int(cw * sh / sw)
        x0 = (W - cw) // 2; y0 = min(int(H * 0.25), H - ch)
        s.add(f'<clipPath id="c{i}"><rect x="530" y="{y}" width="{sw}" height="{sh}" rx="14"/></clipPath>')
        s.add(f'<g clip-path="url(#c{i})"><svg x="530" y="{y}" width="{sw}" height="{sh}" viewBox="{x0} {y0} {cw} {ch}" preserveAspectRatio="xMidYMid slice">'
              f'<image x="0" y="0" width="{W}" height="{H}" xlink:href="{p.as_uri()}"/></svg></g>')
        s.add(f'<rect x="530" y="{y}" width="{sw}" height="{sh}" rx="14" fill="none" stroke="#626a80" stroke-width="2"/>')
        s.add(f'<text class="cap" x="{530 + sw}" y="{y + sh + 26}" text-anchor="end">{sub}</text>')
    return s


# =================================================================== render

def html(svg):
    faces = "".join(
        f"@font-face{{font-family:'Poppins';font-weight:{w};src:url('{(FONTS / f).as_uri()}')}}"
        for w, f in [(400, "Poppins-Regular.ttf"), (500, "Poppins-Medium.ttf"), (600, "Poppins-Medium.ttf"), (700, "Poppins-Bold.ttf")])
    return f"<!DOCTYPE html><html><head><meta charset='utf-8'><style>{faces}html,body{{margin:0;background:#0b152f}}svg{{display:block}}{CSS}</style></head><body>{svg}</body></html>"


def shrink(path):
    """Resize to 1600 px wide and save as WebP next to the PNG (~60 KB instead of ~3 MB), then drop the PNG.
    Without Pillow the full-size PNG is kept."""
    try:
        from PIL import Image
    except ImportError:
        return path
    im = Image.open(path).convert("RGB")
    im = im.resize((1600, round(im.height * 1600 / im.width)), Image.LANCZOS)
    out = path.with_suffix(".webp")
    im.save(out, quality=85, method=6)
    path.unlink()
    return out


def main():
    from playwright.sync_api import sync_playwright
    jobs = [("system-overview.png", overview), ("module-architecture.png", architecture),
            ("ar-card-pipeline.png", ar_pipeline)]
    if all((OUT / f).exists() for f in ("view-cluster.png", "view-nodes.png", "view-pods.png")):
        jobs.append(("card-views.png", cards_to_views))
    else:
        print("skipped card-views (screenshots missing in docs/images)")

    with sync_playwright() as pw, tempfile.TemporaryDirectory() as tmp:
        browser = pw.chromium.launch(args=["--allow-file-access-from-files"])
        for name, fn in jobs:
            s = fn()
            page_path = Path(tmp) / (name + ".html")
            page_path.write_text(html(s.svg()), encoding="utf-8")
            page = browser.new_page(viewport={"width": s.w, "height": s.h}, device_scale_factor=SCALE)
            page.goto(page_path.as_uri())
            page.evaluate("document.fonts.ready")
            page.wait_for_timeout(200)
            page.screenshot(path=str(OUT / name), clip={"x": 0, "y": 0, "width": s.w, "height": s.h})
            page.close()
            print("wrote", shrink(OUT / name))
        browser.close()


if __name__ == "__main__":
    main()
