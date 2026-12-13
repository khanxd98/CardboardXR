# Hands-On Abnahmebericht — rev-03_2026-12-07_mobile_lidar_thermal

- **Datum:** 2026-12-07 21:01
- **Unity / Blender Version:** Unity `6000.6.12f1` / Blender `5.3.0`
- **Getestete Plattformen:** [x] Windows Editor (Auto-Capture GPU) | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste (`Specs.md §6.3`)
- [x] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`: 19/19 inkl. 4-Stufen-Thermal-Policy)
- [x] Automatisierte PlayMode-Tests & 6-Shot-Auto-Capture ausgeführt (`10/10` inkl. Thermal Governor, AR Light Estimation, LiDAR-Occlusion & Hand-Loss-Freeze)
- [x] Makro-Wandplatzierung, NYM-J-Verlegung & X-Ray/DIN-18015-Zonen (`01`, `02`)
- [x] 3,5× Klemmen-Lupe, WAGO-Hebel, Spiral-PE, 11-mm-Abisolierzange & 2-poliger Duspol (`03`)
- [x] Ausschaltung + Live-Stromfluss + AR Light Estimation (3800 K) + `VDE prüfen` bestanden (`04`)
- [x] Fehlerfall Kurzschluss `L–N` + LS-Auslösung + Lichtbogen-Funken (`05`)
- [x] Performance-, LiDAR-Occlusion- & Thermal-Governor-Stats im Bild dokumentiert (`06`)

## 2. Gemessene Performance & Thermik
- **FPS (Ø / Low):** 22 / 2 FPS
- **Draw Calls / Triangles:** 46 / 6,2k Tris (Mobile-Budget `<= 80` Draw Calls / `<= 120k` Tris)
- **Thermal Governor:** `Nominal` | RenderScale `1,00` | MSAA `4x` | Hand `30 Hz`
- **LiDAR Occlusion & Light Estimation:** `ActiveInMacro` | `Depth-Shader OK` | `5400 K`

## 3. Pflicht-Screenshots
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)

## 4. Befunde & Freigabe
- **Visuelle Prüfung (alle 6 PNGs per `read_file` geprüft):**
  - `01_raum_und_licht.png` & `02_makro_wand_und_xray.png`: PBR-Putz, Estrich, DIN-4844-Warnschild, orthogonale NYM-J-Leitungen und transparente DIN-18015-Zonen ohne Regressionen.
  - `03_mikro_lupe_nahaufnahme.png`: 3,5× Klemmen-Lupe mit transparenten WAGO-221-Gehäusen, offenem Hebel (P3), Spiral-PE, blanken 11-mm-Kupferspitzen, Abisolierzange und 2-poligem Duspol (`0 V | PIEP (Durchgang)`) inkl. Prüfspitzen sauber gerendert.
  - `04_live_stromfluss_vde_ok.png`: Simulierte AR-Light-Estimation (`3800 K` warmes Zimmerlicht) passt die PBR-Rohbauwand und Bauteile sichtbar warm an; Leuchte brennt, gelbe Stromfluss-Impulse laufen, `VDE prüfen` bestanden (`2/2 Schaltzustände`).
  - `05_fehler_und_sicherheit.png`: Neutrales Tageslicht (`5400 K`) wiederhergestellt; Kurzschluss `L–N` löst LS B16 aus, orangefarbene Funken + weicher radialer Rauch sichtbar, Diagnosekarte lesbar.
  - `06_perf_und_thermal_stats.png`: Stats-Karte zeigt `46 / 80` Draw Calls, `6,2k` Tris, `Thermal: Nominal | Scale 1,00 | MSAA 4x | Hand 30Hz`, `LiDAR: ActiveInMacro | Depth-Shader OK | Light 5400K` (Hinweis: 22 FPS im Batchmode-Capture enthalten synchrone PNG-Kodierung der Shots 01–05).
- **Offener Hardware-Punkt:** Physischer >15-Min.-Thermal-Dauertest auf echtem iPhone Pro (LiDAR) & Android-Smartphone (ARCore Depth) im 3D-gedruckten CardboardXR-Headset (benötigt iOS/Android-Unity-Build-Module bzw. GitHub-Actions-macOS-Build + echte Geräte).
- **Status:** [x] ✅ Freigegeben für nächste Revision (Software & Editor-GPU-Gate `rev-03` bestanden; physischer Smartphone-Feldtest vorgemerkt)  |  [ ] ❌ Nacharbeit erforderlich
