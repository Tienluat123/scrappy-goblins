using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Online.Auth;

namespace ScrappyGoblins.Online.Economy
{
    public interface INakamaEconomyBackend
    {
        Task<string> RpcAsync(
            NakamaSessionData session,
            string rpcId,
            string payloadJson,
            CancellationToken cancellationToken);
    }
}
