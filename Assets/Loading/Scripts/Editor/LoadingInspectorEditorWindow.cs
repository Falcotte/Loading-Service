using AngryKoala.Services;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Loading
{
    public sealed class LoadingInspectorEditorWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("Angry Koala/Loading/Loading Inspector")]
        private static void OpenWindow()
        {
            GetWindow<LoadingInspectorEditorWindow>("Loading Inspector").Show();
        }

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (EditorApplication.isPlaying)
            {
                DrawRegistration();
            }
            else
            {
                EditorGUILayout.HelpBox("Enter Play Mode to inspect the registered service.", MessageType.Info);
            }
            EditorGUILayout.Space();
            DrawSetup();
            EditorGUILayout.EndScrollView();
        }

        private static void DrawRegistration()
        {
            EditorGUILayout.LabelField("Registered service", EditorStyles.boldLabel);
            if (!ServiceLocator.TryGet<ILoadingService>(out var service))
            {
                EditorGUILayout.HelpBox("No ILoadingService is registered.", MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("Implementation", service.GetType().Name);
            if (service is Component component)
            {
                EditorGUILayout.LabelField("Host", $"{component.gameObject.scene.name} / {component.name}");
            }
            EditorGUILayout.LabelField("Ready", service.IsReady ? "Yes" : "No");
            EditorGUILayout.LabelField("Busy", service.IsBusy ? "Yes" : "No");
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), service.Progress, $"{service.Progress:P0}");
            EditorGUILayout.LabelField("Last duration", $"{service.LastDurationMs:F1} ms");
            DrawActivity("Current operation", service.CurrentActivity);
            DrawActivity("Last failed operation", service.LastFailedActivity);
            if (!string.IsNullOrEmpty(service.LastError))
            {
                EditorGUILayout.HelpBox(service.LastError, MessageType.Error);
            }
        }

        private static void DrawActivity(string label, LoadingActivity? activity)
        {
            EditorGUILayout.LabelField(label, activity?.Operation ?? "None");
            if (activity?.SceneName != null)
            {
                EditorGUILayout.LabelField("Scene", activity.Value.SceneName);
            }
            if (activity?.StepName != null)
            {
                EditorGUILayout.LabelField("Step", activity.Value.StepName);
            }
        }

        private static void DrawSetup()
        {
            EditorGUILayout.LabelField("Automatic startup", EditorStyles.boldLabel);
#if UNITY_6000_6_OR_NEWER
            var services = FindObjectsByType<LoadingService>(FindObjectsInactive.Include);
#else
            var services = FindObjectsByType<LoadingService>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
            if (services.Length == 0)
            {
                EditorGUILayout.HelpBox("No LoadingService in the open scenes.", MessageType.Info);
            }
            foreach (var service in services)
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField(service.gameObject.scene.name, service, typeof(LoadingService), true);
                }
                using var serialized = new SerializedObject(service);
                if (!serialized.FindProperty("_initializeOnStart").boolValue)
                {
                    EditorGUILayout.LabelField("Manual startup. Check the configuration supplied by game code.");
                    continue;
                }
                var issues = LoadingSetupValidator.Validate(service);
                if (issues.Count == 0)
                {
                    EditorGUILayout.LabelField("No startup issues found.");
                }
                foreach (var issue in issues)
                {
                    EditorGUILayout.HelpBox($"{issue.Field} — {issue.Message}", issue.Severity);
                }
            }
        }
    }
}
