using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using ECommons.Automation.LegacyTaskManager;
using ECommons.DalamudServices;
using ECommons.EzEventManager;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FfxivVr.config;
using FfxivVr.game.PresetSystem;
using FfxivVr.game.PresetSystem.Enums;
using FfxivVr.Ui;
using System.Collections.Generic;
using System.Linq;

namespace FfxivVR;

public class PluginUI(
    ConfigWindow configWindow,
    MainWindow mainWindow,
    DebugWindow debugWindow,
    IDalamudPluginInterface pluginInterface,
    Debugging debugging,
    ExceptionHandler exceptionHandler,
    Configuration configuration,
    VRStartStop vrStartStop,
    Logger logger
)
{
    public TaskManager? TaskManager;
    public List<ApplyRule> LastRule = [];
    private HashSet<string> ActiveRules = new();

    private readonly WindowSystem WindowSystem = new("FFXIV VR");
    public void Initialize()
    {
        WindowSystem.AddWindow(configWindow);
        WindowSystem.AddWindow(mainWindow);
        WindowSystem.AddWindow(debugWindow);

        pluginInterface.UiBuilder.DisableCutsceneUiHide = true;

        pluginInterface.UiBuilder.Draw += DrawUI;
        pluginInterface.UiBuilder.OpenMainUi += ToggleMainUI;
        pluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUI;

        new EzFrameworkUpdate(OnUpdate);
        TaskManager = new()
        {
            TimeLimitMS = 2000,
            AbortOnTimeout = true,
            TimeoutSilently = false,
        };
    }

    private unsafe void OnUpdate()
    {

        var profile = configuration.CurrentProfile;
        if (!TaskManager.IsBusy && profile != null)
        {
            if (!Player.Available && Player.Object == null && !Svc.ClientState.IsLoggedIn)
                return;
            if (configuration.EnablePresets)
            {
                List<ApplyRule> newRule = [];
                List<ApplyRule> rulesMatchingConditions = [];

                foreach (var x in profile.GetRulesUnion(true))
                {
                    var conditionsMet =
                        x.Enabled
                        &&
                        ((x.States.Count == 0 || x.States.Any(s => s.Check())) && !x.Not.States.Any(s => s.Check()))
                        &&
                        ((x.PoseMode.Count == 0 || x.PoseMode.Any(s => s.Check())) && !x.Not.PoseMode.Any(s => s.Check()))
                        &&
                        ((x.SpecialTerritories.Count == 0 || x.SpecialTerritories.Any(s => s.Check())) && !x.Not.SpecialTerritories.Any(s => s.Check()))
                        &&
                        ((x.Biomes.Count == 0 || x.Biomes.Any(s => s.Check())) && !x.Not.Biomes.Any(s => s.Check()))
                        &&
                        ((x.Territories.Count == 0 || x.Territories.Contains(Svc.ClientState.TerritoryType)) && !x.Not.Territories.Contains(Svc.ClientState.TerritoryType))
                        &&
                        ((x.Houses.Count == 0 || x.Houses.Contains((long)HousingManager.Instance()->GetCurrentIndoorHouseId().Id)) && !x.Not.Houses.Contains((long)HousingManager.Instance()->GetCurrentIndoorHouseId().Id))
                        &&
                        ((x.Emotes.Count == 0 || x.Emotes.Contains(Utils.GetAdjustedEmote())) && !x.Not.Emotes.Any(e => e == Utils.GetAdjustedEmote()))
                        &&
                        ((x.Worlds.Count == 0 || x.Worlds.Contains(Player.Object.CurrentWorld.RowId)) && !x.Not.Worlds.Contains(Player.Object.CurrentWorld.RowId))
                        &&
                        ((x.Gearsets.Count == 0 || x.Gearsets.Contains(RaptureGearsetModule.Instance()->CurrentGearsetIndex)) && !x.Not.Gearsets.Contains(RaptureGearsetModule.Instance()->CurrentGearsetIndex))
                        &&
                        /*
                        ((x.Players.Count == 0 || x.Players.Any(rp => GuiPlayers.SimpleNearbyPlayers().Any(sp => rp == sp.Name && C.selectedPlayers.Any(sel => sel.Name == sp.Name && (sel.Distance >= sp.Distance || sel.Distance >= 150f)))))
                        && !x.Not.Players.Any(rp => GuiPlayers.SimpleNearbyPlayers().Any(sp => rp == sp.Name && C.selectedPlayers.Any(sel => sel.Name == sp.Name && (sel.Distance >= sp.Distance || sel.Distance >= 150f)))))
                        &&
                        */
                        ((x.Mounts.Count == 0 || x.Mounts.Contains(Utils.GetCurrentMountId()))
                        && !x.Not.Mounts.Contains(Utils.GetCurrentMountId()));
                    if (conditionsMet)
                    {
                        rulesMatchingConditions.Add(x);
                        var ruleId = x.GUID;
                        var isActive = ActiveRules.Contains(ruleId);
                        if (!isActive)
                        {
                            ActiveRules.Add(ruleId);
                            newRule.Add(x);
                        }
                        if (!x.Passthrough) break;
                    }
                }

                // Handle deactivation delays for rules that are no longer matching conditions
                var rulesToRemove = new List<string>();
                foreach (var activeRuleId in ActiveRules.ToList())
                {
                    var matchingRule = profile.GetRulesUnion(true).FirstOrDefault(r => r.GUID == activeRuleId);
                    if (matchingRule == null || !rulesMatchingConditions.Contains(matchingRule))
                        rulesToRemove.Add(activeRuleId);
                }

                foreach (var ruleId in rulesToRemove)
                {
                    ActiveRules.Remove(ruleId);
                }

                for (var i = 0; i < newRule.Count; i++)
                {
                    var rule = newRule[i];
                    var isLast = i == newRule.Count - 1;
                    var isFirst = i == 0;
                    if (rule != null && rule.SelectedPresets.Count > 0)
                    {
                        var preset = profile.GetPresetsUnion().FirstOrDefault(s => s.Name == rule.SelectedPresets[0]);
                        if (preset != null)
                        {
                            PresetResolver.CurrentPreset = preset;
                        }
                    }
                }
            }
        }
    }

    private void ToggleMainUI()
    {
        mainWindow.Toggle();
    }

    private void ToggleConfigUI()
    {
        configWindow.Toggle();
    }

    private void DrawUI()
    {
        debugging.DrawLocation();
        WindowSystem.Draw();
        // We require dalamud ui to be ready so wait for the draw call
        exceptionHandler.FaultBarrier(() =>
        {
            MaybeOnBootStartVR();
        });
    }
    private bool LaunchAtStartChecked = false;
    private void MaybeOnBootStartVR()
    {
        var shouldLaunchOnStart = !LaunchAtStartChecked &&
            configuration.StartVRAtBoot &&
            pluginInterface.Reason == PluginLoadReason.Boot;
        LaunchAtStartChecked = true;
        if (shouldLaunchOnStart)
        {
            try
            {
                vrStartStop.StartVR();
            }
            catch (VRSystem.FormFactorUnavailableException)
            {
                logger.Debug("No vr headset connected, skipping start at boot");
            }
        }
    }


}