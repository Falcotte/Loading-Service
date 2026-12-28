using System;
using System.Collections.Generic;
using AngryKoala.Services;
using UnityEditor;
using UnityEngine;

namespace AngryKoala.Loading
{
    public sealed class LoadingInspectorEditorWindow : EditorWindow
    {
        private readonly List<(LoadingService service, bool automatic, IReadOnlyList<LoadingSetupIssue> issues)> _checks = new();
        private Vector2 _scroll;
        private double _nextCheck;

        private const double _checkInterval = 0.5;

        private void OnEnable() => Refresh();

        [MenuItem("Angry Koala/Loading/Loading Inspector")]
        private static void OpenWindow()
        {
            GetWindow<LoadingInspectorEditorWindow>("Loading Inspector").Show();
        }

        private void OnInspectorUpdate()
        {
            if (EditorApplication.timeSinceStartup >= _nextCheck)
            {
                Refresh();
            }
            Repaint();
        }

        private void Refresh()
        {
            _nextCheck = EditorApplication.timeSinceStartup + _checkInterval;
            _checks.Clear();
#if UNITY_6000_6_OR_NEWER
            var services = FindObjectsByType<LoadingService>(FindObjectsInactive.Include);
#else
            var services = FindObjectsByType<LoadingService>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
            foreach (var service in services)
            {
                using var serialized = new SerializedObject(service);
                bool automatic = serialized.FindProperty("_initializeOnStart").boolValue;
                var issues = automatic ? LoadingSetupValidator.Validate(service) : Array.Empty<LoadingSetupIssue>();
                _checks.Add((service, automatic, issues));
            }
        }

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

        private void DrawSetup()
        {
            EditorGUILayout.LabelField("Automatic startup", EditorStyles.boldLabel);
            if (_checks.Count == 0)
            {
                EditorGUILayout.HelpBox("No LoadingService in the open scenes.", MessageType.Info);
            }
            foreach (var (service, automatic, issues) in _checks)
            {
                if (!service)
                {
                    continue;
                }
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField(service.gameObject.scene.name, service, typeof(LoadingService), true);
                }
                if (!automatic)
                {
                    EditorGUILayout.LabelField("Manual startup. Check the configuration supplied by game code.");
                    continue;
                }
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
