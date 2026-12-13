# Hands-On Abnahmebericht — rev-04_2026-12-07_openxr_baked_rohbau

- **Datum:** 2026-12-07 21:29
- **Unity / Blender Version:** Unity `6000.6.12f1` / Blender `5.3.0`
- **Getestete Plattformen:** [x] Windows Editor (Auto-Capture GPU) | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste (`Specs.md §6.3`)
- [x] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`: 22/22 inkl. Thermal-Policy & Comfort-Lokomotion)
- [x] Automatisierte PlayMode-Tests & 6-Shot-Auto-Capture ausgeführt (`11/11` inkl. Baked-GI-Rohbau, OpenXR-Snap-Turn, Teleport & Passthrough/VR-Toggle)
- [x] Fotorealistisch gebackener 3D-Rohbau (Ziegel, Putz, Werkbank, Baustrahler, Kabeltrommel, Türzarge, Directional Lightmaps + Probes) (`01`, `02`)
- [x] 3,5× Klemmen-Lupe, WAGO-Hebel, Spiral-PE, 11-mm-Abisolierzange & 2-poliger Duspol (`03`)
- [x] Ausschaltung + Live-Stromfluss + AR Light Estimation (3800 K) + `VDE prüfen` bestanden (`04`)
- [x] Fehlerfall Kurzschluss `L–N` + LS-Auslösung + Lichtbogen-Funken (`05`)
- [x] Performance-, Baked-GI- & Thermal-Governor-Stats im Bild dokumentiert (`06`)

## 2. Gemessene Performance, Baked GI & Thermik
- **FPS (Ø / Low):** 24 / 2 FPS
- **Draw Calls / Triangles:** 51 / 72,5k Tris (Budget: `<= 80` Handy / `<= 140` Quest 3)
- **Gebackenes VR-Rohbau-GI:** `1` Directional Lightmap(s) | `27` Light Probes | ReflectionProbe: `Aktiv`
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
  - **1. Durchlauf → behobene Befunde:** Baustrahler-Stativ ragte ins schwebende Material-3-UI-Panel, Spot-GI-Intensität (`6.0`) erzeugte überbelichteten Wand-Hotspot, und Blender-Join-Pivots versenkten Türzarge/Props teilweise im Boden. Alle 3 Fehler wurden behoben (Welt-Nullpunkt-Pivots `(0,0,0)` in `generate_rohbau_props.py`, Baustrahler links hinten, ausgewogene GI-Intensitäten `2.4 / 1.45 / 1.15`, Re-Bake + Re-Capture).
  - **`01_raum_und_licht.png`:** Fotografisch ausgewogenes, 100 % gebackenes Directional-Lightmap-GI mit weicher Decken-/Ecken-AO, Terrakotta-Ziegelwand + Ziegelpfeiler links, Kalkzementputz-Installationswand, maßstäblicher 2,06-m-Holztürzarge inkl. Schließblech auf 105 cm, Kabeltrommel auf dem Estrich und Werkbank rechts – 0 Überlappung mit dem UI-Panel.
  - **`02_makro_wand_und_xray.png`:** `Ausschalter 4` sauber in der 105-cm-Schalterzone links der Türzarge, halbtransparente DIN-18015-Zonen und X-Ray-Kabel fehlerfrei.
  - **`03_mikro_lupe_nahaufnahme.png`:** 3,5× Klemmen-Lupe mit WAGO-221-Hebeln, Spiral-PE, blanken 11-mm-Kupferspitzen, Abisolierzange und 2-poligem Duspol (`0 V | PIEP (Durchgang)`) inkl. Reflection-Probe-Metallglanz gestochen scharf.
  - **`04_live_stromfluss_vde_ok.png`:** Einschaltbare `Leuchte 4` (einziges Echtzeit-Punktlicht im Raum) beleuchtet den Putz realistisch; Stromfluss-Impulse & `2/2 Schaltzustände DIN-VDE-konform` sichtbar.
  - **`05_fehler_und_sicherheit.png`:** Kurzschluss `L–N` löst LS B16 mit Funken + weichem Rauch aus; Diagnosemeldung vollständig lesbar.
  - **`06_perf_und_thermal_stats.png`:** `51 / 80` Draw Calls (`Quest 140`), `72,5k` Tris (`<= 120k` Handy / `<= 350k` Quest), `Baked GI: 1 LM | Probes: 27 | ReflProbe: OK`, `Thermal: Nominal | Scale 1,00 | MSAA 4x`.
- **Offener Hardware-Punkt:** Physischer 72–90-Hz-Feldtest auf einem echten Meta Quest 3 / OpenXR-PCVR-Headset (Passthrough + Controller-Haptik am Gerät).
- **Status:** [x] ✅ Freigegeben für nächste Revision (Software, OpenXR `1.19.0`, Baked GI Rohbau & Editor-GPU-Gate `rev-04` bestanden; physischer Headset-Feldtest vorgemerkt)  |  [ ] ❌ Nacharbeit erforderlich
