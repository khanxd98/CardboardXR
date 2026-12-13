"""
Lädt echte CC0-Fotogrammetrie-PBR-Texturen (Poly Haven & ambientCG) in Tools/AssetPipeline/CC0_Cache/
und packt die Raum- und Basis-Materialien direkt im Unity-6-URP-Format (Albedo, OpenGL Normal,
MetallicGloss RGBA [R=Metallic, A=Smoothness], AO) nach Assets/_Project/Demos/Hausinstallation/Art/Textures/.

Ausführung (nutzt Blenders integriertes Python + NumPy + bpy.data.images):
  blender --background --python Tools/AssetPipeline/fetch_cc0_pbr_textures.py
"""
import io
import json
import os
import urllib.request
import zipfile
import bpy
import numpy as np

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CACHE_DIR = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "CC0_Cache")
UNITY_TEX_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Demos", "Hausinstallation", "Art", "Textures")
os.makedirs(CACHE_DIR, exist_ok=True)
os.makedirs(UNITY_TEX_DIR, exist_ok=True)

HEADERS = {"User-Agent": "HausinstallationVR-AssetPipeline/1.0"}

POLYHAVEN_ASSETS = {
    "plaster": "plaster_grey_04",
    "brick": "red_brick",
    "concrete_floor": "concrete_floor_02",
    "concrete_ceiling": "brushed_concrete",
    "wood_beech": "ash_veneer",
    "wood_oak": "oak_veneer_01",
}

AMBIENTCG_ASSETS = {
    "steel_brushed": "Metal049A",
    "steel_galvanized": "Metal055A",
    "copper": "Metal035",
    "brass": "Metal047B",
    "rubber": "Rubber004",
    "plastic": "Plastic013A",
}


def http_get_bytes(url):
    req = urllib.request.Request(url, headers=HEADERS)
    with urllib.request.urlopen(req, timeout=30) as resp:
        return resp.read()


def http_get_json(url):
    return json.loads(http_get_bytes(url).decode("utf-8"))


def download_polyhaven(key, asset_id):
    out_dir = os.path.join(CACHE_DIR, key)
    os.makedirs(out_dir, exist_ok=True)
    meta = http_get_json(f"https://api.polyhaven.com/files/{asset_id}")

    wanted = {
        "color": ("Diffuse", ("png", "jpg")),
        "normal_gl": ("nor_gl", ("png", "jpg")),
        "roughness": ("Rough", ("png", "jpg")),
        "ao": ("AO", ("png", "jpg")),
        "metalness": ("Metal", ("png", "jpg")),
    }
    saved = {}
    for canonical, (ph_key, exts) in wanted.items():
        if ph_key not in meta or "1k" not in meta[ph_key]:
            continue
        res_block = meta[ph_key]["1k"]
        chosen_ext = None
        for ext in exts:
            if ext in res_block and "url" in res_block[ext]:
                chosen_ext = ext
                break
        if not chosen_ext:
            continue
        out_path = os.path.join(out_dir, f"{canonical}.{chosen_ext}")
        if not os.path.exists(out_path) or os.path.getsize(out_path) < 1024:
            print(f"[CC0] Downloading PolyHaven {asset_id} ({ph_key} 1k.{chosen_ext})...")
            data = http_get_bytes(res_block[chosen_ext]["url"])
            with open(out_path, "wb") as f:
                f.write(data)
        saved[canonical] = out_path
    return {
        "source": "Poly Haven",
        "asset_id": asset_id,
        "license": "CC0 1.0 Public Domain",
        "url": f"https://polyhaven.com/a/{asset_id}",
        "files": saved,
    }


def download_ambientcg(key, asset_id):
    out_dir = os.path.join(CACHE_DIR, key)
    os.makedirs(out_dir, exist_ok=True)
    marker = os.path.join(out_dir, "_extracted.ok")

    if not os.path.exists(marker):
        # 1K-JPG ist kompakt und für PBR-Scans gestochen scharf; bei Bedarf 1K-PNG
        zip_url = f"https://ambientcg.com/get?file={asset_id}_1K-JPG.zip"
        print(f"[CC0] Downloading ambientCG {asset_id} (1K-JPG.zip)...")
        raw_zip = http_get_bytes(zip_url)
        with zipfile.ZipFile(io.BytesIO(raw_zip)) as zf:
            for member in zf.namelist():
                lower = member.lower()
                target_name = None
                if "_color." in lower:
                    target_name = "color" + os.path.splitext(member)[1].lower()
                elif "_normalgl." in lower:
                    target_name = "normal_gl" + os.path.splitext(member)[1].lower()
                elif "_roughness." in lower:
                    target_name = "roughness" + os.path.splitext(member)[1].lower()
                elif "_metalness." in lower:
                    target_name = "metalness" + os.path.splitext(member)[1].lower()
                elif "_ambientocclusion." in lower:
                    target_name = "ao" + os.path.splitext(member)[1].lower()
                if target_name:
                    with open(os.path.join(out_dir, target_name), "wb") as f:
                        f.write(zf.read(member))
        with open(marker, "w", encoding="utf-8") as f:
            f.write(asset_id)

    saved = {}
    for canonical in ("color", "normal_gl", "roughness", "metalness", "ao"):
        for ext in (".png", ".jpg"):
            p = os.path.join(out_dir, canonical + ext)
            if os.path.exists(p):
                saved[canonical] = p
                break
    return {
        "source": "ambientCG",
        "asset_id": asset_id,
        "license": "CC0 1.0 Public Domain",
        "url": f"https://ambientcg.com/view?id={asset_id}",
        "files": saved,
    }


def load_image_rgba(path, target_size=1024, colorspace="Non-Color"):
    img = bpy.data.images.load(path, check_existing=False)
    # Non-Color garantiert exakten 1:1 Raw-Pixel-Zugriff ohne doppelte sRGB-Gamma-Konvertierung!
    try:
        img.colorspace_settings.name = "Non-Color"
    except Exception:
        pass
    if img.size[0] != target_size or img.size[1] != target_size:
        img.scale(target_size, target_size)
    arr = np.empty(target_size * target_size * 4, dtype=np.float32)
    img.pixels.foreach_get(arr)
    bpy.data.images.remove(img)
    return arr.reshape((target_size, target_size, 4))


def save_unity_png(name, rgba_float, linear=False):
    h, w, _ = rgba_float.shape
    img = bpy.data.images.new(name=name, width=w, height=h, alpha=True, float_buffer=False)
    try:
        img.colorspace_settings.name = "Non-Color"
    except Exception:
        pass
    flat = np.clip(rgba_float, 0.0, 1.0).astype(np.float32).ravel()
    img.pixels.foreach_set(flat)
    out_path = os.path.join(UNITY_TEX_DIR, f"{name}.png")
    img.filepath_raw = out_path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"[URP-Tex] Saved {name}.png ({w}x{h})")


def pack_urp_surface(
    cache_entry,
    prefix,
    size=1024,
    metallic_default=0.0,
    roughness_scale=1.0,
    roughness_bias=0.0,
    albedo_tint=(1.0, 1.0, 1.0),
    albedo_brightness=1.0,
    also_save_maskmap=False,
):
    files = cache_entry["files"]
    if "color" in files:
        col = load_image_rgba(files["color"], size, "sRGB")
        col[..., 0] = np.clip(col[..., 0] * albedo_tint[0] * albedo_brightness, 0.0, 1.0)
        col[..., 1] = np.clip(col[..., 1] * albedo_tint[1] * albedo_brightness, 0.0, 1.0)
        col[..., 2] = np.clip(col[..., 2] * albedo_tint[2] * albedo_brightness, 0.0, 1.0)
        col[..., 3] = 1.0
        save_unity_png(f"{prefix}_Albedo", col, linear=False)

    if "normal_gl" in files:
        nor = load_image_rgba(files["normal_gl"], size, "Non-Color")
        nor[..., 3] = 1.0
        save_unity_png(f"{prefix}_Normal", nor, linear=True)

    if "roughness" in files:
        rough = load_image_rgba(files["roughness"], size, "Non-Color")[..., 0]
    else:
        rough = np.full((size, size), 0.72, dtype=np.float32)
    rough = np.clip(rough * roughness_scale + roughness_bias, 0.04, 0.98)
    smooth = 1.0 - rough

    if "metalness" in files:
        metal = load_image_rgba(files["metalness"], size, "Non-Color")[..., 0]
    else:
        metal = np.full((size, size), metallic_default, dtype=np.float32)

    if "ao" in files:
        ao = load_image_rgba(files["ao"], size, "Non-Color")[..., 0]
    else:
        ao = np.ones((size, size), dtype=np.float32)

    # Unity URP Lit _MetallicGlossMap: R = Metallic, A = Smoothness
    mg = np.zeros((size, size, 4), dtype=np.float32)
    mg[..., 0] = metal
    mg[..., 1] = metal
    mg[..., 2] = metal
    mg[..., 3] = smooth
    save_unity_png(f"{prefix}_MetallicGloss", mg, linear=True)

    # Unity URP Lit _OcclusionMap: G = AO
    ao_rgba = np.ones((size, size, 4), dtype=np.float32)
    ao_rgba[..., 0] = ao
    ao_rgba[..., 1] = ao
    ao_rgba[..., 2] = ao
    save_unity_png(f"{prefix}_AO", ao_rgba, linear=True)

    if also_save_maskmap:
        mask = np.zeros((size, size, 4), dtype=np.float32)
        mask[..., 0] = metal
        mask[..., 1] = ao
        mask[..., 2] = 0.5
        mask[..., 3] = smooth
        save_unity_png(f"{prefix}_MaskMap", mask, linear=True)


def main():
    manifest = {}
    for key, asset_id in POLYHAVEN_ASSETS.items():
        manifest[key] = download_polyhaven(key, asset_id)
    for key, asset_id in AMBIENTCG_ASSETS.items():
        manifest[key] = download_ambientcg(key, asset_id)

    manifest_path = os.path.join(CACHE_DIR, "manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
    print(f"[CC0] Manifest geschrieben: {manifest_path}")

    # Raum- und Basis-PBR-Texturen in Unity URP Lit Format packen
    pack_urp_surface(
        manifest["plaster"],
        "Rohbau_Putz",
        size=1024,
        roughness_scale=1.0,
        roughness_bias=0.06,
        albedo_tint=(1.00, 0.98, 0.94),
        albedo_brightness=1.18,
        also_save_maskmap=True,
    )
    pack_urp_surface(
        manifest["brick"],
        "Rohbau_Ziegel",
        size=1024,
        roughness_scale=1.0,
        roughness_bias=0.04,
        albedo_tint=(1.0, 0.98, 0.96),
        albedo_brightness=1.06,
        also_save_maskmap=True,
    )
    pack_urp_surface(
        manifest["concrete_floor"],
        "Estrich_Beton",
        size=1024,
        roughness_scale=0.95,
        albedo_tint=(0.92, 0.93, 0.95),
        albedo_brightness=0.96,
    )
    pack_urp_surface(
        manifest["concrete_ceiling"],
        "Rohbau_Betondecke",
        size=1024,
        roughness_scale=1.05,
        albedo_tint=(0.96, 0.97, 0.98),
        albedo_brightness=1.06,
    )
    pack_urp_surface(
        manifest["wood_beech"],
        "Holz_Werkbank",
        size=1024,
        roughness_scale=0.90,
        albedo_tint=(1.0, 0.95, 0.88),
        albedo_brightness=1.05,
    )
    pack_urp_surface(
        manifest["copper"],
        "Copper_Brushed",
        size=512,
        metallic_default=0.96,
        roughness_scale=0.75,
    )
    pack_urp_surface(
        manifest["steel_brushed"],
        "Steel_Brushed",
        size=512,
        metallic_default=0.92,
        roughness_scale=0.82,
    )
    print("[CC0] Alle CC0-Texturen geladen und für Unity 6 URP gepackt!")


if __name__ == "__main__":
    main()
