using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Implementation of Reynolds' Boids flocking algorithm for drone swarm movement.
/// Creates emergent flocking behavior using three simple rules: cohesion, alignment, separation.
///
/// Algorithm Overview (Reynolds' Boids, 1986):
/// This classic algorithm simulates flocking behavior through three steering rules:
///
/// 1. COHESION - Steer toward the average position of neighbors
///    Formula: direction = (centerOfMass - myPosition).normalized
///    Effect: Keeps the flock together
///
/// 2. ALIGNMENT - Steer to match the average velocity of neighbors
///    Formula: direction = averageVelocity.normalized
///    Effect: Aligns movement direction across the flock
///
/// 3. SEPARATION - Steer away from nearby neighbors to avoid crowding
///    Formula: direction = sum(awayFromNeighbor / distance).normalized
///    Effect: Maintains minimum distance, prevents collision
///
/// Combined Force Calculation:
///   totalForce = (cohesion × cohesionWeight) +
///                (alignment × alignmentWeight) +
///                (separation × separationWeight)
///
/// Neighborhood Detection:
///   ┌────────────────────────────────────────┐
///   │ neighborhoodRadius (2m default)        │
///   │  - Used for cohesion and alignment     │
///   │  ┌────────────────────────────┐        │
///   │  │ separationRadius (1m)      │        │
///   │  │  - Used for avoidance      │        │
///   │  │  - Stronger inverse-dist   │        │
///   │  └────────────────────────────┘        │
///   └────────────────────────────────────────┘
///
/// Velocity Integration:
///   velocity += flockingForce × deltaTime
///   velocity = clamp(velocity, maxSpeed)
///   position += velocity × deltaTime
///
/// Weight Tuning Guide:
/// - Higher separationWeight: Looser, more spread-out flock
/// - Higher cohesionWeight: Tighter, more clustered flock
/// - Higher alignmentWeight: More synchronized movement direction
/// - Default ratio 2:1:1 (separation:cohesion:alignment) works well
///
/// Performance Note:
/// Uses Physics.OverlapSphere for neighbor detection - O(n) per drone.
/// For large swarms (100+), consider spatial partitioning optimization.
///
/// See Also: DroneSwarmCollisionAvoidance (enhanced avoidance with prediction)
/// </summary>
public class SwarmMovement : MonoBehaviour
{
    // ============================================================
    // SECTION: Flocking Parameters
    // Purpose: Configure the three rules of Reynolds' Boids
    // ============================================================

    [Header("Flocking Parameters")]

    /// <summary>
    /// Detection range for cohesion and alignment calculations (meters).
    /// Drones within this radius are considered "neighbors".
    /// Range: 0-10 | Default: 2m
    /// </summary>
    [Range(0, 10)] public float neighborhoodRadius = 2f;

    /// <summary>
    /// Distance at which separation force activates (meters).
    /// Should be less than neighborhoodRadius.
    /// Range: 0-10 | Default: 1m
    /// </summary>
    [Range(0, 10)] public float separationRadius = 1f;

    /// <summary>
    /// Strength of cohesion (move toward flock center).
    /// Higher values create tighter flocks.
    /// Range: 0-5 | Default: 1
    /// </summary>
    [Range(0, 5)] public float cohesionWeight = 1f;

    /// <summary>
    /// Strength of alignment (match neighbor velocities).
    /// Higher values synchronize movement direction.
    /// Range: 0-5 | Default: 1
    /// </summary>
    [Range(0, 5)] public float alignmentWeight = 1f;

    /// <summary>
    /// Strength of separation (avoid crowding neighbors).
    /// Higher values spread out the flock.
    /// Range: 0-5 | Default: 2 (typically highest)
    /// </summary>
    [Range(0, 5)] public float separationWeight = 2f;

    /// <summary>
    /// Maximum velocity magnitude (m/s).
    /// Prevents infinite acceleration from force accumulation.
    /// Range: 0-10 | Default: 5 m/s
    /// </summary>
    [Range(0, 10)] public float maxSpeed = 5f;

    /// <summary>
    /// Rotation smoothing factor for heading changes.
    /// Higher values = snappier turns.
    /// Range: 0-5 | Default: 2
    /// </summary>
    [Range(0, 5)] public float turnSpeed = 2f;

    // ============================================================
    // SECTION: Drone Identification
    // Purpose: Identify swarm members for neighbor detection
    // ============================================================

    [Header("Drone Identification")]

    /// <summary>
    /// Tag used to identify other drones in the swarm.
    /// All swarm members should share this tag.
    /// </summary>
    public string droneTag = "Drone";

    // ============================================================
    // SECTION: Runtime State
    // Purpose: Track current movement vector
    // ============================================================

    /// <summary>Current velocity vector (direction × speed).</summary>
    private Vector3 velocity;

    // ============================================================
    // SECTION: Unity Lifecycle
    // Purpose: Initialize and update each frame
    // ============================================================

    /// <summary>
    /// Initializes velocity to zero - drones start stationary.
    /// </summary>
    void Start()
    {
        velocity = Vector3.zero;
    }

    /// <summary>
    /// Calculates and applies flocking forces each frame.
    ///
    /// Update Loop:
    /// 1. Calculate three flocking forces (cohesion, alignment, separation)
    /// 2. Combine with weights into total steering force
    /// 3. Apply to velocity with deltaTime for framerate independence
    /// 4. Clamp velocity to maxSpeed
    /// 5. Smoothly rotate toward movement direction
    /// 6. Update position
    /// </summary>
    void Update()
    {
        // Calculate the three fundamental flocking forces
        Vector3 cohesionForce = CalculateCohesion();
        Vector3 alignmentForce = CalculateAlignment();
        Vector3 separationForce = CalculateSeparation();

        // Combine forces using configurable weights
        // WHY weighted sum: Allows tuning flock behavior without changing algorithm
        Vector3 flockingForce = cohesionForce * cohesionWeight +
                                alignmentForce * alignmentWeight +
                                separationForce * separationWeight;

        // Apply force to velocity (acceleration × time)
        velocity += flockingForce * Time.deltaTime;

        // Prevent runaway velocity accumulation
        velocity = Vector3.ClampMagnitude(velocity, maxSpeed);

        // Smoothly rotate toward movement direction
        // WHY threshold: Prevents erratic rotation when nearly stationary
        if (velocity.magnitude > 0.1f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(velocity);
            // Slerp provides smooth rotation interpolation
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * turnSpeed);
        }

        // Apply velocity to position
        transform.position += velocity * Time.deltaTime;
    }

    Vector3 CalculateCohesion()
    {
        Vector3 centerOfMass = Vector3.zero;
        int neighbors = 0;

        Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, neighborhoodRadius);
        foreach (Collider collider in nearbyColliders)
        {
            if (collider.gameObject != gameObject && collider.CompareTag(droneTag))
            {
                centerOfMass += collider.transform.position;
                neighbors++;
            }
        }

        if (neighbors > 0)
        {
            centerOfMass /= neighbors;
            return (centerOfMass - transform.position).normalized; // Direction towards center
        }
        else
        {
            return Vector3.zero; // No neighbors, no cohesion force
        }
    }

    Vector3 CalculateAlignment()
    {
        Vector3 averageVelocity = Vector3.zero;
        int neighbors = 0;

        Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, neighborhoodRadius);
        foreach (Collider collider in nearbyColliders)
        {
            if (collider.gameObject != gameObject && collider.CompareTag(droneTag))
            {
                averageVelocity += collider.GetComponent<SwarmMovement>().velocity; // Get velocity of neighbor
                neighbors++;
            }
        }

        if (neighbors > 0)
        {
            averageVelocity /= neighbors;
            return averageVelocity.normalized; // Direction of average velocity
        }
        else
        {
            return Vector3.zero; // No neighbors, no alignment force
        }
    }

    Vector3 CalculateSeparation()
    {
        Vector3 separationVector = Vector3.zero;
        int neighbors = 0;

        Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, separationRadius); // Use separationRadius
        foreach (Collider collider in nearbyColliders)
        {
            if (collider.gameObject != gameObject && collider.CompareTag(droneTag))
            {
                Vector3 directionToNeighbor = transform.position - collider.transform.position;
                float distanceToNeighbor = directionToNeighbor.magnitude;

                if (distanceToNeighbor > 0 && distanceToNeighbor < separationRadius) // Avoid division by zero and only separate if close
                {
                    separationVector += directionToNeighbor.normalized / distanceToNeighbor; // Weaker separation further away
                    neighbors++;
                }
            }
        }

        if (neighbors > 0)
        {
            return separationVector.normalized; // Direction of separation
        }
        else
        {
            return Vector3.zero; // No neighbors, no separation force
        }
    }
}
