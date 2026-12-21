using System;
using System.Threading;
using System.Threading.Tasks;
using AngryKoala.Services;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AngryKoala.Loading
{
    public sealed class LoadingService : BaseService<ILoadingService>, ILoadingService
    {
        public bool IsBusy => _pending != null;
        public string LastError { get; private set; }
        public double LastDurationMs { get; private set; }

        private TaskCompletionSource<bool> _pending;
        private (string operation, string source) _request;
        private CancellationToken _lifetime;

        protected override void Awake()
        {
            _lifetime = destroyCancellationToken;
            base.Awake();
        }

        public Task LoadAsync(string sceneName) =>
            Begin((nameof(LoadAsync), sceneName), () => LoadInternal(sceneName));

        public Task UnloadAsync(string sceneName) =>
            Begin((nameof(UnloadAsync), sceneName), () => UnloadInternal(sceneName));

        private Task Begin((string, string) request, Func<Task> operation)
        {
            _lifetime.ThrowIfCancellationRequested();
            if (IsBusy)
            {
                return _request == request ? _pending.Task :
                    Task.FromException(new InvalidOperationException("Another scene operation is running."));
            }

            _request = request;
            LastError = null;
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
            }
            catch (Exception exception)
            {
                failure = exception;
                LastError = exception.Message;
            }

            LastDurationMs = timer.Elapsed.TotalMilliseconds;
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

        private async Task LoadInternal(string sceneName)
        {
            CheckLoadable(sceneName);
            if (!FindScene(sceneName).isLoaded)
            {
                await TrackAsync(SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive), sceneName);
            }
        }

        private async Task UnloadInternal(string sceneName)
        {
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
        }

        private async Task TrackAsync(AsyncOperation operation, string sceneName)
        {
            if (operation == null)
            {
                throw new InvalidOperationException($"Could not start scene operation for '{sceneName}'.");
            }
            while (!operation.isDone)
            {
                await Awaitable.NextFrameAsync(_lifetime);
            }
            _lifetime.ThrowIfCancellationRequested();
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
            _pending?.TrySetCanceled();
            base.OnDestroy();
        }
    }
}
