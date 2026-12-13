r"""
Blender 5.3 Cycles PBR-Baking- & FBX-Export-Pipeline für alle 13 FreeCAD-1.1-CAD-Baugruppen.

Ablauf pro Asset:
1. Importiert alle tessellierten FreeCAD-OBJ-Teile aus Tools/AssetPipeline/FreeCAD_Builds/<Asset>_parts/
2. Optimiert hochdetaillierte CAD-Teile sauber per Decimate + Smooth-by-Angle (Ziel: 1.500–4.500 Tris)
3. Weist jedem Teil sein reales CC0-PBR-Material (Poly Haven / ambientCG, Box-Projection ohne UV-Verzerrung)
   + millimetergenaue planare DIN/VDE-Qt-Decals (auf separatem UV_Decal-Layer) zu
4. Gruppiert nach Unity-Pivots (Body_Static, Cover_*, Rocker_Wippe, FI/LS_Kippschalter, Lever_0..2,
   WAGO_Shell_Glass, Glaskuppel, Gluehfaden_Kern) inkl. exakter Scharnier-Ursprünge
5. Packt alle opaken Teile eines Assets gemeinsam auf 1 einheitlichen UV-Atlas (UVMap) -> 1 Draw Call!
6. Backt in Blender Cycles (1024x1024, Warnschild 512x512):
   - <Asset>_Albedo.png        (sRGB Base Color inkl. CC0-Struktur & Decals, über Emit -> Metalle 100 % farbtreu!)
   - <Asset>_Normal.png        (Tangent-Space OpenGL +Y für Unity inkl. CC0-Mikro-Normalmaps)
   - <Asset>_MetallicGloss.png (URP-nativ gepackt: R=Metallic, A=Smoothness=1-Roughness)
   - <Asset>_AO.png            (Raytraced Cycles Ambient Occlusion für echte Tiefe in Topf/Schlitzen/Gelenken)
7. Speichert .blend unter Assets/_Project/Demos/Hausinstallation/Art/Blender/
   und .fbx unter Assets/_Project/Demos/Hausinstallation/Art/Models/
   sowie Texturen unter Assets/_Project/Demos/Hausinstallation/Art/Textures/Assets/.

Ausführung:
  blender --background --python Tools/AssetPipeline/bake_and_export_blender.py
"""
import json
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FC_ROOT = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "FreeCAD_Builds")
CC0_ROOT = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "CC0_Cache")
DECAL_ROOT = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "Decals")

ART_ROOT = os.path.join(REPO_ROOT, "Assets", "_Project", "Demos", "Hausinstallation", "Art")
BLEND_DIR = os.path.join(ART_ROOT, "Blender")
MODELS_DIR = os.path.join(ART_ROOT, "Models")
TEX_ASSETS_DIR = os.path.join(ART_ROOT, "Textures", "Assets")

os.makedirs(BLEND_DIR, exist_ok=True)
os.makedirs(MODELS_DIR, exist_ok=True)
os.makedirs(TEX_ASSETS_DIR, exist_ok=True)

ASSETS_TO_PROCESS = [
    ("Abisolierzange", 1024, 2400),
    ("Duspol_Spannungspruefer", 2048, 2600),
    ("Wago_221_413", 1024, 1600),
    ("Schuko_Steckdose", 1024, 1800),
    ("Schalter_Einsatz", 1024, 1300),
    ("MiniVerteilung_FI_LS", 2048, 2600),
    ("Abzweigdose_UP_AP", 1024, 1600),
    ("Wand_Deckenleuchte", 1024, 1800),
    ("Warnschild_NichtSchalten", 1024, 600),
    ("Rohbau_Kabeltrommel", 1024, 2800),
    ("Rohbau_Tuerzarge", 1024, 2200),
    ("Rohbau_Werkbank", 1024, 2400),
    ("Rohbau_Baustrahler", 1024, 2400),
]

# Material-Definitionen: verknüpfen jeden CAD-Material-Tag mit einem echten CC0-Scan + physikalischen PBR-Werten
MATERIAL_PRESETS = {
    "steel_brushed":    {"cc0": "steel_brushed",    "tint": (0.86, 0.88, 0.91), "tint_mix": 0.25, "metallic": 0.94, "roughness": 0.24, "rough_mix": 0.65, "normal_str": 0.45, "box_scale": 10.0},
    "steel_galvanized": {"cc0": "steel_galvanized", "tint": (0.64, 0.67, 0.71), "tint_mix": 0.35, "metallic": 0.88, "roughness": 0.34, "rough_mix": 0.65, "normal_str": 0.55, "box_scale": 8.0},
    "copper":           {"cc0": "copper",           "tint": (0.94, 0.56, 0.28), "tint_mix": 0.30, "metallic": 0.96, "roughness": 0.20, "rough_mix": 0.60, "normal_str": 0.40, "box_scale": 16.0},
    "brass":            {"cc0": "brass",            "tint": (0.92, 0.74, 0.30), "tint_mix": 0.55, "metallic": 0.94, "roughness": 0.22, "rough_mix": 0.55, "normal_str": 0.40, "box_scale": 14.0},
    "rubber_dark":      {"cc0": "rubber",           "tint": (0.11, 0.12, 0.14), "tint_mix": 0.78, "metallic": 0.00, "roughness": 0.74, "rough_mix": 0.55, "normal_str": 0.85, "box_scale": 14.0},
    "rubber_red":       {"cc0": "rubber",           "tint": (0.76, 0.09, 0.09), "tint_mix": 0.84, "metallic": 0.00, "roughness": 0.56, "rough_mix": 0.50, "normal_str": 0.75, "box_scale": 16.0},
    "rubber_yellow":    {"cc0": "rubber",           "tint": (0.94, 0.76, 0.05), "tint_mix": 0.84, "metallic": 0.00, "roughness": 0.52, "rough_mix": 0.50, "normal_str": 0.70, "box_scale": 16.0},
    "plastic_white":    {"cc0": "plastic",          "tint": (0.89, 0.89, 0.88), "tint_mix": 0.86, "metallic": 0.00, "roughness": 0.24, "rough_mix": 0.35, "normal_str": 0.20, "box_scale": 12.0},
    "plastic_grey":     {"cc0": "plastic",          "tint": (0.74, 0.76, 0.79), "tint_mix": 0.82, "metallic": 0.00, "roughness": 0.42, "rough_mix": 0.45, "normal_str": 0.30, "box_scale": 10.0},
    "plastic_dark":     {"cc0": "plastic",          "tint": (0.14, 0.16, 0.19), "tint_mix": 0.82, "metallic": 0.00, "roughness": 0.46, "rough_mix": 0.45, "normal_str": 0.35, "box_scale": 10.0},
    "plastic_blue":     {"cc0": "plastic",          "tint": (0.10, 0.36, 0.78), "tint_mix": 0.85, "metallic": 0.00, "roughness": 0.30, "rough_mix": 0.40, "normal_str": 0.22, "box_scale": 12.0},
    "plastic_orange":   {"cc0": "plastic",          "tint": (0.96, 0.34, 0.03), "tint_mix": 0.88, "metallic": 0.00, "roughness": 0.28, "rough_mix": 0.38, "normal_str": 0.25, "box_scale": 16.0},
    "plastic_red":      {"cc0": "plastic",          "tint": (0.80, 0.11, 0.09), "tint_mix": 0.86, "metallic": 0.00, "roughness": 0.32, "rough_mix": 0.40, "normal_str": 0.28, "box_scale": 8.0},
    "plastic_green":    {"cc0": "plastic",          "tint": (0.24, 0.68, 0.14), "tint_mix": 0.85, "metallic": 0.00, "roughness": 0.34, "rough_mix": 0.40, "normal_str": 0.22, "box_scale": 12.0},
    "plastic_yellow":   {"cc0": "plastic",          "tint": (0.93, 0.72, 0.04), "tint_mix": 0.86, "metallic": 0.00, "roughness": 0.30, "rough_mix": 0.40, "normal_str": 0.26, "box_scale": 10.0},
    "porcelain_white":  {"cc0": "plastic",          "tint": (0.96, 0.95, 0.92), "tint_mix": 0.90, "metallic": 0.00, "roughness": 0.16, "rough_mix": 0.25, "normal_str": 0.10, "box_scale": 12.0},
    "wood_beech":       {"cc0": "wood_beech",       "tint": (0.96, 0.88, 0.78), "tint_mix": 0.12, "metallic": 0.00, "roughness": 0.48, "rough_mix": 0.75, "normal_str": 0.65, "box_scale": 1.4},
    "wood_oak":         {"cc0": "wood_oak",         "tint": (0.94, 0.86, 0.76), "tint_mix": 0.15, "metallic": 0.00, "roughness": 0.45, "rough_mix": 0.75, "normal_str": 0.70, "box_scale": 1.2},
    "led_emitter":      {"cc0": "plastic",          "tint": (0.98, 0.94, 0.82), "tint_mix": 0.92, "metallic": 0.15, "roughness": 0.18, "rough_mix": 0.20, "normal_str": 0.15, "box_scale": 6.0},
    "wago_polycarbonate": {"transparent": True, "rgba": (0.86, 0.91, 0.96), "roughness": 0.10, "alpha": 0.34},
    "lamp_glass":       {"transparent": True, "rgba": (0.96, 0.95, 0.91), "roughness": 0.22, "alpha": 0.74},
    "lamp_filament":    {"emissive": True, "rgba": (1.0, 0.86, 0.42), "roughness": 0.20, "emission_strength": 3.0},
}

SEPARATE_TRANSPARENT_OR_EMISSIVE = {"WAGO_Shell_Glass", "Glaskuppel", "Gluehfaden_Kern", "Strahler_LED_Panel"}


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16
    scene.cycles.use_denoising = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    # Weißes Umgebungslicht für sauberes AO-Baking
    world = bpy.data.worlds.new("BakeWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
        bg.inputs["Strength"].default_value = 1.0


def load_image_cached(path, colorspace="sRGB"):
    if not path or not os.path.exists(path):
        return None
    img = bpy.data.images.load(path, check_existing=True)
    try:
        img.colorspace_settings.name = colorspace
    except Exception:
        pass
    return img


def find_cc0_file(cc0_key, map_name):
    folder = os.path.join(CC0_ROOT, cc0_key)
    for ext in (".png", ".jpg"):
        p = os.path.join(folder, map_name + ext)
        if os.path.exists(p):
            return p
    return None


def import_obj_mesh(obj_path, name):
    bpy.ops.wm.obj_import(filepath=obj_path, forward_axis="Y", up_axis="Z")
    imported = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    if not imported:
        return None
    obj = imported[0]
    obj.name = name
    # FreeCAD OBJ nutzt direkt (X, Y, Z) -> Identitäts-Rotation sicherstellen!
    obj.rotation_euler = (0.0, 0.0, 0.0)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return obj


def decimate_and_smooth(obj, target_tris):
    poly_count = len(obj.data.polygons)
    if poly_count > target_tris and target_tris >= 60:
        ratio = max(0.04, float(target_tris) / float(poly_count))
        bpy.context.view_layer.objects.active = obj
        mod = obj.modifiers.new(name="Decimate", type="DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = ratio
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)

    # Glatte Schattierung mit scharfen CAD-Fasen (Auto-Smooth via EdgeSplit-Verhalten / Shade Smooth by Angle)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    try:
        bpy.ops.object.shade_auto_smooth(angle=math.radians(34.0))
    except Exception:
        try:
            bpy.ops.object.shade_smooth_by_angle(angle=math.radians(34.0))
        except Exception:
            bpy.ops.object.shade_smooth()


def create_decal_uv(obj, decal_info):
    """Erzeugt exakte millimetergenaue UV_Decal-Koordinaten auf dem CAD-Teil für die angegebene Projektionsachse."""
    mesh = obj.data
    uv_layer = mesh.uv_layers.get("UV_Decal") or mesh.uv_layers.new(name="UV_Decal")
    axis = decal_info["axis"]
    u0, u1, v0, v1 = decal_info["bounds"]
    du = max(1e-6, u1 - u0)
    dv = max(1e-6, v1 - v0)

    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            co = verts[mesh.loops[li].vertex_index].co
            if axis == "+Z":
                u = (co.x - u0) / du
                v = (co.y - v0) / dv
            elif axis == "+Y":
                # Front +Y zeigt in Unity Richtung -Z (Betrachter blickt von +Y nach -Y -> links ist +X, rechts ist -X!)
                u = (u1 - co.x) / du
                v = (co.z - v0) / dv
            else:  # -Y
                u = (co.x - u0) / du
                v = (co.z - v0) / dv
            uv_layer.data[li].uv = (u, v)


def mix_rgba(nt, factor_val_or_sock, a_val_or_sock, b_val_or_sock, blend_type="MIX"):
    """Blender 5.3 ShaderNodeMix (RGBA): nutzt exakte Socket-Indizes (0=Factor, 6=A, 7=B, Out 2=Result)."""
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = "RGBA"
    n.blend_type = blend_type
    if isinstance(factor_val_or_sock, (int, float)):
        n.inputs[0].default_value = float(factor_val_or_sock)
    else:
        nt.links.new(factor_val_or_sock, n.inputs[0])
    if isinstance(a_val_or_sock, (tuple, list)):
        n.inputs[6].default_value = a_val_or_sock
    else:
        nt.links.new(a_val_or_sock, n.inputs[6])
    if isinstance(b_val_or_sock, (tuple, list)):
        n.inputs[7].default_value = b_val_or_sock
    else:
        nt.links.new(b_val_or_sock, n.inputs[7])
    return n.outputs[2]


def mix_float(nt, factor_val_or_sock, a_val_or_sock, b_val_or_sock):
    """Blender 5.3 ShaderNodeMix (FLOAT): nutzt exakte Socket-Indizes (0=Factor, 2=A, 3=B, Out 0=Result)."""
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = "FLOAT"
    if isinstance(factor_val_or_sock, (int, float)):
        n.inputs[0].default_value = float(factor_val_or_sock)
    else:
        nt.links.new(factor_val_or_sock, n.inputs[0])
    if isinstance(a_val_or_sock, (int, float)):
        n.inputs[2].default_value = float(a_val_or_sock)
    else:
        nt.links.new(a_val_or_sock, n.inputs[2])
    if isinstance(b_val_or_sock, (int, float)):
        n.inputs[3].default_value = float(b_val_or_sock)
    else:
        nt.links.new(b_val_or_sock, n.inputs[3])
    return n.outputs[0]


def build_source_pbr_material(mat_name, preset_key, decal_info=None, box_scale_mult=1.0):
    preset = MATERIAL_PRESETS[preset_key]
    mat = bpy.data.materials.new(name=mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Transparente / Emissive Sondermaterialien (WAGO Polycarbonat, Lampenglas, Glühfaden)
    if preset.get("transparent"):
        rgba = preset["rgba"]
        bsdf.inputs["Base Color"].default_value = (*rgba, 1.0)
        bsdf.inputs["Roughness"].default_value = preset["roughness"]
        bsdf.inputs["Alpha"].default_value = preset["alpha"]
        if decal_info is not None:
            decal_path = os.path.join(DECAL_ROOT, decal_info["image"])
            d_img = load_image_cached(decal_path, "sRGB")
            if d_img:
                uv_n = nt.nodes.new("ShaderNodeUVMap")
                uv_n.uv_map = "UV_Decal"
                tex = nt.nodes.new("ShaderNodeTexImage")
                tex.image = d_img
                tex.extension = "CLIP"
                nt.links.new(uv_n.outputs["UV"], tex.inputs["Vector"])
                res_col = mix_rgba(nt, tex.outputs["Alpha"], (*rgba, 1.0), tex.outputs["Color"])
                nt.links.new(res_col, bsdf.inputs["Base Color"])
        return mat

    if preset.get("emissive"):
        rgba = preset["rgba"]
        bsdf.inputs["Base Color"].default_value = (*rgba, 1.0)
        bsdf.inputs["Roughness"].default_value = preset["roughness"]
        bsdf.inputs["Emission Color"].default_value = (*rgba, 1.0)
        bsdf.inputs["Emission Strength"].default_value = preset["emission_strength"]
        return mat

    # Standard-Opakes PBR-Material: Echter CC0-Scan über Object-Box-Projection (streckfrei!)
    tex_coord = nt.nodes.new("ShaderNodeTexCoord")
    mapping = nt.nodes.new("ShaderNodeMapping")
    sc = preset["box_scale"] * box_scale_mult
    mapping.inputs["Scale"].default_value = (sc, sc, sc)
    nt.links.new(tex_coord.outputs["Object"], mapping.inputs["Vector"])

    cc0_key = preset["cc0"]
    col_path = find_cc0_file(cc0_key, "color")
    nor_path = find_cc0_file(cc0_key, "normal_gl")
    rgh_path = find_cc0_file(cc0_key, "roughness")

    # 1. Base Color (CC0-Textur getönt auf exakte DIN-Bauteilfarbe)
    tint = preset["tint"]
    base_color_socket = None
    if col_path:
        t_col = nt.nodes.new("ShaderNodeTexImage")
        t_col.image = load_image_cached(col_path, "sRGB")
        t_col.projection = "BOX"
        t_col.projection_blend = 0.25
        nt.links.new(mapping.outputs["Vector"], t_col.inputs["Vector"])

        tinted = mix_rgba(nt, preset["tint_mix"], t_col.outputs["Color"], (*tint, 1.0), blend_type="MIX")
        # Subtile Mikro-Variation aus der CC0-Textur erhalten
        base_color_socket = mix_rgba(nt, 0.20, tinted, t_col.outputs["Color"], blend_type="MULTIPLY")
    else:
        bsdf.inputs["Base Color"].default_value = (*tint, 1.0)

    # 2. Optionaler gestochen scharfer Qt-Vektor-Aufdruck auf der Frontfläche!
    if decal_info is not None:
        decal_path = os.path.join(DECAL_ROOT, decal_info["image"])
        d_img = load_image_cached(decal_path, "sRGB")
        if d_img:
            uv_n = nt.nodes.new("ShaderNodeUVMap")
            uv_n.uv_map = "UV_Decal"
            t_dec = nt.nodes.new("ShaderNodeTexImage")
            t_dec.image = d_img
            t_dec.extension = "CLIP"
            nt.links.new(uv_n.outputs["UV"], t_dec.inputs["Vector"])

            # Maske: Nur auf Flächen, die zur Projektionsachse zeigen (dot(N, axis) > 0.55)
            geom = nt.nodes.new("ShaderNodeNewGeometry")
            dot = nt.nodes.new("ShaderNodeVectorMath")
            dot.operation = "DOT_PRODUCT"
            ax = decal_info["axis"]
            ax_vec = (0.0, 0.0, 1.0) if ax == "+Z" else ((0.0, 1.0, 0.0) if ax == "+Y" else (0.0, -1.0, 0.0))
            dot.inputs[1].default_value = ax_vec
            nt.links.new(geom.outputs["Normal"], dot.inputs[0])

            gt = nt.nodes.new("ShaderNodeMath")
            gt.operation = "GREATER_THAN"
            gt.inputs[1].default_value = 0.55
            nt.links.new(dot.outputs["Value"], gt.inputs[0])

            mul_mask = nt.nodes.new("ShaderNodeMath")
            mul_mask.operation = "MULTIPLY"
            nt.links.new(gt.outputs["Value"], mul_mask.inputs[0])
            nt.links.new(t_dec.outputs["Alpha"], mul_mask.inputs[1])

            a_in = base_color_socket if base_color_socket is not None else (*tint, 1.0)
            base_color_socket = mix_rgba(nt, mul_mask.outputs["Value"], a_in, t_dec.outputs["Color"], blend_type="MIX")

    if base_color_socket is not None:
        nt.links.new(base_color_socket, bsdf.inputs["Base Color"])

    # 3. Metallic
    bsdf.inputs["Metallic"].default_value = preset["metallic"]

    # 4. Roughness (gemischt aus realem CC0-Roughness-Scan + physikalischem Zielwert)
    if rgh_path:
        t_rgh = nt.nodes.new("ShaderNodeTexImage")
        t_rgh.image = load_image_cached(rgh_path, "Non-Color")
        t_rgh.projection = "BOX"
        t_rgh.projection_blend = 0.25
        nt.links.new(mapping.outputs["Vector"], t_rgh.inputs["Vector"])

        res_r = mix_float(nt, preset["rough_mix"], preset["roughness"], t_rgh.outputs["Color"])
        nt.links.new(res_r, bsdf.inputs["Roughness"])
    else:
        bsdf.inputs["Roughness"].default_value = preset["roughness"]

    # 5. Mikro-Normal-Map aus dem CC0-Scan
    if nor_path:
        t_nor = nt.nodes.new("ShaderNodeTexImage")
        t_nor.image = load_image_cached(nor_path, "Non-Color")
        t_nor.projection = "BOX"
        t_nor.projection_blend = 0.25
        nt.links.new(mapping.outputs["Vector"], t_nor.inputs["Vector"])

        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = preset["normal_str"]
        nt.links.new(t_nor.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def set_origin_to_point(obj, world_point):
    saved_cursor = bpy.context.scene.cursor.location.copy()
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.context.scene.cursor.location = Vector(world_point)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.context.scene.cursor.location = saved_cursor


def create_shared_atlas_uv(objs):
    """Packt alle übergebenen opaken Objekte gemeinsam auf einen überlappungsfreien UV-Atlas ('UVMap')."""
    for o in objs:
        uv = o.data.uv_layers.get("UVMap") or o.data.uv_layers.new(name="UVMap")
        o.data.uv_layers.active = uv
        uv.active_render = True

    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]

    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.012, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def add_bake_target_to_materials(mats, img):
    nodes_added = []
    for m in mats:
        nt = m.node_tree
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = img
        for nd in nt.nodes:
            nd.select = False
        n.select = True
        nt.nodes.active = n
        nodes_added.append((m, n))
    return nodes_added


def remove_bake_target_nodes(nodes_added):
    for m, n in nodes_added:
        m.node_tree.nodes.remove(n)


def reroute_bsdf_input_to_emit(mats, input_name):
    """Leitet einen BSDF-Kanal (Base Color / Metallic / Roughness) temporär auf Emission um -> 100 % exakt auch für Metalle!"""
    saved = []
    for m in mats:
        nt = m.node_tree
        out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if not out or not bsdf:
            continue
        old_links = list(out.inputs["Surface"].links)
        old_from = old_links[0].from_socket if old_links else None
        for lk in old_links:
            nt.links.remove(lk)

        em = nt.nodes.new("ShaderNodeEmission")
        inp = bsdf.inputs[input_name]
        if inp.is_linked:
            src_sock = inp.links[0].from_socket
            nt.links.new(src_sock, em.inputs["Color"])
        else:
            val = inp.default_value
            if isinstance(val, (int, float)):
                em.inputs["Color"].default_value = (val, val, val, 1.0)
            else:
                em.inputs["Color"].default_value = (val[0], val[1], val[2], 1.0)

        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
        saved.append((m, out, old_from, em))
    return saved


def restore_bsdf_outputs(saved):
    for m, out, old_from, em in saved:
        nt = m.node_tree
        for lk in list(out.inputs["Surface"].links):
            nt.links.remove(lk)
        if old_from is not None:
            nt.links.new(old_from, out.inputs["Surface"])
        nt.nodes.remove(em)


def bake_pass(objs, mats, img, bake_type, samples=1, margin=8, normal_space="TANGENT"):
    bpy.context.scene.cycles.samples = samples
    nodes = add_bake_target_to_materials(mats, img)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]

    bpy.context.scene.render.bake.margin = margin
    bpy.context.scene.render.bake.use_clear = True
    if bake_type == "NORMAL":
        bpy.context.scene.render.bake.normal_space = normal_space
        bpy.context.scene.render.bake.normal_r = "POS_X"
        bpy.context.scene.render.bake.normal_g = "POS_Y"  # Unity OpenGL +Y!
        bpy.context.scene.render.bake.normal_b = "POS_Z"
    bpy.ops.object.bake(type=bake_type)
    remove_bake_target_nodes(nodes)


def img_to_numpy(img):
    w, h = img.size[0], img.size[1]
    arr = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(arr)
    return arr.reshape((h, w, 4))


def save_numpy_png(path, rgba_float, colorspace="Non-Color"):
    h, w, _ = rgba_float.shape
    img = bpy.data.images.new(name=os.path.basename(path), width=w, height=h, alpha=True, float_buffer=False)
    try:
        img.colorspace_settings.name = colorspace
    except Exception:
        pass
    img.pixels.foreach_set(np.clip(rgba_float, 0.0, 1.0).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def linear_to_srgb(arr):
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(a, 1.0 / 2.4) - 0.055)


def make_final_baked_material(mat_name, albedo_path, normal_path, mg_path, ao_path):
    mat = bpy.data.materials.new(name=mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = load_image_cached(albedo_path, "sRGB")
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_nor = nt.nodes.new("ShaderNodeTexImage")
    t_nor.image = load_image_cached(normal_path, "Non-Color")
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(t_nor.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    t_mg = nt.nodes.new("ShaderNodeTexImage")
    t_mg.image = load_image_cached(mg_path, "Non-Color")
    nt.links.new(t_mg.outputs["Color"], bsdf.inputs["Metallic"])

    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(t_mg.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])

    return mat


def process_asset(asset_name, tex_size, target_total_tris):
    manifest_path = os.path.join(FC_ROOT, f"{asset_name}_parts", "manifest.json")
    with open(manifest_path, "r", encoding="utf-8") as f:
        manifest = json.load(f)

    clear_scene()
    asset_type = manifest["asset_type"]
    raw_total = max(1, manifest["total_tris"])

    # 1. Alle CAD-Teile importieren, proportional decimaten & Quell-Materialien zuweisen
    grouped_objs = {}  # pivot_group -> [obj, ...]
    pivot_origins = {}
    opaque_source_mats = []
    special_objs = []  # Transparent/Emissive (nicht im opaken Atlas)

    for p in manifest["parts"]:
        obj = import_obj_mesh(p["obj_file"], p["name"])
        if obj is None:
            continue

        # Proportionales Tri-Budget pro Teil (mit Minimum, damit kleine wichtige Details scharf bleiben!)
        part_tris = max(1, len(obj.data.polygons))
        if raw_total > target_total_tris:
            part_budget = max(160, int(target_total_tris * (part_tris / float(raw_total))))
            decimate_and_smooth(obj, part_budget)
        else:
            decimate_and_smooth(obj, part_tris)

        decal_info = p.get("decal")
        if decal_info is not None:
            create_decal_uv(obj, decal_info)

        mat_tag = p["material"]
        box_mult = 0.28 if asset_type == "rohbau_prop" else 1.0
        src_mat = build_source_pbr_material(f"Src_{p['name']}_{mat_tag}", mat_tag, decal_info, box_scale_mult=box_mult)
        obj.data.materials.clear()
        obj.data.materials.append(src_mat)

        piv_group = p["pivot_group"]
        if asset_type == "rohbau_prop" and p["name"] not in SEPARATE_TRANSPARENT_OR_EMISSIVE:
            piv_group = asset_name

        if piv_group in SEPARATE_TRANSPARENT_OR_EMISSIVE or p["name"] in SEPARATE_TRANSPARENT_OR_EMISSIVE:
            special_objs.append((obj, piv_group, p["pivot_origin"], mat_tag, decal_info))
        else:
            grouped_objs.setdefault(piv_group, []).append(obj)
            if piv_group not in pivot_origins or any(abs(v) > 1e-6 for v in p["pivot_origin"]):
                pivot_origins[piv_group] = p["pivot_origin"]
            opaque_source_mats.append(src_mat)

    # 2. Pro Pivot-Gruppe opake Teile joinen & Scharnier-Ursprung setzen
    opaque_pivot_objs = []
    for piv_group, obj_list in grouped_objs.items():
        if len(obj_list) > 1:
            bpy.ops.object.select_all(action="DESELECT")
            for o in obj_list:
                o.select_set(True)
            bpy.context.view_layer.objects.active = obj_list[0]
            bpy.ops.object.join()
        merged = obj_list[0]
        merged.name = piv_group
        set_origin_to_point(merged, pivot_origins.get(piv_group, [0.0, 0.0, 0.0]))
        opaque_pivot_objs.append(merged)

    # Sonder-Objekte (WAGO Polycarbonat, Lampen-Glaskuppel, Glühfaden, Baustrahler-LED) temporär fürs AO-Baking ausblenden!
    for (sobj, sname, spiv, smat, sdec) in special_objs:
        sobj.name = sname
        set_origin_to_point(sobj, spiv)
        # Bei transparentem Glas/Polycarbonat: während Opak-AO unsichtbar, damit Inneres hell bleibt!
        if smat in ("wago_polycarbonate", "lamp_glass"):
            sobj.hide_render = True

    # 3. Gemeinsamen Atlas-UV ('UVMap') über alle opaken Pivot-Objekte erzeugen
    create_shared_atlas_uv(opaque_pivot_objs)

    # 4. Cycles PBR Baking (Albedo, Metallic, Roughness via EMIT; Normal via NORMAL; AO via AO!)
    img_alb = bpy.data.images.new(f"{asset_name}_BakeAlb", width=tex_size, height=tex_size, alpha=False, float_buffer=True)
    img_met = bpy.data.images.new(f"{asset_name}_BakeMet", width=tex_size, height=tex_size, alpha=False, float_buffer=True)
    img_rgh = bpy.data.images.new(f"{asset_name}_BakeRgh", width=tex_size, height=tex_size, alpha=False, float_buffer=True)
    img_nor = bpy.data.images.new(f"{asset_name}_BakeNor", width=tex_size, height=tex_size, alpha=False, float_buffer=True)
    img_ao  = bpy.data.images.new(f"{asset_name}_BakeAO",  width=tex_size, height=tex_size, alpha=False, float_buffer=True)

    for im in (img_met, img_rgh, img_nor, img_ao):
        im.colorspace_settings.name = "Non-Color"

    # 4a. Albedo (EMIT, 2 Samples)
    sv = reroute_bsdf_input_to_emit(opaque_source_mats, "Base Color")
    bake_pass(opaque_pivot_objs, opaque_source_mats, img_alb, "EMIT", samples=2, margin=8)
    restore_bsdf_outputs(sv)

    # 4b. Metallic (EMIT, 1 Sample)
    sv = reroute_bsdf_input_to_emit(opaque_source_mats, "Metallic")
    bake_pass(opaque_pivot_objs, opaque_source_mats, img_met, "EMIT", samples=1, margin=8)
    restore_bsdf_outputs(sv)

    # 4c. Roughness (EMIT, 1 Sample)
    sv = reroute_bsdf_input_to_emit(opaque_source_mats, "Roughness")
    bake_pass(opaque_pivot_objs, opaque_source_mats, img_rgh, "EMIT", samples=1, margin=8)
    restore_bsdf_outputs(sv)

    # 4d. Normal Map Tangent-Space OpenGL +Y (2 Samples)
    bake_pass(opaque_pivot_objs, opaque_source_mats, img_nor, "NORMAL", samples=2, margin=8)

    # 4e. Raytraced Ambient Occlusion (24 Samples — satte Tiefe in Schuko-Topf, Schraubschlitzen & Zange!)
    bake_pass(opaque_pivot_objs, opaque_source_mats, img_ao, "AO", samples=24, margin=8)

    # 5. Texturen für Unity 6 URP speichern
    alb_path = os.path.join(TEX_ASSETS_DIR, f"{asset_name}_Albedo.png")
    nor_path = os.path.join(TEX_ASSETS_DIR, f"{asset_name}_Normal.png")
    mg_path  = os.path.join(TEX_ASSETS_DIR, f"{asset_name}_MetallicGloss.png")
    ao_path  = os.path.join(TEX_ASSETS_DIR, f"{asset_name}_AO.png")

    alb_lin = img_to_numpy(img_alb)
    alb_srgb = np.ones_like(alb_lin)
    alb_srgb[..., :3] = linear_to_srgb(alb_lin[..., :3])
    save_numpy_png(alb_path, alb_srgb, colorspace="Non-Color")

    nor_arr = img_to_numpy(img_nor)
    nor_arr[..., 3] = 1.0
    save_numpy_png(nor_path, nor_arr, colorspace="Non-Color")

    met_arr = img_to_numpy(img_met)[..., 0]
    rgh_arr = img_to_numpy(img_rgh)[..., 0]
    mg_rgba = np.zeros((tex_size, tex_size, 4), dtype=np.float32)
    mg_rgba[..., 0] = met_arr
    mg_rgba[..., 1] = met_arr
    mg_rgba[..., 2] = met_arr
    mg_rgba[..., 3] = np.clip(1.0 - rgh_arr, 0.04, 0.96)  # Smoothness!
    save_numpy_png(mg_path, mg_rgba, colorspace="Non-Color")

    ao_lin = img_to_numpy(img_ao)[..., 0]
    # Sanfter Kontrast für AO (tief in Ritzen, 1.0 auf offenen Flächen)
    ao_clean = np.clip(np.power(np.clip(ao_lin, 0.0, 1.0), 1.15), 0.18, 1.0)
    ao_rgba = np.ones((tex_size, tex_size, 4), dtype=np.float32)
    ao_rgba[..., 0] = ao_clean
    ao_rgba[..., 1] = ao_clean
    ao_rgba[..., 2] = ao_clean
    save_numpy_png(ao_path, ao_rgba, colorspace="Non-Color")

    # 6. Alle opaken Objekte auf das EINE finale Baked-PBR-Material umstellen + UV_Decal aufräumen!
    final_mat = make_final_baked_material(f"{asset_name}_PBR", alb_path, nor_path, mg_path, ao_path)
    for o in opaque_pivot_objs:
        uv_dec = o.data.uv_layers.get("UV_Decal")
        if uv_dec:
            o.data.uv_layers.remove(uv_dec)
        o.data.materials.clear()
        o.data.materials.append(final_mat)

    # Sonder-Objekte wieder einblenden & sauberes Unity-Material geben
    for (sobj, sname, spiv, smat, sdec) in special_objs:
        sobj.hide_render = False
        if smat == "led_emitter":
            # Baustrahler LED-Front auf UVMap (Decal) belassen & eigenes Emissive-Material geben
            if sobj.data.uv_layers.get("UV_Decal"):
                sobj.data.uv_layers["UV_Decal"].name = "UVMap"
            em_mat = bpy.data.materials.new(name=f"{asset_name}_LED_Emissive")
            em_mat.use_nodes = True
            bsdf = em_mat.node_tree.nodes.get("Principled BSDF")
            d_img = load_image_cached(os.path.join(DECAL_ROOT, sdec["image"]), "sRGB")
            t_em = em_mat.node_tree.nodes.new("ShaderNodeTexImage")
            t_em.image = d_img
            em_mat.node_tree.links.new(t_em.outputs["Color"], bsdf.inputs["Base Color"])
            em_mat.node_tree.links.new(t_em.outputs["Color"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 2.8
            bsdf.inputs["Roughness"].default_value = 0.14
            sobj.data.materials.clear()
            sobj.data.materials.append(em_mat)
        elif smat == "wago_polycarbonate":
            if sobj.data.uv_layers.get("UV_Decal"):
                sobj.data.uv_layers["UV_Decal"].name = "UVMap"
            pc_mat = bpy.data.materials.new(name="WAGO_Polycarbonat")
            pc_mat.use_nodes = True
            bsdf = pc_mat.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Base Color"].default_value = (0.88, 0.92, 0.96, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.10
            bsdf.inputs["Alpha"].default_value = 0.34
            sobj.data.materials.clear()
            sobj.data.materials.append(pc_mat)
        elif smat == "lamp_glass":
            g_mat = bpy.data.materials.new(name="Leuchte_Glas")
            g_mat.use_nodes = True
            bsdf = g_mat.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Base Color"].default_value = (0.95, 0.94, 0.90, 1.0)
            bsdf.inputs["Roughness"].default_value = 0.22
            bsdf.inputs["Alpha"].default_value = 0.78
            sobj.data.materials.clear()
            sobj.data.materials.append(g_mat)
        elif smat == "lamp_filament":
            f_mat = bpy.data.materials.new(name="Gluehfaden")
            f_mat.use_nodes = True
            bsdf = f_mat.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Base Color"].default_value = (1.0, 0.86, 0.42, 1.0)
            bsdf.inputs["Emission Color"].default_value = (1.0, 0.82, 0.38, 1.0)
            bsdf.inputs["Emission Strength"].default_value = 2.5
            sobj.data.materials.clear()
            sobj.data.materials.append(f_mat)

    # 7. Bei Rohbau-Props: zu 1 Objekt mit Origin (0,0,0) joinen; bei Einzel-Mesh-Elektro-Assets einen
    #    AssetAnchor-Empty hinzufügen, damit Unity ALLE 9 Elektro-FBXs mit identischer Root-Rotation importiert!
    if asset_type == "rohbau_prop":
        all_meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
        if len(all_meshes) > 1:
            bpy.ops.object.select_all(action="DESELECT")
            for o in all_meshes:
                o.select_set(True)
            bpy.context.view_layer.objects.active = all_meshes[0]
            bpy.ops.object.join()
        root_obj = bpy.context.view_layer.objects.active
        root_obj.name = asset_name
        set_origin_to_point(root_obj, [0.0, 0.0, 0.0])
    else:
        if len([o for o in bpy.context.scene.objects]) == 1:
            bpy.ops.object.empty_add(type="PLAIN_AXES", location=(0.0, 0.0, 0.0))
            bpy.context.active_object.name = "AssetAnchor"

    # Unbenutzte Temporär-Bilder aufräumen vor .blend-Save
    for im in (img_alb, img_met, img_rgh, img_nor, img_ao):
        bpy.data.images.remove(im)

    final_tris = sum(sum(len(poly.vertices) - 2 for poly in o.data.polygons) for o in bpy.context.scene.objects if o.type == "MESH")
    final_mats = len(set(m.name for o in bpy.context.scene.objects if o.type == "MESH" for m in o.data.materials if m))

    blend_path = os.path.join(BLEND_DIR, f"{asset_name}.blend")
    fbx_path = os.path.join(MODELS_DIR, f"{asset_name}.fbx")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z" if asset_type == "rohbau_prop" else "Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
    )
    print(f"[CyclesBake] {asset_name:26s} | tris={final_tris:5d} | mats={final_mats} | {tex_size}px PBR -> {fbx_path}")


def main():
    import shutil
    # Direkt-Decals für transparente/emissive Sonder-Materialien ebenfalls nach Art/Textures/Assets/ kopieren
    for direct_decal in ("Decal_Baustrahler_LED.png", "Decal_Wago221_Print.png"):
        src = os.path.join(DECAL_ROOT, direct_decal)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(TEX_ASSETS_DIR, direct_decal))

    for asset_name, tex_size, target_tris in ASSETS_TO_PROCESS:
        process_asset(asset_name, tex_size, target_tris)
    print("[CyclesBake] Alle 13 FreeCAD-Assets erfolgreich mit CC0-PBR + Decals + AO gebacken & als FBX exportiert!")


if __name__ == "__main__":
    main()
