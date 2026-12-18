using System;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>One request at a time, with its waiting, success and error text. Shared by the online screens.</summary>
    public abstract class OnlinePresenter : IDisposable
    {
        public bool Busy { get; private set; }
        public string Message { get; private set; } = string.Empty;
        public bool IsError { get; private set; }
        protected bool Disposed { get; private set; }
        public event Action Changed;

        /// <summary>Runs a request that returns an error text, or null when it worked.</summary>
        protected async Task<bool> Run(string waiting, Func<Task<string>> request, string done = "")
        {
            if (Busy || Disposed) return false;
            Busy = true;
            Say(waiting, false);
            string error;
            try { error = await request(); }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UI-004] The online request failed: {ex.Message}");
                error = Explain(LobbyError.Unavailable);
            }
            if (Disposed) return false;
            Busy = false;
            Say(error ?? done, error != null);
            return error == null;
        }

        protected Task<bool> Run(string waiting, Func<Task<LobbyError>> request, string done = "")
            => Run(waiting, async () => Explain(await request()), done);

        protected void Say(string message, bool error)
        {
            Message = message;
            IsError = error;
            Notify();
        }

        protected void Notify() => Changed?.Invoke();

        protected static string Explain(LobbyError error) => error switch
        {
            LobbyError.None => null,
            LobbyError.NotSignedIn => "Your session ended. Sign in again.",
            LobbyError.NotFound => "That room does not exist any more.",
            LobbyError.Full => "That room is full.",
            LobbyError.NotHost => "Only the host can do that.",
            LobbyError.NotReady => "Not everyone is ready yet.",
            LobbyError.HeroLocked => "You do not own that hero yet.",
            _ => "The server did not answer. Try again."
        };

        public virtual void Dispose()
        {
            Disposed = true;
            Changed = null;
        }
    }
}
