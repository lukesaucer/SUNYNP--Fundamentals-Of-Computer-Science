using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

namespace DroneController
{
    // ============================================================
    // ANT COLONY OPTIMIZATION (ACO) PATHFINDING SYSTEM
    // ============================================================
    //
    // This file implements ACO-based pathfinding for individual drones.
    // ACO is a nature-inspired algorithm based on how ants find optimal
    // paths using pheromone trails.
    //
    // Key Concepts:
    //
    // 1. PHEROMONE GRID: 2D grid where each cell stores "scent" strength
    //    - Drones deposit pheromones as they move
    //    - Strong pheromones attract other drones
    //    - Pheromones decay over time (evaporation)
    //
    // 2. PATH PROBABILITY: Next move chosen probabilistically:
    //    P(next) = (pheromone^α × (1/distance)^β) / Σ(all options)
    //    - α = pheromoneInfluence (default 2.0)
    //    - β = distanceInfluence (default 1.0)
    //
    // 3. EXPLORATION VS EXPLOITATION:
    //    - explorationFactor controls random exploration (default 0.1)
    //    - Higher = more random paths, better global search
    //    - Lower = follow existing trails, faster convergence
    //
    // Algorithm Pseudocode:
    //
    //   FOR each path step:
    //     1. Calculate direct path position (linear interpolation)
    //     2. Sample pheromones in neighborhood
    //     3. Weight direction toward strongest pheromones
    //     4. Add random offset for exploration
    //     5. Combine: position = direct × w1 + pheromone × w2 + random
    //
    //   ON movement (Update):
    //     1. Track grid cell changes
    //     2. Deposit pheromone at new cells
    //     3. Decay all local pheromones
    //
    // See Also: ARCHITECTURE.md for full algorithm documentation
    // ============================================================

    /// <summary>
    /// Implements Ant Colony Optimization (ACO) for drone swarm pathfinding.
    /// Each drone in the swarm has its own ACOSystem for local pheromone management.
    ///
    /// This component handles:
    /// - Generating pheromone-influenced paths to targets
    /// - Depositing pheromones as the drone moves
    /// - Decaying local pheromone values over time
    /// - Sampling pheromone gradients for navigation
    ///
    /// Dependencies:
    /// - DroneIdentifier: Links to swarm manager
    /// - DroneMissionSystem: State checking for active navigation
    /// - DroneSwarmManager: Global pheromone grid (optional)
    ///
    /// Usage: Added at runtime by DroneSwarmManager when useACO=true.
    /// </summary>
    public class DroneACOSystem : MonoBehaviour
    {
        // ============================================================
        // SECTION: ACO Algorithm Parameters
        // Purpose: Tune pathfinding behavior
        // ============================================================

        [Header("ACO Settings")]
        /// <summary>
        /// Alpha (α) in ACO formula. Weight of pheromone strength in path selection.
        /// Higher = prefer paths with strong pheromone trails.
        /// Range: 0.5-5.0. Default: 2.0.
        /// </summary>
        public float pheromoneInfluence = 2.0f;

        /// <summary>
        /// Beta (β) in ACO formula. Weight of distance in path selection.
        /// Higher = prefer shorter paths regardless of pheromones.
        /// Range: 0.5-3.0. Default: 1.0.
        /// </summary>
        public float distanceInfluence = 1.0f;

        /// <summary>
        /// Controls random exploration during path generation.
        /// Higher = more random deviation, better global search.
        /// Lower = more direct paths, faster but may miss better routes.
        /// Range: 0.0-0.5. Default: 0.1.
        /// </summary>
        public float explorationFactor = 0.1f;

        /// <summary>
        /// Rate at which pheromones evaporate per frame.
        /// Prevents old trails from dominating forever.
        /// Formula: pheromone *= (1 - decayRate)
        /// Range: 0.01-0.2. Default: 0.05 (5% per frame).
        /// </summary>
        public float pheromoneDecayRate = 0.05f;

        /// <summary>
        /// Amount of pheromone deposited when entering a new cell.
        /// Higher = stronger trails, faster convergence.
        /// Range: 0.5-5.0. Default: 1.0.
        /// </summary>
        public float depositAmount = 1.0f;

        // ============================================================
        // SECTION: Path Generation Settings
        // ============================================================

        [Header("Path Generation")]
        /// <summary>Distance (meters) between waypoints in generated paths.</summary>
        public float nodeDistance = 10f;
        /// <summary>Number of sample points when evaluating pheromone gradients.</summary>
        public int pathSampleCount = 10;
        /// <summary>When true, draws debug visualization of generated paths.</summary>
        public bool showDebugPath = true;

        // ============================================================
        // SECTION: Component References
        // ============================================================

        /// <summary>Reference to global swarm manager for shared pheromone grid.</summary>
        private DroneSwarmManager swarmManager;
        /// <summary>Drone identifier for swarm membership.</summary>
        private DroneIdentifier identifier;
        /// <summary>Mission system for state checking.</summary>
        private DroneMissionSystem missionSystem;

        // ============================================================
        // SECTION: Local ACO State
        // ============================================================

        /// <summary>Current navigation target position.</summary>
        private Vector3 currentTarget;
        /// <summary>Currently generated path waypoints.</summary>
        private List<Vector3> currentPath = new List<Vector3>();
        /// <summary>Local pheromone values for cells this drone has visited.</summary>
        private Dictionary<Vector2Int, float> localPheromoneMap = new Dictionary<Vector2Int, float>();
        /// <summary>Grid cell drone was in last frame (for change detection).</summary>
        private Vector2Int lastGridCell;
        /// <summary>Size of grid cells in world units (meters).</summary>
        private float cellSize = 10f;
        
        // ============================================================
        // SECTION: Unity Lifecycle Methods
        // ============================================================

        /// <summary>
        /// Unity Start callback. Initializes ACO system references.
        /// </summary>
        void Start()
        {
            // COMPONENT CACHING: Get sibling components
            identifier = GetComponent<DroneIdentifier>();
            missionSystem = GetComponent<DroneMissionSystem>();

            // SWARM MANAGER: Link to global pheromone grid
            if (identifier != null)
            {
                swarmManager = identifier.swarmManager;
            }
            else
            {
                // FALLBACK: Search scene for swarm manager
                swarmManager = FindSwarmManager();
            }

            // GRID TRACKING: Initialize to current cell
            lastGridCell = WorldToGrid(transform.position);
        }

        /// <summary>
        /// Unity Update callback. Manages pheromone deposits and decay.
        ///
        /// Only active during navigation states (Patrolling, Searching, Pursuing).
        /// Each frame:
        /// 1. Check if drone moved to new grid cell
        /// 2. If moved: deposit pheromone at new location
        /// 3. Decay all local pheromones
        /// </summary>
        void Update()
        {
            // GATE: Only process during active navigation states
            // WHY: Don't deposit pheromones when idle, attacking, or returning
            if (missionSystem == null ||
                (missionSystem.currentState != DroneMissionState.Patrolling &&
                 missionSystem.currentState != DroneMissionState.Searching &&
                 missionSystem.currentState != DroneMissionState.Pursuing))
            {
                return;
            }

            // CELL CHANGE DETECTION: Check if drone crossed cell boundary
            Vector2Int currentCell = WorldToGrid(transform.position);
            if (currentCell != lastGridCell)
            {
                // DEPOSIT: Leave pheromone trail as drone moves
                // WHY: Other drones can follow successful paths
                DepositLocalPheromone(currentCell);
                lastGridCell = currentCell;
            }

            // DECAY: Evaporate old pheromones each frame
            // WHY: Prevents stale trails from dominating
            DecayLocalPheromones();
        }
        
        /// <summary>
        /// Generates a path to the target using ACO principles with improved pheromone following.
        /// </summary>
        public List<Vector3> GenerateACOPath(Vector3 start, Vector3 target)
        {
            List<Vector3> path = new List<Vector3>();
            currentTarget = target;
            
            // Simple case - direct path
            if (Vector3.Distance(start, target) < nodeDistance)
            {
                path.Add(start);
                path.Add(target);
                return path;
            }
            
            // Start with the beginning point
            path.Add(start);
            
            // Generate intermediate points using ACO influence
            Vector3 currentPoint = start;
            float totalDistance = Vector3.Distance(start, target);
            int steps = Mathf.Max(5, Mathf.CeilToInt(totalDistance / nodeDistance));
            
            // Check if we need to make a more detailed path with more points
            bool detailedPath = false;
            Vector2Int targetCell = WorldToGrid(target);
            
            // If we have a swarm manager, check for strong pheromones that might indicate tank presence
            if (swarmManager != null)
            {
                // Since we can't directly check pheromone grid values, we'll use an indirect approach
                Dictionary<Vector2Int, float> localPheromones = SampleLocalPheromones(target, 30f);
                if (localPheromones.Count > 0)
                {
                    float maxStrength = 0f;
                    foreach (var pheromone in localPheromones)
                    {
                        if (pheromone.Value > maxStrength)
                            maxStrength = pheromone.Value;
                    }
                    
                    if (maxStrength > 1.0f)
                    {
                        // Strong pheromones detected - create a more detailed path
                        steps = Mathf.Min(15, steps * 2); // Double the steps but cap at 15
                        detailedPath = true;
                        Debug.Log($"Strong pheromones detected - creating detailed path with {steps} points");
                        
                        // Increase pheromone influence for better trail following
                        pheromoneInfluence *= 1.5f;
                    }
                }
            }
            
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                
                // Base position - weighted combination of direct path and pheromone influence
                Vector3 directPoint = Vector3.Lerp(start, target, t);
                
                // Get pheromone influence (stronger if following a trail to the tank)
                Vector3 pheromoneInfluenceVector = GetPheromoneInfluence(currentPoint, directPoint, target, detailedPath);
                
                // Add some controlled randomness for exploration (less when following strong trails)
                float explorationScale = detailedPath ? explorationFactor * 0.3f : explorationFactor;
                Vector3 randomOffset = Random.insideUnitSphere * nodeDistance * explorationScale;
                randomOffset.y = 0; // Keep height consistent
                
                // Combine direct path with pheromone influence and exploration
                // When following trails, put more weight on pheromones
                float pheromoneWeight = detailedPath ? 0.7f : 0.4f;
                float directWeight = 1f - pheromoneWeight;
                
                Vector3 nextPoint = (directPoint * directWeight) + 
                                   (pheromoneInfluenceVector * pheromoneWeight) + 
                                   randomOffset;
                
                // Ensure height is appropriate
                if (Physics.Raycast(new Vector3(nextPoint.x, 1000, nextPoint.z), Vector3.down, out RaycastHit hit, 2000f))
                {
                    nextPoint.y = hit.point.y + 10f; // 10m above terrain
                }
                
                path.Add(nextPoint);
                currentPoint = nextPoint;
            }
            
            // Ensure the target is the last point
            if (path.Count > 0 && Vector3.Distance(path[path.Count - 1], target) > 1f)
            {
                path.Add(target);
            }
            
            // Store current path
            currentPath = path;
            
            // Reset pheromone influence if it was modified
            if (detailedPath)
            {
                pheromoneInfluence /= 1.5f;
            }
            
            return path;
        }
        
        /// <summary>
        /// Gets enhanced pheromone-based influence for path generation.
        /// </summary>
        private Vector3 GetPheromoneInfluence(Vector3 current, Vector3 directNext, Vector3 target, bool followingTrail = false)
        {
            // First, check for direct path to target if it's not too far
            if (Vector3.Distance(current, target) < nodeDistance * 2)
            {
                return target - directNext; // Pull directly toward target when close
            }
            
            Vector3 influence = Vector3.zero;
            float maxInfluence = 0.3f * nodeDistance; // Cap the maximum influence
            
            // Sample a larger area when following a trail
            float sampleRadius = followingTrail ? nodeDistance * 1.5f : nodeDistance;
            
            // Sample points around the direct path
            List<Vector3> samples = GenerateSamplePoints(current, directNext, target, followingTrail);
            
            float bestScore = 0;
            Vector3 bestPoint = directNext;
            
            // Enhanced sampling that prioritizes points with pheromones
            Dictionary<Vector3, float> pointScores = new Dictionary<Vector3, float>();
            float totalPheromones = 0f;
            
            foreach (Vector3 samplePoint in samples)
            {
                // Check pheromone level at this point
                Vector2Int cell = WorldToGrid(samplePoint);
                float pheromoneLevel = GetPheromoneLevel(cell);
                
                if (pheromoneLevel > 0)
                {
                    // Track total pheromones for normalization
                    totalPheromones += pheromoneLevel;
                }
                
                // Calculate score based on pheromone and distance
                float distanceToTarget = Vector3.Distance(samplePoint, target);
                float pathDeviation = Vector3.Distance(samplePoint, directNext);
                
                // Enhanced scoring function that gives more weight to pheromones when following a trail
                float pWeight = followingTrail ? pheromoneInfluence * 1.5f : pheromoneInfluence;
                float dWeight = followingTrail ? distanceInfluence * 0.7f : distanceInfluence;
                
                float score = Mathf.Pow(pheromoneLevel + 0.1f, pWeight) / 
                             Mathf.Pow(distanceToTarget + pathDeviation + 0.1f, dWeight);
                
                // Store score
                pointScores[samplePoint] = score;
                
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPoint = samplePoint;
                }
            }
            
            // If we have significant pheromones, use weighted random selection
            // This helps prevent getting stuck in local optima
            if (totalPheromones > 0.5f && pointScores.Count > 1)
            {
                // Normalized scores for weighted random selection
                Dictionary<Vector3, float> normalizedScores = new Dictionary<Vector3, float>();
                float totalScore = 0f;
                
                foreach (var entry in pointScores)
                {
                    totalScore += entry.Value;
                }
                
                if (totalScore > 0)
                {
                    foreach (var entry in pointScores)
                    {
                        normalizedScores[entry.Key] = entry.Value / totalScore;
                    }
                    
                    // Weighted random selection
                    float randomValue = Random.value;
                    float cumulativeProb = 0f;
                    
                    foreach (var entry in normalizedScores)
                    {
                        cumulativeProb += entry.Value;
                        if (randomValue <= cumulativeProb)
                        {
                            bestPoint = entry.Key;
                            break;
                        }
                    }
                }
            }
            
            // Calculate influence vector from direct path to best point
            influence = bestPoint - directNext;
            
            // Cap the influence magnitude
            if (influence.magnitude > maxInfluence)
            {
                influence = influence.normalized * maxInfluence;
            }
            
            return influence;
        }
        
        /// <summary>
        /// Generates enhanced sample points around the direct path for ACO evaluation.
        /// </summary>
        private List<Vector3> GenerateSamplePoints(Vector3 current, Vector3 direct, Vector3 target, bool followingTrail = false)
        {
            List<Vector3> samples = new List<Vector3>();
            
            // Add the direct path point
            samples.Add(direct);
            
            // When following a strong trail, sample more points
            int pointCount = followingTrail ? pathSampleCount * 2 : pathSampleCount;
            float radius = followingTrail ? nodeDistance * 1.0f : nodeDistance * 0.7f;
            
            // Add points in multiple concentric circles for better sampling
            for (int r = 1; r <= 2; r++)
            {
                float circleRadius = radius * (r / 2.0f);
                int circlePoints = pointCount / (r == 1 ? 1 : 2); // More points in inner circle
                
                for (int i = 0; i < circlePoints; i++)
                {
                    float angle = i * (360f / circlePoints);
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * circleRadius;
                    
                    // Add sample with offset
                    Vector3 sample = direct + offset;
                    samples.Add(sample);
                }
            }
            
            // Also add a few points biased toward the target
            Vector3 toTarget = (target - direct).normalized;
            samples.Add(direct + toTarget * radius * 0.8f);
            samples.Add(direct + toTarget * radius * 0.4f);
            
            // When following a trail, add more points along previous pheromone direction
            if (followingTrail)
            {
                // Try to detect the trail direction by sampling nearby cells
                Vector3 trailDirection = GetLocalPheromoneGradient(direct);
                
                if (trailDirection.magnitude > 0.1f)
                {
                    // Add points along the detected trail direction
                    for (int i = 1; i <= 3; i++)
                    {
                        float distance = radius * (i / 3.0f);
                        samples.Add(direct + trailDirection * distance);
                    }
                }
            }
            
            return samples;
        }
        
        /// <summary>
        /// Attempts to detect the direction of increasing pheromone strength.
        /// </summary>
        private Vector3 GetLocalPheromoneGradient(Vector3 position)
        {
            Vector2Int cell = WorldToGrid(position);
            Dictionary<Vector2Int, float> localPheromones = new Dictionary<Vector2Int, float>();
            
            // Sample 5x5 area
            for (int x = -2; x <= 2; x++)
            {
                for (int z = -2; z <= 2; z++)
                {
                    Vector2Int sampleCell = new Vector2Int(cell.x + x, cell.y + z);
                    float level = GetPheromoneLevel(sampleCell);
                    
                    if (level > 0.01f)
                    {
                        localPheromones[sampleCell] = level;
                    }
                }
            }
            
            if (localPheromones.Count < 2)
                return Vector3.zero;
            
            // Find cell with max pheromone
            Vector2Int maxCell = cell;
            float maxLevel = 0f;
            
            foreach (var entry in localPheromones)
            {
                if (entry.Value > maxLevel)
                {
                    maxLevel = entry.Value;
                    maxCell = entry.Key;
                }
            }
            
            if (maxCell == cell)
                return Vector3.zero;
            
            // Direction from current to max pheromone
            Vector3 worldMax = GridToWorld(maxCell);
            Vector3 direction = (worldMax - position).normalized;
            
            return direction;
        }
        
        /// <summary>
        /// Gets pheromone level for a grid cell, combining local and global pheromones.
        /// </summary>
        private float GetPheromoneLevel(Vector2Int cell)
        {
            float level = 0f;
            
            // Check local pheromone map
            if (localPheromoneMap.ContainsKey(cell))
            {
                level += localPheromoneMap[cell];
            }
            
            // Try to get reference to swarm manager's global pheromones
            if (swarmManager != null && swarmManager.useACO)
            {
                // Since we can't directly access the swarm manager's pheromone grid,
                // we can use the SampleLocalPheromones method as a workaround
                Dictionary<Vector2Int, float> nearbyPheromones = SampleLocalPheromones(GridToWorld(cell), 5f);
                
                foreach (var pheromone in nearbyPheromones)
                {
                    if (pheromone.Key == cell)
                    {
                        level += pheromone.Value;
                        break;
                    }
                }
            }
            
            return level;
        }
        
        /// <summary>
        /// Deposits pheromone in the local map at the specified grid cell.
        /// </summary>
        private void DepositLocalPheromone(Vector2Int cell)
        {
            float amount = depositAmount;
            
            // Increase amount if close to target or in attack mode
            if (missionSystem != null)
            {
                if (missionSystem.currentState == DroneMissionState.Attacking)
                {
                    amount *= 5f;
                }
                else if (missionSystem.currentState == DroneMissionState.Pursuing)
                {
                    amount *= 2f;
                }
            }
            
            // Create a gradient of pheromones
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    Vector2Int neighborCell = new Vector2Int(cell.x + x, cell.y + z);
                    float distance = Mathf.Sqrt(x*x + z*z);
                    float neighborAmount = amount * Mathf.Max(0, 1f - distance/1.5f);
                    
                    if (localPheromoneMap.ContainsKey(neighborCell))
                    {
                        localPheromoneMap[neighborCell] += neighborAmount;
                    }
                    else
                    {
                        localPheromoneMap[neighborCell] = neighborAmount;
                    }
                }
            }
            
            // Also deposit to swarm manager's global pheromone map
            if (swarmManager != null)
            {
                Vector3 worldPos = GridToWorld(cell);
                swarmManager.DepositPheromone(worldPos, amount);
            }
        }
        
        /// <summary>
        /// Decays all pheromones in the local map.
        /// </summary>
        private void DecayLocalPheromones()
        {
            List<Vector2Int> cells = new List<Vector2Int>(localPheromoneMap.Keys);
            
            foreach (Vector2Int cell in cells)
            {
                localPheromoneMap[cell] -= pheromoneDecayRate * Time.deltaTime;
                
                // Remove if too weak
                if (localPheromoneMap[cell] <= 0.01f)
                {
                    localPheromoneMap.Remove(cell);
                }
            }
        }
        
        /// <summary>
        /// Finds the swarm manager in the scene.
        /// </summary>
        private DroneSwarmManager FindSwarmManager()
        {
            // First try through the identifier
            DroneIdentifier identifier = GetComponent<DroneIdentifier>();
            if (identifier != null && identifier.swarmManager != null)
            {
                return identifier.swarmManager;
            }
            
            // Fallback to finding in scene
            return FindObjectOfType<DroneSwarmManager>();
        }
        
        /// <summary>
        /// Samples pheromones in an area around a position. Used as a workaround for 
        /// accessing the swarm manager's pheromone grid.
        /// </summary>
        private Dictionary<Vector2Int, float> SampleLocalPheromones(Vector3 position, float radius)
        {
            Dictionary<Vector2Int, float> pheromones = new Dictionary<Vector2Int, float>();
            
            // Get all DroneACOSystem components in radius
            DroneACOSystem[] acoSystems = FindObjectsOfType<DroneACOSystem>();
            foreach (DroneACOSystem aco in acoSystems)
            {
                if (aco == this) continue; // Skip self
                
                float distance = Vector3.Distance(position, aco.transform.position);
                if (distance <= radius)
                {
                    // This drone is nearby, check if it has deposited pheromones
                    Vector2Int cell = WorldToGrid(aco.transform.position);
                    
                    // Simple estimation based on distance - closer drones likely deposited stronger pheromones
                    float strength = 1.0f - (distance / radius);
                    
                    if (pheromones.ContainsKey(cell))
                    {
                        pheromones[cell] = Mathf.Max(pheromones[cell], strength);
                    }
                    else
                    {
                        pheromones[cell] = strength;
                    }
                    
                    // Also check neighboring cells
                    for (int x = -1; x <= 1; x++)
                    {
                        for (int z = -1; z <= 1; z++)
                        {
                            if (x == 0 && z == 0) continue; // Skip center cell
                            
                            Vector2Int neighborCell = new Vector2Int(cell.x + x, cell.y + z);
                            float neighborStrength = strength * 0.5f; // Half strength for neighbors
                            
                            if (pheromones.ContainsKey(neighborCell))
                            {
                                pheromones[neighborCell] = Mathf.Max(pheromones[neighborCell], neighborStrength);
                            }
                            else
                            {
                                pheromones[neighborCell] = neighborStrength;
                            }
                        }
                    }
                }
            }
            
            // Try to get more data from the swarm manager
            DroneSwarmManager swarmManager = FindSwarmManager();
            if (swarmManager != null && swarmManager.useACO)
            {
                // Check for tank detection - if found, create strong bias toward tank
                if (swarmManager.targetToHunt != null)
                {
                    float distanceToTarget = Vector3.Distance(position, swarmManager.targetToHunt.position);
                    if (distanceToTarget < radius * 1.5f) // If tank is nearby
                    {
                        Vector2Int targetCell = WorldToGrid(swarmManager.targetToHunt.position);
                        pheromones[targetCell] = 5.0f; // Very strong pheromone
                        
                        // Create gradient toward target
                        int gradientRadius = 3;
                        for (int x = -gradientRadius; x <= gradientRadius; x++)
                        {
                            for (int z = -gradientRadius; z <= gradientRadius; z++)
                            {
                                if (x == 0 && z == 0) continue;
                                
                                float gradientDistance = Mathf.Sqrt(x*x + z*z);
                                if (gradientDistance <= gradientRadius)
                                {
                                    Vector2Int gradientCell = new Vector2Int(targetCell.x + x, targetCell.y + z);
                                    float gradientStrength = 5.0f * (1.0f - (gradientDistance / gradientRadius));
                                    
                                    if (pheromones.ContainsKey(gradientCell))
                                    {
                                        pheromones[gradientCell] = Mathf.Max(pheromones[gradientCell], gradientStrength);
                                    }
                                    else
                                    {
                                        pheromones[gradientCell] = gradientStrength;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            
            return pheromones;
        }
        
        /// <summary>
        /// Converts world position to grid cell.
        /// </summary>
        private Vector2Int WorldToGrid(Vector3 worldPos)
        {
            int x = Mathf.FloorToInt(worldPos.x / cellSize);
            int z = Mathf.FloorToInt(worldPos.z / cellSize);
            return new Vector2Int(x, z);
        }
        
        /// <summary>
        /// Converts grid cell to world position.
        /// </summary>
        private Vector3 GridToWorld(Vector2Int cell)
        {
            float x = cell.x * cellSize + cellSize/2;
            float z = cell.y * cellSize + cellSize/2;
            return new Vector3(x, 0, z);
        }
        
        void OnDrawGizmos()
        {
            if (!showDebugPath || !Application.isPlaying)
                return;
                
            // Draw current path
            if (currentPath.Count > 1)
            {
                Gizmos.color = Color.yellow;
                
                for (int i = 0; i < currentPath.Count - 1; i++)
                {
                    Gizmos.DrawLine(currentPath[i], currentPath[i + 1]);
                    Gizmos.DrawSphere(currentPath[i], 0.5f);
                }
                
                Gizmos.DrawSphere(currentPath[currentPath.Count - 1], 0.5f);
            }
            
            // Draw local pheromone map
            foreach (var pheromone in localPheromoneMap)
            {
                Vector3 pos = GridToWorld(pheromone.Key);
                
                // Adjust color based on pheromone strength
                float alpha = Mathf.Clamp01(pheromone.Value * 0.5f);
                Gizmos.color = new Color(0, 1, 1, alpha);
                
                // Draw pheromone marker
                Gizmos.DrawCube(new Vector3(pos.x, transform.position.y - 4f, pos.z), 
                                new Vector3(cellSize * 0.8f, 0.1f, cellSize * 0.8f));
            }
        }
    }
}