using UnityEngine;

/// <summary>
/// Simple drone swarm spawner for testing and basic simulations.
/// Creates a swarm of drones in a spherical pattern around the spawner's position.
///
/// System Overview:
/// This is a lightweight alternative to DroneSwarmManager for quick testing.
/// Use this when you need basic spawning without full swarm coordination.
///
/// Spawn Pattern:
/// - Drones spawn randomly within a sphere of spawnRadius
/// - Y positions are forced positive (above spawner)
/// - Each drone receives random rotation for visual variety
/// - Initial upward impulse prevents ground collision on spawn
///
/// Hierarchy:
/// After spawning, all drones become children of this GameObject:
///   DroneSwarmSpawner
///     ├── Drone (0)
///     ├── Drone (1)
///     └── ... (swarmSize drones)
///
/// Dependencies:
/// - Requires dronePrefab with Rigidbody component
/// - Drones should have their own movement/AI scripts
///
/// See Also: DroneSwarmManager (full-featured spawning with coordination)
/// </summary>
public class DroneSwarmSpawner : MonoBehaviour
{
    // ============================================================
    // SECTION: Spawn Configuration
    // Purpose: Define what and how many drones to spawn
    // ============================================================

    /// <summary>
    /// Prefab to instantiate for each drone.
    /// Should include: Rigidbody, DroneMovement, visual model.
    /// </summary>
    public GameObject dronePrefab;

    /// <summary>
    /// Number of drones to spawn.
    /// Range: 1-100 | Default: 10
    /// </summary>
    public int swarmSize = 10;

    /// <summary>
    /// Radius of the spawn sphere (meters).
    /// Drones spawn randomly within this distance from the spawner.
    /// Range: 1-50 | Default: 10m
    /// </summary>
    public float spawnRadius = 10f;

    /// <summary>
    /// Upward impulse force applied at spawn.
    /// WHY: Prevents drones from colliding with ground on spawn.
    /// Range: 0-20 | Default: 5 (Newton-seconds)
    /// </summary>
    public float initialUpwardForce = 5f;

    // ============================================================
    // SECTION: Unity Lifecycle
    // Purpose: Initialize swarm on scene start
    // ============================================================

    /// <summary>
    /// Automatically spawns the swarm when scene starts.
    /// </summary>
    void Start()
    {
        SpawnSwarm();
    }

    // ============================================================
    // SECTION: Spawn Logic
    // Purpose: Create and position drones
    // ============================================================

    /// <summary>
    /// Creates all drones in the swarm.
    ///
    /// Algorithm:
    /// 1. For each drone:
    ///    a. Generate random position within spawn sphere
    ///    b. Force Y to be positive (above ground)
    ///    c. Offset by spawner's world position
    ///    d. Instantiate with random rotation
    ///    e. Parent to spawner for organization
    ///    f. Apply upward impulse to prevent ground collision
    /// </summary>
    void SpawnSwarm()
    {
        for (int i = 0; i < swarmSize; i++)
        {
            // Generate spawn position within spherical radius
            // WHY: Random.insideUnitSphere gives natural distribution
            Vector3 randomPosition = Random.insideUnitSphere * spawnRadius;

            // Force positive Y to spawn above ground
            // WHY: Prevents spawning underground
            randomPosition.y = Mathf.Abs(randomPosition.y);

            // Convert to world space
            randomPosition += transform.position;

            // Create drone with random rotation for visual variety
            GameObject drone = Instantiate(dronePrefab, randomPosition, Random.rotation);

            // Parent to spawner for scene organization
            drone.transform.SetParent(transform);

            // Apply upward impulse to clear ground
            // WHY: Gives drones time to stabilize before hitting terrain
            Rigidbody droneRigidbody = drone.GetComponent<Rigidbody>();
            if (droneRigidbody != null)
            {
                droneRigidbody.AddForce(Vector3.up * initialUpwardForce, ForceMode.Impulse);
            }
        }
    }
}
