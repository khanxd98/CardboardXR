"""
Erzeugt alle nahtlos kachelbaren URP-PBR-Texturen (Specs.md §3.1 & §3.2) mit Blenders integriertem NumPy:
- Rohbau_Putz_Albedo.png, Rohbau_Putz_Normal.png, Rohbau_Putz_MaskMap.png (1024x1024)
- Estrich_Beton_Albedo.png, Estrich_Beton_Normal.png (1024x1024)
- PE_GreenYellow_Spiral.png (512x512, IEC 60445 Grün-Gelb-Spiralstreifen)
- Cable_PVC_Normal.png (512x512, geriffelte PVC-Mikrostruktur)
- Contact_AO_Shadow.png (256x256, weicher Kontakt-Schatten für Wand-Dosen)

Ausführung über Blender 5.3 (bringt NumPy direkt mit):
  blender --background --python generate_pbr_textures.py
"""
import os
import bpy
import numpy as np

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
TEX_DIR = os.path.normpath(os.path.join(SCRIPT_DIR, "..", "Textures"))
os.makedirs(TEX_DIR, exist_ok=True)


def save_rgba_png(name, rgba_float):
    """Speichert ein (H, W, 4) float32 Array [0..1] als PNG über bpy.data.images."""
    h, w, _ = rgba_float.shape
    img = bpy.data.images.new(name=name, width=w, height=h, alpha=True, float_buffer=False)
    flat = np.clip(rgba_float, 0.0, 1.0).astype(np.float32).ravel()
    img.pixels.foreach_set(flat)
    out_path = os.path.join(TEX_DIR, f"{name}.png")
    img.filepath_raw = out_path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"[PBRTex] Saved {name}.png ({w}x{h}) -> {out_path}")


def tileable_fbm(size, octaves=(4, 8, 16, 32, 64, 128), weights=(0.35, 0.25, 0.18, 0.12, 0.06, 0.04), seed=42):
    """Erzeugt nahtlos kachelbares fraktales Rauschen (Periodische Gitter-Interpolation)."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size), dtype=np.float32)
    coords = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)

    for freq, w in zip(octaves, weights):
        grid = rng.random((freq, freq), dtype=np.float32)
        u = coords * freq
        i0 = np.floor(u).astype(np.int32) % freq
        i1 = (i0 + 1) % freq
        f = u - np.floor(u)
        # Smoothstep
        s = f * f * (3.0 - 2.0 * f)
        sx = s[None, :]
        sy = s[:, None]

        c00 = grid[i0[:, None], i0[None, :]]
        c10 = grid[i0[:, None], i1[None, :]]
        c01 = grid[i1[:, None], i0[None, :]]
        c11 = grid[i1[:, None], i1[None, :]]

        nx0 = c00 * (1.0 - sx) + c10 * sx
        nx1 = c01 * (1.0 - sx) + c11 * sx
        acc += (nx0 * (1.0 - sy) + nx1 * sy) * w

    acc -= acc.min()
    mx = acc.max()
    if mx > 1e-6:
        acc /= mx
    return acc


def height_to_normal(height, strength=3.0):
    """Konvertiert eine kachelbare Heightmap in eine Unity-kompatible OpenGL (+Y) Tangent-Space Normal Map."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height, dtype=np.float32)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len

    rgba = np.ones((height.shape[0], height.shape[1], 4), dtype=np.float32)
    rgba[..., 0] = nx * 0.5 + 0.5
    rgba[..., 1] = ny * 0.5 + 0.5
    rgba[..., 2] = nz * 0.5 + 0.5
    return rgba


def build_rohbau_plaster():
    size = 1024
    base = tileable_fbm(size, octaves=(4, 8, 16, 48, 128), weights=(0.30, 0.25, 0.20, 0.15, 0.10), seed=101)
    fine = tileable_fbm(size, octaves=(64, 128, 256), weights=(0.45, 0.35, 0.20), seed=202)
    height = 0.65 * base + 0.35 * fine

    # Dezente Kellen-Struktur + mineralischer Kalkzementputz (warmes Hellgrau/Beige)
    albedo = np.ones((size, size, 4), dtype=np.float32)
    albedo[..., 0] = 0.78 + (base - 0.5) * 0.08 + (fine - 0.5) * 0.05
    albedo[..., 1] = 0.75 + (base - 0.5) * 0.075 + (fine - 0.5) * 0.045
    albedo[..., 2] = 0.69 + (base - 0.5) * 0.07 + (fine - 0.5) * 0.04
    save_rgba_png("Rohbau_Putz_Albedo", albedo)

    normal = height_to_normal(height, strength=3.8)
    save_rgba_png("Rohbau_Putz_Normal", normal)

    # Gepackte URP MaskMap: R=Metallic(0), G=AO, B=Detail, A=Smoothness(0.12..0.22)
    mask = np.zeros((size, size, 4), dtype=np.float32)
    mask[..., 0] = 0.0
    mask[..., 1] = 0.72 + 0.28 * height
    mask[..., 2] = fine
    mask[..., 3] = 0.12 + 0.10 * (1.0 - fine)
    save_rgba_png("Rohbau_Putz_MaskMap", mask)


def build_estrich_concrete():
    size = 1024
    macro = tileable_fbm(size, octaves=(4, 12, 32, 96, 256), weights=(0.35, 0.25, 0.20, 0.12, 0.08), seed=303)
    grit = tileable_fbm(size, octaves=(96, 256), weights=(0.55, 0.45), seed=404)
    height = 0.7 * macro + 0.3 * grit

    albedo = np.ones((size, size, 4), dtype=np.float32)
    albedo[..., 0] = 0.36 + (macro - 0.5) * 0.10 + (grit - 0.5) * 0.05
    albedo[..., 1] = 0.37 + (macro - 0.5) * 0.10 + (grit - 0.5) * 0.05
    albedo[..., 2] = 0.39 + (macro - 0.5) * 0.09 + (grit - 0.5) * 0.05
    save_rgba_png("Estrich_Beton_Albedo", albedo)

    normal = height_to_normal(height, strength=4.2)
    save_rgba_png("Estrich_Beton_Normal", normal)


def build_pe_spiral():
    """IEC 60445 Schutzleiter: Gestochen scharfer Grün-Gelb-Spiralstreifen (50/50)."""
    size = 512
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[:, None]
    # 2 Spiralwindungen pro UV-Kachel -> schräger 50/50 Übergang mit weicher Anti-Aliasing-Kante
    phase = np.sin(2.0 * np.pi * (u * 2.0 + v * 2.0))
    blend = np.clip((phase * 14.0) * 0.5 + 0.5, 0.0, 1.0)

    green = np.array([0.05, 0.58, 0.14], dtype=np.float32)
    yellow = np.array([0.96, 0.86, 0.04], dtype=np.float32)

    rgba = np.ones((size, size, 4), dtype=np.float32)
    for c in range(3):
        rgba[..., c] = green[c] * (1.0 - blend) + yellow[c] * blend
    save_rgba_png("PE_GreenYellow_Spiral", rgba)


def build_cable_pvc_normal():
    """Feine extrudierte Längs- & Mikro-Riffelung für realistischen Kunststoffglanz auf NYM-J & Adern."""
    size = 512
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    fine = tileable_fbm(size, octaves=(32, 64, 128), weights=(0.4, 0.35, 0.25), seed=505)
    grooves = 0.5 + 0.5 * np.sin(2.0 * np.pi * u * 24.0)
    height = 0.35 * grooves + 0.65 * fine
    normal = height_to_normal(height, strength=2.2)
    save_rgba_png("Cable_PVC_Normal", normal)


def build_contact_ao_shadow():
    """Weicher Kontakt-Schatten (Rounded-Box Ambient Occlusion) für Wand-Dosen & Schalter."""
    size = 256
    coords = np.linspace(-1.0, 1.0, size, dtype=np.float32)
    xx, yy = np.meshgrid(coords, coords)
    # Abgerundetes Quadrat-Distanzfeld
    bx, by = 0.52, 0.52
    qx = np.maximum(np.abs(xx) - bx, 0.0)
    qy = np.maximum(np.abs(yy) - by, 0.0)
    dist = np.sqrt(qx * qx + qy * qy)
    alpha = np.clip(1.0 - dist / 0.44, 0.0, 1.0)
    alpha = (alpha * alpha) * 0.58

    rgba = np.zeros((size, size, 4), dtype=np.float32)
    rgba[..., 0] = 0.03
    rgba[..., 1] = 0.03
    rgba[..., 2] = 0.04
    rgba[..., 3] = alpha
    save_rgba_png("Contact_AO_Shadow", rgba)


def build_rohbau_brickwork():
    """Nahtlos kachelbares deutsches Rohbau-Ziegelmauerwerk (Poroton/Tonziegel + graue Mörtelfugen, 1024x1024)."""
    size = 1024
    rows = 12
    cols = 4
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[:, None]

    row_idx = np.floor(v * rows).astype(np.int32)
    row_frac = (v * rows) - row_idx
    # Halbverband-Versatz in jeder zweiten Reihe
    stagger = (row_idx % 2) * 0.5
    u_shifted = (u * cols + stagger) % cols
    col_idx = np.floor(u_shifted).astype(np.int32)
    col_frac = u_shifted - col_idx

    # Fugenbreite (Mörtel leicht vertieft)
    h_mortar = 0.105
    v_mortar = 0.042
    # Leichte organische Unregelmäßigkeit an Ziegelkanten
    edge_noise = (tileable_fbm(size, octaves=(16, 32, 64), weights=(0.5, 0.3, 0.2), seed=611) - 0.5) * 0.018
    in_brick_y = np.clip((np.minimum(row_frac, 1.0 - row_frac) - h_mortar * 0.5 + edge_noise) / 0.025, 0.0, 1.0)
    in_brick_x = np.clip((np.minimum(col_frac, 1.0 - col_frac) - v_mortar * 0.5 + edge_noise * 0.6) / 0.015, 0.0, 1.0)
    brick_mask = in_brick_x * in_brick_y

    # Pro-Ziegel-Farbvariation (authentische gebrannte Terrakotta-Töne)
    rng = np.random.default_rng(707)
    brick_tint = rng.uniform(-0.07, 0.07, size=(rows, cols)).astype(np.float32)
    brick_warm = rng.uniform(-0.04, 0.05, size=(rows, cols)).astype(np.float32)
    per_brick_t = brick_tint[row_idx % rows, col_idx % cols]
    per_brick_w = brick_warm[row_idx % rows, col_idx % cols]

    surface_macro = tileable_fbm(size, octaves=(8, 24, 64, 128), weights=(0.35, 0.30, 0.20, 0.15), seed=712)
    grit = tileable_fbm(size, octaves=(64, 128, 256), weights=(0.45, 0.35, 0.20), seed=713)

    # Terrakotta-Ziegel vs. mineralischer grauer Kalkzementmörtel
    brick_r = 0.62 + per_brick_t + per_brick_w + (surface_macro - 0.5) * 0.10 + (grit - 0.5) * 0.04
    brick_g = 0.30 + per_brick_t * 0.65 + (surface_macro - 0.5) * 0.06 + (grit - 0.5) * 0.03
    brick_b = 0.22 + per_brick_t * 0.45 + (surface_macro - 0.5) * 0.05 + (grit - 0.5) * 0.03

    mortar_val = 0.56 + (surface_macro - 0.5) * 0.08 + (grit - 0.5) * 0.07
    albedo = np.ones((size, size, 4), dtype=np.float32)
    albedo[..., 0] = mortar_val * (1.0 - brick_mask) + brick_r * brick_mask
    albedo[..., 1] = (mortar_val * 0.98) * (1.0 - brick_mask) + brick_g * brick_mask
    albedo[..., 2] = (mortar_val * 0.94) * (1.0 - brick_mask) + brick_b * brick_mask
    save_rgba_png("Rohbau_Ziegel_Albedo", albedo)

    height = brick_mask * (0.72 + 0.18 * surface_macro + 0.10 * grit) + (1.0 - brick_mask) * (0.22 + 0.15 * grit)
    normal = height_to_normal(height, strength=5.5)
    save_rgba_png("Rohbau_Ziegel_Normal", normal)

    # URP MaskMap: R=Metallic(0), G=AO (Fugen abgedunkelt), B=Detail, A=Smoothness (sehr matt 0.08..0.18)
    mask = np.zeros((size, size, 4), dtype=np.float32)
    mask[..., 0] = 0.0
    mask[..., 1] = 0.48 + 0.52 * brick_mask * (0.85 + 0.15 * surface_macro)
    mask[..., 2] = grit
    mask[..., 3] = 0.08 + 0.10 * brick_mask * (1.0 - grit * 0.5)
    save_rgba_png("Rohbau_Ziegel_MaskMap", mask)


def build_workbench_wood():
    """Warme Fichten-/Buchenholz-Maserung für Rohbau-Werkbank & Türzarge (512x512)."""
    size = 512
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[:, None]
    warp = tileable_fbm(size, octaves=(4, 8, 16, 32), weights=(0.4, 0.3, 0.2, 0.1), seed=808)
    fine = tileable_fbm(size, octaves=(32, 64, 128), weights=(0.45, 0.35, 0.20), seed=809)

    rings = 0.5 + 0.5 * np.sin(2.0 * np.pi * (v * 14.0 + warp * 2.4 + np.sin(2.0 * np.pi * u) * 0.25))
    grain = 0.65 * rings + 0.35 * fine

    albedo = np.ones((size, size, 4), dtype=np.float32)
    albedo[..., 0] = 0.56 + (grain - 0.5) * 0.16
    albedo[..., 1] = 0.40 + (grain - 0.5) * 0.13
    albedo[..., 2] = 0.25 + (grain - 0.5) * 0.09
    save_rgba_png("Holz_Werkbank_Albedo", albedo)

    normal = height_to_normal(grain, strength=2.4)
    save_rgba_png("Holz_Werkbank_Normal", normal)


def main():
    build_rohbau_plaster()
    build_estrich_concrete()
    build_rohbau_brickwork()
    build_workbench_wood()
    build_pe_spiral()
    build_cable_pvc_normal()
    build_contact_ao_shadow()
    print("[PBRTex] Alle URP-PBR-Texturen erfolgreich generiert!")


if __name__ == "__main__":
    main()
