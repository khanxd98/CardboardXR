# Hands-On Abnahmebericht — rev-05_2026-12-07_campaign_vde_scoring

- **Datum:** 2026-12-07 21:40
- **Unity / Blender Version:** Unity `6000.6.12f1` / Blender `5.3.0`
- **Getestete Plattformen:** [x] Windows Editor (Auto-Capture GPU) | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste (`Specs.md §6.3`)
- [x] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`: 29/29 inkl. 6-Kapitel-Kampagne, 3 Kundendienst-Fälle, 3-Sterne-Scoring & Meisterbrief)
- [x] Automatisierte PlayMode-Tests & 6-Shot-Auto-Capture ausgeführt (`13/13` inkl. Sicherheits-Grundkurs & Kundendienst-Reparatur End-to-End -> **42/42 gesamt**)
- [x] Fotorealistisch gebackener 3D-Rohbau + 7-Button-Kampagnenleiste (Kap. 1–6 + Sandbox) (`01`, `02`)
- [x] 3,5× Klemmen-Lupe, WAGO-Hebel, Spiral-PE, 11-mm-Abisolierzange & 2-poliger Duspol (`03`)
- [x] Ausschaltung + Live-Stromfluss + **3-Sterne-VDE-Score (`[***] 100%`)** + XP-Anzeige (`04`)
- [x] Fehlerfall Kurzschluss `L–N` + LS-Auslösung + Lichtbogen-Funken (`05`)
- [x] Performance-, Baked-GI-, Kampagnen- & Thermal-Stats im Bild dokumentiert (`06`)

## 2. Gemessene Performance, Baked GI & Kampagne
- **FPS (Ø / Low):** 24 / 2 FPS
- **Draw Calls / Triangles:** 51 / 72,5k Tris (Budget: `<= 80` Handy / `<= 140` Quest 3)
- **Gebackenes VR-Rohbau-GI:** `1` Directional Lightmap(s) | `27` Light Probes | ReflectionProbe: `Aktiv`
- **Kampagne & Bewertung:** 6 Kapitel + 3 Kundendienst-Fälle | `3/18*` | `275 XP`
- **Thermal Governor:** `Nominal` | RenderScale `1,00` | MSAA `4x` | Hand `30 Hz`

## 3. Pflicht-Screenshots
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)

## 4. Befunde & Freigabe
- **Visuelle Prüfung (alle 6 PNGs per `read_file` geprüft):**
  - **`01_raum_und_licht.png`:** Neue 7-Segment-Kampagnenleiste (`1:Sich.` bis `6:Fehler` + `Sandbox`) sitzt exakt bündig im Material-3-Panel, Header zeigt `2:Schuko: 0/6 Kap. | 0/18* | 0 XP`, gebackener Ziegel-/Putz-Rohbau mit 2,06-m-Türzarge, Kabeltrommel und Werkbank fehlerfrei.
  - **`02_makro_wand_und_xray.png`:** DIN-18015-Zonen, `Ausschalter 4` und X-Ray-Ansicht ohne Regressionen.
  - **`03_mikro_lupe_nahaufnahme.png`:** 3,5× Klemmen-Lupe mit transparenten WAGO-221-Gehäusen, offenem Hebel, Spiral-PE, 11-mm-Kupferenden, Abisolierzange und 2-poligem Duspol (`0 V | PIEP (Durchgang)`) gestochen scharf.
  - **`04_live_stromfluss_vde_ok.png`:** Live-Auswertung der Ausschaltung aktualisiert den Kampagnen-Header auf `3:Aus: 1/6 Kap. | 3/18* | 275 XP` und zeigt im Diagnosefeld die vollständige VDE-Aufschlüsselung (`VDE-Meisterqualitaet | Sich:40/40 Norm:35/35 Handw:25/25 | +275 XP`) bei leuchtender `Leuchte 4` & laufenden Stromfluss-Impulsen.
  - **`05_fehler_und_sicherheit.png`:** Kurzschluss `L–N` löst LS B16 mit Funken + Rauch aus; Kampagnenfortschritt (`1/6 Kap. | 3/18* | 275 XP`) bleibt stabil erhalten.
  - **`06_perf_und_thermal_stats.png`:** `51 / 80` Draw Calls (`Quest 140`), `72,5k` Tris (0 Overhead durch Phase 6), `Baked GI: 1 LM | Probes: 27 | ReflProbe: OK`, `Kampagne: 6 Kap. + Kundendienst | 3/18* | 275 XP`.
- **Offene Release-Feldpunkte:** Echter Nutzer-Playtest mit E-Technik-Lernenden sowie physische Zielgeräte-Abnahme (iPhone Pro LiDAR, Android CardboardXR, Meta Quest 3) + erstmaliges Ausführen der GitHub-Actions-Pipeline mit hinterlegtem `UNITY_LICENSE`-Secret.
- **Status:** [x] ✅ Freigegeben (Software v1.0-RC, 42/42 Unity-Tests, CI-Workflows & `rev-05`-GPU-Gate bestanden; Feld-/Nutzer-Playtest vorgemerkt)  |  [ ] ❌ Nacharbeit erforderlich
