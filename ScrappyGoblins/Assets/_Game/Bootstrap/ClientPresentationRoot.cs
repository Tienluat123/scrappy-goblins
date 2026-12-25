using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Online.Auth;
using ScrappyGoblins.Online.Chat;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Audio;
using ScrappyGoblins.Presentation.Camera;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Presentation.Environment;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Effects;
using ScrappyGoblins.Presentation.Loot;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Presentation.VFX;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>NET-003/INT-001 install this after admission/readiness; it never starts a transport.</summary>
    [DisallowMultipleComponent]
    public sealed class ClientPresentationRoot : MonoBehaviour
    {
        public const string ResourcePath = "ScrappyGoblins/UI_InputCameraClient";
        public const string HudResourcePath = "ScrappyGoblins/UI_MatchHud";
        public static event Action<ClientPresentationRoot> Installed;
        public event Action ExitRequested;
        private static readonly Dictionary<int, ClientPresentationRoot> ActiveRoots = new Dictionary<int, ClientPresentationRoot>();
        private int _outputId;
        private string _matchId;
        private bool _sharedScreen;
        private bool _releasing;
        public GameplayInputDriver Input { get; private set; }
        public GameplayCameraRig CameraRig { get; private set; }
        public MatchHudView Hud { get; private set; }
        public ItemsScreen Items { get; private set; }
        public GameplayFeedbackView Feedback { get; private set; }
        private GameplayFeedbackPresenter _feedback;
        private VfxLibrary _effects;
        private MatchAudioPresenter _audio;
        private GoblinViewPresenter _goblins;
        private CharacterLookLibrary _looks;
        private PresentationContext _events;
        private float _digReach;
        private HookProfile _hook;
        private WeatherView _weather;
        private EnvironmentView _environment;
        private IGameStateReader _state;
        private ulong _actorId;
        private LootViewPresenter _loot;
        private EffectViewPresenter _mapEffects;
        private MinimapView _minimap;
        private NakamaMatchChat _chat;
        private bool _chatJoining;
        private float _chatRetryAt;
        private const float ChatRetrySeconds = 5;
        private string _interactKey;
        private string _tossKey;
        private OptionsScreen _options;
        private int _optionsClosedFrame = -1;
        private string _bindings;

        public static ClientPresentationRoot Install(MatchComposition composition, FirstPlayableGameData data,
            ClientInputIdentity identity, int playerId, Camera output, Rect arenaViewBounds, bool sharedScreen = false)
        {
            if (composition == null) throw new ArgumentNullException(nameof(composition));
            if (composition.Role == MatchExecutionRole.DedicatedServer) return null;
#if UNITY_SERVER
            return null;
#else
            if (composition.Presentation == null) throw new InvalidOperationException("Client presentation ports are required.");
            if (output == null) throw new ArgumentNullException(nameof(output));
            int outputId = output.GetInstanceID();
            if (ActiveRoots.TryGetValue(outputId, out var existing) && existing != null)
                throw new InvalidOperationException("Release the current input/camera root before installing another on this output.");
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + ResourcePath + ".prefab.");
            var instance = Instantiate(prefab);
            var root = instance.GetComponent<ClientPresentationRoot>();
            try
            {
                if (root == null) throw new InvalidOperationException("Client prefab has no presentation root.");
                root._outputId = outputId;
                root._matchId = identity.MatchId;
                root._sharedScreen = sharedScreen;
                root._state = composition.Presentation.State;
                root._actorId = identity.ActorId;
                ActiveRoots[outputId] = root;
                root.CameraRig = instance.GetComponent<GameplayCameraRig>();
                root.Input = instance.GetComponent<GameplayInputDriver>();
                if (root.CameraRig == null || root.Input == null) throw new InvalidOperationException("Client prefab ports are missing.");
                root.CameraRig.Bind(output, arenaViewBounds);
                root._weather = FindAnyObjectByType<WeatherView>(); // Only the levels with weather have one.
                root._bindings = GameSettings.Current.InputBindingOverridesJson;
                root.Input.Bind(composition.Presentation, data, identity, playerId, root.CameraRig, root._bindings);
                GameSettings.Changed += root.ApplyBindings;
                var hudPrefab = Resources.Load<GameObject>(HudResourcePath);
                if (hudPrefab == null) throw new InvalidOperationException("Missing Resources/" + HudResourcePath + ".prefab.");
                root.Hud = Instantiate(hudPrefab, root.transform).GetComponent<MatchHudView>();
                if (root.Hud == null) throw new InvalidOperationException("HUD prefab has no MatchHudView.");
                root.Hud.EnsureEventSystem();
                root.Hud.Bind(new MatchHudPresenter(composition.Presentation, data, identity, root.Input.Controller, sharedScreen));
                root._minimap = MinimapView.Create((RectTransform)root.Hud.transform, output, arenaViewBounds);
                if (composition.Role == MatchExecutionRole.RemoteClient && LobbyHost.Auth is INakamaSessionProvider sessions)
                {
                    // UI-011: same endpoint rule as signing in, so the chat reaches the Nakama the account came from.
                    bool allowInsecureHttp = Debug.isDebugBuild || Application.isEditor;
                    root._chat = new NakamaMatchChat(sessions, NakamaConfig.ResolveDefault(allowInsecureHttp));
                    ChatView chatView = ChatView.Create((RectTransform)root.Hud.transform, root._chat);
                    root.Input.TextEntryActive = () => chatView != null && chatView.HoldsKeyboard;
                }
                var itemsPrefab = Resources.Load<GameObject>(ItemsScreen.ResourcePath);
                if (itemsPrefab == null) throw new InvalidOperationException("Missing Resources/" + ItemsScreen.ResourcePath + ".prefab.");
                root.Items = Instantiate(itemsPrefab, root.transform).GetComponent<ItemsScreen>();
                root.Items.Bind(new ItemsPresenter(composition.Presentation, data, identity, root.Input.Controller));
                root.Items.OpenChanged += root.OnItemsOpenChanged;
                root.Input.BackpackRequested += root.ToggleBackpack;
                root.Input.CraftingRequested += root.ToggleCrafting;
                root.ShowKeys();
                root.Hud.ModalChanged += root.OnHudModalChanged;
                root.Hud.ExitRequested += root.ReturnToMenu;
                root.Hud.OptionsRequested += root.OpenOptions;
                root.Hud.ZoomRequested += root.CameraRig.ZoomStep;
                root.Hud.OverviewRequested += root.CameraRig.ToggleOverview;
                root.Hud.FollowRequested += root.CameraRig.ResetFollow;
                root.Input.PauseRequested += root.TogglePause;
                var feedback = new GameObject("GameplayFeedback");
                feedback.transform.SetParent(root.transform, false);
                root.Feedback = feedback.AddComponent<GameplayFeedbackView>();
                root._looks = Resources.Load<CharacterLookLibrary>(CharacterLookLibrary.ResourcePath);
                if (root._looks == null) throw new InvalidOperationException("Missing Resources/" + CharacterLookLibrary.ResourcePath + ".asset.");
                root._events = composition.Presentation;
                root._hook = data.GetWeapon(FirstPlayableIds.GrappleHook).Hook;
                root._digReach = data.Physics.DigRange + data.Physics.DigRadius;
                root._effects = Resources.Load<VfxLibrary>(VfxLibrary.ResourcePath);
                if (root._effects == null) throw new InvalidOperationException("Missing Resources/" + VfxLibrary.ResourcePath + ".asset.");
                root.Feedback.Bind(root._effects);
                root.Feedback.Locate = actor => root._goblins?.PlaceOf(actor);
                var environment = new GameObject("EnvironmentEvents");
                environment.transform.SetParent(root.transform, false);
                root._environment = environment.AddComponent<EnvironmentView>();
                ArenaLayout layout = FindAnyObjectByType<ArenaLayout>(); // Only levels have one.
                root._environment.Bind(arenaViewBounds, layout != null ? layout.StartingWaterHeight : 0);
                var lootLibrary = Resources.Load<LootLibrary>(LootLibrary.ResourcePath);
                if (lootLibrary == null) throw new InvalidOperationException("Missing Resources/" + LootLibrary.ResourcePath + ".asset.");
                var loot = new GameObject("Loot");
                loot.transform.SetParent(root.transform, false);
                root._loot = new LootViewPresenter(loot.transform, lootLibrary, data.Loot.InteractionRange);
                var mapEffects = new GameObject("Mines and Glue");
                mapEffects.transform.SetParent(root.transform, false);
                var effectLibrary = Resources.Load<EffectLibrary>(EffectLibrary.ResourcePath);
                if (effectLibrary == null) throw new InvalidOperationException("Missing Resources/" + EffectLibrary.ResourcePath + ".asset.");
                root._mapEffects = new EffectViewPresenter(mapEffects.transform, lootLibrary, effectLibrary, data.Weapons,
                    data.Projectiles, data.Abilities, data.Environment, root._looks);
                root._feedback = new GameplayFeedbackPresenter(composition.Presentation, identity.MatchId,
                    sharedScreen ? 0 : identity.ActorId, root.Items.TitleOf); // A shared screen names every team in banners.
                root._feedback.CueRaised += root.PlayCue;
                AudioManager audio = AudioManager.Ensure();
                if (audio != null)
                    root._audio = new MatchAudioPresenter(composition.Presentation, identity.MatchId,
                        sharedScreen ? 0 : identity.ActorId, audio.Library, audio, root.Input.Controller);
                if (root.Hud.IsModal) root.OnHudModalChanged(true); // A result already on screen keeps gameplay input off.
                Installed?.Invoke(root);
                return root;
            }
            catch
            {
                if (root != null) root.Release();
                if (Application.isPlaying) Destroy(instance); else DestroyImmediate(instance);
                throw;
            }
#endif
        }

        /// <summary>
        /// Hot-seat handover: rebinds input and HUD to another seat of the same match while the camera, HUD view,
        /// result overlay, banner and feedback keep running, so nothing raised at the turn change is lost.
        /// </summary>
        public void SwitchSeat(MatchComposition composition, FirstPlayableGameData data, ClientInputIdentity identity, int playerId)
        {
            if (composition?.Presentation == null) throw new ArgumentException("Client presentation ports are required.", nameof(composition));
            if (Input == null || Hud == null || _releasing) throw new InvalidOperationException("The root is not installed.");
            if (identity.MatchId != _matchId) throw new ArgumentException("A seat switch stays inside the installed match.", nameof(identity));
            Items.Close(); // The next player must not see this one's items.
            _state = composition.Presentation.State;
            _actorId = identity.ActorId;
            _bindings = GameSettings.Current.InputBindingOverridesJson;
            Input.Bind(composition.Presentation, data, identity, playerId, CameraRig, _bindings);
            _audio?.BindInput(Input.Controller);
            Hud.Bind(new MatchHudPresenter(composition.Presentation, data, identity, Input.Controller, _sharedScreen));
            Items.Bind(new ItemsPresenter(composition.Presentation, data, identity, Input.Controller));
            if (Hud.IsModal) SetUiBlocked(true);
        }

        /// <summary>The goblins this client draws; whoever spawned them has bound each view to its actor.</summary>
        public void ShowGoblins(IEnumerable<GoblinView> views, IReadOnlyDictionary<ulong, GoblinCosmetics> cosmetics = null)
        {
            _goblins?.Dispose();
            _goblins = new GoblinViewPresenter(views, _looks, _events, _matchId, _digReach, cosmetics);
        }

        private void LateUpdate()
        {
            if (_state == null) return;
            OperationResult<GameStateSnapshot> read = _state.Read();
            if (!read.IsSuccess || read.Value?.Match.MatchId != _matchId) return;
            JoinChat(read.Value);
            if (_weather != null && read.Value.Turn != null)
                _weather.Show(read.Value.Turn.RoundNumber, read.Value.Wind.Acceleration.X);
            _audio?.Refresh(read.Value);
            if (_environment != null) _environment.Show(read.Value, Time.deltaTime);
            GameplayInputController controller = Input?.Controller;
            _loot?.Refresh(read.Value, Time.deltaTime, _actorId,
                controller != null && controller.CanAct ? _interactKey : null);
            _mapEffects?.Refresh(read.Value);
            _feedback?.Refresh(read.Value);
            _minimap?.Show(read.Value, _actorId);
            AimHook(read.Value, controller);
            if (_goblins == null || controller == null) return;
            _goblins.Refresh(read.Value, _actorId, controller.CanRequestAction ? controller.AimWorldDegrees : (float?)null,
                controller.View?.OwnWeaponSelection?.SelectedWeaponId);
        }

        /// <summary>The chat joins its rooms once the snapshot tells the player's team, and again a little later if it could
        /// not, or if its socket dropped.</summary>
        private void JoinChat(GameStateSnapshot snapshot)
        {
            if (_chat == null || _chatJoining || _chat.IsReady || Time.unscaledTime < _chatRetryAt) return;
            foreach (PlayerState player in snapshot.Players)
                if (player.ActorId == _actorId)
                {
                    _ = JoinChatAsync(player.TeamId);
                    return;
                }
        }

        private async Task JoinChatAsync(TeamId team)
        {
            NakamaMatchChat chat = _chat;
            _chatJoining = true;
            bool joined = await chat.JoinAsync(_matchId, team);
            if (this == null || chat != _chat) return;
            _chatJoining = false;
            if (!joined) _chatRetryAt = Time.unscaledTime + ChatRetrySeconds;
        }

        private void AimHook(GameStateSnapshot snapshot, GameplayInputController controller)
        {
            if (Feedback == null) return;
            if (controller != null && controller.CanAct
                && controller.View?.OwnWeaponSelection?.SelectedWeaponId == FirstPlayableIds.GrappleHook)
                foreach (MovementState goblin in snapshot.Movement)
                    if (goblin.ActorId == _actorId)
                    {
                        var from = new Vector3(goblin.Position.X, goblin.Position.Y);
                        Feedback.AimHook(_hook, from, controller.AimWorldDegrees, _goblins?.PlaceOf(_actorId) ?? from);
                        return;
                    }
            Feedback.AimHook(null, default, 0, default);
        }

        public void SetUiBlocked(bool blocked) => Input?.SetUiBlocked(blocked);

        private void ToggleBackpack() => ToggleItems(ItemsPage.Backpack);
        private void ToggleCrafting() => ToggleItems(ItemsPage.Crafting);
        private void ToggleItems(ItemsPage page) { if (!Hud.IsModal) Items.Toggle(page); }

        private void OnItemsOpenChanged(bool open) => SetUiBlocked(open || Hud.IsModal);

        /// <summary>The match menu and the result replace the items window and its buttons.</summary>
        private void OnHudModalChanged(bool modal)
        {
            if (modal) Items.Close();
            Items.gameObject.SetActive(!modal);
            SetUiBlocked(modal);
        }

        /// <summary>Escape closes Options first, then the Backpack or Crafting Book; only the next press reaches the match menu.</summary>
        private void TogglePause()
        {
            if (_options != null || _optionsClosedFrame == Time.frameCount) return;
            if (Items != null && Items.IsOpen) Items.Close();
            else Hud?.TogglePause();
        }

        /// <summary>Opens over the match menu, which stays open underneath and keeps gameplay input off.</summary>
        private void OpenOptions()
        {
            if (_options != null) return;
            var prefab = Resources.Load<GameObject>(OptionsScreen.ResourcePath);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + OptionsScreen.ResourcePath + ".prefab.");
            _options = Instantiate(prefab, transform).GetComponent<OptionsScreen>();
            _options.Closed += CloseOptions;
        }

        private void CloseOptions()
        {
            if (_options == null) return;
            _options.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_options.gameObject); else DestroyImmediate(_options.gameObject);
            _options = null;
            _optionsClosedFrame = Time.frameCount;
        }

        private void ApplyBindings()
        {
            string bindings = GameSettings.Current.InputBindingOverridesJson;
            if (bindings == _bindings) return;
            _bindings = bindings;
            Input?.ApplyBindingOverrides(bindings);
            ShowKeys();
        }

        private void ShowKeys()
        {
            if (Input == null) return;
            _interactKey = Input.KeyName("Interact");
            _tossKey = Input.KeyName("Toss");
            if (Hud != null) Hud.ShowKeys(Input.KeyName("CameraOverview"), Input.KeyName("CameraReset"), Input.KeyName("Ability"), Input.SlotKeyNames());
            if (Items != null) Items.ShowKeys(Input.KeyName("Backpack"), Input.KeyName("Crafting"));
        }

        private const float LandslideShake = 0.4f;

        private void PlayCue(FeedbackCue cue)
        {
            if (cue.Kind == FeedbackKind.TurnStarted) Hud?.ShowBanner(cue.Text);
            else if (cue.Kind == FeedbackKind.Hazard && (cue.Strike == EnvironmentStrikeKind.WaterRise || cue.Strike == EnvironmentStrikeKind.Landslide
                     || cue.Strike == EnvironmentStrikeKind.BossDefeated))
            {
                // Under the turn's banner, once even when it happens in two places.
                string banner = Hud?.BannerText;
                if (banner == null || !banner.Contains(cue.Text)) Hud?.ShowBanner(banner != null ? banner + "\n" + cue.Text : cue.Text);
            }
            else if (cue.AsksViewer && Feedback != null)
                Feedback.Play(new FeedbackCue(cue.Kind, cue.EventId, cue.Position, cue.Amount, $"{_tossKey}: GET TOSSED"));
            else if (Feedback != null) Feedback.Play(cue);
            bool rock = cue.Kind == FeedbackKind.Hazard && cue.Strike == EnvironmentStrikeKind.Meteor;
            if (rock && _environment != null) _environment.Fall(cue.Position);
            if (cue.Kind == FeedbackKind.Hazard && cue.Strike == EnvironmentStrikeKind.Landslide)
            {
                if (_environment != null) _environment.Crumble(cue.Position);
                if (CameraRig != null) CameraRig.Shake(LandslideShake);
            }
            bool boss = cue.Kind == FeedbackKind.Hazard
                && (cue.Strike == EnvironmentStrikeKind.BossAttack || cue.Strike == EnvironmentStrikeKind.BossSelfDestruct);
            // A boss's attack is drawn as a shot from the boss to where it lands.
            if (boss && cue.Strike == EnvironmentStrikeKind.BossAttack && _mapEffects != null
                && _mapEffects.PlayBossAttack(cue.Position, out Vector3 muzzle) && _environment != null)
                _environment.Shot(muzzle, cue.Position);
            bool sweep = cue.Kind == FeedbackKind.Hazard && cue.Strike == EnvironmentStrikeKind.TentacleSweep;
            if (sweep) _mapEffects?.PlayBossAttack(cue.Position, out _);
            rock |= boss || sweep; // Shakes like a falling rock.
            if ((cue.Kind == FeedbackKind.Explosion || rock) && CameraRig != null)
                CameraRig.Shake(_effects.Weapon(rock ? null : cue.WeaponId).Shake);
        }
        private void ReturnToMenu() => ExitRequested?.Invoke();
        public void Release()
        {
            if (_releasing) return;
            _releasing = true;
            try
            {
                GameSettings.Changed -= ApplyBindings;
                CloseOptions();
                if (Input != null) { Input.PauseRequested -= TogglePause; Input.TextEntryActive = null; }
                _feedback?.Dispose(); _feedback = null;
                _audio?.Dispose(); _audio = null;
                _loot?.Dispose(); _loot = null;
                _mapEffects?.Dispose(); _mapEffects = null;
                _goblins?.Dispose(); _goblins = null; _state = null; _events = null;
                _chat?.Dispose(); _chat = null; _chatJoining = false; _chatRetryAt = 0;
                if (_weather != null) _weather.Hide();
                _weather = null;
                if (_environment != null)
                {
                    _environment.Hide();
                    if (Application.isPlaying) Destroy(_environment.gameObject); else DestroyImmediate(_environment.gameObject);
                    _environment = null;
                }
                if (Feedback != null)
                {
                    Feedback.Clear();
                    if (Application.isPlaying) Destroy(Feedback.gameObject); else DestroyImmediate(Feedback.gameObject);
                    Feedback = null;
                }
                if (Items != null)
                {
                    if (Input != null) { Input.BackpackRequested -= ToggleBackpack; Input.CraftingRequested -= ToggleCrafting; }
                    Items.OpenChanged -= OnItemsOpenChanged;
                    Items.Unbind(); Items.gameObject.SetActive(false);
                    if (Application.isPlaying) Destroy(Items.gameObject); else DestroyImmediate(Items.gameObject);
                    Items = null;
                }
                if (Hud != null)
                {
                    Hud.ModalChanged -= OnHudModalChanged; Hud.ExitRequested -= ReturnToMenu;
                    Hud.OptionsRequested -= OpenOptions;
                    if (CameraRig != null)
                    {
                        Hud.ZoomRequested -= CameraRig.ZoomStep;
                        Hud.OverviewRequested -= CameraRig.ToggleOverview;
                        Hud.FollowRequested -= CameraRig.ResetFollow;
                    }
                    Hud.Unbind(); Hud.gameObject.SetActive(false);
                    if (Application.isPlaying) Destroy(Hud.gameObject); else DestroyImmediate(Hud.gameObject);
                    Hud = null;
                }
                Input?.Unbind();
                ExitRequested = null;
            }
            finally
            {
                CameraRig?.Release();
                if (_outputId != 0 && ActiveRoots.TryGetValue(_outputId, out var current) && current == this)
                    ActiveRoots.Remove(_outputId);
                _outputId = 0;
                _releasing = false;
            }
        }
        private void OnDestroy() => Release();
    }
}
