"""
Reproduzierbarer Blender-5.3-Generator (Phase 3 Hyper-Realismus-Upgrade) für alle 9 maßstabsgetreuen
DIN-Elektrobauteile & Handwerks-Werkzeuge (1 Blender Unit = 1 m, Front auf +Z, Oben auf +Y).

Erzeugt:
1. MiniVerteilung_FI_LS.fbx  (inkl. DIN-Hutschiene, FI-Testtaste, Anzeigefenster, Schraubköpfe)
2. Abzweigdose_UP_AP.fbx     (inkl. geriffelter Kabelmembranen, Eck-Befestigungsdome, Cover_Deckel)
3. Wago_221_413.fbx          (transparentes Polycarbonat, Kupferschiene, 3 ergonomische Hebel + 11mm-Lehre)
4. Schuko_Steckdose.fbx      (tiefer Schuko-Topf, Messing-PE-Federn, Zentralschraube, UP-Dose)
5. Schalter_Einsatz.fbx      (Gira/Busch-Jaeger-Fase, Metall-Tragring mit Krallen, Rocker_Wippe)
6. Wand_Deckenleuchte.fbx    (gebürsteter Metall-Sockel, Porzellan-Kragen, Glühfaden + Glaskuppel)
7. Duspol_Spannungspruefer.fbx (2-poliger Spannungsprüfer mit LED-Balken, LCD, Prüfspitzen)
8. Abisolierzange.fbx        (automatische Abisolierzange mit 11mm-Längenanschlag)
9. Warnschild_NichtSchalten.fbx (DIN 4844 rotes Warnschild 'Nicht schalten - Es wird gearbeitet!')
"""
import math
import os
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MODELS_DIR = os.path.normpath(os.path.join(SCRIPT_DIR, "..", "Models"))
os.makedirs(MODELS_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name, rgba, metallic=0.0, roughness=0.40, alpha=1.0, emission=None, emission_strength=0.9):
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
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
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


def add_cylinder(name, location, radius, depth, mat, rotation=(0.0, 0.0, 0.0), vertices=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth, location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    obj.data.materials.append(mat)
    return obj


def add_sphere(name, location, radius, mat, segments=24, rings=14):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=radius, location=location)
    obj = bpy.context.active_object
    obj.name = name
    obj.data.materials.append(mat)
    return obj


def join_static_parts(keep_separate_names):
    """Führt statische Teil-Meshes pro Bauteil zu einem Multi-Material-Mesh zusammen (halbiert Draw Calls für Mobile VR!)."""
    keep = set(keep_separate_names)
    static_objs = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.name not in keep and o.parent is None]
    if len(static_objs) > 1:
        bpy.ops.object.select_all(action="DESELECT")
        for o in static_objs:
            o.select_set(True)
        bpy.context.view_layer.objects.active = static_objs[0]
        bpy.ops.object.join()
        static_objs[0].name = "Body_Static"

    # Auch Kinder von Cover-Objekten (z. B. Deckel-Schrauben / Schuko-Topf) sauber in das Cover joinen
    for cover_name in keep:
        cover = bpy.data.objects.get(cover_name)
        if cover is None or cover.type != "MESH":
            continue
        children = [o for o in bpy.context.scene.objects if o.parent == cover and o.type == "MESH"]
        if children:
            bpy.ops.object.select_all(action="DESELECT")
            cover.select_set(True)
            for ch in children:
                ch.select_set(True)
            bpy.context.view_layer.objects.active = cover
            bpy.ops.object.join()


def export_fbx_and_blend(asset_name, keep_separate=()):
    join_static_parts(keep_separate)
    tri_count = 0
    for obj in bpy.context.scene.objects:
        if obj.type == "MESH":
            tri_count += sum(len(p.vertices) - 2 for p in obj.data.polygons)

    blend_path = os.path.join(SCRIPT_DIR, f"{asset_name}.blend")
    fbx_path = os.path.join(MODELS_DIR, f"{asset_name}.fbx")

    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
    )
    print(f"[BlenderGen] Exported {asset_name}.fbx ({tri_count} tris) -> {fbx_path}")


def build_mini_verteilung():
    clear_scene()
    housing_mat = make_material("Verteilung_Gehaeuse", (0.87, 0.88, 0.90), roughness=0.34)
    inner_mat = make_material("Verteilung_Innen", (0.20, 0.22, 0.25), roughness=0.55)
    din_rail_mat = make_material("DIN_Hutschiene", (0.76, 0.78, 0.81), metallic=0.88, roughness=0.26)
    breaker_mat = make_material("Automat_Weiss", (0.95, 0.95, 0.96), roughness=0.28)
    blue_mat = make_material("FI_Blau", (0.10, 0.38, 0.88), roughness=0.30)
    dark_mat = make_material("LS_Hebel", (0.13, 0.14, 0.17), roughness=0.35)
    copper_mat = make_material("Schiene_L", (0.82, 0.48, 0.20), metallic=0.92, roughness=0.22)
    pe_mat = make_material("Schiene_PE", (0.42, 0.78, 0.12), roughness=0.35)
    brass_mat = make_material("Schraube_Messing", (0.88, 0.74, 0.30), metallic=0.90, roughness=0.22)
    green_flag = make_material("Flag_Gruen", (0.12, 0.78, 0.28), roughness=0.30)

    add_box("Gehaeuse", (0.0, 0.0, 0.035), (0.185, 0.225, 0.070), housing_mat, bevel=0.005)
    add_box("Innenmulde", (0.0, 0.0, 0.068), (0.158, 0.190, 0.006), inner_mat)
    add_box("Hutschiene", (0.0, 0.0, 0.073), (0.152, 0.035, 0.008), din_rail_mat)

    # FI-Schutzschalter (RCD 30mA, 2 TE) mit Testtaste, Statusfenster & Schraubköpfen
    add_box("FI_RCD_Koerper", (-0.036, 0.005, 0.094), (0.066, 0.090, 0.044), breaker_mat, bevel=0.0025)
    add_box("FI_Kippschalter", (-0.036, 0.005, 0.122), (0.046, 0.016, 0.024), blue_mat, bevel=0.002)
    add_box("FI_Testtaste", (-0.056, 0.030, 0.117), (0.014, 0.012, 0.008), dark_mat, bevel=0.001)
    add_box("FI_Flag", (-0.020, 0.025, 0.117), (0.012, 0.006, 0.004), green_flag)

    # LS-Schalter (B16, 1 TE)
    add_box("LS_B16_Koerper", (0.038, 0.005, 0.094), (0.036, 0.090, 0.044), breaker_mat, bevel=0.0025)
    add_box("LS_Kippschalter", (0.038, 0.005, 0.122), (0.026, 0.016, 0.024), dark_mat, bevel=0.002)
    add_box("LS_Flag", (0.038, 0.025, 0.117), (0.012, 0.006, 0.004), green_flag)

    # PE-, N- und L-Klemmschienen inkl. Messing-Klemmschrauben
    add_box("Klemmschiene_PE", (-0.044, 0.084, 0.079), (0.058, 0.017, 0.015), pe_mat, bevel=0.0015)
    add_box("Klemmschiene_N", (0.044, 0.084, 0.079), (0.058, 0.017, 0.015), blue_mat, bevel=0.0015)
    add_box("Klemmschiene_L", (0.0, -0.080, 0.079), (0.068, 0.017, 0.015), copper_mat, bevel=0.0015)
    for sx in [-0.058, -0.044, -0.030, 0.030, 0.044, 0.058]:
        add_cylinder("Klemmschraube", (sx, 0.084, 0.088), 0.0032, 0.004, brass_mat, vertices=10)

    export_fbx_and_blend("MiniVerteilung_FI_LS", keep_separate=("FI_Kippschalter", "LS_Kippschalter"))


def build_abzweigdose():
    clear_scene()
    box_mat = make_material("Dose_Grau", (0.26, 0.28, 0.32), roughness=0.52)
    membrane_mat = make_material("Membran_Weich", (0.12, 0.13, 0.15), roughness=0.78)
    cover_mat = make_material("Deckel_Weiss", (0.93, 0.93, 0.94), roughness=0.34)
    screw_mat = make_material("Deckel_Schraube", (0.76, 0.78, 0.80), metallic=0.85, roughness=0.28)

    add_box("Dose_Boden", (0.0, 0.0, 0.006), (0.108, 0.108, 0.012), box_mat, bevel=0.003)
    add_box("Wand_Oben", (0.0, 0.049, 0.025), (0.108, 0.009, 0.046), box_mat, bevel=0.0015)
    add_box("Wand_Unten", (0.0, -0.049, 0.025), (0.108, 0.009, 0.046), box_mat, bevel=0.0015)
    add_box("Wand_Links", (-0.049, 0.0, 0.025), (0.009, 0.094, 0.046), box_mat, bevel=0.0015)
    add_box("Wand_Rechts", (0.049, 0.0, 0.025), (0.009, 0.094, 0.046), box_mat, bevel=0.0015)

    for x, y, rot in [
        (-0.024, 0.056, (math.pi / 2, 0, 0)),
        (0.024, 0.056, (math.pi / 2, 0, 0)),
        (-0.024, -0.056, (math.pi / 2, 0, 0)),
        (0.024, -0.056, (math.pi / 2, 0, 0)),
        (-0.056, 0.0, (0, math.pi / 2, 0)),
        (0.056, 0.0, (0, math.pi / 2, 0)),
    ]:
        add_cylinder("Kabelmembran", (x, y, 0.025), 0.0095, 0.010, membrane_mat, rotation=rot, vertices=14)

    cover = add_box("Cover_Deckel", (0.0, 0.0, 0.051), (0.114, 0.114, 0.007), cover_mat, bevel=0.0025)
    # 4 Eck-Schrauben am Deckel als Kindobjekt von Cover_Deckel (verschwinden im X-Ray mit!)
    for cx in (-0.046, 0.046):
        for cy in (-0.046, 0.046):
            s = add_cylinder("DeckelSchraube", (cx, cy, 0.055), 0.0032, 0.003, screw_mat, vertices=10)
            s.parent = cover

    export_fbx_and_blend("Abzweigdose_UP_AP", keep_separate=("Cover_Deckel",))


def build_wago_221_413():
    clear_scene()
    clear_body_mat = make_material("WAGO_Polycarbonat", (0.84, 0.88, 0.92), roughness=0.14, alpha=0.38)
    orange_mat = make_material("WAGO_Orange", (0.98, 0.34, 0.02), roughness=0.28)
    copper_mat = make_material("WAGO_Kupferschiene", (0.90, 0.56, 0.24), metallic=0.95, roughness=0.18)
    steel_mat = make_material("WAGO_Klemmfeder", (0.78, 0.80, 0.84), metallic=0.90, roughness=0.24)

    # Realmaße WAGO 221-413 (18.7 mm x 18.6 mm x 8.3 mm) inkl. 11mm-Abisolierlehren-Kerbe
    add_box("WAGO_Gehaeuse", (0.0, 0.0, 0.0042), (0.0187, 0.0186, 0.0084), clear_body_mat, bevel=0.0009)
    add_box("Kupfer_Stromschiene", (0.0, -0.0022, 0.0030), (0.0160, 0.0048, 0.0018), copper_mat)
    add_box("Abisolierlehre_11mm", (0.0096, -0.001, 0.0042), (0.0008, 0.0110, 0.0018), orange_mat)

    for idx, x in enumerate([-0.0056, 0.0, 0.0056]):
        add_box(f"Feder_{idx}", (x, -0.001, 0.0046), (0.0036, 0.0032, 0.0024), steel_mat)
        add_box(f"Lever_{idx}", (x, 0.0022, 0.0094), (0.0044, 0.0128, 0.0022), orange_mat, bevel=0.0005)

    export_fbx_and_blend("Wago_221_413", keep_separate=("Lever_0", "Lever_1", "Lever_2"))


def build_schuko_steckdose():
    clear_scene()
    frame_mat = make_material("Schuko_Weiss", (0.96, 0.96, 0.97), roughness=0.20)
    well_mat = make_material("Schuko_Topf", (0.87, 0.87, 0.89), roughness=0.34)
    up_mat = make_material("UP_Dose_Schwarz", (0.14, 0.14, 0.16), roughness=0.62)
    steel_mat = make_material("Tragring_Stahl", (0.74, 0.76, 0.79), metallic=0.88, roughness=0.28)
    brass_mat = make_material("PE_Messing", (0.88, 0.72, 0.26), metallic=0.92, roughness=0.20)
    hole_mat = make_material("Steckloch", (0.06, 0.06, 0.08), roughness=0.85)

    add_cylinder("UP_Unterputzdose", (0.0, 0.0, 0.012), 0.034, 0.024, up_mat, vertices=24)
    add_box("Tragring", (0.0, 0.0, 0.023), (0.072, 0.072, 0.003), steel_mat)

    cover = add_box("Cover_Rahmen", (0.0, 0.0, 0.029), (0.086, 0.086, 0.012), frame_mat, bevel=0.0035)
    topf = add_cylinder("Cover_Topf", (0.0, 0.0, 0.0355), 0.0245, 0.006, well_mat, vertices=28)
    topf.parent = cover
    # Zentralschraube + Stecklöcher + geschwungene Messing-PE-Federn
    schraube = add_cylinder("Zentralschraube", (0.0, 0.0, 0.039), 0.0028, 0.002, steel_mat, vertices=12)
    schraube.parent = cover
    l_hole = add_cylinder("Steckloch_L", (0.0095, 0.0, 0.039), 0.0028, 0.004, hole_mat, vertices=14)
    n_hole = add_cylinder("Steckloch_N", (-0.0095, 0.0, 0.039), 0.0028, 0.004, hole_mat, vertices=14)
    pe1 = add_box("PE_Feder_Oben", (0.0, 0.0215, 0.0395), (0.0052, 0.0072, 0.0085), brass_mat, bevel=0.0008)
    pe2 = add_box("PE_Feder_Unten", (0.0, -0.0215, 0.0395), (0.0052, 0.0072, 0.0085), brass_mat, bevel=0.0008)
    for child in (l_hole, n_hole, pe1, pe2):
        child.parent = cover

    export_fbx_and_blend("Schuko_Steckdose", keep_separate=("Cover_Rahmen",))


def build_schalter_einsatz():
    clear_scene()
    frame_mat = make_material("Schalter_Rahmen", (0.95, 0.95, 0.96), roughness=0.22)
    rocker_mat = make_material("Schalter_Wippe", (0.98, 0.98, 0.99), roughness=0.18)
    up_mat = make_material("UP_Dose_Schwarz", (0.14, 0.14, 0.16), roughness=0.62)
    metal_mat = make_material("Tragring_Stahl", (0.74, 0.76, 0.79), metallic=0.88, roughness=0.28)
    brass_mat = make_material("Klemmen_Messing", (0.86, 0.70, 0.28), metallic=0.90, roughness=0.24)

    add_cylinder("UP_Unterputzdose", (0.0, 0.0, 0.012), 0.034, 0.024, up_mat, vertices=24)
    add_box("Tragring", (0.0, 0.0, 0.023), (0.072, 0.072, 0.003), metal_mat)
    add_box("Klemmenblock_Hinten", (0.0, 0.0, 0.016), (0.044, 0.044, 0.014), brass_mat)
    add_box("Cover_Rahmen", (0.0, 0.0, 0.029), (0.086, 0.086, 0.011), frame_mat, bevel=0.0035)
    add_box("Rocker_Wippe", (0.0, 0.0, 0.040), (0.056, 0.056, 0.012), rocker_mat, rotation=(math.radians(8.0), 0.0, 0.0), bevel=0.0025)

    export_fbx_and_blend("Schalter_Einsatz", keep_separate=("Cover_Rahmen", "Rocker_Wippe"))


def build_wand_deckenleuchte():
    clear_scene()
    base_mat = make_material("Leuchte_Sockel", (0.26, 0.28, 0.32), metallic=0.65, roughness=0.32)
    porcelain_mat = make_material("Porzellan_Fassung", (0.94, 0.93, 0.90), roughness=0.22)
    filament_mat = make_material("Gluehfaden", (1.0, 0.85, 0.35), emission=(1.0, 0.82, 0.35), emission_strength=2.5)
    glass_mat = make_material("Leuchte_Glas", (0.96, 0.95, 0.91), roughness=0.18, alpha=0.82)
    clamp_mat = make_material("Luesterklemme", (0.90, 0.90, 0.86), roughness=0.42)

    add_cylinder("Sockel", (0.0, 0.0, 0.014), 0.058, 0.028, base_mat, vertices=28)
    add_cylinder("Porzellan_Kragen", (0.0, 0.0, 0.032), 0.026, 0.018, porcelain_mat, vertices=20)
    add_box("Anschlussklemme_L_N_PE", (0.0, 0.0, 0.020), (0.032, 0.014, 0.012), clamp_mat)
    add_sphere("Gluehfaden_Kern", (0.0, 0.0, 0.072), 0.016, filament_mat, segments=14, rings=10)
    add_sphere("Glaskuppel", (0.0, 0.0, 0.074), 0.050, glass_mat, segments=26, rings=16)

    export_fbx_and_blend("Wand_Deckenleuchte", keep_separate=("Glaskuppel", "Gluehfaden_Kern"))


def build_duspol():
    """Zweipoliger Spannungsprüfer (Benning Duspol Stil) mit LED-Stufenbalken, LCD & 2 Prüfspitzen."""
    clear_scene()
    body_black = make_material("Duspol_Gummi", (0.10, 0.11, 0.13), roughness=0.65)
    body_yellow = make_material("Duspol_Gelb", (0.96, 0.78, 0.04), roughness=0.30)
    lcd_mat = make_material("Duspol_LCD", (0.12, 0.22, 0.18), roughness=0.15, emission=(0.15, 0.75, 0.45), emission_strength=0.4)
    red_led = make_material("Duspol_LED_Rot", (0.98, 0.12, 0.10), emission=(1.0, 0.15, 0.10), emission_strength=1.4)
    metal_tip = make_material("Pruefspitze_Stahl", (0.86, 0.88, 0.90), metallic=0.95, roughness=0.18)

    # Hauptgriff (rechts) mit Gelb-Blende, LCD-Fenster und LED-Stufenbalken
    add_box("Hauptgriff", (0.0, 0.0, 0.0), (0.042, 0.165, 0.028), body_black, bevel=0.005)
    add_box("Gelb_Blende", (0.0, 0.010, 0.014), (0.034, 0.115, 0.005), body_yellow, bevel=0.002)
    add_box("LCD_Display", (0.0, 0.038, 0.0175), (0.026, 0.028, 0.002), lcd_mat)
    for idx, y in enumerate([-0.032, -0.020, -0.008, 0.004, 0.016]):
        add_box(f"LED_{idx}", (0.0, y, 0.0175), (0.022, 0.006, 0.002), red_led)
    add_cylinder("Pruefspitze_1", (0.0, 0.108, 0.0), 0.0022, 0.052, metal_tip, rotation=(math.pi / 2, 0, 0), vertices=12)

    # Zweiter Handgriff (Prüfspitze 2)
    add_box("Nebengriff", (-0.070, 0.0, 0.0), (0.024, 0.125, 0.024), body_black, bevel=0.004)
    add_box("Nebengriff_Ring", (-0.070, 0.052, 0.0), (0.028, 0.012, 0.028), body_yellow, bevel=0.002)
    add_cylinder("Pruefspitze_2", (-0.070, 0.088, 0.0), 0.0022, 0.052, metal_tip, rotation=(math.pi / 2, 0, 0), vertices=12)

    export_fbx_and_blend("Duspol_Spannungspruefer")


def build_abisolierzange():
    """Automatische Abisolierzange (Jokari/Knipex Stil) mit 11-mm-Längenanschlag."""
    clear_scene()
    red_grip = make_material("Zange_Rot", (0.85, 0.10, 0.10), roughness=0.42)
    blue_grip = make_material("Zange_Blau", (0.10, 0.34, 0.80), roughness=0.42)
    steel_mat = make_material("Zange_Stahl", (0.45, 0.47, 0.50), metallic=0.88, roughness=0.30)
    orange_stop = make_material("Anschlag_11mm", (0.98, 0.45, 0.04), roughness=0.35)

    add_box("Zangenkopf", (0.0, 0.042, 0.0), (0.036, 0.052, 0.014), steel_mat, bevel=0.002)
    add_box("Laengenanschlag_11mm", (0.014, 0.054, 0.009), (0.022, 0.008, 0.006), orange_stop)
    add_box("Griff_Oben", (-0.020, -0.042, 0.0), (0.018, 0.115, 0.016), red_grip, rotation=(0, 0, math.radians(-12)), bevel=0.003)
    add_box("Griff_Unten", (0.020, -0.042, 0.0), (0.018, 0.115, 0.016), blue_grip, rotation=(0, 0, math.radians(12)), bevel=0.003)

    export_fbx_and_blend("Abisolierzange")


def build_warnschild():
    """DIN 4844 Warnschild 'Nicht schalten! Es wird gearbeitet!' (Regel 2 der 5 Sicherheitsregeln)."""
    clear_scene()
    red_mat = make_material("DIN_Signalrot", (0.86, 0.09, 0.09), roughness=0.32)
    white_mat = make_material("DIN_Weiss", (0.96, 0.96, 0.96), roughness=0.32)
    black_mat = make_material("DIN_Schwarz", (0.08, 0.08, 0.10), roughness=0.40)

    add_box("Schild_Rahmen_Rot", (0.0, 0.0, 0.002), (0.115, 0.068, 0.004), red_mat, bevel=0.001)
    add_box("Schild_Feld_Weiss", (0.0, 0.0, 0.0042), (0.101, 0.054, 0.0015), white_mat)
    # Verbots-Balken-Symbol
    add_box("Verbot_Balken", (-0.032, 0.0, 0.0052), (0.024, 0.004, 0.0012), red_mat, rotation=(0, 0, math.radians(-45)))
    add_box("Text_Zeile1", (0.012, 0.010, 0.0052), (0.052, 0.007, 0.001), black_mat)
    add_box("Text_Zeile2", (0.012, -0.008, 0.0052), (0.046, 0.005, 0.001), red_mat)

    export_fbx_and_blend("Warnschild_NichtSchalten")


def main():
    build_mini_verteilung()
    build_abzweigdose()
    build_wago_221_413()
    build_schuko_steckdose()
    build_schalter_einsatz()
    build_wand_deckenleuchte()
    build_duspol()
    build_abisolierzange()
    build_warnschild()
    print("[BlenderGen] Alle 9 Phase-3-DIN-Bauteile & Werkzeuge erfolgreich generiert!")


if __name__ == "__main__":
    main()
