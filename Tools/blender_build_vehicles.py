"""Builds the low-poly truck and motorcycle (with its rider) in Blender and exports them for Unity.

Run (no Blender window needed):
    "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/blender_build_vehicles.py

Writes:
    Art/Vehicles/vehicles.blend                 the source file
    Assets/Models/Vehicles/lowpoly_truck.fbx    box truck, ~1,300 triangles
    Assets/Models/Vehicles/lowpoly_bike.fbx     motorcycle + rider, ~1,100 triangles
    Assets/Models/Vehicles/vehicles_palette.png 256 x 256 colour grid shared by both

Same recipe as Tools/blender_build_car.py: flat-shaded faces, each face samples the centre of one
colour cell of ONE small palette texture (recolour a vehicle by repainting a cell). Parts the game
moves are separate objects whose origin is their pivot:
  truck: Body, 4 wheels, switchable lamps (same names as the car, so the same scripts drive them)
  bike:  Bike_Body, Bike_Fork (origin = steering head), Wheel_F, Wheel_R, lamps,
         Rider_Body, Rider_ThighL/R (origin = hip), Rider_ShinL/R (origin = knee)
Coordinates are Unity vehicle space (x right, y up, z forward), origin = the player root,
ground at y = -0.60 (same as the car).
"""
import math
import os

import bmesh
import bpy

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
OUT = os.path.join(ROOT, "Assets", "Models", "Vehicles")
PNG_PATH = os.path.join(OUT, "vehicles_palette.png")
BLEND_PATH = os.path.join(ROOT, "Art", "Vehicles", "vehicles.blend")

GRID, CELL = 8, 32
PALETTE = {
    "cab":      (0.88, 0.42, 0.10),   # 0  truck cab orange
    "glass":    (0.10, 0.14, 0.19),   # 1
    "black":    (0.06, 0.06, 0.06),   # 2
    "plastic":  (0.20, 0.21, 0.23),   # 3
    "rim":      (0.72, 0.74, 0.77),   # 4
    "tyre":     (0.11, 0.11, 0.11),   # 5
    "lens":     (0.80, 0.86, 0.92),   # 6
    "taillamp": (0.45, 0.04, 0.04),   # 7
    "amber":    (0.70, 0.36, 0.04),   # 8
    "plate":    (0.95, 0.95, 0.93),   # 9
    "chrome":   (0.60, 0.63, 0.66),   # 10
    "reverse":  (0.78, 0.78, 0.78),   # 11
    "hub":      (0.25, 0.26, 0.28),   # 12
    "box":      (0.88, 0.88, 0.86),   # 13 cargo box
    "stripe":   (0.18, 0.42, 0.72),   # 14 box stripe (driving-school blue)
    "bike":     (0.78, 0.10, 0.10),   # 15 motorcycle paint
    "frame":    (0.14, 0.14, 0.16),   # 16
    "seat":     (0.07, 0.07, 0.07),   # 17
    "engine":   (0.48, 0.50, 0.53),   # 18
    "jacket":   (0.13, 0.24, 0.48),   # 19
    "trousers": (0.14, 0.14, 0.17),   # 20
    "helmet":   (0.94, 0.94, 0.94),   # 21
    "visor":    (0.07, 0.09, 0.13),   # 22
    "boots":    (0.09, 0.08, 0.07),   # 23
    "exhaust":  (0.38, 0.38, 0.40),   # 24
    "chassis":  (0.12, 0.12, 0.13),   # 25
    "cabdark":  (0.62, 0.28, 0.06),   # 26 lower cab panels
    # truck cockpit (driver's view)
    "dash":     (0.14, 0.14, 0.15),   # 27
    "headliner": (0.58, 0.57, 0.54),  # 28
    "doorcard": (0.36, 0.37, 0.39),   # 29
    "needle":   (0.98, 0.36, 0.08),   # 30
    "gauge":    (0.03, 0.03, 0.04),   # 31
    "white":    (0.97, 0.97, 0.97),   # 32
}
INDEX = {n: i for i, n in enumerate(PALETTE)}
GROUND = -0.60


def cell_uv(color):
    i = INDEX[color]
    return ((i % GRID + 0.5) / GRID, (i // GRID + 0.5) / GRID)


def make_palette_image():
    size = GRID * CELL
    img = bpy.data.images.new("vehicles_palette", size, size, alpha=False)
    colors = list(PALETTE.values())
    px = [0.0] * (size * size * 4)
    for y in range(size):
        for x in range(size):
            i = (y // CELL) * GRID + (x // CELL)
            r, g, b = colors[i] if i < len(colors) else (1.0, 0.0, 1.0)
            k = (y * size + x) * 4
            px[k:k + 4] = (r, g, b, 1.0)
    img.pixels[:] = px
    img.filepath_raw = PNG_PATH
    img.file_format = "PNG"
    img.save()
    return img


def to_blender(p):
    x, y, z = p
    return (-x, -z, y)


def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a):
    l = math.sqrt(a[0] ** 2 + a[1] ** 2 + a[2] ** 2) or 1.0
    return (a[0] / l, a[1] / l, a[2] / l)


class Builder:
    def __init__(self):
        self.verts, self.faces, self.colors = [], [], []

    def face(self, pts, color):
        s = len(self.verts)
        self.verts.extend(pts)
        self.faces.append(list(range(s, s + len(pts))))
        self.colors.append(color)

    def box(self, x0, x1, y0, y1, z0, z1, color, colors=None):
        c = colors or {}
        p = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
             (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        for side, q in (("back", (0, 1, 2, 3)), ("front", (5, 4, 7, 6)), ("left", (4, 0, 3, 7)),
                        ("right", (1, 5, 6, 2)), ("top", (3, 2, 6, 7)), ("bottom", (4, 5, 1, 0))):
            col = c.get(side, color)
            if col is not None:                   # None: leave that side open
                self.face([p[i] for i in q], col)

    def mbox(self, x0, x1, y0, y1, z0, z1, color, colors=None):
        """Mirrored pair of boxes: x0..x1 on the right, -x1..-x0 on the left."""
        self.box(x0, x1, y0, y1, z0, z1, color, colors)
        self.box(-x1, -x0, y0, y1, z0, z1, color, colors)

    def prism_x(self, profile, x0, x1, color, edge_colors=None):
        """Side profile [(z, y), ...] extruded across x0..x1. edge_colors[i]: edge i -> i+1."""
        n = len(profile)
        for i in range(n):
            (za, ya), (zb, yb) = profile[i], profile[(i + 1) % n]
            col = edge_colors[i] if edge_colors else color
            self.face([(x0, ya, za), (x1, ya, za), (x1, yb, zb), (x0, yb, zb)], col)
        self.face([(x0, y, z) for z, y in reversed(profile)], color)
        self.face([(x1, y, z) for z, y in profile], color)

    def beam(self, p0, p1, w, h, color):
        """Rectangular bar from p0 to p1, w wide (sideways) and h thick."""
        a = norm(sub(p1, p0))
        ref = (0.0, 1.0, 0.0) if abs(a[1]) < 0.9 else (0.0, 0.0, 1.0)
        side = norm(cross(a, ref))
        up = norm(cross(side, a))
        def ring(c):
            return [add(add(c, mul(side, sx * w / 2)), mul(up, sy * h / 2)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        r0, r1 = ring(p0), ring(p1)
        for j in range(4):
            k = (j + 1) % 4
            self.face([r0[j], r0[k], r1[k], r1[j]], color)
        self.face(list(reversed(r0)), color)
        self.face(r1, color)

    def to_object(self, name, material, origin=(0.0, 0.0, 0.0)):
        """Mesh object whose origin (pivot) is `origin` (vehicle space)."""
        loc = to_blender(origin)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([tuple(v - o for v, o in zip(to_blender(p), loc)) for p in self.verts], [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="UVMap")
        for poly, color in zip(mesh.polygons, self.colors):
            u, v = cell_uv(color)
            for li in poly.loop_indices:
                uv.data[li].uv = (u, v)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        for p in mesh.polygons:
            p.use_smooth = False
        obj = bpy.data.objects.new(name, mesh)
        obj.location = loc
        bpy.context.scene.collection.objects.link(obj)
        obj.data.materials.append(material)
        return obj


def wheel(r, half_w, rim_r, spokes=5):
    """Tyre + rim lathed around the axle (x). Origin = wheel centre."""
    b = Builder()
    segs = 16
    prof = [(rim_r, -half_w), (r - 0.04, -half_w), (r, -half_w + 0.04), (r, half_w - 0.04), (r - 0.04, half_w), (rim_r, half_w)]
    ring = lambda rr, x, a: (x, rr * math.cos(a), rr * math.sin(a))
    for i in range(segs):
        a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
        for j in range(len(prof) - 1):
            (r0, x0), (r1, x1) = prof[j], prof[j + 1]
            b.face([ring(r0, x0, a0), ring(r1, x1, a0), ring(r1, x1, a1), ring(r0, x0, a1)], "tyre")
    hub = rim_r * 0.35
    for side in (-1, 1):
        xr, xh = side * (half_w - 0.01), side * (half_w + 0.005)
        for i in range(segs):
            a0, a1 = 2 * math.pi * i / segs, 2 * math.pi * (i + 1) / segs
            col = "rim" if (i * spokes // segs) % 2 == 0 or spokes == 0 else "hub"
            b.face([ring(rim_r, xr, a0), ring(rim_r, xr, a1), ring(hub, xh, a1), ring(hub, xh, a0)], col)
            b.face([ring(hub, xh, a0), ring(hub, xh, a1), (xh, 0.0, 0.0)], "chrome")
    return b


def lamp(name, x0, x1, y0, y1, z0, z1, color, mat):
    b = Builder()
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    b.box(x0, x1, y0, y1, z0, z1, color)
    return b.to_object(name, mat, origin=c)


def palette_material(img):
    mat = bpy.data.materials.new("VehiclesPalette")
    try:
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    except Exception as e:  # noqa: BLE001
        print("material nodes skipped:", e)
    return mat


# ============================================================================= truck
TR_R = 0.50
TR_WY = GROUND + TR_R
TR_FZ, TR_RZ = 2.35, -1.75
TR_FX, TR_RX = 1.00, 0.95


def build_truck(mat):
    objs = []
    b = Builder()
    # chassis rails and cross members
    b.mbox(0.42, 0.58, -0.28, -0.02, -3.45, 3.30, "chassis")
    b.box(-0.58, 0.58, -0.25, -0.05, -3.40, -3.30, "chassis")
    # cab: lower panel with wheel arches
    b.box(-1.20, 1.20, 0.42, 1.05, 1.60, 3.42, "cab", {"front": "cab", "bottom": "chassis"})
    b.box(-1.20, 1.20, -0.02, 0.42, 2.88, 3.42, "cabdark")                  # nose under the lamps
    b.box(-1.20, 1.20, -0.02, 0.42, 1.60, 1.82, "cabdark")                  # step behind the arch
    b.mbox(0.70, 0.84, -0.02, 0.42, 1.82, 2.88, "black")                    # wheel wells
    b.mbox(0.84, 1.24, 0.42, 0.50, 1.80, 2.90, "black")                     # front mudguards
    # cab: upper part with a raked windscreen
    prof = [(1.60, 1.05), (3.42, 1.05), (3.08, 2.45), (1.60, 2.45)]
    b.prism_x(prof, -1.18, 1.18, "cab", ["cab", "glass", "cab", "cab"])
    # side windows: no inner face, so the driver sees out through them
    b.box(1.18, 1.19, 1.25, 2.22, 2.05, 2.98, "glass", {"left": None})
    b.box(-1.19, -1.18, 1.25, 2.22, 2.05, 2.98, "glass", {"right": None})
    b.mbox(1.19, 1.20, 0.10, 2.15, 1.98, 2.00, "black")                     # door gaps
    b.box(-1.10, 1.10, 2.45, 2.60, 1.70, 2.96, "cab", {"front": "cabdark"})  # roof cap
    b.box(-0.60, 0.60, 2.60, 2.66, 2.66, 2.86, "amber")                     # roof marker bar
    # face: grille, bumper, plate
    b.box(-0.70, 0.70, 0.45, 0.98, 3.42, 3.45, "black")
    for y in (0.55, 0.68, 0.81):
        b.box(-0.66, 0.66, y, y + 0.04, 3.45, 3.46, "chrome")
    b.box(-1.24, 1.24, -0.18, 0.22, 3.40, 3.62, "plastic")
    b.box(-0.26, 0.26, -0.12, 0.02, 3.62, 3.63, "plate")
    # mirrors
    for s in (-1, 1):
        b.beam((s * 1.18, 1.55, 3.00), (s * 1.42, 1.70, 3.05), 0.05, 0.05, "black")
        x0, x1 = sorted((s * 1.38, s * 1.48))
        b.box(x0, x1, 1.45, 1.95, 3.00, 3.08, "black", {"back": "lens"})       # glass faces the driver
    # exhaust stack and fuel tank
    b.box(1.00, 1.12, 0.90, 2.90, 1.46, 1.58, "chrome")
    b.box(-1.02, -0.62, -0.12, 0.34, 0.25, 1.25, "chrome")
    # cargo box with a stripe and rear doors
    b.box(-1.25, 1.25, 0.50, 2.80, -3.65, 1.45, "box", {"bottom": "chassis"})
    b.mbox(1.25, 1.26, 0.95, 1.25, -3.50, 1.30, "stripe")
    b.box(-1.25, 1.25, 2.80, 2.86, -3.65, 1.45, "box")
    b.box(-0.02, 0.02, 0.55, 2.75, -3.66, -3.65, "black")                    # door split
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.40, s * 0.46))
        b.box(x0, x1, 0.80, 2.50, -3.67, -3.65, "chrome")                     # door bars
    # rear: mudguards, flaps, bumper, plate
    b.mbox(0.66, 1.22, 0.44, 0.50, -2.30, -1.20, "black")
    b.mbox(0.70, 1.20, -0.38, 0.44, -2.33, -2.30, "black")
    b.box(-1.15, 1.15, -0.10, 0.12, -3.78, -3.62, "black")
    b.box(-0.26, 0.26, 0.00, 0.13, -3.79, -3.785, "plate")
    objs.append(b.to_object("Body", mat))

    fw, rw = wheel(TR_R, 0.16, 0.30), wheel(TR_R, 0.25, 0.30, spokes=8)
    for name, wb, x, z in (("Wheel_FL", fw, -TR_FX, TR_FZ), ("Wheel_FR", fw, TR_FX, TR_FZ),
                           ("Wheel_RL", rw, -TR_RX, TR_RZ), ("Wheel_RR", rw, TR_RX, TR_RZ)):
        o = wb.to_object(name, mat)
        o.location = to_blender((x, TR_WY, z))
        objs.append(o)

    for s, side in ((-1, "L"), (1, "R")):
        x0, x1 = sorted((s * 0.76, s * 1.06))
        objs.append(lamp("HeadlampGlow_" + side, x0, x1, 0.12, 0.34, 3.42, 3.44, "lens", mat))
        x0, x1 = sorted((s * 1.08, s * 1.20))
        objs.append(lamp("Indicator_F" + side, x0, x1, 0.12, 0.34, 3.42, 3.445, "amber", mat))
        x0, x1 = sorted((s * 0.72, s * 1.02))
        objs.append(lamp("TailLamp_" + side, x0, x1, 0.56, 0.74, -3.665, -3.65, "taillamp", mat))
        x0, x1 = sorted((s * 0.50, s * 0.68))
        objs.append(lamp("ReverseLamp_" + side, x0, x1, 0.56, 0.74, -3.665, -3.65, "reverse", mat))
        x0, x1 = sorted((s * 1.06, s * 1.22))
        objs.append(lamp("Indicator_R" + side, x0, x1, 0.56, 0.74, -3.665, -3.65, "amber", mat))
    objs.append(truck_cockpit().to_object("Cockpit", mat))
    objs.append(truck_wheel().to_object("SteeringWheel", mat, origin=TR_WHEEL_C))
    objs.append(needle(TR_SPEEDO_C).to_object("SpeedNeedle", mat, origin=TR_SPEEDO_C))
    return objs


# ----------------------------------------------------------------------------- truck cockpit
# Unity reads the same numbers (TownBuilder.Vehicles: TruckDriverEye, TruckWheelCentre, ...).
TR_EYE = (-0.55, 1.95, 2.25)
TR_WHEEL_C = (-0.55, 1.58, 2.70)
TR_WHEEL_TILT = math.radians(35.0)
TR_SPEEDO_C = (-0.44, 1.585, 2.998)
TR_REVS_C = (-0.62, 1.585, 2.998)
DIAL_R = 0.052


def dial_dir(deg):
    """Direction on a dial face, 0 = straight up, positive = anticlockwise as the driver sees it."""
    a = math.radians(deg)
    return (-math.sin(a), math.cos(a), 0.0)


def dial(b, c, ticks):
    for i in range(ticks):
        d = dial_dir(130.0 - 260.0 * i / (ticks - 1))
        p = add(c, mul(d, DIAL_R))
        b.beam(add(p, mul(d, -0.008)), add(p, mul(d, 0.008)), 0.006, 0.004, "white")


def needle(c):
    """Pointing straight up at rest; Unity turns it about the vehicle's forward axis."""
    b = Builder()
    b.beam(add(c, (0.0, -0.008, -0.004)), add(c, (0.0, 0.047, -0.004)), 0.006, 0.003, "needle")
    b.box(c[0] - 0.008, c[0] + 0.008, c[1] - 0.008, c[1] + 0.008, c[2] - 0.009, c[2] - 0.006, "dash")
    return b


def truck_cockpit():
    """The cab seen from the driver's seat. The cab shell is invisible from inside (its faces point
    out), so this adds the walls, roof lining, pillars, dashboard and seats."""
    b = Builder()
    b.box(-1.14, 1.14, 1.05, 1.08, 1.66, 3.28, "black")                       # floor mat
    b.box(-0.28, 0.28, 1.05, 1.32, 2.30, 2.95, "dash")                        # engine hump
    b.box(-1.16, 1.16, 1.05, 2.44, 1.62, 1.68, "doorcard")                    # back wall
    b.box(-1.14, 1.14, 2.38, 2.43, 1.66, 3.04, "headliner")                   # roof lining
    for s in (-1, 1):
        x0, x1 = sorted((s * 1.12, s * 1.16))
        b.box(x0, x1, 1.05, 1.25, 1.66, 3.30, "doorcard")                     # door below the window
        b.box(x0, x1, 2.22, 2.40, 1.66, 3.06, "doorcard")                     # above the window
        b.box(x0, x1, 1.25, 2.22, 1.66, 2.05, "doorcard")                     # behind the window
        b.beam((s * 1.12, 1.25, 3.30), (s * 1.10, 2.36, 3.02), 0.08, 0.10, "doorcard")   # A-pillar
        x0, x1 = sorted((s * 1.02, s * 1.12))
        b.box(x0, x1, 1.40, 1.46, 1.80, 2.90, "dash")                         # door armrest
    # dashboard
    b.box(-1.14, 1.14, 1.05, 1.50, 2.95, 3.28, "dash")
    b.box(-1.12, 1.12, 1.50, 1.55, 2.98, 3.26, "dash")
    b.box(-0.18, 0.18, 1.20, 1.48, 2.92, 2.95, "doorcard")                    # centre stack
    b.box(-0.13, 0.13, 1.32, 1.44, 2.915, 2.92, "gauge")                      # radio screen
    # binnacle with two dials
    b.box(-0.76, -0.28, 1.66, 1.69, 2.92, 3.10, "dash")
    b.box(-0.76, -0.74, 1.50, 1.69, 2.92, 3.10, "dash")
    b.box(-0.30, -0.28, 1.50, 1.69, 2.92, 3.10, "dash")
    b.box(-0.74, -0.30, 1.50, 1.66, 3.00, 3.10, "gauge")
    dial(b, TR_SPEEDO_C, 9)
    dial(b, TR_REVS_C, 7)
    d = dial_dir(100.0)
    b.beam(add(TR_REVS_C, (0.0, 0.0, -0.003)), add(add(TR_REVS_C, mul(d, 0.045)), (0.0, 0.0, -0.003)),
           0.006, 0.003, "needle")
    # gear lever
    b.beam((0.0, 1.32, 2.55), (0.05, 1.62, 2.45), 0.03, 0.03, "chrome")
    b.box(0.02, 0.08, 1.62, 1.68, 2.42, 2.48, "black")
    # seats
    for cx in (-0.55, 0.55):
        b.box(cx - 0.20, cx + 0.20, 1.08, 1.30, 1.95, 2.30, "dash")
        b.box(cx - 0.25, cx + 0.25, 1.30, 1.46, 1.85, 2.40, "seat")
        b.beam((cx, 1.44, 1.86), (cx, 2.05, 1.74), 0.50, 0.14, "seat")
        b.box(cx - 0.14, cx + 0.14, 2.06, 2.17, 1.70, 1.80, "seat")
    return b


def truck_wheel():
    """Big, flat bus-style wheel. Origin = wheel centre, so Unity spins it about its axis."""
    b = Builder()
    c = TR_WHEEL_C
    axis = (0.0, math.sin(TR_WHEEL_TILT), -math.cos(TR_WHEEL_TILT))   # towards the driver
    u = (1.0, 0.0, 0.0)
    v = (0.0, math.cos(TR_WHEEL_TILT), math.sin(TR_WHEEL_TILT))
    def rim(i, n=16, r=0.22):
        a = 2 * math.pi * i / n
        return add(c, add(mul(u, r * math.cos(a)), mul(v, r * math.sin(a))))
    for i in range(16):
        b.beam(rim(i), rim(i + 1), 0.036, 0.036, "dash")
    for d in (mul(u, -1.0), u, mul(v, -1.0)):
        b.beam(c, add(c, mul(d, 0.21)), 0.04, 0.04, "doorcard")
    b.beam(add(c, mul(axis, -0.01)), add(c, mul(axis, 0.05)), 0.13, 0.11, "dash")
    b.beam(add(c, mul(axis, 0.05)), add(c, mul(axis, 0.055)), 0.05, 0.03, "chrome")
    b.beam(c, add(c, mul(axis, -0.36)), 0.08, 0.08, "dash")
    return b


# ============================================================================= motorcycle + rider
BK_R = 0.32
BK_WY = GROUND + BK_R
BK_FZ, BK_RZ = 0.72, -0.72
HEAD = (0.0, 0.42, 0.56)                 # steering head (fork pivot)
AXLE_F = (0.0, BK_WY, BK_FZ)
HIP = (0.13, 0.30, -0.30)                # right hip (left = mirrored x)
KNEE = (0.20, 0.22, 0.06)
ANKLE = (0.22, -0.26, -0.10)


def build_bike(mat):
    objs = []
    b = Builder()
    # engine and cylinder head
    b.box(-0.17, 0.17, -0.42, -0.02, -0.22, 0.28, "engine")
    b.box(-0.20, 0.20, -0.02, 0.12, 0.05, 0.30, "engine")
    for y in (0.01, 0.05, 0.09):
        b.box(-0.21, 0.21, y, y + 0.015, 0.06, 0.29, "frame")             # cooling fins
    # frame
    for s in (-1, 1):
        b.beam((s * 0.07, 0.40, 0.52), (s * 0.08, 0.16, -0.30), 0.04, 0.05, "frame")   # top rails
    b.beam((0.0, 0.38, 0.55), (0.0, -0.38, 0.30), 0.06, 0.06, "frame")                 # down tube
    # tank, seat, tail, side panels
    b.prism_x([(-0.08, 0.10), (0.46, 0.16), (0.42, 0.40), (0.0, 0.42), (-0.12, 0.28)], -0.17, 0.17, "bike")
    b.prism_x([(-0.12, 0.14), (-0.72, 0.16), (-0.72, 0.22), (-0.40, 0.24), (-0.10, 0.22)], -0.15, 0.15, "seat")
    b.prism_x([(-0.55, 0.10), (-0.98, 0.22), (-0.98, 0.29), (-0.72, 0.26), (-0.55, 0.20)], -0.12, 0.12, "bike")
    b.box(-0.16, 0.16, -0.04, 0.16, -0.55, -0.10, "bike")
    # swingarm, shock, footpegs
    for s in (-1, 1):
        b.beam((s * 0.10, -0.30, -0.05), (s * 0.10, BK_WY, BK_RZ), 0.04, 0.07, "frame")
        x0, x1 = sorted((s * 0.17, s * 0.30))
        b.box(x0, x1, -0.27, -0.23, -0.15, -0.08, "frame")
    b.beam((0.0, -0.24, -0.36), (0.0, 0.14, -0.22), 0.05, 0.05, "amber")
    # exhaust and muffler (right side)
    b.beam((0.12, -0.36, 0.18), (0.20, -0.36, -0.30), 0.06, 0.06, "exhaust")
    b.beam((0.20, -0.36, -0.30), (0.21, -0.14, -0.88), 0.11, 0.11, "chrome")
    # rear hugger and plate
    b.box(-0.07, 0.07, 0.02, 0.06, -1.02, -0.80, "frame")
    b.box(-0.10, 0.10, -0.06, 0.08, -1.03, -1.02, "plate")
    objs.append(b.to_object("Bike_Body", mat))

    f = Builder()   # steering parts, pivot = steering head
    for s in (-1, 1):
        f.beam((s * 0.09, 0.40, 0.57), (s * 0.09, 0.02, 0.66), 0.06, 0.06, "frame")
        f.beam((s * 0.09, 0.02, 0.66), (s * 0.09, BK_WY, BK_FZ), 0.045, 0.045, "chrome")
    f.box(-0.13, 0.13, 0.36, 0.44, 0.52, 0.62, "frame")                                     # triple clamp
    for s in (-1, 1):
        f.beam((s * 0.06, 0.44, 0.56), (s * 0.08, 0.56, 0.46), 0.03, 0.03, "frame")        # risers
        f.beam((s * 0.30, 0.56, 0.44), (s * 0.40, 0.56, 0.44), 0.04, 0.04, "seat")          # grips
        f.beam((s * 0.28, 0.56, 0.45), (s * 0.34, 0.74, 0.43), 0.02, 0.02, "frame")         # mirror stems
        x0, x1 = sorted((s * 0.30, s * 0.40))
        f.box(x0, x1, 0.73, 0.79, 0.41, 0.45, "black", {"back": "lens"})
    f.beam((-0.30, 0.56, 0.44), (0.30, 0.56, 0.44), 0.03, 0.03, "frame")                     # bar
    f.box(-0.13, 0.13, 0.22, 0.46, 0.62, 0.80, "bike")                                      # headlamp nacelle
    f.box(-0.12, 0.12, 0.46, 0.62, 0.66, 0.70, "visor")                                     # small screen
    f.box(-0.07, 0.07, 0.07, 0.11, 0.50, 0.98, "bike")                                      # front fender
    objs.append(f.to_object("Bike_Fork", mat, origin=HEAD))

    w = wheel(BK_R, 0.06, 0.24, spokes=3)
    for name, z in (("Wheel_F", BK_FZ), ("Wheel_R", BK_RZ)):
        o = w.to_object(name, mat)
        o.location = to_blender((0.0, BK_WY, z))
        objs.append(o)

    objs.append(lamp("HeadlampGlow", -0.08, 0.08, 0.28, 0.40, 0.80, 0.806, "lens", mat))
    objs.append(lamp("TailLamp", -0.07, 0.07, 0.22, 0.28, -0.99, -0.98, "taillamp", mat))
    for s, side in ((-1, "L"), (1, "R")):
        x0, x1 = sorted((s * 0.14, s * 0.21))
        objs.append(lamp("Indicator_F" + side, x0, x1, 0.30, 0.35, 0.70, 0.75, "amber", mat))
        x0, x1 = sorted((s * 0.13, s * 0.20))
        objs.append(lamp("Indicator_R" + side, x0, x1, 0.16, 0.21, -0.96, -0.92, "amber", mat))

    # rider: pelvis, torso, helmet, arms
    r = Builder()
    r.box(-0.17, 0.17, 0.22, 0.38, -0.42, -0.20, "trousers")
    r.beam((0.0, 0.34, -0.30), (0.0, 0.78, -0.06), 0.38, 0.22, "jacket")
    r.beam((0.0, 0.78, -0.06), (0.0, 0.86, -0.01), 0.10, 0.10, "jacket")                   # neck
    r.prism_x([(-0.10, 0.88), (-0.12, 0.98), (-0.06, 1.08), (0.06, 1.11), (0.16, 1.05),
               (0.18, 0.93), (0.11, 0.85), (-0.03, 0.84)], -0.13, 0.13, "helmet")
    r.box(-0.11, 0.11, 0.92, 1.02, 0.15, 0.19, "visor")
    for s in (-1, 1):
        sh, el, gr = (s * 0.20, 0.74, -0.06), (s * 0.27, 0.60, 0.14), (s * 0.34, 0.56, 0.41)
        r.beam(sh, el, 0.10, 0.10, "jacket")
        r.beam(el, gr, 0.09, 0.09, "jacket")
        x0, x1 = sorted((s * 0.29, s * 0.39))
        r.box(x0, x1, 0.52, 0.61, 0.38, 0.47, "boots")                                     # gloves
    objs.append(r.to_object("Rider_Body", mat))

    for s, side in ((-1, "L"), (1, "R")):
        hip = (s * HIP[0], HIP[1], HIP[2])
        knee = (s * KNEE[0], KNEE[1], KNEE[2])
        ankle = (s * ANKLE[0], ANKLE[1], ANKLE[2])
        t = Builder()
        t.beam(hip, knee, 0.15, 0.15, "trousers")
        objs.append(t.to_object("Rider_Thigh" + side, mat, origin=hip))
        sh = Builder()
        sh.beam(knee, ankle, 0.12, 0.12, "trousers")
        sh.beam(add(ankle, (0.0, 0.03, -0.04)), add(ankle, (0.0, -0.02, 0.14)), 0.11, 0.10, "boots")
        objs.append(sh.to_object("Rider_Shin" + side, mat, origin=knee))
    return objs


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        mesh_smooth_type="FACE", use_mesh_modifiers=True, add_leaf_bones=False,
        bake_anim=False, path_mode="STRIP", embed_textures=False)
    tris = sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)
    print(f"VEHICLE exported {os.path.basename(path)} objects={len(objs)} triangles={tris}")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for d in (OUT, os.path.dirname(BLEND_PATH)):
        os.makedirs(d, exist_ok=True)
    img = make_palette_image()
    mat = palette_material(img)
    truck = build_truck(mat)
    export(truck, os.path.join(OUT, "lowpoly_truck.fbx"))
    for o in truck:                    # free the names (Indicator_FL...) for the bike parts
        o.name = "Truck_" + o.name
    bike = build_bike(mat)
    export(bike, os.path.join(OUT, "lowpoly_bike.fbx"))
    for o in bike:                     # side by side in the .blend
        o.location.x -= 4.0
    img.filepath = PNG_PATH
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)


main()
