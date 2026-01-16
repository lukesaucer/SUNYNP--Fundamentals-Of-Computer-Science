using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DroneController;

namespace DroneController
{
    /// <summary>
    /// Visualizes drone swarm behavior patterns, search areas, and ACO pheromone trails.
    /// This component should be attached to the same object as the DroneSwarmManager.
    /// </summary>
    public class DroneSwarmVisualizer : MonoBehaviour
    {
        [Header("Visualization Settings")]
        public bool showSearchAreas = true;
        public bool showDroneConnections = true;
        public bool showSwarmCentroid = true;
        public bool showPheromoneTrails = true;
        public bool showStateLabels = true;
        
        [Header("Display Options")]
        [Range(0.1f, 5f)] public float lineThickness = 0.5f;
        public Color searchAreaColor = new Color(0.2f, 0.8f, 0.2f, 0.1f);
        public Color pheromoneColor = new Color(1f, 0.5f, 0f, 0.3f);
        public Color centroidColor = new Color(0f, 1f, 1f, 0.7f);
        public float labelSize = 12f;
        public bool showDroneIDs = true;
        
        // References
        private DroneSwarmManager swarmManager;
        private Dictionary<Vector2Int, float> pheromoneVisualizationCache = new Dictionary<Vector2Int, float>();
        private Vector3 swarmCentroid = Vector3.zero;
        private List<LineRenderer> connectionLines = new List<LineRenderer>();
        private List<GameObject> stateLabels = new List<GameObject>();
        private float cacheUpdateTimer = 0f;
        private float labelUpdateTimer = 0f;
        
        void Start()
        {
            swarmManager = GetComponent<DroneSwarmManager>();
            
            if (swarmManager == null)
            {
                Debug.LogError("DroneSwarmVisualizer requires a DroneSwarmManager component on the same GameObject!");
                enabled = false;
                return;
            }
            
            // Create line renderers for visualizing connections
            if (showDroneConnections)
            {
                CreateConnectionLines();
            }
            
            // Create state labels for drones
            if (showStateLabels)
            {
                CreateStateLabels();
            }
        }
        
        void Update()
        {
            // Update the swarm centroid
            if (showSwarmCentroid)
            {
                CalculateSwarmCentroid();
            }
            
            // Update visualization lines
            if (showDroneConnections)
            {
                UpdateConnectionLines();
            }
            
            // Update state labels
            if (showStateLabels)
            {
                labelUpdateTimer += Time.deltaTime;
                if (labelUpdateTimer > 0.5f)
                {
                    UpdateStateLabels();
                    labelUpdateTimer = 0f;
                }
            }
            
            // Update pheromone visualization cache periodically
            if (showPheromoneTrails)
            {
                cacheUpdateTimer += Time.deltaTime;
                if (cacheUpdateTimer > 1f)
                {
                    UpdatePheromoneCache();
                    cacheUpdateTimer = 0f;
                }
            }
        }
        
        private void CreateConnectionLines()
        {
            // Clear any existing lines
            foreach (LineRenderer line in connectionLines)
            {
                if (line != null)
                {
                    Destroy(line.gameObject);
                }
            }
            connectionLines.Clear();
            
            // Create line renderers for connections
            int maxConnections = swarmManager.swarmSize * (swarmManager.swarmSize - 1) / 2;
            for (int i = 0; i < maxConnections; i++)
            {
                GameObject lineObj = new GameObject("ConnectionLine_" + i);
                lineObj.transform.parent = transform;
                
                LineRenderer line = lineObj.AddComponent<LineRenderer>();
                line.startWidth = lineThickness * 0.1f;
                line.endWidth = lineThickness * 0.1f;
                line.material = new Material(Shader.Find("Sprites/Default"));
                line.enabled = false;
                
                connectionLines.Add(line);
            }
        }
        
        private void CreateStateLabels()
        {
            // Clear any existing labels
            foreach (GameObject label in stateLabels)
            {
                if (label != null)
                {
                    Destroy(label);
                }
            }
            stateLabels.Clear();
            
            // We'll create the actual TextMesh objects in UpdateStateLabels
            // This is just a placeholder for now, since we don't know which drones exist yet
        }
        
        private void CalculateSwarmCentroid()
        {
            if (swarmManager == null) return;
            
            Vector3 sum = Vector3.zero;
            int count = 0;
            
            // Find all active drones
            DroneIdentifier[] allDrones = FindObjectsOfType<DroneIdentifier>();
            foreach (DroneIdentifier drone in allDrones)
            {
                if (drone != null)
                {
                    sum += drone.transform.position;
                    count++;
                }
            }
            
            if (count > 0)
            {
                swarmCentroid = sum / count;
            }
        }
        
        private void UpdateConnectionLines()
        {
            if (swarmManager == null) return;
            
            // Find all active drones
            DroneIdentifier[] allDrones = FindObjectsOfType<DroneIdentifier>();
            
            // Reset line renderers
            foreach (LineRenderer line in connectionLines)
            {
                line.enabled = false;
            }
            
            // Draw connections between nearby drones
            int lineIndex = 0;
            for (int i = 0; i < allDrones.Length; i++)
            {
                for (int j = i + 1; j < allDrones.Length; j++)
                {
                    if (lineIndex >= connectionLines.Count) break;
                    
                    DroneIdentifier droneA = allDrones[i];
                    DroneIdentifier droneB = allDrones[j];
                    
                    if (droneA == null || droneB == null) continue;
                    
                    // Only draw connections between drones within a certain distance
                    float distance = Vector3.Distance(droneA.transform.position, droneB.transform.position);
                    if (distance < swarmManager.neighborRadius * 1.2f)
                    {
                        LineRenderer line = connectionLines[lineIndex];
                        line.enabled = true;
                        line.SetPosition(0, droneA.transform.position);
                        line.SetPosition(1, droneB.transform.position);
                        
                        // Color based on distance (close = red, far = green)
                        float t = distance / (swarmManager.neighborRadius * 1.2f);
                        line.startColor = line.endColor = Color.Lerp(Color.red, Color.green, t);
                        
                        lineIndex++;
                    }
                }
            }
        }
        
        private void UpdateStateLabels()
        {
            if (swarmManager == null) return;
            
            // Find all active drones
            DroneIdentifier[] allDrones = FindObjectsOfType<DroneIdentifier>();
            
            // Create or update labels
            while (stateLabels.Count < allDrones.Length)
            {
                GameObject labelObj = new GameObject("DroneLabel_" + stateLabels.Count);
                labelObj.transform.parent = transform;
                
                TextMesh textMesh = labelObj.AddComponent<TextMesh>();
                textMesh.fontSize = 12;
                textMesh.alignment = TextAlignment.Center;
                textMesh.anchor = TextAnchor.MiddleCenter;
                textMesh.color = Color.white;
                
                stateLabels.Add(labelObj);
            }
            
            // Update each label position and text
            for (int i = 0; i < allDrones.Length; i++)
            {
                if (i >= stateLabels.Count) break;
                
                DroneIdentifier drone = allDrones[i];
                GameObject labelObj = stateLabels[i];
                
                if (drone == null || labelObj == null) continue;
                
                TextMesh textMesh = labelObj.GetComponent<TextMesh>();
                if (textMesh == null) continue;
                
                // Position the label above the drone
                labelObj.transform.position = drone.transform.position + Vector3.up * 2f;
                
                // Look at camera if main camera exists
                if (Camera.main != null)
                {
                    labelObj.transform.rotation = Quaternion.LookRotation(
                        labelObj.transform.position - Camera.main.transform.position);
                }
                
                // Get drone state
                string stateText = GetDroneStateText(drone.gameObject);
                
                // Set the text
                if (showDroneIDs)
                {
                    textMesh.text = $"#{drone.droneId} - {stateText}";
                }
                else
                {
                    textMesh.text = stateText;
                }
                
                // Set color based on state
                textMesh.color = GetStateColor(stateText);
            }
            
            // Disable unused labels
            for (int i = allDrones.Length; i < stateLabels.Count; i++)
            {
                if (stateLabels[i] != null)
                {
                    stateLabels[i].SetActive(false);
                }
            }
        }
        
        private string GetDroneStateText(GameObject drone)
        {
            DroneMissionSystem missionSystem = drone.GetComponent<DroneMissionSystem>();
            if (missionSystem != null)
            {
                return missionSystem.currentState.ToString();
            }
            
            return "Unknown";
        }
        
        private Color GetStateColor(string state)
        {
            switch (state)
            {
                case "Patrolling":
                    return Color.cyan;
                case "Searching":
                    return Color.yellow;
                case "Pursuing":
                    return new Color(1f, 0.5f, 0f); // Orange
                case "Attacking":
                    return Color.red;
                case "Returning":
                    return Color.green;
                case "Disabled":
                    return Color.gray;
                default:
                    return Color.white;
            }
        }
        
        private void UpdatePheromoneCache()
        {
            // In a real implementation, this would copy pheromone data from the swarm manager
            // For now, this is just a placeholder
            pheromoneVisualizationCache.Clear();
            
            // Find all drones to sample their known pheromone deposits
            DroneACOSystem[] acoSystems = FindObjectsOfType<DroneACOSystem>();
            foreach (DroneACOSystem aco in acoSystems)
            {
                // In a real implementation, we would access the drone's pheromone data
                // Since we can't directly access private fields, this is just a visualization
                // of where drones have been recently
                
                // Add a pheromone marker at the drone's position
                Vector2Int cell = WorldToGrid(aco.transform.position);
                float strength = 1.0f;
                
                if (pheromoneVisualizationCache.ContainsKey(cell))
                {
                    pheromoneVisualizationCache[cell] += strength;
                }
                else
                {
                    pheromoneVisualizationCache[cell] = strength;
                }
            }
        }
        
        private Vector2Int WorldToGrid(Vector3 worldPos)
        {
            float cellSize = 10f; // Match the cell size used in ACO
            int x = Mathf.FloorToInt(worldPos.x / cellSize);
            int z = Mathf.FloorToInt(worldPos.z / cellSize);
            return new Vector2Int(x, z);
        }
        
        private Vector3 GridToWorld(Vector2Int cell)
        {
            float cellSize = 10f;
            float x = cell.x * cellSize + cellSize/2;
            float z = cell.y * cellSize + cellSize/2;
            return new Vector3(x, 0, z);
        }
        
        void OnDrawGizmos()
        {
            if (!Application.isPlaying || swarmManager == null) return;
            
            // Draw search area
            if (showSearchAreas)
            {
                Gizmos.color = searchAreaColor;
                Gizmos.DrawWireSphere(transform.position, swarmManager.searchAreaRadius);
            }
            
            // Draw swarm centroid
            if (showSwarmCentroid && swarmCentroid != Vector3.zero)
            {
                Gizmos.color = centroidColor;
                Gizmos.DrawSphere(swarmCentroid, 2f);
                
                // Draw lines from centroid to each drone
                DroneIdentifier[] allDrones = FindObjectsOfType<DroneIdentifier>();
                foreach (DroneIdentifier drone in allDrones)
                {
                    if (drone != null)
                    {
                        Gizmos.DrawLine(swarmCentroid, drone.transform.position);
                    }
                }
            }
            
            // Draw pheromone trails
            if (showPheromoneTrails)
            {
                foreach (var pheromone in pheromoneVisualizationCache)
                {
                    Vector3 pos = GridToWorld(pheromone.Key);
                    
                    // Adjust color alpha based on pheromone strength
                    float strength = Mathf.Min(pheromone.Value, 5f);
                    float alpha = strength / 5f;
                    Color color = new Color(pheromoneColor.r, pheromoneColor.g, pheromoneColor.b, alpha * pheromoneColor.a);
                    
                    Gizmos.color = color;
                    
                    // Draw a cube at the pheromone location
                    float size = 5f + strength * 2f;
                    Gizmos.DrawCube(new Vector3(pos.x, 0.1f, pos.z), new Vector3(size, 0.1f, size));
                }
            }
        }
    }
}
