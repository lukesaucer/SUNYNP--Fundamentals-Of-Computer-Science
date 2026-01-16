using UnityEngine;
using System.Collections;

namespace DroneController
{
    public class LeopardTankController : MonoBehaviour, DroneExplosionController.IDamageable
    {
        [Header("Tank Settings")]
        public float maxHealth = 100f;
        public float currentHealth;
        public float movementSpeed = 5f;
        public float rotationSpeed = 30f;
        public float patrolRadius = 50f;
        public Transform[] waypoints;
        
        [Header("Detection Settings")]
        public float detectionRadius = 30f;
        public LayerMask droneLayer;
        public bool isCamouflaged = false;
        public float hiddenModifier = 0.3f;
        
        [Header("Combat")]
        public Transform turret;
        public Transform gunBarrel;
        public GameObject projectilePrefab;
        public float firingRange = 40f;
        public float fireRate = 0.5f;
        public float projectileSpeed = 30f;
        public float damagePerShot = 25f;
        
        // State variables
        private int currentWaypointIndex = 0;
        private Vector3 startingPosition;
        private bool isAware = false;
        private float lastFireTime;
        private Transform currentTarget;
        private Rigidbody rb;
        
        // Visual elements
        private Renderer[] renderers;
        private Material[] materials;
        private Color originalColor;
        
        private void Start()
        {
            // Initialize health
            currentHealth = maxHealth;
            
            // Get components
            rb = GetComponent<Rigidbody>();
            renderers = GetComponentsInChildren<Renderer>();
            
            // Set starting position for random patrol if no waypoints
            startingPosition = transform.position;
            
            // Set tag for identification
            gameObject.tag = "LeopardTank";
            
            // Store original colors
            if (renderers.Length > 0 && renderers[0].material != null)
            {
                originalColor = renderers[0].material.color;
            }
            
            // Set camouflage if enabled
            if (isCamouflaged)
            {
                SetCamouflage(true);
            }
            
            // Start behavior routines
            StartCoroutine(ScanForDronesRoutine());
        }
        
        private void Update()
        {
            if (currentHealth <= 0)
                return;
                
            // If tank is aware of drones, engage them
            if (isAware && currentTarget != null)
            {
                EngageTarget();
            }
            else
            {
                // Otherwise patrol
                Patrol();
            }
        }
        
        private void Patrol()
        {
            // If we have waypoints, follow them
            if (waypoints != null && waypoints.Length > 0)
            {
                if (currentWaypointIndex < waypoints.Length)
                {
                    Transform target = waypoints[currentWaypointIndex];
                    
                    // Move towards waypoint
                    MoveTowards(target.position);
                    
                    // Check if we reached the waypoint
                    float distance = Vector3.Distance(transform.position, target.position);
                    if (distance < 3f)
                    {
                        currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
                    }
                }
            }
            else
            {
                // Random movement within patrol radius
                if (Vector3.Distance(transform.position, startingPosition) > patrolRadius)
                {
                    // Move back towards starting position
                    MoveTowards(startingPosition);
                }
                else
                {
                    // Random movement
                    if (Random.value < 0.01f) // Small chance to change direction
                    {
                        Vector3 randomDirection = Random.insideUnitSphere * patrolRadius;
                        randomDirection.y = 0;
                        
                        Vector3 targetPosition = startingPosition + randomDirection;
                        MoveTowards(targetPosition);
                    }
                }
            }
        }
        
        private void MoveTowards(Vector3 targetPosition)
        {
            // Calculate direction
            Vector3 directionToTarget = targetPosition - transform.position;
            directionToTarget.y = 0; // Keep movement on the same plane
            
            if (directionToTarget.magnitude > 0.5f)
            {
                // Rotate towards target
                Quaternion targetRotation = Quaternion.LookRotation(directionToTarget);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
                
                // Move forward
                transform.position += transform.forward * movementSpeed * Time.deltaTime;
            }
        }
        
        private void EngageTarget()
        {
            if (currentTarget == null)
            {
                isAware = false;
                return;
            }
            
            // Calculate direction to target
            Vector3 directionToTarget = currentTarget.position - transform.position;
            float distanceToTarget = directionToTarget.magnitude;
            
            // If target is within firing range
            if (distanceToTarget <= firingRange)
            {
                // Stop moving
                rb.linearVelocity = Vector3.zero;
                
                // Rotate body towards target
                Vector3 flatDirection = directionToTarget;
                flatDirection.y = 0;
                
                if (flatDirection.magnitude > 0.1f)
                {
                    Quaternion targetRotation = Quaternion.LookRotation(flatDirection);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * 0.5f * Time.deltaTime);
                }
                
                // Rotate turret towards target (if we have one)
                if (turret != null)
                {
                    Quaternion turretRotation = Quaternion.LookRotation(directionToTarget);
                    turret.rotation = Quaternion.RotateTowards(turret.rotation, turretRotation, rotationSpeed * Time.deltaTime);
                    
                    // Calculate angle to target
                    float angleToTarget = Quaternion.Angle(turret.rotation, turretRotation);
                    
                    // Fire if turret is aligned
                    if (angleToTarget < 5f && Time.time - lastFireTime > 1f / fireRate)
                    {
                        FireAtTarget();
                    }
                }
                else
                {
                    // If no turret, just fire forward if aligned
                    float forwardAlignment = Vector3.Dot(transform.forward, directionToTarget.normalized);
                    if (forwardAlignment > 0.95f && Time.time - lastFireTime > 1f / fireRate)
                    {
                        FireAtTarget();
                    }
                }
            }
            else
            {
                // If target is out of range, move towards it
                MoveTowards(currentTarget.position);
            }
        }
        
        private void FireAtTarget()
        {
            if (currentTarget == null || projectilePrefab == null)
                return;
                
            lastFireTime = Time.time;
            
            // Determine firing position
            Vector3 firingPosition = transform.position + transform.forward * 2f + Vector3.up * 1.5f;
            if (gunBarrel != null)
            {
                firingPosition = gunBarrel.position;
            }
            
            // Instantiate projectile
            GameObject projectile = Instantiate(projectilePrefab, firingPosition, Quaternion.identity);
            
            // Calculate direction with slight randomness for inaccuracy
            Vector3 targetPos = currentTarget.position + Random.insideUnitSphere * 2f;
            Vector3 direction = (targetPos - firingPosition).normalized;
            
            // Set up projectile
            Rigidbody projectileRb = projectile.GetComponent<Rigidbody>();
            if (projectileRb != null)
            {
                projectileRb.linearVelocity = direction * projectileSpeed;
            }
            
            // Add collider if needed
            if (!projectile.GetComponent<Collider>())
            {
                SphereCollider collider = projectile.AddComponent<SphereCollider>();
                collider.radius = 0.2f;
            }
            
            // Add script to handle collision and damage
            TankProjectile projectileScript = projectile.AddComponent<TankProjectile>();
            projectileScript.damage = damagePerShot;
            projectileScript.tankOrigin = this;
            
            // Clean up projectile after some time
            Destroy(projectile, 5f);
        }
        
        private IEnumerator ScanForDronesRoutine()
        {
            while (currentHealth > 0)
            {
                yield return new WaitForSeconds(0.5f);
                
                // Adjust detection radius based on camouflage
                float effectiveRadius = isCamouflaged ? detectionRadius * hiddenModifier : detectionRadius;
                
                // Scan for drones
                Collider[] nearbyObjects = Physics.OverlapSphere(transform.position, effectiveRadius, droneLayer);
                
                // If we detect any drones
                if (nearbyObjects.Length > 0)
                {
                    isAware = true;
                    
                    // Find closest drone as target
                    float closestDistance = float.MaxValue;
                    Transform closestDrone = null;
                    
                    foreach (Collider col in nearbyObjects)
                    {
                        float distance = Vector3.Distance(transform.position, col.transform.position);
                        if (distance < closestDistance)
                        {
                            closestDistance = distance;
                            closestDrone = col.transform;
                        }
                    }
                    
                    // Set as current target
                    currentTarget = closestDrone;
                    
                    // Disable camouflage when we're actively engaging
                    if (isCamouflaged)
                    {
                        SetCamouflage(false);
                    }
                }
                else
                {
                    // Reset awareness after some time without seeing drones
                    yield return new WaitForSeconds(5f);
                    isAware = false;
                    currentTarget = null;
                    
                    // Re-enable camouflage
                    if (isCamouflaged)
                    {
                        SetCamouflage(true);
                    }
                }
            }
        }
        
        private void SetCamouflage(bool enabled)
        {
            foreach (Renderer renderer in renderers)
            {
                if (renderer.material != null)
                {
                    if (enabled)
                    {
                        // Make semi-transparent for camouflage
                        Color camoColor = renderer.material.color;
                        camoColor.a = 0.6f;
                        renderer.material.color = camoColor;
                    }
                    else
                    {
                        // Restore original color
                        renderer.material.color = originalColor;
                    }
                }
            }
        }
        
        public void TakeDamage(float amount)
        {
            currentHealth -= amount;
            
            // Become aware if damaged
            isAware = true;
            
            // Visual feedback
            StartCoroutine(DamageFlash());
            
            if (currentHealth <= 0)
            {
                Die();
            }
        }
        
        private IEnumerator DamageFlash()
        {
            foreach (Renderer renderer in renderers)
            {
                if (renderer.material != null)
                {
                    renderer.material.color = Color.red;
                }
            }
            
            yield return new WaitForSeconds(0.1f);
            
            foreach (Renderer renderer in renderers)
            {
                if (renderer.material != null)
                {
                    renderer.material.color = originalColor;
                }
            }
        }
        
        private void Die()
        {
            // Disable movement and collision
            rb.isKinematic = true;
            Collider[] colliders = GetComponentsInChildren<Collider>();
            foreach (Collider col in colliders)
            {
                col.enabled = false;
            }
            
            // Visual feedback
            foreach (Renderer renderer in renderers)
            {
                if (renderer.material != null)
                {
                    renderer.material.color = Color.black;
                }
            }
            
            // Add explosion effect or particles here if available
            
            // Disable this script
            this.enabled = false;
        }
        
        private void OnDrawGizmosSelected()
        {
            // Draw detection radius
            Gizmos.color = isAware ? Color.red : new Color(0, 0.5f, 0, 0.3f);
            Gizmos.DrawWireSphere(transform.position, detectionRadius);
            
            // Draw firing range
            Gizmos.color = new Color(1, 0.5f, 0, 0.3f);
            Gizmos.DrawWireSphere(transform.position, firingRange);
            
            // Draw patrol radius
            if (waypoints == null || waypoints.Length == 0)
            {
                Gizmos.color = new Color(0, 0, 1, 0.2f);
                Gizmos.DrawWireSphere(Application.isPlaying ? startingPosition : transform.position, patrolRadius);
            }
            else
            {
                // Draw waypoint connections
                Gizmos.color = Color.blue;
                for (int i = 0; i < waypoints.Length; i++)
                {
                    if (waypoints[i] != null)
                    {
                        Vector3 pos = waypoints[i].position;
                        Gizmos.DrawSphere(pos, 1f);
                        
                        if (i < waypoints.Length - 1 && waypoints[i+1] != null)
                        {
                            Gizmos.DrawLine(pos, waypoints[i+1].position);
                        }
                        else if (i == waypoints.Length - 1 && waypoints[0] != null)
                        {
                            Gizmos.DrawLine(pos, waypoints[0].position);
                        }
                    }
                }
            }
        }
    }
    
    // Helper class for tank projectiles
    public class TankProjectile : MonoBehaviour
    {
        public float damage = 25f;
        public LeopardTankController tankOrigin;
        
        private void OnCollisionEnter(Collision collision)
        {
            // Check if we hit a drone
            DroneMovement drone = collision.gameObject.GetComponent<DroneMovement>();
            if (drone != null)
            {
                // Look for a health component or similar
                DroneExplosionController explosion = drone.GetComponent<DroneExplosionController>();
                if (explosion != null)
                {
                    explosion.Explode();
                }
            }
            
            // Visual effect
            GameObject effectObj = new GameObject("ImpactEffect");
            effectObj.transform.position = collision.contacts[0].point;
            
            // Add particle system if you have one
            
            Destroy(effectObj, 2f);
            Destroy(gameObject);
        }
    }
}
