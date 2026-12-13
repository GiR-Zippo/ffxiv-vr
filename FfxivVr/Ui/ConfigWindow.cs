using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using FfxivVr.network.TunnelSync;
using FfxivVr.vr.VMC;
using FfxivVr.vr.VR;
using FfxivVR;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace FfxivVr.Ui;

public class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly VRLifecycle vrLifecycle;
    private readonly VRStartStop vrStartStop;
    private readonly GameConfigManager gameConfigManager;
    private readonly PoseSync poseSync;
    private readonly VmcBodyReceiver _vmcrecv;
    private string _selectedTab = "General";
    private readonly Dictionary<string, Action> _tabDrawers;

    public ConfigWindow(
        Configuration configuration,
        VRLifecycle vrLifecycle,
        VRStartStop vrStartStop,
        GameConfigManager gameConfigManager,
        PoseSync poseSync,
        VmcBodyReceiver vmcrecv
        ) : base("FFXIV VR Settings")
    {
        //Flags = ImGuiWindowFlags.NoCollapse;

        Size = new Vector2(600, 450);

        this.config = configuration;
        this.vrLifecycle = vrLifecycle;
        this.vrStartStop = vrStartStop;
        this.gameConfigManager = gameConfigManager;
        this.poseSync = poseSync;
        this._vmcrecv = vmcrecv;

        _tabDrawers = new Dictionary<string, Action>
        {
            ["◆ General"] = GeneralTab,
            ["◉ View"] = ViewTab,
            ["▤ UI"] = UITab,
            ["★ Controls"] = RenderControlsTab,
            ["▲ First Person"] = FirstPersonTab,
            ["❖ Third Person"] = ThirdPersonTab,
            ["■ Game Config"] = RenderGameConfig,
            ["◎ VMC Settings"] = VMCTab,
            ["⇄ VMC Sync"] = NetworkTab,
            ["⇄ Tunnel Sync"] = TunnelSyncTab,
            ["▲ Advanced"] = AdvancedTab
        };
    }

    public override void Draw()
    {
        // Linkes Side-Tab-Panel
        if (ImGui.BeginChild("##SideTabs", new Vector2(165f, 0f), true))
        {
            foreach (var name in _tabDrawers.Keys)
            {
                if (ImGui.Selectable(name, _selectedTab == name, ImGuiSelectableFlags.None, new Vector2(0f, 26f)))
                    _selectedTab = name;
            }
        }
        ImGui.EndChild();

        ImGui.SameLine();

        // Rechter Inhaltsbereich
        if (ImGui.BeginChild("##TabContent", new Vector2(0f, 0f), true))
        {
            if (_tabDrawers.TryGetValue(_selectedTab, out var draw))
            {
                ImGui.TextUnformatted(_selectedTab);
                ImGui.Separator();
                ImGui.Spacing();

                draw();
            }
        }
        ImGui.EndChild();
    }

    private void GeneralTab()
    {
        if (ImGui.Button(vrLifecycle.IsEnabled() ? "Stop VR" : "Start VR"))
        {
            vrStartStop.ToggleVR();
        }
        Checkbox("Start VR at game launch if headset is available", ref config.StartVRAtBoot);
        Checkbox("Keep mouse in game window", ref config.CaptureMouse, "Confines the mouse to the game window while a mouse button is held (camera drag).");
        Checkbox("Always keep mouse in game window", ref config.CaptureMouseAlways, "Confines the mouse at all times. Blocks ImGui windows outside the game window.");
        Checkbox("Keep game window always on top", ref config.WindowAlwaysOnTop);
        Checkbox("Remove game window borders", ref config.WindowBorderless, "Removes the game window's borders and prevents resizing while VR is running (Requires VR restart).");
        Checkbox("Use new renderer (beta)", ref config.UseSinglePassRender, "Faster, with better sync between the two eyes, but still in beta so there are some graphical glitches (Requires VR restart).");
    }

    private void ViewTab()
    {
        Checkbox("Recenter Camera on View Change", ref config.RecenterOnViewChange, "Recenters the camera when switching between first and third person.");
        Checkbox("Disable cutscene black bars", ref config.DisableCutsceneLetterbox);
        ComboDropdown("Switch View Mode when Entering Combat", ["Disabled", "First Person", "Third Person"], ref config.AutoCombatViewMode);
        Slider("Render-Skalierung (VR neu starten)", ref config.RenderScale, 1.0f, 0.5f, 2f);
        Slider("World Scale", ref config.WorldScale);
        Slider("Gamma", ref config.Gamma, defaultValue: 2.2f);
    }

    private void UITab()
    {
        Slider("UI Distance", ref config.UIDistance);
        Slider("UI Size", ref config.UISize);
        Slider("UI Curvature", ref config.UICurvature, defaultValue: 0, min: 0, max: 2f);
        Checkbox("Keep UI In Front", ref config.KeepUIInFront);
        Checkbox("Scale the game window to fit on screen", ref config.FitWindowOnScreen);
        ComboDropdown("Switch HUD layout when starting VR", ["Disabled", "Hud Layout 1", "Hud Layout 2", "Hud Layout 3", "Hud Layout 4"], ref config.VRHudLayout);
        ComboDropdown("Switch HUD layout when stopping VR", ["Disabled", "Hud Layout 1", "Hud Layout 2", "Hud Layout 3", "Hud Layout 4"], ref config.DefaultHudLayout);
        Slider("Cutscene Dialogue Box Height", ref config.TalkHeightOffset, defaultValue: 0.25f, min: 0, max: 0.8f, help: "How far to raise the dialogue box during cutscenes.");
        SliderInt("UI Snap Angle", ref config.UITransitionAngle, min: 0, max: 180, "How far away you need to turn before the UI snaps in front of you. Set to 180 to disable.");
    }

    private void RenderControlsTab()
    {
        using (ImRaii.TabBar("controls-tab"))
        {
            using (var tab = ImRaii.TabItem("Layer 1"))
            {
                if (tab)
                {
                    RenderLayerEditor(0);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 2"))
            {
                if (tab)
                {
                    RenderLayerEditor(1);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 3"))
            {
                if (tab)
                {
                    RenderLayerEditor(2);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 4"))
            {
                if (tab)
                {
                    RenderLayerEditor(3);
                }
            }
            using (var tab = ImRaii.TabItem("Other"))
            {
                if (tab)
                {
                    Checkbox("Enable Head Mouse Control", ref config.HeadMouseControl, "Use your head to control the mouse cursor.");
                    Slider("Left Stick Deadzone", ref config.LeftStickDeadzone, defaultValue: 0, min: 0, max: 1);
                    Slider("Right Stick Deadzone", ref config.RightStickDeadzone, defaultValue: 0, min: 0, max: 1);
                    Checkbox("Disable VR controllers while hand tracking", ref config.DisableControllersWhenTracking, "Disables controllers while hand tracking is active, prevents hand tracking gestures from triggering buttons.");
                }
            }
        }
    }

    private void VMCTab()
    {
        Checkbox("VMC-Körper", ref config.VmcBody, "Füllt fehlende Bones per VMC.");
        if (ImGui.Button("Start VMC Receive"))
        {
            _vmcrecv.Start();
        }
        /*if (ImGui.Button("Stop VMC Receive"))
        {
            _vmcrecv.Dispose();
        }*/
        /*Checkbox("Enable head rotation", ref config.EnableVmcHead, "Master switch for head rotation, visible head and VMC style first person.");
        Checkbox("Head follows HMD", ref config.HeadFollowsHmd, "Rotates the head bone with the headset, in every first person style.");
        Checkbox("Show head", ref config.ShowHeadInFirstPerson, "Keeps the head visible in first person, in every first person style.");
        ImGui.SliderFloat("VMC body yaw limit", ref config.VmcBodyYawLimit, 0f, 180f);*/
        Checkbox("Calibrate neck", ref config.CalibrateNeck, "Look straight ahead, character idle and facing the same way, then tick once.");

        /*ImGui.NewLine();
        Checkbox("Body lean", ref config.BodyLean, "Bends the upper body when you lean forward.");
        ImGui.SliderFloat("Lean torso length", ref config.LeanTorsoLength, 0.2f, 1f);
        ImGui.SliderFloat("Lean amount", ref config.LeanAmount, -2f, 2f);

        ImGui.NewLine();
        var style = config.FirstPersonStyleMode;
        if (ImGui.Combo("First person style", ref style, ["Default (head hidden)", "VMC style (head visible)"], 2)) config.FirstPersonStyleMode = style;
        ImGui.SliderFloat("VMC forward", ref config.VmcForwardOffset, -0.3f, 0.5f);
        ImGui.SliderFloat("VMC up", ref config.VmcUpOffset, -0.3f, 0.5f);
        ImGui.SliderFloat("VMC side", ref config.VmcSideOffset, -0.3f, 0.3f);
        ImGui.NewLine();
        Checkbox("Limit head camera", ref config.LimitHeadCamera, "Stops the camera from moving back into the head when you lean back.");
        ImGui.SliderFloat("Head back limit", ref config.HeadBackLimit, -1.0f, 1.0f);*/
    }

    private void ThirdPersonTab()
    {
        Checkbox("Fixed camera height", ref config.MatchFloorPosition);
        Slider("Height offset", ref config.FloorHeightOffset, defaultValue: 0, min: -3, max: 3);
        Slider("Side offset", ref config.ThirdPersonCameraSideOffset, defaultValue: 0, min: -3, max: 3);
        Slider("Forward offset", ref config.ThirdPersonCameraForwardOffset, defaultValue: 0, min: -3, max: 3);
        Checkbox("Keep the camera level", ref config.KeepCameraHorizontal);
        Checkbox("Keep the cutscene camera level", ref config.KeepCutsceneCameraHorizontal, "Disable to ensure camera looks at the original cutscene direction.");
        Checkbox("Prevent camera from changing flying height", ref config.DisableCameraDirectionFlyingThirdPerson);
    }

    private void FirstPersonTab()
    {
        Checkbox("Disable Auto Face Target", ref config.DisableAutoFaceTargetInFirstPerson);
        Checkbox("Use Standard Movement", ref config.EnableStandardMovementInFirstPerson);
        Slider("Height offset", ref config.FirstPersonHeightOffset, defaultValue: 0, min: -1, max: 1);
        Checkbox("Head Relative Movement", ref config.EnableHeadRelativeMovement, "Movement is relative to your head facing direction.");
        Checkbox("Camera follows Head", ref config.FollowCharacter, "Centers the camera on your characters head.");
        Checkbox("Camera is locked to Head", ref config.LockToHead, "Locks the camera to your characters head.");
        Checkbox("Hide Body", ref config.HideBodyInFirstPerson, "Hides your character's body.");
        Checkbox("Prevent camera from changing flying height", ref config.DisableCameraDirectionFlying);
        Checkbox("Disable motion tracking in combat", ref config.DisableMotionTrackingInCombat, "Disables all motion tracking when in combat.");
        Checkbox("Motion tracking in third person", ref config.MotionTrackingInThirdPerson, "Arms follow the controllers in third person.");
        Checkbox("Enable hand tracking", ref config.HandTracking, "Uses your headsets hand tracking to control your characters hands and fingers, not all headsets are supported.");
        Checkbox("Enable controller tracking", ref config.ControllerTracking, "Uses the VR controllers to control your characters hands.");
        Checkbox("Enable body tracking", ref config.BodyTracking, "Use upper body tracking data to control your character's upper body, not all headsets are supported.");
    }

    private void NetworkTab()
    {
        Checkbox("Bone sync", ref config.BoneSyncEnabled, "Sends your final skeleton pose to a bone sync server (TCP).");
        ImGui.InputText("Bone sync host", ref config.BoneSyncHost, 64);
        ImGui.InputInt("Bone sync port", ref config.BoneSyncPort);
        ImGui.SliderFloat("Bone sync rate (Hz)", ref config.BoneSyncRate, 5f, 60f);

        Checkbox("Bone sync receive", ref config.BoneSyncReceive, "Applies received poses to other players nearby.");
        ImGui.SliderFloat("Bone sync max distance", ref config.BoneSyncMaxDistance, 5f, 100f);
        ImGui.SliderFloat("Bone sync blend", ref config.BoneSyncBlend, 0f, 1f);
    }


    private void TunnelSyncTab()
    {
        ImGui.TextWrapped("Lets other players with this plugin see your VR head, hand and finger movements, and lets you see theirs. Nothing is sent unless one of the boxes below is ticked.");
        Checkbox("Sync LoopbacK", ref config.SyncLoopback, "Test Loopback.");
        Checkbox("Share my VR pose", ref config.SyncSharePose, "While VR is running, in first or third person, sends your head, arm and finger rotations to the sync server, tagged with a hashed character id and a hashed zone id.");
        Checkbox("Share body lean", ref config.SyncBodyLean, "Bends your shared spine and shoulders to follow where your head is and how far you reach, so others see you lean, bow and reach instead of only turning your head. Your own view and body are unchanged.");
        Checkbox("Show other players' VR poses", ref config.SyncShowOthers, "Works without VR. Applies poses shared by nearby players to their characters.");
        ImGui.Text("Server");
        var server = config.SyncServer;
        if (ImGui.InputText("##sync-server", ref server, 256))
        {
            config.SyncServer = server;
            config.Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Reset##sync-server"))
        {
            config.SyncServer = Configuration.DefaultSyncServer;
            config.Save();
        }
        var status = poseSync.Status switch
        {
            PoseSyncStatus.Disconnected => "Off",
            PoseSyncStatus.Connecting => "Connecting...",
            PoseSyncStatus.Connected => "Connected",
            PoseSyncStatus.Unreachable => "Server unreachable",
            PoseSyncStatus.InvalidAddress => "Invalid server address",
            _ => "",
        };
        ImGui.Text($"Status: {status}");
        ImGui.Text($"VR poses shown nearby: {poseSync.ActivePlayers}");
        if (poseSync.Status == PoseSyncStatus.Connected)
        {
            ImGui.Text(poseSync.PluginUsersInZone is int users
                ? $"Other plugin users in this zone: {users}"
                : "Other plugin users in this zone: unknown (the sync server needs an update)");
        }
    }



    private void RenderGameConfig()
    {
        ImGui.Text("Change game settings when VR is started");
        gameConfigManager.GetOptions().ForEach(RenderConfigOption);
    }

    private void RenderConfigOption(GameOption option)
    {
        ImGui.Text(option.Label ?? option.GetID());
        if (option.IsBoolean())
        {
            int selected = ((int?)config.GetVRGameSetting(option.GetID()) ?? -1) + 1;
            if (ImGui.Combo($"##{option}-select", ref selected, ["Don't Change", "Off", "On"], 3))
            {
                if (selected == 0)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)(selected - 1));
                }
            }
        }
        else if (option.Options is List<string> options)
        {
            int selected = ((int?)config.GetVRGameSetting(option.GetID()) ?? -1) + 1;
            var allOptions = new List<string>() { "Don't Change" };
            allOptions.AddRange(options);
            if (ImGui.Combo($"##{option}-select", ref selected, allOptions.ToArray(), options.Count() + 1))
            {
                if (selected == 0)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)(selected - 1));
                }
            }
        }
        else
        {
            uint? configValue = config.GetVRGameSetting(option.GetID());
            bool disabled = configValue == null;
            int value = (int)(configValue ?? option.Properties.Default);
            if (ImGui.Checkbox($"Don't Change##{option}-box", ref disabled))
            {
                if (disabled)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), option.Properties.Default);
                }
            }
            using (ImRaii.Disabled(disabled))
            {
                if (ImGui.SliderInt($"##{option}-select", ref value, (int)option.Properties.Minimum, (int)option.Properties.Maximum))
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)value);
                }
            }
        }
    }

    private void RenderLayerEditor(int layer)
    {
        VRActionDropdown($"A Button", ref config.Controls[layer].AButton, layer);
        VRActionDropdown($"B Button", ref config.Controls[layer].BButton, layer);
        VRActionDropdown($"X Button", ref config.Controls[layer].XButton, layer);
        VRActionDropdown($"Y Button", ref config.Controls[layer].YButton, layer);
        VRActionDropdown($"Left Grip", ref config.Controls[layer].LeftGrip, layer);
        VRActionDropdown($"Left Trigger", ref config.Controls[layer].LeftTrigger, layer);
        VRActionDropdown($"Left Stick", ref config.Controls[layer].LeftStick, layer);
        VRActionDropdown($"Right Grip", ref config.Controls[layer].RightGrip, layer);
        VRActionDropdown($"Right Trigger", ref config.Controls[layer].RightTrigger, layer);
        VRActionDropdown($"Right Stick", ref config.Controls[layer].RightStick, layer);
        VRActionDropdown($"Start", ref config.Controls[layer].Start, layer);
        VRActionDropdown($"Select", ref config.Controls[layer].Select, layer);
        ImGui.Separator();
        ImGui.TextDisabled("Steam Frame");
        VRActionDropdown($"Left Bumper", ref config.Controls[layer].LeftBumper, layer);
        VRActionDropdown($"Right Bumper", ref config.Controls[layer].RightBumper, layer);
        VRActionDropdown($"D-Pad Up", ref config.Controls[layer].DPadUp, layer);
        VRActionDropdown($"D-Pad Down", ref config.Controls[layer].DPadDown, layer);
        VRActionDropdown($"D-Pad Left", ref config.Controls[layer].DPadLeft, layer);
        VRActionDropdown($"D-Pad Right", ref config.Controls[layer].DPadRight, layer);
    }

    private void VRActionDropdown(string label, ref VRAction button, int layer)
    {
        ImGui.Text(label);
        ImGui.SameLine();
        var values = Enum.GetValues<VRAction>().Select(a => a.ToString()).ToArray();
        int selected = (int)button;
        if (ImGui.Combo($"##{label}-{layer}", ref selected, values, values.Length))
        {
            button = (VRAction)selected;
            config.Save();
        }
    }

    private void ComboDropdown(string label, string[] options, ref int? value)
    {
        var index = 0;
        if (value is int v)
        {
            index = v + 1;
        }
        ImGui.Text(label);
        if (ImGui.Combo(EmptyLabel(label), ref index, options, options.Length))
        {
            if (index == 0)
            {
                value = null;
            }
            else
            {
                value = index - 1;
            }
            config.Save();
        }
    }

    private void Checkbox(string label, ref bool value, string? help = null)
    {
        var tempValue = value;
        if (ImGui.Checkbox(label, ref tempValue))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
    }

    private void Tooltip(string? help = null)
    {
        if (help is string helpMessage)
        {
            if (ImGui.IsItemHovered())
            {
                using (ImRaii.Tooltip())
                {
                    ImGui.Text(helpMessage);
                }
            }
        }
    }
    private void Slider(string label, ref float value, float defaultValue = 1.0f, float min = 0.1f, float max = 10, string? help = null)
    {
        var tempValue = value;
        ImGui.Text(label);
        if (ImGui.SliderFloat(EmptyLabel(label), ref tempValue, min, max))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
        ImGui.SameLine();
        if (ImGui.SmallButton($"Reset##{label}"))
        {
            value = defaultValue;
            config.Save();
        }
    }
    private void SliderInt(string label, ref int value, int min = 0, int max = 10, string? help = null)
    {
        var tempValue = value;
        ImGui.Text(label);
        if (ImGui.SliderInt(EmptyLabel(label), ref tempValue, min, max))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
    }

    private void AdvancedTab()
    {
        if (ImGui.SliderFloat("Schärfe", ref config.Sharpness, 0f, 1f))
            config.Save();
        Checkbox("Disable shader mod check", ref config.DisableShaderModCheck, "Disable the check for ReShade/GShade dlls (Requires Game Restart).");
        Checkbox("Disable VR controllers", ref config.DisableVRControllers, "Completely disables VR controller input. Can workaround controller-related errors.");
        Checkbox("Use alternative frame prediction", ref config.AltFramePrediction, "Enable on linux to workaround errors with ConvertWin32PerformanceCounterToTime.");
        Checkbox("Enable debug", ref config.EnableDebug, "Enables additional logging for the new renderer.");
    }

    private string EmptyLabel(string label)
    {
        return $"##{label}";
    }
}