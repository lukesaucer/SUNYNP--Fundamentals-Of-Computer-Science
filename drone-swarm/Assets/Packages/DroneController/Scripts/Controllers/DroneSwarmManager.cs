using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Central coordinator for the entire drone swarm system.
    ///
    /// This component manages all aspects of the drone swarm including:
    /// - Spawning and lifecycle management of individual drones
    /// - Flocking behavior (Reynolds' Boids algorithm: separation, alignment, cohesion)
    /// - Global pheromone grid for Ant Colony Optimization (ACO) pathfinding
    /// - Search pattern generation (spiral and targeted cone patterns)
    /// - Attack wave coordination with formation spacing
    /// - State machine for swarm-level behavior (Forming, Flocking, Searching, Attacking, Returning)
    ///
    /// Usage:
    /// 1. Attach to an empty GameObject in the scene
    /// 2. Assign a drone prefab with required components (DroneMovement, DroneAIController, etc.)
    /// 3. Set baseLocation for spawning and return point
    /// 4. Optionally set targetToHunt for the Leopard tank
    /// 5. Configure swarm size and behavior parameters in Inspector
    ///
    /// Key Algorithms:
    /// - Flocking: See ARCHITECTURE.md for Reynolds' Boids implementation details
    /// - ACO: Pheromone grid with deposit/decay mechanics for collective pathfinding
    /// - Attack Waves: Coordinated assault with formation spacing and wave delays
    ///
    /// Dependencies:
    /// - DroneMovement (attached to each spawned drone)
    /// - DroneAIController (attached to each spawned drone)
    /// - DroneMissionSystem (attached to each spawned drone)
    /// - DroneTargetTracker (attached to each spawned drone)
    ///
    /// See Also: ARCHITECTURE.md for detailed algorithm documentation
    /// </summary>
    public class DroneSwarmManager : MonoBehaviour
    {
        // ============================================================
        // SECTION: Spawning Configuration
        // Purpose: Controls how and where drones are instantiated
        // ============================================================

        [Header("Swarm Settings")]
        /// <summary>Prefab containing all drone components (DroneMovement, DroneAIController, etc.)</summary>
        public GameObject dronePrefab;
        /// <summary>Total number of drones to spawn in the swarm. Higher values impact performance.</summary>
        public int swarmSize = 10;
        /// <summary>Radius of the circular spawn formation around baseLocation (meters).</summary>
        public float spawnRadius = 10f;
        /// <summary>Height above terrain at which drones spawn (meters).</summary>
        public float spawnHeight = 5f;

        // ============================================================
        // SECTION: Flocking Behavior (Reynolds' Boids Algorithm)
        // Purpose: Controls collective swarm movement patterns
        // Algorithm: Three rules - Separation, Alignment, Cohesion
        // Reference: Craig Reynolds' 1987 paper "Flocks, Herds, and Schools"
        // ============================================================

        [Header("Swarm Behavior")]
        /// <summary>Master toggle for flocking behavior during Forming/Flocking states.</summary>
        public bool enableFlocking = true;
        /// <summary>
        /// Weight for separation force (steer away from crowded neighbors).
        /// Higher values = drones spread further apart.
        /// </summary>
        public float separationWeight = 0.7f;
        /// <summary>
        /// Weight for alignment force (match velocity with neighbors).
        /// Higher values = drones move in more uniform direction.
        /// </summary>
        public float alignmentWeight = 0.5f;
        /// <summary>
        /// Weight for cohesion force (steer toward center of neighbors).
        /// Higher values = tighter group formation.
        /// </summary>
        public float cohesionWeight = 1.2f;
        /// <summary>Weight for steering toward the flock center point.</summary>
        public float targetWeight = 1.0f;
        /// <summary>Minimum comfortable distance between drones (meters). Triggers separation force.</summary>
        public float separationDistance = 4.0f;
        /// <summary>Maximum distance to consider another drone as a "neighbor" (meters).</summary>
        public float neighborRadius = 10.0f;
        
        // ============================================================
        // SECTION: Search Strategy Configuration
        // Purpose: Controls how drones search for targets
        // Patterns: Spiral (even coverage) or Targeted (cone toward target)
        // ============================================================

        [Header("Search Strategy")]
        /// <summary>When true, drones divide search area and coordinate coverage.</summary>
        public bool useCoordinatedSearch = true;
        /// <summary>Maximum radius from base to search (meters).</summary>
        public float searchAreaRadius = 150f;
        /// <summary>Distance between generated search waypoints (meters).</summary>
        public float searchPointSpacing = 20f;

        [Header("Targeted Search Parameters")]
        /// <summary>When true, generates search pattern in cone toward targetToHunt.</summary>
        [Tooltip("Enable search focused on target direction")]
        public bool useTargetedSearch = true;
        /// <summary>
        /// Width of the search cone in degrees.
        /// Smaller angles = more focused search toward target.
        /// Larger angles = wider coverage area.
        /// </summary>
        [Tooltip("Search cone angle in degrees")]
        [Range(10f, 180f)]
        public float searchConeAngle = 25f;
        /// <summary>
        /// How concentrated the search pattern is.
        /// Higher values = search points cluster more toward target direction.
        /// </summary>
        [Tooltip("How tight to keep the search pattern")]
        [Range(0.1f, 1.0f)]
        public float searchTightness = 0.7f;

        // ============================================================
        // SECTION: Ant Colony Optimization (ACO) Pathfinding
        // Purpose: Enables collective path discovery using pheromone trails
        // Algorithm: Drones deposit pheromones that attract other drones
        // WHY: Allows swarm to collectively discover and share optimal paths
        // ============================================================

        [Header("ACO Settings")]
        /// <summary>Master toggle for ACO pheromone-based pathfinding.</summary>
        public bool useACO = true;
        /// <summary>Base amount of pheromone deposited when a drone visits a cell.</summary>
        public float pheromoneStrength = 3.0f;
        /// <summary>Rate at which pheromones fade per second. Higher = faster decay.</summary>
        public float pheromoneDecayRate = 0.02f;
        /// <summary>How strongly pheromones influence path selection (0-10 typical).</summary>
        public float pheromoneInfluence = 4.0f;
        /// <summary>How strongly distance-to-target influences path selection.</summary>
        public float pathVisibilityInfluence = 1.0f;

        // ============================================================
        // SECTION: Attack Coordination
        // Purpose: Controls coordinated assault on detected targets
        // Pattern: Wave-based attack with formation spacing
        // WHY: Prevents all drones from attacking simultaneously (more effective)
        // ============================================================

        [Header("Swarm Intelligence")]
        /// <summary>When true, uses wave-based attack coordination instead of all-at-once.</summary>
        [Tooltip("Enables improved target sharing between drones")]
        public bool improvedTargetSharing = true;
        /// <summary>Number of drones in the first attack wave. Subsequent waves are half this size.</summary>
        [Tooltip("How many drones to send in first wave")]
        [Range(1, 10)]
        public int initialAttackWaveSize = 3;
        /// <summary>Time delay between consecutive attack waves (seconds).</summary>
        [Tooltip("Delay between attack waves (seconds)")]
        public float attackWaveDelay = 3f;
        /// <summary>Distance drones maintain from each other during attack approach (meters).</summary>
        [Tooltip("How far drones maintain from each other during attack (meters)")]
        public float attackFormationSpacing = 8f;

        // ============================================================
        // SECTION: Manual Control & Debug
        // Purpose: Allows manual triggering of swarm behaviors
        // ============================================================

        [Header("Manual Control")]
        /// <summary>Key to press to start search phase (default: Space).</summary>
        public KeyCode startSearchKey = KeyCode.Space;
        /// <summary>When true, swarm waits for key press before searching. When false, auto-starts after flockingTime.</summary>
        public bool waitForKeyPress = true;
        /// <summary>How long to flock before auto-starting search (if waitForKeyPress is false).</summary>
        public float flockingTime = 15f;

        // ============================================================
        // SECTION: Scene References
        // Purpose: Links to key objects in the scene
        // ============================================================

        [Header("References")]
        /// <summary>The target to hunt (assign the Leopard tank). Can be auto-detected at runtime.</summary>
        public Transform targetToHunt;
        /// <summary>Home base location where drones spawn and return to refuel.</summary>
        public Transform baseLocation;
        
        // ============================================================
        // SECTION: Runtime State - Swarm Tracking
        // Purpose: Maintains lists of active drones and their components
        // WHY: Cached references avoid expensive GetComponent() calls each frame
        // ============================================================

        /// <summary>All drone GameObjects in this swarm (may include destroyed/null entries).</summary>
        private List<GameObject> drones = new List<GameObject>();
        /// <summary>Cached DroneAIController references for navigation control.</summary>
        private List<DroneAIController> droneControllers = new List<DroneAIController>();
        /// <summary>Cached DroneMissionSystem references for state machine access.</summary>
        private List<DroneMissionSystem> droneMissionSystems = new List<DroneMissionSystem>();

        // ============================================================
        // SECTION: ACO Pheromone Grid
        // Purpose: Stores pheromone values for collective pathfinding
        // Algorithm: 2D grid where each cell stores pheromone strength
        // Grid coordinates: Vector2Int(x, z) mapped from world position
        // ============================================================

        /// <summary>
        /// Pheromone grid storing scent strength at each cell.
        /// Key: Grid cell coordinates (x, z). Value: Pheromone strength (0.0 to ~10.0+).
        /// Higher values attract drones more strongly.
        /// </summary>
        private Dictionary<Vector2Int, float> pheromoneGrid = new Dictionary<Vector2Int, float>();
        /// <summary>World position (0,0,0) of the grid. Used for world-to-grid conversion.</summary>
        private Vector3 gridOrigin;
        /// <summary>Size of each grid cell in world units (meters). Larger = fewer cells, less precision.</summary>
        private float gridCellSize = 10f;

        // ============================================================
        // SECTION: Swarm State Machine
        // Purpose: Tracks overall swarm behavior phase
        // States: Forming → Flocking → Searching → Attacking → Returning
        // ============================================================

        /// <summary>
        /// Swarm-level state machine phases.
        /// Forming: Drones gathering after spawn. Flocking: Collective movement.
        /// Searching: Looking for targets. Attacking: Engaging detected target.
        /// Returning: Mission complete, heading home.
        /// </summary>
        private enum SwarmState { Forming, Flocking, Searching, Attacking, Returning }
        /// <summary>Current phase of the swarm state machine.</summary>
        private SwarmState currentState = SwarmState.Forming;
        /// <summary>Time elapsed in current state (seconds). Used for state transitions.</summary>
        private float stateTimer = 0f;
        /// <summary>True when any drone has confirmed target detection.</summary>
        private bool tankFound = false;
        /// <summary>Last confirmed position of target. Used when target temporarily lost.</summary>
        private Vector3 lastKnownTankPosition;
        /// <summary>Generated search waypoints for coordinated area coverage.</summary>
        private List<Vector3> searchPoints = new List<Vector3>();
        /// <summary>True when user presses startSearchKey. Triggers transition to Searching state.</summary>
        private bool searchKeyPressed = false;
        /// <summary>Transform that drones flock toward during Forming/Flocking states.</summary>
        private Transform flockCenter;

        // ============================================================
        // SECTION: Attack Coordination
        // Purpose: Manages wave-based assault on detected targets
        // WHY: Staged attacks are more effective than all-at-once
        // ============================================================

        /// <summary>Reference to currently detected target (tank). Null if no target.</summary>
        private Transform detectedTarget = null;
        /// <summary>Visual marker showing target location (red cylinder beacon).</summary>
        private GameObject detectionIndicator = null;
        /// <summary>Current wave number in the attack sequence (0-indexed).</summary>
        private int attackWaveNumber = 0;
        /// <summary>Drones currently committed to attacking the target.</summary>
        private List<GameObject> attackingDrones = new List<GameObject>();
        /// <summary>True while CoordinateSwarmAttackWaves coroutine is running.</summary>
        private bool isCoordinatingAttack = false;
        
        // ============================================================
        // SECTION: Unity Lifecycle Methods
        // Purpose: Initialize and update the swarm each frame
        // ============================================================

        /// <summary>
        /// Unity Start callback. Initializes the entire swarm system.
        ///
        /// Initialization sequence:
        /// 1. Set ACO grid origin for pheromone coordinate conversion
        /// 2. Spawn all drones in formation around base location
        /// 3. Generate search waypoints (spiral or targeted pattern)
        /// 4. Create flocking center point for formation flying
        /// 5. Start state machine coroutine
        /// 6. Create visual detection indicator (hidden)
        /// </summary>
        void Start()
        {
            // Initialize ACO grid origin to this manager's position
            // WHY: All pheromone grid coordinates are relative to this point
            gridOrigin = transform.position;

            // Spawn all drones in circular formation around base
            InstantiateSwarm();

            // Pre-generate search waypoints for coordinated area coverage
            // WHY: Having points ready avoids computation spike when searching begins
            GenerateSearchPoints();

            // Create an invisible point that drones will flock toward
            // WHY: Flocking needs a shared target point for cohesion calculations
            GameObject flockObj = new GameObject("FlockingCenter");
            Vector3 flockCenterPos = (baseLocation != null) ? baseLocation.position : transform.position;
            flockObj.transform.position = flockCenterPos + Vector3.up * 20f;
            flockCenter = flockObj.transform;

            // Begin the swarm state machine (Forming → Flocking → Searching → ...)
            StartCoroutine(ManageSwarmState());

            // Create red beacon indicator (hidden until target detected)
            CreateDetectionIndicator();
        }
        
        /// <summary>
        /// Unity Update callback. Runs every frame to manage swarm behavior.
        ///
        /// Frame update responsibilities:
        /// 1. Check for manual input (search key press)
        /// 2. Apply flocking forces during Forming/Flocking states
        /// 3. Poll drones for target detection
        /// 4. Update ACO pheromone grid (decay + deposits)
        /// 5. Monitor attack progress during Attacking state
        /// 6. Animate flock center point
        /// 7. Update visual detection indicator
        /// </summary>
        void Update()
        {
            // INPUT: Check for manual search trigger
            // WHY: Allows user to control when swarm transitions from flocking to searching
            if (waitForKeyPress && !searchKeyPressed && Input.GetKeyDown(startSearchKey))
            {
                searchKeyPressed = true;
                Debug.Log("Search key pressed! Drones will disperse and begin searching.");
            }

            // FLOCKING: Apply Reynolds' Boids algorithm during formation phases
            // WHY: Creates natural-looking group movement behavior
            if (enableFlocking && (currentState == SwarmState.Forming || currentState == SwarmState.Flocking))
            {
                ApplyFlockingBehavior();
            }

            // DETECTION: Poll all drones to check if any found the target
            // WHY: Centralized detection allows swarm-wide response to any drone's discovery
            if (!tankFound || currentState != SwarmState.Attacking)
            {
                CheckForTankDetection();
            }

            // ACO: Decay old pheromones and deposit new ones from active drones
            // WHY: Creates dynamic trails that fade over time, enabling adaptive pathfinding
            if (useACO)
            {
                UpdatePheromones();
            }

            // STATE TIMER: Track time in current state for time-based transitions
            stateTimer += Time.deltaTime;

            // ATTACK: Monitor ongoing attack and send reinforcement waves
            // WHY: Maintains pressure on target with staged waves
            if (currentState == SwarmState.Attacking && tankFound)
            {
                MonitorAttackProgress();
            }

            // FLOCK CENTER ANIMATION: Add gentle wandering motion to flock target
            // WHY: Prevents static formations, creates more natural movement
            if (flockCenter != null && (currentState == SwarmState.Forming || currentState == SwarmState.Flocking))
            {
                // Lissajous curve creates smooth, non-repeating orbital motion
                Vector3 newPos = flockCenter.position;
                newPos.x += Mathf.Sin(Time.time * 0.2f) * 0.2f;  // Slow X drift
                newPos.z += Mathf.Cos(Time.time * 0.1f) * 0.2f;  // Slower Z drift (different freq)
                newPos.y += Mathf.Sin(Time.time * 0.15f) * 0.1f; // Gentle altitude variation
                flockCenter.position = newPos;
            }

            // INDICATOR: Keep detection beacon positioned above target
            // WHY: Visual feedback for debugging and gameplay
            if (detectionIndicator != null && detectedTarget != null)
            {
                detectionIndicator.transform.position = detectedTarget.position + Vector3.up * 5f;
                detectionIndicator.SetActive(true);
            }
            else if (detectionIndicator != null)
            {
                detectionIndicator.SetActive(false);
            }
        }
        
        // ============================================================
        // SECTION: Swarm Spawning
        // Purpose: Instantiate and configure all drones at start
        // ============================================================

        /// <summary>
        /// Spawns all drones in a circular formation around the base location.
        ///
        /// Spawn pattern:
        /// - Drones distributed evenly around a circle (360° / swarmSize per drone)
        /// - Radius varies in 3 layers to avoid all drones at same distance
        /// - All drones face inward toward the center
        ///
        /// Each drone receives:
        /// - DroneIdentifier (unique ID and swarm reference)
        /// - DroneSwarmCollisionAvoidance (inter-drone collision prevention)
        /// - DroneTargetSharing (shared target information)
        /// - DroneACOSystem (if useACO enabled)
        ///
        /// Component caching: AI controllers and mission systems cached for performance.
        /// Event subscription: OnMissionStateChanged subscribed for state monitoring.
        /// </summary>
        private void InstantiateSwarm()
        {
            // VALIDATION: Ensure prefab is assigned
            if (dronePrefab == null)
            {
                Debug.LogError("No drone prefab assigned to SwarmManager!");
                return;
            }

            // SPAWN CENTER: Use base location if available, otherwise manager position
            if (baseLocation == null)
            {
                Debug.LogWarning("No base location set for drone spawning! Using SwarmManager position instead.");
            }
            Vector3 spawnCenter = (baseLocation != null) ? baseLocation.position : transform.position;

            // HIERARCHY: Create parent container for organization
            GameObject dronesParent = new GameObject("Drones");

            // SPAWN LOOP: Create each drone in formation
            for (int i = 0; i < swarmSize; i++)
            {
                // POSITION CALCULATION: Circular formation with layered depth
                // WHY: Even distribution prevents clustering; layers add visual depth
                float angle = (360f / swarmSize) * i;  // Even angular spacing
                float radius = spawnRadius * (0.5f + 0.5f * (i % 3) / 3f);  // 3 radius layers

                // Convert angle to position offset
                Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
                Vector3 spawnPos = spawnCenter + offset + Vector3.up * spawnHeight;

                // ROTATION: Face inward toward formation center
                // WHY: Drones initially face each other, creating cohesive look
                Quaternion spawnRot = Quaternion.LookRotation(-offset.normalized);

                // INSTANTIATION: Create drone as child of container
                GameObject drone = Instantiate(dronePrefab, spawnPos, spawnRot, dronesParent.transform);
                drone.name = "Drone_" + (i + 1);

                // COMPONENT CACHING: Get and store references for performance
                // WHY: Avoids expensive GetComponent() calls during gameplay
                DroneAIController aiController = drone.GetComponent<DroneAIController>();
                DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();

                if (aiController != null)
                {
                    droneControllers.Add(aiController);
                }
                else
                {
                    Debug.LogWarning($"Drone {drone.name} is missing DroneAIController component!");
                }

                if (missionSystem != null)
                {
                    droneMissionSystems.Add(missionSystem);

                    // Configure base location for return behavior
                    if (baseLocation != null)
                    {
                        missionSystem.AssignBaseLocation(baseLocation);
                    }

                    // EVENT SUBSCRIPTION: Monitor state changes for swarm coordination
                    // WHY: Swarm manager responds to individual drone state transitions
                    missionSystem.OnMissionStateChanged += OnDroneMissionStateChanged;
                }
                else
                {
                    Debug.LogWarning($"Drone {drone.name} is missing DroneMissionSystem component!");
                }

                // TRACKING: Add to master drone list
                drones.Add(drone);

                // RUNTIME COMPONENTS: Add swarm-specific behaviors
                // WHY: These are added at runtime rather than prefab to keep prefab clean
                DroneIdentifier identifier = drone.AddComponent<DroneIdentifier>();
                identifier.droneId = i;              // Unique ID for this drone
                identifier.swarmManager = this;     // Back-reference to manager

                // Collision avoidance prevents drone-to-drone collisions
                drone.AddComponent<DroneSwarmCollisionAvoidance>();
                // Target sharing enables cooperative hunting
                drone.AddComponent<DroneTargetSharing>();

                // ACO system enables pheromone-based pathfinding
                if (useACO)
                {
                    drone.AddComponent<DroneACOSystem>();
                }
            }

            Debug.Log($"Instantiated swarm of {drones.Count} drones at {spawnCenter}");
        }
        
        // ============================================================
        // SECTION: Flocking Behavior (Reynolds' Boids Algorithm)
        // Purpose: Implements collective movement based on local interactions
        //
        // Reference: Craig Reynolds, "Flocks, Herds, and Schools" (1987)
        // Algorithm: Each agent follows 3 rules based on neighbors:
        //   1. SEPARATION - Steer away from crowded neighbors
        //   2. ALIGNMENT  - Match velocity with nearby neighbors
        //   3. COHESION   - Steer toward average position of neighbors
        //
        // Combined force = (separation × weight) + (alignment × weight) + (cohesion × weight)
        // ============================================================

        /// <summary>
        /// Applies flocking forces to all drones each frame.
        ///
        /// Algorithm per drone:
        /// 1. Find all neighbors within neighborRadius
        /// 2. Calculate three force vectors (separation, alignment, cohesion)
        /// 3. Add force toward flock center for formation keeping
        /// 4. Combine with configurable weights
        /// 5. Convert to drone control inputs (pitch, roll, yaw, throttle)
        ///
        /// Performance: O(n²) where n = swarm size (each drone checks all others).
        /// For large swarms (50+), consider spatial partitioning optimization.
        /// </summary>
        private void ApplyFlockingBehavior()
        {
            foreach (GameObject drone in drones)
            {
                if (drone == null) continue;

                // Get required components for movement control
                DroneAIController aiController = drone.GetComponent<DroneAIController>();
                DroneMovement droneMovement = drone.GetComponent<DroneMovement>();

                if (aiController == null || droneMovement == null) continue;

                // NEIGHBOR DETECTION: Find all drones within interaction radius
                List<GameObject> neighbors = GetNeighbors(drone, neighborRadius);

                // REYNOLDS' BOIDS: Calculate the three core flocking forces
                Vector3 separation = CalculateSeparation(drone, neighbors);  // Avoid crowding
                Vector3 alignment = CalculateAlignment(drone, neighbors);    // Match velocity
                Vector3 cohesion = CalculateCohesion(drone, neighbors);      // Stay together

                // FORMATION KEEPING: Add force toward shared flock center
                // WHY: Without this, flock would drift; center provides anchor point
                Vector3 toCenterDirection = Vector3.zero;
                if (flockCenter != null)
                {
                    toCenterDirection = (flockCenter.position - drone.transform.position).normalized;
                }

                // FORCE COMBINATION: Weighted sum of all steering forces
                // Formula: F = (S × Ws) + (A × Wa) + (C × Wc) + (T × Wt)
                Vector3 flockingForce = (separation * separationWeight) +
                                       (alignment * alignmentWeight) +
                                       (cohesion * cohesionWeight) +
                                       (toCenterDirection * targetWeight);

                // NORMALIZATION: Ensure consistent magnitude regardless of weights
                if (flockingForce.magnitude > 0)
                {
                    flockingForce.Normalize();
                }

                // COORDINATE CONVERSION: World space → drone local space
                // WHY: Drone physics expects inputs relative to its current orientation
                Vector3 localFlockingForce = drone.transform.InverseTransformDirection(flockingForce);

                // INPUT MAPPING: Convert force vector to drone control axes
                // Pitch (forward/back) = local Z component
                // Roll (left/right) = local X component
                // Yaw (rotation) = angle between current facing and desired direction
                float pitchInput = Mathf.Clamp(localFlockingForce.z, -1f, 1f);
                float rollInput = Mathf.Clamp(localFlockingForce.x, -1f, 1f);
                float yawInput = Mathf.Clamp(Vector3.SignedAngle(drone.transform.forward, flockingForce, Vector3.up) / 180f, -1f, 1f);

                // APPLY CONTROLS: Send inputs to physics-based movement system
                // Small upward thrust (0.2) maintains altitude during flocking
                droneMovement.SetInputs(pitchInput, rollInput, yawInput, 0.2f);
            }
        }

        /// <summary>
        /// Finds all drones within a given radius of a specific drone.
        /// Used to determine the "neighborhood" for flocking calculations.
        ///
        /// Performance: O(n) where n = total drones.
        /// </summary>
        /// <param name="drone">The drone to find neighbors for.</param>
        /// <param name="radius">Maximum distance to consider a neighbor (meters).</param>
        /// <returns>List of nearby drone GameObjects (excludes the drone itself).</returns>
        private List<GameObject> GetNeighbors(GameObject drone, float radius)
        {
            List<GameObject> neighbors = new List<GameObject>();

            foreach (GameObject other in drones)
            {
                // Skip self and destroyed drones
                if (other == null || other == drone) continue;

                float distance = Vector3.Distance(drone.transform.position, other.transform.position);
                if (distance < radius)
                {
                    neighbors.Add(other);
                }
            }

            return neighbors;
        }

        /// <summary>
        /// SEPARATION: Calculates force to steer away from crowded neighbors.
        ///
        /// Algorithm:
        /// 1. For each neighbor within separationDistance:
        ///    - Calculate vector pointing away from neighbor
        ///    - Weight inversely by distance (closer = stronger repulsion)
        /// 2. Average all repulsion vectors
        /// 3. Normalize for consistent magnitude
        ///
        /// Effect: Prevents drones from colliding or clustering too tightly.
        /// </summary>
        /// <param name="drone">The drone calculating its separation force.</param>
        /// <param name="neighbors">List of nearby drones to avoid.</param>
        /// <returns>Normalized separation steering vector (world space).</returns>
        private Vector3 CalculateSeparation(GameObject drone, List<GameObject> neighbors)
        {
            Vector3 separationForce = Vector3.zero;
            int count = 0;

            foreach (GameObject neighbor in neighbors)
            {
                if (neighbor == null) continue;

                float distance = Vector3.Distance(drone.transform.position, neighbor.transform.position);

                // Only apply separation for neighbors that are TOO close
                if (distance < separationDistance && distance > 0)
                {
                    // REPULSION VECTOR: Points away from neighbor
                    Vector3 awayFromNeighbor = drone.transform.position - neighbor.transform.position;

                    // INVERSE DISTANCE WEIGHTING: Closer neighbors exert more force
                    // WHY: Creates smooth gradient - gentle push at edge, strong at center
                    awayFromNeighbor.Normalize();
                    awayFromNeighbor /= distance;  // Divide by distance = inverse weight

                    separationForce += awayFromNeighbor;
                    count++;
                }
            }

            // AVERAGING: Mean of all repulsion vectors
            if (count > 0)
            {
                separationForce /= count;
                if (separationForce.magnitude > 0)
                {
                    separationForce.Normalize();
                }
            }

            return separationForce;
        }

        /// <summary>
        /// ALIGNMENT: Calculates force to match velocity with neighbors.
        ///
        /// Algorithm:
        /// 1. Sum the forward vectors of all neighbors
        /// 2. Average to get mean heading direction
        /// 3. Normalize for consistent magnitude
        ///
        /// Effect: Drones tend to fly in the same direction as neighbors.
        /// WHY: Creates coordinated movement - flock moves as a unit.
        /// </summary>
        /// <param name="drone">The drone calculating its alignment force.</param>
        /// <param name="neighbors">List of nearby drones to align with.</param>
        /// <returns>Normalized alignment steering vector (world space).</returns>
        private Vector3 CalculateAlignment(GameObject drone, List<GameObject> neighbors)
        {
            Vector3 alignmentForce = Vector3.zero;
            int count = 0;

            foreach (GameObject neighbor in neighbors)
            {
                if (neighbor == null) continue;

                // SUM HEADINGS: Accumulate forward directions
                // Using transform.forward as proxy for velocity direction
                alignmentForce += neighbor.transform.forward;
                count++;
            }

            // AVERAGING: Mean heading direction
            if (count > 0)
            {
                alignmentForce /= count;
                if (alignmentForce.magnitude > 0)
                {
                    alignmentForce.Normalize();
                }
            }

            return alignmentForce;
        }

        /// <summary>
        /// COHESION: Calculates force to steer toward center of neighbors.
        ///
        /// Algorithm:
        /// 1. Sum positions of all neighbors
        /// 2. Divide by count to get centroid (average position)
        /// 3. Calculate vector from drone to centroid
        /// 4. Normalize for consistent magnitude
        ///
        /// Effect: Drones stay together in a group.
        /// WHY: Without cohesion, separation would scatter the flock.
        /// </summary>
        /// <param name="drone">The drone calculating its cohesion force.</param>
        /// <param name="neighbors">List of nearby drones to stay near.</param>
        /// <returns>Normalized cohesion steering vector (world space).</returns>
        private Vector3 CalculateCohesion(GameObject drone, List<GameObject> neighbors)
        {
            Vector3 cohesionForce = Vector3.zero;
            int count = 0;

            foreach (GameObject neighbor in neighbors)
            {
                if (neighbor == null) continue;

                // SUM POSITIONS: Accumulate neighbor positions
                cohesionForce += neighbor.transform.position;
                count++;
            }

            if (count > 0)
            {
                // CENTROID: Average position = center of local flock
                cohesionForce /= count;

                // DIRECTION TO CENTER: Vector from drone to centroid
                cohesionForce = cohesionForce - drone.transform.position;

                if (cohesionForce.magnitude > 0)
                {
                    cohesionForce.Normalize();
                }
            }

            return cohesionForce;
        }
        
        // ============================================================
        // SECTION: Swarm State Machine
        // Purpose: Manages high-level swarm behavior phases
        //
        // State Flow:
        // FORMING → FLOCKING → SEARCHING ⟷ ATTACKING
        //                           ↓
        //                      (all disabled)
        //
        // Forming:   Initial gathering after spawn (5 seconds)
        // Flocking:  Formation flight, waiting for search trigger
        // Searching: Coordinated area coverage looking for target
        // Attacking: Wave-based assault on detected target
        // ============================================================

        /// <summary>
        /// Main coroutine managing swarm state transitions.
        ///
        /// State machine logic:
        /// 1. FORMING (5s) - Drones gather and stabilize
        /// 2. FLOCKING (until trigger) - Formation flight, wait for search key or timer
        /// 3. SEARCHING - Distribute drones across search area
        /// 4. ATTACKING - Coordinate attack waves when target found
        ///    - Returns to SEARCHING if target lost
        /// 5. Terminates when all drones disabled
        ///
        /// Runs indefinitely until all drones are destroyed/disabled.
        /// </summary>
        private IEnumerator ManageSwarmState()
        {
            // STATE: FORMING - Initial stabilization period
            // WHY: Gives drones time to reach formation before starting behavior
            currentState = SwarmState.Forming;
            stateTimer = 0f;
            Debug.Log("Swarm state: Forming");

            // Wait for formation to stabilize
            yield return new WaitForSeconds(5f);

            // STATE: FLOCKING - Formation flight phase
            // WHY: Demonstrates swarm cohesion before mission begins
            currentState = SwarmState.Flocking;
            stateTimer = 0f;
            Debug.Log("Swarm state: Flocking - Press " + startSearchKey + " to start searching");

            // TRANSITION TRIGGER: Wait for key press OR time elapsed
            // WHY: Manual control (waitForKeyPress) or automatic progression
            while ((waitForKeyPress && !searchKeyPressed) || (!waitForKeyPress && stateTimer < flockingTime))
            {
                yield return null;  // Wait one frame
            }

            // STATE: SEARCHING - Active target acquisition
            currentState = SwarmState.Searching;
            stateTimer = 0f;
            Debug.Log("Swarm state: Searching");

            // Distribute drones across search area with individual waypoints
            AssignIndividualSearchAreas();

            // MAIN LOOP: Monitor and respond to swarm status
            while (true)
            {
                if (tankFound)
                {
                    // TRANSITION: Searching → Attacking
                    if (currentState != SwarmState.Attacking)
                    {
                        currentState = SwarmState.Attacking;
                        stateTimer = 0f;
                        Debug.Log("Swarm state: Attacking");

                        // Choose attack coordination method
                        if (improvedTargetSharing && !isCoordinatingAttack)
                        {
                            // NEW: Wave-based coordinated attack
                            isCoordinatingAttack = true;
                            StartCoroutine(CoordinateSwarmAttackWaves());
                        }
                        else
                        {
                            // FALLBACK: All-at-once attack (less effective)
                            DirectSwarmToAttack();
                        }
                    }
                }
                else if (currentState == SwarmState.Attacking)
                {
                    // TRANSITION: Attacking → Searching (target lost)
                    // WHY: If target destroyed or escaped, resume search
                    currentState = SwarmState.Searching;
                    stateTimer = 0f;
                    Debug.Log("Swarm state: Searching (tank lost)");

                    // Redistribute drones to search area
                    AssignIndividualSearchAreas();
                }

                // TERMINATION CHECK: Exit when swarm eliminated
                if (AreAllDronesDisabled())
                {
                    Debug.Log("All drones have been disabled or destroyed");
                    break;
                }

                // Check state every second (not every frame for performance)
                yield return new WaitForSeconds(1f);
            }
        }

        // ============================================================
        // SECTION: Target Detection & Event Handling
        // Purpose: Monitors drones for target detection and broadcasts discoveries
        // ============================================================

        /// <summary>
        /// Event handler called when any drone's mission state changes.
        /// Subscribed during InstantiateSwarm() to monitor all drones.
        ///
        /// Responds to:
        /// - Attacking: First detection triggers swarm-wide broadcast
        /// - Disabled: Removes drone from attacking list, may trigger reinforcements
        ///
        /// WHY: Centralized monitoring allows coordinated swarm response.
        /// </summary>
        /// <param name="oldState">The state the drone was in before the transition.</param>
        /// <param name="newState">The state the drone transitioned to.</param>
        private void OnDroneMissionStateChanged(DroneMissionState oldState, DroneMissionState newState)
        {
            // DETECTION: A drone started attacking (found target)
            if (newState == DroneMissionState.Attacking)
            {
                if (!tankFound)
                {
                    // FIRST DETECTION: Alert entire swarm
                    // WHY: All drones should converge once any drone finds target
                    BroadcastTankDetection();
                }
            }
            // CASUALTY: A drone was disabled (destroyed or crashed)
            else if (newState == DroneMissionState.Disabled)
            {
                if (oldState == DroneMissionState.Attacking)
                {
                    // Remove from active attackers list
                    // WHY: Prevents attempting to command destroyed drones
                    UpdateAttackingDronesList();
                }
            }
        }

        /// <summary>
        /// Polls all drones to check if any have detected the target.
        /// Called every frame from Update() when not already attacking.
        ///
        /// Detection flow:
        /// 1. Iterate through all drones
        /// 2. Check DroneTargetTracker.targetDetected flag
        /// 3. If detected, store reference and position
        /// 4. Broadcast detection to entire swarm
        /// 5. Create ACO pheromone trail to target
        ///
        /// WHY: Centralized polling ensures no detection is missed.
        /// </summary>
        private void CheckForTankDetection()
        {
            foreach (GameObject drone in drones)
            {
                if (drone == null) continue;

                DroneTargetTracker targetTracker = drone.GetComponent<DroneTargetTracker>();
                if (targetTracker != null && targetTracker.targetDetected)
                {
                    if (targetTracker.currentTarget != null)
                    {
                        // Store the target reference
                        detectedTarget = targetTracker.currentTarget;
                        
                        // Mark tank as found
                        tankFound = true;
                        lastKnownTankPosition = targetTracker.currentTarget.position;
                        
                        // Set the target reference for the swarm manager if not already set
                        if (targetToHunt == null)
                        {
                            targetToHunt = detectedTarget;
                        }
                        
                        // Broadcast the detection to all drones
                        BroadcastTankDetection();
                        
                        // Create very strong pheromone at tank location for ACO
                        if (useACO)
                        {
                            CreatePheromonePathsToTarget(lastKnownTankPosition);
                        }
                        
                        break;
                    }
                }
            }
        }
        
        /// <summary>
        /// Notifies the entire swarm that a target has been detected.
        /// Transitions to Attacking state and begins wave-based assault.
        ///
        /// WHY: Centralized broadcast ensures all drones respond to any single detection.
        /// </summary>
        private void BroadcastTankDetection()
        {
            if (!tankFound || detectedTarget == null) return;

            Debug.Log($"BROADCASTING TANK DETECTION at {lastKnownTankPosition} to all drones!");

            // Show visual beacon above target position
            UpdateDetectionIndicator(lastKnownTankPosition);

            // TRANSITION: Force state to Attacking
            if (currentState != SwarmState.Attacking)
            {
                currentState = SwarmState.Attacking;

                // Begin coordinated wave-based attack
                if (improvedTargetSharing && !isCoordinatingAttack)
                {
                    isCoordinatingAttack = true;
                    StartCoroutine(CoordinateSwarmAttackWaves());
                }
            }
        }

        // ============================================================
        // SECTION: Visual Indicators
        // Purpose: Debug/gameplay visual feedback for target detection
        // ============================================================

        /// <summary>
        /// Creates a red glowing cylinder beacon to mark detected targets.
        /// Created once at Start(), hidden until target detected.
        ///
        /// Visual: Red emissive cylinder, 4 units tall, rotates and pulses.
        /// WHY: Provides clear visual feedback for debugging and gameplay.
        /// </summary>
        private void CreateDetectionIndicator()
        {
            // Create container GameObject
            detectionIndicator = new GameObject("TankDetectionMarker");

            // Create beacon mesh (cylinder primitive)
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.transform.parent = detectionIndicator.transform;
            beacon.transform.localPosition = Vector3.zero;
            beacon.transform.localScale = new Vector3(1, 4, 1);  // Tall cylinder

            // Apply red emissive material for visibility
            Renderer renderer = beacon.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.color = Color.red;
                renderer.material.EnableKeyword("_EMISSION");
                renderer.material.SetColor("_EmissionColor", Color.red * 2f);  // Bright emission
            }

            // Start hidden until target detected
            detectionIndicator.SetActive(false);
        }

        /// <summary>
        /// Moves and shows the detection indicator at a target position.
        /// Starts the animation coroutine for rotation and pulse effects.
        /// </summary>
        /// <param name="position">World position of the detected target.</param>
        private void UpdateDetectionIndicator(Vector3 position)
        {
            if (detectionIndicator == null) return;

            // Position above target for visibility
            detectionIndicator.transform.position = position + Vector3.up * 5f;
            detectionIndicator.SetActive(true);

            // Start animation effects
            StartCoroutine(AnimateDetectionIndicator(detectionIndicator));
        }

        /// <summary>
        /// Coroutine that animates the detection beacon for 30 seconds.
        /// Effects: Rotation (120°/sec) + scale pulse (sin wave).
        ///
        /// WHY: Animation draws attention to target location.
        /// </summary>
        /// <param name="indicator">The beacon GameObject to animate.</param>
        private IEnumerator AnimateDetectionIndicator(GameObject indicator)
        {
            float duration = 30f;  // Animation duration (seconds)
            float elapsed = 0f;

            while (elapsed < duration && indicator != null)
            {
                // ROTATION: Spin around Y axis
                indicator.transform.Rotate(Vector3.up, 120f * Time.deltaTime);

                // PULSE: Scale oscillates using sine wave
                float pulse = 1f + 0.2f * Mathf.Sin(elapsed * 5f);
                indicator.transform.localScale = Vector3.one * pulse;

                elapsed += Time.deltaTime;
                yield return null;
            }

            // Hide when animation complete
            if (indicator != null)
            {
                indicator.SetActive(false);
            }
        }

        // ============================================================
        // SECTION: ACO Pheromone Trail Creation
        // Purpose: Creates strong pheromone paths when target detected
        // WHY: Helps all drones find the target using collective pathfinding
        // ============================================================

        /// <summary>
        /// Creates a pheromone trail from each drone to the target location.
        /// Called when target is first detected to guide all drones.
        ///
        /// Trail structure:
        /// 1. Very strong pheromone at target position (15x strength)
        /// 2. Gradient rings around target (stronger closer, 10 rings)
        /// 3. Path from each drone to target (increasing strength)
        ///
        /// WHY: Artificial trail jumpstarts ACO pathfinding to known target.
        /// </summary>
        /// <param name="targetPosition">World position of the detected target.</param>
        private void CreatePheromonePathsToTarget(Vector3 targetPosition)
        {
            if (!useACO) return;
            
            Debug.Log("Creating pheromone paths from all drones to the tank");
            
            // Create very strong pheromone at tank position
            DepositPheromone(targetPosition, pheromoneStrength * 15f);
            
            // Create a gradient of pheromones around the tank to make it easier to find
            for (int r = 1; r <= 10; r++)
            {
                float radius = r * 5f;
                int pointCount = Mathf.Max(8, r * 6); // More points in outer rings
                
                for (int i = 0; i < pointCount; i++)
                {
                    float angle = i * (360f / pointCount);
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
                    Vector3 pheromonePos = targetPosition + offset;
                    
                    // Stronger pheromones closer to tank
                    float strength = pheromoneStrength * (10f / r);
                    DepositPheromone(pheromonePos, strength);
                }
            }
            
            // Then for each drone, create a trail leading to the tank
            foreach (GameObject drone in GetActiveDrones())
            {
                if (drone == null) continue;
                
                Vector3 dronePos = drone.transform.position;
                Vector3 direction = (targetPosition - dronePos).normalized;
                float distance = Vector3.Distance(dronePos, targetPosition);
                
                // Create a path of pheromones
                int steps = Mathf.Min(20, Mathf.CeilToInt(distance / 20f));
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    Vector3 pathPos = Vector3.Lerp(dronePos, targetPosition, t);
                    
                    // Adjust height based on terrain
                    if (Physics.Raycast(new Vector3(pathPos.x, 1000, pathPos.z), Vector3.down, out RaycastHit hit, 2000f))
                    {
                        pathPos.y = hit.point.y + 15f;
                    }
                    
                    // Increasing strength toward the target
                    float pathStrength = pheromoneStrength * (0.5f + t * 3f);
                    DepositPheromone(pathPos, pathStrength);
                }
            }
        }
        
        // ============================================================
        // SECTION: Attack Wave Coordination
        // Purpose: Orchestrates staged attacks on detected targets
        //
        // Wave Pattern:
        // - Wave 1: initialAttackWaveSize drones (e.g., 3)
        // - Wave 2+: Half of initial size (at least 1)
        // - Delay between waves: attackWaveDelay seconds
        //
        // WHY: Staged attacks are more effective than all-at-once:
        // - Some drones may miss; waves provide follow-up
        // - Prevents all drones from being eliminated simultaneously
        // - Creates sustained pressure on target
        // ============================================================

        /// <summary>
        /// Coroutine that coordinates wave-based attack on the detected target.
        ///
        /// Wave mechanics:
        /// 1. First wave: initialAttackWaveSize drones (configurable)
        /// 2. Subsequent waves: Half the initial size (minimum 1)
        /// 3. Delay between waves: attackWaveDelay seconds
        /// 4. Continues until all drones committed or target lost
        ///
        /// Drones are sorted by distance - closest attack first.
        /// </summary>
        private IEnumerator CoordinateSwarmAttackWaves()
        {
            Debug.Log("Starting coordinated attack waves");

            // Reset attack coordination state
            attackWaveNumber = 0;
            attackingDrones.Clear();
            
            // Continue sending attack waves until all drones are committed
            while (true)
            {
                // Send the next wave of drones
                int dronesToSend = (attackWaveNumber == 0) ? initialAttackWaveSize : Mathf.Max(1, initialAttackWaveSize / 2);
                
                Debug.Log($"Sending attack wave {attackWaveNumber + 1} with {dronesToSend} drones");
                SendAttackWave(dronesToSend);
                
                // Increment wave counter
                attackWaveNumber++;
                
                // Wait a bit before sending next wave
                yield return new WaitForSeconds(attackWaveDelay);
                
                // Check if all drones have been committed or disabled
                List<GameObject> availableDrones = GetAvailableDrones();
                if (availableDrones.Count == 0)
                {
                    Debug.Log("All drones are committed to attack or disabled");
                    break;
                }
                
                // Check if target has been lost
                if (!tankFound || detectedTarget == null)
                {
                    Debug.Log("Target lost during attack wave coordination");
                    break;
                }
            }
            
            isCoordinatingAttack = false;
        }
        
        /// <summary>
        /// Selects and deploys a specified number of drones to attack the target.
        /// Prioritizes closest drones for faster engagement.
        ///
        /// Selection criteria:
        /// 1. Get all available (non-attacking, non-disabled) drones
        /// 2. Sort by distance to target (closest first)
        /// 3. Assign formation positions around target
        /// 4. Deploy up to 'count' drones
        /// </summary>
        /// <param name="count">Number of drones to send in this wave.</param>
        private void SendAttackWave(int count)
        {
            if (!tankFound || detectedTarget == null) return;

            List<GameObject> availableDrones = GetAvailableDrones();

            if (availableDrones.Count == 0)
            {
                Debug.Log("No available drones to send in attack wave");
                return;
            }

            // PRIORITY: Sort by proximity - closest drones attack first
            // WHY: Reduces time to engagement, maintains pressure on target
            availableDrones.Sort((a, b) =>
                Vector3.Distance(a.transform.position, lastKnownTankPosition).CompareTo(
                Vector3.Distance(b.transform.position, lastKnownTankPosition)));

            // Deploy drones up to requested count
            int sent = 0;
            for (int i = 0; i < availableDrones.Count && sent < count; i++)
            {
                GameObject drone = availableDrones[i];

                // Calculate spread-out position around target
                Vector3 attackPosition = CalculateAttackFormationPosition(sent, detectedTarget.position);

                // Configure and launch drone
                SendDroneToAttack(drone, attackPosition);

                // Track as committed to attack
                attackingDrones.Add(drone);
                sent++;
            }

            Debug.Log($"Sent {sent} drones to attack in formation");
        }

        /// <summary>
        /// Calculates a formation position around the target for a specific drone.
        /// Drones are distributed in a circle to avoid clustering at impact point.
        ///
        /// Formation: Circle around target at attackFormationSpacing radius.
        /// Height: 10m above terrain at that position.
        ///
        /// WHY: Spreading drones prevents simultaneous destruction,
        /// allows multiple attack angles, and improves hit probability.
        /// </summary>
        /// <param name="index">Index of this drone in the current wave (0-based).</param>
        /// <param name="targetPosition">World position of the target.</param>
        /// <returns>Formation position in world space.</returns>
        private Vector3 CalculateAttackFormationPosition(int index, Vector3 targetPosition)
        {
            // CIRCULAR DISTRIBUTION: Even angular spacing around target
            float angle = index * (360f / initialAttackWaveSize);
            float radius = attackFormationSpacing;

            // Convert polar to Cartesian offset
            Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
            Vector3 position = targetPosition + offset;

            // TERRAIN FOLLOWING: Adjust height based on ground level
            if (Physics.Raycast(new Vector3(position.x, 1000, position.z), Vector3.down, out RaycastHit hit, 2000f))
            {
                position.y = hit.point.y + 10f;  // 10m above terrain
            }
            else
            {
                position.y = targetPosition.y + 10f;  // Fallback to target height
            }

            return position;
        }

        /// <summary>
        /// Configures and deploys a single drone to attack the target.
        ///
        /// Configuration:
        /// 1. Assign target to DroneTargetTracker
        /// 2. Force attack state in DroneMissionSystem
        /// 3. Configure DroneExplosionController for target
        /// 4. Generate ACO path if enabled
        ///
        /// Fallback: If target lost, creates temporary waypoint at last known position.
        /// </summary>
        /// <param name="drone">The drone GameObject to deploy.</param>
        /// <param name="attackPosition">Formation position for this drone.</param>
        private void SendDroneToAttack(GameObject drone, Vector3 attackPosition)
        {
            if (drone == null) return;
            
            DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
            DroneTargetTracker targetTracker = drone.GetComponent<DroneTargetTracker>();
            DroneExplosionController explosionController = drone.GetComponent<DroneExplosionController>();
            
            if (missionSystem == null || targetTracker == null) return;
            
            // Set up temporary target if needed
            GameObject tempTarget = null;
            
            if (detectedTarget != null)
            {
                // Use the actual target
                targetTracker.AssignTarget(detectedTarget);
                missionSystem.ForceAttackTarget(detectedTarget);
                
                // Configure explosion controller
                if (explosionController != null)
                {
                    explosionController.targetToExplodeAt = detectedTarget;
                    explosionController.explodeOnTargetReach = true;
                }
            }
            else if (attackPosition != Vector3.zero)
            {
                // Create a temporary target at the attack position
                tempTarget = new GameObject("TempTarget_" + drone.name);
                tempTarget.transform.position = attackPosition;
                
                // Use the temp target for approach, but not for explosion
                targetTracker.AssignTarget(tempTarget.transform);
                
                // Still try to go to the last known position
                if (explosionController != null)
                {
                    explosionController.targetToExplodeAt = tempTarget.transform;
                    explosionController.explodeOnTargetReach = true;
                }
                
                // Destroy the temp target after 30 seconds
                Destroy(tempTarget, 30f);
            }
            
            // Generate ACO path to target for this drone
            DroneACOSystem acoSystem = drone.GetComponent<DroneACOSystem>();
            if (useACO && acoSystem != null)
            {
                // Create a path to the attack position
                Vector3 targetPos = (detectedTarget != null) ? detectedTarget.position : attackPosition;
                acoSystem.GenerateACOPath(drone.transform.position, targetPos);
            }
            
            Debug.Log($"Drone {drone.name} sent to attack at position {attackPosition}");
        }
        
        /// <summary>
        /// Called each frame during Attacking state to monitor ongoing assault.
        /// Ensures all attacking drones maintain proper target configuration.
        ///
        /// Responsibilities:
        /// 1. Clean up destroyed/disabled drones from tracking list
        /// 2. Re-assign target to any drones that lost lock
        /// 3. Detect when target is completely lost
        /// 4. Trigger strategy revision if needed
        ///
        /// WHY: Active monitoring prevents drones from wandering off target.
        /// </summary>
        private void MonitorAttackProgress()
        {
            // Remove destroyed drones from tracking
            UpdateAttackingDronesList();
            
            // Make sure all attacking drones are still targeting the detected tank
            if (detectedTarget != null)
            {
                foreach (GameObject drone in attackingDrones)
                {
                    if (drone == null) continue;
                    
                    DroneTargetTracker targetTracker = drone.GetComponent<DroneTargetTracker>();
                    DroneExplosionController explosionController = drone.GetComponent<DroneExplosionController>();
                    
                    // Ensure drone is still targeting the correct target
                    if (targetTracker != null && !targetTracker.targetDetected && targetTracker.currentTarget != detectedTarget)
                    {
                        targetTracker.AssignTarget(detectedTarget);
                    }
                    
                    // Ensure explosion controller is configured correctly
                    if (explosionController != null && explosionController.targetToExplodeAt != detectedTarget)
                    {
                        explosionController.targetToExplodeAt = detectedTarget;
                        explosionController.explodeOnTargetReach = true;
                    }
                }
            }
            
            // Check if target is still valid
            if (detectedTarget == null || !tankFound)
            {
                // Target lost - check if we need to update the last known position
                bool targetStillExists = false;
                
                foreach (GameObject drone in attackingDrones)
                {
                    if (drone == null) continue;
                    
                    DroneTargetTracker targetTracker = drone.GetComponent<DroneTargetTracker>();
                    if (targetTracker != null && targetTracker.targetDetected && targetTracker.currentTarget != null)
                    {
                        // Update the detected target reference
                        detectedTarget = targetTracker.currentTarget;
                        lastKnownTankPosition = targetTracker.currentTarget.position;
                        targetStillExists = true;
                        break;
                    }
                }
                
                if (!targetStillExists)
                {
                    Debug.Log("Target has been completely lost - revising strategy");
                    ReviseSwarmStrategy();
                }
            }
        }
        
        // NEW METHOD: Updates the list of attacking drones
        private void UpdateAttackingDronesList()
        {
            // Remove null and disabled drones
            for (int i = attackingDrones.Count - 1; i >= 0; i--)
            {
                GameObject drone = attackingDrones[i];
                
                if (drone == null)
                {
                    attackingDrones.RemoveAt(i);
                    continue;
                }
                
                DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                if (missionSystem != null && missionSystem.currentState == DroneMissionState.Disabled)
                {
                    attackingDrones.RemoveAt(i);
                }
            }
        }
        
        // NEW METHOD: Gets available drones for attack
        private List<GameObject> GetAvailableDrones()
        {
            List<GameObject> available = new List<GameObject>();
            
            foreach (GameObject drone in GetActiveDrones())
            {
                if (drone == null) continue;
                
                // Skip drones already attacking
                if (attackingDrones.Contains(drone)) continue;
                
                // Check if it's available for attack
                DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                if (missionSystem != null && 
                    missionSystem.currentState != DroneMissionState.Attacking && 
                    missionSystem.currentState != DroneMissionState.Disabled &&
                    missionSystem.currentState != DroneMissionState.Returning)
                {
                    available.Add(drone);
                }
            }
            
            return available;
        }
        
        // ============================================================
        // SECTION: Strategy Revision & Recovery
        // Purpose: Handles loss of target and search reallocation
        // ============================================================

        /// <summary>
        /// Revises swarm strategy when the target is lost mid-attack.
        /// Either searches around last known position or resets to full search.
        ///
        /// Strategy:
        /// - If last known position exists: Send 5 drones to search that area
        /// - If no known position: Reset entire swarm to search pattern
        ///
        /// WHY: Prevents swarm from becoming aimless after target loss.
        /// </summary>
        private void ReviseSwarmStrategy()
        {
            Debug.Log("Revising swarm strategy due to lost target");
            
            // If we have a last known position, send some search drones there
            if (lastKnownTankPosition != Vector3.zero)
            {
                // Generate search pattern around last known position
                int searchCount = Mathf.Min(5, GetAvailableDrones().Count);
                
                if (searchCount > 0)
                {
                    Debug.Log($"Sending {searchCount} drones to search around last known position");
                    
                    for (int i = 0; i < searchCount; i++)
                    {
                        // Get a free drone
                        List<GameObject> available = GetAvailableDrones();
                        if (available.Count == 0) break;
                        
                        GameObject drone = available[0];
                        
                        // Generate search points around last known position
                        List<Transform> searchPoints = GenerateSearchPointsAroundPosition(lastKnownTankPosition, 5, 50f);
                        
                        // Assign search pattern
                        DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                        if (missionSystem != null && searchPoints.Count > 0)
                        {
                            missionSystem.AssignPatrolPoints(searchPoints);
                            missionSystem.ChangeState(DroneMissionState.Patrolling);
                        }
                        
                        // Mark as attacking so it's not available for other roles
                        attackingDrones.Add(drone);
                    }
                }
            }
            else
            {
                // No known position, return to normal search pattern
                currentState = SwarmState.Searching;
                tankFound = false;
                
                // Reset all drones to search mode
                ResetAllDronesToSearch();
            }
        }
        
        /// <summary>
        /// Generates search waypoints in concentric rings around a position.
        /// Used when searching around last known target location.
        ///
        /// Pattern: 3 concentric rings with increasing point counts.
        /// Ring 1: pointCount points at radius/3
        /// Ring 2: 2×pointCount points at 2×radius/3
        /// Ring 3: 3×pointCount points at radius
        /// </summary>
        /// <param name="center">Center position to generate points around.</param>
        /// <param name="pointCount">Base number of points per ring (scaled by ring number).</param>
        /// <param name="radius">Maximum search radius (meters).</param>
        /// <returns>List of Transform waypoints (as children of a container object).</returns>
        private List<Transform> GenerateSearchPointsAroundPosition(Vector3 center, int pointCount, float radius)
        {
            List<Transform> points = new List<Transform>();

            // Create container object for hierarchy organization
            GameObject container = new GameObject("SearchPointsContainer");
            
            // Create several concentric rings
            for (int r = 1; r <= 3; r++)
            {
                float ringRadius = radius * (r / 3f);
                int ringPoints = pointCount * r;
                
                for (int i = 0; i < ringPoints; i++)
                {
                    float angle = i * (360f / ringPoints);
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * ringRadius;
                    Vector3 position = center + offset;
                    
                    // Adjust height based on terrain
                    if (Physics.Raycast(new Vector3(position.x, 1000, position.z), Vector3.down, out RaycastHit hit, 2000f))
                    {
                        position.y = hit.point.y + 15f;
                    }
                    else
                    {
                        position.y = center.y + 15f;
                    }
                    
                    // Create waypoint
                    GameObject point = new GameObject($"SearchPoint_{r}_{i}");
                    point.transform.parent = container.transform;
                    point.transform.position = position;
                    points.Add(point.transform);
                }
            }
            
            return points;
        }
        
        // NEW METHOD: Resets all drones to search mode
        private void ResetAllDronesToSearch()
        {
            Debug.Log("Resetting all drones to search mode");
            
            // Clear attacking drones list
            attackingDrones.Clear();
            
            // Reassign individual search areas
            AssignIndividualSearchAreas();
        }
        
        private void AssignIndividualSearchAreas()
        {
            if (searchPoints.Count == 0) 
            {
                Debug.LogWarning("No search points available - regenerating");
                GenerateSearchPoints();
                if (searchPoints.Count == 0) return;
            }
            
            // For individual search, divide search points among drones
            List<GameObject> activeDrones = GetActiveDrones();
            if (activeDrones.Count == 0) return;
            
            // Use a balanced approach to distribute points
            int basePointsPerDrone = searchPoints.Count / activeDrones.Count;
            int remainingPoints = searchPoints.Count % activeDrones.Count;
            
            for (int droneIndex = 0; droneIndex < activeDrones.Count; droneIndex++)
            {
                GameObject drone = activeDrones[droneIndex];
                DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                
                if (missionSystem == null) continue;
                
                // Calculate how many points this drone gets
                int dronePointCount = basePointsPerDrone;
                if (droneIndex < remainingPoints) dronePointCount++;
                
                // Calculate starting index
                int startPointIndex = (droneIndex < remainingPoints) 
                    ? droneIndex * (basePointsPerDrone + 1)
                    : (remainingPoints * (basePointsPerDrone + 1)) + ((droneIndex - remainingPoints) * basePointsPerDrone);
                
                int endPointIndex = startPointIndex + dronePointCount;
                
                // Create waypoints container
                List<Transform> waypoints = new List<Transform>();
                GameObject waypointsContainer = new GameObject("Waypoints_" + drone.name);
                
                Debug.Log($"Assigning {dronePointCount} points to drone {drone.name} (index {droneIndex})");
                
                // Assign points to this drone
                for (int i = startPointIndex; i < endPointIndex; i++)
                {
                    if (i < searchPoints.Count)
                    {
                        GameObject wp = new GameObject("WP_" + i);
                        wp.transform.parent = waypointsContainer.transform;
                        wp.transform.position = searchPoints[i];
                        waypoints.Add(wp.transform);
                    }
                }
                
                // If we're using ACO, add pheromone-influenced points
                if (useACO && pheromoneGrid.Count > 0)
                {
                    AddACOInfluencedPoints(waypoints, waypointsContainer.transform, 3);
                }
                
                // Assign waypoints to drone
                missionSystem.AssignPatrolPoints(waypoints);
                missionSystem.ChangeState(DroneMissionState.Patrolling);
                
                DroneIdentifier identifier = drone.GetComponent<DroneIdentifier>();
                if (identifier != null)
                {
                    identifier.searchAreaIndex = droneIndex;
                }
            }
        }
        
        private void AddACOInfluencedPoints(List<Transform> waypoints, Transform parent, int count)
        {
            // Find cells with highest pheromone levels
            List<KeyValuePair<Vector2Int, float>> sortedPheromones = new List<KeyValuePair<Vector2Int, float>>(pheromoneGrid);
            
            // Sort by pheromone strength (descending)
            sortedPheromones.Sort((a, b) => b.Value.CompareTo(a.Value));
            
            // Add top N pheromone points
            int added = 0;
            foreach (var pheromone in sortedPheromones)
            {
                if (added >= count) break;
                
                // Convert grid cell to world position
                Vector3 worldPos = GridToWorld(pheromone.Key);
                
                // Adjust height
                if (Physics.Raycast(worldPos + Vector3.up * 1000, Vector3.down, out RaycastHit hit, 2000f))
                {
                    worldPos.y = hit.point.y + 15f;
                }
                
                // Create waypoint
                GameObject wp = new GameObject("WP_Pheromone_" + added);
                wp.transform.parent = parent;
                wp.transform.position = worldPos;
                waypoints.Add(wp.transform);
                
                added++;
            }
        }
        
        private void UpdatePheromones()
        {
            // Decay all pheromones
            List<Vector2Int> cells = new List<Vector2Int>(pheromoneGrid.Keys);
            
            foreach (Vector2Int cell in cells)
            {
                pheromoneGrid[cell] -= pheromoneDecayRate * Time.deltaTime;
                
                // Remove if too weak
                if (pheromoneGrid[cell] <= 0.01f)
                {
                    pheromoneGrid.Remove(cell);
                }
            }
            
            // Add new pheromones from each drone
            foreach (GameObject drone in GetActiveDrones())
            {
                DroneIdentifier identifier = drone.GetComponent<DroneIdentifier>();
                
                if (identifier != null && identifier.isSearching)
                {
                    // Deposit weak pheromone to mark searched area
                    DepositPheromone(drone.transform.position, 0.1f);
                    
                    // If tank is detected, deposit strong pheromone
                    DroneTargetTracker tracker = drone.GetComponent<DroneTargetTracker>();
                    if (tracker != null && tracker.targetDetected)
                    {
                        DepositPheromone(tracker.lastKnownTargetPosition, pheromoneStrength * 2f);
                    }
                }
            }
            
            // If tank is found, maintain strong pheromone at its position
            if (tankFound && detectedTarget != null)
            {
                DepositPheromone(detectedTarget.position, pheromoneStrength * 3f);
            }
        }
        
        public void DepositPheromone(Vector3 worldPosition, float strength)
        {
            Vector2Int cell = WorldToGrid(worldPosition);

            // Create a gradient of pheromones around the deposit point for smoother following
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    Vector2Int neighborCell = new Vector2Int(cell.x + x, cell.y + z);
                    float distance = Mathf.Sqrt(x*x + z*z);
                    float neighborStrength = strength * Mathf.Max(0, 1f - distance/1.5f);

                    if (neighborStrength > 0.01f)
                    {
                        if (pheromoneGrid.ContainsKey(neighborCell))
                        {
                            pheromoneGrid[neighborCell] = Mathf.Max(pheromoneGrid[neighborCell], neighborStrength);
                        }
                        else
                        {
                            pheromoneGrid[neighborCell] = neighborStrength;
                        }
                    }
                }
            }
        }

        private Vector2Int WorldToGrid(Vector3 worldPos)
        {
            int x = Mathf.FloorToInt((worldPos.x - gridOrigin.x) / gridCellSize);
            int z = Mathf.FloorToInt((worldPos.z - gridOrigin.z) / gridCellSize);
            return new Vector2Int(x, z);
        }

        private Vector3 GridToWorld(Vector2Int cell)
        {
            float x = cell.x * gridCellSize + gridOrigin.x + gridCellSize/2;
            float z = cell.y * gridCellSize + gridOrigin.z + gridCellSize/2;
            return new Vector3(x, 0, z);
        }

        private List<GameObject> GetActiveDrones()
        {
            List<GameObject> active = new List<GameObject>();

            foreach (GameObject drone in drones)
            {
                if (drone != null)
                {
                    DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                    if (missionSystem == null || missionSystem.currentState != DroneMissionState.Disabled)
                    {
                        active.Add(drone);
                    }
                }
            }

            return active;
        }
        
        private void DirectSwarmToAttack()
        {
            if (targetToHunt == null) return;
            
            foreach (GameObject drone in drones)
            {
                if (drone == null) continue;
                
                DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                
                if (missionSystem != null && 
                    missionSystem.currentState != DroneMissionState.Attacking && 
                    missionSystem.currentState != DroneMissionState.Disabled)
                {
                    missionSystem.ForceAttackTarget(targetToHunt);
                    
                    // Generate ACO path to target for this drone
                    DroneACOSystem acoSystem = drone.GetComponent<DroneACOSystem>();
                    if (acoSystem != null)
                    {
                        StartCoroutine(GeneratePathToTarget(drone, acoSystem));
                    }
                }
            }
        }
        
        private IEnumerator GeneratePathToTarget(GameObject drone, DroneACOSystem acoSystem)
        {
            // Wait a short time to stagger path generation
            yield return new WaitForSeconds(Random.Range(0f, 0.5f));
            
            // Generate path using ACO
            List<Vector3> path = acoSystem.GenerateACOPath(drone.transform.position, lastKnownTankPosition);
            
            // Display path generation in log
            Debug.Log($"Generated ACO path for {drone.name} with {path.Count} points to reach tank");
        }
        
        private void EnsureSearchPointsInBounds()
        {
            if (searchPoints.Count == 0) return;

            Debug.Log("Ensuring all search points are within valid search area");

            // Get the NoFlyZone layer from one of our drones if available
            LayerMask noFlyZoneLayer = 0;

            if (drones.Count > 0 && drones[0] != null)
            {
                ForestPathManager pathManager = drones[0].GetComponent<ForestPathManager>();
                if (pathManager != null)
                {
                    noFlyZoneLayer = pathManager.noFlyZoneLayer;
                }
            }

            // If we couldn't get the layer, try to find it by name
            if (noFlyZoneLayer == 0)
            {
                noFlyZoneLayer = LayerMask.GetMask("NoFlyZone");
            }

            // If still no layer found, we can't check
            if (noFlyZoneLayer == 0)
            {
                Debug.LogWarning("Could not determine NoFlyZone layer - search points may be outside bounds");
                return;
            }

            // The center point of our search area
            Vector3 centerPoint = (baseLocation != null) ? baseLocation.position : transform.position;

            // Validate and adjust each search point
            for (int i = 0; i < searchPoints.Count; i++)
            {
                Vector3 point = searchPoints[i];

                // Check if this point is in a NoFlyZone
                if (Physics.CheckSphere(point, 2.0f, noFlyZoneLayer))
                {
                    // Point is in NoFlyZone - adjust it toward center
                    Vector3 dirToCenter = (centerPoint - point).normalized;

                    // Determine how far we need to move to get back inside bounds
                    float maxDistance = searchAreaRadius * 0.5f; // Maximum distance we'll try
                    bool foundValidPoint = false;

                    // Try a series of points moving toward center
                    for (float distance = 5f; distance <= maxDistance; distance += 5f)
                    {
                        Vector3 adjustedPoint = point + (dirToCenter * distance);

                        // Check if this point is valid
                        if (!Physics.CheckSphere(adjustedPoint, 2.0f, noFlyZoneLayer))
                        {
                            // Adjust height based on terrain
                            if (Physics.Raycast(adjustedPoint + Vector3.up * 1000, Vector3.down, out RaycastHit hit, 2000f))
                            {
                                adjustedPoint.y = hit.point.y + 15f;
                            }
                            else
                            {
                                adjustedPoint.y = centerPoint.y + 15f;
                            }

                            // Replace with valid point
                            searchPoints[i] = adjustedPoint;
                            foundValidPoint = true;
                            break;
                        }
                    }

                    // If we couldn't find a valid point, just move it 1/3 of the way toward center
                    if (!foundValidPoint)
                    {
                        Vector3 emergencyPoint = Vector3.Lerp(point, centerPoint, 0.33f);

                        // Adjust height
                        if (Physics.Raycast(emergencyPoint + Vector3.up * 1000, Vector3.down, out RaycastHit hit, 2000f))
                        {
                            emergencyPoint.y = hit.point.y + 15f;
                        }
                        else
                        {
                            emergencyPoint.y = centerPoint.y + 15f;
                        }

                        searchPoints[i] = emergencyPoint;
                        Debug.LogWarning($"Could not find valid search point - using emergency fallback point");
                    }
                }
            }

            Debug.Log($"Validated {searchPoints.Count} search points");
        }

        private void GenerateSearchPoints()
        {
            Debug.Log("Generating search points for drone swarm");
            searchPoints.Clear();

            // Determine search center
            Vector3 searchCenter = (baseLocation != null) ? baseLocation.position : transform.position;

            if (useTargetedSearch && targetToHunt != null)
            {
                // Generate points in a cone-shaped area pointing toward the target
                GenerateTargetedSearchPattern(searchCenter);
            }
            else
            {
                // Generate points in a spiral pattern
                GenerateSpiralSearchPattern(searchCenter);
            }

            // Ensure all generated search points are within bounds
            EnsureSearchPointsInBounds();
        }

        private void GenerateTargetedSearchPattern(Vector3 searchCenter)
        {
            if (targetToHunt == null)
            {
                // Fallback to spiral if no target
                GenerateSpiralSearchPattern(searchCenter);
                return;
            }

            Debug.Log("Generating targeted search pattern toward target");

            // Direction to target
            Vector3 targetDirection = (targetToHunt.position - searchCenter).normalized;
            targetDirection.y = 0; // Flatten for XZ plane

            // Number of points to generate based on search area
            int totalPoints = Mathf.Max(20, Mathf.FloorToInt(searchAreaRadius / searchPointSpacing) * 4);

            // Generate points
            for (int i = 0; i < totalPoints; i++)
            {
                // Calculate distance from center (further distances have more points)
                float distanceRatio = (float)i / totalPoints;
                float distance = searchAreaRadius * (0.1f + distanceRatio * 0.9f);

                // Calculate angle (narrower angles for further distances)
                float angleBias = Mathf.Lerp(searchConeAngle, searchConeAngle * 0.6f, searchTightness * distanceRatio);
                float angle = Random.Range(-angleBias, angleBias);

                // Calculate position
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * targetDirection;
                Vector3 position = searchCenter + direction * distance;

                // Set appropriate height
                if (Physics.Raycast(new Vector3(position.x, 1000, position.z), Vector3.down, out RaycastHit hit, 2000f))
                {
                    position.y = hit.point.y + searchPointSpacing;
                }
                else
                {
                    position.y = searchCenter.y + searchPointSpacing;
                }

                // Add to list
                searchPoints.Add(position);
            }

            Debug.Log($"Generated {searchPoints.Count} targeted search points");
        }

        private void GenerateSpiralSearchPattern(Vector3 searchCenter)
        {
            Debug.Log("Generating spiral search pattern");

            float spiralSpacing = searchPointSpacing;
            float angleStep = 30f;

            // Calculate how many full rotations we need based on the search radius
            int numRotations = Mathf.CeilToInt(searchAreaRadius / (spiralSpacing * 2f));

            // Create spiral pattern
            for (int rotation = 0; rotation < numRotations; rotation++)
            {
                float radius = spiralSpacing * rotation;

                // Calculate how many points to place on this rotation
                float circumference = 2f * Mathf.PI * radius;
                int numPoints = Mathf.Max(1, Mathf.FloorToInt(circumference / spiralSpacing));

                // Add points around this rotation
                for (int i = 0; i < numPoints; i++)
                {
                    float angle = (i * 360f / numPoints);

                    // Calculate position
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;
                    Vector3 position = searchCenter + offset;

                    // Set appropriate height
                    if (Physics.Raycast(new Vector3(position.x, 1000, position.z), Vector3.down, out RaycastHit hit, 2000f))
                    {
                        position.y = hit.point.y + searchPointSpacing;
                    }
                    else
                    {
                        position.y = searchCenter.y + searchPointSpacing;
                    }

                    // Add to list
                    searchPoints.Add(position);
                }
            }

            Debug.Log($"Generated {searchPoints.Count} spiral search points");
        }

        private bool AreAllDronesDisabled()
        {
            foreach (GameObject drone in drones)
            {
                if (drone != null)
                {
                    DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
                    if (missionSystem != null && missionSystem.currentState != DroneMissionState.Disabled)
                    {
                        return false; // Found at least one active drone
                    }
                }
            }

            return true; // All drones are either destroyed or disabled
        }

        void OnDrawGizmos()
        {
            // Determine center for visualization
            Vector3 centerPos = (baseLocation != null) ? baseLocation.position : transform.position;

            // Draw search area radius
            Gizmos.color = new Color(0, 1, 0, 0.1f);
            Gizmos.DrawWireSphere(centerPos, searchAreaRadius);

            // Draw attack formation spaces
            if (Application.isPlaying && tankFound && detectedTarget != null)
            {
                // Draw attack formation circle
                Gizmos.color = new Color(1, 0, 0, 0.3f);
                Gizmos.DrawWireSphere(detectedTarget.position, attackFormationSpacing);
                
                // Draw attack positions
                for (int i = 0; i < initialAttackWaveSize; i++)
                {
                    Vector3 pos = CalculateAttackFormationPosition(i, detectedTarget.position);
                    Gizmos.DrawSphere(pos, 1f);
                    
                    // Draw line from position to target
                    Gizmos.DrawLine(pos, detectedTarget.position);
                }
            }

            // Draw direction to target for targeted search
            if (useTargetedSearch && targetToHunt != null)
            {
                Vector3 targetDir = (targetToHunt.position - centerPos).normalized;
                targetDir.y = 0; // Flatten for XZ visualization

                // Draw main direction line
                Gizmos.color = Color.blue;
                Gizmos.DrawRay(centerPos, targetDir * searchAreaRadius);

                // Draw cone boundaries
                float halfAngle = searchConeAngle * 0.5f;
                Vector3 leftDir = Quaternion.AngleAxis(-halfAngle, Vector3.up) * targetDir;
                Vector3 rightDir = Quaternion.AngleAxis(halfAngle, Vector3.up) * targetDir;

                Gizmos.color = new Color(0, 0.5f, 1, 0.3f);
                Gizmos.DrawRay(centerPos, leftDir * searchAreaRadius);
                Gizmos.DrawRay(centerPos, rightDir * searchAreaRadius);

                // Draw arc segments to visualize the cone
                int segments = 20;
                float angleStep = searchConeAngle / segments;
                Vector3 prevDir = leftDir;

                for (int i = 1; i <= segments; i++)
                {
                    float angle = -halfAngle + (i * angleStep);
                    Vector3 nextDir = Quaternion.AngleAxis(angle, Vector3.up) * targetDir;

                    // Draw at half radius and full radius
                    Gizmos.DrawLine(
                        centerPos + prevDir * (searchAreaRadius * 0.5f),
                        centerPos + nextDir * (searchAreaRadius * 0.5f)
                    );

                    Gizmos.DrawLine(
                        centerPos + prevDir * searchAreaRadius,
                        centerPos + nextDir * searchAreaRadius
                    );

                    prevDir = nextDir;
                }
            }

            // Draw search points if they exist
            if (Application.isPlaying && searchPoints.Count > 0)
            {
                Gizmos.color = new Color(0, 0.5f, 1, 0.5f);
                foreach (Vector3 point in searchPoints)
                {
                    Gizmos.DrawSphere(point, 1f);
                }
            }

            // Draw pheromone grid
            if (Application.isPlaying && pheromoneGrid.Count > 0 && useACO)
            {
                foreach (var pheromone in pheromoneGrid)
                {
                    Vector3 pos = GridToWorld(pheromone.Key);

                    // Adjust alpha based on pheromone strength
                    float alpha = Mathf.Clamp01(pheromone.Value * 0.2f);
                    Gizmos.color = new Color(1, 0.5f, 0, alpha);

                    // Adjust size based on pheromone strength
                    float size = 0.5f + pheromone.Value * 0.5f;
                    Gizmos.DrawCube(new Vector3(pos.x, 2f, pos.z), new Vector3(size, 0.1f, size));
                }
                
                // Highlight strongest pheromones
                List<KeyValuePair<Vector2Int, float>> sortedPheromones = new List<KeyValuePair<Vector2Int, float>>(pheromoneGrid);
                sortedPheromones.Sort((a, b) => b.Value.CompareTo(a.Value));
                
                int top = Mathf.Min(5, sortedPheromones.Count);
                for (int i = 0; i < top; i++)
                {
                    Vector3 pos = GridToWorld(sortedPheromones[i].Key);
                    float strength = sortedPheromones[i].Value;
                    
                    Gizmos.color = new Color(1, 0, 0, 0.8f);
                    Gizmos.DrawSphere(new Vector3(pos.x, 3f, pos.z), 1f + (strength * 0.2f));
                }
            }

            // Draw flock center
            if (Application.isPlaying && flockCenter != null)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(flockCenter.position, 2f);
            }
            
            // Draw drone connections and attack lines
            if (Application.isPlaying && improvedTargetSharing)
            {
                // Draw attack wave connections
                Gizmos.color = Color.red;
                
                foreach (GameObject drone in attackingDrones)
                {
                    if (drone == null) continue;
                    
                    if (detectedTarget != null)
                    {
                        // Draw line from drone to target
                        Gizmos.DrawLine(drone.transform.position, detectedTarget.position);
                    }
                }
            }
        }
    }
}