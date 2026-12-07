# 🔥 HoloBridge Space-Peel — IEEE VR 2027 3DUI Contest
> **"Beyond Shared Reality: 3D User Interfaces for Shared Spatial Interaction"**

[![Live Interactive Demo](https://img.shields.io/badge/Live%20Interactive%20Demo-Launch%20Now-00f0ff?style=for-the-badge&logo=three.js&logoColor=white)](https://borni12.github.io/HOLOBRIDGE-VR/)

**🌐 Live Demo URL:** **https://borni12.github.io/HOLOBRIDGE-VR/**  
**🎬 Walkthrough Videos (English & Bangla):** **https://borni12.github.io/HOLOBRIDGE-VR/videos.html**  
**📄 IEEE VGTC 2-Page Paper:** [`paper/HoloBridge_3DUI_2027.tex`](paper/HoloBridge_3DUI_2027.tex)

---

## 🎯 Core 3DUI Innovation: The 3-Step Space-Peel + 4D Fire Loop
1. **Embodied Space-Peel (PCDD + Origami Unfold):**  
   The **VR Responder** moves a glowing cyan **3D Tracked Hand**. When the **Desktop/Mobile Commander** taps or clicks anywhere on the 3-story building, `pcdd.js` scores all internal rescue targets (`F1: Main Breaker`, `F2: Gas Shutoff Valve`, `F2: Trapped Survivor`, `F3: Roof Vent Control`) by ray alignment and proximity to the **VR Hand**, automatically **hinges open (`105°`)** occluding outer walls like an origami pop-up book, and connects Hand → Target with a **Partner-Context Laser Beam**.
2. **4D Future Fire-Spread Scrubbing (`t = 0.0` to `10.0` min):**  
   The Commander scrubs the **Future Time Slider** across 15 deterministic fire-spread nodes (starting at `Floor 1 Kitchen` at `t = 0`) and positions a glowing cyan **Holographic Rescue Barrier / Safe Route Ghost**.
3. **Consent-Based Commit & Re-Fold:**  
   The VR Responder clicks **`[Accept Route]`** (or `Space` / VR Trigger): the Ghost snaps to emerald green (`#00ff9d`), triggers an expanding pulse ring, **blocks future fire spread past the barrier**, and **folds all peeled walls smoothly shut (`0°`)**.

---

## 🏗️ Dual-Mode Architecture
```
HOLOBRIDGE-VR/
├── package.json        # Express + Socket.io dependencies
├── server.js           # Optional Node.js multi-device LAN sync server (port 3000)
└── docs/               # Static GitHub Pages frontend (ES Modules + Three.js r170)
    ├── index.html      # Launcher + Split-Screen / VR / Commander views
    ├── css/style.css   # Responsive 100dvh glassmorphic dark-ops UI (Desktop & Mobile)
    └── js/
        ├── sync.js     # Auto-detects Socket.io vs BroadcastChannel('holobridge-sync')
        ├── scene.js    # 3-story building, 12 hinged walls, 4 targets, 15 fire nodes
        ├── pcdd.js     # PCDD proximity scorer + wall occlusion detector
        └── app.js      # Split-Screen, Desktop/Mobile Touch, and WebXR controller
```

- **GitHub Pages Static Mode (Zero Backend):** Automatically uses `BroadcastChannel('holobridge-sync')` + in-memory state so Split-Screen Solo Demo, Desktop, Mobile Touch, and WebXR modes run with **zero console errors**.
- **Local Multi-Device LAN Mode:** `server.js` serves `docs/` and syncs PC + Meta Quest + Phone in real time over **Socket.io**.

---

## 📱 Controls Across All Platforms
| Platform | Controls |
| :--- | :--- |
| **Split-Screen Solo Demo** | Left/Top = VR Responder (`W/A/S/D/Q/E` or Touch D-Pad + `[Accept Route]`), Right/Bottom = Commander (Tap building + Time Slider + Ghost Barrier) |
| **Desktop & Mobile Touch** | 1-finger orbit, 2-finger pinch/pan, tap building to Space-Peel, drag Time Slider, nudge Ghost Barrier |
| **VR Headset (WebXR)** | Click **VR Responder View** → **Enter VR** (`VRButton`), use controller trigger to Accept Route |

---

## 🛠️ Local Multi-Device Setup (Optional Node.js Server)
```bash
npm install
npm start
# Open http://localhost:3000 on PC, Phone, and Meta Quest Browser
```
