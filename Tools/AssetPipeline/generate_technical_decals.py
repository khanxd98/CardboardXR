r"""
Erzeugt gestochen scharfe, anti-aliased DIN/VDE-Produktaufdrucke & technische Decals
mittels FreeCAD 1.1 PySide6.QtGui (QPainter Vektor-Rendering, keine externen pip-Pakete nötig).

Ausgabe:
  - Tools/AssetPipeline/Decals/*.png (für Blender Cycles PBR-Compositing & Baking)
  - Direkt genutzte Unity-Texturen (NYM_Jacket_Albedo.png, Workbench_ESD_Mat_Albedo.png)
    zusätzlich in Assets/_Project/Demos/Hausinstallation/Art/Textures/.

Ausführung:
  "C:\Users\Mert2\AppData\Local\Programs\FreeCAD 1.1\bin\freecadcmd.exe" Tools/AssetPipeline/generate_technical_decals.py
"""
import math
import os
import sys
from PySide6 import QtCore, QtGui

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DECAL_DIR = os.path.join(REPO_ROOT, "Tools", "AssetPipeline", "Decals")
UNITY_TEX_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Demos", "Hausinstallation", "Art", "Textures")
os.makedirs(DECAL_DIR, exist_ok=True)
os.makedirs(UNITY_TEX_DIR, exist_ok=True)

# QGuiApplication wird für QFont-Rendering benötigt (offscreen ohne GUI-Fenster)
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
_APP = QtGui.QGuiApplication.instance() or QtGui.QGuiApplication(sys.argv)

# Schriftarten explizit registrieren (Qt offscreen scannt sonst keine Windows-System-Fonts!)
_SANS_FAMILY = "Roboto"
_MONO_FAMILY = "Consolas"

def _register_fonts():
    global _SANS_FAMILY, _MONO_FAMILY
    candidates_sans = [
        r"C:\Windows\Fonts\arial.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\segoeuib.ttf",
        os.path.join(REPO_ROOT, "Assets", "_Project", "UI", "Fonts", "Roboto-Regular.ttf"),
        os.path.join(REPO_ROOT, "Assets", "_Project", "UI", "Fonts", "Roboto-Medium.ttf"),
        os.path.join(REPO_ROOT, "Assets", "TextMesh Pro", "Fonts", "LiberationSans.ttf"),
    ]
    candidates_mono = [
        r"C:\Windows\Fonts\consola.ttf",
        r"C:\Windows\Fonts\consolab.ttf",
        r"C:\Windows\Fonts\lucon.ttf",
    ]
    loaded_sans = []
    for fp in candidates_sans:
        if os.path.exists(fp):
            fid = QtGui.QFontDatabase.addApplicationFont(fp)
            if fid >= 0:
                loaded_sans.extend(QtGui.QFontDatabase.applicationFontFamilies(fid))
    loaded_mono = []
    for fp in candidates_mono:
        if os.path.exists(fp):
            fid = QtGui.QFontDatabase.addApplicationFont(fp)
            if fid >= 0:
                loaded_mono.extend(QtGui.QFontDatabase.applicationFontFamilies(fid))
    if loaded_sans:
        _SANS_FAMILY = loaded_sans[0]
    if loaded_mono:
        _MONO_FAMILY = loaded_mono[0]
    elif loaded_sans:
        _MONO_FAMILY = _SANS_FAMILY
    print(f"[Decals] Registrierte Qt-Fonts: Sans='{_SANS_FAMILY}', Mono='{_MONO_FAMILY}'")

_register_fonts()


def new_canvas(w, h, bg_hex="#FFFFFF", alpha=255):
    img = QtGui.QImage(w, h, QtGui.QImage.Format_RGBA8888)
    c = QtGui.QColor(bg_hex)
    c.setAlpha(alpha)
    img.fill(c)
    p = QtGui.QPainter(img)
    p.setRenderHint(QtGui.QPainter.Antialiasing, True)
    p.setRenderHint(QtGui.QPainter.TextAntialiasing, True)
    p.setRenderHint(QtGui.QPainter.SmoothPixmapTransform, True)
    return img, p


def font(size_px, bold=False, family="Arial"):
    fam = _MONO_FAMILY if family.lower() == "consolas" else _SANS_FAMILY
    f = QtGui.QFont(fam)
    f.setPixelSize(int(size_px))
    f.setBold(bold)
    return f


def save_img(img, p, name, also_unity_name=None):
    p.end()
    out_path = os.path.join(DECAL_DIR, f"{name}.png")
    ok = img.save(out_path, "PNG")
    assert ok, f"Konnte {out_path} nicht speichern!"
    print(f"[Decals] Saved {name}.png ({img.width()}x{img.height()})")
    if also_unity_name:
        u_path = os.path.join(UNITY_TEX_DIR, f"{also_unity_name}.png")
        img.save(u_path, "PNG")
        print(f"[Decals] Copied -> {u_path}")


def draw_lightning_triangle(p, cx, cy, size, stroke_color="#181A1E", fill_color="#F2C811"):
    h = size * 0.866
    pts = [
        QtCore.QPointF(cx, cy - h * 0.62),
        QtCore.QPointF(cx - size * 0.54, cy + h * 0.38),
        QtCore.QPointF(cx + size * 0.54, cy + h * 0.38),
    ]
    poly = QtGui.QPolygonF(pts)
    p.setPen(QtGui.QPen(QtGui.QColor(stroke_color), max(2.0, size * 0.08), QtCore.Qt.SolidLine, QtCore.Qt.RoundCap, QtCore.Qt.RoundJoin))
    p.setBrush(QtGui.QColor(fill_color))
    p.drawPolygon(poly)

    # Blitz-Symbol
    bolt = QtGui.QPolygonF([
        QtCore.QPointF(cx + size * 0.03, cy - h * 0.32),
        QtCore.QPointF(cx - size * 0.13, cy + h * 0.04),
        QtCore.QPointF(cx + size * 0.01, cy + h * 0.04),
        QtCore.QPointF(cx - size * 0.06, cy + h * 0.30),
        QtCore.QPointF(cx + size * 0.15, cy - h * 0.05),
        QtCore.QPointF(cx + size * 0.01, cy - h * 0.05),
    ])
    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor(stroke_color))
    p.drawPolygon(bolt)


def build_decal_fi_front():
    w, h = 1024, 1400
    img, p = new_canvas(w, h, "#EFEFF1")

    # Dezenter vertikaler DIN-Gehäuse-Akzent & Schattenkanten
    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor("#E3E5E9"))
    p.drawRect(0, 0, w, 130)
    p.drawRect(0, h - 130, w, 130)

    # Klemmen-Nummerierung oben & unten
    p.setPen(QtGui.QColor("#3A4049"))
    p.setFont(font(46, bold=True))
    p.drawText(QtCore.QRect(60, 26, 260, 75), QtCore.Qt.AlignCenter, "1 / L")
    p.drawText(QtCore.QRect(w - 320, 26, 260, 75), QtCore.Qt.AlignCenter, "N")
    p.drawText(QtCore.QRect(60, h - 104, 260, 75), QtCore.Qt.AlignCenter, "2 / L")
    p.drawText(QtCore.QRect(w - 320, h - 104, 260, 75), QtCore.Qt.AlignCenter, "N")

    # Blauer DIN-Header-Streifen
    p.setBrush(QtGui.QColor("#1A56B0"))
    p.drawRect(44, 155, w - 88, 16)

    # Typbezeichnung (DIN/VDE authentisch, markenneutral)
    p.setPen(QtGui.QColor("#1B2028"))
    p.setFont(font(68, bold=True))
    p.drawText(QtCore.QRect(52, 188, 560, 84), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "FI / RCD")
    p.setFont(font(46, bold=True))
    p.setPen(QtGui.QColor("#1A56B0"))
    p.drawText(QtCore.QRect(52, 268, 520, 58), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "40A · IΔn 0,03A")

    p.setPen(QtGui.QColor("#2C323B"))
    p.setFont(font(36, bold=False))
    p.drawText(QtCore.QRect(52, 330, 520, 48), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "230/400V~  50Hz")
    p.drawText(QtCore.QRect(52, 378, 520, 48), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "Typ A · EN 61008-1")

    # Typ-A-Symbol (Sinus + pulsierender Gleichstrom) im Rahmen
    p.setPen(QtGui.QPen(QtGui.QColor("#22262E"), 5))
    p.setBrush(QtCore.Qt.NoBrush)
    p.drawRect(58, 444, 155, 76)
    p.drawRect(228, 444, 170, 76)
    p.setFont(font(36, bold=True))
    p.drawText(QtCore.QRect(228, 444, 170, 76), QtCore.Qt.AlignCenter, "10000")
    # Sinuswelle im linken Kasten
    path = QtGui.QPainterPath()
    for i in range(40):
        t = i / 39.0
        sx = 78 + t * 115
        sy = 472 - math.sin(t * 2 * math.pi) * 14
        if i == 0:
            path.moveTo(sx, sy)
        else:
            path.lineTo(sx, sy)
    p.drawPath(path)
    # Pulsierender Halbwellen-Bogen darunter
    p.drawArc(86, 486, 48, 28, 0, 180 * 16)
    p.drawArc(134, 486, 48, 28, 0, 180 * 16)

    # Rechtes Schaltbild (Summenstromwandler + Prüftaste T)
    sx0, sy0 = 665, 200
    p.setPen(QtGui.QPen(QtGui.QColor("#252B34"), 5))
    # 2 vertikale Leiterbahnen
    p.drawLine(sx0, sy0, sx0, sy0 + 290)
    p.drawLine(sx0 + 130, sy0, sx0 + 130, sy0 + 290)
    # Toroid-Ring
    p.drawEllipse(sx0 - 30, sy0 + 170, 190, 56)
    # Prüftasten-Zweig mit Widerstand
    p.drawLine(sx0, sy0 + 60, sx0 + 230, sy0 + 60)
    p.drawLine(sx0 + 230, sy0 + 60, sx0 + 230, sy0 + 135)
    p.drawRect(sx0 + 212, sy0 + 135, 36, 65)
    p.drawLine(sx0 + 230, sy0 + 200, sx0 + 230, sy0 + 255)
    p.drawLine(sx0 + 230, sy0 + 255, sx0 + 130, sy0 + 255)
    p.setFont(font(34, bold=True))
    p.drawText(QtCore.QRect(sx0 + 252, sy0 + 70, 60, 50), QtCore.Qt.AlignLeft, "T")

    # Prüftasten-Hinweis & Kipphebel-Zone (Mitte)
    p.setPen(QtGui.QColor("#1A56B0"))
    p.setFont(font(32, bold=True))
    p.drawText(QtCore.QRect(52, 548, 430, 48), QtCore.Qt.AlignLeft, "T  Halbjährlich prüfen!")

    # Kipphebel-Aussparung-Umrandung + ON/OFF
    p.setPen(QtGui.QPen(QtGui.QColor("#B8BDC6"), 4))
    p.setBrush(QtGui.QColor("#DDE0E6"))
    p.drawRoundedRect(130, 650, w - 260, 260, 18, 18)

    p.setPen(QtGui.QColor("#B81818"))
    p.setFont(font(44, bold=True))
    p.drawText(QtCore.QRect(140, 594, 220, 50), QtCore.Qt.AlignLeft, "I - ON")
    p.setPen(QtGui.QColor("#147A32"))
    p.drawText(QtCore.QRect(140, 922, 240, 50), QtCore.Qt.AlignLeft, "O - OFF")

    # Unterer Beschriftungsstreifen (Stromkreis-Etikett + VDE/CE)
    p.setPen(QtGui.QPen(QtGui.QColor("#8E95A0"), 3))
    p.setBrush(QtGui.QColor("#FFFFFF"))
    p.drawRoundedRect(64, 1015, w - 128, 130, 10, 10)
    p.setPen(QtGui.QColor("#1D222B"))
    p.setFont(font(40, bold=True))
    p.drawText(QtCore.QRect(80, 1025, w - 160, 55), QtCore.Qt.AlignCenter, "HAUPT-FI · 30 mA")
    p.setFont(font(30, bold=False))
    p.setPen(QtGui.QColor("#4C5460"))
    p.drawText(QtCore.QRect(80, 1084, w - 160, 48), QtCore.Qt.AlignCenter, "Wohnraum / Steckdosen & Licht")

    p.setPen(QtGui.QColor("#525A66"))
    p.setFont(font(32, bold=True))
    p.drawText(QtCore.QRect(64, 1175, 420, 50), QtCore.Qt.AlignLeft, "VDE  ·  CE")
    p.setFont(font(28, bold=False))
    p.drawText(QtCore.QRect(w - 480, 1175, 416, 50), QtCore.Qt.AlignRight, "DIN VDE 0664")

    save_img(img, p, "Decal_MiniVerteilung_FI")


def build_decal_ls_front():
    w, h = 580, 1400
    img, p = new_canvas(w, h, "#F1F1F3")

    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor("#E3E5E9"))
    p.drawRect(0, 0, w, 130)
    p.drawRect(0, h - 130, w, 130)

    p.setPen(QtGui.QColor("#3A4049"))
    p.setFont(font(48, bold=True))
    p.drawText(QtCore.QRect(0, 26, w, 75), QtCore.Qt.AlignCenter, "1")
    p.drawText(QtCore.QRect(0, h - 104, w, 75), QtCore.Qt.AlignCenter, "2")

    # Anthrazit-Akzentstreifen
    p.setBrush(QtGui.QColor("#232730"))
    p.drawRect(36, 155, w - 72, 16)

    p.setPen(QtGui.QColor("#161A20"))
    p.setFont(font(92, bold=True))
    p.drawText(QtCore.QRect(42, 186, w - 84, 105), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "B16")

    p.setFont(font(38, bold=False))
    p.setPen(QtGui.QColor("#323842"))
    p.drawText(QtCore.QRect(44, 294, w - 88, 52), QtCore.Qt.AlignLeft, "230/400V~")
    p.drawText(QtCore.QRect(44, 344, w - 88, 48), QtCore.Qt.AlignLeft, "50/60 Hz")

    # 6000 / [3] Schaltvermögens-Rahmen (klassisch deutsch)
    p.setPen(QtGui.QPen(QtGui.QColor("#1F242D"), 5))
    p.setBrush(QtCore.Qt.NoBrush)
    p.drawRect(44, 412, 170, 66)
    p.setFont(font(42, bold=True))
    p.drawText(QtCore.QRect(44, 412, 170, 66), QtCore.Qt.AlignCenter, "6000")
    p.drawRect(44, 486, 68, 56)
    p.setFont(font(38, bold=True))
    p.drawText(QtCore.QRect(44, 486, 68, 56), QtCore.Qt.AlignCenter, "3")

    # LS-Schaltbild rechts (Thermisch + Magnetisch)
    sx, sy = 365, 225
    p.setPen(QtGui.QPen(QtGui.QColor("#252B34"), 5))
    p.drawLine(sx, sy, sx, sy + 70)
    p.drawLine(sx, sy + 70, sx - 26, sy + 135)
    p.drawLine(sx, sy + 140, sx, sy + 300)
    # Bimetall-Auslöser-Symbol
    p.drawRect(sx + 48, sy + 115, 26, 56)
    # Magnet-Auslöser-Symbol
    p.drawArc(sx + 48, sy + 195, 28, 42, -90 * 16, 180 * 16)
    p.setFont(font(26, bold=True))
    p.drawText(QtCore.QRect(sx - 50, sy - 10, 40, 35), QtCore.Qt.AlignRight, "1")
    p.drawText(QtCore.QRect(sx - 50, sy + 275, 40, 35), QtCore.Qt.AlignRight, "2")

    # Kipphebel-Bereich
    p.setPen(QtGui.QPen(QtGui.QColor("#B8BDC6"), 4))
    p.setBrush(QtGui.QColor("#DDE0E6"))
    p.drawRoundedRect(88, 650, w - 176, 260, 18, 18)

    p.setPen(QtGui.QColor("#B81818"))
    p.setFont(font(42, bold=True))
    p.drawText(QtCore.QRect(88, 592, 220, 50), QtCore.Qt.AlignLeft, "I - ON")
    p.setPen(QtGui.QColor("#147A32"))
    p.drawText(QtCore.QRect(88, 922, 240, 50), QtCore.Qt.AlignLeft, "O - OFF")

    # Etikett unten
    p.setPen(QtGui.QPen(QtGui.QColor("#8E95A0"), 3))
    p.setBrush(QtGui.QColor("#FFFFFF"))
    p.drawRoundedRect(46, 1015, w - 92, 130, 10, 10)
    p.setPen(QtGui.QColor("#1D222B"))
    p.setFont(font(42, bold=True))
    p.drawText(QtCore.QRect(52, 1026, w - 104, 54), QtCore.Qt.AlignCenter, "LS B16")
    p.setFont(font(28, bold=False))
    p.setPen(QtGui.QColor("#4C5460"))
    p.drawText(QtCore.QRect(52, 1084, w - 104, 46), QtCore.Qt.AlignCenter, "Kreis 1 · 16 A")

    p.setPen(QtGui.QColor("#525A66"))
    p.setFont(font(32, bold=True))
    p.drawText(QtCore.QRect(46, 1178, w - 92, 46), QtCore.Qt.AlignCenter, "VDE  ·  IEC 60898")

    save_img(img, p, "Decal_MiniVerteilung_LS")


def build_decal_duspol_faceplate():
    w, h = 1024, 2048
    img, p = new_canvas(w, h, "#1E2228")

    # Ikonisches gelbes Signalfeld (Benning-Duspol-Stil) mit schwarzem Innenrahmen
    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor("#EAB608"))
    p.drawRoundedRect(38, 42, w - 76, h - 84, 54, 54)

    p.setBrush(QtGui.QColor("#191C22"))
    p.drawRoundedRect(82, 210, w - 164, h - 410, 34, 34)

    # Kopfzeile auf gelbem Grund
    p.setPen(QtGui.QColor("#15171B"))
    p.setFont(font(62, bold=True))
    p.drawText(QtCore.QRect(80, 74, w - 160, 72), QtCore.Qt.AlignCenter, "SPANNUNGSPRÜFER")
    p.setFont(font(36, bold=True))
    p.drawText(QtCore.QRect(80, 144, w - 160, 48), QtCore.Qt.AlignCenter, "2-POLIG · DIGITAL / LED · TRUE RMS")

    # Oberes LCD-Display-Fenster (dunkles hinterleuchtetes Segmentglas)
    p.setPen(QtGui.QPen(QtGui.QColor("#48505C"), 6))
    p.setBrush(QtGui.QColor("#1B2D24"))
    p.drawRoundedRect(145, 270, w - 290, 290, 22, 22)
    p.setPen(QtGui.QColor("#3E6E58"))
    p.setFont(font(34, bold=True))
    p.drawText(QtCore.QRect(175, 290, 220, 46), QtCore.Qt.AlignLeft, "AC / DC")
    p.drawText(QtCore.QRect(w - 395, 290, 220, 46), QtCore.Qt.AlignRight, "50 Hz")
    p.setPen(QtGui.QColor("#5EE49B"))
    p.setFont(font(120, bold=True, family="Consolas"))
    p.drawText(QtCore.QRect(175, 345, w - 350, 175), QtCore.Qt.AlignCenter, "0.0 V")

    # Blitz-Gefahrensymbol + Drehfeld / Polarität Zeile
    draw_lightning_triangle(p, 235, 650, 118)
    p.setPen(QtGui.QColor("#EAB608"))
    p.setFont(font(44, bold=True))
    p.drawText(QtCore.QRect(330, 608, 220, 75), QtCore.Qt.AlignCenter, "L / R")
    p.setPen(QtGui.QColor("#E0E4EA"))
    p.drawText(QtCore.QRect(560, 608, 160, 75), QtCore.Qt.AlignCenter, "+ / -")
    p.setPen(QtGui.QColor("#E84032"))
    p.drawText(QtCore.QRect(720, 608, 170, 75), QtCore.Qt.AlignCenter, "Ph ~")

    # 8-stufige LED-Spannungsskala (1000V .. 12V + Ω Durchgang)
    levels = [
        ("1000 V", "#D92620", True),
        ("690 V",  "#D92620", True),
        ("400 V",  "#D92620", True),
        ("230 V",  "#E62E25", True),
        ("120 V",  "#E63E25", True),
        ("50 V",   "#F08A1A", True),
        ("24 V",   "#38B858", False),
        ("12 V",   "#38B858", False),
        ("Ω  )))", "#EAB608", False),
    ]
    start_y = 755
    step_y = 104
    for idx, (lbl, col_hex, danger) in enumerate(levels):
        y = start_y + idx * step_y
        # LED-Schlitz links/Mitte
        p.setPen(QtGui.QPen(QtGui.QColor("#3E4552"), 4))
        p.setBrush(QtGui.QColor("#282D36"))
        p.drawRoundedRect(160, y, 270, 56, 12, 12)
        # Farbiger Akzent-Balken neben der LED
        p.setPen(QtCore.Qt.NoPen)
        p.setBrush(QtGui.QColor(col_hex))
        p.drawRoundedRect(460, y + 6, 26, 44, 6, 6)
        # Spannungswert gestochen scharf
        p.setPen(QtGui.QColor("#FFFFFF" if not danger else "#FFD8D0"))
        p.setFont(font(52 if lbl == "230 V" else 44, bold=True))
        p.drawText(QtCore.QRect(512, y - 4, 340, 64), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, lbl)

    # Fußzeile mit DIN-Normen auf gelbem Band
    p.setPen(QtGui.QColor("#14171B"))
    p.setFont(font(38, bold=True))
    p.drawText(QtCore.QRect(80, h - 180, w - 160, 52), QtCore.Qt.AlignCenter, "CAT IV 600V · CAT III 1000V")
    p.setFont(font(32, bold=False))
    p.drawText(QtCore.QRect(80, h - 126, w - 160, 44), QtCore.Qt.AlignCenter, "DIN EN 61243-3 · IP65 · VDE geprüft")

    save_img(img, p, "Decal_Duspol_Faceplate")


def build_decal_abisolierzange():
    # 1. VDE 1000V Griff-Bedruckung (Rot/Gelb 2K-VDE-Zange)
    w, h = 1024, 1024
    img, p = new_canvas(w, h, "#C61D1D")

    # Feines Rändelmuster im Hintergrund
    p.setPen(QtGui.QPen(QtGui.QColor(150, 18, 18, 95), 3))
    for i in range(-h, w + h, 26):
        p.drawLine(i, 0, i + h, h)
        p.drawLine(i, h, i + h, 0)

    # Gelber VDE-Streifen & Normaufdruck
    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor("#F0C20C"))
    p.drawRect(0, 340, w, 340)

    p.setPen(QtGui.QColor("#16181C"))
    p.setFont(font(74, bold=True))
    p.drawText(QtCore.QRect(40, 366, w - 80, 90), QtCore.Qt.AlignCenter, "VDE 1000 V")
    p.setFont(font(46, bold=True))
    p.drawText(QtCore.QRect(40, 466, w - 80, 62), QtCore.Qt.AlignCenter, "IEC 60900 · GS · 0,2 – 6,0 mm²")
    p.setFont(font(38, bold=False))
    p.drawText(QtCore.QRect(40, 536, w - 80, 56), QtCore.Qt.AlignCenter, "AUTOMATIK-ABISOLIERZANGE · AWG 24–10")

    # Doppel-Dreieck 1000V Symbol
    draw_lightning_triangle(p, 140, 430, 80, stroke_color="#16181C", fill_color="#FFFFFF")
    save_img(img, p, "Decal_Abisolierzange_Grip")

    # 2. Oranger 11-mm-Längenanschlag mit gestochen scharfer Millimeterskala
    rw, rh = 1024, 512
    img2, p2 = new_canvas(rw, rh, "#EC580C")
    p2.setPen(QtGui.QPen(QtGui.QColor("#FFFFFF"), 6))
    for mm in range(4, 21):
        x = int(70 + (mm - 4) * (rw - 140) / 16.0)
        is_major = mm in (5, 8, 11, 15, 18)
        tick_h = 120 if is_major else 65
        p2.drawLine(x, 40, x, 40 + tick_h)
        if is_major:
            p2.setFont(font(52 if mm == 11 else 40, bold=True))
            p2.drawText(QtCore.QRect(x - 45, 175, 90, 65), QtCore.Qt.AlignCenter, str(mm))
            if mm == 11:
                # Gelbes Soll-Dreieck für 11 mm WAGO 221
                p2.setBrush(QtGui.QColor("#FFE633"))
                p2.setPen(QtCore.Qt.NoPen)
                tri = QtGui.QPolygonF([
                    QtCore.QPointF(x, 260),
                    QtCore.QPointF(x - 28, 315),
                    QtCore.QPointF(x + 28, 315),
                ])
                p2.drawPolygon(tri)
                p2.setPen(QtGui.QPen(QtGui.QColor("#FFFFFF"), 6))

    p2.setPen(QtGui.QColor("#1A1C20"))
    p2.setFont(font(44, bold=True))
    p2.drawText(QtCore.QRect(60, 355, rw - 120, 95), QtCore.Qt.AlignCenter, "ABISOLIERLÄNGE [mm]  ·  WAGO SOLL: 11 mm")
    save_img(img2, p2, "Decal_Abisolierzange_Ruler")


def build_decal_wago221():
    w, h = 1024, 1024
    img, p = new_canvas(w, h, "#FFFFFF", alpha=0)

    # Weiße/dunkle technische Bedruckung für die transparente WAGO-221-413-Klemme
    p.setPen(QtGui.QColor(245, 248, 252, 235))
    p.setFont(font(92, bold=True))
    p.drawText(QtCore.QRect(60, 70, 540, 110), QtCore.Qt.AlignLeft, "221-413")
    p.setFont(font(52, bold=True))
    p.drawText(QtCore.QRect(60, 188, 600, 70), QtCore.Qt.AlignLeft, "450 V  /  32 A")
    p.setFont(font(44, bold=False))
    p.drawText(QtCore.QRect(60, 266, 600, 60), QtCore.Qt.AlignLeft, "0,2 – 4 mm²  Cu  ·  T85")
    p.drawText(QtCore.QRect(60, 336, 600, 56), QtCore.Qt.AlignLeft, "ENEC 05  ·  VDE  ·  CE")

    # 11-mm-Abisolierlehren-Piktogramm (unten)
    p.setPen(QtGui.QPen(QtGui.QColor(245, 248, 252, 235), 8))
    p.drawLine(80, 620, 80, 760)
    p.drawLine(640, 620, 640, 760)
    p.drawLine(80, 690, 640, 690)
    # Ader-Silhouette mit abisoliertem Ende
    p.setBrush(QtGui.QColor(235, 130, 45, 230))
    p.drawRoundedRect(80, 790, 560, 54, 12, 12)
    p.setBrush(QtGui.QColor(80, 95, 115, 220))
    p.drawRoundedRect(640, 772, 310, 90, 14, 14)

    p.setPen(QtGui.QColor(255, 255, 255, 245))
    p.setFont(font(74, bold=True))
    p.drawText(QtCore.QRect(80, 520, 560, 90), QtCore.Qt.AlignCenter, "11 mm")
    save_img(img, p, "Decal_Wago221_Print")


def build_decal_warnschild():
    w, h = 1024, 608
    img, p = new_canvas(w, h, "#C91818")

    # Äußerer roter Rahmen + weißes Schildfeld (DIN 4844 / ISO 7010 P031)
    p.setPen(QtGui.QPen(QtGui.QColor("#920E0E"), 10))
    p.setBrush(QtGui.QColor("#F7F7F5"))
    p.drawRoundedRect(38, 38, w - 76, h - 76, 20, 20)

    # Linkes ISO-7010-P031 Verbotszeichen "Schalten verboten"
    cx, cy, r = 248, 304, 148
    # Schwarzes Schalter-Piktogramm innen
    p.setPen(QtGui.QPen(QtGui.QColor("#1A1C20"), 14, QtCore.Qt.SolidLine, QtCore.Qt.RoundCap))
    p.setBrush(QtGui.QColor("#23262C"))
    p.drawRoundedRect(cx - 56, cy - 82, 112, 164, 10, 10)
    p.setBrush(QtGui.QColor("#F7F7F5"))
    p.drawRect(cx - 32, cy - 36, 64, 72)
    p.setBrush(QtGui.QColor("#1A1C20"))
    p.drawRect(cx - 24, cy - 4, 48, 30)

    # Roter Verbotsring + Diagonalbalken
    p.setPen(QtGui.QPen(QtGui.QColor("#C91818"), 30))
    p.setBrush(QtCore.Qt.NoBrush)
    p.drawEllipse(QtCore.QPointF(cx, cy), r, r)
    off = r * 0.68
    p.drawLine(QtCore.QPointF(cx - off, cy - off), QtCore.QPointF(cx + off, cy + off))

    # Rechter Textblock gestochen scharf
    p.setPen(QtGui.QColor("#C91818"))
    p.setFont(font(92, bold=True))
    p.drawText(QtCore.QRect(435, 92, 520, 108), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "NICHT")
    p.drawText(QtCore.QRect(435, 192, 520, 108), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "SCHALTEN!")

    p.setPen(QtCore.Qt.NoPen)
    p.setBrush(QtGui.QColor("#C91818"))
    p.drawRect(435, 312, 505, 10)

    p.setPen(QtGui.QColor("#16181C"))
    p.setFont(font(56, bold=True))
    p.drawText(QtCore.QRect(435, 344, 520, 74), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter, "Es wird gearbeitet")

    p.setPen(QtGui.QColor("#484E58"))
    p.setFont(font(34, bold=False))
    p.drawText(QtCore.QRect(435, 424, 520, 48), QtCore.Qt.AlignLeft, "5 Sicherheitsregeln · Regel 2")
    p.drawText(QtCore.QRect(435, 474, 520, 44), QtCore.Qt.AlignLeft, "DIN 4844 / VDE 0105-100")

    save_img(img, p, "Decal_Warnschild_DIN4844")


def build_decal_abzweigdose():
    w, h = 1024, 1024
    img, p = new_canvas(w, h, "#E6E8EB")

    # Geprägte Doppel-Randnut im Deckel (Spelsberg/Hensel-Stil)
    p.setPen(QtGui.QPen(QtGui.QColor("#C2C6CE"), 12))
    p.setBrush(QtCore.Qt.NoBrush)
    p.drawRoundedRect(54, 54, w - 108, h - 108, 42, 42)
    p.setPen(QtGui.QPen(QtGui.QColor("#F5F6F8"), 6))
    p.drawRoundedRect(66, 66, w - 132, h - 132, 36, 36)

    # Dezente geprägte Mittelbeschriftung (Ton-in-Ton Spritzguss-Prägung)
    draw_lightning_triangle(p, w * 0.5, 390, 145, stroke_color="#9CA2AC", fill_color="#DCDFE5")
    p.setPen(QtGui.QColor("#8E95A0"))
    p.setFont(font(64, bold=True))
    p.drawText(QtCore.QRect(120, 515, w - 240, 82), QtCore.Qt.AlignCenter, "IP54 · 400V~")
    p.setFont(font(44, bold=False))
    p.drawText(QtCore.QRect(120, 606, w - 240, 62), QtCore.Qt.AlignCenter, "2,5 mm²  ·  DIN VDE 0606")

    # Eck-Schrauben-Senkungen
    for sx in (128, w - 128):
        for sy in (128, h - 128):
            p.setPen(QtGui.QPen(QtGui.QColor("#9EA4AE"), 8))
            p.setBrush(QtGui.QColor("#D1D5DC"))
            p.drawEllipse(QtCore.QPointF(sx, sy), 34, 34)

    save_img(img, p, "Decal_Abzweigdose_Lid")


def build_decal_kabeltrommel_hub():
    w, h = 1024, 1024
    img, p = new_canvas(w, h, "#1E2127")

    # Konzentrischer Skalenring
    p.setPen(QtGui.QPen(QtGui.QColor("#3C424D"), 14))
    p.drawEllipse(56, 56, w - 112, h - 112)
    p.setPen(QtGui.QPen(QtGui.QColor("#D9251E"), 8))
    p.drawEllipse(90, 90, w - 180, h - 180)

    # Oben & Unten technische Daten (Brennenstuhl-Stil)
    p.setPen(QtGui.QColor("#ECEEF2"))
    p.setFont(font(44, bold=True))
    p.drawText(QtCore.QRect(140, 118, w - 280, 60), QtCore.Qt.AlignCenter, "230V~ / 16A · IP44")
    p.setFont(font(32, bold=False))
    p.setPen(QtGui.QColor("#B6BCC6"))
    p.drawText(QtCore.QRect(140, 174, w - 280, 44), QtCore.Qt.AlignCenter, "H07RN-F 3G1,5 · VDE")

    p.setPen(QtGui.QColor("#ECEEF2"))
    p.setFont(font(34, bold=True))
    p.drawText(QtCore.QRect(140, h - 220, w - 280, 46), QtCore.Qt.AlignCenter, "max. 1000W aufgerollt")
    p.setPen(QtGui.QColor("#F2C21A"))
    p.drawText(QtCore.QRect(140, h - 174, w - 280, 46), QtCore.Qt.AlignCenter, "max. 3500W abgerollt")

    # Zentraler Thermoschutz-Ring
    p.setPen(QtGui.QPen(QtGui.QColor("#E3261C"), 10))
    p.setBrush(QtGui.QColor("#2A1818"))
    p.drawEllipse(QtCore.QPointF(w * 0.5, h * 0.5), 76, 76)
    p.setPen(QtGui.QColor("#FFFFFF"))
    p.setFont(font(22, bold=True))
    p.drawText(QtCore.QRect(int(w * 0.5 - 70), int(h * 0.5 + 84), 140, 34), QtCore.Qt.AlignCenter, "THERMO")

    save_img(img, p, "Decal_Kabeltrommel_Hub")


def build_decal_baustrahler_led():
    w, h = 1024, 1024
    img, p = new_canvas(w, h, "#D8DCE2")

    # Facettierter Aluminium-Reflektor-Hintergrund
    grad = QtGui.QRadialGradient(w * 0.5, h * 0.5, w * 0.62)
    grad.setColorAt(0.0, QtGui.QColor("#F8F9FB"))
    grad.setColorAt(0.65, QtGui.QColor("#CFD5DE"))
    grad.setColorAt(1.0, QtGui.QColor("#8E96A4"))
    p.fillRect(0, 0, w, h, grad)

    # Weiße MCPCB-LED-Platine in der Mitte
    p.setPen(QtGui.QPen(QtGui.QColor("#969EA8"), 8))
    p.setBrush(QtGui.QColor("#F2F3F5"))
    p.drawRoundedRect(130, 150, w - 260, h - 300, 18, 18)

    # 8x6 SMD-2835-LED-Chips (warmweißer gelber Phosphor + silberne Lötpads)
    cols, rows = 8, 6
    x0, y0 = 185, 210
    cw = (w - 370) / cols
    ch = (h - 420) / rows
    for r in range(rows):
        for c in range(cols):
            cx = x0 + c * cw + cw * 0.5
            cy = y0 + r * ch + ch * 0.5
            # Lötpads
            p.setPen(QtCore.Qt.NoPen)
            p.setBrush(QtGui.QColor("#B8C0CA"))
            p.drawRect(QtCore.QRectF(cx - 26, cy - 16, 52, 32))
            # SMD-Gehäuse
            p.setBrush(QtGui.QColor("#FFFFFF"))
            p.drawRoundedRect(QtCore.QRectF(cx - 20, cy - 14, 40, 28), 4, 4)
            # Gelbe Phosphor-Leuchtfläche
            p.setBrush(QtGui.QColor("#F4BA1A"))
            p.drawRoundedRect(QtCore.QRectF(cx - 14, cy - 9, 28, 18), 3, 3)

    p.setPen(QtGui.QColor("#5C6470"))
    p.setFont(font(28, bold=True))
    p.drawText(QtCore.QRect(140, h - 135, w - 280, 44), QtCore.Qt.AlignCenter, "LED 50W · 4500 lm · 4000K · IP65")
    save_img(img, p, "Decal_Baustrahler_LED")


def build_decal_nym_jacket():
    w, h = 1024, 512
    img, p = new_canvas(w, h, "#BCC0C6")

    # Feine extrudierte PVC-Längsstreifen
    for y in range(0, h, 4):
        shade = 186 + int(4 * math.sin(y * 0.35))
        p.setPen(QtGui.QColor(shade, shade + 2, shade + 5))
        p.drawLine(0, y, w, y)

    # Gestochen scharfer schwarzer Inkjet-Mantelaufdruck
    p.setPen(QtGui.QColor("#24282E"))
    p.setFont(font(38, bold=True, family="Consolas"))
    p.drawText(QtCore.QRect(0, 110, w, 64), QtCore.Qt.AlignCenter, "NYM-J  3x1,5 mm²   300/500V   <VDE>   DIN VDE 0250")
    p.drawText(QtCore.QRect(0, 340, w, 64), QtCore.Qt.AlignCenter, "NYM-J  3x1,5 mm²   300/500V   <VDE>   DIN VDE 0250")

    save_img(img, p, "Decal_NYM_Jacket", also_unity_name="NYM_Jacket_Albedo")


def build_decal_workbench_mat():
    w, h = 2048, 1200
    img, p = new_canvas(w, h, "#1B232C")

    # Dezenter Werkbank-Matten-Verlauf (antistatische ESD-Matte)
    grad = QtGui.QLinearGradient(0, 0, 0, h)
    grad.setColorAt(0.0, QtGui.QColor("#202A35"))
    grad.setColorAt(0.5, QtGui.QColor("#1A222B"))
    grad.setColorAt(1.0, QtGui.QColor("#151C24"))
    p.fillRect(0, 0, w, h, grad)

    # Feines 1-cm- & 5-cm-Technikraster
    p.setPen(QtGui.QPen(QtGui.QColor(52, 68, 84, 90), 2))
    for x in range(48, w - 48, 32):
        p.drawLine(x, 48, x, h - 48)
    for y in range(48, h - 48, 32):
        p.drawLine(48, y, w - 48, y)

    p.setPen(QtGui.QPen(QtGui.QColor(72, 95, 116, 130), 3))
    for x in range(48, w - 48, 160):
        p.drawLine(x, 48, x, h - 48)
    for y in range(48, h - 48, 160):
        p.drawLine(48, y, w - 48, y)

    # Gebürsteter Außenrahmen (ESD-Matten-Rand)
    p.setPen(QtGui.QPen(QtGui.QColor("#3B4A5B"), 14))
    p.setBrush(QtCore.Qt.NoBrush)
    p.drawRoundedRect(28, 28, w - 56, h - 56, 26, 26)

    # Untere IEC-60445-Farblegende & 11-mm-Abisolier-Referenzskala
    p.setPen(QtGui.QColor("#8DA3B8"))
    p.setFont(font(26, bold=True))
    p.drawText(QtCore.QRect(68, h - 92, 900, 44), QtCore.Qt.AlignLeft | QtCore.Qt.AlignVCenter,
               "IEC 60445:   L = Braun / Schwarz / Grau    |    N = Blau    |    PE = Grün-Gelb")

    # Millimeter-Lineal unten rechts (0..20 mm mit 11-mm-Sollmarkierung)
    rx0, ry0 = w - 620, h - 92
    p.setPen(QtGui.QPen(QtGui.QColor("#7E97B0"), 3))
    p.drawLine(rx0, ry0 + 30, rx0 + 520, ry0 + 30)
    for mm in range(0, 21):
        x = rx0 + int(mm * 26)
        th = 24 if mm % 5 == 0 or mm == 11 else 12
        col = QtGui.QColor("#F4B829") if mm == 11 else QtGui.QColor("#7E97B0")
        p.setPen(QtGui.QPen(col, 4 if mm == 11 else 2))
        p.drawLine(x, ry0 + 30 - th, x, ry0 + 30)
    p.setPen(QtGui.QColor("#F4B829"))
    p.setFont(font(24, bold=True))
    p.drawText(QtCore.QRect(rx0 + 11 * 26 - 65, ry0 - 30, 130, 32), QtCore.Qt.AlignCenter, "11 mm")

    save_img(img, p, "Decal_Workbench_Mat", also_unity_name="Workbench_ESD_Mat_Albedo")


def main():
    build_decal_fi_front()
    build_decal_ls_front()
    build_decal_duspol_faceplate()
    build_decal_abisolierzange()
    build_decal_wago221()
    build_decal_warnschild()
    build_decal_abzweigdose()
    build_decal_kabeltrommel_hub()
    build_decal_baustrahler_led()
    build_decal_nym_jacket()
    build_decal_workbench_mat()
    print("[Decals] Alle 12 gestochen scharfen DIN/VDE-Decals erfolgreich erzeugt!")


if __name__ in ("__main__", "generate_technical_decals"):
    main()
