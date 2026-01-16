using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Handles drone-to-drone collision avoidance within a swarm.
    /// Enhances regular obstacle avoidance with specialized swarm-aware logic.
    ///
    /// System Overview:
    /// This component prevents drones from colliding with each other by calculating
    /// avoidance vectors based on nearby drone positions and velocities. It implements
    /// Reynolds' Boids-inspired separation behavior with additional predictive logic.
    ///
    /// Avoidance Algorithm (see ARCHITECTURE.md for details):
    ///   FOR each nearby drone within avoidanceDistance:
    ///     1. Calculate base avoidance direction (away from neighbor)
    ///     2. Calculate strength based on distance: strength = 1 - (dist / avoidanceDist)
    ///     3. Apply stronger response when distance < safetyDistance
    ///     4. If predictiveAvoidance: Project future positions using velocity
    ///        - Calculate time to closest approach
    ///        - Add sidestep component to avoid predicted collision
    ///     5. If priorityBased: Higher drone ID yields more (avoids same-ID deadlock)
    ///     6. Accumulate avoidance contributions
    ///   APPLY combined avoidance vector to drone movement
    ///
    /// Distance Zones:
    ///   ┌─────────────────────────────────────────────────────┐
    ///   │ avoidanceDistance (5m default) - detection zone    │
    ///   │  ┌─────────────────────────────────────────────┐   │
    ///   │  │ safetyDistance (2.5m) - strong avoidance    │   │
    ///   │  │  ┌─────────────────────────────────────┐    │   │
    ///   │  │  │ criticalDistance (1.5m) - emergency │    │   │
    ///   │  │  │ maneuvers with vertical separation   │    │   │
    ///   │  │  └─────────────────────────────────────┘    │   │
    ///   │  └─────────────────────────────────────────────┘   │
    ///   └─────────────────────────────────────────────────────┘
    ///
    /// Performance Optimization:
    /// - Detection runs only every N frames (framesToSkip = 5)
    /// - Each drone uses different frame based on ID (load distribution)
    /// - Immediate detection triggered if any drone enters danger zone
    ///
    /// Dependencies:
    /// - DroneIdentifier: For drone ID (priority, vertical separation)
    /// - DroneMovement: For applying avoidance forces
    /// - Rigidbody: For velocity-based predictions
    ///
    /// See Also: DroneSwarmManager (flocking behavior), DroneAIController (obstacle avoidance)
    /// </summary>
    public class DroneSwarmCollisionAvoidance : MonoBehaviour
    {
        // ============================================================
        // SECTION: Distance Configuration
        // Purpose: Define detection and avoidance zones
        // ============================================================

        /// <summary>
        /// Radius within which other drones are detected (meters).
        /// Drones beyond this distance are not considered for avoidance.
        /// Range: 3-15 | Default: 5m
        /// </summary>
        [Header("Collision Avoidance Settings")]
        public float avoidanceDistance = 5.0f;

        /// <summary>
        /// Distance at which stronger avoidance forces are applied (meters).
        /// WHY: Creates urgency buffer before collision occurs.
        /// Range: 1-5 | Default: 2.5m
        /// </summary>
        public float safetyDistance = 2.5f;

        /// <summary>
        /// How far ahead to project drone positions for prediction (seconds).
        /// Range: 0.5-3.0 | Default: 1.0s
        /// </summary>
        public float lookAheadTime = 1.0f;

        /// <summary>
        /// Base multiplier for avoidance force application.
        /// Range: 0.5-2.0 | Default: 1.0
        /// </summary>
        public float avoidanceForce = 1.0f;

        /// <summary>
        /// Force applied for vertical separation between drones.
        /// Range: 0.2-1.0 | Default: 0.5
        /// </summary>
        public float verticalSeparationForce = 0.5f;

        /// <summary>
        /// Minimum desired vertical distance between stacked drones (meters).
        /// Range: 1-5 | Default: 2m
        /// </summary>
        public float minVerticalSeparation = 2.0f;

        /// <summary>
        /// Maximum vertical separation to maintain (meters).
        /// WHY: Prevents excessive spreading that breaks formation.
        /// Range: 5-20 | Default: 10m
        /// </summary>
        public float maxVerticalSeparation = 10.0f;

        /// <summary>
        /// Multiplier for avoidance force during emergency maneuvers.
        /// Range: 2.0-5.0 | Default: 2.5×
        /// </summary>
        public float emergencyAvoidanceMultiplier = 2.5f;

        // ============================================================
        // SECTION: Avoidance Strategy Toggles
        // Purpose: Enable/disable avoidance features
        // ============================================================

        /// <summary>
        /// If true, predicts future positions using velocity for early avoidance.
        /// WHY: Prevents collisions between fast-moving drones.
        /// </summary>
        [Header("Avoidance Strategy")]
        public bool predictiveAvoidance = true;

        /// <summary>
        /// If true, higher drone IDs yield more in conflicts.
        /// WHY: Prevents deadlock where both drones avoid in same direction.
        /// </summary>
        public bool usePriorityBasedAvoidance = true;

        /// <summary>
        /// If true, applies vertical separation forces.
        /// WHY: Creates 3D layering in swarm to reduce horizontal conflicts.
        /// </summary>
        public bool useVerticalSeparation = true;

        /// <summary>
        /// If true, activates emergency maneuvers at critical distance.
        /// </summary>
        public bool useEmergencyManeuvers = true;

        /// <summary>
        /// Distance at which emergency vertical maneuvers activate (meters).
        /// Range: 1-3 | Default: 1.5m
        /// </summary>
        public float criticalDistance = 1.5f;

        // ============================================================
        // SECTION: Debug Configuration
        // ============================================================

        /// <summary>Enable/disable gizmo visualization in Scene view.</summary>
        [Header("Debug")]
        public bool showAvoidanceGizmos = true;

        // ============================================================
        // SECTION: Component References
        // ============================================================

        /// <summary>Reference to drone identifier for priority logic.</summary>
        private DroneIdentifier identifier;

        /// <summary>Reference to AI controller.</summary>
        private DroneAIController aiController;

        /// <summary>Reference to movement controller for applying forces.</summary>
        private DroneMovement droneMovement;

        /// <summary>Rigidbody for velocity-based predictions.</summary>
        private Rigidbody rb;

        // ============================================================
        // SECTION: Runtime State
        // ============================================================

        /// <summary>Cached list of nearby drones for this frame.</summary>
        private List<Transform> nearbyDrones = new List<Transform>();

        /// <summary>Calculated avoidance direction and magnitude.</summary>
        private Vector3 avoidanceVector = Vector3.zero;

        /// <summary>Frame offset for distributed detection (based on drone ID).</summary>
        private int detectionFrame = 0;

        /// <summary>
        /// Number of frames to skip between detection updates.
        /// Higher = better performance, lower responsiveness.
        /// </summary>
        private int framesToSkip = 5;

        /// <summary>True when emergency avoidance is active.</summary>
        private bool inEmergencyAvoidance = false;

        /// <summary>Countdown timer for emergency avoidance state.</summary>
        private float emergencyAvoidanceTimer = 0f;

        /// <summary>Time of last collision event (for emergency duration).</summary>
        private float lastCollisionTime = -10f;

        // ============================================================
        // SECTION: Unity Lifecycle
        // Purpose: Initialize references and run detection/avoidance logic
        // ============================================================

        /// <summary>
        /// Initializes component references and configures frame distribution.
        ///
        /// Frame Distribution:
        /// Each drone is assigned a different detectionFrame based on its ID
        /// to prevent all drones from running detection on the same frame.
        /// This distributes CPU load evenly across frames.
        /// </summary>
        void Start()
        {
            // Get references
            identifier = GetComponent<DroneIdentifier>();
            aiController = GetComponent<DroneAIController>();
            droneMovement = GetComponent<DroneMovement>();
            rb = GetComponent<Rigidbody>();

            // Slightly randomize safety distance for each drone to prevent identical behavior
            // WHY: Identical parameters cause synchronized movement artifacts
            if (identifier != null)
            {
                // Add small variation based on drone ID (0 to 0.8m extra)
                safetyDistance += (identifier.droneId % 5) * 0.2f;

                // Distribute detection across frames based on ID
                detectionFrame = identifier.droneId % framesToSkip;
            }
            else
            {
                // Randomize detection frame if no identifier
                detectionFrame = Random.Range(0, framesToSkip);
            }
        }

        /// <summary>
        /// Runs scheduled detection and avoidance calculations.
        ///
        /// Update Logic:
        /// 1. Check for danger-close situations (requires immediate update)
        /// 2. If danger or scheduled frame: run DetectNearbyDrones()
        /// 3. Calculate avoidance vector
        /// 4. Apply avoidance forces to movement
        /// 5. Update emergency avoidance timer
        /// </summary>
        void Update()
        {
            // Check for emergency situations (very close drones)
            bool dangerClose = false;
            
            if (nearbyDrones.Count > 0) {
                foreach (Transform drone in nearbyDrones) {
                    if (drone != null && Vector3.Distance(transform.position, drone.position) < safetyDistance * 0.8f) {
                        dangerClose = true;
                        break;
                    }
                }
            }
            
            // Run detection on schedule or immediately if in danger
            if (dangerClose || Time.frameCount % framesToSkip == detectionFrame)
            {
                DetectNearbyDrones();
                CalculateAvoidanceVector();
                
                if (avoidanceVector.magnitude > 0.01f)
                {
                    ApplyAvoidance();
                }
            }
            
            // Update emergency avoidance timer
            if (inEmergencyAvoidance)
            {
                emergencyAvoidanceTimer -= Time.deltaTime;
                if (emergencyAvoidanceTimer <= 0f)
                {
                    inEmergencyAvoidance = false;
                }
            }
        }

        /// <summary>
        /// Applies vertical separation forces in physics update for smoothness.
        /// </summary>
        void FixedUpdate()
        {
            // Apply vertical separation in FixedUpdate for smoother physics
            if (useVerticalSeparation && nearbyDrones.Count > 0)
            {
                ApplyVerticalSeparation();
            }
        }

        // ============================================================
        // SECTION: Collision Response
        // Purpose: Handle actual drone-to-drone collisions
        // ============================================================

        /// <summary>
        /// Handles collision events with other drones by activating emergency avoidance.
        /// Sets strong avoidance vector away from collision point with vertical component.
        /// </summary>
        void OnCollisionEnter(Collision collision)
        {
            // Check if we've collided with another drone
            DroneIdentifier otherDrone = collision.gameObject.GetComponent<DroneIdentifier>();
            if (otherDrone != null)
            {
                // Trigger emergency avoidance
                inEmergencyAvoidance = true;
                emergencyAvoidanceTimer = 2.0f; // Emergency avoidance for 2 seconds
                lastCollisionTime = Time.time;
                
                // Calculate strong avoidance direction away from collision
                Vector3 collisionNormal = collision.contacts[0].normal;
                avoidanceVector = collisionNormal * 2.0f;
                
                // Add upward component to help separate
                avoidanceVector += Vector3.up * ((identifier.droneId % 2 == 0) ? 1.0f : -1.0f);
                
                Debug.LogWarning($"Drone {gameObject.name} collided with {collision.gameObject.name} - emergency avoidance activated!");
            }
        }

        // ============================================================
        // SECTION: Detection & Avoidance Calculation
        // Purpose: Find nearby drones and calculate avoidance vectors
        // ============================================================

        /// <summary>
        /// Detects all nearby drones within avoidanceDistance.
        /// Uses FindObjectsOfType for simplicity (performance optimized by frame skipping).
        /// </summary>
        private void DetectNearbyDrones()
        {
            nearbyDrones.Clear();
            
            // Find all drones with the DroneIdentifier component
            DroneIdentifier[] allDrones = FindObjectsOfType<DroneIdentifier>();
            
            foreach (DroneIdentifier otherDrone in allDrones)
            {
                // Skip self
                if (otherDrone == identifier || otherDrone.gameObject == gameObject)
                    continue;
                
                // Skip destroyed or disabled drones
                if (otherDrone == null || !otherDrone.gameObject.activeInHierarchy)
                    continue;
                
                // Check distance
                float distance = Vector3.Distance(transform.position, otherDrone.transform.position);
                if (distance < avoidanceDistance)
                {
                    nearbyDrones.Add(otherDrone.transform);
                }
            }
        }
        
        /// <summary>
        /// Calculates the avoidance vector based on nearby drones.
        /// </summary>
        private void CalculateAvoidanceVector()
        {
            // Only recalculate if not in emergency mode
            if (inEmergencyAvoidance && Time.time - lastCollisionTime < 1.0f)
            {
                // Keep using the emergency avoidance vector
                return;
            }
            
            avoidanceVector = Vector3.zero;
            
            if (nearbyDrones.Count == 0)
                return;
                
            Vector3 strongAvoidance = Vector3.zero;
            bool emergencySituation = false;
            
            foreach (Transform otherDrone in nearbyDrones)
            {
                if (otherDrone == null)
                    continue;
                
                Vector3 toOtherDrone = otherDrone.position - transform.position;
                float distance = toOtherDrone.magnitude;
                
                if (distance < 0.1f) // Prevent division by zero
                    continue;
                    
                // Basic avoidance - move away from other drone
                Vector3 avoidDir = -toOtherDrone.normalized;
                float avoidStrength = 1.0f - (distance / avoidanceDistance);
                avoidStrength = Mathf.Clamp01(avoidStrength);
                
                // Calculate stronger avoidance when very close
                if (distance < safetyDistance)
                {
                    avoidStrength = Mathf.Pow(avoidStrength, 0.5f) * 2.0f; // Stronger response
                }
                
                // Critical proximity - add even stronger avoidance
                if (distance < safetyDistance * 0.7f)
                {
                    Vector3 emergencyAvoid = -toOtherDrone.normalized * (safetyDistance / (distance + 0.1f));
                    strongAvoidance += emergencyAvoid * 2.0f;
                    emergencySituation = true;
                }
                
                // Predictive avoidance - consider velocity
                if (predictiveAvoidance && rb != null)
                {
                    Rigidbody otherRb = otherDrone.GetComponent<Rigidbody>();
                    if (otherRb != null)
                    {
                        // Calculate time to closest approach
                        Vector3 relativeVelocity = otherRb.linearVelocity - rb.linearVelocity;
                        Vector3 relativePosition = otherDrone.position - transform.position;
                        
                        // Project relative position onto relative velocity
                        float relativeSpeed = relativeVelocity.magnitude;
                        if (relativeSpeed > 0.1f) // Prevent division by zero
                        {
                            Vector3 velDir = relativeVelocity.normalized;
                            float dot = Vector3.Dot(relativePosition, velDir);
                            
                            // Calculate closest approach point
                            Vector3 closestPoint = relativePosition - velDir * dot;
                            float closestDistance = closestPoint.magnitude;
                            
                            // If predicted to get close, add stronger avoidance
                            if (closestDistance < safetyDistance * 1.2f && dot > 0) // If approaching
                            {
                                // Calculate time to closest approach
                                float timeToClosest = dot / relativeSpeed;
                                
                                if (timeToClosest < lookAheadTime)
                                {
                                    // More urgent as time to collision decreases
                                    float urgencyFactor = 1.0f - (timeToClosest / lookAheadTime);
                                    urgencyFactor = Mathf.Pow(urgencyFactor, 2); // Exponential increase in urgency
                                    avoidStrength += urgencyFactor * 1.5f;
                                    
                                    // Add perpendicular avoidance (sidestep)
                                    Vector3 sideStepDir = Vector3.Cross(Vector3.up, velDir).normalized;
                                    
                                    // Choose side based on current position
                                    if (Vector3.Dot(sideStepDir, relativePosition) < 0)
                                    {
                                        sideStepDir = -sideStepDir;
                                    }
                                    
                                    // Add more sidestep avoidance when collision is imminent
                                    avoidDir = Vector3.Lerp(avoidDir, sideStepDir, urgencyFactor * 0.7f);
                                    
                                    // For very imminent collisions, add strong vertical component
                                    if (timeToClosest < lookAheadTime * 0.3f && closestDistance < safetyDistance * 0.8f)
                                    {
                                        float verticalBias = (identifier != null && identifier.droneId % 2 == 0) ? 1.0f : -1.0f;
                                        avoidDir += Vector3.up * verticalBias * urgencyFactor;
                                        emergencySituation = true;
                                    }
                                }
                            }
                        }
                    }
                }
                
                // Priority-based avoidance - higher ID drones yield more
                if (usePriorityBasedAvoidance && identifier != null)
                {
                    DroneIdentifier otherIdentifier = otherDrone.GetComponent<DroneIdentifier>();
                    if (otherIdentifier != null)
                    {
                        if (identifier.droneId > otherIdentifier.droneId)
                        {
                            // This drone has lower priority, so avoid more
                            avoidStrength *= 1.5f;
                        }
                    }
                }
                
                // Add this avoidance contribution
                avoidanceVector += avoidDir * avoidStrength;
            }
            
            // Add strong emergency avoidance if needed
            if (emergencySituation && strongAvoidance.magnitude > 0.01f)
            {
                avoidanceVector += strongAvoidance;
                inEmergencyAvoidance = true;
                emergencyAvoidanceTimer = 1.0f;
            }
            
            // Normalize, but preserve magnitude up to a reasonable limit
            if (avoidanceVector.magnitude > 0.01f)
            {
                float mag = Mathf.Min(avoidanceVector.magnitude, inEmergencyAvoidance ? 3.0f : 2.0f);
                avoidanceVector = avoidanceVector.normalized * mag;
            }
        }
        
        /// <summary>
        /// Applies the avoidance vector to drone movement.
        /// </summary>
        private void ApplyAvoidance()
        {
            if (droneMovement == null)
                return;
                
            // Determine avoidance strength 
            float currentAvoidanceForce = avoidanceForce;
            if (inEmergencyAvoidance)
            {
                currentAvoidanceForce *= emergencyAvoidanceMultiplier;
            }
            
            // Convert global avoidance vector to local space
            Vector3 localAvoid = transform.InverseTransformDirection(avoidanceVector);
            
            // Calculate input values with stronger response curve for more urgent avoidance
            float pitchInput = -Mathf.Clamp(localAvoid.z * 1.5f, -1f, 1f) * currentAvoidanceForce;
            float rollInput = -Mathf.Clamp(localAvoid.x * 1.5f, -1f, 1f) * currentAvoidanceForce;
            float yawInput = Mathf.Clamp(Vector3.SignedAngle(transform.forward, avoidanceVector, Vector3.up) / 90f, -1f, 1f) * currentAvoidanceForce;
            
            // Apply to drone movement
            droneMovement.PitchForce(pitchInput);
            droneMovement.RollForce(rollInput);
            droneMovement.YawForce(yawInput);
            
            // Emergency vertical avoidance when collision is imminent
            if (useEmergencyManeuvers && (avoidanceVector.magnitude > 1.5f || inEmergencyAvoidance))
            {
                bool anyDroneDirectlyAbove = false;
                bool anyDroneDirectlyBelow = false;
                bool criticallyClose = false;
                
                foreach (Transform otherDrone in nearbyDrones)
                {
                    if (otherDrone == null) continue;
                    
                    // Check if drone is directly above or below with minimal horizontal distance
                    Vector3 horizontalDiff = otherDrone.position - transform.position;
                    float verticalDiff = horizontalDiff.y;
                    horizontalDiff.y = 0;  // zero out vertical component
                    
                    if (horizontalDiff.magnitude < safetyDistance * 0.8f)
                    {
                        if (verticalDiff > 0)
                            anyDroneDirectlyAbove = true;
                        if (verticalDiff < 0)
                            anyDroneDirectlyBelow = true;
                            
                        if (horizontalDiff.magnitude < criticalDistance)
                            criticallyClose = true;
                    }
                }
                
                // Determine emergency vertical avoidance direction
                float throttleInput = 0f;
                
                if (criticallyClose)
                {
                    // In critically close situations, use drone ID to determine up/down
                    // to prevent drones from fighting over the same space
                    if (identifier != null)
                    {
                        throttleInput = (identifier.droneId % 2 == 0) ? 0.8f : -0.8f;
                    }
                    else
                    {
                        // If no identifier, choose random direction
                        throttleInput = (Random.value > 0.5f) ? 0.8f : -0.8f;
                    }
                }
                else if (anyDroneDirectlyAbove && !anyDroneDirectlyBelow)
                {
                    // Go down if drone above
                    throttleInput = -0.7f;
                }
                else if (anyDroneDirectlyBelow && !anyDroneDirectlyAbove)
                {
                    // Go up if drone below
                    throttleInput = 0.7f;
                }
                else if (anyDroneDirectlyAbove && anyDroneDirectlyBelow)
                {
                    // If both above and below, use ID to determine
                    throttleInput = (identifier != null && identifier.droneId % 2 == 0) ? 0.7f : -0.7f;
                }
                
                if (Mathf.Abs(throttleInput) > 0.1f)
                {
                    droneMovement.ThrottleForce(throttleInput);
                }
            }
        }
        
        /// <summary>
        /// Applies vertical separation between drones for better swarm distribution.
        /// </summary>
        private void ApplyVerticalSeparation()
        {
            if (droneMovement == null || rb == null || identifier == null)
                return;
                
            float verticalForce = 0f;
            
            // Add height bias based on drone ID to ensure consistent vertical ordering
            if (identifier != null)
            {
                // Small constant bias based on ID (about 0.5 to 1.5 meters difference)
                float heightBias = (identifier.droneId % 10) * 0.2f;
                verticalForce += heightBias * 0.3f;
            }
            
            foreach (Transform otherDrone in nearbyDrones)
            {
                if (otherDrone == null)
                    continue;
                    
                DroneIdentifier otherIdentifier = otherDrone.GetComponent<DroneIdentifier>();
                if (otherIdentifier == null)
                    continue;
                
                // Check horizontal distance
                Vector3 horizontalDiff = otherDrone.position - transform.position;
                float verticalDiff = horizontalDiff.y;
                horizontalDiff.y = 0; // zero out vertical component
                float horizontalDistance = horizontalDiff.magnitude;
                
                // Apply stronger vertical separation when horizontally close
                if (horizontalDistance < safetyDistance * 1.5f)
                {
                    // Drones with lower IDs fly higher, higher IDs fly lower
                    if (identifier.droneId < otherIdentifier.droneId)
                    {
                        // This drone should be higher
                        if (verticalDiff < minVerticalSeparation)
                        {
                            float separationIntensity = 1.0f - (verticalDiff / minVerticalSeparation);
                            verticalForce += verticalSeparationForce * separationIntensity;
                        }
                    }
                    else
                    {
                        // This drone should be lower
                        if (verticalDiff > -minVerticalSeparation)
                        {
                            float separationIntensity = 1.0f - (-verticalDiff / minVerticalSeparation);
                            verticalForce -= verticalSeparationForce * separationIntensity;
                        }
                    }
                    
                    // Extra vertical separation based on horizontal proximity
                    float proximityFactor = 1.0f - (horizontalDistance / (safetyDistance * 1.5f));
                    if (proximityFactor > 0) {
                        // More vertical separation when horizontally closer
                        if (identifier.droneId < otherIdentifier.droneId) {
                            verticalForce += proximityFactor * 0.5f;
                        } else {
                            verticalForce -= proximityFactor * 0.5f;
                        }
                    }
                }
                
                // Cap maximum vertical separation
                if (Mathf.Abs(verticalDiff) > maxVerticalSeparation)
                {
                    // If we're beyond the max separation, apply slight force to return to range
                    if (verticalDiff > 0) {
                        verticalForce -= 0.2f;
                    } else {
                        verticalForce += 0.2f;
                    }
                }
            }
            
            // Apply vertical force with clamping
            if (Mathf.Abs(verticalForce) > 0.01f)
            {
                droneMovement.ThrottleForce(Mathf.Clamp(verticalForce, -1f, 1f));
            }
        }
        
        void OnDrawGizmos()
        {
            if (!showAvoidanceGizmos || !Application.isPlaying)
                return;
                
            // Draw avoidance distance
            Gizmos.color = new Color(1, 1, 0, 0.1f);
            Gizmos.DrawWireSphere(transform.position, avoidanceDistance);
            
            // Draw safety distance
            Gizmos.color = new Color(1, 0, 0, 0.2f);
            Gizmos.DrawWireSphere(transform.position, safetyDistance);
            
            // Draw critical distance
            if (useEmergencyManeuvers)
            {
                Gizmos.color = new Color(1, 0, 0, 0.4f);
                Gizmos.DrawWireSphere(transform.position, criticalDistance);
            }
            
            // Draw avoidance vector
            if (avoidanceVector.magnitude > 0.01f)
            {
                if (inEmergencyAvoidance)
                {
                    Gizmos.color = Color.red;
                    Gizmos.DrawRay(transform.position, avoidanceVector * 3f);
                    Gizmos.DrawSphere(transform.position + avoidanceVector, 0.3f);
                }
                else
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawRay(transform.position, avoidanceVector * 2f);
                }
                
                // Draw predicted position
                if (rb != null && predictiveAvoidance)
                {
                    Gizmos.color = new Color(1, 0.5f, 0, 0.7f);
                    Gizmos.DrawWireSphere(transform.position + rb.linearVelocity * lookAheadTime, 0.5f);
                }
            }
            
            // Draw connections to nearby drones
            foreach (Transform otherDrone in nearbyDrones)
            {
                if (otherDrone == null)
                    continue;
                    
                float distance = Vector3.Distance(transform.position, otherDrone.position);
                float t = distance / avoidanceDistance;
                
                // Color gradient from red (close) to green (far)
                Color lineColor = Color.Lerp(Color.red, Color.green, t);
                lineColor.a = 0.7f;
                Gizmos.color = lineColor;
                Gizmos.DrawLine(transform.position, otherDrone.position);
                
                // Show critical connections
                if (distance < safetyDistance)
                {
                    Gizmos.color = Color.red;
                    Vector3 midPoint = Vector3.Lerp(transform.position, otherDrone.position, 0.5f);
                    Gizmos.DrawSphere(midPoint, 0.2f);
                }
            }
        }
    }
}