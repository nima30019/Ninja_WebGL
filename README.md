# NinjaSlice WebGL

3D WebGL Arcade Slicing Game built with Unity 6 (`6000.3.21f1`) in **1920×1080 Landscape**, optimized for web delivery (Blender Cycles-baked low-poly 3D coins, Crunch-compressed textures, IL2CPP `OptimizeSize`, Brotli + Decompression Fallback).

## Play Online (GitHub Pages)
Enable **Settings → Pages → Build and deployment → Source: Deploy from a branch → `main` / `/docs`**.

## Project Structure
- `Assets/Scenes/`: `HomeScene.unity`, `GameScene.unity`, `EndGameScene.unity`
- `Assets/Scripts/`: `Core/`, `Gameplay/`, `UI/`
- `Assets/Models/Coins/Optimized/`: Decimated low-poly meshes + baked textures
- `BlenderSources/`: Original + optimized `.blend` files with packed baked textures
- `docs/`: Production WebGL build (`~12.8 MB` compressed download)
