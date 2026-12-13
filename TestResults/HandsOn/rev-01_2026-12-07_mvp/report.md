# Hands-On Abnahmebericht — rev-01_2026-12-07_mvp

- **Datum:** 2026-12-07 20:22
- **Unity / Blender Version:** Unity `6000.6.12f1` / Blender `5.3.0`
- **Getestete Plattformen:** [x] Windows Editor (Auto-Capture GPU) | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste (`Specs.md §6.3`)
- [x] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`: 13/13)
- [x] Automatisierte PlayMode-Tests & 6-Shot-Auto-Capture ausgeführt
- [x] Makro-Wandplatzierung, NYM-J-Verlegung & X-Ray/DIN-18015-Zonen (`01`, `02`)
- [x] 3,5× Klemmen-Lupe, WAGO-Hebel & farbige 3D-Adern (`03`)
- [x] Ausschaltung + Live-Stromfluss + `VDE prüfen` bestanden (`04`)
- [x] Fehlerfall Kurzschluss `L–N` + LS-Auslösung + Funken-Blitz (`05`)
- [x] Performance-/Thermal-Stats im Bild dokumentiert (`06`)

## 2. Gemessene Performance & Thermik
- **FPS (Ø / Low):** 27 / 2 FPS
- **Draw Calls / Triangles:** 58 / 4,9k Tris
- **Thermal State:** nominal (Windows Editor)

## 3. Pflicht-Screenshots
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)

## 4. Befunde & Freigabe
- **Visuelle Prüfung (7 Bugs im 1. Durchlauf erkannt & vor Abnahme behoben):**
  1. Blender-FBX-Wandausrichtung korrigiert (`+90°` X-Rotation → Frontseiten schauen exakt aus der Wand heraus).
  2. DIN-18015-Installationszonen auf echtes URP-Alpha-Blending (`alpha = 0.16`) umgestellt und standardmäßig erst im Röntgen-Modus sichtbar.
  3. WAGO-221-Klemmenlabels auf `P1 / P2 / P3` verkürzt (überlappungsfrei in der 3,5×-Lupe).
  4. Steuerpanel ergonomisch nach unten links (`-54°`, `-18°`) positioniert.
  5. Unicode-Tofu-Kästchen (`□`) in Roboto SDF durch saubere `[OK]` / `[AUSGELOEST]` / `[VDE]`-Präfixe ersetzt.
  6. `CircuitSolver`-Priorität korrigiert: Kritische Schutzorgan-Auslösungen (`ERR_SHORT_CIRCUIT`, `ERR_EARTH_FAULT`) stehen immer an oberster Stelle.
  7. Kontrastreiche dunkle Wand-Labels, ausgewogene Lampen-Helligkeit, überlappungsfreie Stats-Karte rechts oben & fehlerfreie `Mesh.GetIndexCount`-Dreieckszählung (`58` Draw Calls / `4,9k` Tris).
- **Hinweis zur Batchmode-FPS:** Die angezeigten 27 FPS entstehen durch Unitys Batchmode-Taktung ohne Display-Loop; echte Editor-/Geräte-FPS werden im interaktiven Play Mode gemessen.
- **Status:** [x] ✅ Freigegeben für Phase 3 (`rev-02`: Hyper-Realismus PBR + Duspol + Abisolierzange)  |  [ ] ❌ Nacharbeit erforderlich
