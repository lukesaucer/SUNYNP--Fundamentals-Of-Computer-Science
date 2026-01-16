# Unity Drone Swarm Controller - Setup Guide

## 🔧 System Requirements

### Unity Version
- **Minimum**: Unity 2021.3.0f1 LTS
- **Recommended**: Unity 2022.3.12f1 LTS or newer
- **Tested On**: 2021.3.15f1, 2022.3.12f1, 2023.1.5f1

### Platform Support
- **Windows**: ✅ Tested
- **macOS**: ✅ Compatible 
- **Linux**: ✅ Compatible
- **Mobile**: ⚠️ Performance dependent

## 📦 Required Packages

The following packages will be automatically installed when you open the project:

### Core Dependencies
- **Input System** (com.unity.inputsystem): For drone controls
- **TextMeshPro** (com.unity.textmeshpro): For UI elements
- **Timeline** (com.unity.timeline): For cutscenes/effects

### Unity Modules Required
- Physics (for drone movement and collisions)
- Audio (for sound effects)
- Particle System (for explosion effects)
- AI Navigation (for pathfinding)

## 🚀 Setup Instructions

### 1. Clone the Repository
```bash
git clone https://github.com/yourusername/DroneSwarmController.git
cd DroneSwarmController
```

### 2. Open in Unity
1. Open Unity Hub
2. Click "Open" → "Add project from disk"
3. Navigate to the cloned folder
4. Select the project folder
5. Unity will automatically:
   - Install required packages
   - Import all assets
   - Configure project settings

### 3. First-Time Setup Checklist

#### A. Verify Project Settings
- **File → Build Settings → Player Settings**
- **Configuration**: Master or Release
- **Scripting Backend**: IL2CPP (for better performance)
- **Api Compatibility Level**: .NET Standard 2.1

#### B. Input System Setup
1. **Edit → Project Settings → XR Plug-in Management → Input System Package**
2. Set to "Input System Package (New)" 
3. Restart Unity if prompted

#### C. Physics Settings
1. **Edit → Project Settings → Physics**
2. Verify **Default Solver Iterations**: 6
3. **Default Solver Velocity Iterations**: 1
4. **Sleep Threshold**: 0.005
5. **Default Contact Offset**: 0.01

#### D. Tag Setup
Create these tags in **Edit → Project Settings → Tags and Layers**:
- `LeopardTank` (for target detection)
- `NoFlyZone` (for restricted areas)
- `Drone` (for drone identification)

#### E. Layer Setup
Create these layers:
- Layer 8: `Terrain`
- Layer 9: `Obstacles` 
- Layer 10: `NoFlyZone`
- Layer 11: `Drones`
- Layer 12: `Targets`

### 4. Scene Setup

#### A. Create Basic Scene
1. **File → New Scene → 3D Core**
2. Save as `DroneSwarmDemo`

#### B. Essential GameObjects
Create these GameObjects in your scene:

```
Scene Hierarchy:
├── Main Camera
├── Directional Light
├── DroneSwarmManager (empty GameObject)
│   ├── DroneSwarmCoordinator
│   └── DroneSwarmVisualizer
├── Environment/
│   ├── Terrain (with Terrain component)
│   ├── Obstacles (various colliders)
│   └── NoFlyZones (with NoFlyZone layer)
├── Targets/
│   └── LeopardTank (tagged "LeopardTank")
└── UI/
    ├── Canvas
    └── InputVisualizer
```

### 5. Prefab Creation

#### A. Create Drone Prefab
1. Create empty GameObject named "Drone"
2. Add these components in order:
   ```
   - Rigidbody
     ├── Mass: 1
     ├── Drag: 0.1
     ├── Angular Drag: 5
     └── Use Gravity: false
   
   - Capsule Collider
     ├── Center: (0, 0, 0)
     ├── Radius: 0.5
     └── Height: 1
   
   - DroneMovement
   - DroneAIController  
   - DroneMissionSystem
   - DroneTargetTracker
   - DroneExplosionController
   - DroneIdentifier
   - DroneSwarmCollisionAvoidance
   - DroneTargetSharing
   - DroneACOSystem
   - AudioController
   - PropellerMovement
   ```

3. Create child GameObjects for visuals:
   ```
   Drone/
   ├── Model (your 3D model)
   ├── Propellers/
   │   ├── Propeller1
   │   ├── Propeller2  
   │   ├── Propeller3
   │   └── Propeller4
   └── Audio/
       └── AudioSource
   ```

4. Save as prefab in `Assets/Prefabs/`

#### B. Create ScriptableObject Assets
1. **Right-click in Project → Create → DroneController**
2. Create and configure:
   - **DroneMovementData**: Movement parameters
   - **CameraMovementData**: Camera following settings

### 6. Configuration

#### A. DroneSwarmManager Setup
```csharp
// Required settings:
- Drone Prefab: Assign your drone prefab
- Swarm Size: 5-20 (depending on performance)
- Base Location: Create empty GameObject as spawn point
- Target To Hunt: Assign your tank GameObject
- Search Area Radius: 100-200
- Use Coordinated Search: true
- Use ACO: true
```

#### B. Performance Optimization
```csharp
// For better performance on lower-end systems:
- Reduce swarm size to 5-10 drones
- Decrease detection radius in DroneTargetTracker
- Lower pathfinding update rates
- Reduce particle effects quality
```

## 🔍 Troubleshooting

### Common Issues

#### "Input System package not found"
**Solution**: 
1. Window → Package Manager
2. Unity Registry → Input System → Install
3. Restart Unity

#### "Missing Script" errors
**Solution**:
1. Check all scripts are in correct folders
2. Reimport scripts: Right-click → Reimport
3. Check for compilation errors in Console

#### Drones not moving
**Solution**:
1. Verify Rigidbody settings (Use Gravity = false)
2. Check DroneMovementData asset is assigned
3. Ensure InputManager is in scene or AI mode is active

#### Target not detected
**Solution**:
1. Verify target has "LeopardTank" tag
2. Check target is on correct layer (Targets)
3. Increase detection radius in DroneTargetTracker

### Performance Issues

#### Low FPS with large swarms
**Solutions**:
1. Reduce swarm size
2. Increase detection intervals
3. Use LOD system for distant drones
4. Disable expensive visual effects

#### Memory usage growing over time
**Solutions**:
1. Check for object pooling in explosion effects
2. Verify temporary GameObjects are destroyed
3. Clear pheromone caches periodically

## 🧪 Testing

### Verification Steps
1. **Basic Movement**: Drones should hover and respond to input
2. **Swarm Behavior**: Drones should flock and avoid collisions
3. **Target Detection**: Drones should find and attack targets
4. **Pathfinding**: Drones should navigate around obstacles
5. **Coordination**: Multiple drones should coordinate attacks

### Test Scenes
Create test scenes for:
- Single drone movement testing
- Small swarm behavior (3-5 drones)
- Large swarm performance (10+ drones)
- Complex environment navigation
- Target detection and attack scenarios

## 📊 Performance Benchmarks

### Recommended System Specs

#### Minimum (30+ FPS with 5 drones):
- CPU: Intel i5-8400 / AMD Ryzen 5 2600
- RAM: 8GB
- GPU: GTX 1060 / RX 580

#### Recommended (60+ FPS with 15 drones):
- CPU: Intel i7-10700K / AMD Ryzen 7 3700X
- RAM: 16GB
- GPU: RTX 3060 / RX 6600 XT

## 🔄 Version Migration

### From Unity 2021.3 to 2022.3+
1. Open project in new Unity version
2. Allow Unity to upgrade project
3. Check for API deprecation warnings
4. Test all major systems
5. Update README with new tested version

### Future Unity Versions
The project should be compatible with future Unity LTS versions due to:
- Use of standard Unity APIs
- No deprecated features
- Modular script architecture
- Comprehensive error handling

## 📋 Pre-commit Checklist
Before committing changes:
- [ ] All scripts compile without errors
- [ ] Test scene loads and runs
- [ ] Performance is acceptable
- [ ] Documentation is updated
- [ ] Version numbers are incremented