# Specs & Project Roadmap: Hyper-Realistisches 3D-VR/MR-Handy-Lernspiel für Hausinstallationen (DIN VDE)

> [!NOTE]
> **Dokumentzweck:** Verbindliche technische Spezifikation (`Specs.md`), Grafik-/Performance-Budgets für **Mobile-VR-Hyperrealismus** (Unity 6 + Blender 5.3) sowie phasenbasierte Produktions-Roadmap – direkt aufbauend auf der Architektur dieses Repositories (`brenpoly/CardboardXR` + `Assets/_Project/Demos/Hausinstallation/`).

---

## 1. Produktvision & Zielsetzung

### 1.1 Kernkonzept
Eine **hyper-realistische 3D-AR/MR- & VR-Lern-Simulation** für die elektrische Hausinstallation nach **DIN VDE 0100 / DIN 18015 / IEC 60445**. Lernende (Azubis, Berufsschulen, Meisterschüler, DIY-Einsteiger) trainieren reales Elektrohandwerk – vom Ausmessen der Installationszonen über das Abisolieren und Anklemmen mit WAGO-221-Hebelklemmen bis zur Fehlersuche mit einem zweipoligen Spannungsprüfer (Duspol) – **direkt an ihren eigenen, per LiDAR gescannten Wänden** oder in einem fotorealistischen **virtuellen 3D-Rohbau**.

### 1.2 Zielplattformen & Hardware-Matrix

| Zielplattform | Hardware / Runtime | Tracking & Sensorik | Eingabe | Rendering & Ziel-FPS |
| :--- | :--- | :--- | :--- | :--- |
| **iOS Mobile MR (Primär LiDAR)** | iPhone 15–17 Pro / iPad Pro im 3D-gedruckten 5-USD-CardboardXR-Headset (45 mm Linsen + optional MagSafe-Peltier-Kühler) | ARKit 6DoF VIO-SLAM + **LiDAR `ARMeshManager`** + `ARMeshClassification` (Wall/Ceiling/Floor) + Tiefen-Occlusion | Lokales MediaPipe BlazeHand (21 3D-Joints + LiDAR-Handkalibrierung) → **Gaze + Pinch** & Palm-Menü | Custom Stereo Rig (Cardboard Lens Warp), **60 Hz stabil** (dynamisch 90/60/30 via Thermal Governor) |
| **Android Mobile MR** | Pixel 9 Pro / Flagship-Smartphones im 3D-gedruckten CardboardXR-Headset | ARCore 6DoF + vertikale/horizontale `ARPlaneManager`-Ebenen + ARCore Depth API | Lokales MediaPipe BlazeHand (21 Joints via Unity Inference Engine) → **Gaze + Pinch** | Custom Stereo Rig, **60 Hz stabil** (Thermal Governor) |
| **Standalone MR / VR (ohne Handy)** | Meta Quest 3 / 3S, Pico 4 Ultra, Android XR | OpenXR + Meta/OpenXR Passthrough + Scene Mesh (oder virtueller VR-Rohbau) | Natives **XR Hands** (Direct Grab + Pinch) & **VR-Controller** (Trigger, Grip, Haptik) | Natives OpenXR Stereo, **72–90 Hz** |
| **PCVR & Desktop-Simulator** | Windows x64 (SteamVR / OpenXR + Unity Editor) | OpenXR 6DoF oder Maus/WASD-Rohbau-Simulator | VR-Controller oder Maus/Tastatur | **90–120 Hz** (höchste Grafikstufe) |

---

## 2. System- & Software-Architektur (Unity 6)

Das Projekt baut auf **`brenpoly/CardboardXR`** (Unity `6000.6.x`, Apache License 2.0) auf und trennt **Elektro-Domäne**, **XR-Hardware** und **Präsentation** strikt über eigene Assembly Definitions (`.asmdef`):

```mermaid
flowchart TD
    subgraph GAME["Spiel- & Didaktikschicht (CardboardXR.Demos.Hausinstallation)"]
        CAMP["Kampagne, Lektionen & Gesellenprüfung (Score, XP, Fehlerdiagnose)"]
        TOOLS["Werkzeug-System (Abisolierzange, Duspol, Seitenschneider, 5 Sicherheitsregeln)"]
        MACRO["Makro-Ebene (1:1 an realer LiDAR-Wand / Rohbau + DIN 18015 Zonen)"]
        MICRO["Mikro-Ebene (3,5x Klemmen-Zoom-Lupe + WAGO 221 + Biege-Adern)"]
        VFX["URP PBR-Visuals, Light-Estimation, Lichtbogen-VFX & 3D-Audio"]
    end

    subgraph SIM["Elektro-Simulationskern (Hausinstallation.Simulation — Reines C#)"]
        GRAPH["CircuitGraph (Bauteile, Klemmen, Adern, Mantelleitungen, WAGO-Hebel)"]
        SOLVER["CircuitSolver (L/N/PE Propagation, LS B16, FI 30 mA, N-geschaltet, IEC 60445)"]
        VERIFY["TruthTableVerifier (2^n Schaltzustände + Prüfprotokoll)"]
        MATH["CableRoutingMath (DIN 18015 Zonen & Biegeradius >= 4 cm)"]
    end

    subgraph XR["XR-Plattform-Abstraktion (Hausinstallation.XR)"]
        IFACE["IXRPlatformAdapter & ISpatialWallService"]
        CB["CardboardLiDARWallService + CardboardXRPlatformAdapter"]
        OXR["OpenXRWallAndRoomService + OpenXRPlatformAdapter"]
    end

    CAMP --> MACRO
    CAMP --> MICRO
    TOOLS --> MICRO
    TOOLS --> SOLVER
    MACRO --> GRAPH
    MICRO --> GRAPH
    GRAPH --> SOLVER
    SOLVER --> VERIFY
    SOLVER --> VFX
    MACRO --> IFACE
    MICRO --> IFACE
    IFACE --> CB
    IFACE --> OXR
```

### 2.1 Kern-Designprinzipien (aus `CardboardXR` & Mobile-XR-Praxis)
1. **2-Ebenen-Verdrahtungs-UX (löst das 68°-Handykamera-FOV-Problem):**
   - **Makro-Ebene (1:1 an der Wand):** Dosen, Schalter, Steckdosen, Lampen und Mini-Verteilung auf echte LiDAR-Wände snappen (`ARAnchor`), NYM-J-Mantelleitungen orthogonal gemäß DIN 18015 verlegen, Unterputz-Röntgenblick (X-Ray) umschalten.
   - **Mikro-Ebene (3,5× Klemmen-Lupe im 35–55 cm Optimalbereich):** Ein Blick + Pinch auf ein geöffnetes Bauteil schwebt eine **3,5-fach vergrößerte, fotorealistische Klemmen-Workbench** vor dem Nutzer ein (mit großzügigem Magnet-Fangradius, sichtbarer Abisolierlänge `11 mm` und einzeln klappbaren WAGO-221-Hebeln). Währenddessen pausiert `ISpatialWallService.SetMeshScanningPaused(true)` das LiDAR-Mesh-Refinement zur Kühlung.
2. **Kein künstliches Kamerabewegen (Zero Motion Sickness):** Bewegung erfolgt ausschließlich durch echte Kopf-/Körperbewegung in 6DoF (oder komfortables Snap-Turn/Teleport auf reinen VR-Headsets).
3. **Verlust der Hand ≠ Loslassen:** Verlässt die Hand das 68°-Sichtfeld der Handykamera, friert die gehaltene Ader bzw. das Werkzeug stabil ein, statt abzustürzen oder Verbindungen zu löschen.
4. **100 % Offline-fähig:** Alle 3D-Assets, PBR-Texturen, ONNX-Handmodelle und Audio-Effekte liegen lokal im App-Bundle.
5. **Reine C#-Simulation ohne Engine-Kopplung:** `Hausinstallation.Simulation` (`noEngineReferences: true`) bleibt zu 100 % deterministisch und in Millisekunden per NUnit testbar.

---

## 3. Hyper-Realismus-Spezifikation (Unity 6 URP + Blender 5.3)

> [!IMPORTANT]
> **Die Goldene Regel für Hyper-Realismus auf Smartphone-VR:**
> Echter Hyper-Realismus auf einem Handy entsteht **nicht** durch unoptimierte 100.000-Polygon-Meshes oder Echtzeit-Raytracing (das führt nach 2 Minuten zu Thermal Throttling und Übelkeit), sondern durch **High-to-Low-Poly Normal-/AO-Baking in Blender, gepackte URP-PBR-Texturen, echte Raumlicht-Anpassung (AR Light Estimation), Kontakt-Schatten auf der LiDAR-Wand und taktische LOD-Umschaltung zwischen 1:1-Wand und 3,5×-Zoom-Lupe.**

### 3.1 Blender 5.3 Asset- & Baking-Pipeline

Alle Bauteile werden maßstabsgetreu in **Metern (`1 Blender Unit = 1 Unity Unit = 1 m`)**, mit Frontseite auf **`+Z` (aus der Wand heraus)** und **`+Y` oben** erstellt:

1. **High-Poly Sculpt / Hard-Surface Modell (Blender 5.3):**
   - Echte Mikro-Fasen (Bevels 0,3–1,0 mm für realistische Glanzlichter auf Kunststoff & Metall).
   - Ausmodellierte Details: Gravierte Klemmen-Symbole (`L`, `N`, `PE`, `16A/250V~`, WAGO-Abisolierlehre `11 mm`, VDE-Prüfzeichen-Optik), sichtbare Kupfer-Einzeldrähte, geriffelte Isoliermäntel, Messing-Federklammern, Schraubenköpfe (PZ1/Schlitz), Gummi-Kabeleinführungsmembranen.
2. **Low-Poly Game Mesh + 3 LOD-Stufen:**
   - `LOD0` (**Hero-Lupe, 3,5× Zoom**): 1.500–3.500 Tris – gestochen scharfe Rundungen, durchsichtiges WAGO-Polycarbonat, animierbare Hebel & Wippen.
   - `LOD1` (**1:1 Wand-Ansicht, 0,6–2,5 m**): 350–1.000 Tris – flüssig für Dutzende Bauteile gleichzeitig.
   - `LOD2` (**Fernansicht > 2,5 m**): < 250 Tris.
3. **PBR Texture Baking (Blender Cycles → Unity URP Lit):**
   - **Albedo / BaseColor** (sRGB, ohne hartes Licht/Schatten)
   - **Normal Map** (Tangent Space, OpenGL `+Y` für Unity)
   - **Gepackte `MaskMap` (1 Textur statt 3 für halbe Mobile-Speicherbandbreite):**
     - `R` = Metallic (Kupfer `0.95`, Messing `0.90`, DIN-Hutschiene `0.85`, Kunststoff `0.0`)
     - `G` = Ambient Occlusion (sorgt für realistische Tiefe in Schuko-Topf, Schlitzen & Klemmenlöchern)
     - `B` = Detail / Subsurface / Dirt Mask (z. B. leichte Baustellen-Staubspuren im Rohbau)
     - `A` = Smoothness (hochglänzender Schalterrahmen `0.82`, mattes UP-Gehäuse `0.35`, matter Beton/Putz `0.15`)
   - **Textur-Auflösung & Kompression:**
     - Hero-Bauteile (WAGO, Schuko, Schalter, FI/LS, Duspol): `1024×1024` (ASTC `6×6` auf iOS/Android/Quest)
     - Rohbau-Wände / Fliesen / Putz (kachelbar): `1024×1024` mit Detail-Normal-Map (`512×512`)
     - Export-Format: `.fbx` (`axis_forward='Z'`, `axis_up='Y'`, `bake_space_transform=True`) inkl. benannter Animations-Pivots (`Cover_*`, `Rocker_Wippe`, `FI_Kippschalter`, `LS_Kippschalter`, `Lever_0..4`, `Glaskuppel`).

### 3.2 Unity 6 URP Mobile-VR-Rendering-Standards

| Bereich | Spezifikation für Hyper-Realismus bei 60–90 FPS |
| :--- | :--- |
| **Render Pipeline** | URP 17 (`Universal Render Pipeline`) mit **Forward+** / Forward Renderer, **SRP Batcher zwingend aktiviert**, MSAA `4×` (oder `2×` bei Thermal State `fair`), HDR sparsam nur für echte Glühfaden-/Lichtbogen-Emissives |
| **Draw-Call-Budget** | **≤ 80 Draw Calls pro Auge** im Smartphone-Stereo-Modus; **≤ 140 Draw Calls** auf Quest 3 / PCVR; Textur-Atlas für Kleinteile (Dosen, Rahmen, Klemmen) |
| **Dreiecks-Budget (sichtbar)** | **≤ 120.000 Tris** gleichzeitig auf Smartphone-Stereo; **≤ 350.000 Tris** auf Quest 3; **≤ 1,2 Mio. Tris** auf PCVR |
| **AR-Beleuchtung & Schatten (MR)** | `ARCameraManager` **Light Estimation** (Farbtemperatur + Hauptlichtrichtung + Ambient SH) passt virtuelle PBR-Bauteile farblich an das echte Zimmer an + **Shadow-Catcher-Decal / Contact AO** unter jeder Dose/Leitung auf dem LiDAR-Wandmesh |
| **LiDAR Occlusion (iOS/Quest)** | `AROcclusionManager` (Umgebungstiefe) + unsichtbares Depth-Only-Material auf dem `ARMeshManager`-Wandmesh → echte Möbel, Türkanten und die eigene Hand verdecken virtuelle Kabel realistisch |
| **VR-Rohbau-Beleuchtung** | **100 % gebackene Lightmaps (Directional) + Light Probes + Reflection Probes** für fotorealistische globale Beleuchtung (GI) auf Rohbau-Ziegel, Beton & Gipsputz bei fast 0 ms Echtzeit-Schattenkosten; nur **1 Echtzeit-Punktlicht** pro aktiv eingeschalteter Deckenleuchte |
| **Kabel- & Ader-Realismus** | Prozedurale glatte 3D-Tube-Meshes mit **geflochtener/geriffelter Normal-Map**, realistischem **Grün-Gelb-Spiralstreifen-Shader** (PE), abisoliertem **blanken Kupfer-Ende** (metallisch glänzend, sichtbar durch transparentes WAGO-Gehäuse) und weicher Feder-/Schwerkraft-Durchbiegung |
| **VFX & Haptik / 3D-Audio** | Kurzschluss-Lichtbogen (kurzer heller Blitz + Funken-Partikel mit Wand-Kollision + Rauchwölkchen + Sicherungs-Knall), räumliches 3D-Audio (WAGO-Hebel-Klick, Kupfer-Einschieben, Abisolier-Geräusch, Duspol-Brummen & Durchgangspiepser, Schalter-Klacken) |

### 3.3 Thermal- & Performance-Governor (Smartphone-Pflicht)

Da gleichzeitiges 6DoF-SLAM + LiDAR + MediaPipe-KI + Stereo-PBR ein Smartphone innerhalb von 3–5 Minuten aufheizt, steuert der **Thermal Governor** vier feste Qualitätsstufen ohne sichtbare Ruckler:

| Thermal State | FPS-Ziel | Render Scale | Hand-Tracking Rate | LiDAR Mesh Update | Post-Processing / MSAA |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **`Nominal` (Kühl / mit MagSafe-Kühler)** | 60 Hz (90 Hz Quest) | 1.00 | Volle Kamerarate (30 Hz) | Aktiv im Makro-Modus, pausiert in Lupe | MSAA 4×, subtiles Bloom |
| **`Fair` (Warm)** | 60 Hz | 0.85 | 20 Hz + One-Euro-Prädiktion | Gedrosselt (Update alle 2 s) | MSAA 2×, Bloom aus |
| **`Serious` (Heiß)** | 45–60 Hz | 0.75 | 15 Hz + Prädiktion | Pausiert (bestehendes Wandmesh bleibt) | MSAA 2×, einfache Schatten |
| **`Critical` (Notbremse)** | 30 Hz + Hinweis-Banner | 0.65 | 10 Hz / Gaze-Fallback | Pausiert | Minimal-Shader, Empfehlung: kurze Pause / Kühler |

---

## 4. Fachliche & Spielmechanische Spezifikation (Serious Game Design)

### 4.1 Normkonforme Elektro-Logik (DIN VDE 0100 / DIN 18015 / IEC 60445)
- **Schutzorgane:** 2-poliger **FI-Schutzschalter (RCD 30 mA, inkl. Test-Taste)** + **LS-Schalter B16** (später erweiterbar auf mehrkreisige Unterverteilung mit L1/L2/L3 400 V).
- **Pflicht-Fehlererkennung (sofortiges physisches & didaktisches Feedback):**
  - `ERR_SHORT_CIRCUIT`: `L` ↔ `N` niederohmig → Lichtbogen + sofortiges Auslösen LS B16.
  - `ERR_EARTH_FAULT`: `L` ↔ `PE` → sofortiges Auslösen FI/RCD 30 mA + Lebensgefahr-Warnung.
  - `ERR_NEUTRAL_EARTH_FAULT`: `N` ↔ `PE` hinter dem FI → FI löst aus.
  - `ERR_VDE_SWITCHED_NEUTRAL`: Neutralleiter statt Phase geschaltet → Lampe geht zwar aus, aber 230 V liegen an der Fassung an (schwerer VDE-Verstoß).
  - `ERR_MISSING_PE`: Schutzleiter an Schuko oder Schutzklasse-I-Leuchte fehlt.
  - `ERR_VDE_PE_MISUSE` / `ERR_VDE_BLUE_AS_LIVE`: Grün-Gelb zweckentfremdet oder Blau unter Spannung.
  - `WARN_WAGO_LEVER_OPEN`: Ader eingesteckt, aber WAGO-Hebel nicht geschlossen → kein Durchgang / Übergangswiderstand.
  - `WARN_STRIP_LENGTH` *(ab Phase 3)*: Zu kurz abisoliert (< 8 mm → kein Kontakt) oder zu lang abisoliert (> 13 mm → blankes Kupfer schaut gefährlich aus der Klemme).

### 4.2 Realistische Werkzeuge & „Die 5 Sicherheitsregeln“ (Spielmechanik)
Um das Erlebnis von einer trockenen Demo zu einem **packenden, hyper-realistischen VR-Lernspiel** zu machen, führt der Spielablauf echte Handwerks-Tools ein:
1. **Freischalten & Sichern:** LS B16 und FI umlegen + rotes **„Nicht schalten – Es wird gearbeitet!“**-Warnschild anbringen.
2. **Spannungsfreiheit feststellen (Virtueller 2-poliger Duspol / Spannungsprüfer):** Beide Prüfspitzen in der 3,5×-Lupe an `L–N`, `L–PE` und `N–PE` halten → LED-Balken (`12V–230V`), LCD-Anzeige, Vibrations-/Summton und Durchgangsprüfung. *(Ohne vorherige Prüfung warnt das Spiel bei Berührung.)*
3. **Abisolierzange & Seitenschneider:** NYM-J-Mantel absetzen, Einzeladern auf exakt **11 mm** (an der aufgedruckten WAGO-Lehre ablesbar) abisolieren.
4. **WAGO 221 & Klemmen-Handwerk:** Orange Hebel physisch hochklappen, abisolierte Kupferader bis zum Anschlag einschieben (sichtbar im transparenten Prüfgehäuse), Hebel hörbar zuklappen.
5. **DIN-18015-Laserwasserwaage & Röntgenblick:** Einblendbare Installationszonen (30 cm Boden, 105 cm Schalter, 30 cm Decke, 15 cm neben Türen) + nahtloser X-Ray-Blick durch fertigen Putz auf die Unterputz-Installation.

### 4.3 Lern-Kampagne, Bewertung & Spielmodi

| Modul / Kapitel | Typ | Inhalt & Lernziel | Automatische Prüfung |
| :--- | :--- | :--- | :--- |
| **Kapitel 1: Sicherheits-Grundkurs** | Tutorial | 5 Sicherheitsregeln, Duspol-Messung, Aderfarben nach IEC 60445, WAGO-221-Bedienung | Interaktive Schritt-Checkliste |
| **Kapitel 2: Schuko-Steckdose & Abzweigdose** | Grundschaltung | Einspeisung → Abzweigdose (WAGO 221-413) → Schuko-Steckdose (+ Durchschleifen zu 2. Steckdose) | 1 Zustand + L/N/PE + WAGO-Hebel + DIN-18015-Höhe |
| **Kapitel 3: Ausschaltung** | Grundschaltung | 1 Ausschalter → 1 Leuchte (Fokus: **Phase L schalten, niemals N**) | $2^1 = 2$ Zustände + Fassungs-Spannungsfreiheit bei AUS |
| **Kapitel 4: Wechselschaltung** | Grundschaltung | 2 Wechselschalter an gegenüberliegenden Wänden + NYM-J 5×1,5 korrespondierende Adern | $2^2 = 4$ Zustände (Hamming-1-Inversion + keine Kurzschluss-Wechselschaltung) |
| **Kapitel 5: Kreuzschaltung** | Grundschaltung | 2 Wechselschalter + 1 Kreuzschalter an 3 Schaltstellen im Raum | $2^3 = 8$ Zustände vollautomatisch geprüft |
| **Kapitel 6: Fehlersuche („Kundendienst“)** | Challenge-Modus | Vorgefertigte defekte Wohnungs-Installationen (versteckter offener WAGO-Hebel, N-geschaltet, vertauschte Korrespondierende, FI fliegt) per Duspol & X-Ray finden und reparieren | Zeit, Präzision & 0 Sicherheitsverstöße |
| **Kapitel 7: Erweiterte Schaltungen (v1.5)** | Ausbaustufe | Serienschaltung, Stromstoßschalter (Eltako), Kombination Schalter+Steckdose, Unterverteilung mit 3 Phasen (400 V Herdanschlussdose) | Erweiterter Mehrphasen-Solver |
| **Freie AR/VR-Werkstatt** | Sandbox | Freies Planen, Verlegen, Verdrahten & gezieltes Provozieren von Kurzschlüssen/FI-Auslösungen im eigenen Zimmer | Live-Diagnose + Export/Reset |

**Bewertungssystem (0–100 % & 3 Sterne / „VDE-Meisterbrief“):**
- **Sicherheit (40 %):** 5 Sicherheitsregeln eingehalten, kein Arbeiten unter Spannung, kein Kurzschluss/FI-Auslösen.
- **Funktion & Norm (35 %):** Alle $2^n$ Schaltzustände korrekt, IEC-60445-Aderfarben, PE durchgehend.
- **Handwerksqualität (25 %):** DIN-18015-Installationszonen eingehalten, orthogonale Kabelführung (kein diagonales Verlegen), saubere Abisolierlänge & alle WAGO-Hebel geschlossen.

---

## 5. Project Roadmap (Phasenplan mit aktuellem Status)

```mermaid
flowchart LR
    P0["Phase 0: Fundament & Repo (ERLEDIGT)"] --> P1["Phase 1: Elektro-Kern & Tests (ERLEDIGT)"]
    P1 --> P2["Phase 2: Playable MVP & rev-01 Gate (ERLEDIGT)"]
    P2 --> P3["Phase 3: Hyper-Realism PBR & Tools rev-02 (ERLEDIGT)"]
    P3 --> P4["Phase 4: Mobile LiDAR & Thermal rev-03 (SOFTWARE ERLEDIGT / GERÄTETEST OFFEN)"]
    P4 --> P5["Phase 5: Standalone OpenXR & Baked Rohbau rev-04 (SOFTWARE ERLEDIGT / HEADSET-TEST OFFEN)"]
    P5 --> P6["Phase 6: Kampagne, Fehlersuche & CI rev-05 (SOFTWARE v1.0-RC ERLEDIGT / FELDTEST OFFEN)"]
```

### Detaillierte Meilensteine & Definition of Done (DoD)

> [!IMPORTANT]
> **Revisions-Gate („No Screenshot, No Done“):** Jede Phase bzw. jede funktionale/visuelle Revision (`rev-XX`) endet verbindlich mit dem **Hands-On-Test inkl. Screenshot-Protokoll** aus Abschnitt 6.3, bevor die nächste Revision startet.

| Phase / Rev | Ziel & Kernaufgaben | Konkrete Lieferobjekte | Status |
| :--- | :--- | :--- | :---: |
| **Phase 0: Fundament & Multi-Target Setup** | `brenpoly/CardboardXR` (Unity 6, Apache 2.0) klonen, Assembly-Struktur (`Simulation`, `XR`, `Demos.Hausinstallation`, `Tests`) & Plattform-Guards für Windows/iOS/Android einrichten | Kompilierfähiges Unity-6-Projekt ohne Fehler (alle Assemblies grün) | **✅ Erledigt** |
| **Phase 1: Reine C#-Elektro-Engine & Tests** | `CircuitGraph`, `CircuitSolver`, `TruthTableVerifier` ($2^1 / 2^2 / 2^3$), DIN-18015-Routing-Mathematik & automatisierte NUnit-Testsuite | 13/13 Unit-Tests grün (Steckdose, Aus-/Wechsel-/Kreuzschaltung, Kurzschluss, FI, N-PE, N-geschaltet, WAGO, Farben) | **✅ Erledigt** |
| **Phase 2: Funktionaler MVP (Editor-Rohbau)** | Erste 6 Low-Poly-Blender-Modelle (`.fbx`), Makro-Wandplatzierung, NYM-J-Tube-Kabel, 3,5× Klemmen-Lupe, Offline-Audio, Material-3-UI, `Hausinstallation.unity` & `Hausinstallation_OpenXR.unity`, PlayMode-Tests & 6-Shot-Auto-Capture | 19/19 Unity-Tests grün (`13` EditMode + `6` PlayMode), 6 GPU-Screenshots in `TestResults/HandsOn/rev-01_2026-12-07_mvp/` abgenommen (`58` Draw Calls, `4,9k` Tris) | **✅ Erledigt (`rev-01`)** |
| **Phase 3: Hyper-Realismus-Upgrade (Blender 5.3 + URP PBR)** | High-Detail Blender-FBX mit statischem Mesh-Joining (9 Modelle inkl. Duspol, Abisolierzange, DIN-Warnschild), `1024×1024` URP-PBR-Texturen (Putz/Beton Albedo+Normal+MaskMap, Contact-AO), transparente WAGO-221 mit Kupferschiene, Spiral-PE-Textur, **Abisolierzange (`11 mm`) + `WARN_STRIP_LENGTH` + 2-poliger Duspol**, Lichtbogen-Funken-Partikel mit Wand-Kollision & 3D-Audio | **22/22 Unity-Tests grün** (`15` EditMode + `7` PlayMode), 6 `rev-02`-GPU-Screenshots abgenommen bei nur **46 Draw Calls** (`≤ 80` Budget) & **6,2k Tris** | **✅ Erledigt (`rev-02`)** |
| **Phase 4: Mobile MR / LiDAR & Thermal-Optimierung** | URP Depth-Only Occlusion (`LiDARDepthOcclusion.shader` + `AROcclusionManager` + `ARMeshManager`), `ARCameraManager` Light Estimation (`ArLightEstimationBinder`), 4-Stufen-Thermal-Governor (`ThermalPolicy` + `ThermalGovernorController` für iOS/Android + Hysterese + HandTracker-Skalierung 30→10 Hz), Hand-Loss-Freeze-Guard (§2.1 Nr. 3); *offen: physischer >15-Min.-Feldtest auf iPhone Pro / Android im 3D-Headset* | **29/29 Unity-Tests grün** (`19` EditMode + `10` PlayMode), `rev-03`-GPU-Screenshots in `TestResults/HandsOn/rev-03_2026-12-07_mobile_lidar_thermal/` abgenommen (**46 Draw Calls**, **6,2k Tris**, `Depth-Shader OK`, `3800 K` Light-Estimation) | **✅ Software (`rev-03`) / ⏳ Gerätetest offen** |
| **Phase 5: Standalone OpenXR & Fotorealistischer VR-Rohbau** | `com.unity.xr.openxr` (`1.19.0`) installiert, OpenXR-Adapter mit nativem XR-Hand-Tracking, VR-Controller-Trigger/Grip & beidseitiger Haptik + 3D-Laser-Pointer, Zero-Motion-Sickness **Komfort-Lokomotion** (diskreter ±30°-Snap-Turn + raumbegrenzter parabolischer Boden-Teleport), umschaltbarer **MR-Passthrough (Alpha=0 + Scene-Mesh-Occlusion) ↔ VR-Rohbau**, 5 neue Ziegel-/Holz-PBR-Texturen + 4 Blender-Props (Werkbank, LED-Baustrahler, Kabeltrommel, 2,06-m-Türzarge), **100 % gebackene Directional Lightmaps + 27 Light Probes + Box-Projected Reflection Probe** in `Hausinstallation_OpenXR.unity`; *offen: physischer 72–90-Hz-Test auf echtem Quest-3-/PCVR-Headset* | **33/33 Unity-Tests grün** (`22` EditMode + `11` PlayMode), `rev-04`-GPU-Screenshots in `TestResults/HandsOn/rev-04_2026-12-07_openxr_baked_rohbau/` nach 1 Korrekturschleife abgenommen (**51 Draw Calls**, **72,5k Tris**, `1` Directional Lightmap, `27` Probes, `ReflProbe: OK`) | **✅ Software & GI (`rev-04`) / ⏳ Headset-Test offen** |
| **Phase 6: Serious-Game-Kampagne, Fehlersuche & Release v1.0** | Vollständige **6-Kapitel-Kampagne + Sandbox** (`1:Sich.` 5-Sicherheitsregeln-Grundkurs bis `6:Fehler` **Kundendienst-Fehlersuche** mit 3 vorgefertigten VDE-Fällen A/B/C), gewichtetes **0–100 %- & 3-Sterne-Bewertungssystem** (`CampaignScoringService`: Sicherheit 40 % / Norm & Funktion 35 % / Handwerk 25 % + **VDE-Meisterbrief**), 100 % lokaler Offline-Fortschrittsspeicher (`CampaignProgressStore`), Multi-Target-CI-Workflow (`.github/workflows/ci-tests-and-builds.yml` für Unity-Tests, Android-CardboardXR-APK & Quest-3-OpenXR-APK + bestehende `ios-ipa.yml`); *offen: physische Geräte-Builds/Feldtest & Playtest mit E-Technik-Lernenden* | **42/42 Unity-Tests grün** (`29` EditMode + `13` PlayMode), `rev-05`-GPU-Screenshots in `TestResults/HandsOn/rev-05_2026-12-07_campaign_vde_scoring/` abgenommen (**51 Draw Calls**, **72,5k Tris**, `3/18*` / `275 XP` Live-Scorecard) | **✅ Software v1.0-RC (`rev-05`) / ⏳ Feldtest offen** |
| **Phase 6b (`rev-06`): Fotorealismus-Pipeline (FreeCAD 1.1 + CC0 PBR + Cycles + ACES)** | Hybride Produktions-Pipeline unter `Tools/AssetPipeline/`: echte **CC0-Fotogrammetrie-PBR-Scans** (Poly Haven & ambientCG: Kalkzementputz, Ziegel, Estrich, Rohbeton, Holz, Stahl, Kupfer, Messing, VDE-Gummi, Thermoplast), **13 parametrische FreeCAD-1.1-CAD-Baugruppen** (`.FCStd` + `.STEP` + `.OBJ`), **12 Qt-Vektor-Normaufdrucke** (FI/LS-Schaltbilder, 2-Pol-Spannungsprüfer-Skala, VDE-1000V-Zange, DIN-4844-Warnschild, ESD-Matte, NYM-Mantel), **Blender-5.3-Cycles-PBR/AO-Single-Atlas-Baking** (1024/2048px, 1 Draw Call/Asset), Klemmen-Lupe-Redesign mit echten CAD-WAGO-221-Hebeln & Schraubklemmen, Nagelschellen, Türblatt mit Drückergarnitur, **ACES Filmic Tonemapping + Bloom + HDR 256px ReflectionProbe** | **42/42 Unity-Tests grün**, 7 GPU-Screenshots (`01`–`06` + `07_bauteile_werkzeuge_closeup.png`) in `TestResults/HandsOn/rev-06_2026-12-07_freecad_pbr_realism/` abgenommen (**55 Draw Calls**, `1` Directional Lightmap, `27` Probes, `HDR ReflProbe OK`) | **✅ Erledigt (`rev-06`)** |
| **Phase 7: Ausbau v1.5 (Post-Launch)** | Serienschaltung, Eltako-Stromstoßschalter, 3-phasige Unterverteilung (400 V Herdanschlussdose), VDE-0100-600-Prüfprotokoll (`R_ISO`, `Z_S`, RCD-Auslösezeit), Mehrspieler-/Lehrer-Zuschauermodus | Berufs-/Meisterschul-Edition | **⬜ Backlog** |

---

## 6. Qualitätssicherung & Abnahmekriterien (KPIs)

### 6.1 Technische KPIs (Verbindlich für jedes Release)
- **Framerate & Frame-Pacing:**
  - Smartphone (CardboardXR Stereo): **60 FPS konstant** (99th-Percentile Frametime ≤ 18 ms) über mind. **15 Minuten** am Stück dank Thermal Governor.
  - Standalone Quest 3 (OpenXR): **≥ 72 FPS** (Ziel 90 FPS) ohne ASW-Stottern.
- **Elektro-Korrektheit:** **100 % grüne NUnit-Testsuite** (`Hausinstallation.Simulation.Tests`) bei jedem Commit – kein falsches Bestehen bei N-geschaltet, fehlendem PE, offenem WAGO-Hebel oder falscher Aderfarbe.
- **Hand-Tracking-Ergonomie:** Jede Klemme & jeder WAGO-Hebel in der 3,5×-Lupe muss in < 3 Sekunden zuverlässig per Gaze+Pinch (CardboardXR), XR-Hand (Quest) und Controller/Maus bedienbar sein (Erfolgsrate > 95 % im Playtest).
- **App-Größe & Offline-Betrieb:** Gesamt-Build **< 250 MB** (inkl. ONNX-Handmodelle, ASTC-PBR-Texturen & gebackener Rohbau-Lightmaps), 100 % ohne Internetverbindung spielbar.

### 6.2 Automatisierte & Manuelle Test-Checkliste
1. **Automatisierte EditMode-Tests (`CardboardXR.Demos.Hausinstallation.Tests`):** Alle Schaltungen, Schutzorgan-Auslösungen, DIN-VDE-Regeln, Abisolierlängen-Regeln (ab Phase 3) und DIN-18015-Routing-Math.
2. **Automatisierte PlayMode-Tests:** Vollständiger Datenfluss `WallComponentView` → `ConduitCableDrawer` → `TerminalWorkbenchController` → `CircuitSolver` → `CurrentFlowVisualizer` inkl. 5-Sicherheitsregeln-Blockade unter Spannung.
3. **Geräte-Abnahme (Hardware Matrix):**
   - Windows Unity Editor (Desktop-Rohbau)
   - Android-Smartphone im 3D-gedruckten CardboardXR-Headset (ARCore Depth + MediaPipe)
   - iPhone Pro im 3D-gedruckten CardboardXR-Headset (ARKit LiDAR Mesh + Occlusion + Light Estimation + Thermal-Log)
   - Meta Quest 3 / OpenXR-Headset (Passthrough MR + gebackener VR-Rohbau + Controller-Haptik)

### 6.3 Hands-On-Test & Screenshot-Gate nach jeder Revision (Pflichtprozess)

Nach **jeder Revision** (jedem sichtbaren Code-, Shader-, Blender-Asset- oder UX-Meilenstein) wird vor dem Abschluss ein **5–10-minütiger Hands-On-Test** mit dokumentierten Screenshots durchgeführt. So werden visuelle Regressionen, Maßstabsfehler, Lesbarkeitsprobleme im Stereo-Bild und Performance-Einbrüche sofort erkannt.

#### Ablagestruktur pro Revision
```text
TestResults/HandsOn/rev-<NN>_<YYYY-MM-DD>_<Kurzname>/
  report.md                         # Ausgefülltes Revisions-Abnahmeprotokoll
  01_raum_und_licht.png             # Gesamtansicht Wand/Rohbau oder Passthrough + DIN-18015-Zonen
  02_makro_wand_und_xray.png        # Montierte Bauteile + NYM-J-Verlegung + X-Ray-Ansicht
  03_mikro_lupe_nahaufnahme.png     # 3,5x Klemmen-Lupe (PBR-Detail, WAGO-Hebel, Adern, Lesbarkeit)
  04_live_stromfluss_vde_ok.png     # FI/LS EIN, Leuchte an, Stromfluss + grüne VDE-Prüfung
  05_fehler_und_sicherheit.png      # Kurzschluss/FI-Auslösung oder N-geschaltet + Diagnosekarte
  06_perf_und_thermal_stats.png     # FPS, Draw Calls, Tris & Thermal State (Unity Stats / HUD)
```

#### Pflicht-Prüfschritte im Hands-On-Durchlauf
1. **Start & Orientierung (`01_raum_und_licht.png`):** App/Szene frisch starten, Raum-/Wandscan bzw. Rohbau laden, Maßstab und Beleuchtung prüfen (keine schwebenden Dosen, saubere Wandnormale).
2. **Makro-Montage & Kabel (`02_makro_wand_und_xray.png`):** Mindestens 1 Bauteil neu an der Wand setzen, eine NYM-J-Leitung orthogonal ziehen, X-Ray-Röntgenblick & DIN-18015-Zonen umschalten.
3. **Mikro-Verdrahtung (`03_mikro_lupe_nahaufnahme.png`):** 3,5× Klemmen-Lupe öffnen, mindestens einen WAGO-221-Hebel öffnen/schließen und Adern in L/N/PE (inkl. Werkzeugen ab Phase 3) anklemmen – auf PBR-Materialqualität, Kupfer-Sichtbarkeit und Text-Schärfe im VR-Blickfeld achten.
4. **Funktions- & VDE-Test (`04_live_stromfluss_vde_ok.png`):** FI + LS einschalten, alle Schalterstellungen durchschalten (z. B. 4/4 Wechselschaltung), `VDE prüfen` klicken und grünes Prüfergebnis dokumentieren.
5. **Negativ- & Sicherheitstest (`05_fehler_und_sicherheit.png`):** Mindestens einen kritischen Fehler absichtlich provozieren (Kurzschluss `L–N`, Erdschluss `L–PE`, N-geschaltet oder Arbeiten unter Spannung) und korrektes Auslösen + Diagnosemeldung festhalten.
6. **Performance-, Thermal- & Vorher-/Nachher-Check (`06_perf_und_thermal_stats.png`):** Unity-Stats bzw. On-Device-HUD nach mind. 5 Min. Betrieb screenshotten (Ziel: Smartphone ≥ 60 FPS / ≤ 80 Draw Calls, Quest ≥ 72 FPS) und **Shot 03** direkt mit der vorherigen Revision vergleichen (Hyper-Realismus-Fortschritt).

#### Kopiervorlage für `report.md` (pro Revision)
```markdown
# Hands-On Abnahmebericht — rev-XX (<Kurzname>)

- **Datum:** YYYY-MM-DD
- **Git-Commit / Branch:** `<hash>`
- **Unity / Blender Version:** Unity 6000.6.x / Blender 5.3
- **Getestete Plattformen:** [ ] Windows Editor | [ ] Android CardboardXR | [ ] iPhone Pro LiDAR | [ ] Quest 3 / OpenXR

## 1. Funktions- & Hands-On-Checkliste
- [ ] Automatisierte EditMode-Tests 100 % grün (`CardboardXR.Demos.Hausinstallation.Tests`)
- [ ] Makro-Wandplatzierung & NYM-J-Verlegung stabil ohne Drift
- [ ] 3,5× Klemmen-Lupe, WAGO-Hebel & Ader-Snap frustfrei bedienbar
- [ ] Positive Lektion + `VDE prüfen` bestanden
- [ ] Fehlerfall (Kurzschluss / FI / N-geschaltet / 5 Sicherheitsregeln) korrekt ausgelöst
- [ ] Visueller Vergleich zur Vor-Revision geprüft (keine Shader-/Maßstabs-Regression)

## 2. Gemessene Performance & Thermik
- **FPS (Ø / 1 % Low):** ___ / ___ FPS
- **Draw Calls / Triangles:** ___ / ___ k Tris
- **Thermal State nach 5 Min. (Mobil):** Nominal / Fair / Serious

## 3. Pflicht-Screenshots
- ![01 Raum & Licht](01_raum_und_licht.png)
- ![02 Makro & X-Ray](02_makro_wand_und_xray.png)
- ![03 Mikro 3,5x Lupe](03_mikro_lupe_nahaufnahme.png)
- ![04 Live Stromfluss & VDE OK](04_live_stromfluss_vde_ok.png)
- ![05 Fehler & Sicherheit](05_fehler_und_sicherheit.png)
- ![06 Performance & Thermal](06_perf_und_thermal_stats.png)

## 4. Befunde & Freigabe
- **Gefundene Bugs / Nacharbeiten:** (keine / Liste)
- **Status:** [ ] ✅ Freigegeben für nächste Revision  |  [ ] ❌ Nacharbeit erforderlich
```

---

## 7. Risiken & Gegenmaßnahmen

| Risiko | Auswirkung | Gegenmaßnahme im Design |
| :--- | :--- | :--- |
| **Smartphone-Überhitzung durch Hyper-Realismus + SLAM + KI** | OS drosselt FPS → Motion Sickness | Strikte Draw-Call/Tri-Budgets, gepackte `MaskMap`-Texturen, gebackene VR-Lightmaps, LiDAR-Scan-Pause in der 3,5×-Lupe, 4-stufiger Thermal Governor + optionaler MagSafe-Peltier-Kühler |
| **Fummeliges Verdrahten bei 68°-Handykamera-FOV** | Frustration beim Klemmen kleiner WAGO-Ports | **2-Ebenen-UX** (3,5× schwebende Klemmen-Lupe im 45 cm Sweet-Spot + Magnet-Fangradius + Freeze bei Handverlust) |
| **iOS-Build-Hürde auf Windows-PC** | Kein direktes Xcode-Signing auf Windows | Android & Quest 3 direkt lokal auf Windows entwickeln/testen; iOS `.ipa` über die vorhandene GitHub-Actions-`macos-latest`-Pipeline oder Mac/Cloud-Build erzeugen |
| **Unterschiedliche XR-Loader (AR Foundation vs. OpenXR)** | Konflikte in einem Build | Saubere Unity-6-Build-Profiles (`CARDBOARD_XR` vs. `STANDALONE_OPENXR`) + 100 % entkoppelte `IXRPlatformAdapter`-/`ISpatialWallService`-Schicht |
