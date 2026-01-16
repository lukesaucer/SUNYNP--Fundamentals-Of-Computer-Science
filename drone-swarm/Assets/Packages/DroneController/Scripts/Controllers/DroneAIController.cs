using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace DroneController
{
    /// <summary>
    /// AI-controlled drone navigation with obstacle avoidance and terrain following.
    ///
    /// System Overview:
    /// Translates high-level navigation targets into low-level flight controls,
    /// handling obstacle detection, terrain following, and collision recovery.
    ///
    /// Navigation Pipeline:
    ///   1. Receive target Transform from higher-level systems
    ///   2. Calculate direction to target
    ///   3. Detect obstacles and terrain using multi-directional raycasts
    ///   4. Blend target direction with avoidance vectors
    ///   5. Convert to pitch/roll/yaw/throttle inputs
    ///   6. Apply smoothed inputs to DroneMovement component
    ///
    /// Obstacle Avoidance Algorithm:
    /// - 13 rays cast in various directions (forward, angled, downward)
    /// - Rays weighted by proximity: weight = (1 - distance/maxRange)²
    /// - Avoidance direction computed as weighted sum of surface normals
    /// - Terrain detection triggers stronger upward avoidance
    ///
    /// Terrain Following:
    /// - Maintains desiredHeightAboveTerrain above local ground level
    /// - Emergency upward thrust when below minimumTerrainDistance
    /// - Throttle automatically adjusts to maintain altitude
    ///
    /// Dependencies:
    /// - Requires DroneMovement component for physics-based flight
    /// - Used by: DroneMissionSystem, DroneWaypointSystem, ForestPathManager
    ///
    /// See Also: ARCHITECTURE.md for detailed algorithm documentation
    /// </summary>
    [RequireComponent(typeof(DroneMovement))]
    public class DroneAIController : MonoBehaviour
    {
        // ============================================================
        // SECTION: Navigation Configuration
        // Purpose: Basic target tracking and arrival detection
        // ============================================================

        /// <summary>
        /// Current navigation target Transform.
        /// Set by higher-level systems (DroneMissionSystem, DroneWaypointSystem).
        /// </summary>
        [Header("Navigation Settings")]
        public Transform target;

        /// <summary>
        /// Horizontal distance threshold for waypoint arrival detection.
        /// WHY: Using horizontal distance ignores altitude differences, important
        /// for terrain-following where target height may differ from drone height.
        /// Range: 0.5-5.0 | Default: 1.0m
        /// </summary>
        public float waypointThreshold = 1.0f;

        /// <summary>
        /// True when drone is within waypointThreshold of target (horizontal distance).
        /// Read by other systems to detect arrival and trigger next actions.
        /// </summary>
        public bool reachedTarget = false;

        // ============================================================
        // SECTION: Obstacle Avoidance Configuration
        // Purpose: Multi-directional raycast obstacle detection
        // ============================================================

        /// <summary>
        /// Base radius for horizontal obstacle detection raycasts.
        /// Actual detection uses 1.5× this value for extended scanning.
        /// Range: 2-15 | Default: 5.0m
        /// </summary>
        [Header("Obstacle Avoidance")]
        public float detectionRadius = 5.0f;

        /// <summary>
        /// Multiplier for avoidance direction when blending with target direction.
        /// Higher values = more aggressive avoidance, slower target approach.
        /// Range: 0.3-2.0 | Default: 0.8
        /// </summary>
        public float avoidanceForce = 0.8f;

        /// <summary>
        /// Minimum clearance to maintain from obstacles.
        /// WHY: Buffer prevents grazing collisions during tight maneuvers.
        /// Range: 0.5-3.0 | Default: 1.0m
        /// </summary>
        public float obstacleBuffer = 1.0f;

        /// <summary>
        /// LayerMask for objects to detect and avoid.
        /// Should include terrain, trees, buildings, and other obstacles.
        /// </summary>
        public LayerMask obstacleLayers;

        /// <summary>Enable/disable debug ray visualization in Scene view.</summary>
        public bool showDebugRays = true;

        // ============================================================
        // SECTION: Terrain Following Configuration
        // Purpose: Maintain consistent altitude above ground
        // ============================================================

        /// <summary>
        /// Target altitude to maintain above local terrain surface.
        /// WHY: Terrain-following flight maintains tactical altitude regardless
        /// of ground elevation changes.
        /// Range: 5-50 | Default: 10m
        /// </summary>
        [Header("Terrain Following")]
        public float desiredHeightAboveTerrain = 10f;

        /// <summary>
        /// Maximum lookahead distance for terrain detection rays.
        /// Range: 20-100 | Default: 40m
        /// </summary>
        public float terrainCheckDistance = 40f;

        /// <summary>Number of terrain detection rays (currently unused, see ObstacleAvoidance).</summary>
        public float terrainRayCount = 8;

        /// <summary>
        /// Multiplier for upward avoidance force when terrain is detected.
        /// Higher values = more aggressive climb over terrain.
        /// Range: 1.0-3.0 | Default: 1.5
        /// </summary>
        public float terrainAvoidanceStrength = 1.5f;

        /// <summary>
        /// Absolute minimum allowed height above terrain.
        /// Below this triggers emergency upward thrust.
        /// Range: 2-10 | Default: 5m
        /// </summary>
        public float minimumTerrainDistance = 5f;

        // ============================================================
        // SECTION: Collision Recovery Configuration
        // Purpose: Recover from collision events
        // ============================================================

        /// <summary>
        /// Duration of recovery mode after collision.
        /// Range: 0.5-3.0 | Default: 1.5s
        /// </summary>
        [Header("Collision Recovery")]
        public float recoveryTime = 1.5f;

        /// <summary>
        /// Speed multiplier during recovery movement.
        /// Range: 1.0-5.0 | Default: 2.0
        /// </summary>
        public float recoveryMoveSpeed = 2.0f;

        /// <summary>
        /// Target distance to back away from collision point.
        /// Range: 1-10 | Default: 3.0m
        /// </summary>
        public float backoffDistance = 3.0f;

        // ============================================================
        // SECTION: Runtime State
        // ============================================================

        /// <summary>Reference to physics-based movement component.</summary>
        private DroneMovement droneMovement;

        /// <summary>Current computed avoidance direction from obstacle detection.</summary>
        private Vector3 avoidanceDirection;

        /// <summary>True when in collision recovery mode.</summary>
        private bool isRecovering = false;

        /// <summary>Direction to move during collision recovery.</summary>
        private Vector3 recoveryDirection;

        // ============================================================
        // SECTION: Input Smoothing
        // Purpose: Prevent jerky control inputs
        // ============================================================

        /// <summary>Smoothed pitch input value.</summary>
        private float smoothPitch = 0f;

        /// <summary>Smoothed roll input value.</summary>
        private float smoothRoll = 0f;

        /// <summary>Smoothed yaw input value.</summary>
        private float smoothYaw = 0f;

        /// <summary>Smoothed throttle input value.</summary>
        private float smoothThrottle = 0f;

        /// <summary>
        /// Lerp speed for input smoothing.
        /// Higher = more responsive but potentially jerky.
        /// </summary>
        private float inputSmoothSpeed = 5f;

        // ============================================================
        // SECTION: Terrain Tracking State
        // ============================================================

        /// <summary>Target height above current terrain for altitude control.</summary>
        private float targetHeightAboveTerrain;

        /// <summary>Y-coordinate of terrain directly below drone.</summary>
        private float currentTerrainHeight;

        /// <summary>Raycast hit info from terrain detection.</summary>
        private RaycastHit terrainHitInfo;

        // ============================================================
        // SECTION: Unity Lifecycle
        // ============================================================

        /// <summary>
        /// Initializes component references and validates configuration.
        /// </summary>
        void Start()
        {
            droneMovement = GetComponent<DroneMovement>();
            targetHeightAboveTerrain = desiredHeightAboveTerrain;

            // Ensure obstacle detection has valid layers
            if (obstacleLayers.value == 0)
            {
                Debug.LogWarning("No obstacle layers set! Setting to default layer.");
                obstacleLayers = 1; // Default layer
            }
        }

        /// <summary>
        /// Per-frame navigation logic: obstacle detection, target tracking, input calculation.
        ///
        /// Frame Update Pipeline:
        /// 1. Update terrain height (raycast down)
        /// 2. If recovering from collision → handle recovery movement
        /// 3. Check waypoint arrival (horizontal distance only)
        /// 4. Calculate direction to target
        /// 5. Calculate obstacle avoidance direction
        /// 6. Blend target + avoidance directions
        /// 7. Convert to flight control inputs
        /// 8. Apply smoothed inputs to DroneMovement
        /// </summary>
        void Update()
        {
            if (target == null) return;

            // Step 1: Update terrain height for altitude control
            UpdateTerrainInfo();

            // Step 2: Handle collision recovery (takes priority)
            if (isRecovering)
            {
                HandleRecovery();
                return;
            }

            // Step 3: Waypoint arrival detection using horizontal distance
            // WHY: Ignoring Y-axis prevents false arrivals when drone is above/below target
            Vector3 dronePosition = transform.position;
            Vector3 targetPosition = target.position;

            float horizontalDistance = Vector2.Distance(
                new Vector2(dronePosition.x, dronePosition.z),
                new Vector2(targetPosition.x, targetPosition.z)
            );

            float fullDistance = Vector3.Distance(dronePosition, targetPosition);

            if (horizontalDistance < waypointThreshold)
            {
                Debug.Log($"Waypoint reached (Horizontal dist: {horizontalDistance:F2}, Full dist: {fullDistance:F2})");
                reachedTarget = true;
                ApplyInputs(0f, 0f, 0f, 0f); // Stop movement
                return;
            }

            reachedTarget = false;

            // Step 4: Calculate ideal direction to target
            Vector3 targetDirection = (target.position - transform.position).normalized;

            // Step 5: Calculate obstacle avoidance direction
            avoidanceDirection = ObstacleAvoidance();

            // Step 6: Blend target direction with avoidance
            Vector3 moveDirection;
            if (avoidanceDirection.magnitude > 0.1f)
            {
                // Obstacles detected → blend avoidance with target direction
                moveDirection = (targetDirection + avoidanceDirection * avoidanceForce).normalized;
            }
            else
            {
                // Clear path → head directly toward target
                moveDirection = targetDirection;
            }

            // Steps 7-8: Convert to inputs and apply
            CalculateInputs(moveDirection);

            // Debug visualization
            if (showDebugRays)
            {
                Debug.DrawRay(transform.position, targetDirection * 3f, Color.green);    // Target direction
                Debug.DrawRay(transform.position, avoidanceDirection * 3f, Color.red);   // Avoidance direction
                Debug.DrawRay(transform.position, moveDirection * 3f, Color.blue);       // Final move direction
            }
        }

        // ============================================================
        // SECTION: Terrain Detection
        // Purpose: Track ground height for altitude control
        // ============================================================

        /// <summary>
        /// Updates currentTerrainHeight by raycasting downward.
        /// Called every frame to track terrain changes during flight.
        /// </summary>
        private void UpdateTerrainInfo()
        {
            // Raycast down to find ground level
            if (Physics.Raycast(transform.position, Vector3.down, out terrainHitInfo, 1000f))
            {
                currentTerrainHeight = terrainHitInfo.point.y;

                // Visualize terrain tracking
                if (showDebugRays)
                {
                    Debug.DrawLine(transform.position, terrainHitInfo.point, Color.yellow);
                    Debug.DrawLine(terrainHitInfo.point,
                                  terrainHitInfo.point + Vector3.up * desiredHeightAboveTerrain,
                                  Color.cyan);
                }
            }
        }
        
        // ============================================================
        // SECTION: Obstacle Avoidance
        // Purpose: Multi-directional raycast obstacle detection
        // ============================================================

        /// <summary>
        /// Calculates avoidance direction using 13-ray obstacle detection.
        ///
        /// Ray Configuration:
        /// - 4 downward terrain rays: -15°, -30°, -45°, -60° pitch
        /// - 4 angled terrain rays: -30°/-45° pitch with ±30°/±45° yaw
        /// - 5 horizontal rays: 0°, ±30°, ±60° yaw
        ///
        /// Algorithm:
        ///   FOR each ray:
        ///     IF ray hits obstacle:
        ///       weight = (1 - distance/maxRange)²  // Squared for stronger close response
        ///       IF downward ray (terrain):
        ///         Calculate height difference
        ///         IF steep (height > maxStep): avoidance += upward + sidestep
        ///         ELSE: avoidance += upward proportional to height
        ///       ELSE (horizontal obstacle):
        ///         avoidance += surface_normal + slight_upward
        ///
        ///   // Emergency terrain proximity check
        ///   IF current_height < minimumTerrainDistance:
        ///     avoidance += strong_upward × urgency³
        ///
        ///   RETURN normalize(average(avoidance))
        /// </summary>
        /// <returns>Normalized avoidance direction, or Vector3.zero if clear</returns>
        private Vector3 ObstacleAvoidance()
        {
            Vector3 avoidance = Vector3.zero;
            int hitCount = 0;

            // Extended detection radius for comprehensive scanning
            float extendedDetectionRadius = detectionRadius * 1.5f;

            // 13-ray configuration covering forward hemisphere and ground
            List<Vector3> rayDirections = new List<Vector3>
            {
                // Downward terrain detection rays (4 rays)
                Quaternion.Euler(-15, 0, 0) * transform.forward,   // Slight downward
                Quaternion.Euler(-30, 0, 0) * transform.forward,   // Moderate downward
                Quaternion.Euler(-45, 0, 0) * transform.forward,   // Steep downward
                Quaternion.Euler(-60, 0, 0) * transform.forward,   // Very steep

                // Angled terrain/obstacle rays (4 rays)
                Quaternion.Euler(-30, 30, 0) * transform.forward,  // Down-right
                Quaternion.Euler(-30, -30, 0) * transform.forward, // Down-left
                Quaternion.Euler(-45, 45, 0) * transform.forward,  // Steep down-right
                Quaternion.Euler(-45, -45, 0) * transform.forward, // Steep down-left

                // Horizontal obstacle rays (5 rays)
                transform.forward,                                  // Straight ahead
                Quaternion.Euler(0, 30, 0) * transform.forward,    // 30° right
                Quaternion.Euler(0, -30, 0) * transform.forward,   // 30° left
                Quaternion.Euler(0, 60, 0) * transform.forward,    // 60° right
                Quaternion.Euler(0, -60, 0) * transform.forward,   // 60° left
            };

            float heightSafetyMargin = desiredHeightAboveTerrain * 1.2f;
            float maximumStepHeight = desiredHeightAboveTerrain * 0.5f;

            foreach (Vector3 dir in rayDirections)
            {
                // Adjust detection range based on ray angle
                float detectionRange = extendedDetectionRadius;
                float downwardness = Vector3.Dot(dir, Vector3.down);

                // Longer range for downward rays (terrain lookahead)
                if (downwardness > 0.5f)
                    detectionRange = terrainCheckDistance;
                else if (downwardness > 0)
                    detectionRange *= 0.75f;
                else
                    detectionRange *= 0.5f;

                RaycastHit hit;
                if (Physics.Raycast(transform.position, dir, out hit, detectionRange, obstacleLayers))
                {
                    // Weight by proximity: squared for stronger close-range response
                    float weight = 1.0f - (hit.distance / detectionRange);
                    weight = Mathf.Pow(weight, 2);

                    // Handle terrain vs horizontal obstacles differently
                    if (downwardness > 0.3f)
                    {
                        // TERRAIN AVOIDANCE
                        float terrainHeight = hit.point.y;
                        float currentHeight = transform.position.y;
                        float heightDifference = terrainHeight - currentHeight;

                        if (heightDifference > maximumStepHeight)
                        {
                            // Steep terrain: sidestep + climb
                            Vector3 sideStepDir = Vector3.Cross(transform.forward, Vector3.up).normalized;
                            // Deterministic side selection based on drone instance
                            sideStepDir *= (GetInstanceID() % 2 == 0) ? 1 : -1;

                            Vector3 terrainAvoidDir = (Vector3.up * 1.5f + sideStepDir).normalized;
                            avoidance += terrainAvoidDir * weight * terrainAvoidanceStrength * 2f;
                        }
                        else if (heightDifference > 0)
                        {
                            // Moderate terrain: gradual climb
                            avoidance += Vector3.up * weight * terrainAvoidanceStrength * heightDifference / maximumStepHeight;
                        }
                    }
                    else
                    {
                        // HORIZONTAL OBSTACLE AVOIDANCE
                        // Use surface normal with slight upward bias
                        Vector3 obstacleAvoidDir = (hit.normal + Vector3.up * 0.3f).normalized;
                        avoidance += obstacleAvoidDir * weight * 1.5f;
                    }

                    hitCount++;

                    if (showDebugRays)
                    {
                        Debug.DrawLine(transform.position, hit.point, Color.red);
                    }
                }
                else if (showDebugRays)
                {
                    // Color-code debug rays by type
                    Color rayColor;
                    if (downwardness > 0.5f)
                        rayColor = Color.cyan;        // Terrain rays
                    else if (downwardness > 0)
                        rayColor = Color.yellow;      // Angled rays
                    else
                        rayColor = Color.green;       // Horizontal rays

                    Debug.DrawRay(transform.position, dir * detectionRange, rayColor);
                }
            }

            // EMERGENCY: Minimum terrain clearance check
            float currentTerrainClearance = transform.position.y - currentTerrainHeight;
            if (currentTerrainClearance < minimumTerrainDistance)
            {
                // Urgency increases cubically as height decreases
                float urgency = 1.0f - (currentTerrainClearance / minimumTerrainDistance);
                urgency = Mathf.Pow(urgency, 3);

                // Strong emergency upward thrust
                avoidance += Vector3.up * urgency * terrainAvoidanceStrength * 3f;

                Debug.Log($"CRITICAL TERRAIN PROXIMITY! Height: {currentTerrainClearance:F1}m - Emergency upward thrust");
                hitCount++;
            }

            // Average and normalize the combined avoidance vector
            if (hitCount > 0)
            {
                avoidance /= hitCount;
                return avoidance.normalized;
            }

            return Vector3.zero;
        }

        // ============================================================
        // SECTION: No-Fly Zone Handling
        // Purpose: Detect and recover from restricted airspace violations
        // ============================================================

        /// <summary>
        /// Handles trigger entry events for no-fly zone detection.
        /// Initiates recovery movement away from the zone boundary.
        /// </summary>
        private void OnTriggerEnter(Collider other)
        {
            // Check if entered a no-fly zone (by layer or tag)
            if (other.gameObject.layer == LayerMask.NameToLayer("NoFlyZone") ||
                (other.CompareTag("NoFlyZone")))
            {
                Debug.Log($"Drone {gameObject.name} encountered NoFlyZone boundary");

                // Calculate direction away from zone boundary
                Vector3 awayDirection = transform.position - other.ClosestPoint(transform.position);
                awayDirection.y = 0; // Keep horizontal only

                if (awayDirection.magnitude < 0.1f)
                {
                    // At boundary center → back straight away
                    awayDirection = -transform.forward;
                }
                else
                {
                    awayDirection.Normalize();
                }

                // Set recovery direction with slight upward bias
                recoveryDirection = awayDirection + Vector3.up * 0.2f;
                StartCoroutine(RecoverFromNoFlyZone());

                // Notify mission system of zone violation
                DroneMissionSystem missionSystem = GetComponent<DroneMissionSystem>();
                if (missionSystem != null)
                {
                    missionSystem.HandleNoFlyZoneEncounter();
                }
            }
        }

        /// <summary>
        /// Coroutine that handles recovery from no-fly zone violation.
        /// Uses moderate speed to gently exit the restricted area.
        /// </summary>
        private IEnumerator RecoverFromNoFlyZone()
        {
            isRecovering = true;

            // Use moderate speed for controlled exit
            float originalRecoverySpeed = recoveryMoveSpeed;
            recoveryMoveSpeed = 1.5f;

            // Continue recovery for fixed duration
            float recoveryDuration = 1.5f;
            float elapsedTime = 0f;

            while (elapsedTime < recoveryDuration)
            {
                elapsedTime += Time.deltaTime;
                yield return null;
            }

            recoveryMoveSpeed = originalRecoverySpeed;
            isRecovering = false;

            Debug.Log("Completed NoFlyZone recovery");
        }

        /// <summary>
        /// Applies movement inputs during recovery mode.
        /// Moves drone in recoveryDirection with upward bias.
        /// </summary>
        private void HandleRecovery()
        {
            // Convert recovery direction to local space
            Vector3 localRecovery = transform.InverseTransformDirection(recoveryDirection);

            // Calculate control inputs (inverted for recovery movement)
            float pitchInput = -Mathf.Clamp(localRecovery.z, -1f, 1f);
            float rollInput = -Mathf.Clamp(localRecovery.x, -1f, 1f);
            float throttleInput = Mathf.Clamp(localRecovery.y + 0.5f, -1f, 1f); // Upward bias

            ApplyInputs(pitchInput * recoveryMoveSpeed,
                       rollInput * recoveryMoveSpeed,
                       0f,
                       throttleInput * recoveryMoveSpeed);
        }

        // ============================================================
        // SECTION: Input Calculation
        // Purpose: Convert movement direction to flight control inputs
        // ============================================================

        /// <summary>
        /// Converts desired movement direction to pitch/roll/yaw/throttle inputs.
        ///
        /// Input Calculation:
        /// - Pitch: Forward/backward in local space (z-axis)
        /// - Roll: Left/right in local space (x-axis)
        /// - Yaw: Angular difference to face movement direction
        /// - Throttle: Height difference to maintain terrain-following altitude
        ///
        /// Terrain Following:
        /// - Target altitude = MAX(target.y, terrain + desiredHeight)
        /// - Emergency throttle override when below minimumTerrainDistance
        /// </summary>
        /// <param name="moveDirection">Desired world-space movement direction</param>
        private void CalculateInputs(Vector3 moveDirection)
        {
            // Convert to local space for pitch/roll calculation
            Vector3 localDirection = transform.InverseTransformDirection(moveDirection);

            float pitchInput = Mathf.Clamp(localDirection.z, -1f, 1f);
            float rollInput = Mathf.Clamp(localDirection.x, -1f, 1f);

            // Calculate yaw to face movement direction
            float targetYaw = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg;
            float currentYaw = transform.eulerAngles.y;
            float yawDifference = Mathf.DeltaAngle(currentYaw, targetYaw);
            float yawInput = Mathf.Clamp(yawDifference / 90f, -1f, 1f);

            // TERRAIN FOLLOWING: Calculate target altitude
            float targetAltitude = 0;

            if (target != null)
            {
                // Match target height but never go below safe terrain height
                float minTargetHeight = currentTerrainHeight + desiredHeightAboveTerrain;
                targetAltitude = Mathf.Max(target.position.y, minTargetHeight);
            }
            else
            {
                // No target → maintain constant height above terrain
                targetAltitude = currentTerrainHeight + desiredHeightAboveTerrain;
            }

            // Calculate throttle from height difference
            float heightDifference = targetAltitude - transform.position.y;
            float throttleInput = Mathf.Clamp(heightDifference / 5f, -1f, 1f);

            // EMERGENCY: Override throttle if too close to terrain
            float currentHeight = transform.position.y - currentTerrainHeight;
            if (currentHeight < minimumTerrainDistance)
            {
                float urgencyFactor = 1.0f - (currentHeight / minimumTerrainDistance);
                throttleInput = Mathf.Lerp(throttleInput, 1.0f, urgencyFactor);
            }

            ApplyInputs(pitchInput, rollInput, yawInput, throttleInput);
        }

        /// <summary>
        /// Applies smoothed inputs to DroneMovement component.
        /// Uses lerp smoothing to prevent jerky control response.
        /// </summary>
        private void ApplyInputs(float pitchInput, float rollInput, float yawInput, float throttleInput)
        {
            // Smooth all inputs using lerp
            smoothPitch = Mathf.Lerp(smoothPitch, pitchInput, Time.deltaTime * inputSmoothSpeed);
            smoothRoll = Mathf.Lerp(smoothRoll, rollInput, Time.deltaTime  * inputSmoothSpeed);
            smoothYaw = Mathf.Lerp(smoothYaw, yawInput, Time.deltaTime * inputSmoothSpeed);
            smoothThrottle = Mathf.Lerp(smoothThrottle, throttleInput, Time.deltaTime * inputSmoothSpeed);

            // Apply to physics-based movement system
            droneMovement.PitchForce(smoothPitch);
            droneMovement.RollForce(smoothRoll);
            droneMovement.YawForce(smoothYaw);
            droneMovement.ThrottleForce(smoothThrottle);
        }

        // ============================================================
        // SECTION: Collision Recovery
        // Purpose: Recover from physical collisions with obstacles
        // ============================================================

        /// <summary>
        /// Handles physical collision events.
        /// Initiates recovery movement away from collision point.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            // Only process collisions with obstacle layers
            if ((obstacleLayers.value & (1 << collision.gameObject.layer)) != 0)
            {
                StartCoroutine(RecoverFromCollision(collision));
            }
        }

        /// <summary>
        /// Coroutine that handles recovery from physical collision.
        /// Terrain collisions trigger stronger upward recovery force.
        /// </summary>
        private IEnumerator RecoverFromCollision(Collision collision)
        {
            isRecovering = true;

            // Calculate recovery direction from collision normal + upward bias
            Vector3 collisionNormal = collision.contacts[0].normal;
            recoveryDirection = (collisionNormal + Vector3.up * 0.5f).normalized;

            // Stronger recovery for terrain collisions
            if (collision.gameObject.CompareTag("Terrain") ||
                collision.gameObject.layer == LayerMask.NameToLayer("Terrain"))
            {
                Debug.Log("Terrain collision detected! Using stronger recovery force.");
                recoveryDirection = (collisionNormal + Vector3.up).normalized;
                recoveryMoveSpeed *= 1.5f;
            }

            // Wait for recovery duration
            yield return new WaitForSeconds(recoveryTime);

            isRecovering = false;
            recoveryMoveSpeed = 2.0f; // Reset to default
        }

        // ============================================================
        // SECTION: Public API
        // Purpose: External control interface
        // ============================================================

        /// <summary>
        /// Sets a new navigation target for the drone.
        /// Called by DroneMissionSystem, DroneWaypointSystem, etc.
        /// </summary>
        /// <param name="newTarget">Target Transform to navigate toward</param>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            reachedTarget = false;
        }

        // ============================================================
        // SECTION: Debug Visualization
        // Purpose: Runtime gizmos for debugging
        // ============================================================

        /// <summary>
        /// Draws debug visualization in Scene view.
        ///
        /// Visualizations:
        /// - Yellow wire sphere: Detection radius
        /// - Red ray: Recovery direction (when recovering)
        /// - Red sphere: Minimum safe height above terrain
        /// - Green sphere: Desired height above terrain
        /// - Yellow line: Current terrain distance
        /// </summary>
        private void OnDrawGizmos()
        {
            if (!showDebugRays)
                return;

            // Detection radius
            Gizmos.color = new Color(1, 1, 0, 0.2f);
            Gizmos.DrawWireSphere(transform.position, detectionRadius);

            // Recovery direction during collision recovery
            if (isRecovering)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawRay(transform.position, recoveryDirection * backoffDistance);
            }

            // Terrain following visualization (runtime only)
            if (Application.isPlaying && currentTerrainHeight > 0)
            {
                Vector3 terrainPos = new Vector3(transform.position.x, currentTerrainHeight, transform.position.z);

                // Minimum safe height (danger zone boundary)
                Vector3 minSafePos = terrainPos + Vector3.up * minimumTerrainDistance;
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(minSafePos, 0.5f);

                // Desired cruising height
                Vector3 desiredPos = terrainPos + Vector3.up * desiredHeightAboveTerrain;
                Gizmos.color = Color.green;
                Gizmos.DrawWireSphere(desiredPos, 0.5f);

                // Line from terrain to drone
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(terrainPos, transform.position);
            }
        }
    }
}