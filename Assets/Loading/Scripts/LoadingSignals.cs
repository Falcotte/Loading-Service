using AngryKoala.Signals;

namespace AngryKoala.Loading
{
    public static class LoadingSignals
    {
        public readonly struct ScenesLoadedSignal : ISignal
        {
            internal object Owner { get; }

            internal ScenesLoadedSignal(object owner) => Owner = owner;
        }

        public readonly struct SplashFadeStartedSignal : ISignal { }
    }
}
