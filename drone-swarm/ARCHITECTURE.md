# Drone Swarm Project - System Architecture

This document provides a comprehensive technical overview of the Unity Drone Swarm Controller system, including algorithm documentation with pseudocode and examples.

## Table of Contents

1. [System Overview](#system-overview)
2. [Core Architecture](#core-architecture)
3. [Algorithm Documentation](#algorithm-documentation)
   - [Flocking Behavior (Reynolds' Boids)](#1-flocking-behavior-reynolds-boids)
   - [Ant Colony Optimization (ACO) Pathfinding](#2-ant-colony-optimization-aco-pathfinding)
   - [Mission State Machine](#3-mission-state-machine)
   - [Collision Avoidance](#4-collision-avoidance)
4. [Component Dependencies](#component-dependencies)
5. [Data Flow](#data-flow)

---

## System Overview

```
┌─────────────────────────────────────────────────────────────────────────┐
│                         DRONE SWARM SYSTEM                              │
├─────────────────────────────────────────────────────────────────────────┤
│                                                                         │
│  ┌─────────────────────┐     ┌─────────────────────────────────────┐   │
│  │  DroneSwarmManager  │────>│  Central Coordinator                │   │
│  │  (1 per scene)      │     │  - Swarm spawning & management      │   │
│  └─────────────────────┘     │  - Global pheromone grid            │   │
│           │                  │  - Search pattern generation        │   │
│           │                  │  - Attack wave coordination         │   │
│           │                  │  - Flocking behavior                │   │
│           │                  └─────────────────────────────────────┘   │
│           │                                                             │
│           ▼                                                             │
│  ┌─────────────────────────────────────────────────────────────────┐   │
│  │                    INDIVIDUAL DRONE COMPONENTS                   │   │
│  ├─────────────────────────────────────────────────────────────────┤   │
│  │                                                                  │   │
│  │  ┌──────────────────┐  ┌──────────────────┐  ┌───────────────┐  │   │
│  │  │ DroneMissionSystem│  │ DroneAIController│  │ DroneMovement │  │   │
│  │  │ (State Machine)   │  │ (Navigation)     │  │ (Physics)     │  │   │
│  │  └────────┬─────────┘  └────────┬─────────┘  └───────┬───────┘  │   │
│  │           │                     │                    │          │   │
│  │  ┌────────▼─────────┐  ┌────────▼─────────┐  ┌───────▼───────┐  │   │
│  │  │DroneTargetTracker│  │   DroneACOSystem │  │DroneSwarmColl-│  │   │
│  │  │(Target Detection)│  │  (Pathfinding)   │  │isionAvoidance │  │   │
│  │  └──────────────────┘  └──────────────────┘  └───────────────┘  │   │
│  │                                                                  │   │
│  │  ┌──────────────────┐  ┌──────────────────┐  ┌───────────────┐  │   │
│  │  │DroneTargetSharing│  │DroneExplosionCtrl│  │DroneIdentifier│  │   │
│  │  │(Info Sharing)    │  │(Attack Execute)  │  │(Unique ID)    │  │   │
│  │  └──────────────────┘  └──────────────────┘  └───────────────┘  │   │
│  │                                                                  │   │
│  └─────────────────────────────────────────────────────────────────┘   │
│                                                                         │
│  ┌─────────────────────────────────────────────────────────────────┐   │
│  │                       ENEMY SYSTEM                               │   │
│  │  ┌──────────────────────┐    ┌────────────────────────┐         │   │
│  │  │ LeopardTankController│    │   TankDroneDetector    │         │   │
│  │  │ (Enemy AI & Health)  │    │   (Detection System)   │         │   │
│  │  └──────────────────────┘    └────────────────────────┘         │   │
│  └─────────────────────────────────────────────────────────────────┘   │
│                                                                         │
└─────────────────────────────────────────────────────────────────────────┘
```

---

## Core Architecture

### Component Hierarchy

Each drone in the swarm has the following component stack:

```
Drone GameObject
├── DroneMovement          - Physics-based flight controls
├── DroneAIController      - Navigation and obstacle avoidance
├── DroneMissionSystem     - State machine for mission logic
├── DroneTargetTracker     - Multi-stage target detection
├── DroneExplosionController - Attack execution
├── DroneACOSystem         - ACO pathfinding (optional)
├── DroneSwarmCollisionAvoidance - Drone-to-drone avoidance
├── DroneTargetSharing     - Information sharing
├── DroneIdentifier        - Unique ID and swarm reference
└── Rigidbody              - Unity physics component
```

### Namespace

All drone-related code lives in the `DroneController` namespace:

```csharp
namespace DroneController
{
    public class DroneSwarmManager : MonoBehaviour { ... }
    public class DroneMissionSystem : MonoBehaviour { ... }
    // etc.
}
```

---

## Algorithm Documentation

### 1. Flocking Behavior (Reynolds' Boids)

The swarm uses Craig Reynolds' classic Boids algorithm with three steering behaviors.

#### Overview

```
┌──────────────────────────────────────────────────────────────────┐
│                    REYNOLDS' BOIDS ALGORITHM                     │
├──────────────────────────────────────────────────────────────────┤
│                                                                  │
│   SEPARATION        ALIGNMENT         COHESION                   │
│   (Avoid crowding)  (Match velocity)  (Steer to center)         │
│                                                                  │
│      ← ○ →           ○ →              ○                          │
│        ↑              ↓                 ↘                        │
│      ↙ ○ ↘          ○ →                   ◎ ← center            │
│                      ↓                   ↗                       │
│   "Stay apart"      ○ →             ○                            │
│                      "Match heading"   "Move to group"          │
│                                                                  │
│   Weight: 0.7       Weight: 0.5        Weight: 1.2              │
│                                                                  │
└──────────────────────────────────────────────────────────────────┘
```

#### Pseudocode

```
ALGORITHM: ApplyFlockingBehavior

INPUT:
  - drones: List of all drones in swarm
  - neighborRadius: Maximum distance to consider as neighbor (default: 10m)
  - separationDistance: Minimum comfortable distance (default: 4m)
  - weights: { separation: 0.7, alignment: 0.5, cohesion: 1.2, toCenter: 1.0 }

FOR EACH drone IN drones:
    neighbors = GetNeighbors(drone, neighborRadius)

    // Rule 1: SEPARATION - steer away from crowded neighbors
    separationForce = Vector3.zero
    FOR EACH neighbor IN neighbors:
        distance = Distance(drone, neighbor)
        IF distance < separationDistance AND distance > 0:
            awayVector = Normalize(drone.position - neighbor.position)
            awayVector = awayVector / distance  // Closer = stronger
            separationForce += awayVector
    separationForce = Normalize(Average(separationForce))

    // Rule 2: ALIGNMENT - match average heading of neighbors
    alignmentForce = Vector3.zero
    FOR EACH neighbor IN neighbors:
        alignmentForce += neighbor.forward
    alignmentForce = Normalize(Average(alignmentForce))

    // Rule 3: COHESION - steer toward center of neighbors
    centerOfMass = Average(neighbor.position FOR EACH neighbor)
    cohesionForce = Normalize(centerOfMass - drone.position)

    // Rule 4: TARGET - steer toward flock center point
    toCenterForce = Normalize(flockCenter.position - drone.position)

    // Combine all forces with weights
    flockingForce = (separationForce * 0.7) +
                    (alignmentForce * 0.5) +
                    (cohesionForce * 1.2) +
                    (toCenterForce * 1.0)

    // Apply normalized force to drone movement
    ApplyForce(drone, Normalize(flockingForce))
```

#### Implementation Details

**File**: `DroneSwarmManager.cs` (Lines 266-421)

**Key Parameters** (configurable in Inspector):
| Parameter | Default | Description |
|-----------|---------|-------------|
| `separationWeight` | 0.7 | Strength of "stay apart" behavior |
| `alignmentWeight` | 0.5 | Strength of "match heading" behavior |
| `cohesionWeight` | 1.2 | Strength of "move to center" behavior |
| `targetWeight` | 1.0 | Strength of "follow flock center" behavior |
| `separationDistance` | 4.0m | Minimum comfortable spacing |
| `neighborRadius` | 10.0m | Detection range for neighbors |

**Why these weights?**
- Cohesion (1.2) is highest to keep the swarm together
- Separation (0.7) prevents collisions without breaking formation
- Alignment (0.5) creates coordinated movement patterns
- Target weight (1.0) ensures swarm follows the designated center point

---

### 2. Ant Colony Optimization (ACO) Pathfinding

The ACO system enables intelligent collective pathfinding using pheromone trails.

#### Overview

```
┌──────────────────────────────────────────────────────────────────┐
│              ANT COLONY OPTIMIZATION (ACO) SYSTEM                │
├──────────────────────────────────────────────────────────────────┤
│                                                                  │
│  PHEROMONE GRID                    PHEROMONE MECHANICS           │
│  ┌───┬───┬───┬───┬───┐                                          │
│  │   │   │ ▪ │   │   │            DEPOSIT: When drone visits    │
│  ├───┼───┼───┼───┼───┤            a cell, deposit pheromone     │
│  │   │ ▪ │ █ │ ▪ │   │            (stronger near targets)       │
│  ├───┼───┼───┼───┼───┤                                          │
│  │ ▪ │ █ │ T │ █ │ ▪ │  T=Target  DECAY: All pheromones         │
│  ├───┼───┼───┼───┼───┤            decay over time (0.02/sec)    │
│  │   │ ▪ │ █ │ ▪ │   │                                          │
│  ├───┼───┼───┼───┼───┤            FOLLOW: Drones prefer paths   │
│  │   │   │ ▪ │   │   │            with stronger pheromones      │
│  └───┴───┴───┴───┴───┘                                          │
│                                                                  │
│  Legend: T = Target (tank)                                       │
│          █ = Strong pheromone (>2.0)                            │
│          ▪ = Weak pheromone (<2.0)                              │
│          Cell size: 10m x 10m                                   │
│                                                                  │
└──────────────────────────────────────────────────────────────────┘
```

#### Pseudocode

```
ALGORITHM: ACO Pathfinding System

STRUCTURES:
  pheromoneGrid: Dictionary<Vector2Int, float>  // Cell -> strength
  gridCellSize: 10.0m

// === PHEROMONE DEPOSIT ===
FUNCTION DepositPheromone(worldPosition, strength):
    cell = WorldToGrid(worldPosition)

    // Create gradient around deposit point
    FOR x = -1 TO 1:
        FOR z = -1 TO 1:
            neighborCell = (cell.x + x, cell.y + z)
            distance = sqrt(x*x + z*z)
            neighborStrength = strength * max(0, 1 - distance/1.5)

            IF neighborStrength > 0.01:
                pheromoneGrid[neighborCell] = max(
                    pheromoneGrid[neighborCell],
                    neighborStrength
                )

// === PHEROMONE DECAY ===
FUNCTION UpdatePheromones():
    FOR EACH cell IN pheromoneGrid:
        pheromoneGrid[cell] -= decayRate * deltaTime  // 0.02/sec
        IF pheromoneGrid[cell] <= 0.01:
            REMOVE cell FROM pheromoneGrid

    // Active drones deposit weak trails
    FOR EACH drone IN activeDrones:
        IF drone.isSearching:
            DepositPheromone(drone.position, 0.1)
        IF drone.targetDetected:
            DepositPheromone(drone.target.position, strength * 2.0)

    // Strong pheromone at known target
    IF tankFound AND target != null:
        DepositPheromone(target.position, strength * 3.0)

// === PATH GENERATION ===
FUNCTION GenerateACOPath(start, target):
    path = [start]
    currentPoint = start
    totalDistance = Distance(start, target)
    steps = max(5, ceil(totalDistance / nodeDistance))

    FOR i = 1 TO steps:
        t = i / steps

        // Base: direct line interpolation
        directPoint = Lerp(start, target, t)

        // Sample pheromones around direct point
        samplePoints = GenerateSamplePoints(directPoint)

        // Score each sample based on pheromone + distance
        bestPoint = directPoint
        bestScore = 0

        FOR EACH sample IN samplePoints:
            pheromoneLevel = GetPheromoneLevel(sample)
            distanceToTarget = Distance(sample, target)
            pathDeviation = Distance(sample, directPoint)

            // Score formula: higher pheromone, closer to target = better
            score = (pheromoneLevel + 0.1)^pheromoneInfluence /
                    (distanceToTarget + pathDeviation + 0.1)^distanceInfluence

            IF score > bestScore:
                bestScore = score
                bestPoint = sample

        // Add exploration randomness
        randomOffset = Random.insideUnitSphere * nodeDistance * explorationFactor
        nextPoint = bestPoint + randomOffset

        path.ADD(nextPoint)
        currentPoint = nextPoint

    path.ADD(target)
    RETURN path
```

#### Key Parameters

| Parameter | Default | Description |
|-----------|---------|-------------|
| `pheromoneStrength` | 3.0 | Base deposit amount |
| `pheromoneDecayRate` | 0.02 | Decay per second |
| `pheromoneInfluence` | 4.0 | Weight in path selection |
| `gridCellSize` | 10.0m | World units per grid cell |
| `explorationFactor` | 0.1 | Randomness in path generation |

#### Target Detection Pheromone Burst

When the tank is detected, a strong pheromone gradient is created:

```
FUNCTION CreatePheromonePathsToTarget(targetPosition):
    // Strong pheromone at target (15x normal)
    DepositPheromone(targetPosition, pheromoneStrength * 15)

    // Create concentric rings of decreasing strength
    FOR ring = 1 TO 10:
        radius = ring * 5m
        pointCount = max(8, ring * 6)

        FOR i = 0 TO pointCount:
            angle = i * (360 / pointCount)
            offset = Rotate(Vector3.forward, angle) * radius
            position = targetPosition + offset
            strength = pheromoneStrength * (10 / ring)  // Weaker further out
            DepositPheromone(position, strength)

    // Create trail from each drone to target
    FOR EACH drone IN activeDrones:
        CreateTrail(drone.position, targetPosition)
```

**Files**:
- `DroneSwarmManager.cs` (Lines 1185-1267) - Global pheromone management
- `DroneACOSystem.cs` - Individual drone ACO behavior

---

### 3. Mission State Machine

Each drone has an independent state machine managing its mission behavior.

#### State Diagram

```
┌──────────────────────────────────────────────────────────────────────────┐
│                        DRONE MISSION STATE MACHINE                       │
├──────────────────────────────────────────────────────────────────────────┤
│                                                                          │
│                            ┌─────────┐                                   │
│                   ┌───────►│  IDLE   │◄────────────────┐                │
│                   │        └────┬────┘                  │                │
│                   │             │                       │                │
│                   │     patrol points                   │                │
│                   │        assigned                     │                │
│                   │             │                       │                │
│                   │             ▼                       │                │
│              refueled    ┌───────────┐            reached base          │
│                   │      │PATROLLING │                  │                │
│                   │      └─────┬─────┘                  │                │
│                   │            │                        │                │
│                   │     target detected                 │                │
│                   │            │                        │                │
│                   │            ▼                        │                │
│        ┌──────────┴────┐ ┌──────────┐           ┌──────┴───────┐        │
│        │   RETURNING   │ │SEARCHING │◄──────────│  low fuel    │        │
│        └───────────────┘ └────┬─────┘           └──────────────┘        │
│                │              │                        ▲                 │
│            low fuel     target detected                │                 │
│                │              │                        │                 │
│                └──────────────┼────────────────────────┘                 │
│                               │                                          │
│                               ▼                                          │
│                        ┌──────────┐                                      │
│                        │ PURSUING │◄──────────┐                         │
│                        └────┬─────┘           │                         │
│                             │                 │                         │
│                      within attack      target lost                     │
│                         range                 │                         │
│                             │                 │                         │
│                             ▼                 │                         │
│                       ┌───────────┐           │                         │
│                       │ ATTACKING ├───────────┘                         │
│                       └─────┬─────┘                                     │
│                             │                                            │
│                       explosion OR                                       │
│                        disabled                                          │
│                             │                                            │
│                             ▼                                            │
│                       ┌──────────┐                                       │
│                       │ DISABLED │                                       │
│                       └──────────┘                                       │
│                                                                          │
└──────────────────────────────────────────────────────────────────────────┘
```

#### State Definitions

| State | Description | Transitions To |
|-------|-------------|----------------|
| **Idle** | Waiting at base location | Patrolling |
| **Patrolling** | Following assigned waypoints | Searching, Pursuing, Returning |
| **Searching** | Looking for target around last known position | Patrolling, Pursuing, Returning |
| **Pursuing** | Moving toward detected target | Attacking, Searching, Returning |
| **Attacking** | Within attack range, executing attack | Disabled, Pursuing |
| **Returning** | Low fuel, returning to base | Idle |
| **Disabled** | Out of fuel or destroyed | (Terminal state) |

#### Event-Driven Architecture

```csharp
// Event delegates for target detection
public delegate void TargetEventHandler(Transform target, Vector3 position);
public event TargetEventHandler OnTargetDetected;
public event TargetEventHandler OnTargetLost;
public event TargetEventHandler OnTargetConfirmed;

// State change notifications
public delegate void MissionStateChangeHandler(DroneMissionState oldState, DroneMissionState newState);
public event MissionStateChangeHandler OnMissionStateChanged;
```

#### Pseudocode

```
ALGORITHM: Mission State Processing (Update Loop)

FUNCTION ProcessCurrentState():
    // Update fuel consumption
    IF currentState != Idle:
        currentFuel -= consumptionRate * deltaTime
        IF currentFuel <= 0:
            ChangeState(Disabled)
            RETURN

    // Check for low fuel emergency
    IF currentFuel <= lowFuelThreshold * maxFuel:
        IF currentState != Returning AND currentState != Disabled:
            ChangeState(Returning)
            RETURN

    // Process based on current state
    SWITCH currentState:
        CASE Idle:
            IF patrolPoints.Count > 0:
                ChangeState(Patrolling)

        CASE Patrolling:
            IF aiController.reachedTarget:
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Count
                aiController.SetTarget(patrolPoints[currentPatrolIndex])

        CASE Searching:
            IF Time.time - searchStartTime > 30 seconds:
                ChangeState(Patrolling)
            ELIF aiController.reachedTarget:
                GenerateRandomSearchPoint()

        CASE Pursuing:
            IF NOT targetTracker.targetDetected:
                ChangeState(Searching)
            ELIF Distance(position, target.position) <= attackRange * 1.5:
                ForceAttackState()

        CASE Attacking:
            IF target == null:
                ChangeState(Pursuing)
            ELIF Distance(position, target.position) <= attackRange:
                explosionController.Explode()
                ChangeState(Disabled)

        CASE Returning:
            IF aiController.reachedTarget:
                currentFuel = maxFuel
                ChangeState(Idle)

        CASE Disabled:
            // Do nothing - terminal state
```

**File**: `DroneMissionSystem.cs` (941 lines)

---

### 4. Collision Avoidance

The collision avoidance system prevents drone-to-drone collisions while maintaining swarm cohesion.

#### Overview

```
┌──────────────────────────────────────────────────────────────────────────┐
│                      COLLISION AVOIDANCE SYSTEM                          │
├──────────────────────────────────────────────────────────────────────────┤
│                                                                          │
│  DETECTION ZONES                    AVOIDANCE STRATEGIES                 │
│                                                                          │
│      ┌─────────────────┐           1. PREDICTIVE AVOIDANCE              │
│      │    Avoidance    │              - Calculate time to collision      │
│      │   Distance (5m) │              - Sidestep before collision        │
│      │  ┌───────────┐  │                                                │
│      │  │  Safety   │  │           2. PRIORITY-BASED YIELDING           │
│      │  │   (2.5m)  │  │              - Lower ID = higher priority       │
│      │  │ ┌───────┐ │  │              - Higher ID yields more           │
│      │  │ │Critical│ │  │                                                │
│      │  │ │ (1.5m)│ │  │           3. VERTICAL SEPARATION               │
│      │  │ └───────┘ │  │              - Lower ID = fly higher           │
│      │  └───────────┘  │              - Maintains altitude layers        │
│      └─────────────────┘                                                │
│                                    4. EMERGENCY MANEUVERS               │
│                                       - Critical distance triggers       │
│                                       - Rapid vertical dodge             │
│                                                                          │
└──────────────────────────────────────────────────────────────────────────┘
```

#### Pseudocode

```
ALGORITHM: Drone-to-Drone Collision Avoidance

CONSTANTS:
  avoidanceDistance = 5.0m      // Start avoiding at this range
  safetyDistance = 2.5m         // Urgent avoidance zone
  criticalDistance = 1.5m       // Emergency maneuver zone
  lookAheadTime = 1.0 seconds   // Prediction window

FUNCTION CalculateAvoidanceVector():
    avoidanceVector = Vector3.zero
    emergencySituation = false

    FOR EACH otherDrone IN nearbyDrones:
        toOther = otherDrone.position - myPosition
        distance = toOther.magnitude

        // Basic avoidance - move away
        avoidDir = -Normalize(toOther)
        avoidStrength = 1.0 - (distance / avoidanceDistance)

        // Stronger response when very close
        IF distance < safetyDistance:
            avoidStrength = sqrt(avoidStrength) * 2.0

        // Critical proximity - emergency avoidance
        IF distance < safetyDistance * 0.7:
            emergencyAvoid = -Normalize(toOther) * (safetyDistance / (distance + 0.1))
            avoidanceVector += emergencyAvoid * 2.0
            emergencySituation = true

        // PREDICTIVE AVOIDANCE
        IF predictiveAvoidance:
            relativeVelocity = otherDrone.velocity - myVelocity
            relativePosition = otherDrone.position - myPosition

            // Calculate closest approach
            velDir = Normalize(relativeVelocity)
            dot = Dot(relativePosition, velDir)
            closestPoint = relativePosition - velDir * dot
            closestDistance = closestPoint.magnitude

            IF closestDistance < safetyDistance * 1.2 AND dot > 0:  // Approaching
                timeToClosest = dot / relativeVelocity.magnitude

                IF timeToClosest < lookAheadTime:
                    // More urgent as collision approaches
                    urgencyFactor = (1 - timeToClosest / lookAheadTime)^2
                    avoidStrength += urgencyFactor * 1.5

                    // Calculate sidestep direction
                    sideStepDir = Cross(Vector3.up, velDir)
                    IF Dot(sideStepDir, relativePosition) < 0:
                        sideStepDir = -sideStepDir

                    avoidDir = Lerp(avoidDir, sideStepDir, urgencyFactor * 0.7)

        // PRIORITY-BASED YIELDING
        IF myDroneId > otherDrone.id:  // Lower priority
            avoidStrength *= 1.5  // Yield more

        avoidanceVector += avoidDir * avoidStrength

    // Normalize with magnitude cap
    IF avoidanceVector.magnitude > 0.01:
        maxMag = emergencySituation ? 3.0 : 2.0
        avoidanceVector = Normalize(avoidanceVector) * min(avoidanceVector.magnitude, maxMag)

    RETURN avoidanceVector

FUNCTION ApplyVerticalSeparation():
    verticalForce = 0

    // Height bias based on drone ID (consistent layering)
    heightBias = (myDroneId % 10) * 0.2  // 0.0 to 1.8m bias
    verticalForce += heightBias * 0.3

    FOR EACH otherDrone IN nearbyDrones:
        horizontalDistance = HorizontalDistance(myPosition, otherDrone.position)
        verticalDiff = otherDrone.position.y - myPosition.y

        IF horizontalDistance < safetyDistance * 1.5:
            // Lower ID = fly higher
            IF myDroneId < otherDrone.id:
                IF verticalDiff < minVerticalSeparation:
                    separationIntensity = 1 - (verticalDiff / minVerticalSeparation)
                    verticalForce += verticalSeparationForce * separationIntensity
            ELSE:
                IF verticalDiff > -minVerticalSeparation:
                    separationIntensity = 1 - (-verticalDiff / minVerticalSeparation)
                    verticalForce -= verticalSeparationForce * separationIntensity

    ApplyThrottle(Clamp(verticalForce, -1, 1))
```

#### Key Parameters

| Parameter | Default | Description |
|-----------|---------|-------------|
| `avoidanceDistance` | 5.0m | Detection radius for collision avoidance |
| `safetyDistance` | 2.5m | Urgent avoidance zone |
| `criticalDistance` | 1.5m | Emergency maneuver trigger |
| `lookAheadTime` | 1.0s | Prediction window for velocity-based avoidance |
| `avoidanceForce` | 1.0 | Base strength of avoidance steering |
| `emergencyAvoidanceMultiplier` | 2.5 | Force multiplier in emergencies |
| `minVerticalSeparation` | 2.0m | Desired vertical spacing |
| `maxVerticalSeparation` | 10.0m | Maximum altitude difference to maintain |

**File**: `DroneSwarmCollisionAvoidance.cs` (565 lines)

---

## Component Dependencies

```
┌─────────────────────────────────────────────────────────────────────────┐
│                        COMPONENT DEPENDENCY GRAPH                       │
├─────────────────────────────────────────────────────────────────────────┤
│                                                                         │
│  DroneSwarmManager                                                      │
│       │                                                                 │
│       ├──► DroneMovement (physics)                                      │
│       │         ▲                                                       │
│       │         │                                                       │
│       ├──► DroneAIController ───────► DroneMovement                     │
│       │         ▲                                                       │
│       │         │                                                       │
│       ├──► DroneMissionSystem ──────► DroneAIController                 │
│       │         │                     DroneTargetTracker                │
│       │         │                     DroneExplosionController          │
│       │         ▼                                                       │
│       │    DroneTargetTracker                                           │
│       │         │                                                       │
│       │         ▼                                                       │
│       ├──► DroneExplosionController                                     │
│       │                                                                 │
│       ├──► DroneACOSystem ──────────► DroneSwarmManager (pheromones)    │
│       │                               DroneIdentifier                   │
│       │                               DroneMissionSystem                │
│       │                                                                 │
│       ├──► DroneSwarmCollisionAvoidance ──► DroneIdentifier             │
│       │                                     DroneMovement               │
│       │                                     Rigidbody                   │
│       │                                                                 │
│       ├──► DroneTargetSharing                                           │
│       │                                                                 │
│       └──► DroneIdentifier                                              │
│                                                                         │
└─────────────────────────────────────────────────────────────────────────┘
```

---

## Data Flow

### Target Detection Flow

```
1. DroneTargetTracker detects target via Physics.OverlapSphere
                    │
                    ▼
2. OnTargetDetected event fired
                    │
                    ▼
3. DroneMissionSystem receives event
   - Changes state to Pursuing
   - Sets AI target
                    │
                    ▼
4. DroneMissionSystem.BroadcastAttackState()
   - Notifies nearby drones via OverlapSphere
   - Shares target reference
                    │
                    ▼
5. DroneSwarmManager.CheckForTankDetection()
   - Sets tankFound = true
   - Creates pheromone paths to target
   - Switches to Attacking state
                    │
                    ▼
6. DroneSwarmManager.CoordinateSwarmAttackWaves()
   - Sends drones in waves
   - Maintains formation spacing
```

### Pheromone Information Flow

```
1. Drone moves to new grid cell
         │
         ▼
2. DroneACOSystem.DepositLocalPheromone()
   - Updates local pheromone map
   - Calls DroneSwarmManager.DepositPheromone()
         │
         ▼
3. DroneSwarmManager.UpdatePheromones()
   - Decays all pheromones
   - Strengthens target pheromones if found
         │
         ▼
4. Other drones query pheromone levels
   via DroneACOSystem.GenerateACOPath()
         │
         ▼
5. Path generation biased toward
   stronger pheromone concentrations
```

---

## See Also

- [README.md](README.md) - Project overview and quick start
- [QUICKSTART.md](QUICKSTART.md) - 5-minute setup guide
- [CLAUDE.md](CLAUDE.md) - AI assistant context
