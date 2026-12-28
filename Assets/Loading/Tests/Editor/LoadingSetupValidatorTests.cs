using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AngryKoala.Loading.Tests
{
    public sealed class LoadingSetupValidatorTests
    {
        private LoadingService _service;

        [SetUp]
        public void SetUp()
        {
            _service = new GameObject("Test loading").AddComponent<LoadingService>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_service.gameObject);
        }

        [Test]
        public void StartupAcceptsEnabledAndPreloadedScenesIgnoringCase()
        {
            _service.Configure(new[] { "Loaded", "Level" }, "LEVEL", initializeOnStart: true);

            var issues = LoadingSetupValidator.CheckStartup(_service, new[] { "level" }, new[] { "loaded" });

            Assert.IsEmpty(issues);
        }

        [Test]
        public void PreloadedActiveSceneCanBeOutsideStartupList()
        {
            _service.Configure(Array.Empty<string>(), "Persistent", initializeOnStart: true);

            var issues = LoadingSetupValidator.CheckStartup(_service, Array.Empty<string>(), new[] { "Persistent" });

            Assert.IsEmpty(issues);
        }

        [Test]
        public void HostIsAlreadyLoadedWithoutABuildEntry()
        {
            const string host = "PersistentHost";
            _service.Configure(new[] { host }, host, initializeOnStart: true);

            Assert.IsEmpty(LoadingSetupValidator.CheckStartup(_service, Array.Empty<string>(), Array.Empty<string>(), host));
        }

        [Test]
        public void BuildEntryAloneCannotMakeASceneActive()
        {
            _service.Configure(Array.Empty<string>(), "AbsentFromStartup", initializeOnStart: true);

            var issues = LoadingSetupValidator.CheckStartup(_service, new[] { "AbsentFromStartup" }, Array.Empty<string>());

            Assert.AreEqual(1, issues.Count);
            Assert.AreEqual("UnavailableActiveScene", issues[0].Code);
            Assert.AreEqual("_activeSceneName", issues[0].Field);
            Assert.AreEqual(MessageType.Error, issues[0].Severity);
        }

        [Test]
        public void MissingSceneReportsSerializedElementWithoutChangingConfiguration()
        {
            _service.Configure(new[] { "First", "Unavailable" }, "Unavailable", initializeOnStart: true);
            string before = EditorJsonUtility.ToJson(_service);

            var issues = LoadingSetupValidator.CheckStartup(_service, new[] { "First" }, Array.Empty<string>());

            Assert.AreEqual(1, issues.Count);
            Assert.AreEqual("UnavailableScene", issues[0].Code);
            Assert.AreEqual("_sceneNames.Array.data[1]", issues[0].Field);
            StringAssert.Contains("Unavailable", issues[0].Message);
            Assert.AreEqual(before, EditorJsonUtility.ToJson(_service));
        }

        [Test]
        public void AmbiguousEnabledSceneNameIsAWarning()
        {
            _service.Configure(new[] { "Level" }, "Level", initializeOnStart: true);

            var issues = LoadingSetupValidator.CheckStartup(_service, new[] { "Level", "LEVEL" }, Array.Empty<string>());

            Assert.AreEqual(1, issues.Count);
            Assert.AreEqual("AmbiguousScene", issues[0].Code);
            Assert.AreEqual(MessageType.Warning, issues[0].Severity);
        }

        [TestCase(" ")]
        [TestCase("Assets/Scenes/Level.unity")]
        [TestCase("Scenes\\Level")]
        public void InvalidNamesReportBothFields(string invalidName)
        {
            _service.Configure(new[] { invalidName }, "Level", initializeOnStart: true);
            using var serialized = new SerializedObject(_service);
            serialized.FindProperty("_activeSceneName").stringValue = invalidName;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var issues = LoadingSetupValidator.Validate(_service);

            Assert.AreEqual(2, issues.Count);
            Assert.AreEqual("InvalidSceneName", issues[0].Code);
            Assert.AreEqual("_sceneNames.Array.data[0]", issues[0].Field);
            Assert.AreEqual("InvalidSceneName", issues[1].Code);
            Assert.AreEqual("_activeSceneName", issues[1].Field);
        }

        [Test]
        public void ManualStartupAllowsRuntimeConfiguration()
        {
            _service.Configure(new[] { " " }, "ConfiguredLater", initializeOnStart: false);

            Assert.IsEmpty(LoadingSetupValidator.Validate(_service));
        }
    }
}
