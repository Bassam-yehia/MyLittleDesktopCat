#!/usr/bin/env python3
"""
Deterministic 48x48 chibi pixel-art sprite generator for My Little Desktop Cat v5.0.
Generates 5 cohesive coats (Mochi, Oreo, Shadow, Miso, Snowball), each with
29 animation rows (384x1392 RGBA spritesheet.png + manifest.json).
Also builds zoomed contact sheets for mandatory visual inspection.
"""

from __future__ import annotations

import json
import math
import os
import sys
from pathlib import Path
from typing import Callable, Dict, List, Optional, Tuple

from PIL import Image, ImageDraw

RGBA = Tuple[int, int, int, int]
FW, FH = 48, 48
COLS = 12
ROWS = 36
GROUND_Y = 44  # Bottom fur row; outline rests at y=45 (3px from bottom edge).

# ---------------------------------------------------------------------------
# Color helpers
# ---------------------------------------------------------------------------

def hx(s: str, a: int = 255) -> RGBA:
    s = s.lstrip("#")
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), a)


# ---------------------------------------------------------------------------
# 5 Cohesive Coat Palettes (hue-shifted outlines, 3-tone ramps)
# ---------------------------------------------------------------------------

COATS: Dict[str, Dict] = {
    "Mochi": {
        "name": "Mochi (Orange Tabby)",
        "key": "Mochi",
        "outline": hx("#472419"),
        "base": hx("#EE8D3B"),
        "shade": hx("#C96528"),
        "hi": hx("#FFBE72"),
        "stripe": hx("#B24A1D"),
        "cream": hx("#FFF0DC"),
        "cream_shade": hx("#E6CCA9"),
        "belly": hx("#FFF3E4"),
        "ear_in": hx("#F29298"),
        "ear_in_dk": hx("#D66D77"),
        "nose": hx("#E57482"),
        "blush": hx("#F595A2", 205),
        "eye": hx("#2B231F"),
        "iris": hx("#5A9B59"),
        "iris_hi": hx("#96D68B"),
        "paw_pad": hx("#F0949E"),
        "tail_tip": hx("#B24A1D"),
        "chute_a": hx("#F26C5B"),
        "chute_a_sh": hx("#C94A3E"),
        "chute_a_hi": hx("#FF9A8B"),
        "chute_b": hx("#FFF1DC"),
        "chute_b_sh": hx("#DFC8A9"),
        "cord": hx("#5C3729"),
        "yarn": hx("#5AB2B8"),
        "yarn_hi": hx("#9BE1E6"),
        "yarn_sh": hx("#397D85"),
        "bfly_a": hx("#74B9FF"),
        "bfly_b": hx("#FFD466"),
        "pattern": "tabby",
    },
    "Oreo": {
        "name": "Oreo (Tuxedo)",
        "key": "Oreo",
        "outline": hx("#1C2230"),
        "base": hx("#373E4F"),
        "shade": hx("#262B38"),
        "hi": hx("#58627A"),
        "stripe": hx("#2A303E"),
        "cream": hx("#F5F7FA"),
        "cream_shade": hx("#CFD6E3"),
        "belly": hx("#F5F7FA"),
        "ear_in": hx("#EAA0AC"),
        "ear_in_dk": hx("#C77786"),
        "nose": hx("#E88196"),
        "blush": hx("#F09CB0", 190),
        "eye": hx("#1A2229"),
        "iris": hx("#3FB86A"),
        "iris_hi": hx("#8CE8A4"),
        "paw_pad": hx("#EEA0B0"),
        "tail_tip": hx("#F5F7FA"),
        "chute_a": hx("#47BA97"),
        "chute_a_sh": hx("#2E8F71"),
        "chute_a_hi": hx("#85DFC3"),
        "chute_b": hx("#F5F8FA"),
        "chute_b_sh": hx("#CDD8DF"),
        "cord": hx("#33404D"),
        "yarn": hx("#F27C8F"),
        "yarn_hi": hx("#FFB3C0"),
        "yarn_sh": hx("#C44F65"),
        "bfly_a": hx("#FFD166"),
        "bfly_b": hx("#FF8FA3"),
        "pattern": "tuxedo",
    },
    "Shadow": {
        "name": "Shadow (Black Cat)",
        "key": "Shadow",
        "outline": hx("#13101F"),
        "base": hx("#2E2B42"),
        "shade": hx("#201E30"),
        "hi": hx("#6A6791"),  # Moonlight rim highlight for readability on dark & light BG
        "stripe": hx("#222033"),
        "cream": hx("#3F3D59"),
        "cream_shade": hx("#2B293D"),
        "belly": hx("#393752"),
        "ear_in": hx("#A96B8C"),
        "ear_in_dk": hx("#824C6A"),
        "nose": hx("#D686A0"),
        "blush": hx("#D97A9D", 165),
        "eye": hx("#15111F"),
        "iris": hx("#F5BC38"),
        "iris_hi": hx("#FFEB85"),
        "paw_pad": hx("#9F6B8A"),
        "tail_tip": hx("#565378"),
        "chute_a": hx("#6B52AE"),
        "chute_a_sh": hx("#493582"),
        "chute_a_hi": hx("#9B82E0"),
        "chute_b": hx("#F2C95D"),
        "chute_b_sh": hx("#C99A32"),
        "cord": hx("#382C52"),
        "yarn": hx("#F2C95D"),
        "yarn_hi": hx("#FFEEA1"),
        "yarn_sh": hx("#B88924"),
        "bfly_a": hx("#C29BFF"),
        "bfly_b": hx("#FFE37A"),
        "pattern": "solid",
    },
    "Miso": {
        "name": "Miso (Calico)",
        "key": "Miso",
        "outline": hx("#452A24"),
        "base": hx("#FFF4E6"),
        "shade": hx("#E5D0B8"),
        "hi": hx("#FFFFFF"),
        "stripe": hx("#E67F3C"),   # Calico orange patch
        "patch_dk": hx("#543832"), # Calico espresso patch
        "cream": hx("#FFF4E6"),
        "cream_shade": hx("#E0C9AF"),
        "belly": hx("#FFF9F0"),
        "ear_in": hx("#F2A0A8"),
        "ear_in_dk": hx("#CF747E"),
        "nose": hx("#E5798B"),
        "blush": hx("#F59AA8", 205),
        "eye": hx("#2B1F1C"),
        "iris": hx("#8C5D3C"),
        "iris_hi": hx("#C79263"),
        "paw_pad": hx("#F29BA5"),
        "tail_tip": hx("#543832"),
        "chute_a": hx("#F28CA4"),
        "chute_a_sh": hx("#C9617B"),
        "chute_a_hi": hx("#FFB8C8"),
        "chute_b": hx("#FFF5E8"),
        "chute_b_sh": hx("#DFCBB4"),
        "cord": hx("#633D39"),
        "yarn": hx("#74B878"),
        "yarn_hi": hx("#B0E3B2"),
        "yarn_sh": hx("#4A854E"),
        "bfly_a": hx("#FFB3C6"),
        "bfly_b": hx("#90E0EF"),
        "pattern": "calico",
    },
    "Snowball": {
        "name": "Snowball (Cream Ragdoll)",
        "key": "Snowball",
        "outline": hx("#4C4352"),
        "base": hx("#FAF5EF"),
        "shade": hx("#DED3C8"),
        "hi": hx("#FFFFFF"),
        "stripe": hx("#B89F8B"),  # Toasted seal/taupe points
        "cream": hx("#FFFDF9"),
        "cream_shade": hx("#E3D8CC"),
        "belly": hx("#FFFFFF"),
        "ear_in": hx("#F2AEB8"),
        "ear_in_dk": hx("#D68995"),
        "nose": hx("#EB8DA0"),
        "blush": hx("#F7ABB8", 200),
        "eye": hx("#273047"),
        "iris": hx("#52A6EB"),
        "iris_hi": hx("#A3DCFF"),
        "paw_pad": hx("#F0A5B5"),
        "tail_tip": hx("#9E8371"),
        "chute_a": hx("#66B2F0"),
        "chute_a_sh": hx("#3D82BD"),
        "chute_a_hi": hx("#A3D4FC"),
        "chute_b": hx("#FFFFFF"),
        "chute_b_sh": hx("#D2DCE6"),
        "cord": hx("#4E5D70"),
        "yarn": hx("#F094B4"),
        "yarn_hi": hx("#FFC7DA"),
        "yarn_sh": hx("#BF6082"),
        "bfly_a": hx("#FF99B8"),
        "bfly_b": hx("#FFE07D"),
        "pattern": "ragdoll",
    },
}

# ---------------------------------------------------------------------------
# Manifest clip table (29 rows)
# ---------------------------------------------------------------------------

CLIPS: List[Tuple[str, int, float, bool]] = [
    ("idle_sit",        6,  5.0, True),   # 0
    ("idle_blink",      4,  8.5, False),  # 1
    ("idle_ear_twitch", 4,  8.0, False),  # 2
    ("idle_look",       5,  3.8, False),  # 3
    ("walk",           12, 12.0, True),   # 4  (12f true 4-beat lateral-sequence feline gait)
    ("run",             6, 12.5, True),   # 5
    ("jump",            5, 11.0, False),  # 6
    ("land",            4, 12.0, False),  # 7
    ("fall",            4,  9.0, True),   # 8
    ("stretch",         6,  5.5, False),  # 9
    ("sleep_curl",      4,  6.5, False),  # 10
    ("sleep_loop",      6,  2.8, True),   # 11
    ("wake_stretch",    6,  5.0, False),  # 12
    ("paw_play",        6, 10.5, True),   # 13
    ("picked_up",       4,  7.5, True),   # 14
    ("petted_happy",    6,  7.0, True),   # 15
    ("sit_groom",       6,  6.0, True),   # 16
    ("parachute_open",  4, 11.0, False),  # 17
    ("parachute_glide", 6,  7.5, True),   # 18
    ("parachute_land",  4, 10.5, False),  # 19
    ("pounce_crouch",   6, 10.0, True),   # 20
    ("icon_poke",       6,  8.5, True),   # 21
    ("peek_hide",       6,  5.5, True),   # 22
    ("loaf_sit",        6,  4.0, True),   # 23
    ("yawn",            6,  5.5, False),  # 24
    ("roll_belly",      8,  7.5, True),   # 25
    ("chase_butterfly", 6,  9.0, True),   # 26
    ("eat_treat",       6,  7.5, True),   # 27
    ("startle_hop",     5, 11.0, False),  # 28
    ("prowl_walk",     10,  8.5, True),   # 29 (v5.2 stealth stalking walk)
    ("greet_wave",      6,  7.5, True),   # 30 (v5.2 friendly welcome wave)
    ("meow_chat",       6,  7.0, True),   # 31 (v5.2 cute chirp + speech bubble)
    ("knead_biscuits",  8,  6.5, True),   # 32 (v5.2 rhythmic front-paw kneading)
    ("bring_gift",      6,  6.5, False),  # 33 (v5.2 proud tiny gift presentation)
    ("watch_work",      6,  4.5, True),   # 34 (v5.2 attentive study/work buddy)
    ("nuzzle_cheek",    6,  7.5, True),   # 35 (v5.2 affectionate cheek rub / head-bonk)
]


# ---------------------------------------------------------------------------
# Crisp Pixel Canvas with Automatic 1px Outline Support
# ---------------------------------------------------------------------------

class Canvas:
    def __init__(self, w: int = FW, h: int = FH):
        self.w = w
        self.h = h
        self.img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        self.px = self.img.load()

    def set(self, x: int, y: int, c: RGBA) -> None:
        if 0 <= x < self.w and 0 <= y < self.h:
            if c[3] == 255:
                self.px[x, y] = c
            elif c[3] > 0:
                dst = self.px[x, y]
                sa = c[3] / 255.0
                da = dst[3] / 255.0
                oa = sa + da * (1.0 - sa)
                if oa > 0:
                    r = int((c[0] * sa + dst[0] * da * (1.0 - sa)) / oa)
                    g = int((c[1] * sa + dst[1] * da * (1.0 - sa)) / oa)
                    b = int((c[2] * sa + dst[2] * da * (1.0 - sa)) / oa)
                    self.px[x, y] = (r, g, b, int(oa * 255))

    def get(self, x: int, y: int) -> RGBA:
        if 0 <= x < self.w and 0 <= y < self.h:
            return self.px[x, y]
        return (0, 0, 0, 0)

    def rect(self, x0: int, y0: int, x1: int, y1: int, c: RGBA) -> None:
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.set(x, y, c)

    def ellipse(self, cx: float, cy: float, rx: float, ry: float, c: RGBA) -> None:
        if rx <= 0 or ry <= 0:
            return
        for y in range(int(math.floor(cy - ry)) - 1, int(math.ceil(cy + ry)) + 2):
            for x in range(int(math.floor(cx - rx)) - 1, int(math.ceil(cx + rx)) + 2):
                dx = (x - cx) / rx
                dy = (y - cy) / ry
                if dx * dx + dy * dy <= 1.0:
                    self.set(x, y, c)

    def rounded_box(self, x0: int, y0: int, x1: int, y1: int, c: RGBA, cut_corners: bool = True) -> None:
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                if cut_corners and (x == x0 or x == x1) and (y == y0 or y == y1):
                    continue
                self.set(x, y, c)

    def line(self, x0: int, y0: int, x1: int, y1: int, c: RGBA) -> None:
        # Bresenham integer line (crisp pixel art, zero AA)
        dx = abs(x1 - x0)
        dy = -abs(y1 - y0)
        sx = 1 if x0 < x1 else -1
        sy = 1 if y0 < y1 else -1
        err = dx + dy
        x, y = x0, y0
        while True:
            self.set(x, y, c)
            if x == x1 and y == y1:
                break
            e2 = 2 * err
            if e2 >= dy:
                err += dy
                x += sx
            if e2 <= dx:
                err += dx
                y += sy

    def thick_curve(self, pts: List[Tuple[int, int]], c: RGBA, radius: int = 1) -> None:
        for i in range(len(pts) - 1):
            x0, y0 = pts[i]
            x1, y1 = pts[i + 1]
            steps = max(abs(x1 - x0), abs(y1 - y0), 1)
            for s in range(steps + 1):
                t = s / steps
                x = int(round(x0 + (x1 - x0) * t))
                y = int(round(y0 + (y1 - y0) * t))
                if radius <= 1:
                    self.set(x, y, c)
                    self.set(x + 1, y, c)
                    self.set(x, y + 1, c)
                else:
                    self.ellipse(x, y, radius, radius, c)

    def composite(self, other: "Canvas", dx: int = 0, dy: int = 0) -> None:
        for y in range(other.h):
            for x in range(other.w):
                c = other.get(x, y)
                if c[3] > 0:
                    self.set(x + dx, y + dy, c)

    def apply_outline(self, outline_color: RGBA) -> None:
        src = Image.new("RGBA", (self.w, self.h), (0, 0, 0, 0))
        src.paste(self.img)
        spx = src.load()
        to_draw = []
        for y in range(self.h):
            for x in range(self.w):
                if spx[x, y][3] == 0:
                    for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
                        if 0 <= nx < self.w and 0 <= ny < self.h and spx[nx, ny][3] == 255:
                            to_draw.append((x, y))
                            break
        for x, y in to_draw:
            self.px[x, y] = outline_color


def draw_shadow(bg: Canvas, cx: int = 24, y: int = 44, rx: int = 10) -> None:
    sh = hx("#141222", 72)
    sh_in = hx("#141222", 102)
    for x in range(cx - rx, cx + rx + 1):
        bg.set(x, y + 1, sh)
    for x in range(cx - rx + 2, cx + rx - 1):
        bg.set(x, y, sh_in)


# ---------------------------------------------------------------------------
# Coat-aware pixel primitives
# ---------------------------------------------------------------------------

def coat_color(pal: Dict, role: str) -> RGBA:
    return pal[role]


def draw_ears(c: Canvas, pal: Dict, lx: int, ly: int, rx: int, ry: int,
              ear_tilt_l: int = 0, ear_tilt_r: int = 0, puff: bool = False) -> None:
    """Draws cute pointed pixel ears anchored at their bases (lx, ly) and (rx, ry)."""
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    ear_in = pal["ear_in"]
    ear_in_dk = pal["ear_in_dk"]

    l_col = base
    r_col = base
    if pat == "calico":
        l_col = pal["stripe"]     # Orange left ear
        r_col = pal["patch_dk"]   # Espresso right ear
    elif pat == "ragdoll":
        l_col = pal["stripe"]
        r_col = pal["stripe"]

    # Left ear
    h = 6 if puff else 5
    for row in range(h):
        y = ly - row
        x_shift = -ear_tilt_l if row >= 3 else 0
        w = max(1, 5 - row)
        if row == 4 and h == 5:
            w = 1
        x0 = lx + x_shift
        for i in range(w):
            col = l_col
            if pat == "solid" and i == 0 and row >= 2:
                col = hi
            elif row == 0:
                col = shade if pat == "tuxedo" else l_col
            elif i == w - 1 and row < 3:
                col = hi if pat != "solid" else shade
            c.set(x0 + i, y, col)
        # Pink inner ear triangle
        if row in (1, 2) and w >= 3:
            c.set(x0 + 1, y, ear_in if row == 1 else ear_in_dk)
            if row == 1 and w >= 4:
                c.set(x0 + 2, y, ear_in)

    # Right ear
    for row in range(h):
        y = ry - row
        x_shift = ear_tilt_r if row >= 3 else 0
        w = max(1, 5 - row)
        x1 = rx + x_shift
        for i in range(w):
            col = r_col
            if pat == "solid" and i == 0 and row >= 2:
                col = hi
            elif i == 0 and row < 3 and pat != "calico":
                col = hi
            c.set(x1 - i, y, col)
        if row in (1, 2) and w >= 3:
            c.set(x1 - 1, y, ear_in if row == 1 else ear_in_dk)
            if row == 1 and w >= 4:
                c.set(x1 - 2, y, ear_in)


def draw_ears_profile(
    c: Canvas,
    pal: Dict,
    cx: int,
    cy: int,
    ear_tilt_l: int = 0,
    ear_tilt_r: int = 0,
    ear_back: bool = False,
) -> None:
    """
    Draws perspective-offset 3/4 profile ears facing right:
    - Far ear (front-right): tucked slightly smaller and darker behind forehead.
    - Near ear (back-left): fuller with crisp 2-tone pink inner ear.
    """
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    ear_in = pal["ear_in"]
    ear_in_dk = pal["ear_in_dk"]

    near_col = base
    far_col = shade if pat != "calico" else pal["patch_dk"]
    if pat == "calico":
        near_col = pal["stripe"]
    elif pat == "ragdoll":
        near_col = pal["stripe"]
        far_col = pal["stripe"]
    elif pat == "solid":
        far_col = shade

    # Far ear (front-right, slightly tucked & shorter for 3/4 depth)
    far_h = 3 if ear_back else 4
    far_base_x = cx + 2
    far_base_y = cy - 4
    for row in range(far_h):
        y = far_base_y - row
        x_shift = (-1 if ear_back else 0) + (ear_tilt_r if row >= 2 else 0)
        w = max(1, 4 - row)
        x0 = far_base_x + x_shift
        for i in range(w):
            col = far_col
            if row == 0 and pat == "solid":
                col = base
            c.set(x0 + i, y, col)
        if row == 1 and w >= 3:
            c.set(x0 + 1, y, ear_in_dk)

    # Near ear (back-left, fuller and angled forward-upward, or tilted back)
    near_h = 4 if ear_back else 5
    near_base_x = cx - 6
    near_base_y = cy - 4
    for row in range(near_h):
        y = near_base_y - row
        tilt = -1 if ear_back else (1 if row >= 3 else 0)
        x_shift = (tilt - ear_tilt_l) if ear_back else (tilt + (-ear_tilt_l if row >= 3 else 0))
        w = max(1, 5 - row)
        if row == near_h - 1:
            w = 1
        x0 = near_base_x + x_shift
        for i in range(w):
            col = near_col
            if pat == "solid" and i == 0 and row >= 1:
                col = hi
            elif i == 0 and row >= 1 and pat != "calico":
                col = hi if pat != "ragdoll" else near_col
            elif i == w - 1 and row < 3 and pat != "solid":
                col = shade if pat not in ("calico", "ragdoll") else near_col
            c.set(x0 + i, y, col)
        if row in (1, 2) and w >= 3:
            c.set(x0 + 1, y, ear_in if row == 1 else ear_in_dk)
            if row == 1 and w >= 4:
                c.set(x0 + 2, y, ear_in)


def draw_head(
    c: Canvas,
    pal: Dict,
    cx: int,
    cy: int,
    eye_mode: str = "open",
    look_dx: int = 0,
    look_dy: int = 0,
    blush: bool = False,
    ear_tilt_l: int = 0,
    ear_tilt_r: int = 0,
    profile: bool = False,
    facing_mouth: str = "w",
    mouth_open: bool = False,
    ear_back: bool = False,
) -> None:
    """
    Draws a charming 18x13 (front/3q) or sculpted 3/4 side-walking cat head centered at (cx, cy).
    """
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    cream = pal["cream"]
    stripe = pal["stripe"]
    nose = pal["nose"]
    eye_col = pal["eye"]
    iris = pal["iris"]
    iris_hi = pal["iris_hi"]
    white = (255, 255, 255, 255)

    if profile:
        # 3/4 side-walking head facing right: sculpted cranium + soft projecting muzzle
        rx, ry = 7.1, 5.7
        draw_ears_profile(c, pal, cx, cy, ear_tilt_l=ear_tilt_l, ear_tilt_r=ear_tilt_r, ear_back=ear_back)

        head_mask = set()
        for y in range(cy - 6, cy + 7):
            for x in range(cx - 8, cx + 10):
                dx = (x - cx) / rx
                dy = (y - cy) / ry
                in_cranium = (dx * dx + dy * dy <= 1.0)
                sdx = (x - (cx + 5.2)) / 2.9
                sdy = (y - (cy + 2.5)) / 2.1
                in_snout = (sdx * sdx + sdy * sdy <= 1.0) and (y >= cy + 1) and (y <= cy + 4)
                if in_cranium or in_snout:
                    head_mask.add((x, y))
                    col = base
                    if dy < -0.52 and in_cranium:
                        col = hi
                    elif (dy > 0.56 and in_cranium) or (dx < -0.62 and dy > -0.1):
                        col = shade
                    elif in_snout and y == cy + 4 and x >= cx + 5:
                        col = shade
                    c.set(x, y, col)

        # Soft near-cheek fluff on back-left cheek only (no symmetric bump on snout side)
        cheek_col = shade if pat not in ("calico", "ragdoll") else base
        c.set(cx - 7, cy + 1, cheek_col)
        c.set(cx - 7, cy + 2, shade if pat != "calico" else base)
        head_mask.add((cx - 7, cy + 1))
        head_mask.add((cx - 7, cy + 2))

        def fill_masked_ellipse(ecx: float, ecy: float, erx: float, ery: float, col: RGBA) -> None:
            for y in range(int(math.floor(ecy - ery)) - 1, int(math.ceil(ecy + ery)) + 2):
                for x in range(int(math.floor(ecx - erx)) - 1, int(math.ceil(ecx + erx)) + 2):
                    if (x, y) in head_mask:
                        if ((x - ecx) / erx) ** 2 + ((y - ecy) / ery) ** 2 <= 1.0:
                            c.set(x, y, col)

        # Coat-accurate 3/4 markings (clipped cleanly inside head_mask)
        if pat == "tabby":
            # Forehead M shifted toward brow
            for mx in (cx - 1, cx + 1, cx + 3):
                for my in (cy - 5, cy - 4):
                    if (mx, my) in head_mask:
                        c.set(mx, my, stripe)
            for mx in (cx, cx + 2):
                if (mx, cy - 3) in head_mask:
                    c.set(mx, cy - 3, stripe)
            # Near cheek stripes only
            if (cx - 6, cy + 1) in head_mask:
                c.set(cx - 6, cy + 1, stripe)
            if (cx - 5, cy + 2) in head_mask:
                c.set(cx - 5, cy + 2, stripe)
            fill_masked_ellipse(cx + 4.3, cy + 3.0, 3.6, 2.1, cream)
        elif pat == "tuxedo":
            fill_masked_ellipse(cx + 4.3, cy + 3.0, 3.6, 2.1, cream)
            for y in range(cy, cy + 3):
                for x in range(cx + 3, cx + 5):
                    if (x, y) in head_mask:
                        c.set(x, y, cream)
            if (cx + 3, cy - 1) in head_mask:
                c.set(cx + 3, cy - 1, cream)
        elif pat == "solid":
            # Moonlight rim along top-left crown for crisp dark-background contrast
            for x in range(cx - 4, cx + 2):
                if (x, cy - 5) in head_mask:
                    c.set(x, cy - 5, hi)
            for x in range(cx - 5, cx - 1):
                if (x, cy - 4) in head_mask:
                    c.set(x, cy - 4, hi)
        elif pat == "calico":
            for (x, y) in head_mask:
                if x <= cx and y <= cy and (x + y < cx + cy - 2):
                    c.set(x, y, stripe)
                elif x >= cx + 2 and y <= cy - 1 and (x - cx) + (cy - y) > 4:
                    c.set(x, y, pal["patch_dk"])
            fill_masked_ellipse(cx + 4.3, cy + 3.0, 3.5, 2.0, pal["belly"])
        elif pat == "ragdoll":
            fill_masked_ellipse(cx + 3.2, cy + 1.1, 4.3, 2.3, pal["cream_shade"])
            for x in range(cx - 4, cx - 1):
                if (x, cy - 4) in head_mask:
                    c.set(x, cy - 4, hi)
            fill_masked_ellipse(cx + 4.3, cy + 3.0, 3.3, 2.0, pal["belly"])

        # Expressive 3/4 eyes: full near eye (3px wide) + foreshortened far eye (2px wide)
        ey = cy + look_dy
        nx_eye = cx + 1  # near eye spans cx .. cx+2
        fx_eye = cx + 5  # far eye spans cx+5 .. cx+6

        if eye_mode == "open":
            c.rect(nx_eye - 1, ey - 1, nx_eye + 1, ey + 1, eye_col)
            c.set(nx_eye - 1, ey + 1, iris)
            c.set(nx_eye, ey + 1, iris)
            c.set(nx_eye + 1, ey + 1, iris_hi)
            c.set(nx_eye - 1, ey - 1, white)

            c.rect(fx_eye, ey - 1, fx_eye + 1, ey + 1, eye_col)
            c.set(fx_eye, ey + 1, iris)
            c.set(fx_eye + 1, ey + 1, iris_hi)
            c.set(fx_eye, ey - 1, white)
        elif eye_mode == "wide":
            c.rect(nx_eye - 1, ey - 2, nx_eye + 1, ey + 1, eye_col)
            c.set(nx_eye - 1, ey + 1, iris)
            c.set(nx_eye, ey + 1, iris)
            c.set(nx_eye + 1, ey + 1, iris_hi)
            c.set(nx_eye - 1, ey - 1, white)
            c.set(nx_eye + 1, ey - 2, white)

            c.rect(fx_eye, ey - 2, fx_eye + 1, ey + 1, eye_col)
            c.set(fx_eye, ey + 1, iris)
            c.set(fx_eye + 1, ey + 1, iris_hi)
            c.set(fx_eye, ey - 1, white)
        elif eye_mode == "half":
            c.rect(nx_eye - 1, ey, nx_eye + 1, ey + 1, eye_col)
            c.set(nx_eye, ey + 1, iris)
            c.line(nx_eye - 1, ey - 1, nx_eye + 1, ey - 1, pal["outline"])
            c.set(nx_eye - 1, ey, white)

            c.rect(fx_eye, ey, fx_eye + 1, ey + 1, eye_col)
            c.set(fx_eye, ey + 1, iris)
            c.line(fx_eye, ey - 1, fx_eye + 1, ey - 1, pal["outline"])
            c.set(fx_eye, ey, white)
        elif eye_mode == "blink":
            c.line(nx_eye - 1, ey + 1, nx_eye + 1, ey + 1, pal["outline"])
            c.line(fx_eye, ey + 1, fx_eye + 1, ey + 1, pal["outline"])
        elif eye_mode == "happy":
            c.set(nx_eye - 1, ey + 1, pal["outline"])
            c.set(nx_eye, ey, pal["outline"])
            c.set(nx_eye + 1, ey + 1, pal["outline"])
            c.set(fx_eye, ey, pal["outline"])
            c.set(fx_eye + 1, ey + 1, pal["outline"])
        elif eye_mode == "sleep":
            c.set(nx_eye - 1, ey, pal["outline"])
            c.set(nx_eye, ey + 1, pal["outline"])
            c.set(nx_eye + 1, ey, pal["outline"])
            c.set(fx_eye, ey + 1, pal["outline"])
            c.set(fx_eye + 1, ey, pal["outline"])
        elif eye_mode == "squint":
            c.set(nx_eye - 1, ey - 1, pal["outline"])
            c.set(nx_eye, ey, pal["outline"])
            c.set(nx_eye - 1, ey + 1, pal["outline"])
            c.set(fx_eye + 1, ey - 1, pal["outline"])
            c.set(fx_eye, ey, pal["outline"])
            c.set(fx_eye + 1, ey + 1, pal["outline"])

        # Soft cheek blush
        if blush:
            c.set(cx - 1, cy + 2, pal["blush"])
            c.set(cx, cy + 2, pal["blush"])

        # Pink nose at snout tip + gentle upturned smile (never a frown)
        ny = cy + 2
        c.set(cx + 4, ny, nose)
        c.set(cx + 5, ny, nose)
        if mouth_open:
            c.rect(cx + 3, ny + 1, cx + 5, ny + 2, hx("#6B2434"))
            c.set(cx + 4, ny + 2, hx("#F2798F"))
            c.set(cx + 3, ny + 1, white)
        elif facing_mouth == "w":
            c.set(cx + 3, ny + 1, pal["outline"])
            c.set(cx + 4, ny + 2, pal["outline"])
            c.set(cx + 5, ny + 1, pal["outline"])
        elif facing_mouth == "o":
            c.set(cx + 4, ny + 1, hx("#D45A72"))
            c.set(cx + 5, ny + 1, hx("#D45A72"))
        return

    rx = 8.4
    ry = 6.2

    # Ears behind head silhouette
    elx = cx - 7
    erx = cx + 7
    ey = cy - 4
    if ear_back:
        draw_ears(c, pal, elx - 1, ey + 1, erx + 1, ey + 1, ear_tilt_l=1, ear_tilt_r=1)
    else:
        draw_ears(c, pal, elx, ey, erx, ey, ear_tilt_l=ear_tilt_l, ear_tilt_r=ear_tilt_r)

    # Head base + 3-tone shading
    for y in range(cy - 6, cy + 7):
        for x in range(cx - 9, cx + 10):
            dx = (x - cx) / rx
            dy = (y - cy) / ry
            d2 = dx * dx + dy * dy
            if d2 <= 1.0:
                col = base
                if dy < -0.52:
                    col = hi
                elif dy > 0.56 or (dx < -0.68 and dy > 0.0):
                    col = shade
                # Cheek fluff widening
                c.set(x, y, col)
    # Extra cute cheek fluff pixels
    c.set(cx - 8, cy + 2, shade if pat != "calico" else base)
    c.set(cx + 8, cy + 2, base)

    # Coat markings on head
    if pat == "tabby":
        # Forehead tabby M
        for mx in (cx - 2, cx, cx + 2):
            c.set(mx, cy - 5, stripe)
            c.set(mx, cy - 4, stripe)
        c.set(cx - 1, cy - 3, stripe)
        c.set(cx + 1, cy - 3, stripe)
        # Side cheek stripes
        c.set(cx - 7, cy + 1, stripe)
        c.set(cx - 6, cy + 2, stripe)
        c.set(cx + 7, cy + 1, stripe)
        c.set(cx + 6, cy + 2, stripe)
        # Soft cream muzzle
        c.ellipse(cx, cy + 3.2, 4.0, 2.3, cream)
    elif pat == "tuxedo":
        # Crisp white muzzle & inverted V chin/nose bridge
        mx = cx
        c.ellipse(mx, cy + 3.3, 4.2, 2.4, cream)
        c.rect(mx - 1, cy + 0, mx + 1, cy + 2, cream)
        c.set(mx, cy - 1, cream)
    elif pat == "solid":
        # Subtle moonlight sheen along crown & ear side
        c.rect(cx - 4, cy - 5, cx + 1, cy - 5, hi)
        c.rect(cx - 5, cy - 4, cx - 2, cy - 4, hi)
    elif pat == "calico":
        # Orange left forehead patch, espresso right crown patch
        for y in range(cy - 6, cy + 1):
            for x in range(cx - 8, cx - 1):
                if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0 and (x + y < cx + cy - 3):
                    c.set(x, y, stripe)
        for y in range(cy - 6, cy + 0):
            for x in range(cx + 2, cx + 9):
                if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0 and (x - cx) + (cy - y) > 4:
                    c.set(x, y, pal["patch_dk"])
        c.ellipse(cx, cy + 3.2, 3.6, 2.2, pal["belly"])
    elif pat == "ragdoll":
        # Soft toasted mask around eyes/nose
        c.ellipse(cx, cy + 1.5, 4.6, 2.5, pal["cream_shade"])
        c.set(cx - 4, cy - 4, pal["hi"])
        c.set(cx - 3, cy - 4, pal["hi"])
        c.ellipse(cx, cy + 3.4, 3.2, 2.0, pal["belly"])

    # Eyes
    ex_list = [cx - 4 + look_dx, cx + 3 + look_dx]
    ey_base = cy + look_dy
    nx = cx + look_dx

    for idx, ex in enumerate(ex_list):
        ey = ey_base
        if eye_mode == "open":
            # Crisp 3x3 expressive eye with iris & white catchlight
            c.rect(ex - 1, ey - 1, ex + 1, ey + 1, eye_col)
            c.set(ex - 1, ey + 1, iris)
            c.set(ex, ey + 1, iris)
            c.set(ex + 1, ey + 1, iris_hi)
            c.set(ex - 1, ey - 1, white)  # Catchlight!
        elif eye_mode == "wide":
            # Dilated excited/pounce eyes (3x4 with sparkle)
            c.rect(ex - 1, ey - 2, ex + 1, ey + 1, eye_col)
            c.set(ex - 1, ey + 1, iris)
            c.set(ex + 1, ey + 1, iris_hi)
            c.set(ex - 1, ey - 1, white)
            c.set(ex + 1, ey - 2, white)
        elif eye_mode == "blink":
            c.line(ex - 1, ey + 1, ex + 1, ey + 1, pal["outline"])
        elif eye_mode == "half":
            c.rect(ex - 1, ey, ex + 1, ey + 1, eye_col)
            c.set(ex, ey + 1, iris)
            c.line(ex - 1, ey - 1, ex + 1, ey - 1, pal["outline"])
            c.set(ex - 1, ey, white)
        elif eye_mode == "happy":
            # Cute ^ ^ happy arc
            c.set(ex - 1, ey + 1, pal["outline"])
            c.set(ex, ey, pal["outline"])
            c.set(ex + 1, ey + 1, pal["outline"])
        elif eye_mode == "sleep":
            # Cozy curved closed lid
            c.set(ex - 1, ey, pal["outline"])
            c.set(ex, ey + 1, pal["outline"])
            c.set(ex + 1, ey, pal["outline"])
        elif eye_mode == "squint":
            # > < yawn/squeezed eyes
            if idx == 0:
                c.set(ex - 1, ey - 1, pal["outline"])
                c.set(ex, ey, pal["outline"])
                c.set(ex - 1, ey + 1, pal["outline"])
            else:
                c.set(ex + 1, ey - 1, pal["outline"])
                c.set(ex, ey, pal["outline"])
                c.set(ex + 1, ey + 1, pal["outline"])

    # Blush dots
    if blush:
        c.rect(cx - 6 + look_dx, cy + 2, cx - 5 + look_dx, cy + 2, pal["blush"])
        c.rect(cx + 4 + look_dx, cy + 2, cx + 5 + look_dx, cy + 2, pal["blush"])

    # Nose
    ny = cy + 2
    c.set(nx - 1, ny, nose)
    c.set(nx, ny, nose)
    if mouth_open:
        # Cute wide kitty yawn!
        c.rect(nx - 2, ny + 1, nx + 1, ny + 4, hx("#6B2434"))
        c.rect(nx - 1, ny + 2, nx + 0, ny + 4, hx("#F2798F"))
        c.set(nx - 2, ny + 1, (255, 255, 255, 255))  # tiny fang
        c.set(nx + 1, ny + 1, (255, 255, 255, 255))
    elif facing_mouth == "w":
        # Sweet tiny smiling cat mouth (center dips down slightly, corners lift up!)
        c.set(nx - 2, ny + 1, pal["outline"])
        c.set(nx - 1, ny + 2, pal["outline"])
        c.set(nx, ny + 2, pal["outline"])
        c.set(nx + 1, ny + 1, pal["outline"])
    elif facing_mouth == "o":
        c.set(nx - 1, ny + 1, hx("#D45A72"))
        c.set(nx, ny + 1, hx("#D45A72"))


def draw_tail(c: Canvas, pal: Dict, pts: List[Tuple[int, int]], puffed: bool = False) -> None:
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    stripe = pal["stripe"]
    tip = pal.get("tail_tip", base)
    r = 2 if puffed else 1

    c.thick_curve(pts, base, radius=r)
    # Stripes/tip
    if pat == "tabby" and len(pts) >= 2:
        for i in range(1, len(pts) - 1):
            x, y = pts[i]
            c.set(x, y, stripe)
    if pat in ("tuxedo", "calico", "ragdoll", "solid", "tabby"):
        tx, ty = pts[-1]
        c.ellipse(tx + 0.5, ty + 0.5, 1.3 if puffed else 0.9, 1.3 if puffed else 0.9, tip)
    # Subtle underside shade
    if len(pts) >= 2:
        mx, my = pts[1]
        c.set(mx, my + 1, shade if pat != "solid" else pal["hi"])


def draw_sitting_body(
    c: Canvas,
    pal: Dict,
    cx: int,
    bottom_y: int,
    squash_x: float = 1.0,
    squash_y: float = 1.0,
    tail_phase: int = 0,
    raise_paw: Optional[str] = None,  # "left", "right", "forward", None
    lean_x: int = 0,
) -> None:
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    belly = pal["belly"]
    stripe = pal["stripe"]

    # Tail behind torso (sways gracefully outward left — NEVER crosses across face/ear!)
    tx_off = [-3, -2, 0, 1, 0, -2][tail_phase % 6]
    ty_off = [0, -1, -1, 0, -1, -1][tail_phase % 6]
    tail_pts = [
        (cx - 5, bottom_y - 3),
        (cx - 10 + tx_off // 2, bottom_y - 6),
        (cx - 12 + tx_off, bottom_y - 12 + ty_off),
        (cx - 10 + tx_off, bottom_y - 15 + ty_off),
    ]
    draw_tail(c, pal, tail_pts)

    # Torso oval
    rx = 6.8 * squash_x
    ry = 6.4 * squash_y
    bcy = bottom_y - ry
    for y in range(int(bcy - ry) - 1, bottom_y + 1):
        for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
            dx = (x - (cx + lean_x * 0.4)) / rx
            dy = (y - bcy) / ry
            if dx * dx + dy * dy <= 1.0:
                col = base
                if dx < -0.55 or dy > 0.65:
                    col = shade
                elif dx > 0.35 and dy < -0.25:
                    col = hi
                c.set(x, y, col)

    # Coat markings on body
    if pat == "tabby":
        c.rect(cx - 6, bottom_y - 8, cx - 4, bottom_y - 8, stripe)
        c.rect(cx - 6, bottom_y - 5, cx - 5, bottom_y - 5, stripe)
    elif pat == "calico":
        c.ellipse(cx - 4, bottom_y - 7, 2.8, 2.6, stripe)
        c.ellipse(cx + 4, bottom_y - 5, 2.0, 2.2, pal["patch_dk"])

    # Soft chest/belly bib
    c.ellipse(cx + lean_x // 2, bottom_y - 5.2, 3.6 * squash_x, 4.4 * squash_y, belly)

    # Front paws
    paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else base)
    # Left paw
    if raise_paw == "left":
        c.rounded_box(cx - 4, bottom_y - 8, cx - 2, bottom_y - 5, paw_col)
        c.set(cx - 3, bottom_y - 7, pal["paw_pad"])
    else:
        c.rounded_box(cx - 5, bottom_y - 2, cx - 2, bottom_y, paw_col, cut_corners=False)
        c.set(cx - 5, bottom_y, shade if pat == "solid" else pal["cream_shade"])

    # Right paw
    if raise_paw == "right":
        c.rounded_box(cx + 2, bottom_y - 8, cx + 4, bottom_y - 5, paw_col)
        c.set(cx + 3, bottom_y - 7, pal["paw_pad"])
    elif raise_paw == "forward":
        # Reaching rightwards (for paw_play / icon_poke!)
        c.rounded_box(cx + 5, bottom_y - 7, cx + 11, bottom_y - 5, paw_col)
        c.set(cx + 10, bottom_y - 5, pal["paw_pad"])
    else:
        c.rounded_box(cx + 1, bottom_y - 2, cx + 4, bottom_y, paw_col, cut_corners=False)
        c.set(cx + 4, bottom_y, shade if pat == "solid" else pal["cream_shade"])


def draw_emote_heart(c: Canvas, x: int, y: int, col: RGBA = hx("#F76D8E")) -> None:
    hi = hx("#FFB8C9")
    for dx, dy in ((-2, 0), (-1, 0), (1, 0), (2, 0), (-2, 1), (-1, 1), (0, 1), (1, 1), (2, 1),
                   (-1, 2), (0, 2), (1, 2), (0, 3)):
        c.set(x + dx, y + dy, col)
    c.set(x - 1, y, hi)


def draw_emote_sparkle(c: Canvas, x: int, y: int, col: RGBA = hx("#FFE066")) -> None:
    c.set(x, y, (255, 255, 255, 255))
    c.set(x - 1, y, col)
    c.set(x + 1, y, col)
    c.set(x, y - 1, col)
    c.set(x, y + 1, col)


def draw_emote_z(c: Canvas, x: int, y: int, big: bool = False, col: RGBA = hx("#69A7F5")) -> None:
    ol = hx("#2C4E8A")
    if not big:
        for dx, dy in ((0, 0), (1, 0), (2, 0), (2, 1), (1, 2), (0, 3), (1, 3), (2, 3)):
            c.set(x + dx, y + dy, col)
        c.set(x + 1, y + 1, ol)
    else:
        for dx in range(4):
            c.set(x + dx, y, col)
            c.set(x + dx, y + 4, col)
        c.set(x + 3, y + 1, col)
        c.set(x + 2, y + 2, col)
        c.set(x + 1, y + 3, col)
        c.set(x, y + 4, ol)


def draw_emote_question(c: Canvas, x: int, y: int, col: RGBA = hx("#F7B84B")) -> None:
    for dx, dy in ((0, 0), (1, 0), (2, 0), (3, 1), (2, 2), (1, 3), (1, 5)):
        c.set(x + dx, y + dy, col)


def draw_emote_bang(c: Canvas, x: int, y: int, col: RGBA = hx("#FF5A5F")) -> None:
    for dy in range(4):
        c.set(x, y + dy, col)
        c.set(x + 1, y + dy, col)
    c.set(x, y + 5, col)
    c.set(x + 1, y + 5, col)


def draw_yarn_ball(c: Canvas, pal: Dict, cx: int, cy: int) -> None:
    c.ellipse(cx, cy, 3.2, 3.0, pal["yarn"])
    c.set(cx - 1, cy - 2, pal["yarn_hi"])
    c.set(cx, cy - 2, pal["yarn_hi"])
    c.set(cx - 2, cy - 1, pal["yarn_hi"])
    c.set(cx + 1, cy + 1, pal["yarn_sh"])
    c.set(cx, cy + 2, pal["yarn_sh"])
    c.line(cx - 2, cy, cx + 2, cy - 1, pal["yarn_sh"])
    c.line(cx - 1, cy + 1, cx + 2, cy + 1, pal["yarn_hi"])


def draw_butterfly(c: Canvas, pal: Dict, cx: int, cy: int, wing_up: bool) -> None:
    a, b = pal["bfly_a"], pal["bfly_b"]
    dk = pal["outline"]
    c.set(cx, cy, dk)
    c.set(cx, cy + 1, dk)
    if wing_up:
        c.rect(cx - 3, cy - 2, cx - 1, cy, a)
        c.rect(cx + 1, cy - 2, cx + 3, cy, a)
        c.set(cx - 2, cy - 1, b)
        c.set(cx + 2, cy - 1, b)
    else:
        c.rect(cx - 3, cy, cx - 1, cy + 2, a)
        c.rect(cx + 1, cy, cx + 3, cy + 2, a)
        c.set(cx - 2, cy + 1, b)
        c.set(cx + 2, cy + 1, b)


def draw_fish_treat(c: Canvas, cx: int, cy: int, bitten: bool = False) -> None:
    body = hx("#69B4D8")
    hi = hx("#B2E3FA")
    sh = hx("#3E7FA3")
    if not bitten:
        c.ellipse(cx, cy, 4.0, 2.2, body)
        c.rect(cx - 2, cy - 1, cx + 1, cy - 1, hi)
        c.rect(cx - 2, cy + 1, cx + 1, cy + 1, sh)
        c.set(cx + 2, cy, hx("#1D2D3D"))  # eye
        # tail fin
        c.set(cx - 5, cy - 1, sh)
        c.set(cx - 5, cy + 1, sh)
        c.set(cx - 4, cy, body)
    else:
        # Half-eaten cute fish bone tail
        c.ellipse(cx - 1, cy, 2.4, 1.8, body)
        c.set(cx - 1, cy - 1, hi)
        c.set(cx - 4, cy - 1, sh)
        c.set(cx - 4, cy + 1, sh)
        c.set(cx - 3, cy, body)
        c.set(cx + 2, cy, hx("#F0E6DC"))


def draw_parachute_canopy(c: Canvas, pal: Dict, cx: int, top_y: int, width_rx: float, height_ry: float,
                          cat_anchor_x: int, cat_anchor_y: int, fold_frac: float = 0.0,
                          draw_cords: bool = True, cord_layer: Optional[Canvas] = None) -> None:
    """
    Draws a crisp striped dome canopy with scalloped hem and diagonal harness cords.
    Cords are rendered onto cord_layer (behind the cat!) so they NEVER cross the cat's face.
    fold_frac=0 is fully open; fold_frac=1 is collapsed flat.
    """
    a = pal["chute_a"]
    a_sh = pal["chute_a_sh"]
    a_hi = pal["chute_a_hi"]
    b = pal["chute_b"]
    b_sh = pal["chute_b_sh"]
    cord = pal["cord"]

    rx = max(3.5, width_rx * (1.0 - fold_frac * 0.55))
    ry = max(2.5, height_ry * (1.0 - fold_frac * 0.6))
    hem_y = int(round(top_y + ry))

    # Draw harness cords cleanly behind the cat onto cord_layer (connecting to raised paws!)
    if draw_cords and fold_frac < 0.75:
        target = cord_layer if cord_layer is not None else c
        left_x = int(round(cx - rx + 2))
        mid_l = int(round(cx - rx * 0.42))
        mid_r = int(round(cx + rx * 0.42))
        right_x = int(round(cx + rx - 2))
        target.line(left_x, hem_y, cat_anchor_x - 6, cat_anchor_y, cord)
        target.line(mid_l, hem_y, cat_anchor_x - 5, cat_anchor_y, cord)
        target.line(mid_r, hem_y, cat_anchor_x + 5, cat_anchor_y, cord)
        target.line(right_x, hem_y, cat_anchor_x + 6, cat_anchor_y, cord)

    # Dome shape with 5 alternating stripes + top highlight + scalloped rim
    canopy = Canvas()
    for y in range(max(1, top_y), min(FH - 1, hem_y + 1)):
        dy = (y - (top_y + ry)) / max(1.0, ry)
        for x in range(max(1, int(cx - rx - 1)), min(FW - 1, int(cx + rx + 2))):
            dx = (x - cx) / max(1.0, rx)
            if dx * dx + dy * dy <= 1.0:
                # 5 crisp vertical curved panels
                stripe_idx = int((dx + 1.0) * 2.5)
                is_a = (stripe_idx % 2 == 0)
                if dy < -0.58:
                    col = a_hi if is_a else b
                elif y == hem_y or (y == hem_y - 1 and (x % 3 == 0)):
                    col = a_sh if is_a else b_sh
                else:
                    col = a if is_a else b
                canopy.set(x, y, col)

    # Scalloped bottom bumps
    for sx in range(int(cx - rx + 2), int(cx + rx - 1), 5):
        canopy.set(sx, hem_y + 1, a_sh if ((sx // 5) % 2 == 0) else b_sh)
    # Little top finial nub
    canopy.set(cx, max(1, top_y - 1), a_hi)
    canopy.apply_outline(pal["outline"])
    c.composite(canopy)


def draw_dangling_cat(c: Canvas, pal: Dict, cx: int, top_y: int, kick_phase: int, happy: bool = True,
                      tilt_dx: int = 0) -> None:
    """Adorable dangling kitten used for picked_up and parachute glide."""
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    belly = pal["belly"]
    paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else base)

    # Kicking tail
    t_off = [-4, -1, 3, 1][kick_phase % 4]
    draw_tail(c, pal, [
        (cx - 2, top_y + 13),
        (cx - 6 + t_off // 2, top_y + 16),
        (cx - 5 + t_off, top_y + 19),
    ])

    # Stretched oval hanging torso
    c.ellipse(cx, top_y + 10.5, 4.8, 5.2, base)
    c.ellipse(cx, top_y + 11.2, 2.8, 3.6, belly)
    if pat == "tabby":
        c.set(cx - 4, top_y + 9, pal["stripe"])
        c.set(cx + 4, top_y + 9, pal["stripe"])
    elif pat == "calico":
        c.ellipse(cx - 3, top_y + 10, 2.0, 2.2, pal["stripe"])

    # Back dangling legs kicking playfully
    lk = [0, 2, 1, -1][kick_phase % 4]
    rk = [2, 0, -1, 1][kick_phase % 4]
    c.rounded_box(cx - 4, top_y + 14 + lk // 2, cx - 2, top_y + 17 + lk // 2, paw_col, cut_corners=False)
    c.rounded_box(cx + 2, top_y + 14 + rk // 2, cx + 4, top_y + 17 + rk // 2, paw_col, cut_corners=False)
    # Cute pink toe beans
    c.set(cx - 3, top_y + 16 + lk // 2, pal["paw_pad"])
    c.set(cx + 3, top_y + 16 + rk // 2, pal["paw_pad"])

    # Tiny raised front paws holding straps / flailing
    if happy:
        c.rounded_box(cx - 6, top_y + 6, cx - 4, top_y + 8, paw_col)
        c.rounded_box(cx + 4, top_y + 6, cx + 6, top_y + 8, paw_col)
    else:
        c.rounded_box(cx - 6, top_y + 9 + (kick_phase % 2), cx - 4, top_y + 11 + (kick_phase % 2), paw_col)
        c.rounded_box(cx + 4, top_y + 9 + ((kick_phase + 1) % 2), cx + 6, top_y + 11 + ((kick_phase + 1) % 2), paw_col)

    draw_head(
        c, pal, cx + tilt_dx, top_y + 1,
        eye_mode="happy" if happy else "wide",
        blush=happy,
        facing_mouth="w" if happy else "o",
        ear_tilt_l=-1 if happy else 0,
        ear_tilt_r=-1 if happy else 0,
    )


def draw_articulated_leg(
    c: Canvas,
    hip_x: int,
    hip_y: int,
    paw_x: int,
    paw_y: int,
    bend_dx: int,
    upper_col: RGBA,
    paw_col: RGBA,
    paw_pose: str = "planted",
) -> None:
    """
    Draws a 2px-thick articulated limb through a knee/elbow joint down to a soft paw foot.
    paw_pose: "planted" | "pushoff" | "tuck" | "reach"
    """
    mid_x = int(round((hip_x + paw_x) * 0.5 + bend_dx))
    mid_y = int(round((hip_y + paw_y) * 0.5))

    for (x0, y0, x1, y1) in ((hip_x, hip_y, mid_x, mid_y), (mid_x, mid_y, paw_x, paw_y)):
        steps = max(abs(x1 - x0), abs(y1 - y0), 1)
        for s in range(steps + 1):
            t = s / steps
            x = int(round(x0 + (x1 - x0) * t))
            y = int(round(y0 + (y1 - y0) * t))
            c.set(x, y, upper_col)
            c.set(x + 1, y, upper_col)

    # Dainty articulated feline paw anchored at (paw_x, paw_y), pointing right
    if paw_pose == "pushoff":
        # Heel lifted 1px, toe tips pushing gently backward against the ground
        c.set(paw_x, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y, paw_col)
        c.set(paw_x + 2, paw_y, paw_col)
    elif paw_pose == "tuck":
        # Compact curled paw softly tucked beneath ankle at mid-swing peak
        c.set(paw_x, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y - 1, paw_col)
        c.set(paw_x, paw_y, paw_col)
        c.set(paw_x + 1, paw_y, paw_col)
    elif paw_pose == "reach":
        # Forward-extending paw angled toward soft heel/pad landing
        c.set(paw_x, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y, paw_col)
        c.set(paw_x + 2, paw_y, paw_col)
    else:
        # Planted flat 3px rounded feline paw flush on GROUND_Y
        c.set(paw_x, paw_y - 1, paw_col)
        c.set(paw_x + 1, paw_y - 1, paw_col)
        c.rect(paw_x, paw_y, paw_x + 2, paw_y, paw_col)


def draw_side_body(
    c: Canvas,
    pal: Dict,
    cx: int,
    bottom_y: int,
    leg_offsets: Tuple[int, int, int, int],  # (back_far, back_near, front_far, front_near) dx
    leg_lift: Tuple[int, int, int, int] = (0, 0, 0, 0),
    body_h: int = 7,
    body_w: int = 16,
    bob_y: int = 0,
    tail_wave: int = 0,
    head_dx: int = 9,
    head_dy: int = -11,
    eye_mode: str = "open",
    mouth: str = "w",
    mouth_open: bool = False,
    arched_back: bool = False,
    puffed_tail: bool = False,
    ear_back: bool = False,
    leg_bend: Tuple[int, int, int, int] = (0, 0, 0, 0),
    tail_pts: Optional[List[Tuple[int, int]]] = None,
    torso_tilt: float = 0.0,
    blush: bool = False,
    leg_paw_poses: Tuple[str, str, str, str] = ("planted", "planted", "planted", "planted"),
) -> None:
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    belly = pal["belly"]
    if pat in ("tabby", "tuxedo", "calico"):
        paw_near = pal["cream"]
        paw_far = pal["cream_shade"]
    elif pat == "ragdoll":
        paw_near = pal["stripe"]
        paw_far = pal["shade"]
    else:
        paw_near = base
        paw_far = shade

    by = bottom_y - 4 + bob_y
    half_w = body_w // 2

    # Tail behind rump
    tx0 = cx - half_w + 1
    ty0 = by - body_h + 3 + int(round(-torso_tilt * 0.5))
    if tail_pts is not None:
        pts = tail_pts
    elif arched_back:
        pts = [(tx0, ty0), (tx0 - 3, ty0 - 6), (tx0 - 1, ty0 - 12), (tx0 + 1, ty0 - 15)]
    else:
        pts = [
            (tx0, ty0),
            (tx0 - 5, ty0 - 3 + tail_wave),
            (tx0 - 7, ty0 - 8 + tail_wave),
            (tx0 - 5, ty0 - 11 + tail_wave),
        ]
    draw_tail(c, pal, pts, puffed=puffed_tail)

    # Far-side legs (indices 0 = back_far, 2 = front_far) drawn darker behind body
    hip_bk_y = by - 2 + int(round(-torso_tilt * 0.3))
    hip_fr_y = by - 2 + int(round(torso_tilt * 0.3))
    draw_articulated_leg(
        c, cx - half_w + 3, hip_bk_y,
        cx - half_w + 2 + leg_offsets[0], bottom_y - leg_lift[0],
        leg_bend[0], shade, paw_far, paw_pose=leg_paw_poses[0],
    )
    draw_articulated_leg(
        c, cx + half_w - 4, hip_fr_y,
        cx + half_w - 4 + leg_offsets[2], bottom_y - leg_lift[2],
        leg_bend[2], shade, paw_far, paw_pose=leg_paw_poses[2],
    )

    # Side torso oval with optional slight pitch tilt and arched back for startle_hop
    for y in range(by - body_h - 5, by + 4):
        for x in range(cx - half_w - 1, cx + half_w + 2):
            dx = (x - cx) / max(1.0, half_w)
            arch_shift = -3.2 * (1.0 - dx * dx) if arched_back else 0.0
            tilt_shift = dx * torso_tilt
            dy = (y - (by - body_h * 0.5 + arch_shift + tilt_shift)) / max(1.0, body_h * 0.55)
            if dx * dx + dy * dy <= 1.0:
                col = base
                if dy < -0.52:
                    col = hi
                elif dy > 0.58:
                    col = belly if pat in ("tabby", "tuxedo") else shade
                c.set(x, y, col)

    # Soft chest/neck fur bridge connecting front shoulder cleanly up to the head
    head_cx = cx + head_dx
    head_cy = by + head_dy
    neck_cx = cx + half_w - 1 + (head_dx - half_w) * 0.35
    neck_cy = (by - body_h * 0.55 + torso_tilt * 0.6 + head_cy + 3.0) * 0.5
    c.ellipse(neck_cx, neck_cy, 3.6, 3.2, belly if pat in ("tuxedo", "tabby") else base)
    c.ellipse(neck_cx - 0.8, neck_cy - 0.4, 2.8, 2.6, base)

    # Markings on side body
    if pat == "tabby":
        for sx in (cx - 4, cx, cx + 3):
            ts = int(round(((sx - cx) / max(1.0, half_w)) * torso_tilt))
            c.rect(sx, by - body_h + 1 + ts, sx + 1, by - body_h + 3 + ts, pal["stripe"])
    elif pat == "calico":
        c.ellipse(cx - 3, by - body_h + 2, 3.2, 2.4, pal["stripe"])
        c.ellipse(cx + 3, by - body_h + 3, 2.4, 2.0, pal["patch_dk"])
    elif pat == "tuxedo":
        c.ellipse(cx + 2, by - 1, 4.5, 1.8, belly)

    # Near-side legs (indices 1 = back_near, 3 = front_near)
    draw_articulated_leg(
        c, cx - half_w + 4, hip_bk_y,
        cx - half_w + 3 + leg_offsets[1], bottom_y - leg_lift[1],
        leg_bend[1], base, paw_near, paw_pose=leg_paw_poses[1],
    )
    draw_articulated_leg(
        c, cx + half_w - 3, hip_fr_y,
        cx + half_w - 3 + leg_offsets[3], bottom_y - leg_lift[3],
        leg_bend[3], base, paw_near, paw_pose=leg_paw_poses[3],
    )

    # Head in 3/4 profile facing right
    draw_head(
        c, pal, head_cx, head_cy,
        eye_mode=eye_mode, profile=True, facing_mouth=mouth,
        mouth_open=mouth_open, ear_back=ear_back, blush=blush,
    )


def draw_loaf_cat(c: Canvas, pal: Dict, cx: int, bottom_y: int, breathe: int = 0, tail_wag: int = 0,
                  eye_mode: str = "half", look_dx: int = 0, blush: bool = True,
                  ear_tilt_r: int = 0) -> None:
    """Super cozy tucked-paw bread loaf pose."""
    pat = pal["pattern"]
    base = pal["base"]
    shade = pal["shade"]
    hi = pal["hi"]
    stripe = pal["stripe"]

    # Wrapped tail along front/side
    tw = [0, 1, 2, 1, 0, -1][tail_wag % 6]
    draw_tail(c, pal, [(cx - 10, bottom_y - 2), (cx - 13, bottom_y - 3 + tw), (cx - 10, bottom_y - 5 + tw)])

    # Rounded loaf body
    rx = 11.2
    ry = 6.2 - breathe * 0.4
    cy = bottom_y - ry + 1
    for y in range(int(cy - ry) - 1, bottom_y + 1):
        for x in range(cx - 12, cx + 13):
            dx = (x - cx) / rx
            dy = (y - cy) / ry
            if dx * dx + dy * dy <= 1.0:
                col = base
                if dy < -0.55:
                    col = hi
                elif dy > 0.65:
                    col = shade
                c.set(x, y, col)

    if pat == "tabby":
        for sx in (cx - 6, cx - 2, cx + 2):
            c.rect(sx, bottom_y - 8, sx + 1, bottom_y - 5, stripe)
    elif pat == "calico":
        c.ellipse(cx - 5, bottom_y - 6, 3.6, 3.0, stripe)
        c.ellipse(cx + 3, bottom_y - 5, 3.0, 2.5, pal["patch_dk"])
    elif pat == "tuxedo":
        c.ellipse(cx + 4, bottom_y - 2, 3.8, 1.8, pal["belly"])

    # Tucked front paw hints
    paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else base)
    c.rect(cx + 2, bottom_y - 1, cx + 5, bottom_y, paw_col)
    c.rect(cx + 7, bottom_y - 1, cx + 9, bottom_y, paw_col)

    draw_head(c, pal, cx + 4, bottom_y - 9 + breathe, eye_mode=eye_mode, look_dx=look_dx,
              blush=blush, ear_tilt_r=ear_tilt_r)


# ---------------------------------------------------------------------------
# All 29 Animation Generators
# ---------------------------------------------------------------------------

def render_clip(clip_name: str, frame_count: int, pal: Dict) -> List[Image.Image]:
    frames: List[Image.Image] = []
    ol = pal["outline"]

    for f in range(frame_count):
        bg = Canvas()
        cat = Canvas()
        fx = Canvas()  # Props/emotes drawn cleanly on top

        if clip_name == "idle_sit":
            by = 1 if f in (2, 3) else 0
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            draw_head(cat, pal, 24, 26 + by, eye_mode="open")

        elif clip_name == "idle_blink":
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            mode = ("open", "half", "blink", "open")[f]
            draw_head(cat, pal, 24, 26, eye_mode=mode)

        elif clip_name == "idle_ear_twitch":
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            tl = (0, -1, 1, 0)[f]
            tr = (0, 1, -1, 0)[f]
            draw_head(cat, pal, 24, 26, ear_tilt_l=tl, ear_tilt_r=tr)

        elif clip_name == "idle_look":
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            ldx = (0, -1, -1, 1, 1)[f]
            draw_head(cat, pal, 24 + (1 if f >= 3 else (-1 if f in (1, 2) else 0)), 26, look_dx=ldx)

        elif clip_name == "walk":
            draw_shadow(bg, 24, 44, 11)
            # True 12-frame 4-beat lateral-sequence feline walk:
            # Hind-Left (far, 0) -> Front-Left (far, 3) -> Hind-Right (near, 6) -> Front-Right (near, 9)
            # Exactly 3 paws stay grounded while 1 paw swings forward; grounded paws glide -1 px/frame.
            def walk_leg(frame_idx: int, phase_off: int, is_back: bool) -> Tuple[int, int, int, str]:
                p = (frame_idx - phase_off) % 12
                if p == 0:
                    return (-3, 1, -1 if is_back else 1, "pushoff")
                if p == 1:
                    return (0, 3, -1 if is_back else 1, "tuck")
                if p == 2:
                    return (3, 1, 0 if is_back else 1, "reach")
                s = p - 3  # 0..8 grounded stance: exact -1 px/frame glide (+4 -> -4)
                return (4 - s, 0, 0, "planted")

            bf = walk_leg(f, 0, True)
            bn = walk_leg(f, 6, True)
            ff = walk_leg(f, 3, False)
            fn = walk_leg(f, 9, False)

            offsets = (bf[0], bn[0], ff[0], fn[0])
            lifts = (bf[1], bn[1], ff[1], fn[1])
            bends = (bf[2], bn[2], ff[2], fn[2])
            poses = (bf[3], bn[3], ff[3], fn[3])

            torso_tilt = (-0.40, -0.30, -0.10, 0.15, 0.35, 0.40, 0.40, 0.30, 0.10, -0.15, -0.35, -0.40)[f]
            bob_y = (0, 0, -1, 0, 0, -1, 0, 0, -1, 0, 0, -1)[f]

            # Phase-lagged upright S-wave tail counterbalance
            wave = (0, 1, 2, 2, 1, 0, -1, -2, -2, -1, 0, 0)
            w1 = wave[f]
            w2 = wave[(f - 2) % 12]
            w3 = wave[(f - 4) % 12]
            tx0 = 22 - 8 + 1  # 15
            ty0 = (GROUND_Y - 4 + bob_y) - 7 + 3 + int(round(-torso_tilt * 0.5))
            tail_pts = [
                (tx0, ty0),
                (tx0 - 4, ty0 - 4 + w1 // 2),
                (tx0 - 6 + w2 // 2, ty0 - 9 + w2 // 2),
                (tx0 - 4 + w3, ty0 - 13 + w3 // 2),
            ]

            draw_side_body(
                cat, pal, 22, GROUND_Y,
                offsets, lifts,
                bob_y=bob_y,
                head_dx=9, head_dy=-10 - bob_y,  # Feline-stabilized level head
                leg_bend=bends,
                tail_pts=tail_pts,
                torso_tilt=torso_tilt,
                leg_paw_poses=poses,
            )

        elif clip_name == "run":
            # Sleek 6-frame feline rotary gallop: push-off -> extend -> strike -> coil -> plant -> drive
            sh_rx = (11, 12, 11, 9, 10, 11)[f]
            draw_shadow(bg, 23, 44, sh_rx)
            cycle = [
                # (leg_offsets, leg_lift, leg_bend, bob_y, body_w, body_h, tilt, head_dx, head_dy)
                ((-5, -4,  5,  6), (1, 2, 2, 1), (-1, -1,  1,  1), -1, 18, 6, -0.6, 10,  -9),
                ((-6, -5,  6,  7), (3, 3, 3, 3), (-1, -1,  1,  1), -2, 19, 6, -0.4, 11,  -9),
                ((-2,  0,  4,  3), (2, 1, 0, 0), ( 0,  0,  1,  0),  0, 17, 7,  0.5,  9,  -8),
                (( 1,  2, -1,  0), (1, 0, 1, 2), ( 1,  1, -1, -1),  1, 15, 7,  0.6,  8,  -8),
                (( 3,  2, -1,  2), (0, 0, 2, 3), ( 1,  0,  0,  1),  0, 16, 7, -0.3,  9,  -9),
                ((-2, -1,  3,  5), (0, 1, 1, 2), (-1,  0,  1,  1), -1, 18, 6, -0.6, 10,  -9),
            ][f]
            tail_run = (0, -1, -2, -1, 0, 1)[f]
            tail_pts = [
                (22 - cycle[4] // 2 + 1, (GROUND_Y - 4 + cycle[3]) - cycle[5] + 3),
                (22 - cycle[4] // 2 - 5, (GROUND_Y - 4 + cycle[3]) - cycle[5] + 1 + tail_run),
                (22 - cycle[4] // 2 - 10, (GROUND_Y - 4 + cycle[3]) - cycle[5] + tail_run),
            ]
            draw_side_body(
                cat, pal, 22, GROUND_Y,
                cycle[0], cycle[1],
                body_h=cycle[5], body_w=cycle[4],
                bob_y=cycle[3], head_dx=cycle[7], head_dy=cycle[8],
                eye_mode="wide", leg_bend=cycle[2],
                tail_pts=tail_pts, torso_tilt=cycle[6],
            )

        elif clip_name == "jump":
            # Fixed framing: physics drives vertical arc (NO fake 11px sprite lift, NO floating shadow!)
            if f == 0:
                draw_shadow(bg, 22, 44, 10)
                draw_side_body(
                    cat, pal, 22, GROUND_Y, (-4, -3, 3, 4), (0, 0, 2, 3),
                    body_h=6, body_w=17, bob_y=1, head_dx=9, head_dy=-10,
                    eye_mode="wide", leg_bend=(-1, -1, 1, 1), torso_tilt=-1.2,
                )
            elif f == 1:
                draw_side_body(
                    cat, pal, 22, GROUND_Y - 2, (-5, -4, 4, 5), (2, 1, 4, 3),
                    body_h=6, body_w=17, head_dx=10, head_dy=-11,
                    eye_mode="wide", leg_bend=(-1, -1, 1, 1), torso_tilt=-1.4, tail_wave=1,
                )
            elif f == 2:
                draw_side_body(
                    cat, pal, 22, GROUND_Y - 3, (-4, -3, 3, 4), (2, 1, 2, 1),
                    body_h=6, body_w=16, head_dx=9, head_dy=-10,
                    eye_mode="wide", leg_bend=(-1, 0, 1, 1), torso_tilt=0.0, tail_wave=0,
                )
            elif f == 3:
                draw_side_body(
                    cat, pal, 22, GROUND_Y - 2, (-4, -3, 3, 4), (2, 2, 1, 0),
                    body_h=6, body_w=16, head_dx=9, head_dy=-9,
                    eye_mode="wide", leg_bend=(-1, -1, 1, 1), torso_tilt=1.0, tail_wave=-1,
                )
            else:
                draw_side_body(
                    cat, pal, 22, GROUND_Y - 1, (-3, -2, 2, 3), (1, 1, 0, 0),
                    body_h=6, body_w=16, head_dx=9, head_dy=-9,
                    eye_mode="open", leg_bend=(0, 0, 1, 0), torso_tilt=0.6, tail_wave=-1,
                )

        elif clip_name == "land":
            sx = (1.18, 1.08, 0.98, 1.0)[f]
            sy = (0.78, 0.90, 1.04, 1.0)[f]
            hy = (29, 27, 25, 26)[f]
            draw_shadow(bg, 24, 44, int(10 * sx))
            draw_sitting_body(cat, pal, 24, GROUND_Y, squash_x=sx, squash_y=sy, tail_phase=f)
            draw_head(cat, pal, 24, hy, eye_mode="blink" if f == 0 else "open")

        elif clip_name == "fall":
            # Anchored consistently at GROUND_Y - 3 (no vertical pop from jump, no ground shadow)
            w = (f % 2) * 2
            draw_side_body(
                cat, pal, 22, GROUND_Y - 3, (-4, -3, 4, 4), (2, 1 + w, 2, 3 - w // 2),
                body_h=6, body_w=16, tail_wave=-2 + w, head_dx=9, head_dy=-10,
                eye_mode="wide", mouth="o", leg_bend=(-1, 0, 1, 0),
            )

        elif clip_name == "stretch":
            draw_shadow(bg, 24, 44, 12)
            if f in (0, 5):
                draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
                draw_head(cat, pal, 24, 26)
            else:
                # Classic front-low bow, rump-high cat yoga stretch!
                dip = (2, 4, 4, 2)[f - 1]
                draw_side_body(cat, pal, 21, GROUND_Y, (-2, -1, 5, 6), (0, 0, 0, 0),
                               body_h=6, body_w=19, bob_y=-2, tail_wave=-4, head_dx=11, head_dy=-4 + dip // 2,
                               eye_mode="happy", mouth="w")

        elif clip_name == "sleep_curl":
            draw_shadow(bg, 24, 44, 10 + f)
            if f == 0:
                draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=0)
                draw_head(cat, pal, 24, 26, eye_mode="half")
            elif f == 1:
                draw_loaf_cat(cat, pal, 24, GROUND_Y, breathe=0, tail_wag=1, eye_mode="half")
            else:
                draw_loaf_cat(cat, pal, 24, GROUND_Y + 1, breathe=f - 1, tail_wag=2, eye_mode="sleep")

        elif clip_name == "sleep_loop":
            br = 1 if f in (2, 3, 4) else 0
            draw_shadow(bg, 24, 44, 13)
            draw_loaf_cat(cat, pal, 24, GROUND_Y + 1, breathe=br, tail_wag=f, eye_mode="sleep")
            # Rising floating pixel Zzz
            zy = 22 - (f * 2)
            draw_emote_z(fx, 33 + (f % 2), zy, big=(f >= 3))
            if f >= 2:
                draw_emote_z(fx, 29, zy + 7, big=False)

        elif clip_name == "wake_stretch":
            draw_shadow(bg, 24, 44, 12)
            if f in (0, 5):
                draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
                draw_head(cat, pal, 24, 26, eye_mode="half" if f == 0 else "open", blush=(f == 5))
            else:
                draw_side_body(cat, pal, 21, GROUND_Y, (-2, -1, 5, 6), body_h=6, body_w=19,
                               bob_y=-2, tail_wave=-3, head_dx=11, head_dy=-3, eye_mode="happy")
                if f in (2, 3):
                    draw_emote_sparkle(fx, 35, 19)

        elif clip_name == "paw_play":
            draw_shadow(bg, 22, 44, 10)
            ball_x = (33, 35, 39, 41, 38, 34)[f]
            ball_y = (41, 40, 38, 40, 41, 41)[f]
            draw_sitting_body(cat, pal, 21, GROUND_Y, tail_phase=f, raise_paw="forward" if f in (1, 2, 3) else "right", lean_x=2)
            draw_head(cat, pal, 22, 26 + (1 if f in (1, 2) else 0), eye_mode="wide", look_dx=1)
            draw_yarn_ball(fx, pal, ball_x, ball_y)

        elif clip_name == "picked_up":
            sway = (-1, 0, 1, 0)[f]
            draw_dangling_cat(cat, pal, 24 + sway, 18, f, happy=False)

        elif clip_name == "petted_happy":
            by = 1 if f in (1, 2, 4) else 0
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, squash_x=1.0 + by * 0.04, squash_y=1.0 - by * 0.04, tail_phase=f)
            draw_head(cat, pal, 24, 26 + by, eye_mode="happy", blush=True)
            hx_pos = 14 if f % 2 == 0 else 33
            hy_pos = 16 - (f % 3) * 3
            draw_emote_heart(fx, hx_pos, hy_pos)
            if f in (1, 3, 5):
                draw_emote_heart(fx, 34 if f % 2 == 0 else 13, 21 - (f % 2) * 3, hx("#FFA0B4"))

        elif clip_name == "sit_groom":
            draw_shadow(bg, 24, 44, 10)
            lick = f in (1, 2, 4)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f, raise_paw="right" if lick else None)
            draw_head(cat, pal, 24 + (1 if lick else 0), 26 + (1 if lick else 0),
                      eye_mode="happy" if lick else "open", blush=lick)

        # ---- 12 NEW v5.0 ANIMATIONS ----

        elif clip_name == "parachute_open":
            # Canopy rapidly pops open above the cat; cords cleanly attach behind paws (ZERO face overlap!)
            open_frac = (0.78, 0.45, 0.12, 0.0)[f]
            draw_parachute_canopy(fx, pal, 24, 2 + (3 - f) * 2, 18.0, 11.5, 24, 33,
                                  fold_frac=open_frac, cord_layer=bg)
            draw_dangling_cat(cat, pal, 24, 27 - (1 if f == 3 else 0), f, happy=(f >= 2))
            if f in (1, 2):
                puff = (255, 255, 255, 225)
                fx.set(8 - f, 15, puff); fx.set(7 - f, 14, puff)
                fx.set(40 + f, 15, puff); fx.set(41 + f, 14, puff)

        elif clip_name == "parachute_glide":
            # Iconic billowing colorful parachute + gentle sinusoidal sway + clean cord attachment to paws!
            sway_x = (-2, -1, 1, 2, 1, -1)[f]
            bob_y = (0, -1, 0, 1, 0, -1)[f]
            tilt = (-1, 0, 0, 1, 0, 0)[f]
            draw_parachute_canopy(fx, pal, 24 + sway_x // 2, 2 + bob_y, 18.5, 11.5,
                                  24 + sway_x, 33 + bob_y, fold_frac=0.0, cord_layer=bg)
            draw_dangling_cat(cat, pal, 24 + sway_x, 26 + bob_y, f, happy=True, tilt_dx=tilt)
            if f in (1, 4):
                wx = 6 if f == 1 else 41
                fx.line(wx, 24, wx, 29, hx("#FFFFFF", 160))

        elif clip_name == "parachute_land":
            # Paws touch ground; canopy neatly collapses & slips BEHIND the cat's left shoulder so face stays 100% clear!
            fold = (0.18, 0.48, 0.78, 1.0)[f]
            sx = (1.14, 1.06, 1.0, 1.0)[f]
            sy = (0.84, 0.94, 1.0, 1.0)[f]
            draw_shadow(bg, 24, 44, int(10 * sx))
            if f < 3:
                draw_parachute_canopy(bg, pal, 11 - f * 2, 14 + f * 7, 13.0, 8.5, 18, 34,
                                      fold_frac=fold, draw_cords=(f == 0), cord_layer=bg)
            draw_sitting_body(cat, pal, 24, GROUND_Y, squash_x=sx, squash_y=sy, tail_phase=f)
            draw_head(cat, pal, 24, 26 + (2 if f == 0 else 0), eye_mode="happy" if f < 2 else "open", blush=(f < 2))
            if f == 3:
                draw_emote_sparkle(fx, 36, 20)

        elif clip_name == "pounce_crouch":
            # Low hunter crouch with dilated wide eyes & hilarious butt-wiggle!
            wiggle_x = (-1, 1, -1, 1, -2, 2)[f]
            draw_shadow(bg, 24, 44, 12)
            draw_side_body(cat, pal, 21 + wiggle_x // 2, GROUND_Y, (-2, -1, 2, 3),
                           body_h=5, body_w=17, bob_y=2, tail_wave=(f % 2) * 2 + 1,
                           head_dx=9, head_dy=-6, eye_mode="wide")

        elif clip_name == "icon_poke":
            # Reaching out playfully to poke a desktop folder/icon with rising '?' & sparkle!
            poke = f in (1, 2, 4)
            draw_shadow(bg, 22, 44, 10)
            draw_sitting_body(cat, pal, 20, GROUND_Y, tail_phase=f,
                              raise_paw="forward" if poke else "right", lean_x=3 if poke else 1)
            draw_head(cat, pal, 21 + (1 if poke else 0), 26, eye_mode="wide", look_dx=1)
            if f in (0, 1, 2):
                draw_emote_question(fx, 33, 12 - (f % 2))
            if poke:
                fx.set(34, 38, hx("#FFE066"))
                fx.set(35, 36, hx("#FFE066"))
                fx.set(35, 40, hx("#FFE066"))

        elif clip_name == "peek_hide":
            # Dedicated cute low peeking pose (wide curious eyes peering over tucked paws, NO double head!)
            bob = 1 if f in (2, 3) else 0
            ldx = (-1, -1, 0, 1, 1, 0)[f]
            draw_shadow(bg, 24, 44, 11)
            # Low peeking shoulders tucked behind paws
            paw_col = pal["cream"] if pal["pattern"] in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pal["pattern"] == "ragdoll" else pal["base"])
            cat.ellipse(24, GROUND_Y - 3 + bob, 9.0, 4.0, pal["base"])
            cat.ellipse(24, GROUND_Y - 2 + bob, 6.2, 2.5, pal["shade"])
            draw_tail(cat, pal, [(15, GROUND_Y - 2), (11, GROUND_Y - 4 + (f % 2)), (12, GROUND_Y - 8 + (f % 2))])
            draw_head(cat, pal, 24, 34 + bob, eye_mode="wide", look_dx=ldx,
                      ear_tilt_l=1 if f == 4 else 0, ear_tilt_r=-1 if f == 1 else 0)
            # Front paws gripping ledge right under chin
            cat.rounded_box(18, GROUND_Y - 2, 21, GROUND_Y, paw_col, cut_corners=False)
            cat.rounded_box(27, GROUND_Y - 2, 30, GROUND_Y, paw_col, cut_corners=False)
            if f in (2, 3):
                draw_emote_sparkle(fx, 36, 25)

        elif clip_name == "loaf_sit":
            br = 1 if f in (2, 3, 4) else 0
            draw_shadow(bg, 24, 44, 12)
            draw_loaf_cat(cat, pal, 24, GROUND_Y + 1, breathe=br, tail_wag=f,
                          eye_mode="half" if f != 3 else "blink")

        elif clip_name == "yawn":
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            if f == 0:
                draw_head(cat, pal, 24, 26, eye_mode="half")
            elif f in (1, 2, 3):
                draw_head(cat, pal, 24, 25, eye_mode="squint", mouth_open=True, ear_back=True, blush=True)
            elif f == 4:
                draw_head(cat, pal, 24, 26, eye_mode="blink", ear_back=True)
            else:
                draw_head(cat, pal, 24, 26, eye_mode="open")

        elif clip_name == "roll_belly":
            # Cozy chubby cat rolled happily onto its back waving pink-bean paws!
            draw_shadow(bg, 24, 44, 12)
            if f in (0, 7):
                draw_loaf_cat(cat, pal, 24, GROUND_Y + 1, breathe=0, tail_wag=f, eye_mode="happy")
            else:
                roll_bob = (0, -1, 0, -1, 0, -1)[f - 1]
                pat = pal["pattern"]
                paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else pal["base"])
                # Smooth plump supine body resting solidly on ground
                cat.ellipse(26, 39 + roll_bob, 10.2, 5.4, pal["base"])
                cat.ellipse(26, 41 + roll_bob, 9.0, 2.8, pal["shade"])
                cat.ellipse(26, 36 + roll_bob, 6.8, 3.3, pal["belly"])
                if pat == "calico":
                    cat.ellipse(20, 39, 3.0, 2.6, pal["stripe"])
                elif pat == "tabby":
                    cat.rect(20, 39, 22, 41, pal["stripe"])
                    cat.rect(31, 39, 33, 41, pal["stripe"])
                # 4 cute raised waving paws with pink beans
                w1 = f % 2
                w2 = (f + 1) % 2
                cat.rounded_box(20, 30 + w1, 22, 34 + w1, paw_col)
                cat.set(21, 31 + w1, pal["paw_pad"])
                cat.rounded_box(24, 32 + w2, 26, 35 + w2, paw_col)
                cat.rounded_box(28, 30 + w2, 30, 34 + w2, paw_col)
                cat.set(29, 31 + w2, pal["paw_pad"])
                cat.rounded_box(32, 32 + w1, 34, 35 + w1, paw_col)
                # Wagging tail at right
                draw_tail(cat, pal, [(35, 39), (39, 36 + w1), (40, 32 + w2)])
                # Cute happy head resting snug against left shoulder
                draw_head(cat, pal, 15, 34 + roll_bob, eye_mode="happy", blush=True)
                if f in (2, 4, 5):
                    draw_emote_heart(fx, 34, 21 - (f % 2) * 2)

        elif clip_name == "chase_butterfly":
            # Looking up & batting playfully at a fluttering pixel butterfly — head firmly attached!
            bf_x = (34, 36, 34, 31, 33, 35)[f]
            bf_y = (17, 14, 11, 13, 16, 18)[f]
            reach = f in (1, 2, 3)
            draw_shadow(bg, 22, 44, 10)
            draw_sitting_body(cat, pal, 22, GROUND_Y, tail_phase=f,
                              raise_paw="right" if reach else None, lean_x=1 if reach else 0)
            draw_head(cat, pal, 23, 26 - (1 if reach else 0), eye_mode="wide", look_dx=1, look_dy=-1)
            draw_butterfly(fx, pal, bf_x, bf_y, wing_up=(f % 2 == 0))

        elif clip_name == "eat_treat":
            # Leaning down munching a pixel fish treat with sparkles!
            munch = f % 2 == 1
            draw_shadow(bg, 24, 44, 12)
            draw_side_body(cat, pal, 20, GROUND_Y, (-2, -1, 2, 3), body_h=6, body_w=15,
                           bob_y=1, tail_wave=(f % 3), head_dx=9, head_dy=-5 + (1 if munch else 0),
                           eye_mode="happy", mouth="o" if munch else "w")
            draw_fish_treat(fx, 35, 42, bitten=(f >= 3))
            if munch:
                draw_emote_sparkle(fx, 39, 34)
                fx.set(33, 39, hx("#FFE699"))
                fx.set(37, 40, hx("#FFE699"))

        elif clip_name == "startle_hop":
            # Startled arched-back boing: physics carries the arc (no double-lift, no floating shadow!)
            if f in (0, 4):
                draw_shadow(bg, 22, 44, 11)
                draw_side_body(cat, pal, 22, GROUND_Y, (-2, -1, 2, 3), body_h=6, arched_back=(f == 0),
                               puffed_tail=True, head_dx=9, head_dy=-10, eye_mode="wide", mouth="o")
            else:
                lift = (2, 3, 2)[f - 1]
                draw_side_body(cat, pal, 22, GROUND_Y - lift, (-3, -2, 3, 4), (2, 1, 2, 1),
                               body_h=6, body_w=16, arched_back=True, puffed_tail=True,
                               head_dx=9, head_dy=-11, eye_mode="wide", mouth="o", ear_back=True,
                               leg_bend=(-1, -1, 1, 1))
            if f in (0, 1, 2, 3):
                draw_emote_bang(fx, 29, max(2, 12 - (f if f < 3 else 2)))

        # ---- 7 NEW v5.2 COMPANION ANIMATIONS ----

        elif clip_name == "prowl_walk":
            # Low-slung sneaky feline stalking walk (10f, 4-beat stealth offsets 0,2,5,7)
            draw_shadow(bg, 23, 44, 12)
            def prowl_leg(frame_idx: int, phase_off: int, is_back: bool) -> Tuple[int, int, int, str]:
                p = (frame_idx - phase_off) % 10
                if p == 0:
                    return (-1, 2, -1 if is_back else 1, "tuck")
                if p == 1:
                    return (2, 1, 0 if is_back else 1, "reach")
                s = p - 2  # 0..7 grounded stance linearly +3 -> -3
                dx = int(round(3 - s * (6.0 / 7.0)))
                return (dx, 0, 0, "planted")

            bf = prowl_leg(f, 0, True)
            bn = prowl_leg(f, 5, True)
            ff = prowl_leg(f, 2, False)
            fn = prowl_leg(f, 7, False)
            tip_tw = (0, 0, -1, -1, 0, 1, 1, 0, -1, 0)[f]
            tx0 = 22 - 8 + 1
            ty0 = GROUND_Y - 5
            tail_pts = [
                (tx0, ty0),
                (tx0 - 4, ty0),
                (tx0 - 8, ty0 + 1),
                (tx0 - 11, ty0 - 1 + tip_tw),
            ]
            draw_side_body(
                cat, pal, 22, GROUND_Y,
                (bf[0], bn[0], ff[0], fn[0]),
                (bf[1], bn[1], ff[1], fn[1]),
                body_h=5, body_w=17, bob_y=2,
                head_dx=10, head_dy=-6,
                eye_mode="wide", ear_back=True,
                leg_bend=(bf[2], bn[2], ff[2], fn[2]),
                tail_pts=tail_pts,
                leg_paw_poses=(bf[3], bn[3], ff[3], fn[3]),
            )

        elif clip_name == "greet_wave":
            # Friendly bright-eyed sitting welcome wave with raised bobbing paw & heart
            pat = pal["pattern"]
            paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else pal["base"])
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f, raise_paw=None)
            # Custom animated raised waving right paw with visible pink toe bean
            wave_dy = (0, -2, -1, -2, -1, 0)[f]
            wave_dx = (0, 1, 0, 1, 0, 0)[f]
            cat.rounded_box(27 + wave_dx, 33 + wave_dy, 31 + wave_dx, 37 + wave_dy, paw_col)
            cat.set(29 + wave_dx, 34 + wave_dy, pal["paw_pad"])
            cat.set(28 + wave_dx, 35 + wave_dy, pal["paw_pad"])
            draw_head(
                cat, pal, 24, 26,
                eye_mode="happy" if f in (1, 2, 3, 4) else "open",
                blush=True, facing_mouth="w",
            )
            if f in (0, 1, 2, 4):
                draw_emote_heart(fx, 35, 16 - (f % 3))
            if f in (1, 3, 5):
                draw_emote_sparkle(fx, 13, 18 - (f % 2) * 2)

        elif clip_name == "meow_chat":
            # Cute talking/chirping meow with crisp pixel speech bubble (heart / music note)
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f)
            talking = f in (1, 2, 4)
            draw_head(
                cat, pal, 24, 26 + (1 if talking else 0),
                eye_mode="happy" if f in (2, 3) else "open",
                blush=True, facing_mouth="o" if talking else "w",
            )
            # Crisp white speech bubble with 1px dark outline + bottom-left pointer
            bub = Canvas()
            bub.rounded_box(31, 6, 44, 15, (255, 255, 255, 255))
            bub.set(33, 16, (255, 255, 255, 255))
            bub.set(32, 17, (255, 255, 255, 255))
            bub.apply_outline(ol)
            fx.composite(bub)
            if f < 3:
                # Tiny pixel heart inside bubble
                hc = hx("#F26C8C")
                for dx, dy in ((-2, 0), (-1, 0), (1, 0), (2, 0), (-2, 1), (-1, 1), (0, 1), (1, 1), (2, 1),
                               (-1, 2), (0, 2), (1, 2), (0, 3)):
                    fx.set(38 + dx, 9 + dy, hc)
            else:
                # Tiny pixel music note inside bubble
                nc = hx("#4A8FE7")
                fx.rect(36, 12, 37, 13, nc)
                fx.rect(37, 8, 37, 12, nc)
                fx.rect(37, 8, 40, 8, nc)
                fx.rect(40, 8, 40, 12, nc)
                fx.rect(39, 12, 40, 13, nc)

        elif clip_name == "knead_biscuits":
            # Rhythmic alternating front-paw kneading ("making biscuits") on a cozy folded mat!
            pat = pal["pattern"]
            base = pal["base"]
            shade = pal["shade"]
            hi = pal["hi"]
            belly = pal["belly"]
            paw_col = pal["cream"] if pat in ("tabby", "tuxedo", "calico") else (pal["stripe"] if pat == "ragdoll" else base)
            l_up = f in (0, 1, 4, 5)
            r_up = f in (2, 3, 6, 7)
            sq = 1 if (f % 4 in (1, 3)) else 0

            draw_shadow(bg, 24, 44, 13)
            # Soft cozy biscuit blanket/mat resting right under front paws (1px crisp outline)
            mat = Canvas()
            mat.rounded_box(13, GROUND_Y - 1, 35, GROUND_Y + 1, hx("#F0C9C2"))
            mat.rect(15, GROUND_Y - 1, 33, GROUND_Y - 1, hx("#F9DFDA"))
            mat.rect(16, GROUND_Y + 1, 32, GROUND_Y + 1, hx("#D49E96"))
            mat.apply_outline(ol)
            bg.composite(mat)

            # Tail gently swaying outward left
            tx_off = [-2, -1, 0, 1, 0, -1, -2, -1][f]
            draw_tail(cat, pal, [
                (18, GROUND_Y - 4),
                (13 + tx_off // 2, GROUND_Y - 7),
                (11 + tx_off, GROUND_Y - 12),
                (13 + tx_off, GROUND_Y - 15),
            ])
            # Cozy forward-leaning torso oval resting slightly above mat
            rx = 7.0 + sq * 0.25
            ry = 5.9 - sq * 0.25
            bcy = (GROUND_Y - 1) - ry
            for y in range(int(bcy - ry) - 1, GROUND_Y):
                for x in range(int(24 - rx) - 1, int(24 + rx) + 2):
                    dx = (x - 24) / rx
                    dy = (y - bcy) / ry
                    if dx * dx + dy * dy <= 1.0:
                        col = base
                        if dx < -0.55 or dy > 0.65:
                            col = shade
                        elif dx > 0.35 and dy < -0.25:
                            col = hi
                        cat.set(x, y, col)
            if pat == "tabby":
                cat.rect(18, GROUND_Y - 9, 20, GROUND_Y - 9, pal["stripe"])
                cat.rect(18, GROUND_Y - 6, 19, GROUND_Y - 6, pal["stripe"])
            elif pat == "calico":
                cat.ellipse(20, GROUND_Y - 8, 2.8, 2.5, pal["stripe"])
                cat.ellipse(28, GROUND_Y - 6, 2.0, 2.2, pal["patch_dk"])
            cat.ellipse(24, GROUND_Y - 6.0, 3.6, 3.8, belly)

            # Alternating front paws with crisp 1px dark rim so lifted paws read unmistakably!
            def draw_knead_paw(px0: int, py_top: int, py_bot: int, raised: bool) -> None:
                # 1px shadow notch separating paw from belly
                for px in range(px0, px0 + 4):
                    cat.set(px, py_top - 1, pal["outline"])
                if raised:
                    cat.rounded_box(px0, py_top, px0 + 3, py_bot, paw_col)
                    cat.set(px0 + 1, py_top + 1, pal["paw_pad"])
                    cat.set(px0 + 2, py_top + 1, pal["paw_pad"])
                else:
                    # Pressed firmly down into the soft blanket!
                    cat.rounded_box(px0 - 1, py_bot - 1, px0 + 3, py_bot + 1, paw_col, cut_corners=False)

            if l_up:
                draw_knead_paw(18, GROUND_Y - 6, GROUND_Y - 3, raised=True)
            else:
                draw_knead_paw(18, GROUND_Y - 3, GROUND_Y - 1, raised=False)

            if r_up:
                draw_knead_paw(26, GROUND_Y - 6, GROUND_Y - 3, raised=True)
            else:
                draw_knead_paw(26, GROUND_Y - 3, GROUND_Y - 1, raised=False)

            draw_head(cat, pal, 24, 26 + sq, eye_mode="happy" if (f % 4 == 2) else "half", blush=True)
            if f in (1, 3, 5, 7):
                draw_emote_sparkle(fx, 13 if l_up else 35, 20 - (f % 2) * 2)

        elif clip_name == "bring_gift":
            # Proudly sets down a crisp pixel daisy flower gift with sparkles and beams up!
            draw_shadow(bg, 24, 44, 11)
            presenting = f < 3
            lean = 2 if presenting else 0
            draw_sitting_body(
                cat, pal, 21, GROUND_Y, tail_phase=f,
                raise_paw="forward" if f in (0, 1) else None, lean_x=lean,
            )
            draw_head(
                cat, pal, 22 + (1 if presenting else 0), 26 + (1 if f in (1, 2) else 0),
                eye_mode="open" if presenting else "happy",
                look_dx=1 if presenting else 0,
                blush=not presenting,
            )
            # Tiny pixel daisy flower with subtle outline so it pops on BOTH light & dark coats!
            gx = 34 + min(f, 2)
            gy = 42 if f >= 2 else 40
            gift = Canvas()
            gift.line(gx, gy - 2, gx, gy + 2, hx("#439962"))
            gift.set(gx - 1, gy + 1, hx("#63C482"))
            gift.set(gx + 1, gy + 1, hx("#63C482"))
            gift.set(gx - 1, gy, hx("#F26C8C"))
            gift.set(gx + 1, gy, hx("#F26C8C"))
            for pdx, pdy in ((0, -5), (0, -2), (-1, -4), (1, -4), (-1, -3), (1, -3)):
                gift.set(gx + pdx, gy + pdy, (255, 255, 255, 255))
            gift.set(gx, gy - 3, hx("#FFD447"))
            gift.set(gx, gy - 4, hx("#FFB703"))
            gift.apply_outline(ol)
            fx.composite(gift)
            if f >= 3:
                draw_emote_sparkle(fx, gx + 4, 32 - (f % 2) * 2)
                draw_emote_heart(fx, 11, 11 - (f % 2) * 2)

        elif clip_name == "watch_work":
            # Attentive cozy study/coding buddy perched calmly, single crisp head pass (no double ear!)
            br = 1 if f in (2, 3, 4) else 0
            draw_shadow(bg, 24, 44, 12)
            ldx = (-1, -1, 0, 0, 1, 1)[f]
            emode = "blink" if f == 3 else "open"
            draw_loaf_cat(
                cat, pal, 24, GROUND_Y + 1, breathe=br, tail_wag=f,
                eye_mode=emode, look_dx=ldx, blush=False,
                ear_tilt_r=1 if f == 4 else 0,
            )

        elif clip_name == "nuzzle_cheek":
            # Affectionate cheek-rub / head-bonk with closed happy eyes, blush & floating hearts
            lean = (0, 1, 3, 3, 2, 0)[f]
            draw_shadow(bg, 24, 44, 10)
            draw_sitting_body(cat, pal, 24, GROUND_Y, tail_phase=f, lean_x=lean)
            draw_head(
                cat, pal, 24 + lean, 27 + (1 if lean >= 2 else 0),
                eye_mode="happy", blush=True, ear_tilt_l=-1 if lean >= 2 else 0,
            )
            draw_emote_heart(fx, 36, 16 - (f % 3) * 2)
            if f in (2, 3, 4):
                draw_emote_heart(fx, 11, 12 - (f % 2) * 2, hx("#FFA0B4"))

        # Apply crisp hue-shifted outline around the cat silhouette, then composite!
        cat.apply_outline(ol)
        out = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
        out.alpha_composite(bg.img)
        out.alpha_composite(cat.img)
        out.alpha_composite(fx.img)
        frames.append(out)

    return frames


def generate_coat(coat_key: str, sprites_root: Path) -> Tuple[Path, Path]:
    pal = COATS[coat_key]
    coat_dir = sprites_root / coat_key
    coat_dir.mkdir(parents=True, exist_ok=True)

    sheet = Image.new("RGBA", (FW * COLS, FH * ROWS), (0, 0, 0, 0))
    manifest_clips = {}

    for row_idx, (clip_name, frame_count, fps, loop) in enumerate(CLIPS):
        frames = render_clip(clip_name, frame_count, pal)
        for col_idx, frame_img in enumerate(frames):
            sheet.paste(frame_img, (col_idx * FW, row_idx * FH))
        manifest_clips[clip_name] = {
            "row": row_idx,
            "frames": frame_count,
            "fps": fps,
            "loop": loop,
        }

    sheet_path = coat_dir / "spritesheet.png"
    manifest_path = coat_dir / "manifest.json"
    sheet.save(sheet_path, "PNG")

    manifest = {
        "name": pal["name"],
        "key": pal["key"],
        "pixelArt": True,
        "frameWidth": FW,
        "frameHeight": FH,
        "clips": manifest_clips,
    }
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    return sheet_path, manifest_path


def make_checker(w: int, h: int, cell: int = 8) -> Image.Image:
    im = Image.new("RGBA", (w, h), (235, 238, 242, 255))
    d = ImageDraw.Draw(im)
    for y in range(0, h, cell):
        for x in range(0, w, cell):
            if ((x // cell) + (y // cell)) % 2 == 1:
                d.rectangle([x, y, x + cell - 1, y + cell - 1], fill=(218, 223, 230, 255))
    return im


def build_contact_sheets(sprites_root: Path, artifact_dir: Path, docs_dir: Optional[Path] = None) -> Tuple[Path, Path, Path, Path]:
    artifact_dir.mkdir(parents=True, exist_ok=True)
    scale = 2
    label_w = 160
    cell_w, cell_h = FW * scale, FH * scale
    clip_to_row = {name: i for i, (name, _, _, _) in enumerate(CLIPS)}
    coat_keys = ["Mochi", "Oreo", "Shadow", "Miso", "Snowball"]

    # 1. All 36 rows for Mochi (2x zoom on checkerboard)
    mochi_sheet = Image.open(sprites_root / "Mochi" / "spritesheet.png").convert("RGBA")
    cw = label_w + COLS * cell_w + 8
    ch = ROWS * cell_h + 16
    all36 = make_checker(cw, ch, cell=12)
    draw = ImageDraw.Draw(all36)
    draw.rectangle([0, 0, label_w - 4, ch], fill=(32, 34, 42, 255))

    for row_idx, (clip_name, frame_count, fps, loop) in enumerate(CLIPS):
        y0 = 8 + row_idx * cell_h
        draw.text((8, y0 + cell_h // 2 - 6), f"{row_idx:02d} {clip_name} ({frame_count}f)", fill=(240, 240, 245, 255))
        for col_idx in range(frame_count):
            crop = mochi_sheet.crop((col_idx * FW, row_idx * FH, (col_idx + 1) * FW, (row_idx + 1) * FH))
            zoom = crop.resize((cell_w, cell_h), Image.NEAREST)
            all36.alpha_composite(zoom, (label_w + col_idx * cell_w, y0))

    p_all36 = artifact_dir / "contact_mochi_all36.png"
    all36.save(p_all36, "PNG")

    # 2. All 5 coats comparison across 8 signature poses (3x zoom) — also saved to docs/preview_coats.png
    s3 = 3
    c3w, c3h = FW * s3, FH * s3
    showcase_clips = [
        ("idle_sit", 0),
        ("walk", 2),
        ("prowl_walk", 1),
        ("greet_wave", 1),
        ("knead_biscuits", 2),
        ("bring_gift", 4),
        ("parachute_glide", 3),
        ("roll_belly", 3),
    ]
    lbl2 = 120
    header_h = 34
    comp_w = lbl2 + len(showcase_clips) * c3w + 8
    comp_h = header_h + len(coat_keys) * c3h + 8
    comp = make_checker(comp_w, comp_h, cell=16)
    cd = ImageDraw.Draw(comp)
    cd.rectangle([0, 0, comp_w, header_h], fill=(28, 30, 38, 255))
    cd.rectangle([0, 0, lbl2 - 2, comp_h], fill=(28, 30, 38, 255))

    for ci, (cname, _) in enumerate(showcase_clips):
        cd.text((lbl2 + ci * c3w + 8, 11), cname, fill=(244, 178, 102, 255))

    for ri, ck in enumerate(coat_keys):
        y0 = header_h + ri * c3h
        cd.text((10, y0 + c3h // 2 - 6), ck, fill=(240, 242, 248, 255))
        sheet = Image.open(sprites_root / ck / "spritesheet.png").convert("RGBA")
        for ci, (cname, fidx) in enumerate(showcase_clips):
            row = clip_to_row[cname]
            crop = sheet.crop((fidx * FW, row * FH, (fidx + 1) * FW, (row + 1) * FH))
            zoom = crop.resize((c3w, c3h), Image.NEAREST)
            comp.alpha_composite(zoom, (lbl2 + ci * c3w, y0))

    p_comp = artifact_dir / "contact_all_coats.png"
    comp.save(p_comp, "PNG")
    if docs_dir is not None:
        docs_dir.mkdir(parents=True, exist_ok=True)
        comp.save(docs_dir / "preview_coats.png", "PNG")

    # 3. 4x zoom walk(12) + prowl_walk(10) + run(6) + 5-coat side audit sheet
    s4 = 4
    c4w, c4h = FW * s4, FH * s4
    lbl4 = 168
    hdr4 = 36
    cols4 = 12
    rows4 = 8  # walk(12), prowl_walk(10), run(6), then 5 coats x 8 side frames
    audit_w = lbl4 + cols4 * c4w + 8
    audit_h = hdr4 + rows4 * c4h + 8
    audit = make_checker(audit_w, audit_h, cell=16)
    ad = ImageDraw.Draw(audit)
    ad.rectangle([0, 0, audit_w, hdr4], fill=(24, 26, 34, 255))
    ad.rectangle([0, 0, lbl4 - 2, audit_h], fill=(24, 26, 34, 255))
    ad.text((12, 12), "4x Gait Audit", fill=(244, 178, 102, 255))

    def paste_on(img: Image.Image, sheet_img: Image.Image, row_name: str, fidx: int, dest_row: int, dest_col: int,
                 lbl_w: int = lbl4, hdr_h: int = hdr4, cw_px: int = c4w, ch_px: int = c4h) -> None:
        r = clip_to_row[row_name]
        crop = sheet_img.crop((fidx * FW, r * FH, (fidx + 1) * FW, (r + 1) * FH))
        zoom = crop.resize((cw_px, ch_px), Image.NEAREST)
        img.alpha_composite(zoom, (lbl_w + dest_col * cw_px, hdr_h + dest_row * ch_px))

    for ci in range(12):
        ad.text((lbl4 + ci * c4w + 10, 12), f"f{ci}", fill=(244, 178, 102, 255))

    ad.text((10, hdr4 + 0 * c4h + c4h // 2 - 6), "Mochi walk 0..11", fill=(240, 242, 248, 255))
    for i in range(12):
        paste_on(audit, mochi_sheet, "walk", i, 0, i)

    ad.text((10, hdr4 + 1 * c4h + c4h // 2 - 6), "Mochi prowl 0..9", fill=(240, 242, 248, 255))
    for i in range(10):
        paste_on(audit, mochi_sheet, "prowl_walk", i, 1, i)

    ad.text((10, hdr4 + 2 * c4h + c4h // 2 - 6), "Mochi run 0..5", fill=(240, 242, 248, 255))
    for i in range(6):
        paste_on(audit, mochi_sheet, "run", i, 2, i)

    coat_poses = [
        ("walk", 0), ("walk", 2), ("walk", 4), ("walk", 6),
        ("walk", 8), ("walk", 10), ("prowl_walk", 1), ("prowl_walk", 6),
        ("run", 1), ("jump", 1), ("pounce_crouch", 1), ("eat_treat", 2),
    ]
    for ri, ck in enumerate(coat_keys):
        dest_r = 3 + ri
        ad.text((10, hdr4 + dest_r * c4h + c4h // 2 - 6), f"{ck} (walk/prwl)", fill=(240, 242, 248, 255))
        sheet = Image.open(sprites_root / ck / "spritesheet.png").convert("RGBA")
        if ck == "Shadow":
            d_dark = ImageDraw.Draw(audit)
            y_top = hdr4 + dest_r * c4h
            d_dark.rectangle([lbl4, y_top, audit_w - 8, y_top + c4h - 1], fill=(38, 40, 52, 255))
        for ci, (cname, fidx) in enumerate(coat_poses):
            paste_on(audit, sheet, cname, fidx, dest_r, ci)

    p_audit = artifact_dir / "contact_walk_side_audit.png"
    audit.save(p_audit, "PNG")

    # 4. 4x zoom companion animations audit sheet (7 new clips for Mochi + 5-coat cross-check)
    new_clips = [
        ("prowl_walk", 10),
        ("greet_wave", 6),
        ("meow_chat", 6),
        ("knead_biscuits", 8),
        ("bring_gift", 6),
        ("watch_work", 6),
        ("nuzzle_cheek", 6),
    ]
    cols_c = 10
    rows_c = len(new_clips) + len(coat_keys)
    cmp_w = lbl4 + cols_c * c4w + 8
    cmp_h = hdr4 + rows_c * c4h + 8
    cmp_img = make_checker(cmp_w, cmp_h, cell=16)
    cmd = ImageDraw.Draw(cmp_img)
    cmd.rectangle([0, 0, cmp_w, hdr4], fill=(24, 26, 34, 255))
    cmd.rectangle([0, 0, lbl4 - 2, cmp_h], fill=(24, 26, 34, 255))
    cmd.text((12, 12), "4x Companion Audit", fill=(244, 178, 102, 255))

    for ri, (cname, fc) in enumerate(new_clips):
        cmd.text((10, hdr4 + ri * c4h + c4h // 2 - 6), f"{cname} ({fc}f)", fill=(240, 242, 248, 255))
        for ci in range(fc):
            paste_on(cmp_img, mochi_sheet, cname, ci, ri, ci)

    coat_companion_poses = [
        ("greet_wave", 1), ("greet_wave", 3),
        ("meow_chat", 1), ("meow_chat", 4),
        ("knead_biscuits", 0), ("knead_biscuits", 2),
        ("bring_gift", 1), ("bring_gift", 4),
        ("watch_work", 0), ("nuzzle_cheek", 2),
    ]
    for ri, ck in enumerate(coat_keys):
        dest_r = len(new_clips) + ri
        cmd.text((10, hdr4 + dest_r * c4h + c4h // 2 - 6), f"{ck} (all new)", fill=(240, 242, 248, 255))
        sheet = Image.open(sprites_root / ck / "spritesheet.png").convert("RGBA")
        if ck == "Shadow":
            d_dark = ImageDraw.Draw(cmp_img)
            y_top = hdr4 + dest_r * c4h
            d_dark.rectangle([lbl4, y_top, cmp_w - 8, y_top + c4h - 1], fill=(38, 40, 52, 255))
        for ci, (cname, fidx) in enumerate(coat_companion_poses):
            paste_on(cmp_img, sheet, cname, fidx, dest_r, ci)

    p_companion = artifact_dir / "contact_companion_audit.png"
    cmp_img.save(p_companion, "PNG")
    return p_all36, p_comp, p_audit, p_companion


def main() -> None:
    project_root = Path(__file__).resolve().parent.parent
    sprites_root = project_root / "Assets" / "Sprites"
    docs_dir = project_root / "docs"
    artifact_dir = Path(
        os.environ.get(
            "ARTIFACT_DIR",
            r"C:\Users\Bassam\.gemini\antigravity\brain\3c498e54-8c25-40c3-8bc5-4d4235f2ca76",
        )
    )

    for key in COATS:
        sp, mp = generate_coat(key, sprites_root)
        im = Image.open(sp)
        print(f"Generated {key:8s}: {im.size[0]}x{im.size[1]} {im.mode}, {len(CLIPS)} clips -> {sp}")

    p1, p2, p3, p4 = build_contact_sheets(sprites_root, artifact_dir, docs_dir=docs_dir)
    print(f"Contact sheets saved:\n  {p1}\n  {p2}\n  {p3}\n  {p4}")


if __name__ == "__main__":
    main()
