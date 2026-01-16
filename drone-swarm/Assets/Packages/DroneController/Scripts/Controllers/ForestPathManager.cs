using UnityEngine;
using System.Collections.Generic;

namespace DroneController
{
    /// <summary>
    /// Manages pathfinding through forested terrain for individual drones.
    ///
    /// Algorithm Overview:
    /// This system generates obstacle-avoiding paths through dense forest environments
    /// by evaluating tree density, clearance, and no-fly zones at each path step.
    ///
    /// Path Generation Algorithm:
    ///   1. Start from current position toward target
    ///   2. At each step, evaluate multiple candidate directions (11 horizontal × 5 vertical)
    ///   3. Score each direction based on:
    ///      - Progress toward target (highest weight)
    ///      - Tree density (lower is better)
    ///      - Available clearance (higher is better)
    ///      - Height preference deviation
    ///      - No-fly zone violations (heaviest penalty)
    ///   4. Select highest-scoring direction
    ///   5. Repeat until target reached or max path length exceeded
    ///   6. Apply Laplacian smoothing to reduce jaggedness
    ///
    /// Performance Optimization:
    /// - Tree density calculations are cached per grid cell
    /// - Cache clears every 5 seconds to handle moving obstacles
    /// - Box casts used for accurate collision detection with tree colliders
    ///
    /// Dependencies:
    /// - Requires DroneAIController component on same GameObject
    /// - Uses treeLayer for obstacle detection
    /// - Uses noFlyZoneLayer for restricted area detection
    ///
    /// See Also: ARCHITECTURE.md for detailed algorithm documentation
    /// </summary>
    public class ForestPathManager : MonoBehaviour
    {
        // ============================================================
        // SECTION: Path Configuration
        // Purpose: Control path generation distance and resolution
        // ============================================================

        /// <summary>
        /// Maximum total path length in meters before path generation stops.
        /// WHY: Prevents infinite loops and limits computational cost for distant targets.
        /// Range: 50-500 | Default: 150m
        /// </summary>
        [Header("Path Settings")]
        public float maxPathLength = 150f;

        /// <summary>
        /// Distance between consecutive path nodes in meters.
        /// WHY: Smaller = more accurate paths but higher computation cost.
        /// Range: 2-20 | Default: 8m
        /// </summary>
        public float pathNodeSpacing = 8f;

        /// <summary>
        /// Safety buffer distance around obstacles in meters.
        /// WHY: Provides margin of error for drone size and movement imprecision.
        /// Range: 1-10 | Default: 3m
        /// </summary>
        public float obstacleBuffer = 3f;

        /// <summary>
        /// LayerMask for tree/obstacle colliders to avoid.
        /// WHY: Allows path generator to detect and route around forest obstacles.
        /// </summary>
        public LayerMask treeLayer;

        /// <summary>
        /// Enable/disable runtime path visualization gizmos.
        /// </summary>
        public bool visualizePath = true;

        // ============================================================
        // SECTION: No-Fly Zone Configuration
        // Purpose: Define restricted airspace handling
        // ============================================================

        /// <summary>
        /// LayerMask identifying restricted flight zones (e.g., enemy AA coverage).
        /// WHY: Military drones must respect restricted airspace for safety/stealth.
        /// </summary>
        [Header("No-Fly Zone Settings")]
        public LayerMask noFlyZoneLayer;

        /// <summary>
        /// Score penalty applied when path enters no-fly zone (non-strict mode).
        /// WHY: Makes no-fly zones heavily discouraged while allowing emergency transit.
        /// Range: 100-10000 | Default: 1000
        /// </summary>
        public float noFlyZonePenalty = 1000f;

        /// <summary>
        /// If true, paths NEVER enter no-fly zones (returns MinValue score).
        /// If false, no-fly zones are heavily penalized but traversable.
        /// WHY: Military operations may require absolute restriction vs tactical flexibility.
        /// </summary>
        public bool strictNoFlyZoneAvoidance = true;

        // ============================================================
        // SECTION: Forest Navigation Parameters
        // Purpose: Control 3D navigation through forest canopy
        // ============================================================

        /// <summary>
        /// Vertical distance to check for obstacles above/below path.
        /// WHY: Forest canopy varies in height; need to detect branches at multiple levels.
        /// Range: 10-50 | Default: 20m
        /// </summary>
        [Header("Forest Navigation")]
        public float verticalCheckDistance = 20f;

        /// <summary>
        /// Desired minimum clearance from obstacles.
        /// WHY: Higher clearance = safer paths through variable density forest.
        /// Range: 2-15 | Default: 5m
        /// </summary>
        public float clearancePreference = 5f;

        /// <summary>
        /// Target flying altitude above terrain.
        /// WHY: Optimal height balances visibility, obstacle density, and detection risk.
        /// Range: 5-50 | Default: 12m
        /// </summary>
        public float preferredHeight = 12f;

        /// <summary>
        /// Allowed deviation from preferred height before scoring penalty.
        /// WHY: Allows path to navigate over/under canopy gaps without excessive penalty.
        /// Range: 2-15 | Default: 5m
        /// </summary>
        public float heightVariationTolerance = 5f;

        // ============================================================
        // SECTION: Path Smoothing (Laplacian Filter)
        // Purpose: Reduce jagged path segments for smoother flight
        // ============================================================

        /// <summary>
        /// Number of smoothing passes to apply to generated path.
        /// Algorithm: Laplacian smoothing moves each point toward neighbor average.
        /// WHY: Raw paths can be jagged; smoothing creates more natural flight paths.
        /// Range: 0-10 | Default: 3
        /// </summary>
        [Header("Path Smoothing")]
        public int smoothingIterations = 3;

        /// <summary>
        /// Strength of each smoothing iteration (0=none, 1=full average).
        /// Formula: newPos = current + (prev + next - 2*current) * factor
        /// WHY: Lower values preserve path shape; higher values create smoother curves.
        /// Range: 0.1-0.8 | Default: 0.5
        /// </summary>
        public float smoothingFactor = 0.5f;

        // ============================================================
        // SECTION: Runtime State
        // Purpose: Track current path execution progress
        // ============================================================

        /// <summary>Generated waypoints from current position to target.</summary>
        private List<Vector3> pathNodes = new List<Vector3>();

        /// <summary>Reference to AI controller for setting navigation targets.</summary>
        private DroneAIController droneAI;

        /// <summary>Current navigation destination.</summary>
        private Transform currentTarget;

        /// <summary>Index of next waypoint to reach in pathNodes list.</summary>
        private int currentNodeIndex = 0;

        // ============================================================
        // SECTION: Performance Cache
        // Purpose: Avoid redundant tree density calculations
        // ============================================================

        /// <summary>
        /// Cached tree density values keyed by grid cell coordinates.
        /// WHY: Density calculations use expensive OverlapBox; caching reduces CPU load.
        /// </summary>
        private Dictionary<Vector2Int, float> densityCache = new Dictionary<Vector2Int, float>();

        /// <summary>Timer for periodic cache invalidation.</summary>
        private float cacheClearTimer = 0f;

        /// <summary>
        /// Interval in seconds between cache clears.
        /// WHY: Allows detection of dynamic obstacles (moving vehicles, falling trees).
        /// </summary>
        private const float CACHE_CLEAR_INTERVAL = 5f;

        // ============================================================
        // SECTION: Unity Lifecycle Methods
        // ============================================================

        /// <summary>
        /// Initializes component references and validates dependencies.
        /// </summary>
        void Start()
        {
            // Require DroneAIController for waypoint navigation
            droneAI = GetComponent<DroneAIController>();
            if (!droneAI)
            {
                Debug.LogError("ForestPathManager requires DroneAIController component");
                enabled = false;
            }
        }

        /// <summary>
        /// Per-frame path following and regeneration logic.
        ///
        /// Frame Update Steps:
        /// 1. Clear density cache if interval elapsed (performance optimization)
        /// 2. Check if drone reached current waypoint → advance to next
        /// 3. Check if path needs regeneration (target moved, path blocked, etc.)
        /// </summary>
        void Update()
        {
            // Step 1: Clear density cache periodically
            // WHY: Allows system to detect dynamic obstacles that may have moved
            cacheClearTimer += Time.deltaTime;
            if (cacheClearTimer >= CACHE_CLEAR_INTERVAL)
            {
                densityCache.Clear();
                cacheClearTimer = 0f;
            }

            if (currentTarget && pathNodes.Count > 0)
            {
                // Step 2: Check if we've reached current waypoint
                if (currentNodeIndex < pathNodes.Count)
                {
                    float distanceToNode = Vector3.Distance(transform.position, pathNodes[currentNodeIndex]);
                    // Use AI controller's threshold for consistent waypoint completion
                    if (distanceToNode < droneAI.waypointThreshold)
                    {
                        currentNodeIndex++;
                        UpdateDroneTarget();
                    }
                }

                // Step 3: Regenerate path if conditions require it
                if (ShouldRegeneratePath())
                {
                    GenerateForestPath(transform.position, currentTarget.position);
                }
            }
        }

        // ============================================================
        // SECTION: Public API
        // Purpose: Entry points for external navigation requests
        // ============================================================

        /// <summary>
        /// Sets a new navigation destination and generates a forest-aware path.
        ///
        /// Called By: DroneMissionSystem when assigning targets, DroneAIController
        ///
        /// Steps:
        /// 1. Clear density cache (target area may have different density)
        /// 2. Generate new path from current position to target
        /// 3. Reset waypoint index and notify AI controller
        /// </summary>
        /// <param name="target">Transform of the destination (e.g., enemy tank, patrol point)</param>
        public void SetDestination(Transform target)
        {
            if (!target) return;

            currentTarget = target;
            densityCache.Clear(); // Fresh calculations for new target area
            GenerateForestPath(transform.position, target.position);

            if (pathNodes.Count > 0)
            {
                currentNodeIndex = 0;
                UpdateDroneTarget();
            }
        }

        // ============================================================
        // SECTION: Path Regeneration Logic
        // Purpose: Determine when existing path is invalidated
        // ============================================================

        /// <summary>
        /// Evaluates whether current path should be regenerated.
        ///
        /// Regeneration Triggers:
        /// 1. No path exists
        /// 2. Target has moved more than one node spacing
        /// 3. Next path segment is now blocked by obstacle
        /// 4. Next path segment now intersects no-fly zone (strict mode)
        ///
        /// WHY: Dynamic environments require adaptive pathfinding.
        /// Moving targets, spawned obstacles, and activated no-fly zones
        /// can all invalidate previously valid paths.
        /// </summary>
        /// <returns>True if path needs regeneration</returns>
        bool ShouldRegeneratePath()
        {
            if (pathNodes.Count == 0) return true;

            // Trigger 1: Target has moved significantly
            if (Vector3.Distance(currentTarget.position, pathNodes[pathNodes.Count - 1]) > pathNodeSpacing)
                return true;

            // Trigger 2: Current path segment is now blocked
            if (currentNodeIndex < pathNodes.Count - 1)
            {
                Vector3 currentNode = pathNodes[currentNodeIndex];
                Vector3 nextNode = pathNodes[currentNodeIndex + 1];
                if (IsPathSegmentBlocked(currentNode, nextNode))
                    return true;
            }

            // Trigger 3: Current path enters newly activated no-fly zone
            if (strictNoFlyZoneAvoidance && noFlyZoneLayer != 0 && currentNodeIndex < pathNodes.Count - 1)
            {
                Vector3 currentNode = pathNodes[currentNodeIndex];
                Vector3 nextNode = pathNodes[currentNodeIndex + 1];
                if (IsPathSegmentInNoFlyZone(currentNode, nextNode))
                    return true;
            }

            return false;
        }

        // ============================================================
        // SECTION: Core Path Generation Algorithm
        // Purpose: Build waypoint path through forest terrain
        // ============================================================

        /// <summary>
        /// Generates a forest-aware path from start to end positions.
        ///
        /// Algorithm (Greedy Best-First with Multi-Criteria Scoring):
        ///   WHILE distance < maxPathLength:
        ///     1. Calculate ideal direction = normalize(end - current)
        ///     2. Evaluate 55 candidate directions (11 horizontal × 5 vertical angles)
        ///     3. Score each: progress + clearance - density - height_deviation - no_fly_penalty
        ///     4. Select highest-scoring direction
        ///     5. Add node at current + direction × spacing
        ///     6. IF within one spacing of target: finalize path
        ///   Apply Laplacian smoothing to reduce jaggedness
        ///
        /// WHY Greedy Best-First: Faster than A* for real-time pathfinding while
        /// still producing reasonable paths through complex forest terrain.
        /// </summary>
        /// <param name="start">Path origin (typically current drone position)</param>
        /// <param name="end">Path destination (target position)</param>
        void GenerateForestPath(Vector3 start, Vector3 end)
        {
            pathNodes.Clear();
            // Start with height-adjusted position to begin above terrain
            pathNodes.Add(AdjustHeightForTerrain(start));

            Vector3 currentPos = pathNodes[0];
            float totalDistance = 0f;

            // Iteratively extend path toward target
            while (totalDistance < maxPathLength)
            {
                // Calculate ideal direction (straight-line to target)
                Vector3 directionToTarget = (end - currentPos).normalized;
                // Find best actual direction considering obstacles
                Vector3 bestDirection = FindBestForestDirection(currentPos, directionToTarget);

                // Calculate next waypoint with terrain-following height
                Vector3 nextPos = currentPos + bestDirection * pathNodeSpacing;
                nextPos = AdjustHeightForTerrain(nextPos);

                pathNodes.Add(nextPos);
                currentPos = nextPos;
                totalDistance += pathNodeSpacing;

                // Check if we've reached the target area
                if (Vector3.Distance(currentPos, end) < pathNodeSpacing)
                {
                    // Handle case where target is inside a no-fly zone
                    if (strictNoFlyZoneAvoidance && IsPositionInNoFlyZone(end))
                    {
                        // Find nearest safe position outside the restricted area
                        Vector3 safeEnd = FindNearestSafePosition(end, currentPos, 10);
                        pathNodes.Add(AdjustHeightForTerrain(safeEnd));
                        Debug.LogWarning($"Target is in no-fly zone! Using nearest safe position at {safeEnd}");
                    }
                    else
                    {
                        pathNodes.Add(AdjustHeightForTerrain(end));
                    }
                    break;
                }
            }

            // Post-process: smooth path for more natural flight
            SmoothForestPath();
        }

        /// <summary>
        /// Finds the best direction to move from current position toward target,
        /// considering obstacles, tree density, and no-fly zones.
        ///
        /// Direction Search Space:
        /// - 11 horizontal angles: 0°, ±15°, ±30°, ±45°, ±60°, ±90° from ideal
        /// - 5 vertical offsets: 0, ±(tolerance/4), ±(tolerance/2)
        /// - Total: 55 candidate directions per step
        ///
        /// Optimization: First checks direct path; only searches alternatives if blocked.
        /// WHY: In sparse forest, direct path often works → saves computation.
        /// </summary>
        /// <param name="position">Current position to evaluate from</param>
        /// <param name="idealDirection">Normalized direction toward target</param>
        /// <returns>Best direction vector considering all constraints</returns>
        Vector3 FindBestForestDirection(Vector3 position, Vector3 idealDirection)
        {
            // Search space: conservative angle ranges to prevent extreme path deviations
            float[] horizontalAngles = { 0, 15, -15, 30, -30, 45, -45, 60, -60, 90, -90 };
            float[] verticalOffsets = { 0, heightVariationTolerance/4, -heightVariationTolerance/4,
                                        heightVariationTolerance/2, -heightVariationTolerance/2 };

            Vector3 bestDirection = idealDirection;
            float bestScore = float.MinValue;

            // OPTIMIZATION: First try direct path before exhaustive search
            float directScore = EvaluateForestDirection(position, idealDirection, idealDirection);
            if (directScore > -1000) // Direct path is reasonably clear
            {
                return idealDirection;
            }

            // Direct path blocked → exhaustive search of alternatives
            foreach (float hAngle in horizontalAngles)
            {
                Quaternion horizontalRot = Quaternion.Euler(0, hAngle, 0);
                Vector3 rotatedDirection = horizontalRot * idealDirection;

                foreach (float vOffset in verticalOffsets)
                {
                    // Combine horizontal rotation with vertical offset
                    Vector3 direction = rotatedDirection + Vector3.up * vOffset;
                    direction.Normalize();

                    float score = EvaluateForestDirection(position, direction, idealDirection);

                    // Heavily penalize directions pointing away from target
                    // WHY: Prevents drone from wandering aimlessly in dense forest
                    float dotProduct = Vector3.Dot(direction, idealDirection);
                    if (dotProduct < 0)
                    {
                        score *= 0.25f; // 75% penalty for backwards directions
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestDirection = direction;
                    }
                }
            }

            return bestDirection;
        }

        /// <summary>
        /// Calculates a composite score for a candidate movement direction.
        ///
        /// Score Formula:
        ///   score = (progress × 5.0) + (clearance_ratio × 1.5)
        ///         - (density × 1.5) - (height_diff_ratio × 0.5)
        ///         - (no_fly_penalty if applicable)
        ///
        /// Score Components (by weight):
        ///   1. Progress toward target (×5.0) - HIGHEST priority
        ///   2. Tree density penalty (×1.5) - avoid dense areas
        ///   3. Clearance bonus (×1.5) - prefer open areas
        ///   4. Height deviation penalty (×0.5) - stay near preferred altitude
        ///   5. No-fly zone penalty (×1000) - avoid restricted airspace
        ///
        /// Returns float.MinValue if direction is completely blocked or
        /// enters no-fly zone in strict mode.
        /// </summary>
        /// <param name="position">Current position</param>
        /// <param name="direction">Candidate direction to evaluate</param>
        /// <param name="idealDirection">Direct path to target for progress calculation</param>
        /// <returns>Composite score (higher = better)</returns>
        float EvaluateForestDirection(Vector3 position, Vector3 direction, Vector3 idealDirection)
        {
            float score = 0f;
            Vector3 potentialPos = position + direction * pathNodeSpacing;

            // HARD CONSTRAINT: Check for direct obstacles (trees, terrain)
            if (IsPathSegmentBlocked(position, potentialPos))
                return float.MinValue;

            // HARD/SOFT CONSTRAINT: No-fly zones based on strictness setting
            if (strictNoFlyZoneAvoidance && IsPositionInNoFlyZone(potentialPos))
                return float.MinValue; // Absolute prohibition
            else if (IsPositionInNoFlyZone(potentialPos))
                score -= noFlyZonePenalty; // Heavy penalty but traversable in emergency

            // SCORE COMPONENT 1: Progress toward target (highest weight)
            // Uses dot product: 1.0 = directly toward target, -1.0 = away
            float progressTowardTarget = Vector3.Dot(direction, idealDirection);
            score += progressTowardTarget * 5f;

            // Additional penalty for backwards movement
            if (progressTowardTarget < 0)
            {
                score *= 0.2f; // 80% reduction for moving away from target
            }

            // SCORE COMPONENT 2: Tree density (lower is better)
            float density = GetTreeDensity(potentialPos);
            score -= density * 1.5f;

            // SCORE COMPONENT 3: Available clearance (higher is better)
            float clearance = GetClearance(potentialPos);
            score += Mathf.Clamp(clearance / clearancePreference, 0f, 1f) * 1.5f;

            // SCORE COMPONENT 4: Height preference deviation
            float heightDiff = Mathf.Abs(potentialPos.y - preferredHeight);
            score -= (heightDiff / heightVariationTolerance) * 0.5f;

            return score;
        }

        // ============================================================
        // SECTION: Terrain & Density Evaluation
        // Purpose: Measure forest density and available clearance
        // ============================================================

        /// <summary>
        /// Calculates tree density at a position using cached grid-based sampling.
        ///
        /// Algorithm:
        /// 1. Convert world position to grid cell coordinates
        /// 2. Check cache for existing density value
        /// 3. If not cached: OverlapBox to count trees in cell volume
        /// 4. Calculate density = tree_count / search_volume
        /// 5. Cache result for future queries
        ///
        /// WHY Grid Caching: OverlapBox is expensive; caching by grid cell
        /// amortizes cost when multiple path steps query similar areas.
        /// </summary>
        /// <param name="position">World position to sample</param>
        /// <returns>Tree density (trees per cubic meter)</returns>
        float GetTreeDensity(Vector3 position)
        {
            // Convert to grid coordinates for caching
            Vector2Int gridPos = new Vector2Int(
                Mathf.RoundToInt(position.x / pathNodeSpacing),
                Mathf.RoundToInt(position.z / pathNodeSpacing)
            );

            // Return cached value if available
            if (densityCache.ContainsKey(gridPos))
                return densityCache[gridPos];

            // Define search volume: pathNodeSpacing × pathNodeSpacing × verticalCheckDistance
            Vector3 halfExtents = new Vector3(pathNodeSpacing, verticalCheckDistance/2f, pathNodeSpacing);
            Vector3 checkPosition = new Vector3(position.x, position.y + verticalCheckDistance/2f, position.z);

            // Count trees in volume using physics overlap
            Collider[] nearbyTrees = Physics.OverlapBox(checkPosition, halfExtents, Quaternion.identity, treeLayer);

            // Calculate density: trees per unit volume
            float searchVolume = pathNodeSpacing * pathNodeSpacing * verticalCheckDistance;
            float density = nearbyTrees.Length / searchVolume;

            // Cache for future queries in this area
            densityCache[gridPos] = density;
            return density;
        }

        /// <summary>
        /// Measures minimum clearance distance to nearest obstacle in 8 horizontal directions.
        ///
        /// Directions Checked:
        /// - Cardinal: Forward, Back, Left, Right
        /// - Diagonal: Forward-Right, Forward-Left, Back-Right, Back-Left
        ///
        /// WHY 8 Directions: Comprehensive coverage detects obstacles that
        /// might be missed by fewer samples, important for tight forest gaps.
        /// </summary>
        /// <param name="position">World position to check clearance from</param>
        /// <returns>Distance to nearest obstacle (capped at clearancePreference)</returns>
        float GetClearance(Vector3 position)
        {
            // 8-direction clearance check pattern
            Vector3[] directions = {
                Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
                (Vector3.forward + Vector3.right).normalized,
                (Vector3.forward + Vector3.left).normalized,
                (Vector3.back + Vector3.right).normalized,
                (Vector3.back + Vector3.left).normalized
            };

            float minClearance = clearancePreference;
            Vector3 halfExtents = Vector3.one * obstacleBuffer;

            // Find minimum distance to obstacle across all directions
            foreach (Vector3 dir in directions)
            {
                if (Physics.BoxCast(position, halfExtents, dir, out RaycastHit hit,
                    Quaternion.identity, clearancePreference, treeLayer))
                {
                    minClearance = Mathf.Min(minClearance, hit.distance);
                }
            }

            return minClearance;
        }

        /// <summary>
        /// Adjusts a position's Y coordinate to maintain preferred height above terrain.
        ///
        /// WHY: Forest floor is uneven; drones need terrain-following flight
        /// to maintain consistent altitude above ground, not sea level.
        /// </summary>
        /// <param name="position">Position to height-adjust</param>
        /// <returns>Position with Y adjusted to preferredHeight above terrain</returns>
        Vector3 AdjustHeightForTerrain(Vector3 position)
        {
            // Box cast downward to find terrain/canopy surface
            Vector3 halfExtents = new Vector3(obstacleBuffer, obstacleBuffer, obstacleBuffer);
            if (Physics.BoxCast(position + Vector3.up * verticalCheckDistance, halfExtents,
                Vector3.down, out RaycastHit hit, Quaternion.identity,
                verticalCheckDistance * 2f, treeLayer))
            {
                // Position at preferred height above detected surface
                float desiredHeight = hit.point.y + preferredHeight;
                return new Vector3(position.x, desiredHeight, position.z);
            }
            // No terrain hit → keep original height
            return position;
        }

        // ============================================================
        // SECTION: Collision & No-Fly Zone Detection
        // Purpose: Validate path segments against obstacles and restricted areas
        // ============================================================

        /// <summary>
        /// Checks if a path segment is blocked by obstacles (trees, terrain).
        /// Uses box cast with obstacleBuffer margin for safe passage.
        /// </summary>
        /// <param name="start">Segment start position</param>
        /// <param name="end">Segment end position</param>
        /// <returns>True if segment is blocked</returns>
        bool IsPathSegmentBlocked(Vector3 start, Vector3 end)
        {
            Vector3 direction = end - start;
            float distance = direction.magnitude;

            // Box cast accounts for drone volume, not just a line
            Vector3 halfExtents = Vector3.one * obstacleBuffer;
            return Physics.BoxCast(start, halfExtents, direction.normalized,
                out RaycastHit hit, Quaternion.identity, distance, treeLayer);
        }

        /// <summary>
        /// Checks if a position is inside a no-fly zone collider.
        /// WHY: Military operations must respect restricted airspace boundaries.
        /// </summary>
        /// <param name="position">World position to check</param>
        /// <returns>True if position is within a no-fly zone</returns>
        bool IsPositionInNoFlyZone(Vector3 position)
        {
            if (noFlyZoneLayer == 0) return false; // No no-fly zones defined

            // Overlap sphere with buffer to catch edge cases
            return Physics.CheckSphere(position, obstacleBuffer, noFlyZoneLayer);
        }

        /// <summary>
        /// Checks if a path segment intersects with any no-fly zone.
        /// More comprehensive than point check - validates entire traversal.
        /// </summary>
        /// <param name="start">Segment start position</param>
        /// <param name="end">Segment end position</param>
        /// <returns>True if segment passes through no-fly zone</returns>
        bool IsPathSegmentInNoFlyZone(Vector3 start, Vector3 end)
        {
            if (noFlyZoneLayer == 0) return false; // No no-fly zones defined

            Vector3 direction = end - start;
            float distance = direction.magnitude;

            // Check endpoints first (cheaper than full cast)
            if (IsPositionInNoFlyZone(start) || IsPositionInNoFlyZone(end))
                return true;

            // Check full segment for no-fly zone intersection
            Vector3 halfExtents = Vector3.one * obstacleBuffer;
            return Physics.BoxCast(start, halfExtents, direction.normalized,
                out RaycastHit hit, Quaternion.identity, distance, noFlyZoneLayer);
        }

        /// <summary>
        /// Finds the nearest safe position outside no-fly zones using spiral search.
        ///
        /// Search Pattern:
        /// 1. Try backing away from no-fly zone toward current position
        /// 2. At each distance, try 12 angles (every 30°)
        /// 3. Return first valid position found
        ///
        /// WHY: When target is inside restricted area, drone needs closest
        /// reachable position to complete mission objectives.
        /// </summary>
        /// <param name="targetPos">Desired position (inside no-fly zone)</param>
        /// <param name="currentPos">Current drone position (safe fallback)</param>
        /// <param name="attempts">Number of distance increments to try</param>
        /// <returns>Nearest safe position, or currentPos if none found</returns>
        Vector3 FindNearestSafePosition(Vector3 targetPos, Vector3 currentPos, int attempts)
        {
            if (!IsPositionInNoFlyZone(targetPos))
                return targetPos;

            // Primary direction: away from no-fly zone toward drone
            Vector3 awayDir = (currentPos - targetPos).normalized;

            for (int i = 1; i <= attempts; i++)
            {
                // Incrementally expand search radius
                float distance = i * obstacleBuffer * 2;
                Vector3 testPos = targetPos + awayDir * distance;

                if (!IsPositionInNoFlyZone(testPos))
                    return testPos;

                // Try 12 evenly-spaced angles at this distance
                for (int angle = 30; angle < 360; angle += 30)
                {
                    Vector3 rotatedDir = Quaternion.Euler(0, angle, 0) * awayDir;
                    testPos = targetPos + rotatedDir * distance;

                    if (!IsPositionInNoFlyZone(testPos))
                        return testPos;
                }
            }

            // Exhausted all attempts → fall back to current safe position
            Debug.LogWarning("Could not find safe position outside no-fly zone!");
            return currentPos;
        }

        // ============================================================
        // SECTION: Path Smoothing (Laplacian Filter)
        // Purpose: Post-process path to reduce jaggedness
        // ============================================================

        /// <summary>
        /// Applies Laplacian smoothing to reduce path jaggedness.
        ///
        /// Laplacian Smoothing Algorithm:
        ///   FOR each iteration:
        ///     FOR each interior node (skip start/end):
        ///       newPos = current + (prev + next - 2*current) × factor
        ///       IF newPos is valid (not blocked, not in no-fly zone):
        ///         node = newPos
        ///
        /// Safety Post-Processing:
        ///   After all iterations, validate each segment.
        ///   If smoothing created invalid segments, revert to original positions.
        ///
        /// WHY: Raw greedy paths can be jagged with sharp turns.
        /// Smoothing creates more natural, fuel-efficient flight paths
        /// while maintaining obstacle clearance.
        /// </summary>
        private void SmoothForestPath()
        {
            if (pathNodes.Count <= 2 || smoothingIterations <= 0)
                return;

            // Preserve original for safety rollback
            List<Vector3> originalPath = new List<Vector3>(pathNodes);

            for (int iteration = 0; iteration < smoothingIterations; iteration++)
            {
                // Skip first and last points to preserve exact start/end positions
                for (int i = 1; i < pathNodes.Count - 1; i++)
                {
                    Vector3 prev = pathNodes[i - 1];
                    Vector3 current = pathNodes[i];
                    Vector3 next = pathNodes[i + 1];

                    // Laplacian formula: move toward neighbor average
                    Vector3 smoothed = current + (prev + next - 2 * current) * smoothingFactor;

                    // Only apply if smoothed position is safe
                    if (!IsPositionInNoFlyZone(smoothed) && !IsPathSegmentBlocked(prev, smoothed) &&
                        !IsPathSegmentBlocked(smoothed, next))
                    {
                        pathNodes[i] = smoothed;
                    }
                }
            }

            // SAFETY: Final validation pass - revert invalid segments
            for (int i = 0; i < pathNodes.Count - 1; i++)
            {
                // Check for obstacle collision
                if (IsPathSegmentBlocked(pathNodes[i], pathNodes[i + 1]))
                {
                    // Smoothing created collision → revert to original
                    pathNodes[i] = originalPath[i];
                    pathNodes[i + 1] = originalPath[i + 1];
                }

                // Check for no-fly zone violation in strict mode
                if (strictNoFlyZoneAvoidance && IsPathSegmentInNoFlyZone(pathNodes[i], pathNodes[i + 1]))
                {
                    pathNodes[i] = originalPath[i];
                    pathNodes[i + 1] = originalPath[i + 1];
                }
            }
        }

        // ============================================================
        // SECTION: AI Integration
        // Purpose: Interface with DroneAIController for waypoint following
        // ============================================================

        /// <summary>
        /// Updates the drone AI controller with the next waypoint target.
        ///
        /// Implementation Note:
        /// Creates a temporary GameObject as target Transform because
        /// DroneAIController.SetTarget() requires a Transform reference.
        /// The temporary object is destroyed after 0.5s (enough time for AI to read position).
        /// </summary>
        private void UpdateDroneTarget()
        {
            if (droneAI == null || currentNodeIndex >= pathNodes.Count)
                return;

            // Create temporary target GameObject at waypoint position
            // WHY: DroneAIController needs Transform, not Vector3
            GameObject targetObject = new GameObject("PathNode_Target");
            Transform targetTransform = targetObject.transform;
            targetTransform.position = pathNodes[currentNodeIndex];

            // Set as navigation target for AI controller
            droneAI.SetTarget(targetTransform);

            // Destroy temp object after AI has registered position
            Destroy(targetObject, 0.5f);

            if (visualizePath)
            {
                Debug.Log($"Drone targeting path node {currentNodeIndex} at {pathNodes[currentNodeIndex]}");
            }
        }

        // ============================================================
        // SECTION: Debug Visualization
        // Purpose: Runtime path visualization in Scene view
        // ============================================================

        /// <summary>
        /// Draws path visualization in Unity Scene view.
        ///
        /// Color Coding:
        /// - Blue sphere: Start node (origin)
        /// - Yellow sphere: End node (destination)
        /// - Red sphere: Current target node (active waypoint)
        /// - Green sphere: Other path nodes
        /// - Cyan lines: Path segment connections
        /// </summary>
        private void OnDrawGizmos()
        {
            if (!visualizePath || pathNodes == null || pathNodes.Count < 2)
                return;

            Gizmos.color = Color.green;

            for (int i = 0; i < pathNodes.Count; i++)
            {
                // Color-code nodes by role
                if (i == currentNodeIndex && Application.isPlaying)
                    Gizmos.color = Color.red;     // Current target
                else if (i == 0)
                    Gizmos.color = Color.blue;    // Start
                else if (i == pathNodes.Count - 1)
                    Gizmos.color = Color.yellow;  // End
                else
                    Gizmos.color = Color.green;   // Intermediate

                // Draw node sphere
                Gizmos.DrawSphere(pathNodes[i], 0.5f);

                // Draw connection to next node
                if (i < pathNodes.Count - 1)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawLine(pathNodes[i], pathNodes[i + 1]);
                }
            }

            // Placeholder for no-fly zone visualization
            if (noFlyZoneLayer != 0 && Application.isPlaying)
            {
                Gizmos.color = new Color(1, 0, 0, 0.2f);
                // Future: Render no-fly zone boundaries
            }
        }
    }
}