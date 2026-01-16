using UnityEngine;
using UnityEditor;
using System.IO;

namespace DroneController.Editor
{
    /// <summary>
    /// Automatically sets up the project when imported from GitHub
    /// </summary>
    [InitializeOnLoad]
    public class ProjectSetupHelper
    {
        private const string SETUP_COMPLETE_KEY = "DroneController.SetupComplete";
        private const string PROJECT_VERSION = "1.0.0";
        
        static ProjectSetupHelper()
        {
            // Check if this is the first time opening the project
            if (!EditorPrefs.GetBool(SETUP_COMPLETE_KEY, false))
            {
                EditorApplication.delayCall += PerformFirstTimeSetup;
            }
        }
        
        [MenuItem("Tools/Drone Controller/Setup Project")]
        public static void ManualSetup()
        {
            PerformFirstTimeSetup();
        }
        
        private static void PerformFirstTimeSetup()
        {
            Debug.Log("=== Drone Swarm Controller - First Time Setup ===");
            
            try
            {
                // Create folder structure
                CreateFolderStructure();
                
                // Configure project settings
                ConfigureProjectSettings();
                
                // Create essential tags and layers
                CreateTagsAndLayers();
                
                // Setup physics settings
                ConfigurePhysicsSettings();
                
                // Setup input system
                ConfigureInputSystem();
                
                // Create demo scene setup guide
                CreateDemoSceneTemplate();
                
                // Mark setup as complete
                EditorPrefs.SetBool(SETUP_COMPLETE_KEY, true);
                EditorPrefs.SetString("DroneController.ProjectVersion", PROJECT_VERSION);
                
                Debug.Log("=== Setup Complete! ===");
                
                // Show welcome dialog
                EditorUtility.DisplayDialog(
                    "Drone Swarm Controller Setup",
                    "Project setup completed successfully!\n\n" +
                    "Next steps:\n" +
                    "1. Check the Console for any remaining issues\n" +
                    "2. Create your first scene using Tools → Drone Controller → Create Demo Scene\n" +
                    "3. Run Tools → Drone Controller → Compatibility Check to verify everything is working\n\n" +
                    "See PROJECT_SETUP.md for detailed instructions.",
                    "OK"
                );
            }
            catch (System.Exception e)
            {
                Debug.LogError($"Setup failed: {e.Message}");
                EditorUtility.DisplayDialog("Setup Failed", 
                    $"Project setup encountered an error:\n{e.Message}\n\nPlease check the console and try manual setup.", 
                    "OK");
            }
        }
        
        private static void CreateFolderStructure()
        {
            Debug.Log("Creating folder structure...");
            
            var folders = new string[]
            {
                "Assets/Scripts/Core",
                "Assets/Scripts/Swarm", 
                "Assets/Scripts/AI",
                "Assets/Scripts/Effects",
                "Assets/Scripts/UI",
                "Assets/Scripts/Helpers",
                "Assets/Prefabs/Drones",
                "Assets/Prefabs/Effects",
                "Assets/Materials",
                "Assets/Audio",
                "Assets/Scenes",
                "Assets/ScriptableObjects",
                "Assets/Documentation"
            };
            
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    // Create .gitkeep file to preserve empty folders
                    File.WriteAllText(Path.Combine(folder, ".gitkeep"), "");
                }
            }
            
            AssetDatabase.Refresh();
        }
        
        private static void ConfigureProjectSettings()
        {
            Debug.Log("Configuring project settings...");
            
            // Set company and product name
            PlayerSettings.companyName = "Your Company";
            PlayerSettings.productName = "Drone Swarm Controller";
            
            // Configure for optimal performance
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.Standalone, ApiCompatibilityLevel.NET_Standard_2_1);
            
            // Set default icon (if available)
            // PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, icons);
        }
        
        private static void CreateTagsAndLayers()
        {
            Debug.Log("Creating tags and layers...");
            
            // Required tags
            var requiredTags = new string[] { "LeopardTank", "NoFlyZone", "Drone" };
            
            // Get the TagManager asset
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var tagsProp = tagManager.FindProperty("tags");
            
            foreach (var tag in requiredTags)
            {
                if (!HasTag(tag))
                {
                    tagsProp.arraySize++;
                    var newTagProp = tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1);
                    newTagProp.stringValue = tag;
                    Debug.Log($"Created tag: {tag}");
                }
            }
            
            // Required layers
            var requiredLayers = new string[] 
            { 
                "Terrain",      // Layer 8
                "Obstacles",    // Layer 9 
                "NoFlyZone",    // Layer 10
                "Drones",       // Layer 11
                "Targets"       // Layer 12
            };
            
            var layersProp = tagManager.FindProperty("layers");
            int startingLayer = 8;
            
            for (int i = 0; i < requiredLayers.Length; i++)
            {
                var layerIndex = startingLayer + i;
                if (layerIndex < 32) // Unity has max 32 layers
                {
                    var layerProp = layersProp.GetArrayElementAtIndex(layerIndex);
                    if (string.IsNullOrEmpty(layerProp.stringValue))
                    {
                        layerProp.stringValue = requiredLayers[i];
                        Debug.Log($"Created layer {layerIndex}: {requiredLayers[i]}");
                    }
                }
            }
            
            tagManager.ApplyModifiedProperties();
        }
        
        private static bool HasTag(string tag)
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var tagsProp = tagManager.FindProperty("tags");
            
            for (int i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag)
                    return true;
            }
            
            return false;
        }
        
        private static void ConfigurePhysicsSettings()
        {
            Debug.Log("Configuring physics settings...");
            
            // Optimize physics for drone simulation
            Physics.defaultSolverIterations = 6;
            Physics.defaultSolverVelocityIterations = 1;
            Physics.sleepThreshold = 0.005f;
            Physics.defaultContactOffset = 0.01f;
            
            // Set reasonable gravity for drones
            Physics.gravity = new Vector3(0, -9.81f, 0);
        }
        
        private static void ConfigureInputSystem()
        {
            Debug.Log("Configuring input system...");
            
            // Try to set input system as active
            try
            {
                PlayerSettings.activeInputHandling = PlayerSettings.ActiveInputHandling.InputSystemPackage;
                Debug.Log("Input System configured successfully");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Could not configure Input System: {e.Message}");
            }
        }
        
        private static void CreateDemoSceneTemplate()
        {
            string templatePath = "Assets/Documentation/DemoSceneSetup.md";
            
            if (!File.Exists(templatePath))
            {
                string content = @"# Demo Scene Setup Guide

## Quick Setup Steps:

1. Create new scene (File → New Scene → 3D Core)
2. Save as 'DroneSwarmDemo'

## Add these GameObjects:

### 1. DroneSwarmManager (Empty GameObject)
- Add Components:
  - DroneSwarmManager
  - DroneSwarmCoordinator  
  - DroneSwarmVisualizer

### 2. Environment Setup
- Create Plane (3D Object → Plane) - Scale to (20, 1, 20)
- Tag as 'Terrain', Layer 'Terrain'

### 3. Target Setup  
- Create Cube (3D Object → Cube)
- Tag as 'LeopardTank', Layer 'Targets'
- Position at (50, 0.5, 50)

### 4. Base Location
- Create empty GameObject named 'BaseLocation'
- Position at (0, 10, 0)

### 5. Configure DroneSwarmManager
- Drone Prefab: Create from PROJECT_SETUP.md instructions
- Swarm Size: 5
- Base Location: Assign BaseLocation GameObject
- Target To Hunt: Assign the Cube
- Search Area Radius: 100

## Test the Setup:
1. Press Play
2. Press Space to start search
3. Watch drones find and attack target

For detailed instructions, see PROJECT_SETUP.md
";
                File.WriteAllText(templatePath, content);
                AssetDatabase.Refresh();
                Debug.Log($"Created demo scene template at {templatePath}");
            }
        }
        
        [MenuItem("Tools/Drone Controller/Create Demo Scene")]
        public static void CreateDemoScene()
        {
            // Create new scene
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects);
            
            // Save scene
            string scenePath = "Assets/Scenes/DroneSwarmDemo.unity";
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenePath);
            
            // Create basic objects
            CreateDemoSceneObjects();
            
            Debug.Log($"Demo scene created at {scenePath}");
            EditorUtility.DisplayDialog("Demo Scene Created",
                "Demo scene has been created with basic setup.\n\n" +
                "You still need to:\n" +
                "1. Create and assign drone prefab\n" +
                "2. Configure DroneSwarmManager settings\n\n" +
                "See Assets/Documentation/DemoSceneSetup.md for details.",
                "OK");
        }
        
        private static void CreateDemoSceneObjects()
        {
            // Create SwarmManager
            var swarmManager = new GameObject("DroneSwarmManager");
            swarmManager.AddComponent<DroneController.DroneSwarmManager>();
            
            // Create ground
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(20, 1, 20);
            ground.layer = LayerMask.NameToLayer("Terrain");
            
            // Create target
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.name = "Target";
            target.transform.position = new Vector3(50, 0.5f, 50);
            target.tag = "LeopardTank";
            target.layer = LayerMask.NameToLayer("Targets");
            
            // Create base location
            var baseLocation = new GameObject("BaseLocation");
            baseLocation.transform.position = new Vector3(0, 10, 0);
            
            Selection.activeGameObject = swarmManager;
        }
        
        [MenuItem("Tools/Drone Controller/Reset Project Setup")]
        public static void ResetSetup()
        {
            if (EditorUtility.DisplayDialog("Reset Setup",
                "This will reset the project setup and run it again.\n\n" +
                "Are you sure you want to continue?",
                "Yes", "No"))
            {
                EditorPrefs.DeleteKey(SETUP_COMPLETE_KEY);
                PerformFirstTimeSetup();
            }
        }
    }
}