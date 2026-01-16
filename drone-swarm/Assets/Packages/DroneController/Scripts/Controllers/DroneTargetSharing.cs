using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;


namespace DroneController
{
    /// <summary>
    /// Enhanced target sharing component that improves coordination between drones.
    /// Ensures reliable target information propagation across the swarm.
    ///
    /// System Overview:
    /// This component enables drones to share target information with each other,
    /// creating coordinated attacks. When one drone detects a target, it broadcasts
    /// this information to nearby drones within communication range.
    ///
    /// Information Flow:
    ///   ┌──────────────────┐     ┌──────────────────┐     ┌──────────────────┐
    ///   │  Drone A Detects │────▶│  Broadcast to    │────▶│  Drones B,C,D    │
    ///   │     Target       │     │  Nearby Drones   │     │  Receive Target  │
    ///   └──────────────────┘     └──────────────────┘     └──────────────────┘
    ///                                   │
    ///                                   ▼
    ///                          ┌──────────────────┐
    ///                          │  Retransmit up   │
    ///                          │  to 3 times      │
    ///                          └──────────────────┘
    ///
    /// Attack Formation:
    /// When multiple drones attack the same target, they coordinate positions
    /// in a circular formation around the target to prevent collisions:
    ///   - Each drone gets an angle based on its ID (36° per drone, 10 positions)
    ///   - Height is staggered based on ID to create 3D formation
    ///
    /// Event Integration:
    /// - OnTargetDetected: Triggers target sharing to swarm
    /// - OnTargetConfirmed: High-priority sharing, forces attack state
    /// - OnTargetLost: Delayed clear to prevent oscillation
    /// - OnMissionStateChanged: Shares state transitions with swarm
    ///
    /// Dependencies:
    /// - DroneTargetTracker: Source of target detection events
    /// - DroneMissionSystem: Controls state transitions
    /// - DroneIdentifier: Provides unique ID for formation positioning
    ///
    /// See Also: DroneExplosionController (also broadcasts targets), DroneTargetTracker (detection)
    /// </summary>
    public class DroneTargetSharing : MonoBehaviour
    {
        // ============================================================
        // SECTION: Communication Configuration
        // Purpose: Define range and timing for target broadcasts
        // ============================================================

        /// <summary>
        /// Maximum distance for target information broadcast (meters).
        /// Drones beyond this range won't receive target updates.
        /// Range: 50-300 | Default: 150m
        /// </summary>
        [Header("Communication Settings")]
        public float communicationRange = 150f;

        /// <summary>
        /// Minimum time between broadcast transmissions (seconds).
        /// WHY: Prevents network spam while ensuring timely updates.
        /// Range: 0.2-2.0 | Default: 0.5s
        /// </summary>
        public float communicationInterval = 0.5f;

        /// <summary>
        /// Maximum number of retransmissions per target detection.
        /// WHY: Ensures reliability while preventing infinite broadcasts.
        /// Range: 1-5 | Default: 3
        /// </summary>
        public int maxRetransmissions = 3;

        // ============================================================
        // SECTION: Target Sharing Behavior
        // Purpose: Control automatic sharing and state forcing
        // ============================================================

        /// <summary>If true, automatically shares targets when detected.</summary>
        [Header("Target Sharing")]
        public bool shareTargetsAutomatically = true;

        /// <summary>
        /// Delay before first target broadcast (seconds).
        /// WHY: Short delay allows target tracker to stabilize detection.
        /// Range: 0.1-1.0 | Default: 0.2s
        /// </summary>
        public float targetShareDelay = 0.2f;

        /// <summary>
        /// If true, forces receiving drones into Pursuing state.
        /// WHY: Ensures drones react immediately to shared targets.
        /// </summary>
        public bool forcePursueOnShare = true;

        // ============================================================
        // SECTION: Attack Formation Coordination
        // Purpose: Coordinate drone positions during group attacks
        // ============================================================

        /// <summary>
        /// If true, drones coordinate circular formation around target.
        /// WHY: Prevents mid-air collisions during coordinated attacks.
        /// </summary>
        [Header("Advanced Coordination")]
        public bool enableRoleBasedCoordination = true;

        /// <summary>
        /// Interval for recalculating formation positions (seconds).
        /// Range: 0.5-3.0 | Default: 1.5s
        /// </summary>
        public float coordinationUpdateInterval = 1.5f;

        /// <summary>
        /// Radius of circular attack formation around target (meters).
        /// Range: 5-20 | Default: 8m
        /// </summary>
        public float attackFormationSpacing = 8f;

        // ============================================================
        // SECTION: Component References
        // Purpose: Cache references to required components
        // ============================================================

        /// <summary>Reference to target detection component.</summary>
        private DroneTargetTracker targetTracker;

        /// <summary>Reference to mission state machine.</summary>
        private DroneMissionSystem missionSystem;

        /// <summary>Reference to unique drone identifier.</summary>
        private DroneIdentifier identifier;

        /// <summary>Currently tracked target transform.</summary>
        private Transform currentTarget;

        /// <summary>True while actively broadcasting target data.</summary>
        private bool isSharing = false;

        /// <summary>Count of transmissions for current target detection.</summary>
        private int transmissionCount = 0;

        // ============================================================
        // SECTION: Target State
        // Purpose: Track target information for sharing
        // ============================================================

        /// <summary>Last known world position of target.</summary>
        private Vector3 lastKnownTargetPosition;

        /// <summary>Time.time when target was first detected.</summary>
        private float targetDetectionTime = 0f;

        /// <summary>True if target has been confirmed (within confirmation radius).</summary>
        private bool hasConfirmedTarget = false;

        /// <summary>Visual marker at target location.</summary>
        private GameObject targetBeacon;

        /// <summary>
        /// Data structure for target information shared between drones.
        /// </summary>
        private struct TargetData
        {
            public Transform target;
            public Vector3 position;
            public float detectionTime;
            public int sourceDroneId;
        }

        // ============================================================
        // SECTION: Drone Network Cache
        // Purpose: Maintain list of nearby drones for efficient broadcast
        // ============================================================

        /// <summary>Cached list of nearby drones (updated every 3 seconds).</summary>
        private List<GameObject> nearbyDrones = new List<GameObject>();

        /// <summary>Time of last drone scan (for cache staleness).</summary>
        private float lastDroneScanTime = 0f;

        // ============================================================
        // SECTION: Unity Lifecycle
        // Purpose: Initialize components and subscribe to events
        // ============================================================

        /// <summary>
        /// Initializes component references, subscribes to events, and starts coroutines.
        ///
        /// Coroutines Started:
        /// - CheckForOtherDroneTargets: Looks for targets from nearby drones
        /// - CoordinateAttackFormation: Manages circular formation (if enabled)
        /// - ScanForNearbyDrones: Updates drone network cache
        /// </summary>
        void Start()
        {
            targetTracker = GetComponent<DroneTargetTracker>();
            missionSystem = GetComponent<DroneMissionSystem>();
            identifier = GetComponent<DroneIdentifier>();

            if (targetTracker == null)
            {
                Debug.LogWarning("DroneTargetSharing requires DroneTargetTracker component!");
                enabled = false;
                return;
            }

            // Subscribe to target detection events
            targetTracker.OnTargetDetected += HandleTargetDetected;
            targetTracker.OnTargetLost += HandleTargetLost;
            targetTracker.OnTargetConfirmed += HandleTargetConfirmed;

            // Subscribe to mission state changes if available
            if (missionSystem != null)
            {
                missionSystem.OnMissionStateChanged += HandleMissionStateChanged;
            }

            // Start checking for nearby drone targets
            StartCoroutine(CheckForOtherDroneTargets());

            // Start coordination if enabled
            if (enableRoleBasedCoordination)
            {
                StartCoroutine(CoordinateAttackFormation());
            }

            // Scan for nearby drones periodically
            StartCoroutine(ScanForNearbyDrones());
        }

        /// <summary>
        /// Unsubscribes from all events and cleans up visual markers.
        /// </summary>
        void OnDestroy()
        {
            // Unsubscribe from events
            if (targetTracker != null)
            {
                targetTracker.OnTargetDetected -= HandleTargetDetected;
                targetTracker.OnTargetLost -= HandleTargetLost;
                targetTracker.OnTargetConfirmed -= HandleTargetConfirmed;
            }
            
            if (missionSystem != null)
            {
                missionSystem.OnMissionStateChanged -= HandleMissionStateChanged;
            }
            
            // Clean up beacon
            if (targetBeacon != null)
            {
                Destroy(targetBeacon);
            }
        }

        // ============================================================
        // SECTION: Event Handlers
        // Purpose: Respond to target detection and mission state changes
        // ============================================================

        /// <summary>
        /// Handles target detection events from DroneTargetTracker.
        /// Stores target info, initiates sharing, and transitions to attack.
        /// </summary>
        private void HandleTargetDetected(Transform target, Vector3 position)
        {
            // Store target info
            currentTarget = target;
            lastKnownTargetPosition = position;
            targetDetectionTime = Time.time;
            
            // Log detection with more detail
            Debug.Log($"Drone {gameObject.name} detected target at {position}, initiating swarm response");
            
            if (shareTargetsAutomatically && !isSharing)
            {
                // Reset transmission count and start sharing
                transmissionCount = 0;
                StartCoroutine(ShareTargetData());
            }
            
            // Create a beacon at the target position
            CreateTargetBeacon(position);
            
            // Force our own mission system to attack if it's not already
            if (missionSystem != null && missionSystem.currentState != DroneMissionState.Attacking)
            {
                // Ensure proper transition from detecting to pursuing to attacking
                if (missionSystem.currentState != DroneMissionState.Pursuing)
                {
                    missionSystem.ChangeState(DroneMissionState.Pursuing);
                }
                
                // After a short delay, force attack
                StartCoroutine(DelayedAttackTransition());
            }
        }
        
        /// <summary>
        /// Handles target confirmation events
        /// </summary>
        private void HandleTargetConfirmed(Transform target, Vector3 position)
        {
            hasConfirmedTarget = true;
            
            // When target is confirmed, notify other drones with high priority
            if (shareTargetsAutomatically)
            {
                // Send an immediate notification
                StartCoroutine(ShareTargetData(true));
            }
            
            // Force our own mission system to attack immediately
            if (missionSystem != null && missionSystem.currentState != DroneMissionState.Attacking)
            {
                missionSystem.ForceAttackState();
            }
        }
        
        /// <summary>
        /// Transitions to attack after a short delay
        /// </summary>
        private IEnumerator DelayedAttackTransition()
        {
            // Give time for pursuit to initialize
            yield return new WaitForSeconds(1.5f);
            
            // If still in pursuing state and target is valid
            if (missionSystem != null && currentTarget != null && 
                missionSystem.currentState == DroneMissionState.Pursuing)
            {
                // Force attack
                missionSystem.ForceAttackState();
                Debug.Log($"Drone {gameObject.name} transitioning from pursue to attack");
            }
        }
        
        /// <summary>
        /// Handles mission state change events
        /// </summary>
        private void HandleMissionStateChanged(DroneMissionState oldState, DroneMissionState newState)
        {
            // If transitioning to attacking state, share this info
            if (newState == DroneMissionState.Attacking && shareTargetsAutomatically)
            {
                // High priority sharing on attack state transition
                StartCoroutine(ShareTargetData(true));
            }
        }
        
        /// <summary>
        /// Handles target loss events
        /// </summary>
        private void HandleTargetLost(Transform target, Vector3 position)
        {
            // Don't clear target immediately, store last known position
            lastKnownTargetPosition = position;
            hasConfirmedTarget = false;
            
            // Don't clear current target reference immediately
            // This helps prevent oscillation between states
            StartCoroutine(DelayedTargetClear());
        }
        
        /// <summary>
        /// Clears target reference after a delay
        /// </summary>
        private IEnumerator DelayedTargetClear()
        {
            // Wait before actually clearing target
            yield return new WaitForSeconds(5.0f);
            
            // If target hasn't been reacquired, clear it
            if (!targetTracker.targetDetected)
            {
                currentTarget = null;
                
                // Clean up beacon
                if (targetBeacon != null)
                {
                    Destroy(targetBeacon);
                    targetBeacon = null;
                }
            }
        }

        // ============================================================
        // SECTION: Visual Feedback
        // Purpose: Create and animate target beacons for debugging
        // ============================================================

        /// <summary>
        /// Creates a glowing red sphere at target location for visual feedback.
        /// Includes point light and pulsing animation.
        /// </summary>
        private void CreateTargetBeacon(Vector3 position)
        {
            // Clean up existing beacon
            if (targetBeacon != null)
            {
                Destroy(targetBeacon);
            }
            
            // Create a new marker
            targetBeacon = new GameObject("TargetBeacon");
            targetBeacon.transform.position = position;
            
            // Add a visual effect
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.transform.parent = targetBeacon.transform;
            sphere.transform.localScale = Vector3.one * 2f;
            
            // Make it red and glowing
            Renderer renderer = sphere.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.color = Color.red;
                renderer.material.EnableKeyword("_EMISSION");
                renderer.material.SetColor("_EmissionColor", Color.red * 3f);
            }
            
            // Add a light
            Light light = targetBeacon.AddComponent<Light>();
            light.color = Color.red;
            light.intensity = 2f;
            light.range = 15f;
            
            // Add a simple rotation animation
            StartCoroutine(AnimateBeacon(targetBeacon));
        }
        
        /// <summary>
        /// Animates the beacon with rotation and pulsing
        /// </summary>
        private IEnumerator AnimateBeacon(GameObject beacon)
        {
            if (beacon == null) yield break;
            
            float startTime = Time.time;
            
            while (beacon != null)
            {
                // Rotate beacon
                beacon.transform.Rotate(Vector3.up, 150f * Time.deltaTime);
                
                // Pulse scale
                float pulseScale = 1.0f + 0.2f * Mathf.Sin((Time.time - startTime) * 5.0f);
                beacon.transform.localScale = Vector3.one * pulseScale;
                
                // Update position to track target if available
                if (currentTarget != null)
                {
                    beacon.transform.position = currentTarget.position;
                }
                
                yield return null;
            }
        }

        // ============================================================
        // SECTION: Target Broadcasting
        // Purpose: Share target information with nearby drones
        // ============================================================

        /// <summary>
        /// Coroutine that broadcasts target data to nearby drones.
        ///
        /// Algorithm:
        /// 1. Check transmission limits (unless high priority)
        /// 2. Wait for targetShareDelay (shorter for high priority)
        /// 3. Iterate through cached nearby drones
        /// 4. Call NotifyDroneOfTarget for each
        /// 5. Schedule retransmission if below maxRetransmissions
        /// </summary>
        /// <param name="highPriority">If true, uses shorter delay and ignores limits</param>
        private IEnumerator ShareTargetData(bool highPriority = false)
        {
            if (currentTarget == null) yield break;
            
            // Check transmission limits
            if (transmissionCount >= maxRetransmissions && !highPriority)
            {
                Debug.Log($"Drone {gameObject.name} reached max retransmissions: {transmissionCount}");
                yield break;
            }
            
            isSharing = true;
            
            // Shorter delay for high priority messages
            yield return new WaitForSeconds(highPriority ? 0.1f : targetShareDelay);
            
            // Increment the transmission counter
            transmissionCount++;
            
            // Use cached nearby drones
            int notifiedCount = 0;
            foreach (GameObject drone in nearbyDrones)
            {
                if (drone == null || drone == gameObject) continue;
                
                // Notify this drone
                if (NotifyDroneOfTarget(drone))
                {
                    notifiedCount++;
                }
            }
            
            if (notifiedCount > 0)
            {
                Debug.Log($"Drone {gameObject.name} shared target with {notifiedCount} nearby drones");
            }
            
            // Wait before allowing another share
            yield return new WaitForSeconds(communicationInterval);
            
            isSharing = false;
            
            // Schedule another transmission if needed and below the limit
            if (shareTargetsAutomatically && currentTarget != null && transmissionCount < maxRetransmissions)
            {
                StartCoroutine(ShareTargetData());
            }
        }
        
        /// <summary>
        /// Notifies a specific drone about our target
        /// </summary>
        private bool NotifyDroneOfTarget(GameObject drone)
        {
            if (drone == null) return false;
            
            // Get components
            DroneTargetTracker otherTracker = drone.GetComponent<DroneTargetTracker>();
            DroneMissionSystem otherMission = drone.GetComponent<DroneMissionSystem>();
            DroneTargetSharing otherSharing = drone.GetComponent<DroneTargetSharing>();
            
            if (otherTracker == null) return false;
            
            bool successful = false;
            
            // Share target with this drone
            otherTracker.AssignTarget(currentTarget);
            successful = true;
            
            // Update mission state
            if (otherMission != null)
            {
                if (forcePursueOnShare)
                {
                    // Force state based on our own state
                    if (missionSystem != null && missionSystem.currentState == DroneMissionState.Attacking)
                    {
                        // If we're attacking, make the other drone attack too
                        otherMission.ForceAttackTarget(currentTarget);
                    }
                    else if (otherMission.currentState != DroneMissionState.Pursuing &&
                             otherMission.currentState != DroneMissionState.Attacking)
                    {
                        // Otherwise just make sure they're at least pursuing
                        otherMission.ChangeState(DroneMissionState.Pursuing);
                    }
                }
            }
            
            // Inform the other drone's sharing component
            if (otherSharing != null)
            {
                // Update their confirmed target status
                if (hasConfirmedTarget)
                {
                    otherSharing.SetConfirmedTarget(currentTarget, lastKnownTargetPosition);
                }
            }
            
            return successful;
        }
        
        /// <summary>
        /// Sets a confirmed target from another drone
        /// </summary>
        public void SetConfirmedTarget(Transform target, Vector3 position)
        {
            // Only accept if we don't already have a confirmed target
            if (!hasConfirmedTarget && target != null)
            {
                currentTarget = target;
                lastKnownTargetPosition = position;
                hasConfirmedTarget = true;
                
                // Create beacon
                CreateTargetBeacon(position);
                
                // Update our tracker
                if (targetTracker != null)
                {
                    targetTracker.AssignTarget(target);
                }
                
                // Update mission system
                if (missionSystem != null && missionSystem.currentState != DroneMissionState.Attacking)
                {
                    missionSystem.ForceAttackTarget(target);
                }
            }
        }

        // ============================================================
        // SECTION: Drone Network Management
        // Purpose: Maintain cache of nearby drones and acquire targets
        // ============================================================

        /// <summary>
        /// Coroutine that periodically scans for nearby drones using Physics.OverlapSphere.
        /// Updates nearbyDrones cache every 3 seconds.
        /// WHY: Caching reduces per-frame physics queries during target sharing.
        /// </summary>
        private IEnumerator ScanForNearbyDrones()
        {
            while (enabled)
            {
                // Update the nearby drones cache
                Collider[] colliders = Physics.OverlapSphere(transform.position, communicationRange);
                nearbyDrones.Clear();
                
                foreach (Collider col in colliders)
                {
                    // Skip self
                    if (col.gameObject == gameObject) continue;
                    
                    // Check if it's a drone
                    DroneTargetSharing otherSharing = col.GetComponent<DroneTargetSharing>();
                    if (otherSharing != null)
                    {
                        nearbyDrones.Add(col.gameObject);
                    }
                }
                
                lastDroneScanTime = Time.time;
                
                // Scan every 3 seconds is sufficient
                yield return new WaitForSeconds(3.0f);
            }
        }
        
        /// <summary>
        /// Periodically checks for targets that other drones might have found
        /// </summary>
        private IEnumerator CheckForOtherDroneTargets()
        {
            while (enabled)
            {
                // Check if we need target information
                if (currentTarget == null && missionSystem != null && 
                    missionSystem.currentState != DroneMissionState.Attacking)
                {
                    FindTargetsFromOtherDrones();
                }
                
                // Wait before checking again, using varied intervals to prevent update spikes
                float interval = communicationInterval + (identifier != null ? identifier.droneId * 0.05f : 0);
                yield return new WaitForSeconds(interval);
            }
        }
        
        /// <summary>
        /// Looks for targets that other drones have found
        /// </summary>
        private void FindTargetsFromOtherDrones()
        {
            // Sort drones by distance
            nearbyDrones.Sort((a, b) => 
                Vector3.Distance(transform.position, a.transform.position).CompareTo(
                Vector3.Distance(transform.position, b.transform.position)));
            
            foreach (GameObject drone in nearbyDrones)
            {
                // Skip self
                if (drone == null || drone == gameObject) continue;
                
                // Check if this drone has a target
                DroneTargetTracker otherTracker = drone.GetComponent<DroneTargetTracker>();
                if (otherTracker != null && otherTracker.targetDetected && otherTracker.currentTarget != null)
                {
                    // Use this target
                    targetTracker.AssignTarget(otherTracker.currentTarget);
                    
                    // Store target info
                    currentTarget = otherTracker.currentTarget;
                    lastKnownTargetPosition = otherTracker.lastKnownTargetPosition;
                    
                    // Check if the other drone has confirmed the target
                    DroneTargetSharing otherSharing = drone.GetComponent<DroneTargetSharing>();
                    if (otherSharing != null && otherSharing.HasConfirmedTarget())
                    {
                        hasConfirmedTarget = true;
                    }
                    
                    // Update mission system with priority based on confirmation status
                    if (missionSystem != null)
                    {
                        if (hasConfirmedTarget)
                        {
                            // If confirmed, force attack
                            missionSystem.ForceAttackTarget(currentTarget);
                        }
                        else
                        {
                            // Otherwise pursue
                            missionSystem.ChangeState(DroneMissionState.Pursuing);
                        }
                    }
                    
                    // Create beacon
                    CreateTargetBeacon(lastKnownTargetPosition);
                    
                    Debug.Log($"Drone {gameObject.name} acquired target from {drone.name}: {currentTarget.name}");
                    break;
                }
            }
        }
        
        /// <summary>
        /// Provides public access to confirmed target status.
        /// </summary>
        /// <returns>True if this drone has a confirmed target</returns>
        public bool HasConfirmedTarget()
        {
            return hasConfirmedTarget && currentTarget != null;
        }

        // ============================================================
        // SECTION: Attack Formation Coordination
        // Purpose: Position drones in circular formation around target
        // ============================================================

        /// <summary>
        /// Coroutine that coordinates circular attack formation around target.
        ///
        /// Formation Algorithm:
        /// - Each drone gets unique angle: droneId × 36° (10 positions)
        /// - Radius = attackFormationSpacing (default 8m)
        /// - Height staggered: base + (droneId % 3) × 2m
        ///
        /// WHY: Circular formation prevents mid-air collisions
        /// and creates multiple attack vectors.
        /// </summary>
        private IEnumerator CoordinateAttackFormation()
        {
            while (enabled)
            {
                // Only coordinate when in attacking state
                if (missionSystem != null && missionSystem.currentState == DroneMissionState.Attacking && 
                    currentTarget != null && identifier != null)
                {
                    // Calculate our position in the attack formation
                    Vector3 formationPosition = CalculateFormationPosition();
                    
                    // Use this position as intermediate waypoint when close to target
                    float distanceToTarget = Vector3.Distance(transform.position, currentTarget.position);
                    if (distanceToTarget < attackFormationSpacing * 2f)
                    {
                        // Create temporary target
                        GameObject tempTarget = new GameObject("FormationPoint");
                        tempTarget.transform.position = formationPosition;
                        
                        // Set as AI target
                        DroneAIController aiController = GetComponent<DroneAIController>();
                        if (aiController != null)
                        {
                            aiController.SetTarget(tempTarget.transform);
                        }
                        
                        // Destroy after short time
                        Destroy(tempTarget, 1.0f);
                    }
                }
                
                // Update formation periodically
                yield return new WaitForSeconds(coordinationUpdateInterval);
            }
        }
        
        /// <summary>
        /// Calculates the drone's position in an attack formation
        /// </summary>
        private Vector3 CalculateFormationPosition()
        {
            if (currentTarget == null || identifier == null) return transform.position;
            
            // Form a circular formation around the target
            float angle = (identifier.droneId * 36f) % 360f; // 10 drones evenly spaced
            float radius = attackFormationSpacing;
            
            // Calculate position
            Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
            Vector3 position = currentTarget.position + offset;
            
            // Adjust height based on id to prevent collisions
            float heightOffset = (identifier.droneId % 3) * 2f;
            position.y = currentTarget.position.y + 10f + heightOffset;
            
            return position;
        }
        
        void OnDrawGizmosSelected()
        {
            // Draw communication range
            Gizmos.color = new Color(0, 0.7f, 1, 0.2f);
            Gizmos.DrawWireSphere(transform.position, communicationRange);
            
            // Draw line to current target
            if (currentTarget != null)
            {
                // Use different colors based on confirmation status
                if (hasConfirmedTarget)
                {
                    Gizmos.color = Color.red;
                }
                else
                {
                    Gizmos.color = Color.yellow;
                }
                
                Gizmos.DrawLine(transform.position, currentTarget.position);
            }
            
            // Draw attack formation position when in attack mode
            if (Application.isPlaying && missionSystem != null && 
                missionSystem.currentState == DroneMissionState.Attacking && 
                currentTarget != null && enableRoleBasedCoordination)
            {
                Vector3 formationPos = CalculateFormationPosition();
                Gizmos.color = new Color(1, 0.5f, 0, 0.8f);
                Gizmos.DrawSphere(formationPos, 1f);
                Gizmos.DrawLine(formationPos, currentTarget.position);
            }
        }
    }
}
