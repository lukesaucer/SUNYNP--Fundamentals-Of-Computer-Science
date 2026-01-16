# Project: Unity Drone Swarm Controller

## Project Context

This is a Unity-based drone swarm simulation featuring:
- Intelligent swarm AI with flocking behavior
- Ant Colony Optimization (ACO) pathfinding
- Multi-stage target detection and attack coordination
- Physics-based drone movement

**Unity Version**: 2022.3.12f1 LTS (recommended)
**Namespace**: `DroneController`

## Key Terminology

| Term | Definition |
|------|------------|
| **Swarm** | Collection of drones managed by DroneSwarmManager |
| **Flocking** | Reynolds' Boids algorithm (separation, alignment, cohesion) |
| **ACO** | Ant Colony Optimization - pheromone-based pathfinding |
| **Pheromone Grid** | Dictionary<Vector2Int, float> mapping world positions to pheromone strength |
| **Mission State** | One of: Idle, Patrolling, Searching, Pursuing, Attacking, Returning, Disabled |
| **Attack Wave** | Coordinated group of drones sent to attack simultaneously |

## Critical Files

### Core Coordinators (modify with care)
- `Assets/Packages/DroneController/Scripts/Controllers/DroneSwarmManager.cs` - Central swarm coordination (1,700 lines)
- `Assets/Packages/DroneController/Scripts/Controllers/DroneMissionSystem.cs` - State machine (941 lines)
- `Assets/Packages/DroneController/Scripts/Controllers/DroneACOSystem.cs` - ACO pathfinding (672 lines)

### Movement & Navigation
- `Assets/Packages/DroneController/Scripts/Controllers/DroneMovement.cs` - Physics controls
- `Assets/Packages/DroneController/Scripts/Controllers/DroneAIController.cs` - AI navigation
- `Assets/Packages/DroneController/Scripts/Controllers/AutoPatrolSystem.cs` - Patrol generation (1,530 lines)

### Target & Attack
- `Assets/Packages/DroneController/Scripts/Controllers/DroneTargetTracker.cs` - Target detection
- `Assets/Packages/DroneController/Scripts/Controllers/DroneExplosionController.cs` - Attack execution

## Code Conventions

### Component Organization
```csharp
public class ExampleController : MonoBehaviour
{
    // ============================================================
    // SECTION: [Section Name]
    // Purpose: [Brief description]
    // ============================================================

    [Header("Section Name")]
    [Tooltip("Description for Inspector")]
    public float configValue = 1.0f;

    // Private fields grouped by purpose
    private Rigidbody _rigidbody;
    private DroneIdentifier _identifier;
}
```

### Event Pattern
```csharp
// Delegates defined in class
public delegate void TargetEventHandler(Transform target, Vector3 position);

// Events follow On[Event] naming
public event TargetEventHandler OnTargetDetected;
public event TargetEventHandler OnTargetLost;
public event TargetEventHandler OnTargetConfirmed;
```

### State Machine Pattern
- States defined as enums: `DroneMissionState`, `SwarmState`
- State processing via switch statements in Update()
- State changes via dedicated `ChangeState()` method
- State transitions fire events for observers

## Common Modification Patterns

### Adding a New Drone Behavior

1. Add state to `DroneMissionState` enum (if needed)
2. Add processing method `ProcessNewState()` in DroneMissionSystem
3. Add case to Update() switch statement
4. Handle state entry in `ChangeState()` method
5. Subscribe to relevant events

### Modifying Flocking Weights

In DroneSwarmManager Inspector:
- `separationWeight` - How strongly drones avoid each other
- `alignmentWeight` - How strongly drones match velocity
- `cohesionWeight` - How strongly drones group together

### Adding New Detection Targets

1. Create GameObject with unique tag (e.g., "NewTarget")
2. In DroneTargetTracker, set `targetTag = "NewTarget"`
3. Or use `AssignTarget(Transform)` at runtime

### Modifying Pheromone Behavior

In DroneSwarmManager:
- `pheromoneStrength` - Base deposit amount
- `pheromoneDecayRate` - How fast trails fade
- `pheromoneInfluence` - Path selection weight

## Testing Procedures

### Quick Test
1. Open `Assets/Other/BaseTerrain.unity`
2. Press Play
3. Observe swarm forming and patrolling
4. Press **F** to force attack on tank

### Validate State Machine
1. Enable `showDebugInfo` on DroneMissionSystem
2. Watch Console for state transition logs
3. Verify: Idle -> Patrolling -> Pursuing -> Attacking

### Validate Collision Avoidance
1. Increase `swarmSize` to 20+
2. Enable `showAvoidanceGizmos` on DroneSwarmCollisionAvoidance
3. In Scene view, observe avoidance vectors

## Debugging Tips

### Common Console Messages
| Message | Meaning |
|---------|---------|
| "Target detected: [name]" | DroneTargetTracker found a valid target |
| "*** STATE CHANGED TO ATTACKING ***" | Drone entering attack mode |
| "Forcing attack state" | Manual or programmatic attack trigger |
| "Drone mission state changed from X to Y" | State transition occurred |

### Gizmo Colors
| Color | System | Meaning |
|-------|--------|---------|
| Yellow | Collision Avoidance | Avoidance distance |
| Red | Collision Avoidance | Safety/critical distance |
| Cyan | ACO System | Pheromone markers |
| Blue | Mission System | Patrol path |
| Green | Mission System | Base location |
| Red lines | Mission System | Line to attack target |

## Performance Considerations

- Collision detection uses staggered frames (`Time.frameCount % framesToSkip`)
- ACO pathfinding limited to search-related states
- FindObjectsOfType calls cached where possible
- Physics.OverlapSphere preferred over continuous raycasts

## Dependencies

### Required Unity Packages
- Input System (1.12.0)
- Universal Render Pipeline (17.0.3)
- AI Navigation (2.0.7)

### Component Dependencies
```
DroneSwarmManager
└── DroneIdentifier (on each drone)
    ├── DroneMovement (Rigidbody required)
    ├── DroneAIController
    ├── DroneMissionSystem
    │   ├── DroneTargetTracker
    │   └── DroneExplosionController
    ├── DroneACOSystem (optional)
    └── DroneSwarmCollisionAvoidance
```

## Documentation Files

- [README.md](README.md) - Project overview
- [ARCHITECTURE.md](ARCHITECTURE.md) - Algorithm documentation with pseudocode
- [QUICKSTART.md](QUICKSTART.md) - 5-minute setup guide
- [project_setup_guide.md](project_setup_guide.md) - Detailed setup instructions

## Tags and Layers

### Tags Used
- `LeopardTank` - Target for drone attacks
- `Drone` - Individual drone GameObjects

### Layers (configure in Project Settings)
- Default layer for terrain
- Custom layers for drone collision filtering if needed
