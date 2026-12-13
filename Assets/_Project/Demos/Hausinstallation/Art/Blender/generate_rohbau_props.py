"""
Blender-5.3-Generator (Phase 5: Gebackener fotorealistischer VR-Rohbau) für 4 Low-Draw-Call-Props
im korrekten Meter-Maßstab (1 BU = 1 m, Boden bei Z=0, Export axis_forward='-Z', axis_up='Y' -> Unity Y=0 aufrecht):

1. Rohbau_Werkbank.fbx     — Elektro-Montage-Werkbank (Stahlrohrgestell, Buchen-Arbeitsplatte, Werkzeugkoffer, NYM-Kabelring)
2. Rohbau_Baustrahler.fbx  — Gelb-schwarzer LED-Baustrahler auf Dreibein-Stativ (praktische Lichtquelle für Baked GI)
3. Rohbau_Kabeltrommel.fbx — Baustellen-Kabeltrommel (Stahlbügel, Trommel, aufgewickeltes Kabel, 4 rote Schuko-Deckel)
4. Rohbau_Tuerzarge.fbx    — Profilierte Holz-Türzarge mit Schwelle & Schließblech (Referenz für DIN 18015 Schalterhöhe 105 cm)

Ausführung:
  blender --background --python generate_rohbau_props.py
"""
import math
import os
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_DIR = os.path.normpath(os.path.join(SCRIPT_DIR, "..", "Models"))
os.makedirs(MODELS_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, rgba, metallic=0.0, roughness=0.45, emission=None, emission_strength=2.5):
    mat = bpy.data.materials.new(name=name)
    if not mat.node_tree:
        mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        if "Base Color" in bsdf.inputs:
            bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
        if "Metallic" in bsdf.inputs:
            bsdf.inputs["Metallic"].default_value = metallic
        if "Roughness" in bsdf.inputs:
            bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (emission[0], emission[1], emission[2], 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def add_box(name, location, dims, mat, rotation=(0.0, 0.0, 0.0), bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = dims
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0.0:
        mod = obj.modifiers.new(name="Bevel", type="BEVEL")
        mod.width = bevel
        mod.segments = 2
        bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.data.materials.append(mat)
    return obj


def add_cylinder(name, location, radius, depth, mat, rotation=(0.0, 0.0, 0.0), vertices=20):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth, location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.data.materials.append(mat)
    return obj


def add_torus(name, location, major_r, minor_r, mat, rotation=(0.0, 0.0, 0.0), major_seg=28, minor_seg=10):
    bpy.ops.mesh.primitive_torus_add(
        major_radius=major_r,
        minor_radius=minor_r,
        major_segments=major_seg,
        minor_segments=minor_seg,
        location=location,
        rotation=rotation,
    )
    obj = bpy.context.active_object
    obj.name = name
    obj.data.materials.append(mat)
    return obj


def join_all_and_export(asset_name):
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if len(meshes) > 1:
        bpy.ops.object.select_all(action="DESELECT")
        for o in meshes:
            o.select_set(True)
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.join()
        meshes[0].name = asset_name

    obj = bpy.context.view_layer.objects.active
    if obj is not None:
        # Ursprung exakt auf Welt-Nullpunkt (0, 0, 0) setzen -> Boden Z=0 in Blender = Y=0 in Unity!
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.context.scene.cursor.location = (0.0, 0.0, 0.0)
        bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    tri_count = sum(len(p.vertices) - 2 for p in obj.data.polygons) if obj else 0
    mat_count = len(obj.data.materials) if obj else 0

    blend_path = os.path.join(SCRIPT_DIR, f"{asset_name}.blend")
    fbx_path = os.path.join(MODELS_DIR, f"{asset_name}.fbx")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
    )
    print(f"[RohbauProps] Exported {asset_name}.fbx ({tri_count} tris, {mat_count} mats) -> {fbx_path}")


def build_rohbau_werkbank():
    """Elektriker-Montagewerkbank (1,15m x 0,56m x 0,84m) inkl. Werkzeugkoffer & NYM-J-Kabelring."""
    clear_scene()
    wood_mat = make_material("Werkbank_Holz", (0.58, 0.42, 0.25), roughness=0.62)
    steel_mat = make_material("Werkbank_Stahl", (0.20, 0.23, 0.27), metallic=0.82, roughness=0.35)
    case_mat = make_material("Werkzeugkoffer_Rot", (0.76, 0.14, 0.12), roughness=0.36)
    cable_mat = make_material("NYM_Kabelring_Grau", (0.58, 0.60, 0.62), roughness=0.48)

    # Massive Arbeitsplatte (Buche, 3,8 cm stark, Oberkante bei Z = 0,84 m)
    add_box("TopPlank", (0.0, 0.0, 0.821), (1.15, 0.56, 0.038), wood_mat, bevel=0.004)
    # Untere Ablageplatte (Z = 0,24 m)
    add_box("LowerShelf", (0.0, 0.0, 0.24), (1.02, 0.46, 0.022), wood_mat, bevel=0.002)

    # 4 Stahlrohr-Beine + Querstreben
    for sx in (-0.51, 0.51):
        for sy in (-0.23, 0.23):
            add_box(f"Leg_{sx}_{sy}", (sx, sy, 0.401), (0.042, 0.042, 0.802), steel_mat)
        add_box(f"SideBrace_{sx}", (sx, 0.0, 0.24), (0.032, 0.46, 0.032), steel_mat)
        add_box(f"TopBrace_{sx}", (sx, 0.0, 0.785), (0.032, 0.46, 0.032), steel_mat)
    for sy in (-0.23, 0.23):
        add_box(f"LongBrace_{sy}", (0.0, sy, 0.785), (1.02, 0.032, 0.032), steel_mat)

    # Elektro-Werkzeugkoffer links auf der Werkbank
    add_box("ToolCase_Body", (-0.30, 0.02, 0.895), (0.38, 0.26, 0.11), case_mat, rotation=(0.0, 0.0, 0.12), bevel=0.006)
    add_box("ToolCase_Handle", (-0.28, -0.12, 0.895), (0.14, 0.025, 0.035), steel_mat, rotation=(0.0, 0.0, 0.12))
    add_box("ToolCase_LatchL", (-0.39, -0.105, 0.905), (0.04, 0.015, 0.045), steel_mat, rotation=(0.0, 0.0, 0.12))
    add_box("ToolCase_LatchR", (-0.20, -0.125, 0.905), (0.04, 0.015, 0.045), steel_mat, rotation=(0.0, 0.0, 0.12))

    # Aufgerollter 50m NYM-J 3x1,5 Ring rechts auf der Werkbank (3 gestapelte Ringe)
    for idx in range(3):
        add_torus(f"NymCoil_{idx}", (0.28, 0.02, 0.858 + idx * 0.024), 0.145, 0.015, cable_mat)

    # Sortimentsbox (WAGO-Klemmen-Vorrat) auf unterer Ablage
    add_box("WagoSortiment", (-0.18, 0.0, 0.29), (0.30, 0.22, 0.075), case_mat, rotation=(0.0, 0.0, -0.18), bevel=0.004)

    join_all_and_export("Rohbau_Werkbank")


def build_rohbau_baustrahler():
    """Gelb-schwarzer LED-Baustrahler auf Dreibein-Stativ (Höhe 1,55 m) mit warmweißem LED-Emitter."""
    clear_scene()
    black_mat = make_material("Strahler_Schwarz", (0.11, 0.12, 0.14), metallic=0.35, roughness=0.42)
    yellow_mat = make_material("Strahler_Gelb", (0.94, 0.72, 0.05), roughness=0.34)
    metal_mat = make_material("Strahler_Metall", (0.72, 0.75, 0.78), metallic=0.88, roughness=0.28)
    led_mat = make_material("Strahler_LED_Glow", (1.0, 0.95, 0.84), roughness=0.12, emission=(1.0, 0.92, 0.76), emission_strength=4.0)

    # Dreibein-Stativ (3 gespreizte Beine im 120°-Winkel)
    for i in range(3):
        angle = i * (2.0 * math.pi / 3.0) + 0.35
        dx = math.cos(angle) * 0.20
        dy = math.sin(angle) * 0.20
        # Bein neigt sich von (0,0,0.68) nach (dx*2, dy*2, 0)
        tilt = math.atan2(0.40, 0.68)
        rot_x = -math.sin(angle) * tilt
        rot_y = math.cos(angle) * tilt
        add_cylinder(f"TripodLeg_{i}", (dx, dy, 0.34), 0.014, 0.78, black_mat, rotation=(rot_x, rot_y, 0.0), vertices=12)
        add_cylinder(f"TripodFoot_{i}", (dx * 1.92, dy * 1.92, 0.014), 0.022, 0.028, yellow_mat, vertices=12)

    # Teleskop-Mittelrohr + Klemmringe
    add_cylinder("Pole_Lower", (0.0, 0.0, 0.72), 0.018, 0.62, black_mat, vertices=16)
    add_cylinder("Pole_Upper", (0.0, 0.0, 1.18), 0.013, 0.48, metal_mat, vertices=16)
    add_cylinder("Pole_Collar", (0.0, 0.0, 0.98), 0.026, 0.055, yellow_mat, vertices=16)
    add_box("CrossBar", (0.0, 0.0, 1.41), (0.34, 0.032, 0.032), black_mat)

    # Strahlerkopf (leicht nach vorn-unten gekippt Richtung Installationswand, -Y in Blender -> -Z in Unity, +Y -> +Z)
    head_rot = (math.radians(-14.0), 0.0, 0.0)
    add_box("LampHousing", (0.0, 0.0, 1.50), (0.28, 0.085, 0.20), yellow_mat, rotation=head_rot, bevel=0.008)
    add_box("LampBezel", (0.0, 0.040, 1.49), (0.25, 0.018, 0.17), black_mat, rotation=head_rot, bevel=0.003)
    add_box("LampEmitter", (0.0, 0.048, 1.488), (0.21, 0.010, 0.135), led_mat, rotation=head_rot)
    add_box("CarryHandle", (0.0, 0.0, 1.62), (0.16, 0.020, 0.020), black_mat)

    join_all_and_export("Rohbau_Baustrahler")


def build_rohbau_kabeltrommel():
    """Klassische Baustellen-Kabeltrommel (Höhe 0,34 m) mit 4 roten Schuko-Steckdosen."""
    clear_scene()
    frame_mat = make_material("Trommel_Buegel", (0.72, 0.75, 0.78), metallic=0.86, roughness=0.28)
    drum_mat = make_material("Trommel_Gehaeuse", (0.12, 0.13, 0.15), roughness=0.45)
    accent_mat = make_material("Trommel_Rot", (0.85, 0.14, 0.10), roughness=0.35)
    cable_mat = make_material("Trommel_Gummikabel", (0.08, 0.08, 0.09), roughness=0.55)

    # Standfuß-Bügel
    for sy in (-0.09, 0.09):
        add_box(f"FootRail_{sy}", (0.0, sy, 0.012), (0.24, 0.022, 0.022), frame_mat)
    for sx in (-0.11, 0.11):
        add_cylinder(f"FramePost_{sx}", (sx, 0.0, 0.16), 0.010, 0.28, frame_mat, vertices=12)
    add_box("TopHandle", (0.0, 0.0, 0.315), (0.23, 0.026, 0.026), accent_mat, bevel=0.004)

    # Trommelscheiben (Achse entlang Y)
    drum_rot = (math.radians(90.0), 0.0, 0.0)
    add_cylinder("Flange_Front", (0.0, 0.068, 0.165), 0.135, 0.014, drum_mat, rotation=drum_rot, vertices=24)
    add_cylinder("Flange_Back", (0.0, -0.068, 0.165), 0.135, 0.014, drum_mat, rotation=drum_rot, vertices=24)
    add_cylinder("WoundCable", (0.0, 0.0, 0.165), 0.116, 0.122, cable_mat, rotation=drum_rot, vertices=24)

    # 4 rote Schuko-Klappdeckel auf der Frontnabe (-Y in Blender -> -Z in Unity Richtung Nutzer!)
    add_cylinder("SocketHub", (0.0, -0.080, 0.165), 0.072, 0.022, drum_mat, rotation=drum_rot, vertices=20)
    for ox in (-0.028, 0.028):
        for oz in (-0.028, 0.028):
            add_box(f"SocketLid_{ox}_{oz}", (ox, -0.094, 0.165 + oz), (0.040, 0.012, 0.040), accent_mat, bevel=0.002)

    join_all_and_export("Rohbau_Kabeltrommel")


def build_rohbau_tuerzarge():
    """Profilierte Rohbau-Holztürzarge (0,92m x 2,06m x 0,14m) mit Schließblech."""
    clear_scene()
    wood_mat = make_material("Zarge_Holz", (0.44, 0.30, 0.18), roughness=0.46)
    steel_mat = make_material("Zarge_Schliessblech", (0.76, 0.78, 0.80), metallic=0.88, roughness=0.25)

    # Linker & rechter Pfosten + Sturz + profilierte Bekleidung
    add_box("Post_Left", (-0.43, 0.0, 1.03), (0.065, 0.135, 2.06), wood_mat, bevel=0.004)
    add_box("Post_Right", (0.43, 0.0, 1.03), (0.065, 0.135, 2.06), wood_mat, bevel=0.004)
    add_box("Header_Bar", (0.0, 0.0, 2.045), (0.93, 0.135, 0.070), wood_mat, bevel=0.004)

    # Zier-Bekleidung vorn (Rauminnenseite)
    add_box("Trim_Left", (-0.445, -0.072, 1.035), (0.075, 0.018, 2.07), wood_mat, bevel=0.003)
    add_box("Trim_Right", (0.445, -0.072, 1.035), (0.075, 0.018, 2.07), wood_mat, bevel=0.003)
    add_box("Trim_Top", (0.0, -0.072, 2.065), (0.965, 0.018, 0.075), wood_mat, bevel=0.003)

    # Gebürstetes Edelstahl-Schließblech bei 1,05 m (DIN-Schalter-Referenzhöhe!)
    add_box("StrikePlate", (-0.395, -0.020, 1.05), (0.008, 0.024, 0.175), steel_mat)

    join_all_and_export("Rohbau_Tuerzarge")


def main():
    build_rohbau_werkbank()
    build_rohbau_baustrahler()
    build_rohbau_kabeltrommel()
    build_rohbau_tuerzarge()
    print("[RohbauProps] Alle 4 Phase-5-Rohbau-Props erfolgreich exportiert!")


if __name__ == "__main__":
    main()
