using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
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

    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("hollow_knight.exe")]
    public sealed class SmashCStickPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.smashcstick.hollowknight";
        public const string PluginName = "Smash C-Stick (Right Stick Aerials)";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<float> CfgActivationThreshold;
        internal static ConfigEntry<float> CfgResetThreshold;
        internal static ConfigEntry<float> CfgInputBufferSeconds;
        internal static ConfigEntry<bool> CfgAllowHoldRepeat;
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
                    "Right stick must return below this magnitude before re-triggering the same direction (hysteresis).",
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
                "If false (recommended, true Smash C-Stick feel), each flick fires one attack until stick returns to center or changes direction. If true, holding the stick repeats attacks.");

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
            HeroControllerCStickPatch.PatchPlayMakerLookActions(_harmony);

            Log.LogInfo(string.Format("{0} v{1} loaded! Zero-momentum aerials + grounded Up-Tilt & Down-Look ready.", PluginName, PluginVersion));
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

    [HarmonyPatch(typeof(HeroController))]
    internal static class HeroControllerCStickPatch
    {
        private sealed class DummyActionSet : InControl.PlayerActionSet { }

        private static readonly DummyActionSet DummySet = new DummyActionSet();
        private static readonly InControl.PlayerAction DummyInactiveAction = new InControl.PlayerAction("SmashCStick_Dummy", DummySet);

        private static readonly FieldInfo FieldIsGameplayScene = AccessTools.Field(typeof(HeroController), "isGameplayScene");
        private static readonly FieldInfo FieldGameManager = AccessTools.Field(typeof(HeroController), "gm");
        private static readonly FieldInfo FieldInputHandler = AccessTools.Field(typeof(HeroController), "inputHandler");

        private static readonly MethodInfo MethodCanAttack = AccessTools.Method(typeof(HeroController), "CanAttack");
        private static readonly MethodInfo MethodDoAttack = AccessTools.Method(typeof(HeroController), "DoAttack");

        private static CStickDirection _latchedDir = CStickDirection.None;
        private static CStickDirection _bufferedDir = CStickDirection.None;
        private static float _bufferExpireTime;
        private static int _lastHeroInstanceId;

        internal static void PatchPlayMakerLookActions(Harmony harmony)
        {
            var tUp = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForRsUp");
            var mUp = tUp != null ? AccessTools.Method(tUp, "OnUpdate") : null;
            if (mUp != null)
                harmony.Patch(mUp, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "BlockPlayMakerRsUpPrefix"));

            var tDown = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.ListenForRsDown");
            var mDown = tDown != null ? AccessTools.Method(tDown, "OnUpdate") : null;
            if (mDown != null)
                harmony.Patch(mDown, prefix: new HarmonyMethod(typeof(HeroControllerCStickPatch), "BlockPlayMakerRsDownPrefix"));
        }

        private static bool ShouldAllowGroundRsDownLook(HeroController hc)
        {
            return hc != null
                && hc.cState != null
                && hc.cState.onGround
                && SmashCStickPlugin.CfgGroundDownBehavior.Value == GroundDownMode.LookDown;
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
                // Allow vanilla right-stick look-down on the ground when configured to LookDown!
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

            var ih = FieldInputHandler != null ? (InputHandler)FieldInputHandler.GetValue(__instance) : null;
            if (ih == null || ih.inputActions == null || ih.inputActions.rightStick == null)
                return;

            var actions = ih.inputActions;
            __state.Actions = actions;
            __state.CachedRightStick = actions.rightStick.Vector;

            if (!IsGameplayActive(__instance))
                return;

            // Block rs_up during HeroController.Update so Ground Up-Tilt & Up-Air never trigger camera look-up
            if (SmashCStickPlugin.CfgBlockRightStickLookUp.Value)
            {
                __state.SavedRsUp = actions.rs_up;
                actions.rs_up = DummyInactiveAction;
                __state.SwappedUp = true;
            }

            // Keep rs_down LIVE when standing on the ground with GroundDownBehavior == LookDown;
            // block rs_down when airborne (Pogo) or when LookDown is disabled.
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

            if (!IsGameplayActive(__instance))
            {
                _bufferedDir = CStickDirection.None;
                return;
            }

            if (__state.Actions == null)
                return;

            Vector2 rs = __state.CachedRightStick;
            float mag = rs.magnitude;
            float fireThresh = SmashCStickPlugin.CfgActivationThreshold.Value;
            float resetThresh = Mathf.Min(SmashCStickPlugin.CfgResetThreshold.Value, fireThresh - 0.05f);

            if (mag < resetThresh)
            {
                _latchedDir = CStickDirection.None;
            }
            else if (mag >= fireThresh)
            {
                CStickDirection dir = ClassifyCardinal(rs);
                bool shouldTrigger = SmashCStickPlugin.CfgAllowHoldRepeat.Value || dir != _latchedDir;
                if (shouldTrigger)
                {
                    _latchedDir = dir;
                    // Only queue an attack if this direction is enabled for current grounded/airborne state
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

            // Re-check grounded rule in case player landed during buffer window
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

        private static bool IsDirectionAttackAllowed(HeroController hc, CStickDirection dir)
        {
            if (hc == null || hc.cState == null) return false;

            // In mid-air: ALL 4 directions always trigger Smash 4-way aerials!
            if (!hc.cState.onGround)
                return dir != CStickDirection.None;

            // On the ground: follow granular ground settings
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
            if (!hc.acceptingInput || hc.controlReqlinquished || hc.cState == null)
                return false;

            if (FieldIsGameplayScene != null && !(bool)FieldIsGameplayScene.GetValue(hc))
                return false;

            var gm = FieldGameManager != null ? (GameManager)FieldGameManager.GetValue(hc) : null;
            if (gm != null && gm.isPaused)
                return false;

            if (hc.cState.isPaused || hc.cState.dead || hc.cState.transitioning)
                return false;

            return true;
        }

        private static bool CanExecuteCStickAttack(HeroController hc)
        {
            if (MethodCanAttack == null || MethodDoAttack == null)
                return false;

            // Never interrupt active Nail Art charge, Focus heal, Spell cast, or Crystal Heart super dash
            if (hc.cState.nailCharging || hc.cState.focusing || hc.cState.casting || hc.cState.superDashing)
                return false;

            return (bool)MethodCanAttack.Invoke(hc, null);
        }

        private static void ExecuteDirectionalAttack(HeroController hc, CStickDirection dir)
        {
            float savedVertical = hc.vertical_input;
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
                        // Flip ONLY facing & sprite scale — rb2d.linearVelocity is completely untouched!
                        if (!hc.cState.wallSliding)
                            hc.FaceLeft();
                        break;

                    case CStickDirection.Right:
                        hc.vertical_input = 0f;
                        // Flip ONLY facing & sprite scale — rb2d.linearVelocity is completely untouched!
                        if (!hc.cState.wallSliding)
                            hc.FaceRight();
                        break;
                }

                // Invoke vanilla DoAttack() so Quick Slash, Mark of Pride, Longnail, Grubberfly's Elegy,
                // Fury of the Fallen, Wall Slash, nail recoil, audio & FX all work 100% natively!
                MethodDoAttack.Invoke(hc, null);
            }
            finally
            {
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
            _latchedDir = CStickDirection.None;
            _bufferedDir = CStickDirection.None;
            _bufferExpireTime = 0f;
        }
    }
}
