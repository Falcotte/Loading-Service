# Loading Service

`LoadingService` coordinates additive scene startup, prewarm steps and later scene changes.

## Requirements

- Unity 6000.3 or later, as declared in `package.json`.
- Services and Signals 2.0.0 or later.
- Tests need `com.unity.test-framework`.

## Install

Install `Assets/Loading` from this repository. Reference `AngryKoala.Loading` in your assembly.

Add these entries to the dependencies in the project's package manifest.

```json
"com.angrykoala.services": "https://github.com/Falcotte/Service-Locator.git?path=/Assets/Services#v2.0.1",
"com.angrykoala.signals": "https://github.com/Falcotte/Signal-Bus.git?path=/Assets/Signals#v2.0.1",
"com.angrykoala.loading": "https://github.com/Falcotte/Loading-Service.git?path=/Assets/Loading#v2.0.0"
```

<a id="startup"></a>

## Scene setup

Place one LoadingService on a GameObject in the persistent MainScene. Include InitialScene, MainScene, UIScene and GameScene in the build. Use unique scene names without paths or extensions. The game Bootstrap loads MainScene additively. By default LoadingService loads UIScene and GameScene in order, activates GameScene, waits a frame, then awaits any registered initialization steps.

Configure the scene list, active scene and automatic start in the Inspector. To control startup from code, disable automatic start, call Configure on the component if needed, register prewarm steps with AddStep and await InitializeAsync on the Unity main thread. Each step receives the service lifetime cancellation token. Steps should support retries, honor cancellation and avoid calling back into the service while it is busy.

## Lifecycle

Bootstrap can read Progress and LastError through ServiceLocator.Get<ILoadingService>(). Progress counts equally weighted scenes and steps. On successful startup IsReady becomes true, the service publishes a retained LoadingSignals.ScenesLoadedSignal, then Progress reaches one. Bootstrap owns splash timing, publishes LoadingSignals.SplashFadeStartedSignal as the fade begins and unloads InitialScene when the fade ends. IsReady describes successful initialization. Observe IsBusy and the returned task for subsequent transitions.

A second automatically registering LoadingService disables itself and rejects scene operations. With Auto Register off, call Register yourself when the previous host deregisters. Destroying a host only clears the readiness signal it published.

## Progress and retry

The active scene must be loaded already or included in the startup list. The service checks this before loading any scenes. Give a step a stable name with `loading.AddStep("Warm voices", WarmVoicesAsync)`. Unnamed steps use their position, such as `Step 1`.

Read `CurrentActivity` during work. Its `Operation` is the requested method name, and `SceneName` or `StepName` identifies the part in progress. After a failure, read `LastFailedActivity` with `LastError`. A competing request leaves those details alone. The next accepted request clears them. Both activity properties are nullable.

After a startup failure, correct the cause and call `InitializeAsync()` again. The service reuses loaded scenes and reruns the steps from the beginning. Keep each step safe to repeat. The game decides how to present the error and request a retry.

When upgrading to 2.0.0, update custom `ILoadingService` implementations with `LoadingActivity? CurrentActivity`, `LoadingActivity? LastFailedActivity` and `AddStep(string name, Func<CancellationToken, Task> step)`. Existing callers can still use the unnamed overload.

## Scene operations

```csharp
var loading = ServiceLocator.Get<ILoadingService>();
await loading.LoadAsync("LevelA");
await loading.ReplaceAsync("LevelA", "LevelB");
await loading.ReloadAsync("LevelB");
await loading.UnloadAsync("LevelB");
```

LoadAsync adds a scene without changing the active scene. ReplaceAsync loads and activates the destination before removing the source. ReloadAsync checks build availability before unloading, then restores active status. A loaded scene is reused and unloading an absent scene succeeds. The service refuses to unload its host or the final loaded scene.

Use ReplaceAsync for content-only levels. Keep shared services on persistent hosts because both levels overlap and the first registration wins. When both levels own the same service type, await UnloadAsync on the old level first. Then set up a fresh WhenRegistered callback and await LoadAsync on the new level. Rebind consumers to the new instance and set the active scene if needed. The startup signal is published only on initialization.

## Errors

Identical in-flight requests share one task. A competing operation fails immediately. Observe exceptions on the returned task. LastDurationMs and LastError refer to the most recent accepted operation. A failed operation may leave some requested scenes loaded. Review the error and retry initialization once the cause is resolved. Destroying the service cancels its pending task. Native Unity scene operations already in flight can still complete.

**Development branch only.** Open **Angry Koala > Loading > Loading Inspector** to check automatic startup in open scenes. During play it also shows progress, duration, current work and the last failure. Editor tools can call `AngryKoala.Loading.LoadingSetupValidator.Validate(component)` from `AngryKoala.Loading.Editor`. These tools are absent from `v2.0.0`.

## Tests

Include `com.angrykoala.loading` in the project manifest's testables list. Run the Play Mode fixture `AngryKoala.Loading.Tests.LoadingServiceTests` in a clean test project without another registered loading service.

On `development`, also run the Edit Mode tests for automatic startup validation.

## Verified platforms

The ten Edit Mode setup tests on `development` passed in Unity 6000.3.28f1 and 6000.6.4f1. The Game Development Template was tested in Unity 6000.6.4f1. Device behavior is unverified.
