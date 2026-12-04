using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Nas
{
    /// <summary>
    /// Iki platformun gordugu NAS istemcisi. Iki uygulamasi var: varsayilan JSON-RPC
    /// (<see cref="TruenasRpcClient"/>) ve gecis suresince REST (<see cref="TruenasClient"/>).
    /// Sozlesme ikisinde ayni: hicbir metot firlatmaz.
    /// </summary>
    public interface ITruenasClient : IDisposable
    {
        bool HasKey { get; }
        void SetApiKey(string usableKey);
        Task<TruenasSnapshot> PollAsync();
        Task<TruenasCatalog> FetchCatalogAsync();
        Task AppActionAsync(string name, string action);
        Task PowerAsync(string action);
        Task ServiceActionAsync(JArray cachedServices, string service, string action);
        Task DismissAlertsAsync();
    }
}
