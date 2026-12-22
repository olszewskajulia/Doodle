# Doodle — Sunberry Clearing (Cozy Creature Farm Sim)

A cozy 3D farming simulation built in Unity 6 (C#, URP) with an **embedded KRAFTON Raon-1-nano LLM** powering two command-only companion creatures (**Droplet** & **Sproutling**) and an interactive tutorial mentor (**Guide Rowan**).

Full Game Design Document: [`docs/GDD.md`](docs/GDD.md).

## Tech Stack

- **Engine:** Unity `6000.2.7f2` (Universal Render Pipeline — URP `17.2.0`)
- **Platform:** PC Desktop (Windows / macOS)
- **Embedded AI:** KRAFTON `Raon-1-nano` (`Q4_K_M` GGUF) served locally in-process via `EmbeddedRaonHost` + bundled `llama-server` (`krafton-ai/llama.cpp:raon-1-nano`) — **zero external installation needed!**
- **Core Packages:** URP, Cinemachine `3.1.8`, AI Navigation `2.0.9`, Input System `1.14.2`, uGUI / TextMeshPro

## Phase 1 Vertical Slice

- **Sunlit 3D Clearing:** Stylized low-poly cel-shaded clearing (`Doodle/CozyToon` + `Doodle/CozyGradientSky` + URP Volume).
- **4×3 Farm Grid (`FarmGrid` / `FarmPlot`):** `Empty → Tilled → Planted → Watered → Ripe Sunberries`.
- **Command-Only Companion Creatures (KRAFTON Raon-1-nano):** Neither creature farms on its own — both wait peacefully in place until you walk up, open chat, and give them an order!
  - **Droplet (Water Companion):** Waters dry planted plots on command (`water_nearest`, `water_all`, `water_plot`, `follow_player`, `goto_chest`, `goto_guide`, `rest`, `celebrate`).
  - **Sproutling (Planting & Harvest Companion):** Plants seeds on tilled/empty plots and harvests ripe Sunberries straight into the wooden Storage Chest on command (`plant_nearest`, `plant_all`, `plant_plot`, `harvest_nearest`, `harvest_all`, `tend_all`, `follow_player`, `goto_chest`, `goto_guide`, `rest`, `celebrate`).
- **Interactive Tutorial Guide (`Guide Rowan`):** Walk up and ask anything about controls, farming, the storage chest, or commanding Droplet and Sproutling — aware of your real-time farm progress.
- **Controls:**
  - `WASD` / Arrow keys — Move
  - `E` / `Space` / Left Click — Till, plant, water, harvest, store crops in chest, or talk when near Droplet / Sproutling / Guide Rowan
  - `T` — Open multi-turn chat with a nearby character
  - `Esc` — Close chat / Pause, audio sliders (`MusicVol` / `SFXVol`), and embedded Raon status

## Fresh Git Clone Setup (Embedded Raon Bundle)

The ~2 GB GGUF weights and native `llama-server` binaries live in `Assets/StreamingAssets/Raon/` (excluded via `.gitignore`). To install them on a fresh clone:

```powershell
.\scripts\install-embedded-raon.ps1
```
