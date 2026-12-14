using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace SmashCStick
{
    public enum GroundDownMode
    {
        LookDown = 0,
        None = 1,
        NormalSlash = 2
    }

    public enum NailArtTriggerMode
    {
        LeftStickToggle = 0,
        LeftStickHold = 1,
        RightStickToggle = 2,
        RightStickHold = 3,
        NativeAttackOnly = 4,
        Disabled = 5
    }

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("hollow_knight.exe")]
    public sealed class SmashCStickPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.smashcstick.hollowknight";
        public const string PluginName = "Smash C-Stick (Right Stick Aerials)";
        public const string PluginVersion = "1.1.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<float> CfgActivationThreshold;
        internal static ConfigEntry<float> CfgResetThreshold;
        internal static ConfigEntry<float> CfgInputBufferSeconds;
        internal static ConfigEntry<bool> CfgAllowHoldRepeat;
        internal static ConfigEntry<NailArtTriggerMode> CfgNailArtTrigger;
        internal static ConfigEntry<bool> CfgRightStickUpDownCyclone;
        internal static ConfigEntry<bool> CfgBlockRightStickLookUp;
        internal static ConfigEntry<bool> CfgGroundUpSlash;
        internal static ConfigEntry<bool> CfgGroundSideSlash;
        internal static ConfigEntry<GroundDownMode> CfgGroundDownBehavior;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;

            CfgEnabled = Config.Bind(
                "General",
                "Enabled",
                true,
                "Enable or disable Smash-style right stick directional attacks.");

            CfgActivationThreshold = Config.Bind(
                "Stick",
                "ActivationThreshold",
                0.55f,
                new ConfigDescription(
                    "Right stick deflection magnitude required to trigger a directional slash.",
                    new AcceptableValueRange<float>(0.25f, 0.90f)));

            CfgResetThreshold = Config.Bind(
                "Stick",
                "ResetThreshold",
                0.28f,
                new ConfigDescription(
                    "Right stick must return below this magnitude (or rotate >= 60 deg) before re-triggering.",
                    new AcceptableValueRange<float>(0.10f, 0.50f)));

            CfgInputBufferSeconds = Config.Bind(
                "Feel",
                "InputBufferSeconds",
                0.12f,
                new ConfigDescription(
                    "Input buffer window (seconds) so flicking slightly before attack cooldown ends still fires on the first legal frame.",
                    new AcceptableValueRange<float>(0.0f, 0.25f)));

            CfgAllowHoldRepeat = Config.Bind(
                "Feel",
                "AllowHoldRepeat",
                false,
                "If false (recommended, true Smash C-Stick feel), each flick fires one attack until stick returns to center or rotates >= 60 deg. If true, holding the stick repeats attacks.");

            CfgNailArtTrigger = Config.Bind(
                "Feel",
                "NailArtTrigger",
                NailArtTriggerMode.LeftStickToggle,
                "Nail Art (Great Slash / Cyclone Slash / Dash Slash) control: LeftStickToggle (recommended: tap L3 once to arm one-shot vanilla charge; flick Right Stick Left/Right for Great/Dash Slash, Up/Down for Cyclone Slash, or press Attack/L3 to unleash; flicking before full charge immediately cancels into an emergency aerial), LeftStickHold, RightStickToggle, RightStickHold, NativeAttackOnly, or Disabled.");

            CfgRightStickUpDownCyclone = Config.Bind(
                "Feel",
                "RightStickUpDownCyclone",
                true,
                "When fully charged and Cyclone Slash is unlocked: true = Right Stick Up/Down unleashes Cyclone Slash; false = cancels L3 charge and performs a normal Up-Air / Down-Air instead.");

            CfgGroundUpSlash = Config.Bind(
                "Ground",
                "GroundUpSlash",
                true,
                "Allow right stick UP while grounded to perform an Up-Slash (Up-Tilt). Left stick up/down camera look always remains available.");

            CfgGroundSideSlash = Config.Bind(
                "Ground",
                "GroundSideSlash",
                true,
                "Allow right stick LEFT/RIGHT while grounded to perform horizontal slashes (Side-Tilts).");

            CfgGroundDownBehavior = Config.Bind(
                "Ground",
                "GroundDownBehavior",
                GroundDownMode.LookDown,
                "Right stick DOWN behavior while standing on the ground: LookDown = instant vanilla look-down camera (recommended); None = ignore; NormalSlash = forward slash.");

            CfgBlockRightStickLookUp = Config.Bind(
                "Camera",
                "BlockRightStickLookUp",
                true,
                "Prevent right stick UP from triggering camera look-up during gameplay (left stick look-up/down and menu scrolling remain unaffected).");

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(HeroControllerCStickPatch));
            HeroControllerCStickPatch.PatchPlayMakerActions(_harmony);
            HeroControllerCStickPatch.LogReflectionDiagnostics();

            Log.LogInfo(string.Format("{0} v{1} loaded! Zero-momentum aerials + L3 Directional Nail Arts ready.", PluginName, PluginVersion));
        }

        private void OnDestroy()
        {
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
                _harmony = null;
            }
        }
    }

    internal enum CStickDirection
    {
        None = 0,
        Up = 1,
        Down = 2,
        Left = 3,
        Right = 4
    }

    internal enum NailArtChoiceOverride
    {
        Vanilla = 0,
        ForceGreatSlash = 1,
        ForceCyclone = 2
    }

    [HarmonyPatch(typeof(HeroController))]
    internal static class HeroControllerCStickPatch
    {
        private sealed class DummyActionSet : InControl.PlayerActionSet { }

        private static readonly DummyActionSet DummySet = new DummyActionSet();
        private static readonly InControl.PlayerAction DummyInactiveAction = new InControl.PlayerAction("SmashCStick_Dummy", DummySet);

        private static readonly FieldInfo FieldIsGameplayScene = AccessTools.Field(typeof(HeroController), "isGameplayScene");
        private static readonly FieldInfo FieldGameManager = AccessTools.Field(typeof(HeroController), "gm");
        private static readonly FieldInfo FieldInputHandler = AccessTools.Field(typeof(HeroController), "inputHandler");
        private static readonly FieldInfo FieldAttackQueuing = AccessTools.Field(typeof(HeroController), "attackQueuing");
        private static readonly FieldInfo FieldNailChargeTimer = AccessTools.Field(typeof(HeroController), "nailChargeTimer");
        private static readonly FieldInfo FieldNailChargeTime = AccessTools.Field(typeof(HeroController), "nailChargeTime");
        private static readonly FieldInfo FieldArtChargeEffect = AccessTools.Field(typeof(HeroController), "artChargeEffect");
        private static readonly FieldInfo FieldArtChargedEffect = AccessTools.Field(typeof(HeroController), "artChargedEffect");
        private static readonly FieldInfo FieldAudioCtrl = AccessTools.Field(typeof(HeroController), "audioCtrl");
        private static readonly FieldInfo FieldGameController = AccessTools.Field(typeof(InputHandler), "gameController");
        private static readonly FieldInfo FieldInventoryFsm = AccessTools.Field(typeof(GameManager), "inventoryFSM");

        private static readonly MethodInfo MethodCanAttack = AccessTools.Method(typeof(HeroController), "CanAttack");
        private static readonly MethodInfo MethodDoAttack = AccessTools.Method(typeof(HeroController), "DoAttack");
        private static readonly MethodInfo MethodAudioStopSound = AccessTools.Method(typeof(HeroAudioController), "StopSound", new Type[] { typeof(HeroSounds) });

        // Cached PlayMaker reflection handles (avoids compile-time dependency on PlayMaker.dll)
        private static readonly Type TypePlayMakerFsm = AccessTools.TypeByName("PlayMakerFSM");
        private static readonly Type TypeFsmStateAction = AccessTools.TypeByName("HutongGames.PlayMaker.FsmStateAction");
        private static readonly Type TypeFsm = AccessTools.TypeByName("HutongGames.PlayMaker.Fsm");
        private static readonly Type TypeFsmEvent = AccessTools.TypeByName("HutongGames.PlayMaker.FsmEvent");
        private static readonly PropertyInfo PropPlayMakerFsmActiveStateName = TypePlayMakerFsm != null ? AccessTools.Property(TypePlayMakerFsm, "ActiveStateName") : null;
        private static readonly PropertyInfo PropActionFsm = TypeFsmStateAction != null ? AccessTools.Property(TypeFsmStateAction, "Fsm") : null;
        private static readonly PropertyInfo PropFsmComponent = TypeFsm != null ? AccessTools.Property(TypeFsm, "FsmComponent") : null;
        private static readonly PropertyInfo PropFsmName = TypeFsm != null ? AccessTools.Property(TypeFsm, "Name") : null;
        private static readonly PropertyInfo PropFsmGameObject = TypeFsm != null ? AccessTools.Property(TypeFsm, "GameObject") : null;
        private static readonly MethodInfo MethodFsmEvent = (TypeFsm != null && TypeFsmEvent != null)
            ? AccessTools.Method(TypeFsm, "Event", new Type[] { TypeFsmEvent })
            : null;
        private static readonly MethodInfo MethodFsmEventIsNullOrEmpty = TypeFsmEvent != null
            ? AccessTools.Method(TypeFsmEvent, "IsNullOrEmpty", new Type[] { TypeFsmEvent })
            : null;

        private static FieldInfo _fieldLfaGm;
        private static FieldInfo _fieldLfaWasReleased;
        private static FieldInfo _fieldLfuIsPressed;
        private static FieldInfo _fieldLfdIsPressed;
        private static bool _patchedSendEventByScale;
        private static bool _patchedOneAxisIsPressed;

        private static bool _hasLatch;
        private static float _latchedAngleDeg;
        private static CStickDirection _bufferedDir = CStickDirection.None;
        private static float _bufferExpireTime;
        private static int _lastHeroInstanceId;
        private static bool _executingDirectCStick;

        // L3 / R3 / Native-Attack Nail Art (Great Slash / Cyclone Slash / Dash Slash) state
        private static bool _fakeAttackPressed;
        private static object _fakeAttackAction;
        private static bool _chargeBtnPressed;
        private static bool _chargeBtnIgnoreUntilRelease;
        private static bool _chargeBtnChargingActive;
        private static bool _toggleActive;
        private static bool _toggleSawCharging;
        private static float _toggleArmDeadline;
        private static bool _chargeReleasePending;
        private static float _chargeReleaseExpire;
        private static int _pendingNailArtFacing;
        private static float _pendingNailArtFacingExpire;
        private static NailArtChoiceOverride _pendingNailArtChoice = NailArtChoiceOverride.Vanilla;
        private static float _pendingNailArtChoiceExpire;

        internal static void PatchPlayMakerActions(Harmony harmony)
        {
            var tUp = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForRsUp");
            var mUp = tUp != null ? AccessTools.Method(tUp, "OnUpdate") : null;
            if (mUp != null)
                harmony.Patch(mUp, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "BlockPlayMakerRsUpPrefix"));

            var tDown = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForRsDown");
            var mDown = tDown != null ? AccessTools.Method(tDown, "OnUpdate") : null;
            if (mDown != null)
                harmony.Patch(mDown, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "BlockPlayMakerRsDownPrefix"));

            var tLfa = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForAttack");
            var mLfa = tLfa != null ? AccessTools.Method(tLfa, "OnUpdate") : null;
            if (mLfa != null)
            {
                _fieldLfaGm = AccessTools.Field(tLfa, "gm");
                _fieldLfaWasReleased = AccessTools.Field(tLfa, "wasReleased");
                harmony.Patch(mLfa, postfix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "ListenForAttackOnUpdatePostfix"));
            }

            var tLfu = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForUp");
            var mLfu = tLfu != null ? AccessTools.Method(tLfu, "CheckForInput") : null;
            if (mLfu != null)
            {
                _fieldLfuIsPressed = AccessTools.Field(tLfu, "isPressed");
                harmony.Patch(mLfu, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "NailArtMoveChoiceUpDownPrefix"));
            }

            var tLfd = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForDown");
            var mLfd = tLfd != null ? AccessTools.Method(tLfd, "CheckForInput") : null;
            if (mLfd != null)
            {
                _fieldLfdIsPressed = AccessTools.Field(tLfd, "isPressed");
                harmony.Patch(mLfd, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "NailArtMoveChoiceUpDownPrefix"));
            }

            // HK1 Nail Arts "Facing?" (Great Slash) and "Facing? 2" (Dash Slash) decide LEFT/RIGHT via SendEventByScale!
            var tScale = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SendEventByScale");
            var mScale = tScale != null ? AccessTools.Method(tScale, "OnEnter") : null;
            if (mScale != null)
            {
                harmony.Patch(mScale, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "SendEventByScaleOnEnterPrefix"));
                _patchedSendEventByScale = true;
            }

            var mIsPressed = AccessTools.PropertyGetter(typeof(InControl.OneAxisInputControl), "IsPressed");
            if (mIsPressed != null)
            {
                harmony.Patch(mIsPressed, postfix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "OneAxisIsPressedPostfix"));
                _patchedOneAxisIsPressed = true;
            }
        }

        internal static void LogReflectionDiagnostics()
        {
            bool ok = PropPlayMakerFsmActiveStateName != null
                && PropActionFsm != null
                && PropFsmComponent != null
                && MethodFsmEvent != null
                && _fieldLfaWasReleased != null
                && _fieldLfuIsPressed != null
                && _fieldLfdIsPressed != null
                && _patchedSendEventByScale
                && _patchedOneAxisIsPressed
                && FieldNailChargeTimer != null
                && FieldNailChargeTime != null;
            if (!ok)
            {
                SmashCStickPlugin.Log.LogWarning(string.Format(
                    "PlayMaker/NailArt reflection partial: ActiveState={0}, ActionFsm={1}, FsmComp={2}, FsmEvent={3}, LfaRel={4}, Lfu={5}, Lfd={6}, Scale={7}, IsPressed={8}, Timer={9}, Time={10}",
                    PropPlayMakerFsmActiveStateName != null,
                    PropActionFsm != null,
                    PropFsmComponent != null,
                    MethodFsmEvent != null,
                    _fieldLfaWasReleased != null,
                    _fieldLfuIsPressed != null,
                    _fieldLfdIsPressed != null,
                    _patchedSendEventByScale,
                    _patchedOneAxisIsPressed,
                    FieldNailChargeTimer != null,
                    FieldNailChargeTime != null));
            }
        }

        private static bool IsFsmEventNullOrEmpty(object fsmEvent)
        {
            if (fsmEvent == null) return true;
            if (MethodFsmEventIsNullOrEmpty != null)
                return (bool)MethodFsmEventIsNullOrEmpty.Invoke(null, new object[] { fsmEvent });
            return false;
        }

        private static void OneAxisIsPressedPostfix(object __instance, ref bool __result)
        {
            if (!_fakeAttackPressed)
                return;
            if (ReferenceEquals(__instance, _fakeAttackAction))
                __result = true;
        }

        private static bool IsActionOwnedByNailArtsState(HeroController hc, object action, string requiredState)
        {
            if (hc == null || action == null || PropActionFsm == null || PropFsmName == null || PropFsmGameObject == null)
                return false;

            object fsm = PropActionFsm.GetValue(action, null);
            if (fsm == null)
                return false;

            string name = PropFsmName.GetValue(fsm, null) as string;
            if (name != "Nail Arts")
                return false;

            var go = PropFsmGameObject.GetValue(fsm, null) as GameObject;
            if (go == null || (go != hc.gameObject && !go.transform.IsChildOf(hc.transform)))
                return false;

            if (!string.IsNullOrEmpty(requiredState))
            {
                object fsmComp = PropFsmComponent != null ? PropFsmComponent.GetValue(fsm, null) : null;
                if (fsmComp == null || PropPlayMakerFsmActiveStateName == null)
                    return false;
                string activeState = PropPlayMakerFsmActiveStateName.GetValue(fsmComp, null) as string;
                if (activeState != requiredState)
                    return false;
            }
            return true;
        }

        private static void ListenForAttackOnUpdatePostfix(object __instance)
        {
            if (!SmashCStickPlugin.CfgEnabled.Value || !_chargeReleasePending)
                return;

            if (Time.unscaledTime > _chargeReleaseExpire)
            {
                _chargeReleasePending = false;
                _chargeReleaseExpire = 0f;
                return;
            }

            var hc = HeroController.instance;
            if (hc == null || hc.transitionState != HeroTransitionState.WAITING_TO_TRANSITION)
                return;

            if (!IsActionOwnedByNailArtsState(hc, __instance, "Inactive"))
                return;

            if (_fieldLfaGm != null)
            {
                var gm = _fieldLfaGm.GetValue(__instance) as GameManager;
                if (gm != null && gm.isPaused)
                    return;
            }

            object fsm = PropActionFsm != null ? PropActionFsm.GetValue(__instance, null) : null;
            object relEvt = _fieldLfaWasReleased != null ? _fieldLfaWasReleased.GetValue(__instance) : null;
            if (fsm == null || MethodFsmEvent == null || IsFsmEventNullOrEmpty(relEvt))
                return;

            _chargeReleasePending = false;
            _chargeReleaseExpire = 0f;
            MethodFsmEvent.Invoke(fsm, new object[] { relEvt });
        }

        // Control HK1 Nail Arts "Move Choice" state cleanly when released via Right Stick:
        // - Left/Right flick -> ForceGreatSlash (suppress ListenForUp/Down so angled Left Stick never misfires Cyclone!)
        // - Up/Down flick (when Cyclone unlocked) -> ForceCyclone (fires CYCLONE without needing Left Stick Up/Down!)
        private static bool NailArtMoveChoiceUpDownPrefix(object __instance)
        {
            if (!SmashCStickPlugin.CfgEnabled.Value || _pendingNailArtChoice == NailArtChoiceOverride.Vanilla)
                return true;

            if (Time.unscaledTime > _pendingNailArtChoiceExpire)
            {
                _pendingNailArtChoice = NailArtChoiceOverride.Vanilla;
                _pendingNailArtChoiceExpire = 0f;
                return true;
            }

            var hc = HeroController.instance;
            if (hc == null || !IsActionOwnedByNailArtsState(hc, __instance, "Move Choice"))
                return true;

            if (_pendingNailArtChoice == NailArtChoiceOverride.ForceGreatSlash)
            {
                // Skip ListenForUp / ListenForDown so Move Choice proceeds straight to SendEvent(GREAT SLASH)
                return false;
            }

            if (_pendingNailArtChoice == NailArtChoiceOverride.ForceCyclone)
            {
                object fsm = PropActionFsm != null ? PropActionFsm.GetValue(__instance, null) : null;
                object evt = null;
                string typeName = __instance.GetType().Name;
                if (typeName == "ListenForUp" && _fieldLfuIsPressed != null)
                    evt = _fieldLfuIsPressed.GetValue(__instance);
                else if (typeName == "ListenForDown" && _fieldLfdIsPressed != null)
                    evt = _fieldLfdIsPressed.GetValue(__instance);

                if (fsm != null && MethodFsmEvent != null && !IsFsmEventNullOrEmpty(evt))
                {
                    _pendingNailArtChoice = NailArtChoiceOverride.Vanilla;
                    _pendingNailArtChoiceExpire = 0f;
                    MethodFsmEvent.Invoke(fsm, new object[] { evt });
                    return false;
                }
            }
            return true;
        }

        // Apply zero-momentum Left/Right facing right when HK1 Nail Arts enters "Facing?" (Great Slash)
        // or "Facing? 2" (Dash Slash). In HK1 resources.assets, CallMethodProper(GetState) is disabled in both
        // states and SendEventByScale is the sole active action determining LEFT vs RIGHT!
        private static void SendEventByScaleOnEnterPrefix(object __instance)
        {
            if (!SmashCStickPlugin.CfgEnabled.Value || _pendingNailArtFacing == 0)
                return;

            if (Time.unscaledTime > _pendingNailArtFacingExpire)
            {
                _pendingNailArtFacing = 0;
                _pendingNailArtFacingExpire = 0f;
                return;
            }

            var hc = HeroController.instance;
            if (hc == null)
                return;

            if (IsActionOwnedByNailArtsState(hc, __instance, "Facing?")
                || IsActionOwnedByNailArtsState(hc, __instance, "Facing? 2"))
            {
                int facing = _pendingNailArtFacing;
                _pendingNailArtFacing = 0;
                _pendingNailArtFacingExpire = 0f;
                if (hc.cState != null && !hc.cState.wallSliding)
                {
                    if (facing < 0) hc.FaceLeft();
                    else if (facing > 0) hc.FaceRight();
                }
            }
        }

        // Suppress LookForQueueInput's DoAttack() when pressing native Attack to unleash an already-charged L3/R3 Nail Art!
        [HarmonyPrefix]
        [HarmonyPatch("DoAttack")]
        private static bool DoAttackPrefix()
        {
            if (_executingDirectCStick)
                return true;

            if (_chargeReleasePending && Time.unscaledTime <= _chargeReleaseExpire)
                return false;

            _pendingNailArtFacing = 0;
            _pendingNailArtFacingExpire = 0f;
            return true;
        }

        private static bool ShouldAllowGroundRsDownLook(HeroController hc)
        {
            if (hc == null || hc.cState == null || !hc.cState.onGround)
                return false;
            if (SmashCStickPlugin.CfgGroundDownBehavior.Value != GroundDownMode.LookDown)
                return false;
            if (_chargeBtnPressed || _toggleActive || _chargeReleasePending || hc.cState.nailCharging || hc.controlReqlinquished)
                return false;
            return true;
        }

        private static bool BlockPlayMakerRsUpPrefix()
        {
            if (!SmashCStickPlugin.CfgEnabled.Value || !SmashCStickPlugin.CfgBlockRightStickLookUp.Value)
                return true;
            var hc = HeroController.instance;
            if (hc != null && IsGameplayActive(hc))
                return false;
            return true;
        }

        private static bool BlockPlayMakerRsDownPrefix()
        {
            if (!SmashCStickPlugin.CfgEnabled.Value)
                return true;
            var hc = HeroController.instance;
            if (hc != null && IsGameplayActive(hc))
            {
                if (ShouldAllowGroundRsDownLook(hc))
                    return true;
                return false;
            }
            return true;
        }

        internal struct UpdateSwapState
        {
            public HeroActions Actions;
            public InControl.PlayerAction SavedRsUp;
            public InControl.PlayerAction SavedRsDown;
            public Vector2 CachedRightStick;
            public bool SwappedUp;
            public bool SwappedDown;
        }

        [HarmonyPrefix]
        [HarmonyPatch("Update")]
        private static void UpdatePrefix(HeroController __instance, out UpdateSwapState __state)
        {
            __state = default(UpdateSwapState);
            if (__instance == null || !SmashCStickPlugin.CfgEnabled.Value)
                return;

            int id = __instance.GetInstanceID();
            if (id != _lastHeroInstanceId)
            {
                _lastHeroInstanceId = id;
                ResetState();
            }

            var ih = FieldInputHandler != null ? (InputHandler)FieldInputHandler.GetValue(__instance) : null;
            if (ih == null || ih.inputActions == null || ih.inputActions.rightStick == null)
                return;

            var actions = ih.inputActions;
            __state.Actions = actions;
            __state.CachedRightStick = actions.rightStick.Vector;

            // Process L3/R3 Nail Art charging BEFORE IsGameplayActive so charging stays live through dashes
            UpdateNailArtChargeState(__instance, ih, actions, __state.CachedRightStick);

            if (!IsGameplayActive(__instance))
                return;

            if (SmashCStickPlugin.CfgBlockRightStickLookUp.Value)
            {
                __state.SavedRsUp = actions.rs_up;
                actions.rs_up = DummyInactiveAction;
                __state.SwappedUp = true;
            }

            if (!ShouldAllowGroundRsDownLook(__instance))
            {
                __state.SavedRsDown = actions.rs_down;
                actions.rs_down = DummyInactiveAction;
                __state.SwappedDown = true;
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch("Update")]
        private static Exception UpdateFinalizer(HeroController __instance, UpdateSwapState __state, Exception __exception)
        {
            RestoreSwaps(ref __state);
            return __exception;
        }

        private static void RestoreSwaps(ref UpdateSwapState state)
        {
            _fakeAttackPressed = false;
            _fakeAttackAction = null;
            if (state.Actions == null) return;
            if (state.SwappedUp)
            {
                state.Actions.rs_up = state.SavedRsUp;
                state.SwappedUp = false;
            }
            if (state.SwappedDown)
            {
                state.Actions.rs_down = state.SavedRsDown;
                state.SwappedDown = false;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        private static void UpdatePostfix(HeroController __instance, ref UpdateSwapState __state)
        {
            RestoreSwaps(ref __state);

            if (!SmashCStickPlugin.CfgEnabled.Value)
            {
                ResetState();
                return;
            }

            if (__instance == null) return;

            int id = __instance.GetInstanceID();
            if (id != _lastHeroInstanceId)
            {
                _lastHeroInstanceId = id;
                ResetState();
            }

            if (__state.Actions == null)
                return;

            // For one-shot L3/R3 toggle: track when vanilla charging actually starts, and auto-disarm
            // if vanilla cancelled it (damage, Focus, Spell, SuperDash, cutscene) or arming timed out!
            if (_toggleActive && !_chargeReleasePending && __instance.cState != null)
            {
                if (__instance.cState.nailCharging)
                {
                    _toggleSawCharging = true;
                }
                else if (_toggleSawCharging || Time.unscaledTime > _toggleArmDeadline)
                {
                    _toggleActive = false;
                    _toggleSawCharging = false;
                    _chargeBtnChargingActive = false;
                }
            }

            Vector2 rs = __state.CachedRightStick;
            float mag = rs.magnitude;
            float fireThresh = SmashCStickPlugin.CfgActivationThreshold.Value;
            float resetThresh = Mathf.Min(SmashCStickPlugin.CfgResetThreshold.Value, fireThresh - 0.05f);

            // Handle Nail Art directional release & emergency C-Stick cancel before normal C-Stick
            if (HandleNailArtStickFlick(__instance, rs, mag, fireThresh, resetThresh))
                return;

            if (!IsGameplayActive(__instance))
            {
                _bufferedDir = CStickDirection.None;
                return;
            }

            if (mag < resetThresh)
            {
                _hasLatch = false;
            }
            else if (mag >= fireThresh)
            {
                float angleDeg = Mathf.Atan2(rs.y, rs.x) * Mathf.Rad2Deg;
                // 60-degree angular hysteresis prevents accidental adjacent slashes when releasing a diagonal!
                bool rotatedEnough = !_hasLatch || Mathf.Abs(Mathf.DeltaAngle(_latchedAngleDeg, angleDeg)) >= 60f;
                if (SmashCStickPlugin.CfgAllowHoldRepeat.Value || rotatedEnough)
                {
                    _hasLatch = true;
                    _latchedAngleDeg = angleDeg;
                    CStickDirection dir = ClassifyCardinal(rs);
                    if (IsDirectionAttackAllowed(__instance, dir))
                    {
                        _bufferedDir = dir;
                        _bufferExpireTime = Time.unscaledTime + SmashCStickPlugin.CfgInputBufferSeconds.Value;
                    }
                }
            }

            if (_bufferedDir == CStickDirection.None)
                return;

            if (Time.unscaledTime > _bufferExpireTime)
            {
                _bufferedDir = CStickDirection.None;
                return;
            }

            if (!IsDirectionAttackAllowed(__instance, _bufferedDir))
            {
                _bufferedDir = CStickDirection.None;
                return;
            }

            if (!CanExecuteCStickAttack(__instance))
                return;

            CStickDirection toFire = _bufferedDir;
            _bufferedDir = CStickDirection.None;

            ExecuteDirectionalAttack(__instance, toFire);
        }

        private static bool IsStickButtonPressed(InputHandler ih, HeroActions actions, bool isRightStick)
        {
            if (actions != null)
            {
                var dev = actions.ActiveDevice;
                if (dev != null && (isRightStick ? dev.RightStickButton.IsPressed : dev.LeftStickButton.IsPressed))
                    return true;
                if (actions.Device != null && (isRightStick ? actions.Device.RightStickButton.IsPressed : actions.Device.LeftStickButton.IsPressed))
                    return true;
            }
            if (ih != null && FieldGameController != null)
            {
                var gc = FieldGameController.GetValue(ih) as InControl.InputDevice;
                if (gc != null && (isRightStick ? gc.RightStickButton.IsPressed : gc.LeftStickButton.IsPressed))
                    return true;
            }
            var active = InControl.InputManager.ActiveDevice;
            return active != null && (isRightStick ? active.RightStickButton.IsPressed : active.LeftStickButton.IsPressed);
        }

        private static bool IsInventoryOpen(GameManager gm)
        {
            if (gm == null || FieldInventoryFsm == null || PropPlayMakerFsmActiveStateName == null)
                return false;
            object invFsm = FieldInventoryFsm.GetValue(gm);
            if (invFsm == null) return false;
            string state = PropPlayMakerFsmActiveStateName.GetValue(invFsm, null) as string;
            return !string.IsNullOrEmpty(state) && state != "Closed" && state != "Init" && state != "Init Heart Pieces";
        }

        private static bool IsInActivePlaySession(HeroController hc)
        {
            if (hc == null || hc.cState == null)
                return false;

            if (FieldIsGameplayScene != null && !(bool)FieldIsGameplayScene.GetValue(hc))
                return false;

            if (hc.transitionState != HeroTransitionState.WAITING_TO_TRANSITION)
                return false;

            var gm = FieldGameManager != null ? (GameManager)FieldGameManager.GetValue(hc) : null;
            if (gm != null)
            {
                if (gm.isPaused || gm.gameState != GameState.PLAYING || gm.RespawningHero)
                    return false;
                if (IsInventoryOpen(gm))
                    return false;
            }

            var st = hc.cState;
            if (st.isPaused || st.dead || st.transitioning || st.hazardDeath || st.hazardRespawning)
                return false;

            return true;
        }

        private static bool HasAnyNailArtUnlocked(HeroController hc)
        {
            return hc != null && hc.playerData != null && hc.playerData.hasNailArt;
        }

        private static bool IsNailChargeReady(HeroController hc)
        {
            if (hc == null || FieldNailChargeTimer == null || FieldNailChargeTime == null)
                return false;
            float timer = (float)FieldNailChargeTimer.GetValue(hc);
            float needed = (float)FieldNailChargeTime.GetValue(hc);
            return needed > 0f && timer >= needed;
        }

        private static void CancelHk1NailCharge(HeroController hc)
        {
            if (hc == null) return;
            if (FieldArtChargeEffect != null)
            {
                var go = FieldArtChargeEffect.GetValue(hc) as GameObject;
                if (go != null) go.SetActive(false);
            }
            if (FieldArtChargedEffect != null)
            {
                var go = FieldArtChargedEffect.GetValue(hc) as GameObject;
                if (go != null) go.SetActive(false);
            }
            if (FieldAudioCtrl != null && MethodAudioStopSound != null)
            {
                var ac = FieldAudioCtrl.GetValue(hc);
                if (ac != null)
                {
                    MethodAudioStopSound.Invoke(ac, new object[] { HeroSounds.NAIL_ART_CHARGE });
                    MethodAudioStopSound.Invoke(ac, new object[] { HeroSounds.NAIL_ART_READY });
                }
            }
            if (hc.cState != null)
                hc.cState.nailCharging = false;
            if (FieldNailChargeTimer != null)
                FieldNailChargeTimer.SetValue(hc, 0f);
        }

        private static void ClearNailArtChargeState(bool resetIgnore)
        {
            _fakeAttackPressed = false;
            _fakeAttackAction = null;
            _chargeBtnPressed = false;
            if (resetIgnore)
                _chargeBtnIgnoreUntilRelease = false;
            _chargeBtnChargingActive = false;
            _toggleActive = false;
            _toggleSawCharging = false;
            _toggleArmDeadline = 0f;
            _chargeReleasePending = false;
            _chargeReleaseExpire = 0f;
            _pendingNailArtFacing = 0;
            _pendingNailArtFacingExpire = 0f;
            _pendingNailArtChoice = NailArtChoiceOverride.Vanilla;
            _pendingNailArtChoiceExpire = 0f;
        }

        private static void CancelStickChargeForEmergencyAttack(HeroController hc)
        {
            bool wasBtnHeld = _chargeBtnPressed;
            _toggleActive = false;
            _toggleSawCharging = false;
            _toggleArmDeadline = 0f;
            _chargeBtnChargingActive = false;
            if (wasBtnHeld)
            {
                _chargeBtnPressed = false;
                _chargeBtnIgnoreUntilRelease = true;
            }
            CancelHk1NailCharge(hc);
        }

        private static void TriggerNailArtRelease(HeroController hc, int aimFacing, NailArtChoiceOverride choice, bool lockButtonUntilRelease)
        {
            if (hc == null) return;
            int finalFacing = (hc.cState != null && hc.cState.wallSliding) ? 0 : aimFacing;
            _pendingNailArtFacing = finalFacing;
            // 0.65s window comfortably spans Dash Slash waiting for DASH END -> DSlash Start -> Facing? 2!
            _pendingNailArtFacingExpire = finalFacing != 0 ? Time.unscaledTime + 0.65f : 0f;
            _pendingNailArtChoice = choice;
            _pendingNailArtChoiceExpire = choice != NailArtChoiceOverride.Vanilla ? Time.unscaledTime + 0.35f : 0f;
            _chargeReleasePending = true;
            _chargeReleaseExpire = Time.unscaledTime + 0.15f;
            _chargeBtnChargingActive = false;
            _toggleActive = false;
            _toggleSawCharging = false;
            _toggleArmDeadline = 0f;
            if (lockButtonUntilRelease)
            {
                _chargeBtnPressed = false;
                _chargeBtnIgnoreUntilRelease = true;
            }
        }

        private static void UpdateNailArtChargeState(HeroController hc, InputHandler ih, HeroActions actions, Vector2 rs)
        {
            if (_chargeReleasePending && Time.unscaledTime > _chargeReleaseExpire)
            {
                _chargeReleasePending = false;
                _chargeReleaseExpire = 0f;
            }
            if (_pendingNailArtFacing != 0 && Time.unscaledTime > _pendingNailArtFacingExpire)
            {
                _pendingNailArtFacing = 0;
                _pendingNailArtFacingExpire = 0f;
            }
            if (_pendingNailArtChoice != NailArtChoiceOverride.Vanilla && Time.unscaledTime > _pendingNailArtChoiceExpire)
            {
                _pendingNailArtChoice = NailArtChoiceOverride.Vanilla;
                _pendingNailArtChoiceExpire = 0f;
            }

            NailArtTriggerMode mode = SmashCStickPlugin.CfgNailArtTrigger.Value;
            bool isToggle = mode == NailArtTriggerMode.LeftStickToggle || mode == NailArtTriggerMode.RightStickToggle;
            bool isHold = mode == NailArtTriggerMode.LeftStickHold || mode == NailArtTriggerMode.RightStickHold;
            bool usesStickBtn = isToggle || isHold;
            bool usesRightStickBtn = mode == NailArtTriggerMode.RightStickToggle || mode == NailArtTriggerMode.RightStickHold;

            if (mode == NailArtTriggerMode.Disabled
                || actions == null
                || actions.attack == null
                || !IsInActivePlaySession(hc)
                || !HasAnyNailArtUnlocked(hc))
            {
                bool btnStillDown = usesStickBtn && IsStickButtonPressed(ih, actions, usesRightStickBtn);
                if (_chargeBtnPressed || _toggleActive || _chargeBtnChargingActive || _chargeReleasePending)
                    _chargeBtnIgnoreUntilRelease = btnStillDown;
                else if (!btnStillDown)
                    _chargeBtnIgnoreUntilRelease = false;
                ClearNailArtChargeState(false);
                return;
            }

            if (!usesStickBtn)
            {
                _chargeBtnPressed = false;
                _chargeBtnIgnoreUntilRelease = false;
                _chargeBtnChargingActive = false;
                _toggleActive = false;
                _toggleSawCharging = false;
                return;
            }

            if (!_patchedOneAxisIsPressed)
                return;

            bool btnDown = IsStickButtonPressed(ih, actions, usesRightStickBtn);
            bool realAttackDown = actions.attack.IsPressed;
            bool realAttackWasPressed = actions.attack.WasPressed;

            if (_chargeBtnIgnoreUntilRelease)
            {
                if (!btnDown)
                    _chargeBtnIgnoreUntilRelease = false;
                if (_chargeReleasePending && !realAttackDown)
                {
                    if (FieldAttackQueuing != null)
                        FieldAttackQueuing.SetValue(hc, false);
                    _fakeAttackAction = actions.attack;
                    _fakeAttackPressed = true;
                }
                return;
            }

            // Pressing native Attack while L3/R3 is charging:
            // - If ALREADY fully charged: unleash vanilla Nail Art (respecting Left Stick Up/Down & Dash)!
            // - If NOT yet fully charged: cancel stick charge immediately so Attack fires a normal slash/aerial!
            if ((_toggleActive || (_chargeBtnChargingActive && isHold)) && realAttackWasPressed)
            {
                if (IsNailChargeReady(hc))
                {
                    if (FieldAttackQueuing != null)
                        FieldAttackQueuing.SetValue(hc, false);
                    TriggerNailArtRelease(hc, 0, NailArtChoiceOverride.Vanilla, btnDown);
                    return;
                }
                else
                {
                    CancelStickChargeForEmergencyAttack(hc);
                    return;
                }
            }

            if (isToggle)
            {
                if (!_chargeBtnPressed)
                {
                    if (btnDown)
                    {
                        if (!_toggleActive)
                        {
                            _chargeBtnPressed = true;
                            _toggleActive = true;
                            _toggleSawCharging = false;
                            _toggleArmDeadline = Time.unscaledTime + 0.80f;
                            _chargeBtnChargingActive = true;
                        }
                        else
                        {
                            if (!realAttackDown && IsNailChargeReady(hc))
                            {
                                TriggerNailArtRelease(hc, 0, NailArtChoiceOverride.Vanilla, true);
                            }
                            else
                            {
                                CancelStickChargeForEmergencyAttack(hc);
                                _chargeBtnIgnoreUntilRelease = true;
                            }
                        }
                    }
                }
                else
                {
                    if (!btnDown)
                    {
                        _chargeBtnPressed = false;
                        // Seamless Hold compatibility: holding stick button all the way until full charge releases Nail Art on lift!
                        if (_toggleActive && !realAttackDown && IsNailChargeReady(hc))
                        {
                            TriggerNailArtRelease(hc, 0, NailArtChoiceOverride.Vanilla, false);
                        }
                    }
                }
            }
            else
            {
                // LeftStickHold or RightStickHold mode
                _toggleActive = false;
                _toggleSawCharging = false;

                if (!_chargeBtnPressed)
                {
                    if (btnDown)
                    {
                        _chargeBtnPressed = true;
                        _chargeBtnChargingActive = true;
                    }
                }
                else if (!btnDown)
                {
                    _chargeBtnPressed = false;
                    bool wasCharging = _chargeBtnChargingActive;
                    _chargeBtnChargingActive = false;

                    if (wasCharging && !realAttackDown && IsNailChargeReady(hc))
                    {
                        int aimFacing = 0;
                        NailArtChoiceOverride choice = NailArtChoiceOverride.Vanilla;
                        if (rs.x <= -0.35f) { aimFacing = -1; choice = NailArtChoiceOverride.ForceGreatSlash; }
                        else if (rs.x >= 0.35f) { aimFacing = 1; choice = NailArtChoiceOverride.ForceGreatSlash; }
                        TriggerNailArtRelease(hc, aimFacing, choice, false);
                    }
                }
            }

            if ((_chargeBtnChargingActive || _toggleActive || _chargeReleasePending) && !realAttackDown)
            {
                if (FieldAttackQueuing != null)
                    FieldAttackQueuing.SetValue(hc, false);
                _fakeAttackAction = actions.attack;
                _fakeAttackPressed = true;
            }
        }

        private static bool HandleNailArtStickFlick(HeroController hc, Vector2 rs, float mag, float fireThresh, float resetThresh)
        {
            NailArtTriggerMode mode = SmashCStickPlugin.CfgNailArtTrigger.Value;
            if (mode == NailArtTriggerMode.Disabled)
                return false;

            if (_chargeReleasePending)
            {
                _bufferedDir = CStickDirection.None;
                if (mag < resetThresh)
                    _hasLatch = false;
                else
                {
                    _hasLatch = true;
                    _latchedAngleDeg = Mathf.Atan2(rs.y, rs.x) * Mathf.Rad2Deg;
                }
                return true;
            }

            bool isStickDriven = _toggleActive
                || (_chargeBtnChargingActive && (mode == NailArtTriggerMode.LeftStickHold || mode == NailArtTriggerMode.RightStickHold));
            bool isNativeCharging = hc != null && hc.cState != null && hc.cState.nailCharging;
            bool isActivelyCharging = isStickDriven || isNativeCharging;

            if (!isActivelyCharging || !IsInActivePlaySession(hc) || !HasAnyNailArtUnlocked(hc))
                return false;

            bool chargeReady = IsNailChargeReady(hc);

            if (mag < resetThresh)
            {
                _hasLatch = false;
                _bufferedDir = CStickDirection.None;
                return true;
            }

            if (mag >= fireThresh)
            {
                float angleDeg = Mathf.Atan2(rs.y, rs.x) * Mathf.Rad2Deg;
                bool rotatedEnough = !_hasLatch || Mathf.Abs(Mathf.DeltaAngle(_latchedAngleDeg, angleDeg)) >= 60f;
                if (rotatedEnough)
                {
                    CStickDirection dir = ClassifyCardinal(rs);
                    bool lockBtn = _chargeBtnPressed && isStickDriven;

                    if (chargeReady)
                    {
                        // 1. Left / Right when fully charged -> Great Slash (or Dash Slash while dashing!) with zero-momentum facing!
                        if (dir == CStickDirection.Left || dir == CStickDirection.Right)
                        {
                            _hasLatch = true;
                            _latchedAngleDeg = angleDeg;
                            _bufferedDir = CStickDirection.None;
                            int facing = dir == CStickDirection.Left ? -1 : 1;
                            TriggerNailArtRelease(hc, facing, NailArtChoiceOverride.ForceGreatSlash, lockBtn);
                            return true;
                        }

                        // 2. Up / Down when fully charged:
                        //    - If Cyclone Slash is unlocked & RightStickUpDownCyclone is enabled (and not dashing) -> Cyclone Slash!
                        //    - Otherwise (not unlocked yet or disabled) -> cancel L3/R3 charge & fire emergency Up-Air / Down-Air!
                        bool canCyclone = SmashCStickPlugin.CfgRightStickUpDownCyclone.Value
                            && hc.playerData != null
                            && hc.playerData.hasCyclone
                            && (hc.cState == null || !hc.cState.dashing);
                        if ((dir == CStickDirection.Up || dir == CStickDirection.Down) && canCyclone)
                        {
                            _hasLatch = true;
                            _latchedAngleDeg = angleDeg;
                            _bufferedDir = CStickDirection.None;
                            TriggerNailArtRelease(hc, 0, NailArtChoiceOverride.ForceCyclone, lockBtn);
                            return true;
                        }
                    }

                    // 3. Stick-driven charge + NOT ready yet (any direction), OR full charge + Up/Down without Cyclone:
                    //    Cancel stick charge immediately and fall through to execute normal C-Stick aerial/slash on Frame 0!
                    if (isStickDriven && IsDirectionAttackAllowed(hc, dir))
                    {
                        CancelStickChargeForEmergencyAttack(hc);
                        return false;
                    }
                }
            }

            _bufferedDir = CStickDirection.None;
            return true;
        }

        private static bool IsDirectionAttackAllowed(HeroController hc, CStickDirection dir)
        {
            if (hc == null || hc.cState == null) return false;

            if (!hc.cState.onGround)
                return dir != CStickDirection.None;

            switch (dir)
            {
                case CStickDirection.Up:
                    return SmashCStickPlugin.CfgGroundUpSlash.Value;
                case CStickDirection.Left:
                case CStickDirection.Right:
                    return SmashCStickPlugin.CfgGroundSideSlash.Value;
                case CStickDirection.Down:
                    return SmashCStickPlugin.CfgGroundDownBehavior.Value == GroundDownMode.NormalSlash;
                default:
                    return false;
            }
        }

        private static bool IsGameplayActive(HeroController hc)
        {
            if (!IsInActivePlaySession(hc))
                return false;

            return hc.acceptingInput && !hc.controlReqlinquished;
        }

        private static bool CanExecuteCStickAttack(HeroController hc)
        {
            if (MethodCanAttack == null || MethodDoAttack == null || hc == null || hc.cState == null)
                return false;

            // Trust vanilla HeroController.CanAttack() as the single source of truth — do NOT check
            // PlayMaker-only flags (focusing / casting / superDashing) which can linger after boss interrupts!
            if (hc.cState.nailCharging)
                return false;

            return (bool)MethodCanAttack.Invoke(hc, null);
        }

        private static void ExecuteDirectionalAttack(HeroController hc, CStickDirection dir)
        {
            float savedVertical = hc.vertical_input;
            _executingDirectCStick = true;
            try
            {
                switch (dir)
                {
                    case CStickDirection.Up:
                        hc.vertical_input = 1f;
                        break;

                    case CStickDirection.Down:
                        hc.vertical_input = -1f;
                        break;

                    case CStickDirection.Left:
                        hc.vertical_input = 0f;
                        if (!hc.cState.wallSliding)
                            hc.FaceLeft();
                        break;

                    case CStickDirection.Right:
                        hc.vertical_input = 0f;
                        if (!hc.cState.wallSliding)
                            hc.FaceRight();
                        break;
                }

                MethodDoAttack.Invoke(hc, null);
            }
            finally
            {
                _executingDirectCStick = false;
                hc.vertical_input = savedVertical;
            }
        }

        private static CStickDirection ClassifyCardinal(Vector2 v)
        {
            if (Mathf.Abs(v.x) >= Mathf.Abs(v.y))
                return v.x >= 0f ? CStickDirection.Right : CStickDirection.Left;
            return v.y >= 0f ? CStickDirection.Up : CStickDirection.Down;
        }

        private static void ResetState()
        {
            _hasLatch = false;
            _latchedAngleDeg = 0f;
            _bufferedDir = CStickDirection.None;
            _bufferExpireTime = 0f;
            _executingDirectCStick = false;
            ClearNailArtChargeState(true);
        }
    }
}
