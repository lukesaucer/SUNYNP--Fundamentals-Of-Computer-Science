using UnityEngine;

public class TreeColliderGenerator : MonoBehaviour
{
    public LayerMask treeLayer;
    public float trunkRadius = 0.5f;
    public float trunkHeight = 4f;
    public float canopyRadius = 2f;
    
    void Start()
    {
        Terrain terrain = GetComponent<Terrain>();
        if (terrain == null) return;
        
        TerrainData terrainData = terrain.terrainData;
        TreeInstance[] trees = terrainData.treeInstances;
        
        foreach (TreeInstance tree in trees)
        {
            // Convert to world position
            Vector3 worldPos = Vector3.Scale(tree.position, terrainData.size) + terrain.transform.position;
            
            // Create collider object
            GameObject collider = new GameObject("TreeCollider");
            collider.transform.position = worldPos;
            collider.layer = (int)Mathf.Log(treeLayer.value, 2); // Convert layer mask to layer index with explicit cast
            
            // Add trunk collider
            CapsuleCollider trunk = collider.AddComponent<CapsuleCollider>();
            trunk.center = new Vector3(0, trunkHeight/2, 0);
            trunk.radius = trunkRadius;
            trunk.height = trunkHeight;
            
            // Add canopy collider
            SphereCollider canopy = collider.AddComponent<SphereCollider>();
            canopy.center = new Vector3(0, trunkHeight, 0);
            canopy.radius = canopyRadius;
        }
    }
}
