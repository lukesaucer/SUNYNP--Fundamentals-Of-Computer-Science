# Drone Swarm - Quick Start Guide

Get the drone swarm simulation running in under 5 minutes.

## Prerequisites Checklist

- [ ] Unity 2022.3.12f1 LTS (recommended) or Unity 2021.3+
- [ ] Git installed
- [ ] 4GB+ free disk space

## 1. Clone & Open (2 minutes)

```bash
# Clone the repository
git clone <your-repo-url>
cd drone-swarm
```

Open in Unity:
1. Launch **Unity Hub**
2. Click **Open** (or Add)
3. Navigate to the `drone-swarm` folder
4. Select the folder and click **Open**
5. Wait for Unity to import assets (first time takes ~2-3 minutes)

## 2. Open the Demo Scene (30 seconds)

In Unity:
1. Go to **Project** panel
2. Navigate to `Assets/Other/`
3. Double-click **BaseTerrain.unity**

## 3. Run the Simulation (10 seconds)

1. Click the **Play** button (or press `Ctrl+P`)
2. Watch the drone swarm in action!

The swarm will:
- Spawn and form up
- Begin patrolling the area
- Detect and attack the Leopard tank target

## Debug Controls

| Key | Action |
|-----|--------|
| **F** | Force attack on nearest tank |
| **X** | Force explosion (destroys drone) |
| **Z** | Toggle auto-detection |
| **E** | Test explosion effect |
| **Space** | Start search pattern |

## Scene View Tips

While playing, switch to **Scene** view to see:
- Detection ranges (colored spheres)
- Pheromone trails (cyan cubes)
- Attack connections (red lines)
- Swarm connections (green/yellow lines)

Enable **Gizmos** in the Scene view toolbar if they're not visible.

## Key GameObjects in Scene

| GameObject | Purpose |
|------------|---------|
| **SwarmManager** | Controls the entire drone swarm |
| **LeopardTank** | The target for drones to attack |
| **Terrain** | The flying area |

## Quick Configuration

### Adjust Swarm Size

1. Select **SwarmManager** in Hierarchy
2. In Inspector, find **Swarm Settings**
3. Change **Swarm Size** (default: 10)
4. Press Play again

### Adjust Difficulty

In **SwarmManager** Inspector:

| Setting | Effect |
|---------|--------|
| `Attack Range` | How close drones get before exploding |
| `Detection Range` | How far drones can detect targets |
| `Swarm Speed` | Overall swarm movement speed |

## Alternative Scenes

| Scene | Location | Description |
|-------|----------|-------------|
| **BaseTerrain** | `Assets/Other/` | Main demo (recommended) |
| **TerrainDemoScene** | `Assets/Terrain/Scenes/` | Advanced terrain |
| **Drone-Buzzer** | `Assets/Packages/DroneController/Scenes/` | Single drone test |
| **Drone-Phantom** | `Assets/Packages/DroneController/Scenes/` | Single drone variant |

## Common First-Run Issues

### Issue: "Missing script" errors
**Fix**: Right-click `Assets` folder -> Reimport All

### Issue: Drones don't move
**Fix**:
1. Check SwarmManager has a **Drone Prefab** assigned
2. Verify **Swarm Size** > 0
3. Check Console for errors

### Issue: No tank in scene
**Fix**: Ensure the scene has a GameObject tagged `LeopardTank`

### Issue: Input not working
**Fix**: Install Input System package:
1. Window -> Package Manager
2. Search "Input System"
3. Click Install

### Issue: Pink/magenta materials
**Fix**:
1. Edit -> Rendering -> Materials -> Convert Built-in to URP

## What's Next?

- Read [ARCHITECTURE.md](ARCHITECTURE.md) for algorithm details
- Read [README.md](README.md) for full documentation
- Explore the `DroneSwarmManager` settings in the Inspector
- Try adding more tanks to the scene

## File Structure Quick Reference

```
drone-swarm/
├── Assets/
│   ├── Other/
│   │   └── BaseTerrain.unity     <- START HERE
│   ├── Packages/DroneController/
│   │   ├── Scripts/              <- All drone code
│   │   └── Prefabs/              <- Drone prefabs
│   └── Leopard Tank/             <- Enemy tank
├── README.md                      <- Full docs
├── ARCHITECTURE.md                <- Algorithm docs
└── QUICKSTART.md                  <- This file
```

---

**Total setup time: ~5 minutes**

For detailed documentation, see [README.md](README.md) and [ARCHITECTURE.md](ARCHITECTURE.md).
