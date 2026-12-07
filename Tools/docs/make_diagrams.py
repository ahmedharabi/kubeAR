"""Generates the README diagrams (docs/images/*.png) with Pillow.

    python Tools/docs/make_diagrams.py

Diagrams: system overview, module architecture, update cycle (sequence), AR card pipeline,
and a "card -> view" figure built from the card images and app screenshots in docs/images.
Requires only Pillow (pip install pillow).
"""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "docs", "images")
S = 2  # supersampling: drawn at 2x for crisp text, GitHub scales it down

# ------------------------------------------------------------------ theme
BG = "#0b1220"
PANEL = "#111a2b"
TEXT = "#e5e7eb"
MUTED = "#94a3b8"
BLUE = "#3b82f6"     # app / Unity
GREEN = "#34d399"    # Kubernetes, healthy
AMBER = "#f59e0b"    # backend / network
PURPLE = "#a78bfa"   # AR
PINK = "#f472b6"     # audio
GREY = "#64748b"


def _font(names, size):
    for n in names:
        for d in ("C:/Windows/Fonts", "/usr/share/fonts/truetype/dejavu", os.path.join(ROOT, "Assets", "TextMesh Pro", "Fonts")):
            p = os.path.join(d, n)
            if os.path.exists(p):
                return ImageFont.truetype(p, size * S)
    return ImageFont.load_default()


def F(size):
    return _font(["segoeui.ttf", "DejaVuSans.ttf", "LiberationSans.ttf"], size)


def FB(size):
    return _font(["segoeuib.ttf", "DejaVuSans-Bold.ttf", "LiberationSans.ttf"], size)


def mono(size):
    return _font(["consola.ttf", "DejaVuSansMono.ttf", "LiberationSans.ttf"], size)


def mix(c, bg=BG, a=0.16):
    """Blend colour c over bg with alpha a (for tinted fills)."""
    c = c.lstrip("#"); b = bg.lstrip("#")
    rgb = [int(int(c[i:i + 2], 16) * a + int(b[i:i + 2], 16) * (1 - a)) for i in (0, 2, 4)]
    return "#%02x%02x%02x" % tuple(rgb)


class Canvas:
    def __init__(self, w, h, title=None, subtitle=None):
        self.w, self.h = w, h
        self.img = Image.new("RGB", (w * S, h * S), BG)
        self.d = ImageDraw.Draw(self.img)
        if title:
            self.text(40, 28, title, FB(26), TEXT)
        if subtitle:
            self.text(40, 66, subtitle, F(15), MUTED)

    # all coordinates are in 1x units
    def text(self, x, y, s, font, fill, anchor="la"):
        self.d.text((x * S, y * S), s, font=font, fill=fill, anchor=anchor)

    def text_w(self, s, font):
        return self.d.textlength(s, font=font) / S

    def rect(self, x, y, w, h, fill, outline=None, width=2, r=14):
        self.d.rounded_rectangle([x * S, y * S, (x + w) * S, (y + h) * S], r * S, fill=fill,
                                 outline=outline, width=width * S if outline else 0)

    def box(self, x, y, w, h, title, sub=None, color=BLUE, tsize=17):
        """Component box: tinted fill, coloured border, bold title and muted subtitle lines."""
        self.rect(x, y, w, h, mix(color, PANEL, 0.18), color, 2, 12)
        lines = sub.split("\n") if sub else []
        total = tsize + 6 + len(lines) * 19
        ty = y + (h - total) / 2
        self.text(x + w / 2, ty, title, FB(tsize), TEXT, "ma")
        for i, ln in enumerate(lines):
            self.text(x + w / 2, ty + tsize + 8 + i * 19, ln, F(13), MUTED, "ma")
        return (x, y, w, h)

    def group(self, x, y, w, h, label, color):
        """Container with a label tab."""
        self.rect(x, y, w, h, mix(color, BG, 0.06), mix(color, BG, 0.55), 2, 18)
        tw = self.text_w(label, FB(14)) + 24
        self.rect(x + 18, y - 14, tw, 28, BG, mix(color, BG, 0.55), 2, 14)
        self.text(x + 18 + tw / 2, y, label, FB(14), color, "mm")

    def line(self, pts, color, width=2, dashed=False):
        P = [(px * S, py * S) for px, py in pts]
        if not dashed:
            self.d.line(P, fill=color, width=width * S, joint="curve")
            return
        dash, gap = 9 * S, 7 * S
        for (x1, y1), (x2, y2) in zip(P, P[1:]):
            L = ((x2 - x1) ** 2 + (y2 - y1) ** 2) ** 0.5
            if L == 0:
                continue
            ux, uy = (x2 - x1) / L, (y2 - y1) / L
            t = 0
            while t < L:
                e = min(t + dash, L)
                self.d.line([(x1 + ux * t, y1 + uy * t), (x1 + ux * e, y1 + uy * e)], fill=color, width=width * S)
                t += dash + gap

    def arrow(self, pts, color=GREY, label=None, dashed=False, lpos=0.5, loff=(0, -14), width=2):
        self.line(pts, color, width, dashed)
        (x1, y1), (x2, y2) = pts[-2], pts[-1]
        L = max(((x2 - x1) ** 2 + (y2 - y1) ** 2) ** 0.5, 1e-6)
        ux, uy = (x2 - x1) / L, (y2 - y1) / L
        size = 11
        tip = (x2 * S, y2 * S)
        left = ((x2 - ux * size - uy * size * 0.55) * S, (y2 - uy * size + ux * size * 0.55) * S)
        right = ((x2 - ux * size + uy * size * 0.55) * S, (y2 - uy * size - ux * size * 0.55) * S)
        self.d.polygon([tip, left, right], fill=color)
        if label:
            # label on the longest segment
            segs = list(zip(pts, pts[1:]))
            (ax, ay), (bx, by) = max(segs, key=lambda s: abs(s[1][0] - s[0][0]) + abs(s[1][1] - s[0][1]))
            lx, ly = ax + (bx - ax) * lpos + loff[0], ay + (by - ay) * lpos + loff[1]
            f = F(13)
            tw = self.text_w(label, f)
            self.rect(lx - tw / 2 - 7, ly - 11, tw + 14, 22, BG, None, 0, 8)
            self.text(lx, ly, label, f, MUTED, "mm")

    def pill(self, x, y, s, color):
        f = FB(12)
        tw = self.text_w(s, f)
        self.rect(x, y, tw + 18, 22, mix(color, BG, 0.25), color, 1, 11)
        self.text(x + (tw + 18) / 2, y + 11, s, f, color, "mm")

    def save(self, name):
        os.makedirs(OUT, exist_ok=True)
        path = os.path.join(OUT, name)
        self.img.save(path, optimize=True)
        print("wrote", os.path.relpath(path, ROOT))


# box helpers: edge midpoints
def R(b): return (b[0] + b[2], b[1] + b[3] / 2)
def L(b): return (b[0], b[1] + b[3] / 2)
def T(b): return (b[0] + b[2] / 2, b[1])
def B(b): return (b[0] + b[2] / 2, b[1] + b[3])


# ------------------------------------------------------------------ 1. system overview
def overview():
    c = Canvas(1600, 640, "System overview",
               "Read-only data flow from the Kubernetes cluster to the Unity app (the app never talks to Kubernetes directly)")
    c.group(40, 130, 360, 470, "AWS EC2 host  ·  KVM / libvirt", GREEN)
    cp = c.box(80, 170, 280, 100, "cp1", "control plane + etcd\nRKE2 Kubernetes", GREEN)
    w1 = c.box(80, 320, 280, 90, "worker1", "RKE2 agent", GREEN)
    w2 = c.box(80, 460, 280, 90, "worker2", "RKE2 agent", GREEN)
    bus = mix(GREEN, BG, 0.6)
    c.line([(60, L(cp)[1]), (60, L(w2)[1])], bus, 2)
    for b in (cp, w1, w2):
        c.line([(60, L(b)[1]), L(b)], bus, 2)

    c.group(470, 130, 760, 470, "Windows PC", BLUE)
    tun = c.box(510, 180, 200, 100, "SSH tunnel", "localhost:6443\n-> cp1:6443", AMBER)
    exp = c.box(770, 180, 210, 100, "Express backend", "GET /api/cluster\nNode.js, read-only", AMBER)
    app = c.box(770, 380, 420, 150, "K8s AR Explorer", "Unity 6  ·  polls every 5 s\ndifferential updates\n3D views  ·  AR  ·  sound", BLUE, 20)
    cam = c.box(510, 405, 200, 100, "Webcam", "+ 3 printed cards", PURPLE)

    c.arrow([R(cp), (440, cp[1] + 50), (440, 230), L(tun)], GREEN, "Kubernetes API", lpos=0.5, loff=(0, -14))
    c.arrow([R(tun), L(exp)], AMBER, "kubeconfig")
    c.arrow([B(exp), (B(exp)[0], app[1])], AMBER, "JSON  {nodes, pods}", loff=(80, 0))
    c.arrow([R(cam), (app[0], cam[1] + 50)], PURPLE, "frames")

    c.group(1290, 130, 270, 470, "Output", PINK)
    o1 = c.box(1320, 180, 210, 90, "3D desktop view", "overview / nodes / pods", BLUE)
    o2 = c.box(1320, 320, 210, 90, "AR overlay", "cluster on the card", PURPLE)
    o3 = c.box(1320, 460, 210, 90, "Sound effects", "events + interactions", PINK)
    ax = app[0] + app[2]
    for o, col in ((o1, BLUE), (o2, PURPLE), (o3, PINK)):
        c.arrow([(ax, app[1] + app[3] / 2), (1260, app[1] + app[3] / 2), (1260, L(o)[1]), L(o)], col)
    c.pill(1010, 215, "read-only", AMBER)
    c.save("overview.png")


# ------------------------------------------------------------------ 2. architecture
def architecture():
    c = Canvas(1600, 1010, "Module architecture",
               "Assets/Scripts  ·  solid arrows = calls / data, dashed = events feeding the sound system")
    c.group(40, 130, 440, 640, "Data  (Models · API · Managers)", AMBER)
    api = c.box(80, 170, 360, 100, "ClusterApi", "UnityWebRequest, timeout,\nerrors reported, never thrown", AMBER)
    cm = c.box(80, 320, 360, 100, "ClusterManager", "polls every 5 s  ·  -apiUrl\nevents: ClusterChanged, SyncStatus", AMBER)
    sy = c.box(80, 470, 360, 100, "ClusterSync / ClusterDiff", "UID-based diff, keeps the\nlast valid state on errors", AMBER)
    md = c.box(80, 620, 360, 100, "Models", "ClusterData (JSON)\nHealthState, StatusMapper", AMBER)
    c.arrow([B(api), T(cm)], AMBER)
    c.arrow([B(cm), T(sy)], AMBER)
    c.arrow([B(sy), T(md)], AMBER)

    c.group(580, 130, 440, 640, "Visualisation", BLUE)
    vm = c.box(620, 170, 360, 100, "VisualizationManager", "input (1/2/3, Tab, mouse)\nview modes, card -> view", BLUE)
    cr = c.box(620, 320, 360, 100, "ClusterRenderer", "applies diffs, layout,\noverview / nodes / pods", BLUE)
    rr = c.box(620, 470, 360, 100, "Node / Pod / Connection", "racks, containers, Bezier lines\nanimations, status colours", BLUE)
    hd = c.box(620, 620, 170, 100, "HudOverlay", "status, log, help", BLUE, 15)
    rg = c.box(810, 620, 170, 100, "CameraRig", "orbit, zoom", BLUE, 15)
    c.arrow([B(vm), T(cr)], BLUE)
    c.arrow([B(cr), T(rr)], BLUE)
    c.arrow([(vm[0] + 25, vm[1] + vm[3]), (vm[0] + 25, 300), (600, 300), (600, 670), L(hd)], BLUE)
    c.arrow([(vm[0] + vm[2] - 25, vm[1] + vm[3]), (vm[0] + vm[2] - 25, 300), (1000, 300), (1000, 670), R(rg)], BLUE)

    c.group(1120, 130, 440, 640, "AR module", PURPLE)
    ar = c.box(1160, 170, 360, 100, "ARModeController", "webcam background,\nanchors the scene on the card", PURPLE)
    wc = c.box(1160, 320, 360, 100, "WebcamManager", "device selection (C), frames", PURPLE)
    tr = c.box(1160, 470, 360, 100, "ImageTracker", "pose from homography\ncard confirm / lost timeout", PURPLE)
    cd = c.box(1160, 620, 360, 100, "CardDetector + Homography", "pure C#, ~4 ms per frame\nevent: CardChanged", PURPLE)
    c.arrow([B(ar), T(wc)], PURPLE)
    c.arrow([B(wc), T(tr)], PURPLE)
    c.arrow([B(tr), T(cd)], PURPLE)

    c.arrow([R(cm), (510, R(cm)[1]), (510, R(vm)[1] + 15), (vm[0], R(vm)[1] + 15)], AMBER, "ClusterChanged", lpos=0.5, loff=(0, 0))
    c.arrow([L(tr), (1050, L(tr)[1]), (1050, R(vm)[1] + 15), (vm[0] + vm[2], R(vm)[1] + 15)], PURPLE, "CardChanged", lpos=0.22, loff=(0, 0))
    c.arrow([L(ar), (1085, L(ar)[1]), (1085, R(cr)[1]), R(cr)], PURPLE, "pose", lpos=0.62, loff=(0, 0))

    c.group(40, 840, 1520, 140, "Audio", PINK)
    sm = c.box(420, 870, 300, 90, "SoundManager", "self-creating, M = mute", PINK)
    sr = c.box(800, 870, 300, 90, "SoundRules", "event -> sound, priorities", PINK)
    sf = c.box(1180, 870, 300, 90, "SfxSynth", "12 procedural sounds", PINK)
    c.arrow([R(sm), L(sr)], PINK)
    c.arrow([R(sr), L(sf)], PINK)
    c.arrow([(260, 770), (260, 810), (470, 810), (470, sm[1])], PINK, dashed=True)
    c.arrow([(800, 770), (800, 800), (570, 800), (570, sm[1])], PINK, "view / AR / clicks", dashed=True, lpos=0.5, loff=(0, 0))
    c.arrow([(1340, 770), (1340, 820), (670, 820), (670, sm[1])], PINK, "cluster + card events", dashed=True, lpos=0.25, loff=(0, 0))
    c.save("architecture.png")


# ------------------------------------------------------------------ 3. update cycle (sequence)
def sequence():
    c = Canvas(1600, 900, "One update cycle", "Every 5 seconds: poll, diff, apply only what changed")
    names = [("ClusterManager", BLUE), ("Express backend", AMBER), ("Kubernetes API", GREEN),
             ("ClusterSync", BLUE), ("ClusterRenderer", BLUE), ("SoundManager", PINK)]
    xs = [140 + i * 264 for i in range(len(names))]
    top, bottom = 120, 860
    for x, (n, col) in zip(xs, names):
        c.rect(x - 110, top, 220, 50, mix(col, PANEL, 0.2), col, 2, 12)
        c.text(x, top + 25, n, FB(16), TEXT, "mm")
        c.line([(x, top + 50), (x, bottom)], mix(GREY, BG, 0.7), 2, dashed=True)

    def frame(y1, y2, label, col=GREY, divider=None, divlabel=None):
        c.rect(40, y1, 1520, y2 - y1, None, mix(col, BG, 0.6), 2, 10)
        tw = c.text_w(label, FB(13)) + 20
        c.rect(40, y1, tw, 24, mix(col, BG, 0.35), None, 0, 8)
        c.text(50, y1 + 12, label, FB(13), TEXT, "lm")
        if divider:
            c.line([(40, divider), (1560, divider)], mix(col, BG, 0.6), 2, dashed=True)
            c.text(52, divider + 12, divlabel, FB(13), MUTED, "lm")

    def msg(i, j, y, label, col=GREY, ret=False):
        x1, x2 = xs[i], xs[j]
        c.arrow([(x1, y), (x2 + (-6 if x2 > x1 else 6), y)], col, dashed=ret)
        tw = c.text_w(label, F(14))
        c.rect((x1 + x2) / 2 - tw / 2 - 8, y - 26, tw + 16, 24, BG, None, 0, 6)
        c.text((x1 + x2) / 2, y - 14, label, F(14), TEXT if not ret else MUTED, "mm")

    frame(200, 840, "loop  every 5 s")
    msg(0, 1, 250, "GET /api/cluster", AMBER)
    msg(1, 2, 300, "list nodes + pods", GREEN)
    msg(2, 1, 350, "node + pod objects", GREEN, ret=True)
    msg(1, 0, 400, "JSON  {nodes, pods}", AMBER, ret=True)
    frame(430, 820, "alt  request OK", BLUE, divider=700, divlabel="else  timeout / HTTP error / bad JSON")
    msg(0, 3, 480, "ApplySuccess(snapshot)", BLUE)
    msg(3, 0, 530, "diff: added / removed / changed / moved", BLUE, ret=True)
    msg(0, 4, 580, "ClusterChanged(diff)  ->  spawn, despawn, recolour, relayout", BLUE)
    msg(0, 5, 640, "ClusterChanged  ->  pop / alarm / chime (one sound per update)", PINK)
    msg(0, 3, 750, "ApplyFailure(error)  ->  keep the last valid state", BLUE)
    msg(0, 5, 800, "SyncStatusChanged  ->  offline sound (once)", PINK)
    c.save("update-cycle.png")


# ------------------------------------------------------------------ 4. AR pipeline
def ar_pipeline():
    c = Canvas(1600, 600, "AR card recognition", "Pure C#, no external AR SDK  ·  about 4 ms per 480x270 webcam frame")
    y1 = 140
    steps = [("Webcam frame", "grey 480x270"), ("Adaptive threshold", "integral image"),
             ("Components", "connected regions"), ("Quad fit", "convex hull + frame band"),
             ("Homography", "unit square -> quad")]
    boxes = []
    for i, (t, s) in enumerate(steps):
        boxes.append(c.box(40 + i * 312, y1, 260, 96, t, s, PURPLE))
    for a, b in zip(boxes, boxes[1:]):
        c.arrow([R(a), L(b)], PURPLE)
    h = boxes[-1]

    y2 = 320
    smp = c.box(1288, y2, 260, 96, "Rectified sample", "24 x 24 pixels", PURPLE)
    ncc = c.box(900, y2, 300, 96, "Template match", "NCC vs 3 cards x 4 rotations", PURPLE)
    c.arrow([B(h), T(smp)], PURPLE)
    c.arrow([L(smp), R(ncc)], PURPLE)
    views = [("Kubernetes card", "cluster overview", GREEN), ("Node card", "nodes view", BLUE), ("Pod card", "pods view", BLUE)]
    for i, (t, s, col) in enumerate(views):
        b = c.box(40 + i * 280, 470, 250, 90, t, "-> " + s, col)
        c.arrow([(ncc[0], ncc[1] + 48), (B(b)[0], ncc[1] + 48), T(b)], col)
    place = c.box(900, 470, 300, 90, "Place cluster", "positioned + tilted on card", PURPLE)
    pose = c.box(1288, 470, 260, 90, "Pose", "K^-1 H decomposition", PURPLE)
    c.arrow([R(h), (1576, R(h)[1]), (1576, R(pose)[1]), R(pose)], PURPLE, dashed=True)
    c.arrow([L(pose), R(place)], PURPLE)
    c.save("ar-pipeline.png")


# ------------------------------------------------------------------ 5. cards -> views
def cards_to_views():
    rows = [("Card_Cluster.png", "view-cluster.png", "Kubernetes card", "full cluster: racks, pods, connections"),
            ("Card_Node.png", "view-nodes.png", "Node card", "nodes only, with status, CPU, memory, pod count"),
            ("Card_Pod.png", "view-pods.png", "Pod card", "pods only, enlarged, grouped by node")]
    c = Canvas(1600, 1900, "Three cards, three views",
               "Show a card to the webcam (Tab) - or press 1 / 2 / 3. Screenshots from the real 3-node RKE2 cluster.")
    for i, (card, shot, title, sub) in enumerate(rows):
        y = 130 + i * 590
        sw, sh = 1000, 540
        cimg = Image.open(os.path.join(ROOT, "Assets", "Cards", card)).convert("RGB").resize((260 * S, 260 * S), Image.LANCZOS)
        cy = y + (sh - 300) / 2
        c.img.paste(cimg, (60 * S, int(cy * S)))
        c.text(190, cy + 276, title, FB(17), TEXT, "ma")
        c.arrow([(350, y + sh / 2), (470, y + sh / 2)], BLUE, width=3)
        simg = Image.open(os.path.join(OUT, shot)).convert("RGB")
        W, H = simg.size  # centre crop without the HUD panels, same aspect as the frame
        cw = int(W * 0.66); ch = int(cw * sh / sw)
        x0 = (W - cw) // 2; y0 = min(int(H * 0.25), H - ch)
        simg = simg.crop((x0, y0, x0 + cw, y0 + ch)).resize((sw * S, sh * S), Image.LANCZOS)
        c.img.paste(simg, (510 * S, y * S))
        c.rect(510, y, sw, sh, None, mix(BLUE, BG, 0.6), 2, 6)
        c.text(1510, y + sh + 10, sub, F(15), MUTED, "ra")
    c.save("cards-to-views.png")


if __name__ == "__main__":
    overview()
    architecture()
    sequence()
    ar_pipeline()
    if all(os.path.exists(os.path.join(OUT, f)) for f in ("view-cluster.png", "view-nodes.png", "view-pods.png")):
        cards_to_views()
    else:
        print("skipped cards-to-views.png (screenshots missing in docs/images)")
