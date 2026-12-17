using System;
using System.Threading;
using System.Threading.Tasks;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>Sign in, register or play as a guest. Bad input is refused here, before a request is sent.</summary>
    public sealed class LoginPresenter : OnlinePresenter
    {
        private readonly IAuthService _auth;
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        public bool Registering { get; private set; }
        public event Action SignedIn;

        public LoginPresenter(IAuthService auth) => _auth = auth ?? throw new ArgumentNullException(nameof(auth));

        public void ShowRegister(bool register)
        {
            if (Busy) return;
            Registering = register;
            Say(string.Empty, false);
        }

        /// <summary>Uses the saved session. Having none is normal, so only a missing server is reported.</summary>
        public Task Restore() => Authenticate("Checking your account…", _auth.RestoreSessionAsync,
            result => result.ErrorCode == AuthErrorCode.BackendUnavailable ? Explain(result) : string.Empty);

        public Task Submit(string username, string password)
        {
            if (Busy) return Task.CompletedTask;
            if (!AuthValidation.TryValidateUsername(username, out string name, out string error)
                || !AuthValidation.TryValidatePassword(password, out error))
            {
                Say(error, true);
                return Task.CompletedTask;
            }
            return Registering
                ? Authenticate("Creating your account…", token => _auth.RegisterAsync(name, password, null, token), Explain)
                : Authenticate("Signing in…", token => _auth.SignInAsync(name, password, token), Explain);
        }

        public Task Guest() => Authenticate("Signing in…", _auth.SignInAsGuestAsync, Explain);

        private async Task Authenticate(string waiting, Func<CancellationToken, Task<AuthResult>> request, Func<AuthResult, string> explain)
        {
            bool signedIn = false;
            bool answered = await Run(waiting, async () =>
            {
                AuthResult result = await request(_closed.Token);
                signedIn = result.IsSuccess;
                string error = signedIn ? null : explain(result);
                return string.IsNullOrEmpty(error) ? null : error;
            });
            if (answered && signedIn) SignedIn?.Invoke();
        }

        private static string Explain(AuthResult result) => result.ErrorCode switch
        {
            AuthErrorCode.InvalidCredentials => "Wrong username or password. Try again.",
            AuthErrorCode.AccountAlreadyExists => "That username is taken. Pick another one.",
            AuthErrorCode.BackendUnavailable => "The server did not answer. You can still play offline.",
            AuthErrorCode.InvalidInput => result.Message,
            _ => "Something went wrong. Try again."
        };

        public override void Dispose()
        {
            if (Disposed) return;
            base.Dispose();
            SignedIn = null;
            _closed.Cancel();
            _closed.Dispose();
        }
    }
}
