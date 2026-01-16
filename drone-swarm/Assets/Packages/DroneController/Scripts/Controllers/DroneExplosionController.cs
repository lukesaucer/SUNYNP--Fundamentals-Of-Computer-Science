using UnityEngine;
using System.Collections;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Handles drone explosion mechanics including damage, visual effects, and target sharing.
    ///
    /// System Overview:
    /// This controller manages the terminal attack phase when a drone reaches its target
    /// or collides with an enemy. It handles:
    /// - Area-of-effect damage calculation with distance falloff
    /// - Explosion visual and audio effects
    /// - Target information broadcasting to nearby drones (coordinated attacks)
    /// - Chain reaction triggering between nearby drones
    ///
    /// Explosion Trigger Flow:
    ///   ┌─────────────────────┐     ┌────────────────────┐     ┌──────────────┐
    ///   │ Distance Threshold  │────▶│ Share Target Info  │────▶│   Explode    │
    ///   │ (explodeOnTargetReach)    │ (broadcast to swarm)│     │ (AOE damage) │
    ///   └─────────────────────┘     └────────────────────┘     └──────────────┘
    ///            │
    ///            ▼
    ///   ┌─────────────────────┐
    ///   │  Collision Impact   │────────────────────────────────▶ Same flow
    ///   │ (explodeOnCollision)│
    ///   └─────────────────────┘
    ///
    /// Damage Calculation:
    ///   damage_applied = base_damage × (1 - distance / explosion_radius)
    ///   WHY: Linear falloff ensures objects at center take full damage,
    ///        while objects at the edge receive minimal damage.
    ///
    /// Chain Reaction:
    ///   When explosion affects other DroneExplosionControllers, they explode
    ///   with a random 0.05-0.2s delay to create cascading destruction effect.
    ///
    /// Dependencies:
    /// - DroneAIController: Disabled after explosion
    /// - DroneMovement: Disabled after explosion
    /// - DroneMissionSystem: Used to order nearby drones to attack
    /// - DroneTargetTracker: Used to assign targets to nearby drones
    /// - IDamageable: Interface for objects that can receive damage
    ///
    /// See Also: DroneTargetTracker (target detection), DroneMissionSystem (state transitions)
    /// </summary>
    public class DroneExplosionController : MonoBehaviour
    {
        // ============================================================
        // SECTION: Explosion Configuration
        // Purpose: Define explosion area, force, and damage parameters
        // ============================================================

        /// <summary>
        /// Radius of the explosion area-of-effect (meters).
        /// All objects with Rigidbody/IDamageable within this radius are affected.
        /// Range: 2-15 | Default: 5m
        /// </summary>
        [Header("Explosion Settings")]
        public float explosionRadius = 5.0f;

        /// <summary>
        /// Force magnitude applied to Rigidbodies within explosion radius.
        /// Uses Unity's AddExplosionForce for realistic radial push.
        /// Range: 5-50 | Default: 10
        /// </summary>
        public float explosionForce = 10.0f;

        /// <summary>
        /// Upward bias for explosion force (lifts objects into the air).
        /// WHY: Creates more dramatic visual effect than purely radial force.
        /// Range: 0-5 | Default: 2
        /// </summary>
        public float upwardsModifier = 2.0f;

        /// <summary>
        /// Maximum damage dealt at explosion center.
        /// Actual damage = damage × (1 - distance/radius)
        /// Range: 10-100 | Default: 50
        /// </summary>
        public float damage = 50.0f;

        /// <summary>
        /// LayerMask filtering which objects can be affected by explosion.
        /// WHY: Prevents explosion from affecting terrain, UI, or other non-combatants.
        /// </summary>
        public LayerMask affectedLayers;

        // ============================================================
        // SECTION: Visual & Audio Effects
        // Purpose: Configure explosion feedback for player
        // ============================================================

        /// <summary>Prefab instantiated at explosion location (particle system, etc.).</summary>
        [Header("Visual & Sound Effects")]
        public GameObject explosionEffectPrefab;

        /// <summary>Audio clip played at explosion location.</summary>
        public AudioClip explosionSound;

        /// <summary>Volume of explosion sound. Range: 0-1 | Default: 0.7</summary>
        [Range(0, 1)] public float explosionVolume = 0.7f;

        // ============================================================
        // SECTION: Distance-Based Trigger
        // Purpose: Configure automatic explosion when reaching target
        // ============================================================

        /// <summary>
        /// If true, drone explodes automatically when reaching target distance.
        /// WHY: Enables "kamikaze" attack behavior without requiring collision.
        /// </summary>
        [Header("Auto Explosion")]
        public bool explodeOnTargetReach = true;

        /// <summary>Target transform to explode at (assigned by targeting systems).</summary>
        public Transform targetToExplodeAt;

        /// <summary>
        /// Distance threshold to trigger explosion.
        /// Actual trigger uses 1.5× this value for tolerance.
        /// Range: 1-10 | Default: 3m
        /// </summary>
        public float explosionDistance = 3.0f;

        // ============================================================
        // SECTION: Collision-Based Trigger
        // Purpose: Configure explosion on physical impact
        // ============================================================

        /// <summary>
        /// If true, drone explodes on collision with objects matching trigger tags.
        /// WHY: Provides fallback attack method when distance trigger fails.
        /// </summary>
        [Header("Collision Explosion")]
        public bool explodeOnCollision = true;

        /// <summary>
        /// Tags that trigger explosion on collision.
        /// Default includes "LeopardTank" for enemy vehicles.
        /// </summary>
        public string[] explosionTriggerTags = new string[] { "LeopardTank" };

        // ============================================================
        // SECTION: Target Sharing (Swarm Coordination)
        // Purpose: Broadcast target info to swarm before destruction
        // ============================================================

        /// <summary>
        /// If true, broadcasts target location to nearby drones before exploding.
        /// WHY: Enables coordinated attacks where first drone marks target for swarm.
        /// </summary>
        [Header("Target Sharing")]
        public bool shareTargetBeforeExplosion = true;

        /// <summary>
        /// Delay between target broadcast and explosion (seconds).
        /// WHY: Allows time for information to propagate to swarm.
        /// Range: 0.5-3.0 | Default: 1.0s
        /// </summary>
        public float targetShareDelayBeforeExplosion = 1.0f;

        /// <summary>
        /// Radius within which to notify other drones of target.
        /// Range: 50-300 | Default: 150m
        /// </summary>
        public float broadcastRange = 150f;

        // ============================================================
        // SECTION: Runtime State
        // Purpose: Track explosion status and component references
        // ============================================================

        /// <summary>True once Explode() has been called (prevents double-explosion).</summary>
        private bool hasExploded = false;

        /// <summary>True during target sharing delay before explosion.</summary>
        private bool isPreparingToExplode = false;

        /// <summary>Reference to AI controller (disabled after explosion).</summary>
        private DroneAIController aiController;

        /// <summary>Reference to movement controller (disabled after explosion).</summary>
        private DroneMovement droneMovement;

        /// <summary>Audio source for explosion sound playback.</summary>
        private AudioSource audioSource;

        // ============================================================
        // SECTION: Unity Lifecycle
        // Purpose: Initialize components and monitor explosion triggers
        // ============================================================

        /// <summary>
        /// Initializes component references and creates AudioSource if needed.
        /// </summary>
        void Start()
        {
            aiController = GetComponent<DroneAIController>();
            droneMovement = GetComponent<DroneMovement>();
            audioSource = GetComponent<AudioSource>();

            // Auto-create AudioSource if explosion sound is assigned
            if (audioSource == null && explosionSound != null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }

            Debug.Log($"DroneExplosionController initialized. explodeOnTargetReach={explodeOnTargetReach}, explodeOnCollision={explodeOnCollision}");
        }

        /// <summary>
        /// Monitors distance to target and triggers explosion when threshold reached.
        ///
        /// Distance Check (Primary):
        ///   Triggered every frame when distance ≤ explosionDistance × 1.5
        ///
        /// Proximity Backup (Secondary):
        ///   Every 90 frames, checks if distance ≤ explosionDistance × 2.0
        ///   WHY: Catches cases where fast-moving drone overshoots primary check
        /// </summary>
        void Update()
        {
            if (hasExploded || isPreparingToExplode) return;
            
            // Check for targeting-based explosion
            if (explodeOnTargetReach && targetToExplodeAt != null)
            {
                float distanceToTarget = Vector3.Distance(transform.position, targetToExplodeAt.position);
                
                // Log distance to target occasionally
                if (Time.frameCount % 60 == 0)
                {
                    Debug.Log($"Distance to explosion target: {distanceToTarget:F2}, threshold: {explosionDistance}");
                }
                
                // MODIFIED: More generous threshold with simpler check
                if (distanceToTarget <= explosionDistance * 1.5f)
                {
                    Debug.Log($"Target reached! Distance: {distanceToTarget:F2} < threshold: {explosionDistance}");

                    if (shareTargetBeforeExplosion)
                    {
                        // Share target information before exploding
                        StartCoroutine(ShareTargetAndExplode());
                    }
                    else
                    {
                        Explode();
                    }
                }
            }

            // NEW CODE: Periodically check if we're close to target but missed the threshold check
            if (Time.frameCount % 90 == 0 && explodeOnTargetReach && targetToExplodeAt != null)
            {
                float distance = Vector3.Distance(transform.position, targetToExplodeAt.position);
                if (distance < explosionDistance * 2.0f)
                {
                    // If we're very close but haven't triggered explosion yet
                    Debug.Log($"Proximity check triggered explosion! Distance: {distance:F2}");

                    if (shareTargetBeforeExplosion)
                    {
                        StartCoroutine(ShareTargetAndExplode());
                    }
                    else
                    {
                        Explode();
                    }
                }
            }
        }

        // ============================================================
        // SECTION: Collision Detection
        // Purpose: Handle physical impact triggers
        // ============================================================

        /// <summary>
        /// Handles collision-triggered explosions with tagged objects.
        ///
        /// Flow:
        /// 1. Check if collision object has matching tag (LeopardTank, etc.)
        /// 2. If match found, set collision object as explosion target
        /// 3. Either share target then explode, or explode immediately
        ///
        /// WHY: Collision detection provides reliable explosion trigger even
        /// if distance-based checks fail due to physics timing.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (hasExploded || isPreparingToExplode || !explodeOnCollision) return;

            Debug.Log($"Drone collision with: {collision.gameObject.name}, tag: {collision.gameObject.tag}");

            bool collisionWithTarget = false;

            // Simple check for LeopardTank tag to avoid issues with undefined tags
            if (collision.gameObject.CompareTag("LeopardTank"))
            {
                Debug.Log("Collision with LeopardTank detected!");
                collisionWithTarget = true;

                // Set the target for sharing
                targetToExplodeAt = collision.transform;
            }
            else
            {
                // Only check other tags if they're actually defined
                if (explosionTriggerTags.Length > 1)
                {
                    foreach (string tag in explosionTriggerTags)
                    {
                        // Skip LeopardTank since we already checked it
                        if (tag == "LeopardTank") continue;

                        try
                        {
                            if (collision.gameObject.CompareTag(tag))
                            {
                                Debug.Log($"Collision with {tag} object detected!");
                                collisionWithTarget = true;

                                // Set the target for sharing
                                targetToExplodeAt = collision.transform;
                                break;
                            }
                        }
                        catch (UnityException)
                        {
                            // Tag doesn't exist, ignore silently
                            Debug.LogWarning($"Tag '{tag}' is not defined in this project. Removing it from explosion triggers.");
                        }
                    }
                }
            }

            if (collisionWithTarget)
            {
                if (shareTargetBeforeExplosion)
                {
                    // Share target information before exploding
                    StartCoroutine(ShareTargetAndExplode());
                }
                else
                {
                    Explode();
                }
            }
        }

        // ============================================================
        // SECTION: Target Sharing System
        // Purpose: Broadcast target info to swarm for coordinated attacks
        // ============================================================

        /// <summary>
        /// Coroutine that broadcasts target position then triggers explosion.
        ///
        /// Sequence:
        /// 1. Set isPreparingToExplode flag (prevents re-entry)
        /// 2. Call BroadcastTargetToNearbyDrones()
        /// 3. Create visual marker at target location
        /// 4. Wait targetShareDelayBeforeExplosion seconds
        /// 5. Trigger Explode()
        ///
        /// WHY: Delay allows other drones to receive and process target info
        /// before the broadcasting drone is destroyed.
        /// </summary>
        private IEnumerator ShareTargetAndExplode()
        {
            if (hasExploded || isPreparingToExplode || targetToExplodeAt == null) yield break;

            isPreparingToExplode = true;
            Debug.Log("SHARING TARGET WITH OTHER DRONES BEFORE EXPLOSION!");

            // Broadcast target position to all other drones
            BroadcastTargetToNearbyDrones();

            // Create a visible marker
            CreateTargetMarker();

            // Wait a moment to allow information to propagate
            yield return new WaitForSeconds(targetShareDelayBeforeExplosion);

            // Finally explode
            Explode();
        }

        /// <summary>
        /// Broadcasts target location to all drones within broadcastRange.
        ///
        /// Two-Pass Algorithm:
        /// Pass 1 - Assign targets:
        ///   FOR each collider in OverlapSphere(broadcastRange × 1.5):
        ///     IF has DroneTargetTracker:
        ///       Call AssignTarget(targetToExplodeAt)
        ///
        /// Pass 2 - Set mission states:
        ///   FOR each collider with DroneMissionSystem:
        ///     IF distance to target ≤ broadcastRange × 0.6:
        ///       ForceAttackTarget() // Close drones attack immediately
        ///     ELSE IF not already attacking/pursuing:
        ///       ChangeState(Pursuing) // Far drones pursue
        ///
        /// WHY: Two passes ensure all drones have target info before
        /// state transitions occur, preventing race conditions.
        /// </summary>
        private void BroadcastTargetToNearbyDrones()
        {
            if (targetToExplodeAt == null) return;

            Debug.Log($"BROADCASTING TANK DETECTION at {targetToExplodeAt.position} to all drones!");

            // Update the visual indicator
            CreateTargetMarker();

            // Find all nearby drones with expanded range
            // WHY: 1.5× range ensures drones at edge of communication range are included
            Collider[] nearbyColliders = Physics.OverlapSphere(transform.position, broadcastRange * 1.5f);
            int notifiedCount = 0;
            int attackOrderCount = 0;

            // First pass - notify all drones of the target
            // WHY: Ensures all drones have target before any state transitions
            foreach (Collider collider in nearbyColliders)
            {
                // Skip self
                if (collider.gameObject == gameObject) continue;

                // Look for other drones
                DroneTargetTracker targetTracker = collider.GetComponent<DroneTargetTracker>();
                if (targetTracker != null)
                {
                    // Share target with this drone - higher priority
                    targetTracker.AssignTarget(targetToExplodeAt);
                    notifiedCount++;
                }
            }

            // Second pass - set mission states (do this separately to ensure all drones have the target first)
            foreach (Collider collider in nearbyColliders)
            {
                // Skip self
                if (collider.gameObject == gameObject) continue;

                DroneMissionSystem missionSystem = collider.GetComponent<DroneMissionSystem>();
                if (missionSystem != null)
                {
                    // Determine whether to order attack or just pursue based on distance
                    float distance = Vector3.Distance(collider.transform.position, targetToExplodeAt.position);

                    // Order closer drones to attack immediately
                    // WHY: 0.6× range threshold ensures only drones close enough to attack effectively
                    if (distance < broadcastRange * 0.6f)
                    {
                        missionSystem.ForceAttackTarget(targetToExplodeAt);
                        attackOrderCount++;
                    }
                    // Order farther drones to pursue (they'll transition to attack later)
                    else if (missionSystem.currentState != DroneMissionState.Attacking &&
                             missionSystem.currentState != DroneMissionState.Pursuing)
                    {
                        missionSystem.ChangeState(DroneMissionState.Pursuing);
                    }
                }
            }

            Debug.Log($"Successfully shared target with {notifiedCount} nearby drones! Ordered {attackOrderCount} to attack immediately!");
        }

        /// <summary>
        /// Creates a temporary visual marker (red glowing sphere) at target location.
        /// Destroyed automatically after 30 seconds.
        /// WHY: Provides visual feedback showing target location to player/debug view.
        /// </summary>
        private void CreateTargetMarker()
        {
            if (targetToExplodeAt == null) return;
            
            // Create visual marker
            GameObject marker = new GameObject("TargetMarker");
            marker.transform.position = targetToExplodeAt.position;
            
            // Add a visual effect
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beacon.transform.parent = marker.transform;
            beacon.transform.localScale = Vector3.one * 2f;
            
            // Make it red
            Renderer renderer = beacon.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.color = Color.red;
                renderer.material.EnableKeyword("_EMISSION");
                renderer.material.SetColor("_EmissionColor", Color.red * 2f);
            }
            
            // Add a light
            Light light = marker.AddComponent<Light>();
            light.color = Color.red;
            light.intensity = 2f;
            light.range = 10f;
            
            // Destroy marker after 30 seconds
            GameObject.Destroy(marker, 30f);
        }

        // ============================================================
        // SECTION: Explosion Execution
        // Purpose: Apply damage, effects, and trigger chain reactions
        // ============================================================

        /// <summary>
        /// Executes the explosion: creates effects, applies damage, triggers chains.
        ///
        /// Explosion Sequence:
        /// 1. Create visual explosion effect (particle prefab)
        /// 2. Play explosion audio at world position
        /// 3. Find all objects in explosionRadius with affectedLayers
        /// 4. FOR each affected object:
        ///    a. Apply AddExplosionForce to Rigidbody (if present)
        ///    b. Apply damage to IDamageable: damage × (1 - distance/radius)
        ///    c. Trigger chain explosion on other drones (0.05-0.2s delay)
        /// 5. Disable all drone components (AI, movement, propellers)
        /// 6. Enable gravity for realistic falling
        /// 7. Schedule destruction after 3 seconds
        ///
        /// Chain Reaction:
        /// If another DroneExplosionController is in blast radius and hasn't exploded,
        /// it's triggered with random delay to create cascading effect.
        /// </summary>
        public void Explode()
        {
            if (hasExploded)
            {
                Debug.Log("Explosion already triggered!");
                return;
            }

            Debug.Log("DRONE EXPLODING!");
            hasExploded = true;

            // Create explosion effect
            if (explosionEffectPrefab != null)
            {
                GameObject explosionEffect = Instantiate(explosionEffectPrefab, transform.position, Quaternion.identity);
                Debug.Log($"Created explosion effect: {explosionEffect.name}");
            }
            else
            {
                Debug.LogWarning("No explosion effect prefab assigned!");
            }

            // Play explosion sound at world position (persists after drone destruction)
            if (audioSource != null && explosionSound != null)
            {
                AudioSource.PlayClipAtPoint(explosionSound, transform.position, explosionVolume);
            }

            // Find all objects in explosion radius
            Collider[] colliders = Physics.OverlapSphere(transform.position, explosionRadius, affectedLayers);
            Debug.Log($"Affected {colliders.Length} objects in explosion radius");

            foreach (Collider hit in colliders)
            {
                // Skip self
                if (hit.gameObject == gameObject) continue;

                Debug.Log($"Explosion affecting: {hit.gameObject.name}");

                // Apply explosion force to rigidbodies
                Rigidbody rb = hit.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.AddExplosionForce(explosionForce, transform.position, explosionRadius, upwardsModifier);
                }

                // Apply damage with distance falloff
                // Formula: actual_damage = base_damage × (1 - distance/radius)
                IDamageable damageable = hit.GetComponent<IDamageable>();
                if (damageable != null)
                {
                    float distance = Vector3.Distance(transform.position, hit.transform.position);
                    float damagePercent = 1.0f - (distance / explosionRadius);
                    damageable.TakeDamage(damage * damagePercent);
                }

                // Check for chain reaction with other drones
                // WHY: Random delay (0.05-0.2s) creates more realistic cascading effect
                DroneExplosionController otherDrone = hit.GetComponent<DroneExplosionController>();
                if (otherDrone != null && !otherDrone.hasExploded)
                {
                    otherDrone.Invoke("Explode", Random.Range(0.05f, 0.2f));
                }
            }

            // Disable drone components
            DisableDroneComponents();

            // Destroy drone with delay
            StartCoroutine(DestroyAfterDelay());
        }

        // ============================================================
        // SECTION: Post-Explosion Cleanup
        // Purpose: Disable components and schedule destruction
        // ============================================================

        /// <summary>
        /// Disables all active drone components after explosion.
        ///
        /// Components Disabled:
        /// - DroneAIController (stops navigation)
        /// - DroneMovement (stops physics control)
        /// - PropellerMovement (stops visual rotation)
        /// - AudioController (stops engine sounds)
        ///
        /// Physics Changes:
        /// - Enables gravity on Rigidbody (drone falls)
        /// - Reduces drag for realistic falling motion
        ///
        /// WHY: Disabled components prevent the exploded drone from
        /// continuing to navigate or interact with the scene.
        /// </summary>
        private void DisableDroneComponents()
        {
            // Disable AI controller
            if (aiController != null)
            {
                aiController.enabled = false;
            }

            // Disable movement
            if (droneMovement != null)
            {
                droneMovement.enabled = false;
            }

            // Enable gravity for realistic falling
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.useGravity = true;
                rb.linearDamping = 0.3f; // Lower drag for more realistic falling
            }

            // Disable propeller movement
            PropellerMovement propellers = GetComponent<PropellerMovement>();
            if (propellers != null)
            {
                propellers.enabled = false;
            }

            // Disable audio
            AudioController audioController = GetComponent<AudioController>();
            if (audioController != null)
            {
                audioController.enabled = false;
            }
        }

        /// <summary>
        /// Coroutine that delays drone destruction by 3 seconds.
        /// WHY: Allows time for explosion effects and physics to play out visually.
        /// </summary>
        private IEnumerator DestroyAfterDelay()
        {
            // Wait a few seconds to let the drone fall/physics play out
            yield return new WaitForSeconds(3.0f);

            // Destroy the drone
            Debug.Log("Destroying exploded drone");
            Destroy(gameObject);
        }

        // ============================================================
        // SECTION: Interfaces & Debug
        // Purpose: Damage interface and editor visualization
        // ============================================================

        /// <summary>
        /// Interface for objects that can receive explosion damage.
        /// Implement on targets (tanks, structures) to receive damage callbacks.
        /// </summary>
        public interface IDamageable
        {
            /// <summary>
            /// Called when object takes damage from explosion.
            /// </summary>
            /// <param name="amount">Damage amount (already scaled by distance)</param>
            void TakeDamage(float amount);
        }

        /// <summary>
        /// Draws explosion and broadcast radii in Scene view for debugging.
        ///
        /// Visualization:
        /// - Red sphere: Explosion radius (damage area)
        /// - Orange sphere + line: Target position and connection
        /// - Cyan sphere: Target sharing broadcast range
        /// </summary>
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1, 0, 0, 0.3f);
            Gizmos.DrawWireSphere(transform.position, explosionRadius);
            
            if (targetToExplodeAt != null)
            {
                Gizmos.color = new Color(1, 0.5f, 0, 0.5f);
                Gizmos.DrawWireSphere(targetToExplodeAt.position, explosionDistance);
                Gizmos.DrawLine(transform.position, targetToExplodeAt.position);
            }
            
            // Show broadcast range
            if (shareTargetBeforeExplosion)
            {
                Gizmos.color = new Color(0, 0.7f, 1, 0.2f);
                Gizmos.DrawWireSphere(transform.position, broadcastRange);
            }
        }
    }
}