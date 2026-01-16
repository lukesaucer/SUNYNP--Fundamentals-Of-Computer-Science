using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Manages sequential waypoint navigation for scripted drone flight paths.
    ///
    /// System Overview:
    /// Provides a simple, designer-friendly waypoint system for creating
    /// pre-defined flight paths. Useful for:
    /// - Patrol routes (with optional looping)
    /// - Scripted attack runs with designated explosion points
    /// - Cinematic flight sequences
    /// - Testing/debugging specific navigation paths
    ///
    /// Waypoint Features:
    /// - Wait times at each waypoint (for surveillance, timing coordination)
    /// - Explosion trigger points (for attack run endpoints)
    /// - Loop support for continuous patrol patterns
    /// - Auto-start option for immediate navigation on spawn
    ///
    /// Dependencies:
    /// - Requires DroneAIController for actual movement execution
    /// - Optional DroneExplosionController for explosion point handling
    ///
    /// See Also: DroneMissionSystem for AI-driven navigation, AutoPatrolSystem for generated routes
    /// </summary>
    [RequireComponent(typeof(DroneAIController))]
    public class DroneWaypointSystem : MonoBehaviour
    {
        // ============================================================
        // SECTION: Waypoint Data Structure
        // Purpose: Define individual waypoint properties
        // ============================================================

        /// <summary>
        /// Represents a single waypoint in the navigation sequence.
        /// </summary>
        [System.Serializable]
        public class Waypoint
        {
            /// <summary>Transform marking the waypoint position in world space.</summary>
            public Transform point;

            /// <summary>
            /// Time in seconds to pause at this waypoint before proceeding.
            /// WHY: Allows for surveillance pauses, timing coordination, or dramatic effect.
            /// </summary>
            public float waitTime = 0f;

            /// <summary>
            /// If true, drone will trigger explosion upon reaching this waypoint.
            /// WHY: Enables scripted attack runs that terminate at a specific location.
            /// </summary>
            public bool isExplosionPoint = false;
        }

        // ============================================================
        // SECTION: Configuration
        // Purpose: Designer-adjustable waypoint navigation settings
        // ============================================================

        /// <summary>
        /// Ordered list of waypoints defining the navigation path.
        /// Drone visits each waypoint in sequence from index 0 to N.
        /// </summary>
        [Header("Waypoints")]
        public List<Waypoint> waypoints = new List<Waypoint>();

        /// <summary>
        /// If true, navigation loops back to first waypoint after reaching last.
        /// WHY: Enables continuous patrol patterns without manual restart.
        /// </summary>
        public bool loopWaypoints = false;

        /// <summary>
        /// If true, begins navigation automatically when Start() is called.
        /// Set false for programmatic control of when navigation begins.
        /// </summary>
        public bool startAutomatically = true;

        // ============================================================
        // SECTION: Debug Visualization
        // ============================================================

        /// <summary>Color for waypoint path lines in Scene view.</summary>
        [Header("Debug")]
        public Color lineColor = Color.green;

        /// <summary>Radius of waypoint marker spheres in Scene view.</summary>
        public float sphereRadius = 0.5f;

        /// <summary>Enable/disable gizmo visualization.</summary>
        public bool showDebugPaths = true;

        // ============================================================
        // SECTION: Runtime State
        // ============================================================

        /// <summary>Reference to AI controller for movement execution.</summary>
        private DroneAIController aiController;

        /// <summary>Optional explosion controller for attack waypoints.</summary>
        private DroneExplosionController explosionController;

        /// <summary>Index of current target waypoint in waypoints list.</summary>
        private int currentWaypointIndex = 0;

        /// <summary>True when actively navigating the waypoint sequence.</summary>
        private bool isNavigating = false;

        /// <summary>True when paused at a waypoint with waitTime > 0.</summary>
        private bool isWaiting = false;

        /// <summary>Reference to active navigation monitoring coroutine.</summary>
        private Coroutine navigationCoroutine;

        // ============================================================
        // SECTION: Unity Lifecycle
        // ============================================================

        /// <summary>
        /// Initializes component references and optionally starts navigation.
        /// </summary>
        void Start()
        {
            // Get required AI controller
            aiController = GetComponent<DroneAIController>();
            // Get optional explosion controller for attack waypoints
            explosionController = GetComponent<DroneExplosionController>();

            if (aiController == null)
            {
                Debug.LogError("DroneWaypointSystem requires DroneAIController component");
                enabled = false;
                return;
            }

            // Auto-start navigation if configured
            if (startAutomatically && waypoints.Count > 0)
            {
                StartWaypointNavigation();
            }
        }

        /// <summary>
        /// Per-frame check for waypoint arrival (backup to coroutine monitoring).
        /// </summary>
        void Update()
        {
            // Skip if not navigating, waiting, or no waypoints
            if (!isNavigating || isWaiting || aiController == null || waypoints.Count == 0) return;

            Waypoint currentWaypoint = waypoints[currentWaypointIndex];

            // Check if drone reached current waypoint
            if (aiController.reachedTarget)
            {
                OnWaypointReached();
            }
        }

        // ============================================================
        // SECTION: Public API
        // Purpose: External control of waypoint navigation
        // ============================================================

        /// <summary>
        /// Begins waypoint navigation from the first waypoint.
        /// Resets progress if called while already navigating.
        ///
        /// Called By: Start() if startAutomatically=true, or externally
        /// </summary>
        public void StartWaypointNavigation()
        {
            if (waypoints.Count == 0) return;

            isNavigating = true;
            currentWaypointIndex = 0;

            // Set first waypoint as target
            SetCurrentWaypoint();

            // Start background monitoring coroutine
            if (navigationCoroutine != null)
            {
                StopCoroutine(navigationCoroutine);
            }
            navigationCoroutine = StartCoroutine(NavigationMonitor());
        }

        /// <summary>
        /// Stops waypoint navigation and clears the monitoring coroutine.
        /// Navigation can be resumed by calling StartWaypointNavigation().
        /// </summary>
        public void StopWaypointNavigation()
        {
            isNavigating = false;

            if (navigationCoroutine != null)
            {
                StopCoroutine(navigationCoroutine);
                navigationCoroutine = null;
            }
        }

        // ============================================================
        // SECTION: Navigation Logic
        // Purpose: Core waypoint sequencing and event handling
        // ============================================================

        /// <summary>
        /// Background coroutine that monitors for waypoint arrival.
        /// WHY: More reliable than Update() alone for detecting arrival events.
        /// </summary>
        private IEnumerator NavigationMonitor()
        {
            while (isNavigating)
            {
                yield return null;

                // Check for waypoint arrival when not waiting
                if (aiController.reachedTarget && !isWaiting)
                {
                    OnWaypointReached();
                }
            }
        }

        /// <summary>
        /// Handles arrival at a waypoint.
        ///
        /// Arrival Actions (in priority order):
        /// 1. Explosion point → trigger explosion, stop navigation
        /// 2. Wait time > 0 → pause for specified duration
        /// 3. Normal waypoint → advance to next immediately
        /// </summary>
        private void OnWaypointReached()
        {
            Waypoint currentWaypoint = waypoints[currentWaypointIndex];

            // Priority 1: Check if this is an attack termination point
            if (currentWaypoint.isExplosionPoint && explosionController != null)
            {
                explosionController.Explode();
                StopWaypointNavigation();
                return;
            }

            // Priority 2: Check for wait time at this waypoint
            if (currentWaypoint.waitTime > 0)
            {
                StartCoroutine(WaitAtWaypoint(currentWaypoint.waitTime));
                return;
            }

            // Default: Proceed to next waypoint immediately
            AdvanceToNextWaypoint();
        }

        /// <summary>
        /// Coroutine that pauses at a waypoint for the specified duration.
        /// </summary>
        /// <param name="waitTime">Duration in seconds to wait</param>
        private IEnumerator WaitAtWaypoint(float waitTime)
        {
            isWaiting = true;
            yield return new WaitForSeconds(waitTime);
            isWaiting = false;

            // Continue to next waypoint after wait completes
            AdvanceToNextWaypoint();
        }

        /// <summary>
        /// Advances to the next waypoint in sequence.
        ///
        /// End-of-Sequence Behavior:
        /// - If loopWaypoints=true: Reset to first waypoint
        /// - If loopWaypoints=false: Stop navigation, clear target
        /// </summary>
        private void AdvanceToNextWaypoint()
        {
            currentWaypointIndex++;

            // Check if sequence is complete
            if (currentWaypointIndex >= waypoints.Count)
            {
                if (loopWaypoints)
                {
                    // Loop back to start
                    currentWaypointIndex = 0;
                    SetCurrentWaypoint();
                }
                else
                {
                    // End of non-looping sequence
                    isNavigating = false;
                    aiController.SetTarget(null);
                }
            }
            else
            {
                // Continue to next waypoint
                SetCurrentWaypoint();
            }
        }

        /// <summary>
        /// Sets the current waypoint as the AI controller's target.
        /// </summary>
        private void SetCurrentWaypoint()
        {
            if (currentWaypointIndex < waypoints.Count && waypoints[currentWaypointIndex].point != null)
            {
                aiController.SetTarget(waypoints[currentWaypointIndex].point);
            }
        }

        // ============================================================
        // SECTION: Debug Visualization
        // Purpose: Editor gizmos for path visualization
        // ============================================================

        /// <summary>
        /// Draws waypoint path visualization in Scene view.
        ///
        /// Color Coding:
        /// - Red spheres: Explosion waypoints
        /// - lineColor spheres: Normal waypoints
        /// - Lines connect waypoints in sequence order
        /// - Loop paths show line from last to first waypoint
        /// </summary>
        void OnDrawGizmos()
        {
            if (!showDebugPaths || waypoints.Count == 0) return;

            Gizmos.color = lineColor;

            for (int i = 0; i < waypoints.Count; i++)
            {
                if (waypoints[i].point == null) continue;

                // Color-code by waypoint type
                if (waypoints[i].isExplosionPoint)
                {
                    Gizmos.color = Color.red; // Attack endpoint
                }
                else
                {
                    Gizmos.color = lineColor; // Normal waypoint
                }

                // Draw waypoint marker sphere
                Gizmos.DrawSphere(waypoints[i].point.position, sphereRadius);

                // Draw connection to next waypoint
                if (i < waypoints.Count - 1 && waypoints[i + 1].point != null)
                {
                    Gizmos.DrawLine(waypoints[i].point.position, waypoints[i + 1].point.position);
                }
                else if (loopWaypoints && i == waypoints.Count - 1 && waypoints[0].point != null)
                {
                    // Loop connection from last to first
                    Gizmos.DrawLine(waypoints[i].point.position, waypoints[0].point.position);
                }
            }
        }
    }
}
