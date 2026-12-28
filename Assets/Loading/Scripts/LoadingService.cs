using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AngryKoala.Services;
using AngryKoala.Signals;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AngryKoala.Loading
{
    public sealed class LoadingService : BaseService<ILoadingService>, ILoadingService
    {
        [SerializeField] private bool _initializeOnStart = true;
        [SerializeField] private List<string> _sceneNames = new() { "UIScene", "GameScene" };
        [SerializeField] private string _activeSceneName = "GameScene";

        public bool IsReady { get; private set; }
        public bool IsBusy => _pending != null;
        public float Progress { get; private set; }
        public string LastError { get; private set; }
        public double LastDurationMs { get; private set; }
        public LoadingActivity? CurrentActivity { get; private set; }
        public LoadingActivity? LastFailedActivity { get; private set; }

        private readonly List<(string name, Func<CancellationToken, Task> run)> _steps = new();
        private readonly object _readinessOwner = new();
        private bool _registrationRejected;
        private TaskCompletionSource<bool> _pending;
        private (string operation, string source, string destination) _request;
        private CancellationToken _lifetime;
        private int _total;
        private int _completed;

        private const float _beforeReady = 0.99f;

        protected override void Awake()
        {
            _lifetime = destroyCancellationToken;
            base.Awake();
            if (_autoRegister && ServiceLocator.TryGet<ILoadingService>(out var registered) &&
                !ReferenceEquals(registered, this))
            {
                _registrationRejected = true;
                enabled = false;
            }
        }

        private async void Start()
        {
            if (!_initializeOnStart || _registrationRejected)
            {
                return;
            }

            try
            {
                await InitializeAsync();
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        public void Configure(IReadOnlyList<string> scenes, string activeSceneName, bool initializeOnStart)
        {
            if (scenes == null)
            {
                throw new ArgumentNullException(nameof(scenes));
            }
            EnsureConfigurable();
            ValidateSceneName(activeSceneName);
            _sceneNames = new List<string>(scenes);
            _activeSceneName = activeSceneName;
            _initializeOnStart = initializeOnStart;
        }

        public void AddStep(Func<CancellationToken, Task> step) => AddStep($"Step {_steps.Count + 1}", step);

        public void AddStep(string name, Func<CancellationToken, Task> step)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Supply a loading step name.", nameof(name));
            }
            if (step == null)
            {
                throw new ArgumentNullException(nameof(step));
            }
            EnsureConfigurable();
            _steps.Add((name, step));
        }

        public Task InitializeAsync()
        {
            if (IsReady)
            {
                return Task.CompletedTask;
            }
            return Begin((nameof(InitializeAsync), null, null), _sceneNames.Count + _steps.Count, InitializeInternal);
        }

        public Task LoadAsync(string sceneName) =>
            Begin((nameof(LoadAsync), sceneName, null), 1, () => LoadInternal(sceneName));

        public Task UnloadAsync(string sceneName) =>
            Begin((nameof(UnloadAsync), sceneName, null), 1, () => UnloadInternal(sceneName));

        public Task ReplaceAsync(string previous, string next) =>
            Begin((nameof(ReplaceAsync), previous, next), 2, () => ReplaceInternal(previous, next));

        public Task ReloadAsync(string sceneName) =>
            Begin((nameof(ReloadAsync), sceneName, null), 2, () => ReloadInternal(sceneName));

        private void EnsureConfigurable()
        {
            if (IsBusy || IsReady)
            {
                throw new InvalidOperationException("Configure startup before initialization.");
            }
        }

        private Task Begin((string, string, string) request, int total, Func<Task> operation)
        {
            _lifetime.ThrowIfCancellationRequested();
            if (_registrationRejected)
            {
                return Task.FromException(new InvalidOperationException("This duplicate LoadingService was rejected."));
            }
            if (IsBusy)
            {
                return _request == request ? _pending.Task :
                    Task.FromException(new InvalidOperationException("Another scene operation is running."));
            }

            _request = request;
            _total = total;
            _completed = 0;
            Progress = 0f;
            LastError = null;
            LastFailedActivity = null;
            CurrentActivity = new LoadingActivity(_request.operation, _request.source);
            var completion = new TaskCompletionSource<bool>();
            _pending = completion;
            _ = ExecuteAsync(operation, completion);
            return completion.Task;
        }

        private async Task ExecuteAsync(Func<Task> operation, TaskCompletionSource<bool> completion)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Exception failure = null;
            try
            {
                await operation.Invoke();
                _lifetime.ThrowIfCancellationRequested();
                Progress = 1f;
            }
            catch (Exception exception)
            {
                failure = exception;
                LastFailedActivity = CurrentActivity;
                LastError = string.IsNullOrWhiteSpace(exception.Message) ? exception.GetType().Name : exception.Message;
            }

            LastDurationMs = timer.Elapsed.TotalMilliseconds;
            CurrentActivity = null;
            _pending = null;
            if (failure is OperationCanceledException)
            {
                completion.TrySetCanceled();
            }
            else if (failure != null)
            {
                completion.TrySetException(failure);
            }
            else
            {
                completion.TrySetResult(true);
            }
        }

        private async Task InitializeInternal()
        {
            CurrentActivity = new LoadingActivity(_request.operation, _activeSceneName);
            ValidateSceneName(_activeSceneName);
            if (!FindScene(_activeSceneName).isLoaded &&
                !_sceneNames.Exists(name => string.Equals(name, _activeSceneName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"Active scene '{_activeSceneName}' must already be loaded or appear in the startup list.");
            }
            foreach (string sceneName in _sceneNames)
            {
                CurrentActivity = new LoadingActivity(_request.operation, sceneName);
                CheckLoadable(sceneName);
            }
            foreach (string sceneName in _sceneNames)
            {
                await LoadInternal(sceneName);
            }
            Activate(_activeSceneName);
            await Awaitable.NextFrameAsync(_lifetime);
            foreach (var step in _steps)
            {
                CurrentActivity = new LoadingActivity(_request.operation, sceneName: null, step.name);
                await step.run.Invoke(_lifetime);
                _lifetime.ThrowIfCancellationRequested();
                CompleteStep();
            }

            CurrentActivity = null;
            IsReady = true;
            SignalBus.PublishRetained(new LoadingSignals.ScenesLoadedSignal(_readinessOwner));
        }

        private async Task LoadInternal(string sceneName)
        {
            CurrentActivity = new LoadingActivity(_request.operation, sceneName);
            CheckLoadable(sceneName);
            if (!FindScene(sceneName).isLoaded)
            {
                await TrackAsync(SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive), sceneName);
            }
            CompleteStep();
        }

        private async Task UnloadInternal(string sceneName)
        {
            CurrentActivity = new LoadingActivity(_request.operation, sceneName);
            ValidateSceneName(sceneName);
            Scene scene = FindScene(sceneName);
            if (scene.isLoaded)
            {
                if (scene == gameObject.scene || SceneManager.loadedSceneCount <= 1)
                {
                    throw new InvalidOperationException($"Cannot unload the service host or last scene '{sceneName}'.");
                }
                await TrackAsync(SceneManager.UnloadSceneAsync(scene), sceneName);
            }
            CompleteStep();
        }

        private async Task ReplaceInternal(string previous, string next)
        {
            ValidateSceneName(previous);
            Scene source = FindScene(previous);
            if (source == gameObject.scene)
            {
                throw new InvalidOperationException($"Cannot replace the service host '{previous}'.");
            }
            CurrentActivity = new LoadingActivity(_request.operation, next);
            ValidateSceneName(next);
            if (string.Equals(previous, next, StringComparison.OrdinalIgnoreCase) ||
                (source.IsValid() && source == FindScene(next)))
            {
                throw new InvalidOperationException($"Cannot replace '{previous}' with '{next}'.");
            }
            await LoadInternal(next);
            if (source.IsValid() && source == FindScene(next))
            {
                throw new InvalidOperationException($"Cannot replace '{previous}' with itself.");
            }
            Activate(next);
            await UnloadInternal(previous);
        }

        private async Task ReloadInternal(string sceneName)
        {
            ValidateSceneName(sceneName);
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                throw new InvalidOperationException($"Cannot reload '{sceneName}' from the build list.");
            }
            Scene activeScene = SceneManager.GetActiveScene();
            bool active = activeScene == FindScene(sceneName) ||
                string.Equals(activeScene.name, sceneName, StringComparison.OrdinalIgnoreCase);
            await UnloadInternal(sceneName);
            await LoadInternal(sceneName);
            if (active)
            {
                Activate(sceneName);
            }
        }

        private async Task TrackAsync(AsyncOperation operation, string sceneName)
        {
            if (operation == null)
            {
                throw new InvalidOperationException($"Could not start scene operation for '{sceneName}'.");
            }
            while (!operation.isDone)
            {
                Progress = Mathf.Min(_beforeReady, (_completed + operation.progress) / _total);
                await Awaitable.NextFrameAsync(_lifetime);
            }
            _lifetime.ThrowIfCancellationRequested();
        }

        private void CompleteStep()
        {
            _completed++;
            Progress = Mathf.Min(_beforeReady, (float)_completed / _total);
        }

        private static Scene FindScene(string sceneName)
        {
            Scene resolved = SceneManager.GetSceneByName(sceneName);
            if (resolved.IsValid())
            {
                return resolved;
            }
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (string.Equals(scene.name, sceneName, StringComparison.OrdinalIgnoreCase))
                {
                    return scene;
                }
            }
            return default;
        }

        private void Activate(string sceneName)
        {
            CurrentActivity = new LoadingActivity(_request.operation, sceneName);
            Scene scene = FindScene(sceneName);
            if (!scene.isLoaded || (scene != SceneManager.GetActiveScene() && !SceneManager.SetActiveScene(scene)))
            {
                throw new InvalidOperationException($"Cannot activate '{sceneName}'.");
            }
        }

        private static void CheckLoadable(string sceneName)
        {
            ValidateSceneName(sceneName);
            if (!FindScene(sceneName).isLoaded && !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                throw new InvalidOperationException($"Scene '{sceneName}' is missing from the build list.");
            }
        }

        private static void ValidateSceneName(string sceneName)
        {
            if (sceneName == null)
            {
                throw new ArgumentNullException(nameof(sceneName));
            }
            if (string.IsNullOrWhiteSpace(sceneName) || sceneName.Contains('/') || sceneName.Contains('\\'))
            {
                throw new ArgumentException("Supply a scene name without a path.", nameof(sceneName));
            }
        }

        protected override void OnDestroy()
        {
            if (IsReady && SignalBus.TryGetRetained<LoadingSignals.ScenesLoadedSignal>(out var signal) &&
                ReferenceEquals(signal.Owner, _readinessOwner))
            {
                SignalBus.ClearRetained<LoadingSignals.ScenesLoadedSignal>();
            }
            var pending = _pending;
            _pending = null;
            CurrentActivity = null;
            base.OnDestroy();
            pending?.TrySetCanceled();
        }
    }
}
