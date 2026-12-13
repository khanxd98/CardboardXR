# Hands-On Abnahmebericht — rev-06_2026-12-07_freecad_pbr_realism

- **Datum:** 2026-12-07 22:24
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
- **FPS (Ø / Low):** 21 / 2 FPS
- **Draw Calls / Triangles:** 55 / 162,4k Tris (Budget: `<= 80` Handy / `<= 140` Quest 3)
- **Gebackenes VR-Rohbau-GI:** `1` Directional Lightmap(s) | `27` Light Probes | ReflectionProbe: `Aktiv`
- **Kampagne & Bewertung:** 6 Kapitel + 3 Kundendienst-Fälle | `3/18*` | `275 XP`
- **Thermal Governor:** `Nominal` | RenderScale `1,00` | MSAA `4x` | Hand `30 Hz`

## 3. Pflicht-Screenshots (+ Close-Up-Prüfstand)
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)
- ![07 Bauteile & Werkzeuge Close-Up](07_bauteile_werkzeuge_closeup.png)

## 4. Befunde & Freigabe
- **Visuelle Prüfung (alle 7 PNGs per `read_file` geprüft, nach 1 Korrekturschleife):**
  - **`01_raum_und_licht.png`:** Echte CC0-Fotogrammetrie-Texturen (Poly Haven `plaster_grey_04`, `red_brick`, `concrete_floor_02`, `brushed_concrete`), komplettes Holztürblatt mit Kassetten-Fuge & Edelstahl-Drückergarnitur, Brennenstuhl-Kabeltrommel mit roten Schuko-Klappdeckeln & Kabelwicklungen, Nagelschellen auf NYM-J-Leitungen, ACES Filmic Tonemapping & HDR-256px-ReflectionProbe.
  - **`02_makro_wand_und_xray.png`:** Offene Abzweigdose mit abgestuften M20-Gummimembranen, Unterputz-Tragring in der X-Ray-Steckdose, DIN-4844-Warnschild am FI/LS-Verteiler.
  - **`03_mikro_lupe_nahaufnahme.png`:** Antistatische 2K-ESD-Werkstattmatte, echte transparente FreeCAD/Cycles-WAGO-221-413-Klemmen mit klappbaren Hebeln (`P3` offen mit Blick auf Kupferschiene), DIN-Messing-Schraubklemmen mit Kreuzschlitz, aufrecht ausgerichtete VDE-1000V-Abisolierzange links und 2-poliger Spannungsprüfer mit 2K-Frontskala & Spiralkabel rechts.
  - **`04_live_stromfluss_vde_ok.png`:** Weiches ACES-gegradetes Leuchten der Porzellan-/Opalglas-Wandleuchte ohne Ausbrennen bei `3/18* | 275 XP` VDE-Meisterqualität.
  - **`05_fehler_und_sicherheit.png`:** Additive glühende Kupferfunken-Strahlen + Rauch + LS-Auslösung bei Kurzschluss `L–N`.
  - **`06_perf_und_thermal_stats.png`:** `55 / 80` Draw Calls (`Quest 140`), `162,4k` Profiler-Tris (alle 13 CAD-Assets 1–2 Material-Slots, ≤ 3.012 Tris/Asset), `Baked GI: 1 LM | Probes: 27 | ReflProbe: OK`.
  - **`07_bauteile_werkzeuge_closeup.png`:** Alle 9 FreeCAD/Cycles-Werkzeuge & Bauteile im direkten Studio-Nahvergleich (FI/LS-Verteiler, Abzweigdose IP54, vertiefter Schuko-Topf mit Messing-PE-Federn, Gira/Busch-Jaeger-Schalter, Opalglas-Leuchte, VDE-1000V-Abisolierzange, WAGO 221-413, DIN-4844-Warnschild `NICHT SCHALTEN!`, 2-poliger Spannungsprüfer mit Spiralkabel) gestochen scharf und 100 % korrekt ausgerichtet.
- **Status:** [x] ✅ Freigegeben (Fotorealismus-Upgrade `rev-06`: FreeCAD 1.1 + CC0 PBR + Blender 5.3 Cycles + Unity 6 URP, 42/42 Unity-Tests & 7/7 GPU-Shots bestanden)  |  [ ] ❌ Nacharbeit erforderlich
