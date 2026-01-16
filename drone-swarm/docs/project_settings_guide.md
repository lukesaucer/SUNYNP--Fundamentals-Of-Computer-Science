# Critical ProjectSettings Files to Commit

## ✅ MUST Include These Files

These ProjectSettings files are essential and should be committed:

```
ProjectSettings/
├── AudioManager.asset           # Audio configuration
├── ClusterInputManager.asset    # Cluster settings
├── DynamicsManager.asset        # Physics settings
├── EditorBuildSettings.asset    # Build scenes list
├── EditorSettings.asset         # Editor preferences
├── GraphicsSettings.asset       # Rendering settings
├── InputManager.asset          # Legacy input (keep for compatibility)
├── NavMeshAreas.asset          # AI Navigation areas
├── NetworkManager.asset        # Networking settings
├── Physics2DSettings.asset     # 2D physics settings
├── PresetManager.asset         # Preset configurations
├── ProjectSettings.asset       # Core project settings
├── ProjectVersion.txt          # Unity version info
├── QualitySettings.asset       # Quality levels
├── TagManager.asset           # Tags and Layers (CRITICAL!)
├── TimeManager.asset          # Time and physics settings
├── UnityConnectSettings.asset  # Unity Services
├── VFXManager.asset           # Visual effects settings
└── XRSettings.asset           # XR/VR settings
```

## ⚠️ Files to Check Carefully

These may contain local paths or user-specific data:
- `EditorSettings.asset` - Check for local paths
- `ProjectSettings.asset` - Usually safe but review

## ❌ Never Commit These

```
ProjectSettings/
├── Packages/            # Generated package cache
├── ProjectSettingsIL2CPP.asset  # IL2CPP cache
└── boot.config         # Runtime configuration
```