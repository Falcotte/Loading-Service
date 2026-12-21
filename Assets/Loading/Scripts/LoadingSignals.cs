using AngryKoala.Signals;

namespace AngryKoala.Loading
{
    public static class LoadingSignals
    {
        public readonly struct ScenesLoadedSignal : ISignal { }
        public readonly struct SplashFadeStartedSignal : ISignal { }
    }
}
