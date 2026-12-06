using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Положи в Assets/Editor/BulkRename.cs, запуск: Tools -> Bulk Rename Classes
// Перед запуском закоммить в git. Можно запускать повторно: уже переехавшие классы находятся по новому имени.
public static class BulkRename
{
    const string S = "Assets/Scripts/";

    // старое имя, новое имя, папка
    static readonly (string oldName, string newName, string folder)[] map =
    {
        // ---------- UI: Base ----------
        ("UIBase",                  "ViewBase",                  S + "UI/Base"),
        // ---------- UI: Chicken ----------
        ("ChickenCollectorUIBase",  "ChickenCollectorViewBase",  S + "UI/Chicken"),
        ("ChickenGoalUI",           "ChickenGoalView",           S + "UI/Chicken"),
        // ---------- UI: Bot ----------
        ("BotUI",                   "BotView",                   S + "UI/Bot"),
        // ---------- UI: Player / HUD / Race ----------
        ("PlayerUI",                "PlayerView",                S + "UI/Player"),
        ("Speedometer",             "Speedometer",               S + "UI/HUD"),
        ("RaceResultsView",         "RaceResultsView",           S + "UI/Race"),
        // ---------- UI: Menu / Settings ----------
        ("MenuAudioSettingsUI",     "MenuAudioSettingsView",     S + "UI/Settings"),
        ("CameraSettingsUI",        "CameraSettingsView",        S + "UI/Settings"),
        ("PauseBehaviour",          "PauseBehaviour",            S + "UI/Pause"),
        ("TMPHoverEffect",          "TMPHoverEffect",            S + "UI/Effects"),
        // ---------- UI: Building menu ----------
        ("BuildingMenuView",        "BuildingMenuView",          S + "UI/BuildingMenu"),
        ("BuildingMenuBinding",     "BuildingMenuBinding",       S + "UI/BuildingMenu"),
        ("BuildingMenuButton",      "BuildingMenuButton",        S + "UI/BuildingMenu"),
        // ---------- UI: Profile / Save slots (MVP) ----------
        ("SaveSlotView",            "SaveSlotView",              S + "UI/Profile"),
        ("SaveSlotsPresenter",      "SaveSlotsPresenter",        S + "UI/Profile"),
        ("NewProfileDialog",        "NewProfileDialog",          S + "UI/Profile"),
        ("NewProfileGate",          "NewProfileGate",            S + "UI/Profile"),
        // ---------- Tutorial ----------
        ("TutorialHintBox",         "TutorialHintView",          S + "Tutorial"),
        ("TutorialHintManager",     "TutorialHintManager",       S + "Tutorial"),
        ("TutorialHintType",        "TutorialHintType",          S + "Tutorial"),

        // ---------- Chicken ----------
        ("ChickenCollectorBase",    "ChickenCollectorBase",      S + "Chicken/Collectors"),
        ("BotChickenCollector",     "BotChickenCollector",       S + "Chicken/Collectors"),
        ("BotHitChickenDropper",    "BotHitChickenDropper",      S + "Chicken/Collectors"),
        ("ChickenQuest",            "ChickenQuest",              S + "Chicken/Quests"),

        // ---------- Data: SO ----------
        ("GameDataSO",              "GameDataSO",                S + "Data/Base"),
        ("BotDataSO",               "BotDataSO",                 S + "Data/Bot"),
        ("PlayerDataSO",            "PlayerDataSO",              S + "Data/Player"),
        ("GameSettingsSO",          "GameSettingsSO",            S + "Data/Settings"),
        ("VehiclesSettingsSO",        "VehiclesSettingsSO",        S + "Data/Settings"),
        ("VehiclesSettingsSO",      "VehiclesSettingsSO",        S + "Data/Settings"),
        ("BuildingMenuConfig",      "BuildingMenuConfig",        S + "Data/Config"),

        // ---------- Events (ScriptableObject-каналы) ----------
        ("ZoneEventBase",           "ZoneEventBase",             S + "Events/Zone"),
        ("BotZoneEventSO",          "BotZoneEventSO",            S + "Events/Zone"),
        ("PlayerZoneEventSO",       "PlayerZoneEventSO",         S + "Events/Zone"),
        ("PlayerInteractionZoneSO", "PlayerInteractionZoneSO",   S + "Events/Zone"),
        ("RaceEventChannelSO",      "RaceEventChannelSO",        S + "Events/Race"),

        // ---------- Entities (интерфейсы отдельно от реализаций) ----------
        ("IEntity",                 "IEntity",                   S + "Entities/Interfaces"),
        ("IEntityRegistry",         "IEntityRegistry",           S + "Entities/Interfaces"),
        ("IMovement",               "IMovement",                 S + "Entities/Interfaces"),
        ("IPlayerMovement",         "IPlayerMovement",           S + "Entities/Interfaces"),
        ("EntityRegistry",          "EntityRegistry",            S + "Entities/Registry"),

        // ---------- Player ----------
        ("Player",                  "Player",                    S + "Player"),
        ("PlayerSkin",              "PlayerSkin",                S + "Player"),
        ("PlayerMovement",          "PlayerMovement",            S + "Player/Movement"),
        ("PlayerInputController",   "PlayerInputController",     S + "Player/Input"),
        ("PlayerInputService",      "PlayerInputService",        S + "Player/Input"),
        ("PlayerFootstepAudio",     "PlayerFootstepAudio",       S + "Audio/Player"),

        // ---------- Vehicles ----------
        ("Vechicle", "VehicleEntity", S + "Vehicles"),
        ("VehicleController",       "VehicleController",         S + "Vehicles"),
        ("VehicleSpawner",          "VehicleSpawner",            S + "Vehicles"),
        ("VehicleUnstuck",          "VehicleUnstuck",            S + "Vehicles"),
        ("UFOController",           "UFOController",             S + "Vehicles/UFO"),

        // ---------- Camera ----------
        ("CameraController",        "CameraController",          S + "Camera"),
        ("LookAtCameraController",  "LookAtCameraController",    S + "Camera"),

        // ---------- Race / Track ----------
        ("Race",                    "Race",                      S + "Race"),
        ("TrackGenerator",          "TrackGenerator",            S + "Track/Generation"),
        ("TrackGen",                "TrackGen",                  S + "Track/Generation"),
        ("RoadBuilder",             "RoadBuilder",               S + "Track/Generation"),
        ("AdvancedSplineRoad",      "AdvancedSplineRoad",        S + "Track/Spline"),
        ("SplineMeshBender",        "SplineMeshBender",          S + "Track/Spline"),
        ("TrackWaypoint",           "TrackWaypoint",             S + "Track/Waypoints"),

        // ---------- Audio ----------
        ("MusicController",         "MusicController",           S + "Audio"),
        ("TrackAudio",              "TrackAudio",                S + "Audio"),
        ("ChickenAudio",            "ChickenAudio",              S + "Audio"),
        ("BuildingQuestMusic",      "BuildingQuestMusic",        S + "Audio"),

        // ---------- Save / Settings ----------
        ("GameSettingsLoader",      "GameSettingsLoader",        S + "Save/Settings"),
        ("GameSettingsSaver",       "GameSettingsSaver",         S + "Save/Settings"),
        ("GameSettingsSaveService", "GameSettingsSaveService",   S + "Save/Services"),
        ("UserProfileSaveService",  "UserProfileSaveService",    S + "Save/Services"),
        ("JsonFileGateway",         "JsonFileGateway",           S + "Save/IO"),
        ("ReflectionSerializer",    "ReflectionSerializer",      S + "Save/IO"),
        ("SaveSlotInfo",            "SaveSlotInfo",              S + "Save/Data"),
        ("UserProfileSO",           "UserProfileSO",             S + "Save/Data"),

        // ---------- Localization ----------
        ("MenuLocalization",        "MenuLocalization",          S + "Localization"),
        ("MenuTranslationsSO",      "MenuTranslationsSO",        S + "Localization"),

        // ---------- Bootstrap / Scenes ----------
        ("BootstrapLoader",         "BootstrapLoader",           S + "Bootstrap"),
        ("SceneLoaderByClick",      "SceneLoaderByClick",        S + "Bootstrap"),
        ("GameState",               "GameState",                 S + "Bootstrap"),
        ("Gate",                    "Gate",                      S + "Bootstrap"),

        // ---------- Installers (Zenject) ----------
        ("ProjectAudioInstaller",   "ProjectAudioInstaller",     S + "Installers"),

        // ---------- Debug ----------
        ("TestMenuController",      "TestMenuController",        S + "Debug"),
        ("TesterSettingsPanel",     "TesterSettingsPanel",       S + "Debug"),
    };

    [MenuItem("Tools/Bulk Rename Classes")]
    static void Run()
    {
        EditorApplication.LockReloadAssemblies();
        try
        {
            // 1. найти пути скриптов ДО любых изменений (по старому имени, иначе по новому)
            var paths = new Dictionary<string, string>();
            foreach (var m in map)
            {
                if (paths.ContainsKey(m.newName)) continue;
                var p = Find(m.oldName) ?? Find(m.newName);
                if (p != null) paths[m.newName] = p;
                else Debug.LogWarning($"[BulkRename] Файл не найден: {m.oldName}.cs (класс лежит в чужом файле или имя файла другое?)");
            }

            // 2. заменить имена классов в коде (кроме самого этого скрипта)
            foreach (var f in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(f) == "BulkRename.cs") continue;
                var t = File.ReadAllText(f);
                var o = t;
                foreach (var m in map)
                    if (m.oldName != m.newName)
                        t = Regex.Replace(t, $@"\b{Regex.Escape(m.oldName)}\b", m.newName);
                if (t != o) File.WriteAllText(f, t);
            }

            // 3. переименовать и переместить через AssetDatabase (.meta и GUID сохраняются)
            foreach (var m in map)
            {
                if (!paths.TryGetValue(m.newName, out var path)) continue;
                paths.Remove(m.newName);

                if (Path.GetFileNameWithoutExtension(path) != m.newName)
                {
                    var err = AssetDatabase.RenameAsset(path, m.newName);
                    if (!string.IsNullOrEmpty(err)) { Debug.LogError($"[BulkRename] Rename {m.oldName}: {err}"); continue; }
                    path = Path.GetDirectoryName(path).Replace('\\', '/') + "/" + m.newName + ".cs";
                }

                EnsureFolder(m.folder);
                var dest = m.folder + "/" + m.newName + ".cs";
                if (path == dest) continue;
                var err2 = AssetDatabase.MoveAsset(path, dest);
                if (!string.IsNullOrEmpty(err2)) Debug.LogError($"[BulkRename] Move {m.newName}: {err2}");
            }
        }
        finally
        {
            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        Debug.Log("[BulkRename] Готово");
    }

    static string Find(string name)
    {
        foreach (var g in AssetDatabase.FindAssets(name + " t:MonoScript"))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.StartsWith("Assets/") && Path.GetFileNameWithoutExtension(p) == name)
                return p;
        }
        return null;
    }

    static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        var parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}