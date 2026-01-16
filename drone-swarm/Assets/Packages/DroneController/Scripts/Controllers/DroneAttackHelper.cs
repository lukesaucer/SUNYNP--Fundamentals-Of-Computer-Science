using UnityEngine;
using DroneController;

/// <summary>
/// Debug helper component for manually controlling drone attacks and testing.
/// Provides keyboard shortcuts for forcing attacks and explosions during development.
///
/// System Overview:
/// This component serves two purposes:
/// 1. Debug Controls: Keyboard shortcuts for testing attack behavior
/// 2. Automatic Detection: Periodic scanning for nearby targets (optional)
///
/// Keyboard Controls:
///   F - Force attack on nearest tank within detection radius
///   X - Force immediate explosion (for testing)
///   Z - Toggle automatic detection on/off
///
/// Automatic Detection Flow (when enabled):
///   ┌─────────────────────┐     ┌─────────────────────┐     ┌───────────────┐
///   │  Every 0.5 seconds  │────▶│  Find nearest tank  │────▶│ Force attack  │
///   │  (detectionInterval)│     │  within attackDist  │     │ if found      │
///   └─────────────────────┘     └─────────────────────┘     └───────────────┘
///                                                                  │
///                                           ┌──────────────────────┘
///                                           ▼
///                                 ┌───────────────────────┐
///                                 │  While attacking:     │
///                                 │  Check explosion dist │
///                                 │  (force explode if    │
///                                 │  distance <= 5m)      │
///                                 └───────────────────────┘
///
/// Dependencies:
/// - DroneTargetTracker: For target assignment
/// - DroneMissionSystem: For state transitions
/// - DroneExplosionController: For explosion triggering
/// - DroneAIController: For movement targeting
///
/// See Also: DroneMissionSystem (state machine), DroneExplosionController (explosion)
/// </summary>
public class DroneAttackHelper : MonoBehaviour
{
    // ============================================================
    // SECTION: Tank Detection Configuration
    // Purpose: Define what targets to look for and how often
    // ============================================================

    /// <summary>
    /// Tag to search for when finding attack targets.
    /// Default: "LeopardTank" for enemy vehicles.
    /// </summary>
    [Header("Tank Detection")]
    public string targetTag = "LeopardTank";

    /// <summary>
    /// Time between automatic detection scans (seconds).
    /// Lower = more responsive but higher CPU cost.
    /// Range: 0.1-2.0 | Default: 0.5s
    /// </summary>
    public float detectionInterval = 0.5f;

    /// <summary>
    /// Maximum range for finding targets (meters).
    /// Range: 20-200 | Default: 50m
    /// </summary>
    public float detectionRadius = 50f;

    /// <summary>
    /// If true, automatically scans for and attacks nearby targets.
    /// Toggle with Z key during runtime.
    /// </summary>
    public bool automaticDetection = true;

    // ============================================================
    // SECTION: Attack Behavior
    // Purpose: Define distance thresholds for attack states
    // ============================================================

    /// <summary>
    /// Distance at which automatic attack is initiated (meters).
    /// Only targets closer than this distance will be auto-attacked.
    /// Range: 10-100 | Default: 20m
    /// </summary>
    [Header("Attack Settings")]
    public float attackDistance = 20f;

    /// <summary>
    /// Distance at which explosion is forced during attack (meters).
    /// When drone gets this close to target, Explode() is called.
    /// Range: 2-10 | Default: 5m
    /// </summary>
    public float explosionDistance = 5f;

    // ============================================================
    // SECTION: Debug Keyboard Controls
    // Purpose: Define keyboard shortcuts for testing
    // ============================================================

    /// <summary>Key to force attack on nearest tank. Default: F</summary>
    [Header("Debug Controls")]
    public KeyCode forceAttackKey = KeyCode.F;

    /// <summary>Key to force immediate explosion. Default: X</summary>
    public KeyCode forceExplosionKey = KeyCode.X;

    /// <summary>Key to toggle automatic detection. Default: Z</summary>
    public KeyCode toggleAutoDetectionKey = KeyCode.Z;

    // ============================================================
    // SECTION: Component References
    // Purpose: Cache references to required drone components
    // ============================================================

    /// <summary>Reference to target detection component.</summary>
    private DroneTargetTracker targetTracker;

    /// <summary>Reference to mission state machine.</summary>
    private DroneMissionSystem missionSystem;

    /// <summary>Reference to explosion controller.</summary>
    private DroneExplosionController explosionController;

    /// <summary>Reference to AI navigation controller.</summary>
    private DroneAIController aiController;

    /// <summary>Time of last automatic detection scan.</summary>
    private float lastDetectionTime = 0f;

    // ============================================================
    // SECTION: Unity Lifecycle
    // Purpose: Initialize component references and handle input
    // ============================================================

    /// <summary>
    /// Initializes component references and logs available controls.
    /// </summary>
    void Start()
    {
        // Get references
        targetTracker = GetComponent<DroneTargetTracker>();
        missionSystem = GetComponent<DroneMissionSystem>();
        explosionController = GetComponent<DroneExplosionController>();
        aiController = GetComponent<DroneAIController>();

        Debug.Log("DroneAttackHelper active! Press F to attack nearest tank, X to force explosion, Z to toggle auto-detection");

        if (targetTracker == null || missionSystem == null || explosionController == null)
        {
            Debug.LogError("Missing required components on drone! This helper won't function properly.");
        }
    }

    /// <summary>
    /// Handles keyboard input and periodic automatic detection.
    ///
    /// Input Handling:
    /// - F key: FindAndAttackNearestTank()
    /// - X key: ForceExplosion()
    /// - Z key: Toggle automaticDetection
    ///
    /// Automatic Detection (when enabled):
    /// - Every detectionInterval seconds, scans for targets
    /// - If not attacking: Look for targets within attackDistance
    /// - If attacking: Check if within explosionDistance to trigger explosion
    /// </summary>
    void Update()
    {
        // Check keyboard inputs
        if (Input.GetKeyDown(forceAttackKey))
        {
            FindAndAttackNearestTank();
        }
        
        if (Input.GetKeyDown(forceExplosionKey))
        {
            ForceExplosion();
        }
        
        if (Input.GetKeyDown(toggleAutoDetectionKey))
        {
            automaticDetection = !automaticDetection;
            Debug.Log($"Automatic detection {(automaticDetection ? "enabled" : "disabled")}");
        }
        
        // Periodic tank detection (if enabled)
        if (automaticDetection && Time.time - lastDetectionTime > detectionInterval)
        {
            lastDetectionTime = Time.time;
            
            // Check if we're in attacking state and have a valid target
            bool alreadyAttacking = (missionSystem.currentState == DroneMissionState.Attacking && 
                                    targetTracker.currentTarget != null);
            
            // Only look for new targets if we're not already attacking
            if (!alreadyAttacking)
            {
                FindAndAttackNearestTank(attackDistance);
            }
            else
            {
                // If already attacking, check if we're close enough to explode
                float distanceToTarget = Vector3.Distance(transform.position, 
                                                         targetTracker.currentTarget.position);
                
                if (distanceToTarget <= explosionDistance)
                {
                    ForceExplosion();
                }
            }
        }
    }

    // ============================================================
    // SECTION: Public API
    // Purpose: Methods for forcing attacks and explosions
    // ============================================================

    /// <summary>
    /// Finds the nearest tank within detection radius and initiates attack.
    ///
    /// Algorithm:
    /// 1. Find all GameObjects with targetTag
    /// 2. Filter to those within detectionRadius
    /// 3. Select closest one within maxDistance
    /// 4. Call ForceAttackOnTarget()
    /// </summary>
    /// <param name="maxDistance">Maximum distance for attack (default: unlimited)</param>
    public void FindAndAttackNearestTank(float maxDistance = float.MaxValue)
    {
        // Find all tanks in the scene
        GameObject[] tanks = GameObject.FindGameObjectsWithTag(targetTag);

        if (tanks.Length == 0)
        {
            Debug.LogWarning($"No objects with tag {targetTag} found in scene!");
            return;
        }

        // Find the nearest tank within detection radius
        Transform nearestTank = null;
        float nearestDistance = float.MaxValue;

        foreach (GameObject tank in tanks)
        {
            float distance = Vector3.Distance(transform.position, tank.transform.position);

            if (distance < nearestDistance && distance <= detectionRadius)
            {
                nearestDistance = distance;
                nearestTank = tank.transform;
            }
        }

        if (nearestTank != null && nearestDistance <= maxDistance)
        {
            Debug.Log($"Found nearest tank: {nearestTank.name} at distance {nearestDistance:F1}m");
            ForceAttackOnTarget(nearestTank);
        }
        else if (nearestTank != null)
        {
            Debug.Log($"Nearest tank {nearestTank.name} is {nearestDistance:F1}m away (beyond attack distance)");
        }
    }

    /// <summary>
    /// Forces attack on a specific target by configuring all attack components.
    ///
    /// Configuration Steps:
    /// 1. Assign target to DroneTargetTracker
    /// 2. Set target for DroneAIController navigation
    /// 3. Configure DroneExplosionController with target
    /// 4. Force DroneMissionSystem to Attacking state
    /// </summary>
    /// <param name="target">Target to attack</param>
    public void ForceAttackOnTarget(Transform target)
    {
        if (target == null)
        {
            Debug.LogWarning("Cannot attack null target!");
            return;
        }

        Debug.Log($"Forcing attack on target: {target.name}");

        // First, set up target tracker
        if (targetTracker != null)
        {
            targetTracker.AssignTarget(target);
        }

        // Then set AI controller target
        if (aiController != null)
        {
            aiController.SetTarget(target);
        }

        // Configure explosion controller
        if (explosionController != null)
        {
            explosionController.targetToExplodeAt = target;
            explosionController.explodeOnTargetReach = true;
        }

        // Force attack state using the proper method
        if (missionSystem != null)
        {
            missionSystem.ForceAttackState();
        }
    }

    /// <summary>
    /// Forces immediate explosion regardless of target distance.
    /// Useful for testing explosion effects.
    /// </summary>
    public void ForceExplosion()
    {
        if (explosionController != null)
        {
            Debug.Log("Forcing explosion!");
            explosionController.Explode();
        }
        else
        {
            Debug.LogError("No explosion controller found!");
        }
    }

    // ============================================================
    // SECTION: Debug Visualization
    // Purpose: Draw gizmos showing detection and attack ranges
    // ============================================================

    /// <summary>
    /// Draws detection, attack, and explosion distance spheres in Scene view.
    ///
    /// Visualization:
    /// - Red (outer): Detection radius - maximum scan range
    /// - Orange (middle): Attack distance - auto-attack threshold
    /// - Red (inner): Explosion distance - forced explosion threshold
    /// </summary>
    void OnDrawGizmos()
    {
        // Draw detection radius
        Gizmos.color = new Color(1, 0, 0, 0.2f);
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
        
        // Draw attack distance
        Gizmos.color = new Color(1, 0.6f, 0, 0.3f);
        Gizmos.DrawWireSphere(transform.position, attackDistance);
        
        // Draw explosion distance
        Gizmos.color = new Color(1, 0, 0, 0.4f);
        Gizmos.DrawWireSphere(transform.position, explosionDistance);
    }
}