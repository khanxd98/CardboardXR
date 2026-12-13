# Hands-On Abnahmebericht — rev-02_2026-12-07_hyperrealism

- **Datum:** 2026-12-07 20:39
- **Unity / Blender Version:** Unity `6000.6.12f1` / Blender `5.3.0`
- **Getestete Plattformen:** [x] Windows Editor (Auto-Capture GPU) | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste (`Specs.md §6.3`)
- [x] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`: **15/15** inkl. 11-mm-Abisolierlänge & Duspol)
- [x] Automatisierte PlayMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.PlayModeTests`: **7/7**)
- [x] Makro-Wandplatzierung, NYM-J-Verlegung & X-Ray/DIN-18015-Zonen (`01`, `02`)
- [x] 3,5× Klemmen-Lupe, WAGO-Hebel & farbige 3D-Adern (`03`)
- [x] Ausschaltung + Live-Stromfluss + `VDE prüfen` bestanden (`04`)
- [x] Fehlerfall Kurzschluss `L–N` + LS-Auslösung + Funken-Blitz (`05`)
- [x] Performance-/Thermal-Stats im Bild dokumentiert (`06`)

## 2. Gemessene Performance & Thermik
- **FPS (Ø / Low):** 25 / 2 FPS
- **Draw Calls / Triangles:** 46 / 6,2k Tris
- **Thermal State:** nominal (Windows Editor)

## 3. Pflicht-Screenshots
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)

## 4. Vorher-/Nachher-Vergleich (`rev-01` → `rev-02`) & Freigabe
- **Visuelle Fortschritte (`rev-01` → `rev-02`):**
  - **Wand & Boden (`01`/`02`/`04`/`06`):** Flache Farbwände ersetzt durch `1024×1024` URP-PBR-Kalkzementputz + Normal-Map + Beton-Estrich + Sockelleiste + weiche Contact-AO-Schatten hinter jeder Dose + rotes DIN-4844-Warnschild „NICHT SCHALTEN!“ an der Einspeisung.
  - **3,5× Klemmen-Lupe (`03`):** Aufgewertet um transparente WAGO-221-Polycarbonat-Gehäuse + Kupferschiene, **IEC-60445-Spiral-PE-Textur**, blanke metallische **11-mm-Kupfer-Aderenden**, links angedockte **Abisolierzange (`6 / 11 / 16 mm`)** und rechts angedockten **2-poligen Duspol** mit aktiven Prüfspitzen, LED-Balken & `0 V | PIEP (Durchgang)`.
  - **Kurzschluss-VFX (`05`):** Einfache Kugel ersetzt durch blau-weißen Lichtbogen-Blitz + 48 schwerkraft-/wandkollidierende Funken-Partikel + weiche runde Rauchwölkchen + 3D-Audio.
  - **Draw-Call-Optimierung (`06`):** Trotz deutlich höherer PBR-/Geometrie-Detailstufe sanken die Draw Calls durch Blender-Mesh-Joining statischer Kleinteile von **58 (`rev-01`) / 89 (Zwischenstand)** auf **46 Draw Calls** (`6,2k` Tris) – klar unter dem Smartphone-VR-Budget (`≤ 80 Draw Calls / ≤ 120k Tris`).
- **Behobene Nacharbeiten im 2. Durchlauf:** `ParticleSystem.StopEmittingAndClear()` vor `main.duration`, weiche Radial-Rauch-Textur, `ClearActiveEffects()` bei Lektionswechsel, aufrechte Werkzeug-Rotation für Abisolierzange & Duspol, sauberer Zeilenumbruch der Statuszeile.
- **Status:** [x] ✅ Freigegeben für Phase 4 (`rev-03`: Mobile MR / LiDAR + AR Light Estimation + 4-Stufen-Thermal-Governor)  |  [ ] ❌ Nacharbeit erforderlich
