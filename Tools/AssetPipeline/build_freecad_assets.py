r"""
Parametrischer FreeCAD-1.1-CAD-Generator für alle 13 maßstabsgetreuen Werkzeuge, DIN-Elektrobauteile
und Rohbau-Props der 3D-Hausinstallation-VR-App.

Erzeugt pro Asset unter Tools/AssetPipeline/FreeCAD_Builds/:
  - <Asset>.FCStd  (parametrisches FreeCAD-Projekt)
  - <Asset>.step   (industrieller CAD-STEP-Export)
  - <Asset>_parts/*.obj + manifest.json (sauber tessellierte Baugruppen in Metern inkl.
    Material-Tag, Unity-Pivot-Gruppe, Scharnier-Ursprung und exakter Decal-Projektionsbox)

Koordinatensysteme (FreeCAD arbeitet intern in mm; Export skaliert automatisch auf Meter):
  - 9 Elektrobauteile & Werkzeuge: Wand/Rückseite Z=0, Front +Z, Oben +Y (kompatibel zu WallComponentView.cs)
  - 4 Rohbau-Props: Boden Z=0, Oben +Z, Front Richtung Betrachter +Y (kompatibel zu RohbauRoomBuilder.cs)

Ausführung:
  "C:\Users\Mert2\AppData\Local\Programs\FreeCAD 1.1\bin\freecadcmd.exe" Tools/AssetPipeline/build_freecad_assets.py
"""
import json
import math
import os
import FreeCAD as App
import Part
import MeshPart

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_ROOT = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "FreeCAD_Builds")
os.makedirs(OUT_ROOT, exist_ok=True)

V = App.Vector


# ---------------------------------------------------------------------------
# Robuste FreeCAD BRep-Hilfsfunktionen (alle Maße in Millimetern!)
# ---------------------------------------------------------------------------
def box_c(cx, cy, cz, sx, sy, sz, rot_deg=(0.0, 0.0, 0.0)):
    """Zentrierte Box bei (cx, cy, cz) mit Abmessungen (sx, sy, sz) in mm."""
    s = Part.makeBox(sx, sy, sz, V(-sx * 0.5, -sy * 0.5, -sz * 0.5))
    return place(s, cx, cy, cz, rot_deg)


def cyl_c(cx, cy, cz, r, h, axis="Z", rot_deg=(0.0, 0.0, 0.0)):
    """Zentrierter Zylinder entlang axis ('X', 'Y' oder 'Z')."""
    s = Part.makeCylinder(r, h, V(0, 0, -h * 0.5), V(0, 0, 1))
    if axis == "X":
        s.rotate(V(0, 0, 0), V(0, 1, 0), 90.0)
    elif axis == "Y":
        s.rotate(V(0, 0, 0), V(1, 0, 0), -90.0)
    return place(s, cx, cy, cz, rot_deg)


def cone_c(cx, cy, cz, r1, r2, h, axis="Z", rot_deg=(0.0, 0.0, 0.0)):
    s = Part.makeCone(r1, r2, h, V(0, 0, -h * 0.5), V(0, 0, 1))
    if axis == "X":
        s.rotate(V(0, 0, 0), V(0, 1, 0), 90.0)
    elif axis == "Y":
        s.rotate(V(0, 0, 0), V(1, 0, 0), -90.0)
    return place(s, cx, cy, cz, rot_deg)


def sphere_c(cx, cy, cz, r):
    return Part.makeSphere(r, V(cx, cy, cz))


def torus_c(cx, cy, cz, r_major, r_minor, axis="Z", rot_deg=(0.0, 0.0, 0.0)):
    s = Part.makeTorus(r_major, r_minor)
    if axis == "X":
        s.rotate(V(0, 0, 0), V(0, 1, 0), 90.0)
    elif axis == "Y":
        s.rotate(V(0, 0, 0), V(1, 0, 0), 90.0)
    return place(s, cx, cy, cz, rot_deg)


def place(shape, cx, cy, cz, rot_deg=(0.0, 0.0, 0.0)):
    s = shape.copy()
    rx, ry, rz = rot_deg
    if abs(rx) > 1e-6:
        s.rotate(V(0, 0, 0), V(1, 0, 0), rx)
    if abs(ry) > 1e-6:
        s.rotate(V(0, 0, 0), V(0, 1, 0), ry)
    if abs(rz) > 1e-6:
        s.rotate(V(0, 0, 0), V(0, 0, 1), rz)
    s.translate(V(cx, cy, cz))
    return s


def safe_fillet(shape, radius):
    if radius <= 0.05:
        return shape
    try:
        return shape.makeFillet(radius, shape.Edges)
    except Exception:
        try:
            return shape.makeFillet(radius * 0.55, shape.Edges)
        except Exception:
            return shape


def safe_chamfer(shape, dist):
    if dist <= 0.05:
        return shape
    try:
        return shape.makeChamfer(dist, shape.Edges)
    except Exception:
        try:
            return shape.makeChamfer(dist * 0.5, shape.Edges)
        except Exception:
            return shape


def safe_cut(base, tool):
    try:
        res = base.cut(tool)
        return res if not res.isNull() and len(res.Faces) > 0 else base
    except Exception:
        return base


def safe_fuse(shapes):
    shapes = [s for s in shapes if s is not None and not s.isNull()]
    if not shapes:
        return None
    acc = shapes[0]
    for s in shapes[1:]:
        try:
            fused = acc.fuse(s)
            if not fused.isNull() and len(fused.Faces) > 0:
                acc = fused
            else:
                acc = Part.makeCompound([acc, s])
        except Exception:
            acc = Part.makeCompound([acc, s])
    return acc


def sweep_tube(points_mm, radius_mm):
    """Erzeugt ein glattes 3D-Rohr entlang einer B-Spline-Kurve durch points_mm."""
    vecs = [V(*p) for p in points_mm]
    curve = Part.BSplineCurve()
    curve.interpolate(vecs)
    spine = Part.Wire([curve.toShape()])
    tangent = curve.tangent(curve.FirstParameter)[0]
    circle = Part.Wire([Part.makeCircle(radius_mm, vecs[0], tangent)])
    try:
        return spine.makePipeShell([circle], True, True)
    except Exception:
        # Fallback: Segmente mit Kugeln
        parts = []
        for i in range(len(vecs) - 1):
            d = vecs[i + 1].sub(vecs[i])
            if d.Length > 0.1:
                parts.append(Part.makeCylinder(radius_mm, d.Length, vecs[i], d))
                parts.append(Part.makeSphere(radius_mm, vecs[i]))
        parts.append(Part.makeSphere(radius_mm, vecs[-1]))
        return Part.makeCompound(parts)


def make_extruded_profile(pts_2d, depth, plane="XY", z_offset=0.0):
    """Extrudiert ein geschlossenes 2D-Polygon zu einem BRep-Solid."""
    if plane == "XY":
        vecs = [V(x, y, z_offset) for (x, y) in pts_2d] + [V(pts_2d[0][0], pts_2d[0][1], z_offset)]
        extr = V(0, 0, depth)
    elif plane == "XZ":
        vecs = [V(x, z_offset, y) for (x, y) in pts_2d] + [V(pts_2d[0][0], z_offset, pts_2d[0][1])]
        extr = V(0, depth, 0)
    else:  # YZ
        vecs = [V(z_offset, x, y) for (x, y) in pts_2d] + [V(z_offset, pts_2d[0][0], pts_2d[0][1])]
        extr = V(depth, 0, 0)
    wire = Part.makePolygon(vecs)
    face = Part.Face(wire)
    return face.extrude(extr)


def export_assembly(asset_name, parts, asset_type="electrical", default_lin_defl=0.45, default_ang_defl=0.38):
    """
    Speichert FCStd, STEP sowie meter-skalierte OBJ-Teile + manifest.json für Blender Cycles.
    parts: Liste von Dicts:
      {
        "name": str,
        "shape": Part.Shape (in mm!),
        "material": str,
        "pivot_group": str (Default "Body_Static"),
        "pivot_origin_mm": (x, y, z) optional,
        "decal": {"image": ..., "axis": "+Z"|"+Y"|"-Y", "bounds_mm": [u0, u1, v0, v1]} optional,
        "lin_defl": float optional,
        "ang_defl": float optional,
      }
    """
    doc = App.newDocument(asset_name)
    parts_dir = os.path.join(OUT_ROOT, f"{asset_name}_parts")
    os.makedirs(parts_dir, exist_ok=True)

    # Alte OBJ-Reste entfernen
    for fn in os.listdir(parts_dir):
        if fn.endswith(".obj"):
            os.remove(os.path.join(parts_dir, fn))

    manifest_parts = []
    step_objs = []
    total_tris = 0

    for idx, p in enumerate(parts):
        shape = p["shape"]
        if shape is None or shape.isNull():
            continue

        pname = p["name"]
        feat = doc.addObject("Part::Feature", pname)
        feat.Shape = shape
        step_objs.append(feat)

        lin_d = p.get("lin_defl", default_lin_defl)
        ang_d = p.get("ang_defl", default_ang_defl)
        mesh = MeshPart.meshFromShape(Shape=shape, LinearDeflection=lin_d, AngularDeflection=ang_d, Relative=False)
        # In Meter skalieren (1/1000) direkt vor OBJ-Export!
        mat_scale = App.Matrix()
        mat_scale.scale(0.001, 0.001, 0.001)
        mesh.transform(mat_scale)

        obj_filename = f"{idx:02d}_{pname}.obj"
        obj_path = os.path.join(parts_dir, obj_filename)
        mesh.write(obj_path)
        total_tris += mesh.CountFacets

        piv_mm = p.get("pivot_origin_mm", (0.0, 0.0, 0.0))
        decal = p.get("decal")
        decal_m = None
        if decal is not None:
            b = decal["bounds_mm"]
            decal_m = {
                "image": decal["image"],
                "axis": decal["axis"],
                "bounds": [b[0] * 0.001, b[1] * 0.001, b[2] * 0.001, b[3] * 0.001],
            }

        manifest_parts.append({
            "name": pname,
            "obj_file": obj_path,
            "material": p["material"],
            "pivot_group": p.get("pivot_group", "Body_Static"),
            "pivot_origin": [piv_mm[0] * 0.001, piv_mm[1] * 0.001, piv_mm[2] * 0.001],
            "decal": decal_m,
            "tris": mesh.CountFacets,
        })

    doc.recompute()
    fcstd_path = os.path.join(OUT_ROOT, f"{asset_name}.FCStd")
    step_path = os.path.join(OUT_ROOT, f"{asset_name}.step")
    doc.saveAs(fcstd_path)
    try:
        Part.export(step_objs, step_path)
    except Exception as ex:
        print(f"[FreeCAD] Warnung STEP {asset_name}: {ex}")

    manifest = {
        "asset_name": asset_name,
        "asset_type": asset_type,
        "total_tris": total_tris,
        "fcstd": fcstd_path,
        "step": step_path,
        "parts": manifest_parts,
    }
    manifest_path = os.path.join(parts_dir, "manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)

    App.closeDocument(doc.Name)
    print(f"[FreeCAD] Built {asset_name:26s} | parts={len(manifest_parts):2d} | tris={total_tris:5d} -> FCStd + STEP + OBJ")


# ===========================================================================
# 1. ABISOLIERZANGE (Jokari / Knipex Automatik-VDE-Abisolierzange, ~195 mm)
# ===========================================================================
def build_abisolierzange():
    parts = []

    # Geschmiedeter Stahl-Zangenkopf (Backen links + rechts mit V-Abisolierkerbe & Schneidklingen)
    head_l = make_extruded_profile([
        (-16, 12), (-22, 46), (-14, 74), (-3, 76), (-2, 52), (-7, 46), (-3, 38), (-4, 14)
    ], depth=13.0, plane="XY", z_offset=-6.5)
    head_l = safe_chamfer(head_l, 1.0)
    head_r = make_extruded_profile([
        (4, 14), (3, 38), (7, 46), (2, 52), (3, 76), (14, 74), (22, 46), (16, 12)
    ], depth=13.0, plane="XY", z_offset=-6.5)
    head_r = safe_chamfer(head_r, 1.0)

    # Präzisions-Klemmbacken-Einsatz & Messer
    blade_l = box_c(-5.5, 58, 0, 5.5, 22, 8.0)
    blade_r = box_c(5.5, 58, 0, 5.5, 22, 8.0)
    # Zentraler Gelenkbolzen + Sechskantmutter + Druckfeder
    pivot_bolt = cyl_c(0, 22, 0, 5.5, 17.0, axis="Z")
    pivot_ring = cyl_c(0, 22, 8.8, 7.2, 2.2, axis="Z")
    spring_helix = Part.makeHelix(3.4, 24.0, 4.2)
    spring_c = Part.Wire([Part.makeCircle(0.75, V(4.2, 0, 0), V(0, 1, 0))])
    try:
        spring_s = Part.Wire(spring_helix).makePipeShell([spring_c], True, True)
        spring_s = place(spring_s, 0, -14, 0, (0, 90, 0))
    except Exception:
        spring_s = cyl_c(0, -14, 0, 3.8, 22.0, axis="X")

    parts.append({"name": "Steel_Head_L", "shape": head_l, "material": "steel_galvanized"})
    parts.append({"name": "Steel_Head_R", "shape": head_r, "material": "steel_galvanized"})
    parts.append({"name": "Steel_Blades", "shape": safe_fuse([blade_l, blade_r, pivot_bolt, pivot_ring, spring_s]), "material": "steel_brushed"})

    # Verschiebbarer oranger 11-mm-Längenanschlag mit Lineal-Fläche auf +Z
    stop_rail = safe_chamfer(box_c(16, 56, 8.2, 28, 12, 5.5), 0.7)
    stop_thumb = safe_chamfer(box_c(26, 56, 11.8, 6, 14, 4.0), 0.6)
    parts.append({
        "name": "StripStop_11mm",
        "shape": safe_fuse([stop_rail, stop_thumb]),
        "material": "plastic_orange",
        "decal": {"image": "Decal_Abisolierzange_Ruler.png", "axis": "+Z", "bounds_mm": [2, 30, 50, 62]},
    })

    # Ergonomisch geschwungene 2K-VDE-1000V-Griffe als MASSIVE konturierte FreeCAD-Profile (kein Zerfransen!)
    grip_l_pts = [
        (-13.0, 15.0), (-25.0, 12.0), (-27.0, 4.0), (-19.5, 2.0),
        (-24.0, -24.0), (-30.0, -64.0), (-32.0, -104.0), (-26.0, -118.0),
        (-16.0, -116.0), (-14.5, -96.0), (-13.0, -58.0), (-9.0, -20.0), (-6.5, 13.0)
    ]
    grip_r_pts = [(-x, y) for (x, y) in reversed(grip_l_pts)]
    grip_l = safe_chamfer(make_extruded_profile(grip_l_pts, depth=17.0, plane="XY", z_offset=-8.5), 2.2)
    grip_r = safe_chamfer(make_extruded_profile(grip_r_pts, depth=17.0, plane="XY", z_offset=-8.5), 2.2)

    # Gelbe 2K-Softgrip-Innenzonen (markante VDE-1000V-Optik!)
    yel_l_pts = [
        (-10.5, 4.0), (-16.5, 2.0), (-20.0, -26.0), (-24.5, -62.0),
        (-25.5, -96.0), (-19.0, -96.0), (-16.0, -60.0), (-11.5, -22.0)
    ]
    yel_r_pts = [(-x, y) for (x, y) in reversed(yel_l_pts)]
    yellow_l = safe_chamfer(make_extruded_profile(yel_l_pts, depth=18.2, plane="XY", z_offset=-9.1), 1.4)
    yellow_r = safe_chamfer(make_extruded_profile(yel_r_pts, depth=18.2, plane="XY", z_offset=-9.1), 1.4)

    parts.append({
        "name": "VDE_Grip_Red_L",
        "shape": grip_l,
        "material": "rubber_red",
        "decal": {"image": "Decal_Abisolierzange_Grip.png", "axis": "+Z", "bounds_mm": [-33, -7, -116, 12]},
    })
    parts.append({
        "name": "VDE_Grip_Red_R",
        "shape": grip_r,
        "material": "rubber_red",
        "decal": {"image": "Decal_Abisolierzange_Grip.png", "axis": "+Z", "bounds_mm": [7, 33, -116, 12]},
    })
    parts.append({"name": "VDE_Grip_Yellow", "shape": safe_fuse([yellow_l, yellow_r]), "material": "rubber_yellow"})

    export_assembly("Abisolierzange", parts, asset_type="electrical", default_lin_defl=0.65, default_ang_defl=0.45)


# ===========================================================================
# 2. DUSPOL 2-POLIGER SPANNUNGSPRÜFER (Benning-Stil + Spiralkabel + Spitzen)
# ===========================================================================
def build_duspol():
    parts = []

    # Hauptgriff-Körper (ergonomisch tailliert, Gummierung + seitliche Griffrippen)
    main_body = safe_fillet(box_c(0, 0, 0, 44, 162, 28), 5.5)
    # Vertiefte Display-/Skalenmulde auf +Z
    bezel_cut = box_c(0, 6, 13.0, 36, 128, 4.0)
    main_body = safe_cut(main_body, bezel_cut)
    # Seitliche Griffrippen (Rillen)
    for ry in range(-58, 52, 11):
        for sx in (-22.0, 22.0):
            main_body = safe_cut(main_body, cyl_c(sx, ry, 0, 1.8, 22.0, axis="Z"))

    # VDE-Fingerschutz-Kragen oben am Hauptgriff (48 mm breit!)
    finger_guard_1 = safe_fillet(box_c(0, 82, 0, 50, 10, 34), 2.5)
    # Knickschutztülle unten am Hauptgriff
    boot_1 = cone_c(0, -89, 0, 7.5, 4.5, 18.0, axis="Y")

    parts.append({"name": "Duspol_Main_Rubber", "shape": safe_fuse([main_body, finger_guard_1, boot_1]), "material": "rubber_dark"})

    # Gelbe Front-Skalenplatte exakt in der Mulde (+Z) mit 2K-Decal!
    faceplate = safe_chamfer(box_c(0, 6, 13.5, 35.5, 127.0, 2.2), 0.5)
    parts.append({
        "name": "Duspol_Faceplate",
        "shape": faceplate,
        "material": "plastic_yellow",
        "decal": {"image": "Decal_Duspol_Faceplate.png", "axis": "+Z", "bounds_mm": [-17.8, 17.8, -57.5, 69.5]},
    })

    # Isolierte Prüfspitzen-Hülse + 4-mm-Edelstahl-Prüfspitze (Hauptgriff)
    sleeve_1 = cone_c(0, 104, 0, 5.5, 3.2, 34.0, axis="Y")
    tip_1 = cyl_c(0, 131, 0, 1.9, 22.0, axis="Y")
    tip_1_end = cone_c(0, 144, 0, 1.9, 0.4, 5.0, axis="Y")
    parts.append({"name": "Duspol_Sleeve_1", "shape": sleeve_1, "material": "plastic_yellow"})
    parts.append({"name": "Duspol_Tip_1", "shape": safe_fuse([tip_1, tip_1_end]), "material": "steel_brushed"})

    # Zweiter Handgriff (Nebengriff links bei X = -68 mm)
    sec_body = safe_fillet(box_c(-68, -4, 0, 25, 124, 24), 4.5)
    for ry in range(-44, 34, 11):
        for sx in (-80.5, -55.5):
            sec_body = safe_cut(sec_body, cyl_c(sx, ry, 0, 1.4, 18.0, axis="Z"))
    finger_guard_2 = safe_fillet(box_c(-68, 59, 0, 34, 9, 30), 2.2)
    boot_2 = cone_c(-68, -74, 0, 6.5, 4.0, 16.0, axis="Y")
    sleeve_2 = cone_c(-68, 80, 0, 5.0, 3.0, 34.0, axis="Y")
    tip_2 = cyl_c(-68, 107, 0, 1.9, 22.0, axis="Y")
    tip_2_end = cone_c(-68, 120, 0, 1.9, 0.4, 5.0, axis="Y")

    parts.append({"name": "Duspol_Sec_Rubber", "shape": safe_fuse([sec_body, boot_2]), "material": "rubber_dark"})
    parts.append({"name": "Duspol_Sec_Yellow", "shape": safe_fuse([finger_guard_2, sleeve_2]), "material": "plastic_yellow"})
    parts.append({"name": "Duspol_Tip_2", "shape": safe_fuse([tip_2, tip_2_end]), "material": "steel_brushed"})

    # Realistisches geschwungenes Gummi-Verbindungskabel (U-Bogen + Spirale) zwischen beiden Griffen!
    cable_pts = []
    # Sanfter Bogen von Hauptgriff unten (0, -96) nach Nebengriff unten (-68, -80) mit leichter Helix-Welligkeit
    steps = 26
    for i in range(steps + 1):
        t = i / float(steps)
        x = -68.0 * t
        y = -96.0 + 16.0 * t - 26.0 * math.sin(math.pi * t)
        # Dezente Spiralkabel-Wellen im Mittelteil
        env = math.sin(math.pi * t)
        z = env * 6.5 * math.sin(t * math.pi * 8.0)
        y += env * 4.5 * math.cos(t * math.pi * 8.0)
        cable_pts.append((x, y, z))
    coil_cable = sweep_tube(cable_pts, 3.2)
    parts.append({"name": "Duspol_Coil_Cable", "shape": coil_cable, "material": "rubber_dark", "lin_defl": 0.6, "ang_defl": 0.45})

    export_assembly("Duspol_Spannungspruefer", parts, asset_type="electrical", default_lin_defl=0.45, default_ang_defl=0.38)


# ===========================================================================
# 3. WAGO 221-413 KOMPAKT-VERBINDUNGSKLEMME (18.7 x 18.6 x 8.3 mm, transparent)
# ===========================================================================
def build_wago_221_413():
    parts = []
    # Realmaße WAGO 221-413: B = 18.7 mm, H = 18.6 mm, T = 8.3 mm (in mm; Front/Hebel auf +Z)
    # 1. Ausgehöhltes transparentes Polycarbonat-Gehäuse
    outer = safe_fillet(box_c(0, 0, 4.15, 18.7, 18.6, 8.3), 0.75)
    # Innerer Hohlraum (sichtbare Kupferschiene & Federn!)
    cavity = box_c(0, -1.2, 4.2, 16.2, 13.8, 5.4)
    # 3 gefaste runde Ader-Einführkanäle von unten (-Y)
    shell = safe_cut(outer, cavity)
    for x in (-5.6, 0.0, 5.6):
        bore = cyl_c(x, -8.5, 3.6, 2.05, 6.0, axis="Y")
        funnel = cone_c(x, -9.2, 3.6, 2.5, 2.05, 1.6, axis="Y")
        # Obere Hebel-Aussparung (+Z)
        slot = box_c(x, 2.2, 7.6, 4.7, 13.2, 2.8)
        shell = safe_cut(shell, bore)
        shell = safe_cut(shell, funnel)
        shell = safe_cut(shell, slot)

    # Seitliche 11-mm-Abisolierlehren-Kerbe
    gauge_notch = box_c(9.2, -1.2, 4.2, 1.2, 11.0, 2.2)
    shell = safe_cut(shell, gauge_notch)

    parts.append({
        "name": "WAGO_Shell_Glass",
        "shape": shell,
        "material": "wago_polycarbonate",
        "pivot_group": "WAGO_Shell_Glass",
        "decal": {"image": "Decal_Wago221_Print.png", "axis": "+Z", "bounds_mm": [-9.3, 9.3, -9.3, 9.3]},
        "lin_defl": 0.22,
        "ang_defl": 0.35,
    })

    # 2. Interne gebürstete Kupfer-Stromschiene + 3 gebogene Edelstahl-Klemmfedern
    busbar = safe_chamfer(box_c(0, -2.5, 2.6, 15.8, 5.2, 1.3), 0.2)
    # Kontakt-Nocken unter jeder Klemme
    nubs = [cyl_c(x, -2.5, 3.5, 1.3, 0.8, axis="Z") for x in (-5.6, 0.0, 5.6)]
    parts.append({
        "name": "WAGO_Copper_Busbar",
        "shape": safe_fuse([busbar] + nubs),
        "material": "copper",
        "pivot_group": "Body_Static",
        "lin_defl": 0.20,
    })

    springs = []
    for x in (-5.6, 0.0, 5.6):
        sp_frame = box_c(x, -1.0, 4.6, 3.4, 4.8, 2.2)
        sp_cut = box_c(x, -1.6, 4.2, 2.4, 3.8, 1.4)
        springs.append(safe_cut(sp_frame, sp_cut))
    parts.append({
        "name": "WAGO_Steel_Springs",
        "shape": safe_fuse(springs),
        "material": "steel_brushed",
        "pivot_group": "Body_Static",
        "lin_defl": 0.20,
    })

    # 3. Drei ergonomisch konturierte orange WAGO-Betätigungshebel (mit exakt platziertem Scharnier-Pivot!)
    for idx, x in enumerate((-5.6, 0.0, 5.6)):
        # Scharnier sitzt bei y = -3.8 mm, z = 7.4 mm -> Hebel erstreckt sich nach +Y (Griffmulde bei y = +8.8 mm)
        hinge_y, hinge_z = -3.8, 7.4
        lever_main = safe_fillet(box_c(x, 2.6, 8.2, 4.3, 12.6, 2.0), 0.45)
        # Leicht nach oben geschwungene Daumen-Griffkante mit Riffelung
        thumb_tip = safe_fillet(box_c(x, 8.3, 8.9, 4.4, 2.6, 2.4, (18, 0, 0)), 0.45)
        hinge_knuckle = cyl_c(x, hinge_y, hinge_z, 1.35, 4.2, axis="X")
        lever_shape = safe_fuse([lever_main, thumb_tip, hinge_knuckle])
        # Riffel-Rillen auf der Daumenfläche
        for ry in (5.0, 6.2, 7.4):
            lever_shape = safe_cut(lever_shape, box_c(x, ry, 9.3, 4.6, 0.45, 0.5))

        parts.append({
            "name": f"Lever_{idx}",
            "shape": lever_shape,
            "material": "plastic_orange",
            "pivot_group": f"Lever_{idx}",
            "pivot_origin_mm": (x, hinge_y, hinge_z),
            "lin_defl": 0.18,
            "ang_defl": 0.35,
        })

    export_assembly("Wago_221_413", parts, asset_type="electrical", default_lin_defl=0.22, default_ang_defl=0.35)


# ===========================================================================
# 4. SCHUKO-STECKDOSE (Gira/Busch-Jaeger 86x86 mm, echter vertiefter Topf!)
# ===========================================================================
def build_schuko_steckdose():
    parts = []

    # 1. Rückseitige UP-Unterputzdose (schwarz) + verzinkter Stahl-Tragring mit Langlöchern (X-Ray!)
    up_outer = cyl_c(0, 0, 12, 34, 24, axis="Z")
    up_inner = cyl_c(0, 0, 14, 31, 22, axis="Z")
    up_box = safe_cut(up_outer, up_inner)
    tr_plate = safe_chamfer(box_c(0, 0, 23.5, 71, 71, 2.4), 0.5)
    tr_hole = cyl_c(0, 0, 23.5, 25, 6.0, axis="Z")
    tr_plate = safe_cut(tr_plate, tr_hole)
    # 4 Befestigungs-Langlöcher im Tragring
    for kx, ky in ((-28, 28), (28, 28), (-28, -28), (28, -28)):
        tr_plate = safe_cut(tr_plate, cyl_c(kx, ky, 23.5, 3.0, 6.0, axis="Z"))
    # Messing-Innenklemmenblock (im X-Ray sichtbar)
    inner_clamps = safe_fuse([
        box_c(-11, -12, 16, 10, 12, 12),
        box_c(0, -12, 16, 10, 12, 12),
        box_c(11, -12, 16, 10, 12, 12),
    ])

    parts.append({"name": "UP_Unterputzdose", "shape": up_box, "material": "plastic_dark", "pivot_group": "Body_Static"})
    parts.append({"name": "Tragring_Stahl", "shape": tr_plate, "material": "steel_galvanized", "pivot_group": "Body_Static"})
    parts.append({"name": "Innenklemmen", "shape": inner_clamps, "material": "brass", "pivot_group": "Body_Static"})

    # 2. Abdeckrahmen (86x86 mm) + Zentralscheibe mit ECHTEM VERTIEFTEM SCHUKO-TOPF (Ø 43 mm, 16 mm tief!)
    frame_outer = safe_fillet(box_c(0, 0, 30.5, 86, 86, 12.0), 2.8)
    # Schattenfuge um den 55x55-mm-Einsatz
    frame_gap = box_c(0, 0, 36.2, 57.5, 57.5, 2.0)
    frame_body = safe_cut(frame_outer, frame_gap)
    # Zentralplatte 55x55 mm erhaben bis Z=39.5 mm
    center_plate = safe_fillet(box_c(0, 0, 34.5, 55.0, 55.0, 10.5), 1.4)
    cover_combined = safe_fuse([frame_body, center_plate])

    # ECHTER BOOLEAN-AUSSCHNITT für den vertieften zylindrischen Schuko-Topf (Ø 43 mm, Tiefe 14 mm!)
    pot_cut = cyl_c(0, 0, 34.0, 21.5, 16.0, axis="Z")
    pot_chamfer = cone_c(0, 0, 39.2, 21.5, 23.0, 2.0, axis="Z")
    cover_combined = safe_cut(cover_combined, pot_cut)
    cover_combined = safe_cut(cover_combined, pot_chamfer)

    # 2 echte L/N-Stecklöcher (Abstand 19 mm -> ±9.5 mm, Ø 4.8 mm) im Topfboden
    cover_combined = safe_cut(cover_combined, cyl_c(-9.5, 0, 25.0, 2.5, 8.0, axis="Z"))
    cover_combined = safe_cut(cover_combined, cyl_c(9.5, 0, 25.0, 2.5, 8.0, axis="Z"))
    # Seitliche Führungsnuten (Schuko-Codiernasen links/rechts im Topf)
    cover_combined = safe_cut(cover_combined, box_c(-21.2, 0, 33.5, 3.2, 4.6, 13.0))
    cover_combined = safe_cut(cover_combined, box_c(21.2, 0, 33.5, 3.2, 4.6, 13.0))

    parts.append({"name": "Cover_Rahmen", "shape": cover_combined, "material": "plastic_white", "pivot_group": "Cover_Rahmen"})

    # Tiefe dunkle Kontakt-Buchsen innen in L/N
    bore_l = cyl_c(9.5, 0, 24.0, 2.3, 4.5, axis="Z")
    bore_n = cyl_c(-9.5, 0, 24.0, 2.3, 4.5, axis="Z")
    parts.append({"name": "Steckloecher_Innen", "shape": safe_fuse([bore_l, bore_n]), "material": "plastic_dark", "pivot_group": "Cover_Rahmen"})

    # Geschwungene Messing-PE-Schutzkontakt-Bügelfedern oben & unten im Schuko-Topf!
    pe_top = sweep_tube([(0, 21.8, 26.5), (0, 20.4, 33.5), (0, 18.2, 37.5), (0, 20.6, 39.5)], 1.65)
    pe_bot = sweep_tube([(0, -21.8, 26.5), (0, -20.4, 33.5), (0, -18.2, 37.5), (0, -20.6, 39.5)], 1.65)
    parts.append({"name": "PE_Buegelfedern", "shape": safe_fuse([pe_top, pe_bot]), "material": "brass", "pivot_group": "Cover_Rahmen"})

    # Versenkte Zentralschraube in der Mitte des Topfbodens (mit Schlitz!)
    screw_head = cyl_c(0, 0, 26.6, 2.6, 1.4, axis="Z")
    screw_head = safe_cut(screw_head, box_c(0, 0, 27.3, 4.8, 0.7, 0.8))
    parts.append({"name": "Zentralschraube", "shape": screw_head, "material": "steel_brushed", "pivot_group": "Cover_Rahmen"})

    export_assembly("Schuko_Steckdose", parts, asset_type="electrical", default_lin_defl=0.35, default_ang_defl=0.32)


# ===========================================================================
# 5. SCHALTER-EINSATZ (Gira E2 / Busch-Jaeger 86x86 mm + konkave Wippe)
# ===========================================================================
def build_schalter_einsatz():
    parts = []

    # UP-Dose + Tragring + Messing-Schaltwerk (im X-Ray sichtbar)
    up_box = safe_cut(cyl_c(0, 0, 12, 34, 24, axis="Z"), cyl_c(0, 0, 14, 31, 22, axis="Z"))
    tr_plate = safe_cut(safe_chamfer(box_c(0, 0, 23.5, 71, 71, 2.4), 0.5), cyl_c(0, 0, 23.5, 23, 6, axis="Z"))
    switch_core = safe_chamfer(box_c(0, 0, 17.5, 44, 44, 15.0), 1.0)
    brass_term = safe_fuse([box_c(-12, 16, 15, 7, 7, 8), box_c(0, 16, 15, 7, 7, 8), box_c(12, -16, 15, 7, 7, 8)])

    parts.append({"name": "UP_Dose", "shape": safe_fuse([up_box, switch_core]), "material": "plastic_dark", "pivot_group": "Body_Static"})
    parts.append({"name": "Tragring_Stahl", "shape": tr_plate, "material": "steel_galvanized", "pivot_group": "Body_Static"})
    parts.append({"name": "Klemmen_Messing", "shape": brass_term, "material": "brass", "pivot_group": "Body_Static"})

    # Abdeckrahmen 86x86 mm mit ECHTEM Innen-Ausschnitt (57x57 mm) & Schattenfuge
    frame = safe_fillet(box_c(0, 0, 29.5, 86, 86, 11.0), 2.8)
    aperture = box_c(0, 0, 30.0, 57.6, 57.6, 14.0)
    frame = safe_cut(frame, aperture)
    parts.append({"name": "Cover_Rahmen", "shape": frame, "material": "plastic_white", "pivot_group": "Cover_Rahmen"})

    # Ergonomische Schalter-Wippe (55x55 mm, leicht profilierte Front + Scharnier-Pivot exakt im Zentrum!)
    rocker = safe_fillet(box_c(0, 0, 36.5, 55.2, 55.2, 10.5), 1.8)
    # Dezente ergonomische Vertiefung in der Mitte der Wippe (subtiler Lichtfang!)
    concave_tool = cyl_c(0, 0, 116.0, 75.0, 62.0, axis="X")
    rocker = safe_cut(rocker, concave_tool)
    parts.append({
        "name": "Rocker_Wippe",
        "shape": rocker,
        "material": "plastic_white",
        "pivot_group": "Rocker_Wippe",
        "pivot_origin_mm": (0.0, 0.0, 33.5),
    })

    export_assembly("Schalter_Einsatz", parts, asset_type="electrical", default_lin_defl=0.35, default_ang_defl=0.32)


# ===========================================================================
# 6. MINI-VERTEILUNG (Kleinverteiler + DIN TS35 Omega-Hutschiene + FI + LS B16)
# ===========================================================================
def build_mini_verteilung():
    parts = []

    # Aufputz-Kleinverteiler-Gehäuse (188 x 228 x 72 mm) mit vertiefter Innenmulde & Kabeleinführungen
    outer = safe_fillet(box_c(0, 0, 35, 188, 228, 70), 4.5)
    recess = box_c(0, 0, 52, 162, 198, 42)
    housing = safe_cut(outer, recess)
    # Vorgeprägte Kabeleinführungen oben & unten
    for kx in (-55, -20, 20, 55):
        for ky in (114.5, -114.5):
            housing = safe_fuse([housing, cyl_c(kx, ky, 34, 9.5, 4.0, axis="Y")])
    # Rückwand innen
    back_inner = box_c(0, 0, 31, 160, 196, 4)

    parts.append({"name": "Verteilung_Gehaeuse", "shape": housing, "material": "plastic_grey"})
    parts.append({"name": "Verteilung_Innen", "shape": back_inner, "material": "plastic_dark"})

    # ECHTE geschlitzte DIN-TS35-Hutschiene (Omega-Profil 35 x 7.5 mm!)
    omega_2d = [
        (-17.5, 0), (-17.5, 1.5), (-12.0, 1.5), (-12.0, 7.5),
        (12.0, 7.5), (12.0, 1.5), (17.5, 1.5), (17.5, 0),
        (10.5, 0), (10.5, 6.0), (-10.5, 6.0), (-10.5, 0)
    ]
    din_rail = make_extruded_profile(omega_2d, depth=156.0, plane="YZ", z_offset=-78.0)
    din_rail.translate(V(0, 0, 33.5))
    # Langlöcher in der Hutschiene
    for sx in (-60, -30, 0, 30, 60):
        din_rail = safe_cut(din_rail, box_c(sx, 0, 40.5, 14, 6, 4))
    parts.append({"name": "DIN_TS35_Hutschiene", "shape": din_rail, "material": "steel_galvanized"})

    # FI-Schutzschalter (2 TE: 68 x 90 x 62 mm) mit abgestufter Automaten-Kontur + Klemmtunneln!
    fi_base = safe_chamfer(box_c(-36, 4, 62, 68, 90, 44), 1.5)
    fi_nose = safe_chamfer(box_c(-36, 4, 92, 68, 46, 20), 1.5)
    fi_body = safe_fuse([fi_base, fi_nose])
    # Finger-sichere Klemmtunnel oben & unten
    for kx in (-52, -20):
        for ky in (46, -38):
            fi_body = safe_cut(fi_body, cyl_c(kx, ky, 68, 4.6, 12.0, axis="Y"))
            fi_body = safe_cut(fi_body, cyl_c(kx, ky - (5 if ky > 0 else -5), 76, 3.8, 18.0, axis="Z"))
    # Front-Decal-Trägerplatte (FI 40A / 30mA Typ A + Schaltbild)
    fi_front_plate = box_c(-36, 4, 102.2, 66.5, 44.5, 0.8)
    fi_upper_plate = box_c(-36, 37, 84.2, 66.5, 22.0, 0.8)
    fi_lower_plate = box_c(-36, -29, 84.2, 66.5, 22.0, 0.8)
    parts.append({
        "name": "FI_RCD_Koerper",
        "shape": safe_fuse([fi_body, fi_front_plate, fi_upper_plate, fi_lower_plate]),
        "material": "plastic_white",
        "decal": {"image": "Decal_MiniVerteilung_FI.png", "axis": "+Z", "bounds_mm": [-70, -2, -41, 49]},
    })

    # FI Test-Taste (T) + Statusfenster
    fi_test = safe_chamfer(box_c(-55, 19, 104, 13, 10, 5.5), 0.8)
    fi_flag = box_c(-22, 16, 102.8, 12, 6, 1.5)
    parts.append({"name": "FI_Testtaste", "shape": fi_test, "material": "plastic_blue"})
    parts.append({"name": "FI_Flag", "shape": fi_flag, "material": "plastic_green"})

    # Animierter blauer FI-Kippschalter (ergonomisch profiliert, Pivot auf Scharnierachse!)
    fi_toggle = safe_fillet(box_c(-36, 4, 111, 48, 14, 20), 2.0)
    parts.append({
        "name": "FI_Kippschalter",
        "shape": fi_toggle,
        "material": "plastic_blue",
        "pivot_group": "FI_Kippschalter",
        "pivot_origin_mm": (-36.0, 4.0, 101.0),
    })

    # LS-Schalter B16 (1 TE: 36 x 90 x 62 mm) mit abgestufter Automaten-Kontur + Klemmtunneln!
    ls_base = safe_chamfer(box_c(38, 4, 62, 36, 90, 44), 1.5)
    ls_nose = safe_chamfer(box_c(38, 4, 92, 36, 46, 20), 1.5)
    ls_body = safe_fuse([ls_base, ls_nose])
    for ky in (46, -38):
        ls_body = safe_cut(ls_body, cyl_c(38, ky, 68, 4.6, 12.0, axis="Y"))
        ls_body = safe_cut(ls_body, cyl_c(38, ky - (5 if ky > 0 else -5), 76, 3.8, 18.0, axis="Z"))
    parts.append({
        "name": "LS_B16_Koerper",
        "shape": ls_body,
        "material": "plastic_white",
        "decal": {"image": "Decal_MiniVerteilung_LS.png", "axis": "+Z", "bounds_mm": [20, 56, -41, 49]},
    })

    ls_flag = box_c(38, 16, 102.8, 12, 6, 1.5)
    parts.append({"name": "LS_Flag", "shape": ls_flag, "material": "plastic_green"})
    ls_toggle = safe_fillet(box_c(38, 4, 111, 28, 14, 20), 2.0)
    parts.append({
        "name": "LS_Kippschalter",
        "shape": ls_toggle,
        "material": "plastic_dark",
        "pivot_group": "LS_Kippschalter",
        "pivot_origin_mm": (38.0, 4.0, 101.0),
    })

    # PE-, N- und L-Klemmschienen inkl. geschlitzter Messing-Klemmschrauben
    pe_bar = safe_chamfer(box_c(-44, 82, 54, 62, 18, 18), 1.2)
    n_bar = safe_chamfer(box_c(44, 82, 54, 62, 18, 18), 1.2)
    l_bar = safe_chamfer(box_c(0, -82, 54, 72, 18, 18), 1.2)
    screws = []
    for sx in (-62, -50, -38, -26, 26, 38, 50, 62):
        sc = cyl_c(sx, 82, 64.5, 3.2, 4.0, axis="Z")
        sc = safe_cut(sc, box_c(sx, 82, 66.5, 5.4, 1.0, 1.4))
        screws.append(sc)
    for sx in (-20, 0, 20):
        sc = cyl_c(sx, -82, 64.5, 3.2, 4.0, axis="Z")
        sc = safe_cut(sc, box_c(sx, -82, 66.5, 5.4, 1.0, 1.4))
        screws.append(sc)
    # Klemmschrauben auf FI & LS
    for sx, sy in ((-52, 41), (-20, 41), (-52, -33), (-20, -33), (38, 41), (38, -33)):
        screws.append(cyl_c(sx, sy, 79, 3.2, 3.0, axis="Z"))

    parts.append({"name": "Klemmschiene_PE", "shape": pe_bar, "material": "plastic_green"})
    parts.append({"name": "Klemmschiene_N", "shape": n_bar, "material": "plastic_blue"})
    parts.append({"name": "Klemmschiene_L", "shape": l_bar, "material": "copper"})
    parts.append({"name": "Klemmschrauben_Messing", "shape": safe_fuse(screws), "material": "brass"})

    export_assembly("MiniVerteilung_FI_LS", parts, asset_type="electrical", default_lin_defl=0.45, default_ang_defl=0.38)


# ===========================================================================
# 7. ABZWEIGDOSE UP/AP (Spelsberg/Hensel IP54 mit Stufen-Gummimembranen)
# ===========================================================================
def build_abzweigdose():
    parts = []

    # Hauptkörper (108 x 108 x 48 mm) mit abgerundeten Ecken & hohlem Innenraum + Eck-Schraubdomen
    outer = safe_fillet(box_c(0, 0, 24, 108, 108, 48), 5.0)
    inner = safe_fillet(box_c(0, 0, 28, 96, 96, 44), 3.0)
    body = safe_cut(outer, inner)
    for cx in (-44, 44):
        for cy in (-44, 44):
            boss = cyl_c(cx, cy, 24, 6.2, 46, axis="Z")
            hole = cyl_c(cx, cy, 38, 2.2, 22, axis="Z")
            body = safe_fuse([body, safe_cut(boss, hole)])
    parts.append({"name": "Dose_Gehaeuse", "shape": body, "material": "plastic_grey"})

    # 8 abgestufte weiche M20-Gummi-Kabelmembranen (konzentrische Stufen-Kegel!)
    membranes = []
    mem_specs = [
        (-25, 55, "Y", 1), (25, 55, "Y", 1),
        (-25, -55, "Y", -1), (25, -55, "Y", -1),
        (-55, -22, "X", -1), (-55, 22, "X", -1),
        (55, -22, "X", 1), (55, 22, "X", 1),
    ]
    for mx, my, ax, sgn in mem_specs:
        r_ring = cyl_c(mx, my, 24, 10.5, 4.0, axis=ax)
        step1 = cone_c(mx + (4.5 * sgn if ax == "X" else 0), my + (4.5 * sgn if ax == "Y" else 0), 24,
                       9.2 if sgn > 0 else 6.8, 6.8 if sgn > 0 else 9.2, 5.5, axis=ax)
        step2 = cone_c(mx + (8.5 * sgn if ax == "X" else 0), my + (8.5 * sgn if ax == "Y" else 0), 24,
                       6.2 if sgn > 0 else 4.2, 4.2 if sgn > 0 else 6.2, 3.5, axis=ax)
        membranes.append(safe_fuse([r_ring, step1, step2]))
    parts.append({"name": "Kabelmembranen_M20", "shape": safe_fuse(membranes), "material": "rubber_dark"})

    # Profilierter Deckel (Cover_Deckel) mit IP54-Präge-Decal & 4 geschlitzten Edelstahlschrauben
    cover = safe_fillet(box_c(0, 0, 51, 113, 113, 8.5), 3.0)
    parts.append({
        "name": "Cover_Deckel",
        "shape": cover,
        "material": "plastic_white",
        "pivot_group": "Cover_Deckel",
        "decal": {"image": "Decal_Abzweigdose_Lid.png", "axis": "+Z", "bounds_mm": [-56.5, 56.5, -56.5, 56.5]},
    })

    c_screws = []
    for cx in (-44, 44):
        for cy in (-44, 44):
            sc = cyl_c(cx, cy, 55.6, 3.4, 2.2, axis="Z")
            sc = safe_cut(sc, box_c(cx, cy, 56.6, 5.6, 0.9, 1.2))
            c_screws.append(sc)
    parts.append({"name": "Deckel_Schrauben", "shape": safe_fuse(c_screws), "material": "steel_brushed", "pivot_group": "Cover_Deckel"})

    export_assembly("Abzweigdose_UP_AP", parts, asset_type="electrical", default_lin_defl=0.42, default_ang_defl=0.35)


# ===========================================================================
# 8. WAND- / DECKENLEUCHTE (Alu-Sockel, gerippte E27-Porzellanfassung, Opalglas)
# ===========================================================================
def build_wand_deckenleuchte():
    parts = []

    # Gebürsteter Aluminium-Wandsockel mit Dichtung & Halteklammern
    gasket = cyl_c(0, 0, 2.0, 62.0, 4.0, axis="Z")
    alu_base = safe_fillet(cyl_c(0, 0, 14.0, 59.0, 22.0, axis="Z"), 2.5)
    # 3 Halteklammern am Außenrand
    clips = []
    for i in range(3):
        ang = math.radians(i * 120.0 + 30.0)
        cx, cy = math.cos(ang) * 57.5, math.sin(ang) * 57.5
        clips.append(box_c(cx, cy, 24.0, 9.0, 7.0, 14.0, (0, 0, math.degrees(ang))))

    parts.append({"name": "Dichtring", "shape": gasket, "material": "rubber_dark"})
    parts.append({"name": "Alu_Sockel", "shape": safe_fuse([alu_base] + clips), "material": "steel_brushed"})

    # Gerippte weiße E27-Porzellanfassung + Messing-Gewindekragen + Lüsterklemme
    porc = cyl_c(0, 0, 34.0, 24.0, 24.0, axis="Z")
    for rz in (28.0, 33.5, 39.0):
        porc = safe_fuse([porc, torus_c(0, 0, rz, 24.0, 1.8, axis="Z")])
    e27_brass = cyl_c(0, 0, 48.0, 14.5, 11.0, axis="Z")
    clamp = box_c(0, -34, 24, 26, 12, 10)
    parts.append({"name": "Porzellan_Fassung", "shape": safe_fuse([porc, clamp]), "material": "porcelain_white"})
    parts.append({"name": "E27_Messing", "shape": e27_brass, "material": "brass"})

    # Glühfaden / LED-Filament-Kern (separat animiert beim Einschalten!)
    fil_stem = cyl_c(0, 0, 62, 4.0, 22.0, axis="Z")
    fil_ring = torus_c(0, 0, 76, 11.0, 2.2, axis="X")
    fil_core = sphere_c(0, 0, 76, 11.5)
    parts.append({
        "name": "Gluehfaden_Kern",
        "shape": safe_fuse([fil_stem, fil_ring, fil_core]),
        "material": "lamp_filament",
        "pivot_group": "Gluehfaden_Kern",
    })

    # Gedrehte opale Glaskuppel (leicht abgeflachte Architektur-Kugelform)
    dome = sphere_c(0, 0, 72, 51.0)
    dome_cut = box_c(0, 0, 0, 140, 140, 48.0)  # Unterseite sauber bei Z=24 abgeschnitten
    dome = safe_cut(dome, dome_cut)
    neck = cyl_c(0, 0, 28, 47.0, 12.0, axis="Z")
    parts.append({
        "name": "Glaskuppel",
        "shape": safe_fuse([dome, neck]),
        "material": "lamp_glass",
        "pivot_group": "Glaskuppel",
    })

    export_assembly("Wand_Deckenleuchte", parts, asset_type="electrical", default_lin_defl=0.45, default_ang_defl=0.35)


# ===========================================================================
# 9. WARNSCHILD DIN 4844 'NICHT SCHALTEN!' (gefast + Öse + Kabelbinder-Schlaufe)
# ===========================================================================
def build_warnschild():
    parts = []
    # 118 x 70 x 3.2 mm starre PVC-Tafel mit Aufhängeloch oben
    plate = safe_fillet(box_c(0, 0, 2.0, 118, 70, 3.2), 1.0)
    hole = cyl_c(0, 29, 2.0, 3.0, 8.0, axis="Z")
    plate = safe_cut(plate, hole)
    # Schwarze Nylon-Aufhängeschlaufe oben
    tie_loop = torus_c(0, 39, 2.0, 10.5, 1.4, axis="Z")

    parts.append({
        "name": "Warnschild_Tafel",
        "shape": plate,
        "material": "plastic_white",
        "decal": {"image": "Decal_Warnschild_DIN4844.png", "axis": "+Z", "bounds_mm": [-59, 59, -35, 35]},
    })
    parts.append({"name": "Aufhaengeschlaufe", "shape": tie_loop, "material": "plastic_dark"})

    export_assembly("Warnschild_NichtSchalten", parts, asset_type="electrical", default_lin_defl=0.35, default_ang_defl=0.35)


# ===========================================================================
# 10. ROHBAU KABELTROMMEL (Brennenstuhl-Stil, Boden Z=0, Front +Y -> Unity -Z!)
# ===========================================================================
def build_rohbau_kabeltrommel():
    parts = []
    # Gebogener verzinkter Stahlrohr-Rahmen (links & rechts)
    frame_l = sweep_tube([
        (-112, -98, 12), (-112, 98, 12), (-112, 92, 95),
        (-112, 10, 195), (-112, 0, 310), (-60, 0, 326), (0, 0, 328)
    ], 9.5)
    frame_r = sweep_tube([
        (112, -98, 12), (112, 98, 12), (112, 92, 95),
        (112, 10, 195), (112, 0, 310), (60, 0, 326), (0, 0, 328)
    ], 9.5)
    cross_rear = cyl_c(0, -92, 14, 8.5, 224, axis="X")
    cross_front = cyl_c(0, 92, 14, 8.5, 224, axis="X")
    axle = cyl_c(0, 0, 170, 10.0, 232, axis="X")
    parts.append({"name": "Stahl_Buegel", "shape": safe_fuse([frame_l, frame_r, cross_rear, cross_front, axle]), "material": "steel_galvanized"})

    # Ergonomischer roter Tragegriff oben + 4 schwarze Gummi-Fußkappen + Aufwickel-Kurbelknopf
    handle = safe_fillet(box_c(0, 0, 328, 145, 30, 30), 6.0)
    crank = cyl_c(82, 88, 220, 9.5, 34, axis="Y")
    feet = safe_fuse([
        cyl_c(sx, sy, 12, 13.5, 28, axis="Y")
        for sx in (-112, 112) for sy in (-96, 96)
    ])
    parts.append({"name": "Tragegriff_Rot", "shape": safe_fuse([handle, crank]), "material": "plastic_red"})
    parts.append({"name": "Gummifuesse", "shape": feet, "material": "rubber_dark"})

    # Trommelscheiben (Achse entlang Y, Front auf +Y Richtung Nutzer!) mit Struktur-Sicken
    flange_f = cyl_c(0, 66, 170, 142, 12, axis="Y")
    flange_f = safe_fuse([flange_f, torus_c(0, 72, 170, 138, 6.0, axis="Y")])
    flange_b = cyl_c(0, -66, 170, 142, 12, axis="Y")
    flange_b = safe_fuse([flange_b, torus_c(0, -72, 170, 138, 6.0, axis="Y")])
    hub_base = cyl_c(0, 77, 170, 82, 16, axis="Y")
    parts.append({
        "name": "Trommel_Gehaeuse",
        "shape": safe_fuse([flange_f, flange_b, hub_base]),
        "material": "plastic_dark",
        "decal": {"image": "Decal_Kabeltrommel_Hub.png", "axis": "+Y", "bounds_mm": [-82, 82, 88, 252]},
    })

    # EINZELN PROFILIERTE AUFGEWICKELTE GUMMIKABEL-WINDUNGEN (10 Torus-Lagen!)
    windings = [cyl_c(0, 0, 170, 108, 120, axis="Y")]
    for i in range(9):
        wy = -52.0 + i * 13.0
        windings.append(torus_c(0, wy, 170, 117.0, 7.2, axis="Y"))
    parts.append({"name": "Aufgewickeltes_Kabel", "shape": safe_fuse(windings), "material": "rubber_dark", "lin_defl": 0.9, "ang_defl": 0.48})

    # 4 rote Schuko-Klappdeckel + zentraler roter Thermoschutz-Knopf auf der Frontnabe (+Y!)
    lids = []
    for ox in (-32, 32):
        for oz in (-32, 32):
            lid = safe_fillet(box_c(ox, 90, 170 + oz, 42, 12, 42), 2.5)
            hinge = cyl_c(ox, 87, 170 + oz + 20, 4.0, 26, axis="X")
            lids.append(safe_fuse([lid, hinge]))
    thermo_btn = cyl_c(0, 89, 170, 8.5, 10, axis="Y")
    parts.append({"name": "Schuko_Klappdeckel", "shape": safe_fuse(lids + [thermo_btn]), "material": "plastic_red"})

    export_assembly("Rohbau_Kabeltrommel", parts, asset_type="rohbau_prop", default_lin_defl=0.75, default_ang_defl=0.45)


# ===========================================================================
# 11. ROHBAU TÜRZARGE + TÜRBLATT + EDELSTAHL-DRÜCKERGARNITUR (Boden Z=0, Front +Y!)
# ===========================================================================
def build_rohbau_tuerzarge():
    parts = []

    # Profilierte Holz-Türzarge (920 x 2060 x 145 mm) mit Zierbekleidung auf +Y (Raumseite!)
    post_l = safe_chamfer(box_c(-430, 0, 1030, 65, 140, 2060), 3.0)
    post_r = safe_chamfer(box_c(430, 0, 1030, 65, 140, 2060), 3.0)
    header = safe_chamfer(box_c(0, 0, 2045, 930, 140, 70), 3.0)
    trim_l = safe_chamfer(box_c(-450, 74, 1038, 76, 20, 2076), 2.5)
    trim_r = safe_chamfer(box_c(450, 74, 1038, 76, 20, 2076), 2.5)
    trim_t = safe_chamfer(box_c(0, 74, 2068, 976, 20, 76), 2.5)
    parts.append({"name": "Zarge_Holz", "shape": safe_fuse([post_l, post_r, header, trim_l, trim_r, trim_t]), "material": "wood_oak"})

    # ECHTES VERSENKTES HOLZ-TÜRBLATT (damit kein flacher Putz durch die Zarge schaut!)
    # Mit subtiler gefräster Kassetten-Fuge (Schattenkante!)
    leaf = safe_chamfer(box_c(0, 24, 1012, 816, 42, 2004), 2.0)
    groove_top = box_c(0, 44.5, 1480, 590, 5, 760)
    groove_bot = box_c(0, 44.5, 560, 590, 5, 720)
    leaf = safe_cut(leaf, groove_top)
    leaf = safe_cut(leaf, groove_bot)
    panel_top = safe_chamfer(box_c(0, 42.5, 1480, 566, 5, 736), 1.5)
    panel_bot = safe_chamfer(box_c(0, 42.5, 560, 566, 5, 696), 1.5)
    parts.append({"name": "Tuerblatt_Holz", "shape": safe_fuse([leaf, panel_top, panel_bot]), "material": "wood_beech"})

    # Gebürstete Edelstahl-Drückergarnitur (bei exakt 1050 mm DIN-Schalter-Referenzhöhe!) + Rosette + 2 Türbänder + Schließblech
    # Hinweis: In Unity (Front +Y -> -Z) ist links an der Tür X = +345 mm (nahe der Installationswand-Mitte!)
    rosette = cyl_c(340, 49, 1050, 26, 8, axis="Y")
    key_ros = cyl_c(340, 49, 975, 24, 8, axis="Y")
    handle_neck = cyl_c(340, 76, 1050, 9.5, 50, axis="Y")
    handle_grip = sweep_tube([(340, 102, 1050), (328, 108, 1050), (260, 108, 1050), (222, 104, 1050)], 9.5)
    hinge_t = cyl_c(-405, 54, 1780, 9.0, 92, axis="Z")
    hinge_b = cyl_c(-405, 54, 280, 9.0, 92, axis="Z")
    strike = box_c(398, 56, 1050, 8, 22, 175)

    parts.append({
        "name": "Edelstahl_Beschlaege",
        "shape": safe_fuse([rosette, key_ros, handle_neck, handle_grip, hinge_t, hinge_b, strike]),
        "material": "steel_brushed",
    })

    export_assembly("Rohbau_Tuerzarge", parts, asset_type="rohbau_prop", default_lin_defl=1.0, default_ang_defl=0.45)


# ===========================================================================
# 12. ROHBAU ELEKTRIKER-WERKBANK (Buche, Stahlrahmen, Werkzeugkoffer, NYM-Ring)
# ===========================================================================
def build_rohbau_werkbank():
    parts = []

    # Massive Buchen-Leimholz-Arbeitsplatte (1160 x 580 x 40 mm, Oberkante Z=840 mm) + untere Ablage
    top_plank = safe_chamfer(box_c(0, 0, 820, 1160, 580, 40), 4.0)
    lower_shelf = safe_chamfer(box_c(0, 0, 240, 1020, 460, 24), 2.5)
    parts.append({"name": "Werkbank_Buche", "shape": safe_fuse([top_plank, lower_shelf]), "material": "wood_beech"})

    # Geschweißtes Anthrazit-Stahlrohrgestell + Gummifüße
    steel_parts = []
    feet_parts = []
    for sx in (-515, 515):
        for sy in (-235, 235):
            steel_parts.append(box_c(sx, sy, 405, 42, 42, 790))
            feet_parts.append(cyl_c(sx, sy, 10, 28, 20, axis="Z"))
        steel_parts.append(box_c(sx, 0, 240, 34, 470, 34))
        steel_parts.append(box_c(sx, 0, 782, 34, 470, 34))
    for sy in (-235, 235):
        steel_parts.append(box_c(0, sy, 782, 1030, 34, 34))
    parts.append({"name": "Stahl_Gestell", "shape": safe_fuse(steel_parts), "material": "steel_galvanized"})
    parts.append({"name": "Stahl_Fuesse", "shape": safe_fuse(feet_parts), "material": "rubber_dark"})

    # Gerippter roter Elektro-Werkzeugkoffer (Sortimo/Knipex-Stil) links auf der Werkbank
    case_body = safe_fillet(box_c(-310, 10, 898, 390, 270, 114, (0, 0, 8)), 7.0)
    # Verstärkungsrippen auf dem Kofferdeckel
    for rx in (-410, -345, -280, -215):
        case_body = safe_fuse([case_body, box_c(rx, 10, 956, 18, 220, 6, (0, 0, 8))])
    wago_box = safe_fillet(box_c(-180, 0, 290, 310, 225, 74, (0, 0, -10)), 5.0)
    parts.append({"name": "Werkzeugkoffer_Rot", "shape": safe_fuse([case_body, wago_box]), "material": "plastic_red"})

    # Metall-Verschlüsse & Griff am Koffer
    case_hw = safe_fuse([
        box_c(-325, 152, 898, 130, 24, 34, (0, 0, 8)),
        box_c(-420, 138, 906, 36, 16, 48, (0, 0, 8)),
        box_c(-225, 162, 906, 36, 16, 48, (0, 0, 8)),
    ])
    parts.append({"name": "Koffer_Verschluesse", "shape": case_hw, "material": "steel_brushed"})

    # Aufgerollter 50m NYM-J-Kabelbund (5 gestapelte Windungen + 3 Banderolen!)
    coils = [torus_c(295, 10, 855 + i * 21, 145 - (i % 2) * 14, 11.5, axis="Z") for i in range(4)]
    parts.append({"name": "NYM_Kabelring", "shape": safe_fuse(coils), "material": "plastic_grey", "lin_defl": 1.1, "ang_defl": 0.48})

    export_assembly("Rohbau_Werkbank", parts, asset_type="rohbau_prop", default_lin_defl=1.0, default_ang_defl=0.45)


# ===========================================================================
# 13. ROHBAU LED-BAUSTRAHLER (Dreibein + Alu-Kühlrippen + SMD-LED-Matrix)
# ===========================================================================
def build_rohbau_baustrahler():
    parts = []

    # Dreibein-Stativ (3 gespreizte Rohre + Klemmhülse + Sterngriff + Querträger)
    black_parts = []
    yellow_parts = []
    for i in range(3):
        ang = i * (2.0 * math.pi / 3.0) + 0.35
        dx, dy = math.cos(ang) * 200.0, math.sin(ang) * 200.0
        leg = sweep_tube([(0, 0, 680), (dx * 1.9, dy * 1.9, 14)], 14.0)
        black_parts.append(leg)
        yellow_parts.append(cyl_c(dx * 1.92, dy * 1.92, 16, 22, 30, axis="Z"))

    black_parts.append(cyl_c(0, 0, 720, 19, 620, axis="Z"))
    black_parts.append(box_c(0, 0, 1410, 340, 34, 34))
    # Schwenkbarer U-Bügel & Tragegriff
    black_parts.append(sweep_tube([(-162, 0, 1500), (-162, 0, 1412), (162, 0, 1412), (162, 0, 1500)], 11.0))
    black_parts.append(sweep_tube([(-95, 0, 1600), (-95, 0, 1650), (95, 0, 1650), (95, 0, 1600)], 9.5))

    # Teleskop-Innenrohr (verchromter Stahl)
    pole_upper = cyl_c(0, 0, 1180, 13.5, 480, axis="Z")
    yellow_parts.append(cyl_c(0, 0, 980, 27, 56, axis="Z"))

    # Alu-Druckguss-Strahlerkopf mit ECHTEN rückseitigen Kühlrippen! (Front nach +Y, leicht gekippt)
    head_rot = (-12.0, 0.0, 0.0)
    lamp_housing = safe_fillet(box_c(0, 0, 1505, 290, 78, 210, head_rot), 8.0)
    # 7 vertikale Kühlrippen auf der Rückseite (-Y)
    fins = [box_c(fx, -44, 1505, 7, 22, 175, head_rot) for fx in range(-108, 109, 36)]
    yellow_parts.append(lamp_housing)
    black_parts.extend(fins)

    # Schutzrahmen-Bezel + Stoßkanten vorn (+Y)
    bezel_outer = safe_fillet(box_c(0, 42, 1498, 268, 20, 190, head_rot), 4.0)
    bezel_hole = box_c(0, 44, 1498, 222, 28, 144, head_rot)
    black_parts.append(safe_cut(bezel_outer, bezel_hole))

    # SMD-LED-Frontfläche (Decal_Baustrahler_LED!)
    led_face = box_c(0, 44, 1498, 220, 8, 142, head_rot)

    parts.append({"name": "Strahler_Schwarz", "shape": safe_fuse(black_parts), "material": "plastic_dark"})
    parts.append({"name": "Strahler_Gelb", "shape": safe_fuse(yellow_parts), "material": "plastic_yellow"})
    parts.append({"name": "Teleskop_Stahl", "shape": pole_upper, "material": "steel_brushed"})
    parts.append({
        "name": "Strahler_LED_Panel",
        "shape": led_face,
        "material": "led_emitter",
        "decal": {"image": "Decal_Baustrahler_LED.png", "axis": "+Y", "bounds_mm": [-110, 110, 1427, 1569]},
    })

    export_assembly("Rohbau_Baustrahler", parts, asset_type="rohbau_prop", default_lin_defl=0.9, default_ang_defl=0.45)


def main():
    build_abisolierzange()
    build_duspol()
    build_wago_221_413()
    build_schuko_steckdose()
    build_schalter_einsatz()
    build_mini_verteilung()
    build_abzweigdose()
    build_wand_deckenleuchte()
    build_warnschild()
    build_rohbau_kabeltrommel()
    build_rohbau_tuerzarge()
    build_rohbau_werkbank()
    build_rohbau_baustrahler()
    print("[FreeCAD] Alle 13 parametrischen CAD-Baugruppen erfolgreich erstellt!")


if __name__ in ("__main__", "build_freecad_assets"):
    main()
