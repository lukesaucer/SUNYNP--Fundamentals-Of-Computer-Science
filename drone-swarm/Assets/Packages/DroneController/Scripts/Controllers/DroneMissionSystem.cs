using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace DroneController
{
    // ============================================================
    // INDIVIDUAL DRONE MISSION STATE MACHINE
    // ============================================================
    //
    // This file implements the behavior state machine for individual drones.
    // Each drone independently manages its own mission state while coordinating
    // with the swarm manager through events.
    //
    // State Flow Diagram:
    //
    //     ┌────────────────────────────────────────────────────┐
    //     │                      IDLE                          │
    //     │              (waiting at base)                     │
    //     └────────────────┬───────────────────────────────────┘
    //                      │ patrol points assigned
    //                      ▼
    //     ┌────────────────────────────────────────────────────┐
    //     │                   PATROLLING                       │
    //     │           (following waypoints)                    │
    //     └────────┬───────────────────────────────────────────┘
    //              │ target detected
    //              ▼
    //     ┌────────────────────────────────────────────────────┐
    //     │                   PURSUING                         │
    //     │           (chasing detected target)                │
    //     └────────┬───────────────────┬───────────────────────┘
    //              │ in attack range   │ target lost
    //              ▼                   ▼
    //     ┌────────────────┐   ┌───────────────────────────────┐
    //     │   ATTACKING    │   │          SEARCHING            │
    //     │ (final approach│   │    (looking for target)       │
    //     │  → explode)    │   └───────────────────────────────┘
    //     └────────┬───────┘
    //              │ exploded
    //              ▼
    //     ┌────────────────────────────────────────────────────┐
    //     │                   DISABLED                         │
    //     │           (destroyed/out of fuel)                  │
    //     └────────────────────────────────────────────────────┘
    //
    //     Additional: RETURNING state (low fuel → return to base → IDLE)
    //
    // ============================================================

    /// <summary>
    /// Enumeration of all possible drone mission states.
    /// Each state has a dedicated ProcessXxxState() method that runs each frame.
    ///
    /// State Descriptions:
    /// - Idle: Waiting at base, no active mission
    /// - Patrolling: Following assigned waypoints, scanning for targets
    /// - Searching: Actively looking for a lost or suspected target
    /// - Pursuing: Chasing a detected target, closing distance
    /// - Attacking: Final approach, within range to detonate
    /// - Returning: Low fuel, heading back to base
    /// - Disabled: Destroyed, out of fuel, or otherwise inactive
    /// </summary>
    public enum DroneMissionState
    {
        /// <summary>Waiting at base location, no active mission assigned.</summary>
        Idle,
        /// <summary>Following assigned patrol waypoints while scanning for targets.</summary>
        Patrolling,
        /// <summary>Actively searching an area for targets (random waypoints).</summary>
        Searching,
        /// <summary>Target detected - closing distance to reach attack range.</summary>
        Pursuing,
        /// <summary>Within attack range - final approach, will detonate on arrival.</summary>
        Attacking,
        /// <summary>Low fuel - returning to base location to refuel.</summary>
        Returning,
        /// <summary>Inactive - destroyed, out of fuel, or mission complete.</summary>
        Disabled
    }

    /// <summary>
    /// Individual drone mission state machine.
    /// Manages the behavioral state of a single drone within the swarm.
    ///
    /// This component is attached to each drone prefab and handles:
    /// - State transitions based on target detection and fuel status
    /// - Patrol point navigation
    /// - Target pursuit and attack logic
    /// - Fuel management and return-to-base behavior
    /// - Event broadcasting to swarm manager
    ///
    /// Dependencies (required on same GameObject):
    /// - DroneAIController: Navigation and movement
    /// - DroneTargetTracker: Target detection and tracking
    /// - DroneExplosionController: Attack/detonation (optional but recommended)
    ///
    /// Events:
    /// - OnMissionStateChanged: Fired when state transitions (subscribed by DroneSwarmManager)
    ///
    /// See Also: ARCHITECTURE.md for state machine documentation
    /// </summary>
    public class DroneMissionSystem : MonoBehaviour
    {
        // ============================================================
        // SECTION: Mission Configuration
        // Purpose: Inspector-configurable mission parameters
        // ============================================================

        [Header("Mission Settings")]
        /// <summary>Current state in the mission state machine. Can be set in Inspector for testing.</summary>
        public DroneMissionState currentState = DroneMissionState.Idle;
        /// <summary>Home base location for spawning, refueling, and return-to-base behavior.</summary>
        public Transform baseLocation;
        /// <summary>Ordered list of waypoints to visit during Patrolling state.</summary>
        public List<Transform> patrolPoints = new List<Transform>();
        /// <summary>Maximum radius (meters) for random search point generation.</summary>
        public float searchRadius = 150f;
        /// <summary>Distance (meters) at which drone transitions from Pursuing to Attacking.</summary>
        public float attackRange = 15f;
        /// <summary>Fuel percentage (0.0-1.0) that triggers return-to-base. Default: 30%.</summary>
        public float lowFuelThreshold = 0.3f;

        [Header("Target Settings")]
        /// <summary>Tag to search for when detecting targets. Must match enemy object tags.</summary>
        public string targetTag = "LeopardTank";
        /// <summary>When true, logs detailed targeting information every 2 seconds.</summary>
        public bool debugTargeting = true;

        [Header("Operational Settings")]
        /// <summary>Maximum fuel capacity. Drone disables when fuel reaches 0.</summary>
        public float maxFuel = 100f;
        /// <summary>Fuel consumption rate (units per second) when not idle.</summary>
        public float fuelConsumptionRate = 1f;
        /// <summary>Current fuel level. Read-only at runtime, set by fuel system.</summary>
        public float currentFuel;

        [Header("Debug")]
        /// <summary>When true, displays state information in debug output.</summary>
        public bool showDebugInfo = true;
        /// <summary>Human-readable description of current activity. Updated each frame.</summary>
        public string currentTaskDescription = "Standing by";

        // ============================================================
        // SECTION: Component References
        // Purpose: Cached references to required sibling components
        // WHY: Avoids expensive GetComponent() calls each frame
        // ============================================================

        /// <summary>AI controller for navigation and movement commands.</summary>
        private DroneAIController aiController;
        /// <summary>Target tracker for detection and tracking state.</summary>
        private DroneTargetTracker targetTracker;
        /// <summary>Explosion controller for attack detonation (may be null).</summary>
        private DroneExplosionController explosionController;

        // ============================================================
        // SECTION: Runtime State Tracking
        // Purpose: Internal state variables for mission management
        // ============================================================

        /// <summary>Index of current patrol waypoint in patrolPoints list.</summary>
        private int currentPatrolIndex = 0;
        /// <summary>True when drone is returning to base due to low fuel.</summary>
        private bool isReturningToBase = false;
        /// <summary>Time.time when search state began (for timeout).</summary>
        private float searchStartTime;
        /// <summary>Position where target was last seen (search center).</summary>
        private Vector3 searchOrigin;
        /// <summary>Current random waypoint during search state.</summary>
        private Vector3 randomSearchPoint;

        // ============================================================
        // SECTION: Events
        // Purpose: State change notifications for swarm coordination
        // ============================================================

        /// <summary>Delegate type for mission state change events.</summary>
        /// <param name="oldState">The state before the transition.</param>
        /// <param name="newState">The state after the transition.</param>
        public delegate void MissionStateChangeHandler(DroneMissionState oldState, DroneMissionState newState);

        /// <summary>
        /// Event fired when drone transitions between states.
        /// Subscribed by DroneSwarmManager for swarm-level coordination.
        /// Example: Swarm manager broadcasts target when any drone enters Attacking state.
        /// </summary>
        public event MissionStateChangeHandler OnMissionStateChanged;
        
        // ============================================================
        // SECTION: Unity Lifecycle Methods
        // Purpose: Initialize and update the mission system each frame
        // ============================================================

        /// <summary>
        /// Unity Start callback. Initializes the mission system.
        ///
        /// Initialization sequence:
        /// 1. Cache references to required sibling components
        /// 2. Validate required components (disables if missing)
        /// 3. Subscribe to target tracker events
        /// 4. Initialize fuel to maximum
        /// 5. Auto-start patrolling if waypoints assigned
        /// 6. Verify target tag consistency
        /// </summary>
        private void Start()
        {
            // COMPONENT CACHING: Get references to required sibling components
            aiController = GetComponent<DroneAIController>();
            targetTracker = GetComponent<DroneTargetTracker>();
            explosionController = GetComponent<DroneExplosionController>();

            // VALIDATION: Ensure required components exist
            if (targetTracker == null)
            {
                Debug.LogError("DroneTargetTracker component is required!");
                enabled = false;
                return;
            }

            if (aiController == null)
            {
                Debug.LogError("DroneAIController component is required!");
                enabled = false;
                return;
            }

            // OPTIONAL: Warn if explosion controller missing (drone can't attack)
            if (explosionController == null)
            {
                Debug.LogWarning("DroneExplosionController component not found - drone will not be able to explode!");
            }

            // EVENT SUBSCRIPTION: Connect to target tracker events
            // WHY: Allows reactive state changes when target status changes
            targetTracker.OnTargetDetected += HandleTargetDetected;
            targetTracker.OnTargetLost += HandleTargetLost;
            targetTracker.OnTargetConfirmed += HandleTargetConfirmed;

            // FUEL: Initialize to full tank
            currentFuel = maxFuel;

            // AUTO-START: Begin patrolling if waypoints are pre-assigned
            // WHY: Allows prefab to be configured with patrol route
            if (currentState == DroneMissionState.Idle)
            {
                if (patrolPoints.Count > 0)
                {
                    ChangeState(DroneMissionState.Patrolling);
                }
            }

            // TAG SYNC: Ensure target tag matches between components
            // WHY: Prevents missed detections due to tag mismatch
            if (targetTracker.targetTag != targetTag)
            {
                Debug.LogWarning($"Target tag mismatch: DroneMissionSystem={targetTag}, DroneTargetTracker={targetTracker.targetTag}");
                targetTracker.targetTag = targetTag;
            }

            // DEBUG: Log available targets in scene
            GameObject[] targets = GameObject.FindGameObjectsWithTag(targetTag);
            Debug.Log($"Found {targets.Length} objects with tag {targetTag} in the scene");
        }

        /// <summary>
        /// Unity Update callback. Runs the state machine each frame.
        ///
        /// Frame update responsibilities:
        /// 1. Update fuel consumption
        /// 2. Check for low fuel → return to base
        /// 3. Execute current state's process method
        /// 4. Output periodic debug status
        /// </summary>
        private void Update()
        {
            // FUEL SYSTEM: Decrease fuel when active
            UpdateFuel();

            // LOW FUEL CHECK: Force return to base if fuel critical
            // WHY: Ensures drone survives to refuel and continue mission
            if (currentFuel <= lowFuelThreshold * maxFuel &&
                currentState != DroneMissionState.Returning &&
                currentState != DroneMissionState.Disabled)
            {
                isReturningToBase = true;
                ChangeState(DroneMissionState.Returning);
            }

            // STATE MACHINE: Execute current state's behavior
            // Each state has a dedicated ProcessXxxState() method
            switch (currentState)
            {
                case DroneMissionState.Idle:
                    ProcessIdleState();
                    break;

                case DroneMissionState.Patrolling:
                    ProcessPatrollingState();
                    break;

                case DroneMissionState.Searching:
                    ProcessSearchingState();
                    break;

                case DroneMissionState.Pursuing:
                    ProcessPursuingState();
                    break;

                case DroneMissionState.Attacking:
                    ProcessAttackingState();
                    break;

                case DroneMissionState.Returning:
                    ProcessReturningState();
                    break;

                case DroneMissionState.Disabled:
                    // No action when disabled
                    break;
            }

            // DEBUG OUTPUT: Periodic status log (~every 2 seconds at 60fps)
            if (debugTargeting && Time.frameCount % 120 == 0)
            {
                Debug.Log($"Mission state: {currentState}, Target detected: {targetTracker.targetDetected}, " +
                          $"Target confirmed: {targetTracker.targetConfirmed}, " +
                          $"Distance: {targetTracker.distanceToTarget:F1}m");
            }
        }
        
        /// <summary>
        /// Updates fuel level based on consumption rate.
        /// Fuel only consumed when drone is active (not Idle).
        /// Triggers Disabled state when fuel reaches zero.
        /// </summary>
        private void UpdateFuel()
        {
            // CONSUMPTION: Only burn fuel when actively flying
            if (currentState != DroneMissionState.Idle)
            {
                currentFuel -= fuelConsumptionRate * Time.deltaTime;
                currentFuel = Mathf.Max(0, currentFuel);  // Clamp to zero
            }

            // OUT OF FUEL: Disable drone when completely empty
            if (currentFuel <= 0 && currentState != DroneMissionState.Disabled)
            {
                ChangeState(DroneMissionState.Disabled);
            }
        }

        #region State Processing Methods
        // ============================================================
        // SECTION: State Processing Methods
        // Purpose: Per-frame behavior logic for each state
        // Each method is called from Update() switch statement
        // ============================================================

        /// <summary>
        /// IDLE STATE: Drone waiting at base with no active mission.
        ///
        /// Behavior:
        /// - No movement, minimal fuel consumption
        /// - Auto-transitions to Patrolling if waypoints assigned
        /// - Stays idle if returning from refuel
        ///
        /// Exit conditions:
        /// - Patrol points assigned → Patrolling
        /// - Target detected (via event) → Pursuing
        /// </summary>
        private void ProcessIdleState()
        {
            currentTaskDescription = "Standing by at base";

            // AUTO-START: Begin patrol if waypoints available and not just refueled
            if (patrolPoints.Count > 0 && !isReturningToBase)
            {
                ChangeState(DroneMissionState.Patrolling);
            }
        }

        /// <summary>
        /// PATROLLING STATE: Following assigned waypoints in sequence.
        ///
        /// Behavior:
        /// - Visits patrol points in order (loops when complete)
        /// - Continuously scans for targets via DroneTargetTracker
        /// - Advances to next point when current is reached
        ///
        /// Exit conditions:
        /// - Target detected → Pursuing
        /// - No patrol points → Idle
        /// - Low fuel → Returning
        /// </summary>
        private void ProcessPatrollingState()
        {
            if (patrolPoints.Count == 0)
            {
                ChangeState(DroneMissionState.Idle);
                return;
            }
            
            // Make sure we have a valid patrol point
            if (currentPatrolIndex >= patrolPoints.Count)
            {
                currentPatrolIndex = 0;
            }
            
            Transform currentPatrolPoint = patrolPoints[currentPatrolIndex];
            if (currentPatrolPoint == null)
            {
                // Skip null patrol points
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Count;
                return;
            }
            
            // Update task description
            currentTaskDescription = $"Patrolling to point {currentPatrolIndex + 1}/{patrolPoints.Count}";
            
            // If the AI controller has reached its target, move to the next patrol point
            if (aiController.reachedTarget && aiController.target == currentPatrolPoint)
            {
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Count;
                if (currentPatrolIndex < patrolPoints.Count && patrolPoints[currentPatrolIndex] != null)
                {
                    aiController.SetTarget(patrolPoints[currentPatrolIndex]);
                    
                    // Reset reachedTarget flag
                    ResetReachedTargetFlag();
                }
            }
            else if (aiController.target != currentPatrolPoint)
            {
                // Set the current patrol point as the target
                aiController.SetTarget(currentPatrolPoint);
            }
        }
        
        /// <summary>
        /// SEARCHING STATE: Actively looking for a lost or suspected target.
        ///
        /// Behavior:
        /// - Generates random waypoints within searchRadius of searchOrigin
        /// - Visits random points while scanning for targets
        /// - Times out after 30 seconds if nothing found
        ///
        /// Exit conditions:
        /// - Target detected → Pursuing
        /// - Timeout (30s) → Patrolling
        /// - Low fuel → Returning
        /// </summary>
        private void ProcessSearchingState()
        {
            currentTaskDescription = "Searching for target";

            // TIMEOUT: Give up after 30 seconds of fruitless searching
            float searchTime = Time.time - searchStartTime;
            if (searchTime > 30f)
            {
                ChangeState(DroneMissionState.Patrolling);
                return;
            }

            // WAYPOINT CYCLING: Pick new random point when current reached
            if (aiController.reachedTarget)
            {
                GenerateRandomSearchPoint();
            }
        }

        /// <summary>
        /// PURSUING STATE: Chasing a detected target to close distance.
        ///
        /// Behavior:
        /// - Moves directly toward target at maximum speed
        /// - Monitors distance to target
        /// - Transitions to Attacking when within range (attackRange × 1.5)
        ///
        /// Exit conditions:
        /// - Within attack range → Attacking
        /// - Target lost → Searching
        /// - Low fuel → Returning
        /// </summary>
        private void ProcessPursuingState()
        {
            // Always log the state with detailed info
            Debug.Log($"In Pursuing state: targetDetected={targetTracker.targetDetected}, " +
                    $"distance={targetTracker.distanceToTarget:F1}, attackRange={attackRange}, " +
                    $"targetVisible={targetTracker.targetVisible}, target={targetTracker.currentTarget?.name}");
            
            if (!targetTracker.targetDetected || targetTracker.currentTarget == null)
            {
                // Only switch to searching if we've really lost the target
                Debug.Log("Lost target detection in Pursuing state - will transition to Searching");
                ChangeState(DroneMissionState.Searching);
                return;
            }
            
            // Update task description
            currentTaskDescription = "Pursuing target";
            
            // IMPORTANT FIX: More reliable distance check and transition to attack
            // 1. Use a more generous range multiplier
            // 2. Don't require visibility for attack (rely just on distance)
            float distanceToTarget = Vector3.Distance(transform.position, targetTracker.currentTarget.position);
            Debug.Log($"Distance to target: {distanceToTarget:F1}m, Attack threshold: {attackRange * 1.5f}m");
            
            // Switch to attacking at a farther distance with a more reliable check
            if (distanceToTarget <= attackRange * 1.5f)
            {
                Debug.Log($"*** WITHIN ATTACK RANGE: {distanceToTarget:F1}m - TRANSITIONING TO ATTACK ***");
                ForceAttackState();
            }
            
            // Make sure we're moving toward the target
            if (aiController != null && targetTracker.currentTarget != null)
            {
                aiController.SetTarget(targetTracker.currentTarget);
            }
        }
        
        /// <summary>
        /// ATTACKING STATE: Final approach and detonation.
        ///
        /// Behavior:
        /// - Continues moving toward target
        /// - Monitors distance for detonation trigger
        /// - Triggers explosion when within attackRange
        /// - Broadcasts attack state to nearby drones
        ///
        /// Exit conditions:
        /// - Within detonation range → Explode → Disabled
        /// - Target reference lost → Pursuing (re-acquire)
        /// </summary>
        private void ProcessAttackingState()
        {
            // DEBUG: Log attack progress
            Debug.Log($"In ATTACKING state: target={targetTracker.currentTarget?.name}, " +
                    $"distance={targetTracker.distanceToTarget:F1}m, targetDetected={targetTracker.targetDetected}");
            
            // Only transition back to Pursuing if we DEFINITELY lost the target
            if (targetTracker.currentTarget == null)
            {
                Debug.LogWarning("Current target is null in Attacking state - reverting to Pursuing");
                ChangeState(DroneMissionState.Pursuing);
                return;
            }
            
            // Update task description
            currentTaskDescription = "Attacking target";
            
            // Even if targeting flags are temporarily lost, still use the known target position
            Vector3 targetPosition = targetTracker.currentTarget.position;
            float distanceToTarget = Vector3.Distance(transform.position, targetPosition);
            
            Debug.Log($"Attack state: Distance to target: {distanceToTarget:F1}m");
            
            // If we have an explosion controller and we're in attack range, detonate
            if (explosionController != null)
            {
                // Continuously ensure target is set
                explosionController.targetToExplodeAt = targetTracker.currentTarget;
                explosionController.explodeOnTargetReach = true;
                
                // If we're close enough, trigger explosion DIRECTLY
                if (distanceToTarget <= attackRange)
                {
                    Debug.Log($"TRIGGERING EXPLOSION at distance: {distanceToTarget:F1}m");
                    explosionController.Explode();
                    
                    // Change to disabled state
                    ChangeState(DroneMissionState.Disabled);
                }
            }
            else
            {
                Debug.LogError("No explosion controller found on drone!");
            }
            
            // Always keep moving toward target in attack mode
            if (aiController != null)
            {
                aiController.SetTarget(targetTracker.currentTarget);
            }

            // NEW CODE: Periodically rebroadcast attack state to ensure all drones join the attack
            if (Time.frameCount % 120 == 0) // Every 120 frames, roughly every 2 seconds at 60fps
            {
                BroadcastAttackState();
            }
        }

        /// <summary>
        /// RETURNING STATE: Low fuel, heading back to base.
        ///
        /// Behavior:
        /// - Moves directly to baseLocation
        /// - Refuels to maximum upon arrival
        /// - Transitions to Idle after refueling
        ///
        /// Exit conditions:
        /// - Reached base → Refuel → Idle
        /// - No base assigned → Idle (error case)
        /// </summary>
        private void ProcessReturningState()
        {
            // ERROR CASE: No base location configured
            if (baseLocation == null)
            {
                Debug.LogWarning("No base location set for drone to return to!");
                ChangeState(DroneMissionState.Idle);
                return;
            }

            currentTaskDescription = "Returning to base";

            // NAVIGATION: Ensure heading to base
            if (aiController.target != baseLocation)
            {
                aiController.SetTarget(baseLocation);
            }

            // ARRIVAL: Refuel and return to idle
            if (aiController.reachedTarget && aiController.target == baseLocation)
            {
                currentFuel = maxFuel;            // Full refuel
                isReturningToBase = false;        // Clear return flag
                ChangeState(DroneMissionState.Idle);
            }
        }

        #endregion

        #region Event Handlers
        // ============================================================
        // SECTION: Event Handlers
        // Purpose: React to target tracker events for state transitions
        // Events are fired by DroneTargetTracker component
        // ============================================================

        /// <summary>
        /// Called when DroneTargetTracker first detects a potential target.
        /// Triggers transition to Pursuing state to close distance.
        ///
        /// Also starts a delayed attack transition coroutine as backup.
        /// </summary>
        /// <param name="target">The detected target transform.</param>
        /// <param name="position">World position of detection.</param>
        private void HandleTargetDetected(Transform target, Vector3 position)
        {
            // When a target is detected, transition to pursuing if not already
            if (currentState != DroneMissionState.Pursuing &&
                currentState != DroneMissionState.Attacking &&
                currentState != DroneMissionState.Disabled &&
                currentState != DroneMissionState.Returning)
            {
                Debug.Log($"Target detected: {target.name} - transitioning to Pursuing state");
                ChangeState(DroneMissionState.Pursuing);

                // NEW CODE: Set a timer to automatically transition to attack after a short delay
                // This helps ensure drones actually attack even if they don't get close enough
                StartCoroutine(DelayedAttackTransition(3.0f, target));
            }
        }

        private void HandleTargetLost(Transform target, Vector3 lastPosition)
        {
            // When a target is lost, transition to searching if we were pursuing or attacking
            if (currentState == DroneMissionState.Pursuing || currentState == DroneMissionState.Attacking)
            {
                Debug.Log($"Target lost: {target.name} - transitioning to Searching state");
                searchOrigin = lastPosition;
                ChangeState(DroneMissionState.Searching);
            }
        }

        private void HandleTargetConfirmed(Transform target, Vector3 position)
        {
            // When a target is confirmed, make sure we're pursuing or attacking
            if (currentState != DroneMissionState.Attacking &&
                currentState != DroneMissionState.Disabled &&
                currentState != DroneMissionState.Returning)
            {
                Debug.Log($"Target confirmed: {target.name} - ensuring we're in Pursuing state");
                ChangeState(DroneMissionState.Pursuing);
            }
        }

        #endregion

        #region Utility Methods

        // Dedicated method to force attack state with proper setup
        public void ForceAttackState()
        {
            if (targetTracker == null || targetTracker.currentTarget == null)
            {
                Debug.LogWarning("Cannot force attack state - no valid target");
                return;
            }

            Debug.Log($"Forcing attack state on target: {targetTracker.currentTarget.name}");

            // Setup all necessary components BEFORE changing state

            // Set the AI to target the tank
            if (aiController != null)
            {
                aiController.SetTarget(targetTracker.currentTarget);
                aiController.reachedTarget = false; // Reset this flag explicitly
            }

            // Configure explosion controller
            if (explosionController != null)
            {
                explosionController.targetToExplodeAt = targetTracker.currentTarget;
                explosionController.explodeOnTargetReach = true;
                Debug.Log($"Configured explosion controller to target: {targetTracker.currentTarget.name}");
            }

            // NEW CODE: Broadcast change to other drones
            BroadcastAttackState();

            // ONLY change state after all components are configured
            DroneMissionState oldState = currentState; // Remember previous state
            currentState = DroneMissionState.Attacking;
            Debug.Log("*** STATE CHANGED TO ATTACKING ***");

            // Notify listeners of state change
            OnMissionStateChanged?.Invoke(oldState, DroneMissionState.Attacking);
        }

        // Add this new method to broadcast the attack to other drones
        private void BroadcastAttackState()
        {
            if (targetTracker == null || targetTracker.currentTarget == null) return;

            Debug.Log("Broadcasting attack state to nearby drones");

            // Find nearby drones
            Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, 100f);

            foreach (Collider collider in nearbyColliders)
            {
                // Skip self
                if (collider.gameObject == gameObject) continue;

                // Check if it's a drone
                DroneMissionSystem otherMission = collider.GetComponent<DroneMissionSystem>();
                if (otherMission != null)
                {
                    // Notify this drone of the target and attack
                    DroneTargetTracker otherTracker = collider.GetComponent<DroneTargetTracker>();
                    if (otherTracker != null)
                    {
                        // Share target
                        otherTracker.AssignTarget(targetTracker.currentTarget);

                        // Force attack state with short delay to ensure target is processed
                        StartCoroutine(ForceOtherDroneAttack(otherMission, 0.2f));
                    }
                }
            }
        }

        // Add this method to force other drones to attack after a delay
        private IEnumerator ForceOtherDroneAttack(DroneMissionSystem missionSystem, float delay)
        {
            yield return new WaitForSeconds(delay);

            if (missionSystem != null && targetTracker != null && targetTracker.currentTarget != null)
            {
                missionSystem.ForceAttackTarget(targetTracker.currentTarget);
            }
        }

        // Add this method to ensure drones eventually transition to attack
        private IEnumerator DelayedAttackTransition(float delay, Transform target)
        {
            yield return new WaitForSeconds(delay);

            // If we're still in pursuing state and haven't switched to attack
            if (currentState == DroneMissionState.Pursuing && target != null)
            {
                Debug.Log("Forcing attack transition after pursuit delay");
                ForceAttackTarget(target);
            }
        }

        // Add a delayed state transition to avoid immediate transitions
        private IEnumerator DelayedStateTransition(DroneMissionState targetState, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (this.enabled) // Make sure we're still active
            {
                Debug.Log($"Executing delayed transition to {targetState}");
                ChangeState(targetState);
            }
        }

        // Changed to public so AutoPatrolSystem can call it directly
        public void ChangeState(DroneMissionState newState)
        {
            // Block certain problematic transitions
            if (currentState == DroneMissionState.Attacking && newState == DroneMissionState.Searching)
            {
                Debug.LogWarning("Blocked invalid transition from Attacking to Searching - staying in Attacking");
                return;
            }

            if (currentState == newState)
                return;

            DroneMissionState oldState = currentState;
            currentState = newState;

            Debug.Log($"Drone mission state changing from {oldState} to {newState}");

            // Handle state entry actions
            switch (newState)
            {
                case DroneMissionState.Idle:
                    if (baseLocation != null && aiController != null)
                    {
                        aiController.SetTarget(baseLocation);
                    }
                    break;

                case DroneMissionState.Patrolling:
                    if (patrolPoints != null && patrolPoints.Count > 0 && aiController != null)
                    {
                        currentPatrolIndex = 0;

                        // Make sure we don't have a null patrol point
                        while (currentPatrolIndex < patrolPoints.Count && patrolPoints[currentPatrolIndex] == null)
                        {
                            currentPatrolIndex++;
                        }

                        // If we have a valid patrol point, target it
                        if (currentPatrolIndex < patrolPoints.Count)
                        {
                            aiController.SetTarget(patrolPoints[currentPatrolIndex]);
                            ResetReachedTargetFlag();
                        }
                    }
                    break;

                case DroneMissionState.Searching:
                    searchStartTime = Time.time;
                    GenerateRandomSearchPoint();
                    break;

                case DroneMissionState.Pursuing:
                    if (targetTracker != null && targetTracker.currentTarget != null && aiController != null)
                    {
                        Debug.Log($"Setting AI target in Pursuing state to: {targetTracker.currentTarget.name}");
                        aiController.SetTarget(targetTracker.currentTarget);
                    }
                    else
                    {
                        Debug.LogWarning("Entered Pursuing state but no valid target exists!");
                        // Fall back to searching if no valid target
                        StartCoroutine(DelayedStateTransition(DroneMissionState.Searching, 0.5f));
                    }
                    break;

                case DroneMissionState.Attacking:
                    // Attacking state setup is now handled in ForceAttackState()
                    if (targetTracker != null && targetTracker.currentTarget != null)
                    {
                        if (aiController != null)
                        {
                            aiController.SetTarget(targetTracker.currentTarget);
                        }

                        if (explosionController != null)
                        {
                            explosionController.targetToExplodeAt = targetTracker.currentTarget;
                            explosionController.explodeOnTargetReach = true;
                        }
                    }
                    else
                    {
                        Debug.LogError("Entered Attacking state with no valid target!");
                        StartCoroutine(DelayedStateTransition(DroneMissionState.Pursuing, 0.5f));
                    }
                    break;

                case DroneMissionState.Returning:
                    if (baseLocation != null && aiController != null)
                    {
                        aiController.SetTarget(baseLocation);
                    }
                    break;

                case DroneMissionState.Disabled:
                    // Disable AI controller when disabled
                    if (aiController != null)
                    {
                        aiController.enabled = false;
                    }
                    currentTaskDescription = "Drone disabled";
                    break;
            }

            // Notify listeners of state change
            OnMissionStateChanged?.Invoke(oldState, newState);
            Debug.Log($"Drone mission state changed from {oldState} to {newState}");
        }

        // Helper method to reset the reachedTarget flag via reflection
        private void ResetReachedTargetFlag()
        {
            if (aiController != null && aiController.reachedTarget)
            {
                // Using reflection to reset the flag since it's public but not settable
                var field = aiController.GetType().GetField("reachedTarget",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

                if (field != null)
                {
                    field.SetValue(aiController, false);
                }
            }
        }

        // New method to reset patrol index - add this for the fix
        public void ResetPatrolIndex()
        {
            currentPatrolIndex = 0;
            Debug.Log("DroneMissionSystem patrol index reset to 0");
        }

        private void GenerateRandomSearchPoint()
        {
            // Generate a random point within the search radius of the last known position
            Vector2 randomCircle = Random.insideUnitCircle * searchRadius;
            randomSearchPoint = searchOrigin + new Vector3(randomCircle.x, 0, randomCircle.y);

            // Create a temporary game object to use as the search target
            GameObject tempTarget = new GameObject("SearchPoint");
            tempTarget.transform.position = randomSearchPoint;

            // Set the search point as the target
            if (aiController != null)
            {
                aiController.SetTarget(tempTarget.transform);

                // Reset the reached target flag
                ResetReachedTargetFlag();
            }

            // Destroy the temporary object after a frame (after AI controller has set its target)
            Destroy(tempTarget, 0.1f);
        }

        public void AssignPatrolPoints(List<Transform> points)
        {
            if (points == null || points.Count == 0)
            {
                Debug.LogWarning("Attempting to assign empty patrol points list");
                return;
            }

            // Filter out any null points
            patrolPoints = new List<Transform>();
            foreach (Transform point in points)
            {
                if (point != null)
                {
                    patrolPoints.Add(point);
                }
            }

            Debug.Log($"Assigned {patrolPoints.Count} patrol points to mission system");

            // If we're idle, start patrolling
            if (currentState == DroneMissionState.Idle && patrolPoints.Count > 0)
            {
                ChangeState(DroneMissionState.Patrolling);
            }
        }

        public void AssignBaseLocation(Transform newBase)
        {
            baseLocation = newBase;
        }

        // Add this method to directly force an attack on a specific target
        public void ForceAttackTarget(Transform targetTransform)
        {
            if (targetTransform == null)
            {
                Debug.LogWarning("Cannot force attack on null target");
                return;
            }

            Debug.Log($"Forcing attack on target: {targetTransform.name}");

            // Set target in tracker
            if (targetTracker != null)
            {
                targetTracker.AssignTarget(targetTransform);
            }

            // Force attacking state
            ForceAttackState();
        }

        #endregion

        /// <summary>
        /// Called when the drone encounters a NoFlyZone boundary
        /// </summary>
        public void HandleNoFlyZoneEncounter()
        {
            // Only handle if we're in a patrolling or searching state
            if (currentState != DroneMissionState.Patrolling &&
                currentState != DroneMissionState.Searching)
            {
                return;
            }

            Debug.Log("DroneMissionSystem: Handling NoFlyZone encounter");

            // Reset the patrol index to try a different patrol point
            if (patrolPoints.Count > 1)
            {
                // Choose a different patrol point at random
                int currentPatrolIndexCache = currentPatrolIndex;
                int newIndex;

                do {
                    newIndex = Random.Range(0, patrolPoints.Count);
                } while (newIndex == currentPatrolIndexCache && patrolPoints.Count > 1);

                currentPatrolIndex = newIndex;

                // Set the new patrol point as target
                if (currentPatrolIndex < patrolPoints.Count && patrolPoints[currentPatrolIndex] != null)
                {
                    if (aiController != null)
                    {
                        aiController.SetTarget(patrolPoints[currentPatrolIndex]);

                        // Reset reachedTarget flag
                        var field = aiController.GetType().GetField("reachedTarget",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

                        if (field != null)
                        {
                            field.SetValue(aiController, false);
                        }
                    }

                    Debug.Log($"Changing to new patrol point {currentPatrolIndex} after NoFlyZone encounter");
                }
            }

            // If we're in a coordinate search, also adjust the search pattern
            // We need to find these components at runtime instead of having direct references
            MonoBehaviour[] swarmManagerComponents = FindObjectsOfType<MonoBehaviour>();
            MonoBehaviour swarmManager = null;

            // Look for DroneSwarmManager component by name since we can't directly reference the type
            foreach (MonoBehaviour component in swarmManagerComponents)
            {
                if (component.GetType().Name == "DroneSwarmManager")
                {
                    swarmManager = component;
                    break;
                }
            }

            // If we found a swarm manager, get the useCoordinatedSearch value through reflection
            if (swarmManager != null)
            {
                // Get the useCoordinatedSearch field
                var useCoordinatedSearchField = swarmManager.GetType().GetField("useCoordinatedSearch");
                if (useCoordinatedSearchField != null)
                {
                    bool useCoordinatedSearch = (bool)useCoordinatedSearchField.GetValue(swarmManager);

                    if (useCoordinatedSearch)
                    {
                        // Find our identifier component by name
                        MonoBehaviour[] components = GetComponents<MonoBehaviour>();
                        MonoBehaviour identifier = null;

                        foreach (MonoBehaviour component in components)
                        {
                            if (component.GetType().Name == "DroneIdentifier")
                            {
                                identifier = component;
                                break;
                            }
                        }

                        if (identifier != null)
                        {
                            // Get swarm size
                            var swarmSizeField = swarmManager.GetType().GetField("swarmSize");
                            int swarmSize = 10; // Default value

                            if (swarmSizeField != null)
                            {
                                swarmSize = (int)swarmSizeField.GetValue(swarmManager);
                            }

                            // Get and update searchAreaIndex field
                            var searchAreaIndexField = identifier.GetType().GetField("searchAreaIndex");
                            if (searchAreaIndexField != null)
                            {
                                int currentIndex = (int)searchAreaIndexField.GetValue(identifier);
                                int newIndex = (currentIndex + 1) % swarmSize;
                                searchAreaIndexField.SetValue(identifier, newIndex);
                                Debug.Log($"Drone requesting new search area: {newIndex}");
                            }
                        }
                    }
                }
            }
        }

        private void OnDrawGizmos()
        {
            if (!showDebugInfo)
                return;

            // Draw search radius when searching
            if (currentState == DroneMissionState.Searching)
            {
                Gizmos.color = new Color(1, 0.5f, 0, 0.2f);
                Gizmos.DrawWireSphere(searchOrigin, searchRadius);

                Gizmos.color = Color.yellow;
                Gizmos.DrawSphere(randomSearchPoint, 1f);
            }

            // Draw attack range when attacking
            if ((currentState == DroneMissionState.Attacking || currentState == DroneMissionState.Pursuing) &&
                targetTracker != null && targetTracker.targetDetected)
            {
                Gizmos.color = new Color(1, 0, 0, 0.3f);
                Gizmos.DrawWireSphere(transform.position, attackRange);

                // Draw line to target
                Gizmos.color = Color.red;
                if (targetTracker.currentTarget != null)
                {
                    Gizmos.DrawLine(transform.position, targetTracker.currentTarget.position);
                }
            }

            // Draw patrol path
            if (patrolPoints.Count > 1)
            {
                Gizmos.color = Color.blue;
                for (int i = 0; i < patrolPoints.Count; i++)
                {
                    if (patrolPoints[i] != null)
                    {
                        int nextIndex = (i + 1) % patrolPoints.Count;
                        if (nextIndex < patrolPoints.Count && patrolPoints[nextIndex] != null)
                        {
                            Gizmos.DrawLine(patrolPoints[i].position, patrolPoints[nextIndex].position);
                        }
                    }
                }
            }

            // Draw base location
            if (baseLocation != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawSphere(baseLocation.position, 2f);

                // Draw line to base if returning
                if (currentState == DroneMissionState.Returning)
                {
                    Gizmos.DrawLine(transform.position, baseLocation.position);
                }
            }
        }

        private void OnDestroy()
        {
            // Unsubscribe from events
            if (targetTracker != null)
            {
                targetTracker.OnTargetDetected -= HandleTargetDetected;
                targetTracker.OnTargetLost -= HandleTargetLost;
                targetTracker.OnTargetConfirmed -= HandleTargetConfirmed;
            }
        }
    }
}