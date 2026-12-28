using System.Collections;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AngryKoala.Services;
using AngryKoala.Signals;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AngryKoala.Loading.Tests
{
    public sealed class LoadingServiceTests
    {
        private LoadingService _service;

        [SetUp]
        public void SetUp()
        {
            _service = new GameObject("Test loading").AddComponent<LoadingService>();
            string sceneName = _service.gameObject.scene.name;
            _service.Configure(new[] { sceneName }, sceneName, initializeOnStart: false);
        }

        [TearDown]
        public void TearDown()
        {
            if (_service)
            {
                Object.DestroyImmediate(_service.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator DuplicateCannotStartOrClearReadiness()
        {
            Task startup = _service.InitializeAsync();
            yield return new WaitUntil(() => startup.IsCompleted);
            startup.GetAwaiter().GetResult();

            var host = new GameObject("Duplicate loading");
            int calls = 0;
            try
            {
                LogAssert.Expect(LogType.Warning, new Regex("ILoadingService: LoadingService is already registered"));
                var duplicate = host.AddComponent<LoadingService>();
                duplicate.Configure(new[] { host.scene.name }, host.scene.name, initializeOnStart: true);
                duplicate.AddStep(token =>
                {
                    calls++;
                    return Task.CompletedTask;
                });

                yield return null;
                yield return null;

                Assert.IsFalse(duplicate.enabled);
                Assert.IsFalse(duplicate.IsReady);
                Assert.IsFalse(duplicate.IsBusy);
                Task attempt = duplicate.InitializeAsync();
                Assert.IsTrue(attempt.IsFaulted);
                StringAssert.Contains("duplicate", attempt.Exception.InnerException.Message);
                Assert.AreEqual(0, calls);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }

            Assert.AreSame(_service, ServiceLocator.Get<ILoadingService>());
            Assert.IsTrue(SignalBus.TryGetRetained<LoadingSignals.ScenesLoadedSignal>(out _));
        }

        [UnityTest]
        public IEnumerator DestroyingPreviousHostPreservesManualReplacementsReadiness()
        {
            Task startup = _service.InitializeAsync();
            yield return new WaitUntil(() => startup.IsCompleted);
            startup.GetAwaiter().GetResult();

            var host = new GameObject("Manual loading");
            try
            {
                host.SetActive(false);
                var replacement = host.AddComponent<LoadingService>();
                JsonUtility.FromJsonOverwrite("{\"_autoRegister\":false}", replacement);
                replacement.Configure(new[] { host.scene.name }, host.scene.name, initializeOnStart: false);
                host.SetActive(true);
                Assert.AreSame(_service, ServiceLocator.Get<ILoadingService>());
                _service.Deregister();
                replacement.Register();
                Assert.AreSame(replacement, ServiceLocator.Get<ILoadingService>());

                Task replacementStartup = replacement.InitializeAsync();
                yield return new WaitUntil(() => replacementStartup.IsCompleted);
                replacementStartup.GetAwaiter().GetResult();

                Object.DestroyImmediate(_service.gameObject);
                Assert.IsTrue(SignalBus.TryGetRetained<LoadingSignals.ScenesLoadedSignal>(out _));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }

            Assert.IsFalse(SignalBus.TryGetRetained<LoadingSignals.ScenesLoadedSignal>(out _));
        }

        [UnityTest]
        public IEnumerator InitializeOnce()
        {
            Assert.AreSame(_service, ServiceLocator.Get<ILoadingService>());
            Scene original = SceneManager.GetActiveScene();
            Scene gameplay = SceneManager.CreateScene("LoadingServiceStartup");
            _service.Configure(new[] { gameplay.name }, gameplay.name, initializeOnStart: false);
            var release = new TaskCompletionSource<bool>();
            int calls = 0;
            _service.AddStep(token =>
            {
                calls++;
                return release.Task;
            });
            Task startup = _service.InitializeAsync();
            Assert.IsFalse(startup.IsCompleted, _service.LastError);
            Assert.AreSame(startup, _service.InitializeAsync());
            Task competing = _service.LoadAsync("Busy");
            Assert.IsTrue(competing.IsFaulted);
            StringAssert.Contains("Another scene operation", competing.Exception.InnerException.Message);
            for (int frame = 0; frame < 60 && calls == 0; frame++)
            {
                yield return null;
            }
            Assert.AreEqual(1, calls, _service.LastError);
            Assert.IsFalse(startup.IsCompleted);
            Assert.IsFalse(_service.IsReady);
            Assert.Less(_service.Progress, 1f);
            release.SetResult(true);
            yield return new WaitUntil(() => startup.IsCompleted);
            startup.GetAwaiter().GetResult();
            Assert.IsTrue(_service.IsReady);
            Assert.IsTrue(SignalBus.TryGetRetained<LoadingSignals.ScenesLoadedSignal>(out _));
            Assert.AreEqual(1f, _service.Progress);
            Assert.IsTrue(_service.InitializeAsync().IsCompletedSuccessfully);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(gameplay, SceneManager.GetActiveScene());
            SceneManager.SetActiveScene(original);
            yield return SceneManager.UnloadSceneAsync(gameplay);
        }

        [Test]
        public void MissingSceneFailsWithoutUnloading()
        {
            Scene current = SceneManager.GetActiveScene();
            const string missing = "Missing_AngryKoala_Test_Scene";
            Task task = _service.LoadAsync(missing);
            Assert.IsTrue(task.IsFaulted);
            StringAssert.Contains(missing, task.Exception.InnerException.Message);
            StringAssert.Contains(missing, _service.LastError);
            Assert.IsFalse(_service.IsBusy);
            Assert.AreEqual(current, SceneManager.GetActiveScene());
        }

        [Test]
        public void ProtectHost()
        {
            string host = _service.gameObject.scene.name;
            Task task = _service.UnloadAsync(host);
            Assert.IsTrue(task.IsFaulted);
            StringAssert.Contains("host", task.Exception.InnerException.Message);
            Assert.IsTrue(_service.gameObject.scene.isLoaded);
        }

        [UnityTest]
        public IEnumerator ReplacePreservesHost()
        {
            Scene host = _service.gameObject.scene;
            var shared = _service.gameObject.AddComponent<LevelService>();
            Scene oldScene = SceneManager.CreateScene("LoadingServiceOld");
            Scene newScene = SceneManager.CreateScene("LoadingServiceNew");
            Task alias = _service.ReplaceAsync(oldScene.name, oldScene.name.ToLowerInvariant());
            Assert.IsTrue(alias.IsFaulted);
            StringAssert.Contains("Cannot replace", alias.Exception.InnerException.Message);
            Assert.IsTrue(oldScene.isLoaded);
            Task replace = _service.ReplaceAsync(oldScene.name, newScene.name);
            yield return new WaitUntil(() => replace.IsCompleted);
            replace.GetAwaiter().GetResult();
            Assert.IsFalse(oldScene.isLoaded);
            Assert.IsTrue(host.isLoaded);
            Assert.AreSame(shared, ServiceLocator.Get<LevelService>());
            Assert.AreEqual(newScene, SceneManager.GetActiveScene());
            SceneManager.SetActiveScene(host);
            yield return SceneManager.UnloadSceneAsync(newScene);
        }

        [UnityTest]
        public IEnumerator UnloadThenLoadRebindsSceneOwnedService()
        {
            Scene previous = SceneManager.CreateScene("PreviousOwnedLevel");
            LevelService original = AddLevelService(previous);
            Assert.AreSame(original, ServiceLocator.Get<LevelService>());

            Task unload = _service.UnloadAsync(previous.name);
            yield return new WaitUntil(() => unload.IsCompleted);
            unload.GetAwaiter().GetResult();
            Assert.IsFalse(ServiceLocator.IsRegistered<LevelService>());

            LevelService observed = null;
            ServiceLocator.WhenRegistered<LevelService>(service => observed = service);
            Scene next = SceneManager.CreateScene("NextOwnedLevel");
            LevelService replacement = AddLevelService(next);
            Task load = _service.LoadAsync(next.name);
            yield return new WaitUntil(() => load.IsCompleted);
            load.GetAwaiter().GetResult();
            Assert.AreSame(replacement, observed);
            Assert.AreSame(replacement, ServiceLocator.Get<LevelService>());

            yield return SceneManager.UnloadSceneAsync(next);
            Assert.IsFalse(ServiceLocator.IsRegistered<LevelService>());
        }

        private static LevelService AddLevelService(Scene scene)
        {
            var host = new GameObject("Level service");
            SceneManager.MoveGameObjectToScene(host, scene);
            return host.AddComponent<LevelService>();
        }

        private sealed class LevelService : BaseService<LevelService> { }
    }
}
