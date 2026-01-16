using UnityEngine;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Identifies individual drones within the swarm and tracks their state.
    /// Automatically added to each drone by DroneSwarmManager during spawning.
    ///
    /// System Overview:
    /// This component serves as the "identity card" for each drone in the swarm.
    /// It provides:
    /// - Unique drone ID for identification and coordination
    /// - Reference back to the SwarmManager
    /// - Search state tracking (which area assigned, found target?)
    /// - ACO pheromone deposit triggering
    ///
    /// Pheromone Integration:
    /// When ACO is enabled, this component handles periodic pheromone deposits:
    /// - While searching: Deposits every pheromoneDepositInterval seconds
    /// - On target detection: Deposits strong pheromone (3× strength)
    /// - On attack state: Deposits enhanced pheromone (2× strength)
    ///
    /// Dependencies:
    /// - DroneSwarmManager: Parent swarm controller
    /// - DroneTargetTracker: For target detection events
    /// - DroneMissionSystem: For state change events
    ///
    /// See Also: DroneSwarmManager (spawns this), DroneACOSystem (uses pheromones)
    /// </summary>
    public class DroneIdentifier : MonoBehaviour
    {
        // ============================================================
        // SECTION: Identification
        // Purpose: Unique ID and swarm reference
        // ============================================================

        /// <summary>
        /// Unique identifier for this drone within the swarm.
        /// Assigned by DroneSwarmManager during spawning (0 to swarmSize-1).
        /// </summary>
        public int droneId = 0;

        /// <summary>Reference to the DroneSwarmManager that spawned this drone.</summary>
        public DroneSwarmManager swarmManager;

        // ============================================================
        // SECTION: Search State Tracking
        // Purpose: Track assigned search areas and target discovery
        // ============================================================

        /// <summary>Index of assigned search area (for coordinated search patterns).</summary>
        public int searchAreaIndex = 0;

        /// <summary>True when drone is in Searching or Patrolling state.</summary>
        public bool isSearching = false;

        /// <summary>True when drone has detected a target.</summary>
        public bool hasFoundTarget = false;

        /// <summary>Time of last ACO pheromone deposit.</summary>
        public float lastPheromoneDepositTime = 0f;

        /// <summary>
        /// Interval between pheromone deposits while searching (seconds).
        /// Range: 1-5 | Default: 2s
        /// </summary>
        public float pheromoneDepositInterval = 2f;

        // ============================================================
        // SECTION: Movement Variation
        // Purpose: Add uniqueness to drone behavior
        // ============================================================

        /// <summary>Base maximum speed for this drone (m/s).</summary>
        public float maxSpeed = 15f;

        /// <summary>
        /// Random variation applied to speed (±speedVariation/10).
        /// WHY: Prevents perfect synchronization across swarm.
        /// </summary>
        public float speedVariation = 2f;

        // ============================================================
        // SECTION: Component References
        // ============================================================

        /// <summary>Reference to target tracker for event subscription.</summary>
        private DroneTargetTracker targetTracker;

        /// <summary>Reference to mission system for state changes.</summary>
        private DroneMissionSystem missionSystem;

        /// <summary>Reference to movement controller.</summary>
        private DroneMovement droneMovement;

        // ============================================================
        // SECTION: Unity Lifecycle
        // Purpose: Initialize references and subscribe to events
        // ============================================================

        /// <summary>
        /// Initializes component references and subscribes to events.
        /// Applies speed variation for natural swarm behavior.
        /// </summary>
        void Start()
        {
            // Get references
            targetTracker = GetComponent<DroneTargetTracker>();
            missionSystem = GetComponent<DroneMissionSystem>();
            droneMovement = GetComponent<DroneMovement>();

            // Randomize speeds slightly to prevent perfect synchronization
            // WHY: Identical speeds cause drones to move in lockstep, which looks unnatural
            if (droneMovement != null)
            {
                float speedFactor = 1f + Random.Range(-speedVariation, speedVariation) / 10f;
                // Speed factor prepared for custom speed parameter if added
            }

            // Subscribe to mission state changes
            if (missionSystem != null)
            {
                missionSystem.OnMissionStateChanged += OnMissionStateChanged;
            }

            // Subscribe to target detection events
            if (targetTracker != null)
            {
                targetTracker.OnTargetDetected += OnTargetDetected;
                targetTracker.OnTargetLost += OnTargetLost;
            }
        }

        /// <summary>
        /// Updates search state and handles periodic pheromone deposits.
        ///
        /// Pheromone Deposit Logic:
        /// - Only deposits when ACO is enabled and drone is searching
        /// - Deposits every pheromoneDepositInterval seconds
        /// - Uses 0.1 strength for regular search deposits
        /// </summary>
        void Update()
        {
            // Update search state
            if (missionSystem != null)
            {
                isSearching = (missionSystem.currentState == DroneMissionState.Patrolling || 
                               missionSystem.currentState == DroneMissionState.Searching);
            }
            
            // Handle pheromone deposits if using ACO
            if (swarmManager != null && swarmManager.useACO && isSearching)
            {
                if (Time.time - lastPheromoneDepositTime >= pheromoneDepositInterval)
                {
                    swarmManager.DepositPheromone(transform.position, 0.1f);
                    lastPheromoneDepositTime = Time.time;
                }
            }
        }

        // ============================================================
        // SECTION: Event Handlers
        // Purpose: Respond to mission and target events with pheromone deposits
        // ============================================================

        /// <summary>
        /// Handles mission state changes by depositing enhanced pheromones on attack.
        /// Deposits 2× strength pheromone when entering attack state.
        /// </summary>
        void OnMissionStateChanged(DroneMissionState oldState, DroneMissionState newState)
        {
            // When drone enters attack state, deposit strong pheromone
            // WHY: Attracts other drones to attack location via ACO
            if (newState == DroneMissionState.Attacking && swarmManager != null)
            {
                swarmManager.DepositPheromone(transform.position, swarmManager.pheromoneStrength * 2f);
            }
        }

        /// <summary>
        /// Handles target detection by depositing strong pheromone at target position.
        /// Deposits 3× strength pheromone to strongly attract other drones.
        /// </summary>
        void OnTargetDetected(Transform target, Vector3 position)
        {
            hasFoundTarget = true;
            
            // Deposit strong pheromone at target position
            if (swarmManager != null && swarmManager.useACO)
            {
                swarmManager.DepositPheromone(position, swarmManager.pheromoneStrength * 3f);
            }
        }

        /// <summary>
        /// Handles target loss by clearing the found target flag.
        /// </summary>
        void OnTargetLost(Transform target, Vector3 position)
        {
            hasFoundTarget = false;
        }

        /// <summary>
        /// Unsubscribes from all events to prevent memory leaks.
        /// </summary>
        void OnDestroy()
        {
            // Unsubscribe from events
            if (missionSystem != null)
            {
                missionSystem.OnMissionStateChanged -= OnMissionStateChanged;
            }
            
            if (targetTracker != null)
            {
                targetTracker.OnTargetDetected -= OnTargetDetected;
                targetTracker.OnTargetLost -= OnTargetLost;
            }
        }
    }
}