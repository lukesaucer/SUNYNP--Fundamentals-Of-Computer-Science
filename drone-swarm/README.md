# Unity Drone Swarm Controller

A comprehensive drone swarm system for Unity featuring intelligent swarm behavior, target detection, pathfinding, and coordinated attacks.

## Documentation

| Document | Description |
|----------|-------------|
| [README.md](README.md) | Project overview and features (this file) |
| [QUICKSTART.md](QUICKSTART.md) | 5-minute setup guide |
| [ARCHITECTURE.md](ARCHITECTURE.md) | System architecture and algorithm documentation |
| [CLAUDE.md](CLAUDE.md) | AI assistant context for code modifications |
| [project_setup_guide.md](project_setup_guide.md) | Detailed installation instructions |

## System Architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│                      DRONE SWARM SYSTEM                             │
├─────────────────────────────────────────────────────────────────────┤
│  DroneSwarmManager (1 per scene)                                    │
│  ├── Swarm spawning & lifecycle management                          │
│  ├── Global pheromone grid (ACO pathfinding)                        │
│  ├── Search pattern generation                                      │
│  ├── Attack wave coordination                                       │
│  └── Flocking behavior (separation, alignment, cohesion)            │
│                                                                     │
│  Individual Drone Components:                                       │
│  ├── DroneMovement ─────────── Physics-based flight                 │
│  ├── DroneAIController ─────── Navigation & obstacle avoidance      │
│  ├── DroneMissionSystem ────── State machine (7 states)             │
│  ├── DroneTargetTracker ────── Multi-stage target detection         │
│  ├── DroneACOSystem ────────── Ant Colony Optimization paths        │
│  ├── DroneSwarmCollisionAvoidance ── Drone-to-drone avoidance       │
│  └── DroneExplosionController ─ Attack execution                    │
│                                                                     │
│  Enemy System:                                                      │
│  ├── LeopardTankController ─── Enemy AI & health                    │
│  └── TankDroneDetector ─────── Incoming drone detection             │
└─────────────────────────────────────────────────────────────────────┘
```

## Features

### Core Drone System
- **Physics-based movement** with realistic drone controls (pitch, roll, yaw, throttle)
- **AI-controlled navigation** with obstacle avoidance and terrain following
- **Customizable movement parameters** via ScriptableObject configurations
- **Audio and visual effects** including propeller animations and collision sparks

### Swarm Intelligence
- **Flocking behavior** (separation, alignment, cohesion)
- **Coordinated search patterns** with automatic area coverage
- **Target sharing** between drones with priority-based coordination
- **Collision avoidance** between swarm members
- **Formation flying** and attack coordination

### Advanced Pathfinding
- **Ant Colony Optimization (ACO)** for intelligent path planning
- **Pheromone-based navigation** with trail following
- **Forest navigation** with no-fly zone avoidance
- **Dynamic waypoint systems** with patrol routes

> **Algorithm Details**: See [ARCHITECTURE.md](ARCHITECTURE.md) for detailed pseudocode and parameter explanations for all algorithms.

### Mission System
- **State-based AI** (Idle, Patrolling, Searching, Pursuing, Attacking, Returning, Disabled)
- **Target detection and tracking** with confirmation system
- **Attack coordination** with wave-based assault patterns
- **Explosion mechanics** with area-of-effect damage

### Visualization & Debugging
- **Real-time swarm visualization** with connection lines and state indicators
- **Gizmo-based debugging** for paths, detection ranges, and formations
- **Input visualization** for manual control
- **Comprehensive logging** system

## 🚁 Key Components

### Core Scripts
- `DroneMovement.cs` - Physics-based drone movement system
- `DroneAIController.cs` - AI navigation and obstacle avoidance
- `DroneMissionSystem.cs` - State machine for drone missions
- `DroneSwarmManager.cs` - Central swarm coordination

### Swarm Behavior
- `DroneSwarmCollisionAvoidance.cs` - Inter-drone collision prevention
- `DroneTargetSharing.cs` - Information sharing between drones
- `DroneACOSystem.cs` - Ant Colony Optimization pathfinding
- `AutoPatrolSystem.cs` - Automated patrol route generation

### Specialized Systems
- `DroneTargetTracker.cs` - Target detection with confirmation
- `DroneExplosionController.cs` - Explosion mechanics and effects
- `ForestPathManager.cs` - Complex terrain navigation
- `InputManager.cs` - Player input handling

## 🎯 Target Detection

The system can detect and attack targets tagged as "LeopardTank" with:
- **Multi-stage detection** (detection → confirmation → attack)
- **Line of sight verification** (optional)
- **Distance-based state transitions**
- **Emergency fallback detection** systems

## 🗺️ Navigation Features

### Pathfinding
- **ACO-based route optimization** with pheromone trails
- **Dynamic obstacle avoidance** including terrain and no-fly zones
- **Multi-layered path planning** with waypoint systems

### Formation Control
- **Flocking algorithms** for natural group movement
- **Attack formations** with spacing control
- **Priority-based yielding** to prevent conflicts

## 🎮 Controls

### Manual Control (when InputManager is active):
- **Pitch**: Forward/Backward movement
- **Roll**: Left/Right movement  
- **Yaw**: Rotation
- **Throttle**: Up/Down movement

### Debug Controls:
- **F**: Force attack on nearest tank
- **X**: Force explosion
- **Z**: Toggle auto-detection
- **E**: Test explosion (ForceTankDetection)
- **Space**: Start search pattern (SwarmManager)

## Quick Start

> **Want to get running in 5 minutes?** See [QUICKSTART.md](QUICKSTART.md) for the fastest setup path.

### Automated Setup (Recommended)

The easiest way to get started is using the automated setup scripts:

**Linux/macOS:**
```bash
git clone <your-repo-url>
cd drone-swarm
./scripts/setup.sh
```

**Windows (PowerShell):**
```powershell
git clone <your-repo-url>
cd drone-swarm
.\scripts\setup.ps1
```

**Windows (Command Prompt):**
```cmd
git clone <your-repo-url>
cd drone-swarm
scripts\setup.bat
```

The setup script will:
1. Check for Git installation (auto-install if missing)
2. Check for Unity Hub installation (auto-install if missing)
3. Check for Unity 6000.0.36f1 (prompt to install if missing)
4. Validate the project structure
5. Optionally open the project in Unity (`--open` flag)

**Setup Options:**
| Option | Description |
|--------|-------------|
| `--help` | Show help message |
| `--check` | Only check prerequisites (don't install) |
| `--open` | Open project in Unity after setup |
| `--skip-install` | Skip auto-installation prompts |

### Manual Setup

If you prefer manual installation:

#### Prerequisites
- Unity 6000.0.36f1 (or compatible version)
- Git (for cloning the repository)

#### Installation
1. **Clone the repository**:
   ```bash
   git clone <your-repo-url>
   cd drone-swarm
   ```

2. **Open in Unity**:
   - Open Unity Hub
   - Click "Open" and select the project folder
   - Unity will automatically import packages and setup the project

3. **Verify setup**:
   - All scripts should compile without errors
   - The project should open to the main scene

### First Run
1. Open the **TerrainDemoScene** in `Assets/Terrain/Scenes/`
2. Locate the **SwarmManager** in the scene
3. Press Play to see the drone swarm in action!
4. Press **F** to force an attack on the nearest tank

## Building the Project

Use the build scripts to create standalone executables:

**Linux/macOS:**
```bash
./scripts/build.sh --linux          # Build for Linux
./scripts/build.sh --windows        # Build for Windows
./scripts/build.sh --mac            # Build for macOS
./scripts/build.sh --all            # Build for all platforms
./scripts/build.sh --all --clean    # Clean and rebuild all
```

**Windows (PowerShell):**
```powershell
.\scripts\build.ps1 -Linux          # Build for Linux
.\scripts\build.ps1 -Windows        # Build for Windows
.\scripts\build.ps1 -Mac            # Build for macOS
.\scripts\build.ps1 -All            # Build for all platforms
.\scripts\build.ps1 -All -Clean     # Clean and rebuild all
```

**Build Options:**
| Option | Description |
|--------|-------------|
| `--windows` / `-Windows` | Build for Windows (StandaloneWindows64) |
| `--mac` / `-Mac` | Build for macOS (StandaloneOSX) |
| `--linux` / `-Linux` | Build for Linux (StandaloneLinux64) |
| `--all` / `-All` | Build for all platforms |
| `--clean` / `-Clean` | Clean build directory before building |
| `--dev` / `-Dev` | Development build (enables debugging) |

Build outputs are placed in the `Builds/` directory.

You can also build from within Unity using the **Build** menu:
- `Build > Build Windows`
- `Build > Build macOS`
- `Build > Build Linux`
- `Build > Build All Platforms`

## ⚙️ Detailed Setup Instructions

### Project Structure
The project is ready to use out of the box, but for customization:

1. **Core prefabs are located in**:
   - Drone prefabs: `Assets/Packages/DroneController/Prefabs/`
   - Tank prefabs: `Assets/Leopard Tank/`

2. **Main scenes**:
   - `Assets/Other/BaseTerrain.unity` - Main demo scene
   - `Assets/Terrain/Scenes/TerrainDemoScene.unity` - Advanced terrain scene

3. **Key components (already configured)**:
   - DroneMovement
   - DroneAIController  
   - DroneMissionSystem
   - DroneTargetTracker
   - DroneExplosionController

### Configuration
1. **SwarmManager settings**:
   - Already configured in the scene
   - Drone prefab assigned
   - Target detection set for "LeopardTank" tags

2. **ScriptableObject assets**:
   - Pre-configured in `Assets/Packages/DroneController/Data/`
   - Movement parameters optimized for demo

### Troubleshooting

| Problem | Solution |
|---------|----------|
| Missing references | Right-click Assets folder → Reimport All |
| Compilation errors | Verify Unity version is 2021.3+ |
| Input not working | Install Input System via Package Manager |
| Drones don't move | Check SwarmManager has Drone Prefab assigned |
| Pink/magenta materials | Edit → Rendering → Materials → Convert to URP |
| "Missing script" errors | Reimport All, verify namespace `DroneController` |
| No tank in scene | Ensure a GameObject is tagged `LeopardTank` |
| Drones ignore target | Check `targetTag` matches on DroneTargetTracker |

> **More help**: See [QUICKSTART.md](QUICKSTART.md) for common first-run issues.

## 🔧 Configuration

### Swarm Settings
- **Swarm size**: Number of drones
- **Search patterns**: Spiral vs targeted search
- **Attack coordination**: Wave-based assault parameters
- **Flocking behavior**: Separation, alignment, cohesion weights

### Individual Drone Settings
- **Movement parameters**: Speed, agility, force values
- **Detection range**: Target acquisition distance
- **Attack behavior**: Explosion timing and effects

## Performance Considerations

- **Efficient collision detection** with cached results
- **Staggered updates** to prevent frame spikes
- **LOD system** for distant drone processing
- **Optimized pathfinding** with grid-based ACO

### Performance Tuning Guide

| Setting | Location | Effect |
|---------|----------|--------|
| Swarm Size | SwarmManager | Lower = better performance |
| framesToSkip | DroneSwarmCollisionAvoidance | Higher = less collision checks |
| gridCellSize | DroneACOSystem | Larger = fewer pheromone cells |
| neighborRadius | DroneSwarmManager | Smaller = fewer flocking calculations |
| Detection interval | DroneTargetTracker | Higher = less frequent detection |

**Recommended for large swarms (50+ drones)**:
- Set `framesToSkip = 10` on collision avoidance
- Increase `gridCellSize` to 15-20m
- Reduce `neighborRadius` to 5m

## 🐛 Debugging

The system includes extensive debugging features:
- **Visual gizmos** for all major systems
- **State logging** with detailed status reports  
- **Performance monitoring** with frame-distributed updates
- **Error handling** with fallback behaviors

## License

[Add your license here]

## Contributing

Contributions are welcome! Please:
1. Fork the repository
2. Create a feature branch
3. Follow the code conventions in [CLAUDE.md](CLAUDE.md)
4. Submit a pull request

## Support

[Add contact information here]

---

## Further Reading

- [QUICKSTART.md](QUICKSTART.md) - Get running in 5 minutes
- [ARCHITECTURE.md](ARCHITECTURE.md) - Algorithm documentation with pseudocode
- [CLAUDE.md](CLAUDE.md) - Code conventions and modification patterns
- [project_setup_guide.md](project_setup_guide.md) - Detailed setup instructions

**Requirements**: Unity 6000.0.36f1 (Unity 6), Input System package for manual controls.