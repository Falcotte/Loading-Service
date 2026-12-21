using System.Threading.Tasks;
using AngryKoala.Services;

namespace AngryKoala.Loading
{
    public interface ILoadingService : IService
    {
        bool IsBusy { get; }
        string LastError { get; }
        double LastDurationMs { get; }

        Task LoadAsync(string sceneName);
        Task UnloadAsync(string sceneName);
    }
}
