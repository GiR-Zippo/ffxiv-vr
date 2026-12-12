using Dalamud.Configuration;
using FfxivVr.config;
using FfxivVr.config.PresetContainer;
using FfxivVr.vr.VR;
using System;
using System.Collections.Generic;

namespace FfxivVR;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public float WorldScale = 1.0f;
    public float UIDistance = 1.0f;
    public float Gamma = 2.2f;
    public bool FollowCharacter = false;
    public bool LockToHead = true;
    public bool RecenterOnViewChange = true;
    public bool DisableAutoFaceTargetInFirstPerson = false;
    public bool EnableStandardMovementInFirstPerson = true;
    public bool StartVRAtBoot = false;
    public bool FitWindowOnScreen = true;
    public bool CaptureMouse = true;
    public bool CaptureMouseAlways = false;
    public bool MotionTrackingInThirdPerson = false;
    public bool HandTracking = false;
    public bool BodyTracking = false;
    public bool ControllerTracking = false;

    public bool DisableControllersWhenTracking = true;

    public bool EnableHeadRelativeMovement = false;
    public bool DisableMotionTrackingInCombat = false;

    public bool HideBodyInFirstPerson = false;
    public float FirstPersonHeightOffset = 0;

    public bool MatchFloorPosition = false;
    public float FloorHeightOffset = 0;
    public float ThirdPersonCameraSideOffset = 0;
    public float ThirdPersonCameraForwardOffset = 0;
    public bool DisableCameraDirectionFlying = false;
    public bool DisableCameraDirectionFlyingThirdPerson = false;

    public enum AutoCombatView
    {
        FirstPerson = 0,
        ThirdPerson = 1,
    }
    public int? AutoCombatViewMode = null;

    public bool KeepUIInFront = true;

    public float UISize = 1.0f;
    public float UICurvature = 0.0f;

    public int? VRHudLayout = null;
    public int? DefaultHudLayout = null;
    public float TalkHeightOffset = 0.25f;

    public bool DisableCutsceneLetterbox = true;

    public bool KeepCameraHorizontal = true;
    public bool KeepCutsceneCameraHorizontal = true;
    public bool WindowAlwaysOnTop = false;
    public bool WindowBorderless = true;

    public int UITransitionAngle = 180;

    public ControlLayer[] Controls = [
        new ControlLayer(),
        new ControlLayer(),
        new ControlLayer(),
        new ControlLayer(),
    ];

    public float LeftStickDeadzone = 0;
    public float RightStickDeadzone = 0;
    public Dictionary<string, uint> VRGameSettings = new();

    public bool HeadMouseControl = false;
    public bool DisableShaderModCheck = false;
    public bool DisableVRControllers = false;
    public bool AltFramePrediction = false;
    public bool UseSinglePassRender = false;

    public bool EnableDebug = false;

    #region VMC Head
    /*public enum FirstPersonStyle
    {
        Default = 0,
        Vmc = 1,
    }

    [NonSerialized] public bool EnableVmcHead = false;
    [NonSerialized] public int FirstPersonStyleMode = (int)VMCPreset.FirstPersonStyle.Default;
    [NonSerialized] public bool HeadFollowsHmd = false;
    [NonSerialized] public bool ShowHeadInFirstPerson = false;
    [NonSerialized] public bool BodyLean = false;

    [NonSerialized] public bool LimitHeadCamera = true;
    [NonSerialized] public float HeadBackLimit = 0.1f;

    [NonSerialized] public float VmcSideOffset = 0f;
    [NonSerialized] public float VmcUpOffset = 0.1f;
    [NonSerialized] public float VmcForwardOffset = 0.12f;
    [NonSerialized] public float VmcBodyYawLimit = 60f;
    [NonSerialized] public float LeanTorsoLength = 0.45f;
    [NonSerialized] public float LeanAmount = 1f;*/

    public float[]? NeckFix = null;

    [NonSerialized] public bool CalibrateNeck = false;
    #endregion

    #region NetworkClient
    public bool BoneSyncEnabled = false;
    public string BoneSyncHost = "127.0.0.1";
    public int BoneSyncPort = 40000;
    public float BoneSyncRate = 30f;
    public float BoneSyncHeartbeat = 2f;
    public bool BoneSyncReceive = true;
    public float BoneSyncMaxDistance = 50f;
    public float BoneSyncBlend = 1f;
    #endregion

    #region TunnelSync
    public bool SyncSharePose = false;
    public bool SyncShowOthers = false;
    public bool SyncBodyLean = true;
    public string SyncServer = DefaultSyncServer;
    public const string DefaultSyncServer = "vr.tnnlb.dev:7850";

    public bool SyncLoopback = false;
    #endregion

    #region BonePresets
    public bool EnablePresets { get; set; } = false;
    public List<ApplyRule> LastRule = [];
    public Profile CurrentProfile = new();
    public List<Profile> Profiles = new();
    #endregion

    public uint? GetVRGameSetting(string id)
    {
        if (VRGameSettings.ContainsKey(id))
        {
            return VRGameSettings[id];
        }
        return null;
    }
    public void SetVRGameSetting(string id, uint? value)
    {
        if (value is uint v)
        {
            VRGameSettings[id] = v;
        }
        else
        {
            VRGameSettings.Remove(id);
        }
        Save();
    }

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }

    public class ControlLayer
    {
        public VRAction LeftGrip = VRAction.L1;
        public VRAction LeftTrigger = VRAction.L2;
        public VRAction LeftStick = VRAction.L3;
        public VRAction RightGrip = VRAction.R1;
        public VRAction RightTrigger = VRAction.R2;
        public VRAction RightStick = VRAction.R3;
        public VRAction AButton = VRAction.A;
        public VRAction BButton = VRAction.B;
        public VRAction XButton = VRAction.X;
        public VRAction YButton = VRAction.Y;
        public VRAction Start = VRAction.Start;
        public VRAction Select = VRAction.Select;
        // Steam Frame only
        public VRAction LeftBumper = VRAction.L1;
        public VRAction RightBumper = VRAction.R1;
        public VRAction DPadUp = VRAction.Up;
        public VRAction DPadDown = VRAction.Down;
        public VRAction DPadLeft = VRAction.Left;
        public VRAction DPadRight = VRAction.Right;

        internal VRAction GetAction(VRButton button)
        {
            switch (button)
            {
                case VRButton.A: return AButton;
                case VRButton.B: return BButton;
                case VRButton.X: return XButton;
                case VRButton.Y: return YButton;
                case VRButton.Start: return Start;
                case VRButton.Select: return Select;
                case VRButton.LeftTrigger: return LeftTrigger;
                case VRButton.RightTrigger: return RightTrigger;
                case VRButton.LeftGrip: return LeftGrip;
                case VRButton.RightGrip: return RightGrip;
                case VRButton.LeftStick: return LeftStick;
                case VRButton.RightStick: return RightStick;
                case VRButton.LeftBumper: return LeftBumper;
                case VRButton.RightBumper: return RightBumper;
                case VRButton.DPadUp: return DPadUp;
                case VRButton.DPadDown: return DPadDown;
                case VRButton.DPadLeft: return DPadLeft;
                case VRButton.DPadRight: return DPadRight;
                default: return VRAction.None;
            }
        }
    }
}