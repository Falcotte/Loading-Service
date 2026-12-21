using System;
using System.Threading;
using System.Threading.Tasks;
using AngryKoala.Services;

namespace AngryKoala.Loading
{
    public interface ILoadingService : IService
    {
        bool IsReady { get; }
        bool IsBusy { get; }
        float Progress { get; }
        string LastError { get; }
        double LastDurationMs { get; }

        void AddStep(Func<CancellationToken, Task> step);
        Task InitializeAsync();
        Task LoadAsync(string sceneName);
        Task UnloadAsync(string sceneName);
        Task ReplaceAsync(string previous, string next);
        Task ReloadAsync(string sceneName);
    }
}
