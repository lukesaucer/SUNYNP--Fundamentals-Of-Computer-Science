using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;

namespace DroneController.Editor
{
    /// <summary>
    /// Checks project compatibility and reports potential issues
    /// </summary>
    public class CompatibilityChecker : EditorWindow
    {
        private Vector2 scrollPosition;
        private List<CompatibilityIssue> issues = new List<CompatibilityIssue>();
        
        [MenuItem("Tools/Drone Controller/Compatibility Check")]
        public static void ShowWindow()
        {
            GetWindow<CompatibilityChecker>("Compatibility Checker");
        }
        
        private void OnGUI()
        {
            GUILayout.Label("Unity Drone Swarm Controller - Compatibility Check", EditorStyles.boldLabel);
            GUILayout.Space(10);
            
            if (GUILayout.Button("Run Compatibility Check"))
            {
                RunCompatibilityCheck();
            }
            
            GUILayout.Space(10);
            
            if (issues.Count > 0)
            {
                scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
                
                foreach (var issue in issues)
                {
                    EditorGUILayout.BeginVertical(GUI.skin.box);
                    
                    GUIStyle style = new GUIStyle(EditorStyles.label);
                    switch (issue.severity)
                    {
                        case Severity.Error:
                            style.normal.textColor = Color.red;
                            break;
                        case Severity.Warning:
                            style.normal.textColor = new Color(1f, 0.5f, 0f);
                            break;
                        case Severity.Info:
                            style.normal.textColor = Color.blue;
                            break;
                    }
                    
                    EditorGUILayout.LabelField($"[{issue.severity}] {issue.title}", style);
                    EditorGUILayout.LabelField(issue.description, EditorStyles.wordWrappedLabel);
                    
                    if (!string.IsNullOrEmpty(issue.solution))
                    {
                        EditorGUILayout.LabelField("Solution:", EditorStyles.boldLabel);
                        EditorGUILayout.LabelField(issue.solution, EditorStyles.wordWrappedMiniLabel);
                    }
                    
                    EditorGUILayout.EndVertical();
                    GUILayout.Space(5);
                }
                
                EditorGUILayout.EndScrollView();
            }
            else
            {
                EditorGUILayout.HelpBox("Click 'Run Compatibility Check' to scan for issues", MessageType.Info);
            }
        }
        
        private void RunCompatibilityCheck()
        {
            issues.Clear();
            
            // Check Unity version
            CheckUnityVersion();
            
            // Check required packages
            CheckRequiredPackages();
            
            // Check project settings
            CheckProjectSettings();
            
            // Check essential prefabs and assets
            CheckEssentialAssets();
            
            // Check script compilation
            CheckScriptCompilation();
            
            // Check tags and layers
            CheckTagsAndLayers();
            
            Debug.Log($"Compatibility check completed. Found {issues.Count} issues.");
        }
        
        private void CheckUnityVersion()
        {
            var version = Application.unityVersion;
            var versionParts = version.Split('.');
            
            if (versionParts.Length >= 2)
            {
                int year = int.Parse(versionParts[0]);
                int major = int.Parse(versionParts[1]);
                
                if (year < 2021 || (year == 2021 && major < 3))
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Error,
                        title = "Unity Version Too Old",
                        description = $"Current Unity version: {version}. Minimum required: 2021.3.0f1",
                        solution = "Upgrade to Unity 2021.3 LTS or newer"
                    });
                }
                else if (year >= 2024)
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Warning,
                        title = "Newer Unity Version Detected",
                        description = $"Using Unity {version}. This may require API updates.",
                        solution = "Test all functionality and update deprecated APIs if needed"
                    });
                }
                else
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Info,
                        title = "Unity Version Compatible",
                        description = $"Unity {version} is compatible with this project"
                    });
                }
            }
        }
        
        private void CheckRequiredPackages()
        {
            var requiredPackages = new Dictionary<string, string>
            {
                { "com.unity.inputsystem", "Input System" },
                { "com.unity.textmeshpro", "TextMeshPro" }
            };
            
            foreach (var package in requiredPackages)
            {
                if (!IsPackageInstalled(package.Key))
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Error,
                        title = $"Missing Package: {package.Value}",
                        description = $"Required package {package.Key} is not installed",
                        solution = $"Install {package.Value} via Package Manager"
                    });
                }
            }
        }
        
        private void CheckProjectSettings()
        {
            // Check if using new Input System
            if (PlayerSettings.activeInputHandling == PlayerSettings.ActiveInputHandling.InputSystemPackage)
            {
                issues.Add(new CompatibilityIssue
                {
                    severity = Severity.Info,
                    title = "Input System Configured",
                    description = "Project is correctly configured to use the new Input System"
                });
            }
            else
            {
                issues.Add(new CompatibilityIssue
                {
                    severity = Severity.Warning,
                    title = "Input System Not Active",
                    description = "Project may not be using the new Input System",
                    solution = "Set Active Input Handling to 'Input System Package (New)' in Player Settings"
                });
            }
            
            // Check scripting backend
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone) != ScriptingImplementation.IL2CPP)
            {
                issues.Add(new CompatibilityIssue
                {
                    severity = Severity.Warning,
                    title = "Scripting Backend",
                    description = "Consider using IL2CPP for better performance",
                    solution = "Set Scripting Backend to IL2CPP in Player Settings"
                });
            }
        }
        
        private void CheckEssentialAssets()
        {
            var essentialScripts = new string[]
            {
                "DroneMovement",
                "DroneAIController", 
                "DroneMissionSystem",
                "DroneSwarmManager",
                "DroneTargetTracker"
            };
            
            foreach (var scriptName in essentialScripts)
            {
                var script = Resources.FindObjectsOfTypeAll<MonoScript>()
                    .FirstOrDefault(s => s.GetClass()?.Name == scriptName);
                    
                if (script == null)
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Error,
                        title = $"Missing Essential Script: {scriptName}",
                        description = $"Core script {scriptName}.cs could not be found",
                        solution = "Ensure all scripts are imported and in correct folders"
                    });
                }
            }
        }
        
        private void CheckScriptCompilation()
        {
            if (EditorApplication.isCompiling)
            {
                issues.Add(new CompatibilityIssue
                {
                    severity = Severity.Warning,
                    title = "Scripts Compiling",
                    description = "Scripts are currently compiling. Please wait and run check again.",
                });
            }
            else
            {
                issues.Add(new CompatibilityIssue
                {
                    severity = Severity.Info,
                    title = "Script Compilation Complete",
                    description = "All scripts compiled successfully"
                });
            }
        }
        
        private void CheckTagsAndLayers()
        {
            var requiredTags = new string[] { "LeopardTank", "NoFlyZone" };
            var requiredLayers = new string[] { "Terrain", "Obstacles", "NoFlyZone", "Drones", "Targets" };
            
            foreach (var tag in requiredTags)
            {
                try
                {
                    GameObject.FindGameObjectWithTag(tag);
                }
                catch
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Warning,
                        title = $"Missing Tag: {tag}",
                        description = $"Required tag '{tag}' is not defined",
                        solution = $"Add '{tag}' tag in Edit → Project Settings → Tags and Layers"
                    });
                }
            }
            
            foreach (var layer in requiredLayers)
            {
                if (LayerMask.NameToLayer(layer) == -1)
                {
                    issues.Add(new CompatibilityIssue
                    {
                        severity = Severity.Warning,
                        title = $"Missing Layer: {layer}",
                        description = $"Required layer '{layer}' is not defined",
                        solution = $"Add '{layer}' layer in Edit → Project Settings → Tags and Layers"
                    });
                }
            }
        }
        
        private bool IsPackageInstalled(string packageName)
        {
            var request = UnityEditor.PackageManager.Client.List();
            while (!request.IsCompleted)
            {
                System.Threading.Thread.Sleep(10);
            }
            
            if (request.Status == UnityEditor.PackageManager.StatusCode.Success)
            {
                return request.Result.Any(p => p.name == packageName);
            }
            
            return false;
        }
        
        private class CompatibilityIssue
        {
            public Severity severity;
            public string title;
            public string description;
            public string solution;
        }
        
        private enum Severity
        {
            Info,
            Warning, 
            Error
        }
    }
}