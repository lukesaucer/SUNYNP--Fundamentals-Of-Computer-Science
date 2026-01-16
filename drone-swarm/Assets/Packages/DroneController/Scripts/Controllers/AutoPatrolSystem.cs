using UnityEngine;
using System.Collections;
using System.Collections.Generic;

namespace DroneController
{
    // ============================================================
    // AUTOMATIC PATROL ROUTE GENERATION SYSTEM
    // ============================================================
    //
    // This system generates random patrol routes within defined zones.
    // Supports both "fly zones" (permitted areas) and "no-fly zones" (restricted areas).
    //
    // Zone System Overview:
    //
    //   FLY ZONES (Permitted Areas):
    //   - Colliders on flyZoneLayer that define allowed patrol space
    //   - If requireFlyZone=true, ALL waypoints must be inside fly zones
    //   - Useful for defining safe airspace
    //
    //   NO-FLY ZONES (Restricted Areas):
    //   - Colliders on noFlyZoneLayer that define forbidden space
    //   - System avoids placing waypoints in/near these areas
    //   - Includes safety margin (noFlyZoneSafetyMargin)
    //
    // Patrol Generation Algorithm:
    //
    //   1. Find safe center point (outside no-fly zones, inside fly zones if required)
    //   2. Generate random waypoint:
    //      a. Pick random angle and distance from center
    //      b. Adjust height to terrain + patrolPointHeight
    //      c. Validate: not in no-fly zone, inside fly zone (if required)
    //      d. Validate: path from previous point doesn't cross no-fly zones
    //   3. Repeat until patrolPointCount waypoints generated
    //   4. Assign waypoints to DroneMissionSystem
    //
    // Regeneration:
    //   - Routes regenerate every regeneratePatrolInterval seconds
    //   - Emergency regeneration if too many invalid paths detected
    //   - Stuck detection forces waypoint skip after maxTimeAtPoint
    //
    // See Also: ARCHITECTURE.md for zone navigation documentation
    // ============================================================

    /// <summary>
    /// Automatic patrol route generation with fly zone and no-fly zone support.
    ///
    /// This component generates random patrol waypoints within permitted areas,
    /// avoiding restricted zones. Supports continuous route regeneration and
    /// stuck detection.
    ///
    /// Zone Layers:
    /// - flyZoneLayer: Colliders that define permitted airspace
    /// - noFlyZoneLayer: Colliders that define restricted airspace
    ///
    /// Dependencies:
    /// - DroneAIController: Navigation component
    /// - DroneMissionSystem: State machine to receive patrol points
    ///
    /// Usage: Attach to drone prefab alongside mission system.
    /// </summary>
    public class AutoPatrolSystem : MonoBehaviour
    {
        // ============================================================
        // SECTION: Patrol Configuration
        // Purpose: Define patrol area size and waypoint distribution
        // ============================================================

        [Header("Patrol Settings")]
        /// <summary>Maximum distance (meters) from center that waypoints can be placed.</summary>
        public float patrolRadius = 100f;
        /// <summary>Minimum distance (meters) between consecutive waypoints.</summary>
        public float minPatrolPointDistance = 20f;
        /// <summary>Maximum distance (meters) between consecutive waypoints.</summary>
        public float maxPatrolPointDistance = 50f;
        /// <summary>Number of waypoints to generate in patrol route.</summary>
        public int patrolPointCount = 5;
        /// <summary>Height (meters) above terrain for waypoint placement.</summary>
        public float patrolPointHeight = 15f;
        /// <summary>When true, generates route automatically on Start().</summary>
        public bool generateOnStart = true;
        /// <summary>Optional explicit center point. If null, uses drone's start position.</summary>
        public Transform centerPoint;

        // ============================================================
        // SECTION: Fly Zone Settings
        // Purpose: Define permitted airspace using colliders
        // ============================================================

        [Header("Fly Zone Settings")]
        /// <summary>Physics layer containing fly zone colliders (permitted areas).</summary>
        public LayerMask flyZoneLayer;
        /// <summary>When true, ALL waypoints must be inside a fly zone.</summary>
        public bool requireFlyZone = true;
        /// <summary>Radius (meters) for fly zone containment check.</summary>
        public float flyZoneCheckRadius = 0.5f;
        /// <summary>When true, patrol center must be inside a fly zone.</summary>
        public bool prioritizeFlyZoneCenter = true;
        /// <summary>Number of points to sample along path when checking fly zone traversal.</summary>
        public int flyZonePathCheckPoints = 5;

        // ============================================================
        // SECTION: No-Fly Zone Settings
        // Purpose: Define restricted airspace to avoid
        // ============================================================

        [Header("No-Fly Zone Settings")]
        /// <summary>Physics layer containing no-fly zone colliders (restricted areas).</summary>
        public LayerMask noFlyZoneLayer;
        /// <summary>Maximum random attempts to find valid waypoint position.</summary>
        public int maxPositionAttempts = 20;
        /// <summary>Radius (meters) for no-fly zone proximity check.</summary>
        public float noFlyZoneCheckRadius = 2f;
        /// <summary>Extra margin (multiplier) to keep from no-fly zone boundaries.</summary>
        [Range(1, 10)]
        public float noFlyZoneSafetyMargin = 2f;
        /// <summary>When true, auto-finds safe center if initial is in no-fly zone.</summary>
        public bool findSafeCenterAutomatically = true;

        // ============================================================
        // SECTION: Regeneration Settings
        // Purpose: Control automatic route regeneration timing
        // ============================================================

        [Header("Regeneration Settings")]
        /// <summary>Time (seconds) between automatic route regeneration.</summary>
        public float regeneratePatrolInterval = 120f;
        /// <summary>Shorter interval used when multiple invalid paths detected.</summary>
        public float emergencyRegenerateInterval = 10f;
        /// <summary>Number of invalid paths that triggers emergency regeneration.</summary>
        public int invalidPathThreshold = 3;
        /// <summary>When true, continuously generates new routes over time.</summary>
        public bool continuousPatrolGeneration = true;

        // ============================================================
        // SECTION: Movement Monitoring
        // Purpose: Detect and recover from stuck situations
        // ============================================================

        [Header("Movement Monitoring")]
        /// <summary>Maximum time (seconds) at one waypoint before forcing move to next.</summary>
        public float maxTimeAtPoint = 30f;
        /// <summary>Distance (meters) to consider "close enough" for stuck detection.</summary>
        public float waypointStuckDistance = 5f;

        [Header("Debug Settings")]
        /// <summary>When true, outputs detailed debug logging.</summary>
        public bool verboseDebugLogging = false;
        /// <summary>When true, draws valid patrol area in Scene view.</summary>
        public bool visualizeValidArea = true;

        // ============================================================
        // SECTION: Component References
        // ============================================================

        /// <summary>Navigation controller for waypoint assignment.</summary>
        private DroneAIController aiController;
        /// <summary>Mission system to receive generated patrol points.</summary>
        private DroneMissionSystem missionSystem;
        /// <summary>Center of patrol area (world position).</summary>
        private Vector3 patrolCenter;
        /// <summary>List of current patrol waypoint transforms.</summary>
        private List<Transform> currentPatrolPoints = new List<Transform>();
        /// <summary>Index of current waypoint in patrol route.</summary>
        private int currentPatrolIndex = 0;
        /// <summary>Parent container for waypoint GameObjects.</summary>
        private GameObject patrolPointsContainer;
        /// <summary>Time.time of last route regeneration.</summary>
        private float lastRegenerateTime;
        /// <summary>Count of invalid paths detected since last regeneration.</summary>
        private int invalidPathsDetected = 0;

        // ============================================================
        // SECTION: Movement Tracking State
        // ============================================================

        /// <summary>Position last frame (for stuck detection).</summary>
        private Vector3 lastPosition;
        /// <summary>Time spent near current waypoint.</summary>
        private float timeAtCurrentPoint = 0f;
        /// <summary>Time drone has been stationary.</summary>
        private float stationaryTime = 0f;

        // ============================================================
        // SECTION: Zone Testing Cache
        // Purpose: Pre-allocated arrays for physics queries (performance)
        // ============================================================

        /// <summary>Reusable array for OverlapSphere results.</summary>
        private Collider[] zoneHits = new Collider[10];
        /// <summary>Cache of positions known to be valid (optimization).</summary>
        private List<Vector3> knownValidPositions = new List<Vector3>();
        /// <summary>True if patrol center has been validated as safe.</summary>
        private bool hasSafePatrolCenter = false;

        private void Start()
        {
            // Get references
            aiController = GetComponent<DroneAIController>();
            missionSystem = GetComponent<DroneMissionSystem>();
            
            if (aiController == null || missionSystem == null)
            {
                Debug.LogError("AutoPatrolSystem requires DroneAIController and DroneMissionSystem components");
                enabled = false;
                return;
            }
            
            // Create container for patrol points
            patrolPointsContainer = new GameObject("PatrolPoints_" + gameObject.name);
            
            // Initialize position tracking
            lastPosition = transform.position;
            
            // Validate layer settings
            if (requireFlyZone && flyZoneLayer == 0)
            {
                Debug.LogWarning("FlyZone is required but no flyZoneLayer is set! Disabling requireFlyZone.");
                requireFlyZone = false;
            }
            
            // Generate initial patrol route
            if (generateOnStart)
            {
                // Delay slightly to ensure all components are initialized
                StartCoroutine(DelayedPatrolStart());
            }
            
            // Start regeneneration coroutine if needed
            if (continuousPatrolGeneration)
            {
                StartCoroutine(PatrolRegenerationRoutine());
            }
        }

        private IEnumerator DelayedPatrolStart()
        {
            // Wait for a single frame to ensure all components are initialized
            yield return null;
            
            // Set initial patrol center
            InitializePatrolCenter();
            
            GeneratePatrolRoute();
            
            // Delay force patrol state to give components time to initialize
            yield return new WaitForSeconds(0.5f);
            
            ForcePatrolState();
        }
        
        // Initialize and validate patrol center
        private void InitializePatrolCenter()
        {
            // Set initial patrol center
            patrolCenter = centerPoint != null ? centerPoint.position : transform.position;
            
            // Validate the center point
            bool needNewCenter = false;
            
            // Check if the center needs to be in a FlyZone
            if (prioritizeFlyZoneCenter && flyZoneLayer != 0 && !IsPointInFlyZone(patrolCenter))
            {
                Debug.LogWarning("Patrol center is not inside a Fly Zone! Will search for better center.");
                needNewCenter = true;
            }
            
            // Check if the center is in a no-fly zone
            if (findSafeCenterAutomatically && IsPointInNoFlyZone(patrolCenter))
            {
                Debug.LogWarning("Patrol center is inside a No-Fly zone! Will search for safe center.");
                needNewCenter = true;
            }
            
            if (needNewCenter)
            {
                FindSafePatrolCenter();
            }
            else
            {
                hasSafePatrolCenter = true;
            }
        }
        
        // Find a safe center for patrol generation
        private void FindSafePatrolCenter()
        {
            Vector3 originalCenter = patrolCenter;
            Vector3 currentPos = transform.position;
            bool foundSafeCenter = false;
            
            // Start from current position and search outward
            if (IsPositionValid(currentPos))
            {
                patrolCenter = currentPos;
                foundSafeCenter = true;
                Debug.Log($"Using current position as safe patrol center: {patrolCenter}");
            }
            else
            {
                // Try to find any valid point in fly zones first
                if (flyZoneLayer != 0)
                {
                    // Find all fly zone colliders
                    Collider[] flyZones = Physics.OverlapSphere(originalCenter, 1000f, flyZoneLayer);
                    foreach (Collider flyZone in flyZones)
                    {
                        // Try to find a point within this fly zone
                        for (int i = 0; i < 20; i++)
                        {
                            // Get a random point in the fly zone's bounds
                            Vector3 randomPoint = GetRandomPointInBounds(flyZone.bounds);
                            
                            // Check if it's valid (not in a no-fly zone)
                            if (!IsPointInNoFlyZone(randomPoint) && !IsNearNoFlyZone(randomPoint, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
                            {
                                patrolCenter = randomPoint;
                                foundSafeCenter = true;
                                Debug.Log($"Found safe patrol center in FlyZone at {patrolCenter}");
                                break;
                            }
                        }
                        
                        if (foundSafeCenter) break;
                    }
                }
                
                // If we still don't have a valid center, try a spiral search pattern
                if (!foundSafeCenter)
                {
                    // Try in a spiral pattern from original center
                    for (float distance = 10f; distance <= 200f; distance += 10f)
                    {
                        for (int angle = 0; angle < 360; angle += 30)
                        {
                            Vector3 testPos = originalCenter + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                            
                            // Ensure height is appropriate
                            if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                            {
                                testPos.y = hit.point.y + patrolPointHeight;
                            }
                            
                            if (IsPositionValid(testPos))
                            {
                                patrolCenter = testPos;
                                foundSafeCenter = true;
                                Debug.Log($"Found safe patrol center at {patrolCenter}, {distance}m from original center");
                                
                                // Add to known valid positions
                                knownValidPositions.Add(testPos);
                                break;
                            }
                        }
                        
                        if (foundSafeCenter) break;
                    }
                }
            }
            
            if (!foundSafeCenter)
            {
                Debug.LogError("Could not find a safe patrol center! FlyZones may be too restrictive or completely covered by NoFlyZones.");
                patrolCenter = originalCenter; // Fallback to original
                
                // Try one more approach - if we require fly zones, temporarily disable that requirement
                if (requireFlyZone)
                {
                    Debug.LogWarning("Temporarily disabling requireFlyZone to find any valid patrol center.");
                    bool oldRequireFlyZone = requireFlyZone;
                    requireFlyZone = false;
                    
                    // Try one more search
                    for (float distance = 10f; distance <= 200f; distance += 10f)
                    {
                        for (int angle = 0; angle < 360; angle += 30)
                        {
                            Vector3 testPos = originalCenter + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                            
                            // Ensure height is appropriate
                            if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                            {
                                testPos.y = hit.point.y + patrolPointHeight;
                            }
                            
                            if (IsPositionValid(testPos))
                            {
                                patrolCenter = testPos;
                                foundSafeCenter = true;
                                Debug.Log($"Found emergency patrol center at {patrolCenter} with requireFlyZone disabled");
                                break;
                            }
                        }
                        
                        if (foundSafeCenter) break;
                    }
                    
                    requireFlyZone = oldRequireFlyZone;
                }
            }
            
            hasSafePatrolCenter = foundSafeCenter;
        }

        // Get a random point within a bounds
        private Vector3 GetRandomPointInBounds(Bounds bounds)
        {
            Vector3 randomPoint = new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                Random.Range(bounds.min.y, bounds.max.y),
                Random.Range(bounds.min.z, bounds.max.z)
            );
            
            // Adjust height to maintain consistent patrol height
            if (Physics.Raycast(new Vector3(randomPoint.x, 1000, randomPoint.z), Vector3.down, out RaycastHit hit, 2000f))
            {
                randomPoint.y = hit.point.y + patrolPointHeight;
            }
            
            return randomPoint;
        }

        private void Update()
        {
            // Make sure we're in patrolling state if no other important state is active
            if (missionSystem.currentState == DroneMissionState.Idle && 
                currentPatrolPoints.Count > 0)
            {
                // If it's in idle state but should be patrolling, force patrol state
                Debug.Log("Drone in Idle state but should be patrolling. Forcing patrol state.");
                ForcePatrolState();
            }
            
            // Check if we're in a patrolling state
            if (missionSystem.currentState == DroneMissionState.Patrolling)
            {
                // Make sure the AI controller has a target
                if (aiController.target == null && currentPatrolPoints.Count > 0)
                {
                    SetNextPatrolPoint();
                }
                
                // Handle timeout at waypoint
                if (currentPatrolPoints.Count > 0 && aiController.target != null)
                {
                    // Calculate distance to current patrol point
                    float distanceToTarget = Vector3.Distance(
                        transform.position, 
                        currentPatrolPoints[currentPatrolIndex].position);
                    
                    // Check if we've moved
                    float movementDelta = Vector3.Distance(transform.position, lastPosition);
                    
                    // Increment timers
                    timeAtCurrentPoint += Time.deltaTime;
                    
                    // Track stationary time
                    if (movementDelta < 0.1f)
                    {
                        stationaryTime += Time.deltaTime;
                    }
                    else
                    {
                        stationaryTime = 0f;
                    }
                    
                    // Force next point conditions:
                    // 1. Been at waypoint too long
                    // 2. Been stationary for too long near waypoint
                    // 3. Been stationary for too long anywhere
                    if (timeAtCurrentPoint > maxTimeAtPoint || 
                        (distanceToTarget < waypointStuckDistance && stationaryTime > 5f) ||
                        stationaryTime > 10f)
                    {
                        Debug.Log($"Forcing next patrol point. Reason: " + 
                                 (timeAtCurrentPoint > maxTimeAtPoint ? "Time exceeded" : 
                                  stationaryTime > 10f ? "Drone stationary too long" : 
                                  "Stuck near waypoint"));
                        
                        GoToNextPatrolPoint();
                    }
                }
                
                // Normal waypoint check
                if (aiController.reachedTarget && currentPatrolPoints.Count > 0)
                {
                    Debug.Log("Reached patrol point normally, advancing to next");
                    GoToNextPatrolPoint();
                }
                
                // Store position for movement detection
                lastPosition = transform.position;
            }
            else
            {
                // Reset timers when not patrolling
                timeAtCurrentPoint = 0f;
                stationaryTime = 0f;
            }
        }
        
        // Generate a new patrol route
        public void GeneratePatrolRoute()
        {
            Debug.Log("Generating patrol route...");
            
            // Reset detected invalid paths counter
            invalidPathsDetected = 0;
            
            // Clear existing patrol points
            ClearPatrolPoints();
            
            // If we don't have a safe center yet, try to find one
            if (!hasSafePatrolCenter && findSafeCenterAutomatically)
            {
                FindSafePatrolCenter();
            }
            
            // Create new patrol points
            for (int i = 0; i < patrolPointCount; i++)
            {
                // Create a new patrol point
                GameObject pointObj = new GameObject("PatrolPoint_" + i);
                pointObj.transform.parent = patrolPointsContainer.transform;
                
                Vector3 position = CreateValidPatrolPoint(i);
                
                // If we found a valid position, set it
                if (position != Vector3.zero)
                {
                    pointObj.transform.position = position;
                    currentPatrolPoints.Add(pointObj.transform);
                    Debug.Log($"Created valid patrol point {i} at {position}");
                    
                    // Add to known valid positions
                    knownValidPositions.Add(position);
                }
                else
                {
                    // Destroy the object if we couldn't find a valid position
                    Debug.LogWarning($"Failed to find valid position for patrol point {i}");
                    Destroy(pointObj);
                }
            }
            
            // Connect the patrol route into a loop, but only if we have points to connect
            if (currentPatrolPoints.Count > 1)
            {
                ConnectPatrolRoute();
            }
            
            // If we have no valid patrol points, try to create at least one at the current position
            if (currentPatrolPoints.Count == 0)
            {
                Debug.LogWarning("Failed to generate any valid patrol points! Creating fallback point near current position.");
                TryCreateFallbackPatrolPoint();
            }
            
            // Final validation to ensure all points and paths are valid
            ValidateAndFixPatrolPoints();
            
            // Reset patrol index
            currentPatrolIndex = 0;
            
            Debug.Log($"Generated {currentPatrolPoints.Count} patrol points");
            
            // Update last regenerate time
            lastRegenerateTime = Time.time;
            
            // Reset patrol timers
            timeAtCurrentPoint = 0f;
            stationaryTime = 0f;
        }
        
        // Create a valid patrol point, optimized to use known valid areas
        private Vector3 CreateValidPatrolPoint(int index)
        {
            Vector3 validPosition = Vector3.zero;
            int attempts = 0;
            
            // Try to use known valid positions first for 25% of points to bias toward good areas
            if (knownValidPositions.Count > 0 && Random.value < 0.25f)
            {
                Vector3 basePos = knownValidPositions[Random.Range(0, knownValidPositions.Count)];
                
                // Try nearby positions
                for (int i = 0; i < 5; i++)
                {
                    float distance = Random.Range(minPatrolPointDistance, maxPatrolPointDistance);
                    float angle = Random.Range(0, 360f);
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                    Vector3 testPos = basePos + offset;
                    
                    // Keep within patrol radius
                    if (Vector3.Distance(testPos, patrolCenter) > patrolRadius)
                    {
                        Vector3 toCenter = testPos - patrolCenter;
                        toCenter.y = 0;
                        toCenter = toCenter.normalized * patrolRadius * 0.9f;
                        testPos = patrolCenter + toCenter;
                    }
                    
                    // Adjust height
                    if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                    {
                        testPos.y = hit.point.y + patrolPointHeight;
                    }
                    
                    if (IsPositionValid(testPos))
                    {
                        return testPos;
                    }
                }
            }
            
            // If we have FlyZones, try to directly sample inside them
            if (flyZoneLayer != 0 && requireFlyZone)
            {
                // Find all fly zone colliders in radius
                Collider[] flyZones = Physics.OverlapSphere(patrolCenter, patrolRadius, flyZoneLayer);
                
                if (flyZones.Length > 0)
                {
                    // Try to find points in fly zones for the first half of attempts
                    for (int i = 0; i < maxPositionAttempts / 2; i++)
                    {
                        // Choose a random fly zone
                        Collider flyZone = flyZones[Random.Range(0, flyZones.Length)];
                        
                        // Get a random point in the fly zone's bounds
                        Vector3 randomPoint = GetRandomPointInBounds(flyZone.bounds);
                        
                        // Ensure it's within patrol radius of center
                        if (Vector3.Distance(randomPoint, patrolCenter) > patrolRadius)
                        {
                            Vector3 toCenter = randomPoint - patrolCenter;
                            toCenter.y = 0;
                            toCenter = toCenter.normalized * patrolRadius * 0.9f;
                            randomPoint = patrolCenter + toCenter;
                        }
                        
                        // Check if it's actually in the fly zone (bounds can be larger than the collider)
                        if (IsPointInFlyZone(randomPoint))
                        {
                            // Check if this point is valid (not in a no-fly zone)
                            if (!IsPointInNoFlyZone(randomPoint) && !IsNearNoFlyZone(randomPoint, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
                            {
                                // If we're not the first point, ensure minimum distance from previous points
                                if (index > 0)
                                {
                                    float minDistance = float.MaxValue;
                                    foreach (Transform point in currentPatrolPoints)
                                    {
                                        float dist = Vector3.Distance(randomPoint, point.position);
                                        minDistance = Mathf.Min(minDistance, dist);
                                    }
                                    
                                    if (minDistance < minPatrolPointDistance)
                                    {
                                        continue; // Too close to existing point
                                    }
                                }
                                
                                return randomPoint;
                            }
                        }
                    }
                }
            }
            
            // Traditional position finding if the above failed
            do {
                Vector3 randomPos;
                
                if (index == 0)
                {
                    // First point tries to be near the drone to get started quickly
                    if (knownValidPositions.Count > 0)
                    {
                        randomPos = knownValidPositions[Random.Range(0, knownValidPositions.Count)];
                    }
                    else
                    {
                        // Starting position - try near drone first, then move outward
                        float startRadius = attempts < 5 ? 20f : patrolRadius;
                        Vector2 randomCircle = Random.insideUnitCircle * startRadius;
                        randomPos = patrolCenter + new Vector3(randomCircle.x, 0, randomCircle.y);
                    }
                }
                else
                {
                    // Subsequent points are relative to the previous point
                    Vector3 prevPos = currentPatrolPoints[index-1].position;
                    float distance = Random.Range(minPatrolPointDistance, maxPatrolPointDistance);
                    float angle = Random.Range(0, 360f);
                    
                    // Calculate new position keeping within patrol radius
                    Vector3 newPos = prevPos + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                    
                    // Make sure it's within the patrol radius of center
                    Vector3 toCenter = newPos - patrolCenter;
                    toCenter.y = 0; // Only check horizontal distance
                    
                    if (toCenter.magnitude > patrolRadius)
                    {
                        // If beyond radius, push it back within bounds
                        toCenter = toCenter.normalized * patrolRadius * 0.9f;
                        newPos = patrolCenter + toCenter;
                    }
                    
                    randomPos = newPos;
                }
                
                // Adjust height - raycast down to find terrain height
                float terrainHeight = 0;
                if (Physics.Raycast(new Vector3(randomPos.x, 1000, randomPos.z), Vector3.down, out RaycastHit hit, 2000f))
                {
                    terrainHeight = hit.point.y;
                }
                
                // Check if this position is within a no-fly zone
                Vector3 positionToCheck = new Vector3(randomPos.x, terrainHeight + patrolPointHeight, randomPos.z);
                
                // Enhanced position validity check
                if (IsPositionValid(positionToCheck))
                {
                    validPosition = positionToCheck;
                    return validPosition;
                }
                
                attempts++;
                
            } while (attempts < maxPositionAttempts);
            
            return validPosition; // Will be Vector3.zero if no valid position found
        }
        
        // Comprehensive position validity check
        private bool IsPositionValid(Vector3 position)
        {
            // First check if it's in a fly zone (if required)
            if (requireFlyZone && !IsPointInFlyZone(position))
            {
                if (verboseDebugLogging)
                {
                    Debug.Log($"Position {position} rejected: Not in FlyZone");
                }
                return false;
            }
                
            // Then check it's not in a no-fly zone
            if (IsPointInNoFlyZone(position) || IsNearNoFlyZone(position, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
            {
                if (verboseDebugLogging)
                {
                    Debug.Log($"Position {position} rejected: In or near NoFlyZone");
                }
                return false;
            }
                
            return true;
        }
        
        // Connect patrol route smartly
        private void ConnectPatrolRoute()
        {
            if (currentPatrolPoints.Count <= 1) return;
            
            Vector3 firstPos = currentPatrolPoints[0].position;
            Vector3 lastPos = currentPatrolPoints[currentPatrolPoints.Count - 1].position;
            
            // Check if the first and last points can be connected directly
            if (!DoesPathIntersectNoFlyZone(lastPos, firstPos))
            {
                // Good, we can complete the loop without a connecting point
                return;
            }
            
            // If direct connection not possible, try to add a connecting point
            float distance = Vector3.Distance(lastPos, firstPos);
            if (distance > minPatrolPointDistance * 1.5f)
            {
                // Try midpoint first
                Vector3 midPoint = Vector3.Lerp(lastPos, firstPos, 0.5f);
                
                // Adjust height
                if (Physics.Raycast(new Vector3(midPoint.x, 1000, midPoint.z), Vector3.down, out RaycastHit hit, 2000f))
                {
                    midPoint.y = hit.point.y + patrolPointHeight;
                }
                
                if (IsPositionValid(midPoint))
                {
                    // Check both paths
                    if (!DoesPathIntersectNoFlyZone(lastPos, midPoint) && !DoesPathIntersectNoFlyZone(midPoint, firstPos))
                    {
                        GameObject connectPoint = new GameObject("PatrolPoint_Connect");
                        connectPoint.transform.parent = patrolPointsContainer.transform;
                        connectPoint.transform.position = midPoint;
                        currentPatrolPoints.Add(connectPoint.transform);
                        Debug.Log("Added connecting point to complete patrol loop");
                        return;
                    }
                }
                
                // Try intermediate points
                for (float fraction = 0.25f; fraction <= 0.75f; fraction += 0.25f)
                {
                    Vector3 intermediatePoint = Vector3.Lerp(lastPos, firstPos, fraction);
                    
                    // Adjust height
                    if (Physics.Raycast(new Vector3(intermediatePoint.x, 1000, intermediatePoint.z), Vector3.down, out RaycastHit hit2, 2000f))
                    {
                        intermediatePoint.y = hit2.point.y + patrolPointHeight;
                    }
                    
                    if (IsPositionValid(intermediatePoint))
                    {
                        // Check paths
                        if ((fraction == 0.25f && !DoesPathIntersectNoFlyZone(lastPos, intermediatePoint)) ||
                            (fraction == 0.75f && !DoesPathIntersectNoFlyZone(intermediatePoint, firstPos)))
                        {
                            GameObject connectPoint = new GameObject("PatrolPoint_Connect");
                            connectPoint.transform.parent = patrolPointsContainer.transform;
                            connectPoint.transform.position = intermediatePoint;
                            currentPatrolPoints.Add(connectPoint.transform);
                            Debug.Log($"Added intermediate connecting point at {fraction} to help complete patrol loop");
                        }
                    }
                }
            }
        }
        
        // Try to create at least one valid patrol point if all others failed
        private void TryCreateFallbackPatrolPoint()
        {
            Vector3 currentPos = transform.position;
            bool foundValidPoint = false;
            
            // First try current position directly
            if (IsPositionValid(currentPos))
            {
                GameObject pointObj = new GameObject("PatrolPoint_CurrentPos");
                pointObj.transform.parent = patrolPointsContainer.transform;
                pointObj.transform.position = currentPos;
                currentPatrolPoints.Add(pointObj.transform);
                
                knownValidPositions.Add(currentPos);
                Debug.Log($"Using current position as fallback patrol point at {currentPos}");
                return;
            }
            
            // Try using any known valid positions first
            if (knownValidPositions.Count > 0)
            {
                Vector3 validPos = knownValidPositions[0];
                GameObject pointObj = new GameObject("PatrolPoint_KnownValid");
                pointObj.transform.parent = patrolPointsContainer.transform;
                pointObj.transform.position = validPos;
                currentPatrolPoints.Add(pointObj.transform);
                
                Debug.Log($"Using known valid position as fallback patrol point at {validPos}");
                return;
            }
            
            // Try to find a point in a fly zone if possible
            if (flyZoneLayer != 0)
            {
                Collider[] flyZones = Physics.OverlapSphere(transform.position, 200f, flyZoneLayer);
                if (flyZones.Length > 0)
                {
                    for (int zoneIndex = 0; zoneIndex < flyZones.Length; zoneIndex++)
                    {
                        Collider flyZone = flyZones[zoneIndex];
                        
                        // Try several random points in this zone
                        for (int i = 0; i < 10; i++)
                        {
                            Vector3 randomPoint = GetRandomPointInBounds(flyZone.bounds);
                            
                            // Check if it's actually in the fly zone (bounds can be larger than the collider)
                            if (IsPointInFlyZone(randomPoint) && !IsPointInNoFlyZone(randomPoint) && 
                                !IsNearNoFlyZone(randomPoint, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
                            {
                                // Create point
                                GameObject pointObj = new GameObject("PatrolPoint_FlyZoneFallback");
                                pointObj.transform.parent = patrolPointsContainer.transform;
                                pointObj.transform.position = randomPoint;
                                currentPatrolPoints.Add(pointObj.transform);
                                
                                knownValidPositions.Add(randomPoint);
                                Debug.Log($"Created fallback patrol point in fly zone at {randomPoint}");
                                foundValidPoint = true;
                                break;
                            }
                        }
                        
                        if (foundValidPoint) break;
                    }
                }
            }
            
            // If we still don't have a valid point, try a spiral search
            if (!foundValidPoint)
            {
                // Try in increasing distance from current position
                for (float distance = 10f; distance <= patrolRadius * 2; distance += 10f)
                {
                    // Try 12 directions (30° intervals)
                    for (int angle = 0; angle < 360; angle += 30)
                    {
                        Vector3 testPos = currentPos + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                        
                        // Adjust height
                        float terrainHeight = 0;
                        if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                        {
                            terrainHeight = hit.point.y;
                        }
                        
                        testPos.y = terrainHeight + patrolPointHeight;
                        
                        if (IsPositionValid(testPos))
                        {
                            // Create fallback point
                            GameObject pointObj = new GameObject("PatrolPoint_Fallback");
                            pointObj.transform.parent = patrolPointsContainer.transform;
                            pointObj.transform.position = testPos;
                            currentPatrolPoints.Add(pointObj.transform);
                            
                            // Remember this position for future use
                            knownValidPositions.Add(testPos);
                            
                            foundValidPoint = true;
                            Debug.Log($"Created fallback patrol point at {testPos}, {distance}m from current position");
                            break;
                        }
                    }
                    
                    if (foundValidPoint) break;
                }
            }
            
            // If all else fails, temporarily disable FlyZone requirement and try again
            if (!foundValidPoint && requireFlyZone)
            {
                Debug.LogWarning("Could not find valid patrol point in FlyZone! Temporarily disabling FlyZone requirement.");
                bool oldRequireFlyZone = requireFlyZone;
                requireFlyZone = false;
                
                // Try a final spiral search
                for (float distance = 10f; distance <= patrolRadius * 3; distance += 15f)
                {
                    for (int angle = 0; angle < 360; angle += 45)
                    {
                        Vector3 testPos = currentPos + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                        
                        // Adjust height
                        float terrainHeight = 0;
                        if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                        {
                            terrainHeight = hit.point.y;
                        }
                        
                        testPos.y = terrainHeight + patrolPointHeight;
                        
                        if (!IsPointInNoFlyZone(testPos) && !IsNearNoFlyZone(testPos, noFlyZoneCheckRadius))
                        {
                            // Create emergency fallback point
                            GameObject pointObj = new GameObject("PatrolPoint_EmergencyFallback");
                            pointObj.transform.parent = patrolPointsContainer.transform;
                            pointObj.transform.position = testPos;
                            currentPatrolPoints.Add(pointObj.transform);
                            
                            foundValidPoint = true;
                            Debug.LogWarning($"Created emergency fallback point at {testPos} with FlyZone requirement disabled");
                            break;
                        }
                    }
                    
                    if (foundValidPoint) break;
                }
                
                requireFlyZone = oldRequireFlyZone;
            }
            
            if (!foundValidPoint)
            {
                Debug.LogError("Could not create ANY valid patrol points! Drone may be completely surrounded by no-fly zones or unable to find fly zones.");
                // In this case, we need to deal with having no valid points at all
                // One option is to create a stationary point right above the drone
                Vector3 emergencyPoint = transform.position + Vector3.up * 30f;
                GameObject pointObj = new GameObject("PatrolPoint_Emergency");
                pointObj.transform.parent = patrolPointsContainer.transform;
                pointObj.transform.position = emergencyPoint;
                currentPatrolPoints.Add(pointObj.transform);
                Debug.LogWarning("Created emergency point directly above drone due to no valid patrol areas!");
            }
        }
        
        // Validate all patrol points to ensure they're not in no-fly zones
        private void ValidateAndFixPatrolPoints()
        {
            // Fix any individual points that are in no-fly zones
            for (int i = currentPatrolPoints.Count - 1; i >= 0; i--)
            {
                if (currentPatrolPoints[i] == null) continue;
                
                Vector3 position = currentPatrolPoints[i].position;
                
                // Check if point is invalid
                if (!IsPositionValid(position))
                {
                    Debug.LogWarning($"Patrol point {i} at {position} is invalid - attempting to fix");
                    
                    Vector3 fixedPosition = FindSafePositionNear(position);
                    if (fixedPosition != Vector3.zero)
                    {
                        // Move the point to this valid position
                        currentPatrolPoints[i].position = fixedPosition;
                        Debug.Log($"Moved patrol point {i} to valid position at {fixedPosition}");
                    }
                    else
                    {
                        // If we couldn't find a valid position, remove this point
                        Debug.LogWarning($"Could not find valid position for patrol point {i} - removing it");
                        Destroy(currentPatrolPoints[i].gameObject);
                        currentPatrolPoints.RemoveAt(i);
                    }
                }
            }
            
            // Now check for invalid paths between points
            invalidPathsDetected = 0;
            for (int i = 0; i < currentPatrolPoints.Count; i++)
            {
                int nextIndex = (i + 1) % currentPatrolPoints.Count;
                
                if (nextIndex < currentPatrolPoints.Count && 
                    currentPatrolPoints[i] != null && 
                    currentPatrolPoints[nextIndex] != null)
                {
                    Vector3 start = currentPatrolPoints[i].position;
                    Vector3 end = currentPatrolPoints[nextIndex].position;
                    
                    if (DoesPathIntersectNoFlyZone(start, end) || !DoesPathStayInFlyZone(start, end))
                    {
                        invalidPathsDetected++;
                        Debug.LogWarning($"Path from point {i} to {nextIndex} is invalid (in no-fly zone or out of fly zone)!");
                        
                        // Try to insert intermediate point
                        TryInsertIntermediatePoint(i, nextIndex);
                    }
                }
            }
            
            // If too many invalid paths, log warning
            if (invalidPathsDetected > invalidPathThreshold)
            {
                Debug.LogWarning($"WARNING: {invalidPathsDetected} invalid paths detected. Drone may struggle to patrol effectively!");
            }
        }
        
        // Try to find a safe position near a given point
        private Vector3 FindSafePositionNear(Vector3 position)
        {
            // Try to find a point in a fly zone near the original position
            if (flyZoneLayer != 0 && requireFlyZone)
            {
                // Find all fly zone colliders near this position
                Collider[] flyZones = Physics.OverlapSphere(position, noFlyZoneCheckRadius * 10f, flyZoneLayer);
                
                if (flyZones.Length > 0)
                {
                    // Try to find a valid point in each fly zone
                    foreach (Collider flyZone in flyZones)
                    {
                        // First try to find the closest point on the fly zone
                        Vector3 closestPoint = flyZone.ClosestPoint(position);
                        
                        // Adjust height
                        if (Physics.Raycast(new Vector3(closestPoint.x, 1000, closestPoint.z), Vector3.down, out RaycastHit hit, 2000f))
                        {
                            closestPoint.y = hit.point.y + patrolPointHeight;
                        }
                        
                        // Check if this point is valid
                        if (!IsPointInNoFlyZone(closestPoint) && !IsNearNoFlyZone(closestPoint, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
                        {
                            return closestPoint;
                        }
                        
                        // Try a few random points in this fly zone
                        for (int i = 0; i < 5; i++)
                        {
                            Vector3 randomPoint = GetRandomPointInBounds(flyZone.bounds);
                            
                            // Check if the random point is actually in the fly zone collider
                            if (IsPointInFlyZone(randomPoint) && !IsPointInNoFlyZone(randomPoint) && 
                                !IsNearNoFlyZone(randomPoint, noFlyZoneCheckRadius * noFlyZoneSafetyMargin))
                            {
                                return randomPoint;
                            }
                        }
                    }
                }
            }
            
            // Generic spiral search as fallback
            for (float distance = noFlyZoneCheckRadius * 2; distance <= noFlyZoneCheckRadius * 10; distance += noFlyZoneCheckRadius)
            {
                for (int angle = 0; angle < 360; angle += 30)
                {
                    Vector3 testPos = position + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                    
                    // Adjust height
                    if (Physics.Raycast(new Vector3(testPos.x, 1000, testPos.z), Vector3.down, out RaycastHit hit, 2000f))
                    {
                        testPos.y = hit.point.y + patrolPointHeight;
                    }
                    
                    // Check if this position is valid
                    if (IsPositionValid(testPos))
                    {
                        // Remember for future use
                        knownValidPositions.Add(testPos);
                        return testPos;
                    }
                }
            }
            
            return Vector3.zero; // No valid position found
        }
        
        // Try to insert an intermediate point to avoid no-fly zone
        private void TryInsertIntermediatePoint(int startIndex, int endIndex)
        {
            if (startIndex >= currentPatrolPoints.Count || endIndex >= currentPatrolPoints.Count) return;
            
            Vector3 start = currentPatrolPoints[startIndex].position;
            Vector3 end = currentPatrolPoints[endIndex].position;
            
            // Try several intermediate positions
            for (float t = 0.25f; t <= 0.75f; t += 0.25f)
            {
                Vector3 midPoint = Vector3.Lerp(start, end, t);
                
                // Adjust height
                if (Physics.Raycast(new Vector3(midPoint.x, 1000, midPoint.z), Vector3.down, out RaycastHit hit, 2000f))
                {
                    midPoint.y = hit.point.y + patrolPointHeight;
                }
                
                // Try moving point around to find valid location
                for (float offset = 0; offset <= 30f; offset += 10f)
                {
                    if (offset > 0)
                    {
                        // Try perpendicular offsets
                        Vector3 dir = Vector3.Cross(Vector3.up, (end - start).normalized).normalized;
                        Vector3 offsetPos = midPoint + dir * offset;
                        
                        // Adjust height again
                        if (Physics.Raycast(new Vector3(offsetPos.x, 1000, offsetPos.z), Vector3.down, out RaycastHit hit2, 2000f))
                        {
                            offsetPos.y = hit2.point.y + patrolPointHeight;
                        }
                        
                        midPoint = offsetPos;
                    }
                    
                    if (IsPositionValid(midPoint))
                    {
                        // Check if intermediate paths are valid
                        if ((!DoesPathIntersectNoFlyZone(start, midPoint) && DoesPathStayInFlyZone(start, midPoint)) &&
                            (!DoesPathIntersectNoFlyZone(midPoint, end) && DoesPathStayInFlyZone(midPoint, end)))
                        {
                            // Create intermediate point
                            GameObject intermediateObj = new GameObject($"PatrolPoint_Intermediate_{startIndex}_{endIndex}");
                            intermediateObj.transform.parent = patrolPointsContainer.transform;
                            intermediateObj.transform.position = midPoint;
                            
                            // Insert between the two points
                            if (endIndex > startIndex)
                            {
                                currentPatrolPoints.Insert(endIndex, intermediateObj.transform);
                            }
                            else
                            {
                                // If it loops back, add to end
                                currentPatrolPoints.Add(intermediateObj.transform);
                            }
                            
                            Debug.Log($"Added intermediate point at {midPoint} to fix invalid path between points {startIndex} and {endIndex}");
                            return;
                        }
                    }
                }
            }
            
            Debug.LogWarning($"Could not find valid intermediate point between {startIndex} and {endIndex}");
        }
        
        // Check if a point is within a no-fly zone
        private bool IsPointInNoFlyZone(Vector3 position)
        {
            if (noFlyZoneLayer == 0)
            {
                // If no layer is set, assume all points are valid
                return false;
            }
            
            // Check if the point is inside any collider in the noFlyZoneLayer
            int numHits = Physics.OverlapSphereNonAlloc(position, noFlyZoneCheckRadius, zoneHits, noFlyZoneLayer);
            bool isInNoFlyZone = numHits > 0;
            
            if (isInNoFlyZone && verboseDebugLogging)
            {
                Debug.Log($"Position {position} is inside a no-fly zone");
            }
            
            return isInNoFlyZone;
        }
        
        // Check if a point is near a no-fly zone with a specified margin
        private bool IsNearNoFlyZone(Vector3 position, float checkDistance)
        {
            if (noFlyZoneLayer == 0)
            {
                // If no layer is set, assume all points are valid
                return false;
            }
            
            int numHits = Physics.OverlapSphereNonAlloc(position, checkDistance, zoneHits, noFlyZoneLayer);
            bool isNearNoFlyZone = numHits > 0;
            
            if (isNearNoFlyZone && verboseDebugLogging)
            {
                Debug.Log($"Position {position} is near a no-fly zone (within {checkDistance}m)");
            }
            
            return isNearNoFlyZone;
        }
        
        // Check if a point is inside a fly zone
        private bool IsPointInFlyZone(Vector3 position)
        {
            if (flyZoneLayer == 0 || !requireFlyZone)
            {
                // If no fly zone layer is set or not required, assume everywhere is valid
                return true;
            }
            
            // Check if the point is inside any collider in the flyZoneLayer
            int numHits = Physics.OverlapSphereNonAlloc(position, flyZoneCheckRadius, zoneHits, flyZoneLayer);
            bool isInFlyZone = numHits > 0;
            
            if (!isInFlyZone && verboseDebugLogging)
            {
                Debug.Log($"Position {position} is NOT inside a fly zone");
            }
            
            return isInFlyZone;
        }
        
        // NEW: Check if a path stays entirely within a fly zone
        private bool DoesPathStayInFlyZone(Vector3 start, Vector3 end)
        {
            // If fly zones aren't required, path is always valid
            if (flyZoneLayer == 0 || !requireFlyZone)
                return true;
                
            // First check if both endpoints are in fly zones
            if (!IsPointInFlyZone(start) || !IsPointInFlyZone(end))
                return false;
                
            // Calculate direction and distance
            Vector3 direction = end - start;
            float distance = direction.magnitude;
            
            // Check multiple points along the path
            int checkPoints = Mathf.Max(flyZonePathCheckPoints, Mathf.CeilToInt(distance / 5f)); // At least flyZonePathCheckPoints points, or one every 5 meters
            
            for (int i = 1; i < checkPoints; i++)
            {
                float t = (float)i / checkPoints;
                Vector3 pointToCheck = Vector3.Lerp(start, end, t);
                
                if (!IsPointInFlyZone(pointToCheck))
                {
                    if (verboseDebugLogging)
                    {
                        Debug.Log($"Path from {start} to {end} exits fly zone at point {pointToCheck}");
                    }
                    return false;
                }
            }
            
            return true;
        }
        
        // Check if a line passes through a no-fly zone
        private bool DoesPathIntersectNoFlyZone(Vector3 start, Vector3 end)
        {
            // If either start or end point is in a no-fly zone, path is invalid
            if (IsPointInNoFlyZone(start) || IsPointInNoFlyZone(end))
                return true;
                
            // If the path doesn't stay in fly zones, consider it invalid
            if (requireFlyZone && !DoesPathStayInFlyZone(start, end))
                return true;
                
            if (noFlyZoneLayer == 0)
            {
                // If no layer is set, assume all paths are valid
                return false;
            }
            
            // Calculate direction and distance
            Vector3 direction = end - start;
            float distance = direction.magnitude;
            direction.Normalize();
            
            // Use a larger buffer for the ray
            float buffer = noFlyZoneCheckRadius * noFlyZoneSafetyMargin;
            
            // Use SphereCast to check if path intersects with no-fly zone
            return Physics.SphereCast(start, buffer, direction, out RaycastHit hit, distance, noFlyZoneLayer);
        }
        
        // Go to the next patrol point
        public void GoToNextPatrolPoint()
        {
            if (currentPatrolPoints.Count == 0)
                return;
                
            // Log current status
            Debug.Log($"Moving from patrol point {currentPatrolIndex} to next point");
            
            // Reset timers
            timeAtCurrentPoint = 0f;
            stationaryTime = 0f;
            
            // Move to next point
            SetNextPatrolPoint();
        }
        
        // Set the next patrol point as the target
        private void SetNextPatrolPoint()
        {
            if (currentPatrolPoints.Count == 0)
                return;
            
            // Increment index
            currentPatrolIndex = (currentPatrolIndex + 1) % currentPatrolPoints.Count;
            
            // Make sure we have a valid patrol point
            if (currentPatrolIndex >= currentPatrolPoints.Count)
            {
                currentPatrolIndex = 0;
            }
            
            // Safety check for null patrol point
            while (currentPatrolIndex < currentPatrolPoints.Count && 
                  (currentPatrolPoints[currentPatrolIndex] == null || !currentPatrolPoints[currentPatrolIndex].gameObject.activeInHierarchy))
            {
                currentPatrolIndex = (currentPatrolIndex + 1) % currentPatrolPoints.Count;
                
                // Break if we've looped all the way around
                if (currentPatrolIndex == 0)
                    break;
            }
            
            // Set the new target
            if (currentPatrolIndex < currentPatrolPoints.Count && currentPatrolPoints[currentPatrolIndex] != null)
            {
                // Check if path to next point goes through no-fly zone
                Vector3 currentPos = transform.position;
                Vector3 targetPos = currentPatrolPoints[currentPatrolIndex].position;
                
                if (DoesPathIntersectNoFlyZone(currentPos, targetPos))
                {
                    Debug.LogWarning($"Path to next patrol point {currentPatrolIndex} intersects with no-fly zone!");
                    invalidPathsDetected++;
                    
                    // If too many invalid paths detected, regenerate
                    if (invalidPathsDetected > invalidPathThreshold)
                    {
                        Debug.LogWarning("Too many invalid paths detected! Regenerating entire patrol route.");
                        GeneratePatrolRoute();
                        
                        if (currentPatrolPoints.Count > 0)
                        {
                            // Start with the first point after regeneration
                            currentPatrolIndex = 0;
                            aiController.SetTarget(currentPatrolPoints[currentPatrolIndex]);
                            ResetReachedTargetFlag();
                        }
                        return;
                    }
                    
                    // Try to find a better next point
                    int alternateIndex = FindBetterNextPoint();
                    if (alternateIndex >= 0 && alternateIndex != currentPatrolIndex)
                    {
                        Debug.Log($"Found better next point {alternateIndex} to avoid no-fly zone");
                        currentPatrolIndex = alternateIndex;
                    }
                }
                
                aiController.SetTarget(currentPatrolPoints[currentPatrolIndex]);
                ResetReachedTargetFlag();
                
                Debug.Log($"Now targeting patrol point {currentPatrolIndex} at {currentPatrolPoints[currentPatrolIndex].position}");
            }
            else
            {
                Debug.LogWarning("No valid patrol points found!");
            }
        }
        
        // Find a better next point that doesn't go through no-fly zone
        private int FindBetterNextPoint()
        {
            Vector3 currentPos = transform.position;
            float bestScore = float.MinValue;
            int bestIndex = -1;
            
            for (int i = 0; i < currentPatrolPoints.Count; i++)
            {
                if (i == currentPatrolIndex || currentPatrolPoints[i] == null) continue;
                
                Vector3 targetPos = currentPatrolPoints[i].position;
                float distance = Vector3.Distance(currentPos, targetPos);
                
                // Check if path is valid
                if (!DoesPathIntersectNoFlyZone(currentPos, targetPos))
                {
                    // Score is based on distance (closer is better) and index (lower is better)
                    float distanceScore = 1.0f / (distance + 1.0f);
                    float indexScore = 1.0f / (Mathf.Abs(i - currentPatrolIndex) + 1.0f);
                    float score = distanceScore * 0.7f + indexScore * 0.3f;
                    
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIndex = i;
                    }
                }
            }
            
            return bestIndex;
        }
        
        // Reset the reachedTarget flag via reflection
        private void ResetReachedTargetFlag()
        {
            if (aiController.reachedTarget)
            {
                try
                {
                    var field = aiController.GetType().GetField("reachedTarget", 
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    
                    if (field != null)
                    {
                        field.SetValue(aiController, false);
                        if (verboseDebugLogging) Debug.Log("Reset reachedTarget flag via reflection");
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"Could not reset reachedTarget flag: {e.Message}");
                }
            }
        }
        
        // Clear all patrol points
        private void ClearPatrolPoints()
        {
            // Remove all existing patrol points
            foreach (Transform point in currentPatrolPoints)
            {
                if (point != null)
                {
                    Destroy(point.gameObject);
                }
            }
            
            currentPatrolPoints.Clear();
            
            // Clear any children in the container
            if (patrolPointsContainer != null)
            {
                foreach (Transform child in patrolPointsContainer.transform)
                {
                    Destroy(child.gameObject);
                }
            }
        }
        
        // Coroutine to regenerate patrol routes periodically
        private IEnumerator PatrolRegenerationRoutine()
        {
            // Initial wait to ensure everything is set up
            yield return new WaitForSeconds(5f);
            
            while (true)
            {
                // Determine regeneration interval based on detected invalid paths
                float interval = invalidPathsDetected > invalidPathThreshold ? 
                                 emergencyRegenerateInterval : regeneratePatrolInterval;
                
                yield return new WaitForSeconds(interval);
                
                // Only regenerate if in patrol state
                if (missionSystem.currentState == DroneMissionState.Patrolling)
                {
                    Debug.Log($"Regenerating patrol route (scheduled, {invalidPathsDetected} invalid paths detected)");
                    GeneratePatrolRoute();
                    
                    // Update mission system with new patrol points
                    missionSystem.AssignPatrolPoints(currentPatrolPoints);
                    
                    // Reset patrol index in mission system
                    missionSystem.ResetPatrolIndex();
                    
                    // Set first patrol point as target
                    if (currentPatrolPoints.Count > 0)
                    {
                        aiController.SetTarget(currentPatrolPoints[0]);
                        ResetReachedTargetFlag();
                    }
                }
            }
        }

        // Force the mission system into patrolling state
        private void ForcePatrolState()
        {
            if (missionSystem != null)
            {
                Debug.Log("AutoPatrolSystem: Forcing drone to Patrolling state");
                
                // First assign patrol points to mission system
                if (currentPatrolPoints.Count > 0)
                {
                    missionSystem.AssignPatrolPoints(currentPatrolPoints);
                    
                    // Also reset patrol index when forcing patrol state
                    missionSystem.ResetPatrolIndex();
                    
                    // NOW the ChangeState method is public, so we can call it directly
                    missionSystem.ChangeState(DroneMissionState.Patrolling);
                    
                    // Directly set the target for the first patrol point
                    // which may help if the state change didn't handle this correctly
                    if (aiController != null && currentPatrolIndex < currentPatrolPoints.Count)
                    {
                        aiController.SetTarget(currentPatrolPoints[currentPatrolIndex]);
                        ResetReachedTargetFlag();
                    }
                    
                    Debug.Log("Successfully forced drone to patrolling state");
                }
                else
                {
                    Debug.LogWarning("Cannot force patrolling state - no patrol points defined");
                }
            }
        }
        
        private void OnDrawGizmos()
        {
            // Draw patrol radius
            Vector3 center = Application.isPlaying ? patrolCenter : 
                            (centerPoint != null ? centerPoint.position : transform.position);
            
            Gizmos.color = new Color(0, 0.5f, 1, 0.2f);
            Gizmos.DrawWireSphere(center, patrolRadius);
            
            // Draw no-fly zone check radius
            Gizmos.color = new Color(1, 0, 0, 0.2f);
            Gizmos.DrawWireSphere(transform.position, noFlyZoneCheckRadius);
            
            // Draw extra safety margin
            Gizmos.color = new Color(1, 0.5f, 0, 0.1f);
            Gizmos.DrawWireSphere(transform.position, noFlyZoneCheckRadius * noFlyZoneSafetyMargin);
            
            // Draw fly zone check radius
            if (flyZoneLayer != 0 && requireFlyZone)
            {
                Gizmos.color = new Color(0, 0.8f, 0, 0.2f);
                Gizmos.DrawWireSphere(transform.position, flyZoneCheckRadius);
            }
            
            // Visualize known valid positions
            if (visualizeValidArea && Application.isPlaying && knownValidPositions.Count > 0)
            {
                Gizmos.color = new Color(0, 1, 0, 0.3f);
                foreach (Vector3 pos in knownValidPositions)
                {
                    Gizmos.DrawSphere(pos, 1f);
                }
            }
            
            // Draw patrol route
            if (currentPatrolPoints.Count > 1)
            {
                for (int i = 0; i < currentPatrolPoints.Count; i++)
                {
                    if (currentPatrolPoints[i] != null)
                    {
                        // Draw point
                        if (i == currentPatrolIndex && Application.isPlaying)
                            Gizmos.color = Color.green; // Current target
                        else if (i == 0)
                            Gizmos.color = Color.blue; // Start point
                        else
                            Gizmos.color = Color.yellow; // Regular point
                            
                        Gizmos.DrawSphere(currentPatrolPoints[i].position, 1f);
                        
                        // Draw line to next point
                        int nextIndex = (i + 1) % currentPatrolPoints.Count;
                        if (nextIndex < currentPatrolPoints.Count && currentPatrolPoints[nextIndex] != null)
                        {
                            Vector3 start = currentPatrolPoints[i].position;
                            Vector3 end = currentPatrolPoints[nextIndex].position;
                            
                            // Check if path intersects with no-fly zone and color accordingly
                            if (Application.isPlaying && DoesPathIntersectNoFlyZone(start, end))
                            {
                                Gizmos.color = Color.red; // Red for invalid paths
                            }
                            else
                            {
                                Gizmos.color = Color.cyan; // Default color for safe paths
                            }
                            
                            Gizmos.DrawLine(start, end);
                        }
                    }
                }
            }
        }
        
        private void OnDestroy()
        {
            // Clean up patrol points container
            if (patrolPointsContainer != null)
            {
                Destroy(patrolPointsContainer);
            }
        }
    }
}