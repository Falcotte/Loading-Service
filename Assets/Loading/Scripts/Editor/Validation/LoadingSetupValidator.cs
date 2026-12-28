using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AngryKoala.Loading
{
    public static class LoadingSetupValidator
    {
        /// <summary>
        /// Checks automatic startup without opening any scenes. In Edit Mode only the service's
        /// own scene is known to be loaded when startup begins.
        /// </summary>
        public static IReadOnlyList<LoadingSetupIssue> Validate(Component component)
        {
            if (component == null)
            {
                throw new ArgumentNullException(nameof(component));
            }
            if (component is not LoadingService service)
            {
                return Array.Empty<LoadingSetupIssue>();
            }

            var enabledScenes = new List<string>();
            foreach (var scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrEmpty(scene.path) &&
                    AssetDatabase.GetMainAssetTypeAtPath(scene.path) == typeof(SceneAsset))
                {
                    enabledScenes.Add(Path.GetFileNameWithoutExtension(scene.path));
                }
            }

            var preloadedScenes = new List<string>();
            if (Application.isPlaying)
            {
                for (int index = 0; index < SceneManager.sceneCount; index++)
                {
                    Scene scene = SceneManager.GetSceneAt(index);
                    if (scene.isLoaded)
                    {
                        preloadedScenes.Add(scene.name);
                    }
                }
            }
            Scene host = service.gameObject.scene;
            string hostName = host.IsValid() && host.isLoaded ? host.name : null;
            return CheckStartup(service, enabledScenes, preloadedScenes, hostName);
        }

        internal static IReadOnlyList<LoadingSetupIssue> CheckStartup(LoadingService service,
            IReadOnlyList<string> enabledScenes, IReadOnlyList<string> preloadedScenes, string hostName = null)
        {
            using var serialized = new SerializedObject(service);
            if (!serialized.FindProperty("_initializeOnStart").boolValue)
            {
                // Configure can replace the serialized list before manual initialization.
                return Array.Empty<LoadingSetupIssue>();
            }

            var loaded = new HashSet<string>(preloadedScenes, StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(hostName))
            {
                loaded.Add(hostName);
            }
            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in enabledScenes)
            {
                if (!available.Add(name))
                {
                    ambiguous.Add(name);
                }
            }

            var issues = new List<LoadingSetupIssue>();
            var active = serialized.FindProperty("_activeSceneName");
            string activeName = active.stringValue;
            bool includesActive = loaded.Contains(activeName);
            var scenes = serialized.FindProperty("_sceneNames");
            for (int index = 0; index < scenes.arraySize; index++)
            {
                var element = scenes.GetArrayElementAtIndex(index);
                string name = element.stringValue;
                includesActive |= string.Equals(activeName, name, StringComparison.OrdinalIgnoreCase);
                if (!CheckName(element, issues) || loaded.Contains(name))
                {
                    continue;
                }
                if (!available.Contains(name))
                {
                    issues.Add(new LoadingSetupIssue("UnavailableScene", element.propertyPath,
                        $"Enable '{name}' in the build scene list or preload it before initialization."));
                }
                else if (ambiguous.Contains(name))
                {
                    issues.Add(new LoadingSetupIssue("AmbiguousScene", element.propertyPath,
                        $"Multiple enabled scenes are named '{name}'. Use unique scene names.", MessageType.Warning));
                }
            }
            if (CheckName(active, issues) && !includesActive)
            {
                issues.Add(new LoadingSetupIssue("UnavailableActiveScene", active.propertyPath,
                    $"Add '{activeName}' to the startup list or preload it before initialization."));
            }
            return issues;
        }

        private static bool CheckName(SerializedProperty property, List<LoadingSetupIssue> issues)
        {
            string name = property.stringValue;
            if (string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\'))
            {
                issues.Add(new LoadingSetupIssue("InvalidSceneName", property.propertyPath,
                    "Supply a scene name without a path."));
                return false;
            }
            return true;
        }
    }
}
