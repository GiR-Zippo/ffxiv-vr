using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace FfxivVR;

public class MainWindow : Window
{
    private readonly Configuration config;
    private readonly VRLifecycle vrLifecycle;
    private readonly VRStartStop vrStartStop;
    private readonly GameConfigManager gameConfigManager;

    public List<Tuple<string, Action>> Tabs;

    private bool visible;
    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    public MainWindow(
        Configuration configuration,
        VRLifecycle vrLifecycle,
        VRStartStop vrStartStop,
        GameConfigManager gameConfigManager
        ) : base("FFXIV VR Main", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        

        ImGui.SetNextWindowSize(new Vector2(300, 110), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(300, 110), new Vector2(float.MaxValue, float.MaxValue));


        Visible = false;
        this.config = configuration;
        this.vrLifecycle = vrLifecycle;
        this.vrStartStop = vrStartStop;
        this.gameConfigManager = gameConfigManager;
        Tabs = [
        ];
    }

    public override void Draw()
    {
        if (ImGui.Button(vrLifecycle.IsEnabled() ? "Stop VR" : "Start VR"))
            vrStartStop.ToggleVR();
        ImGui.SameLine();
        if (ImGui.Button("Recalibrate All"))
        {
            vrLifecycle.RecenterCamera();
            config.CalibrateNeck = true;
        }
        ImGui.SameLine();
        if (ImGui.Button("Recalibrate Neck"))
            config.CalibrateNeck = true;

        /*using (ImRaii.TabBar("tabs"))
        {
            Tabs.ForEach((tab) =>
            {
                var (title, render) = tab;
                using (var shouldRender = ImRaii.TabItem(title))
                {
                    if (shouldRender)
                    {
                        render();
                    }
                }
            });
        }*/
    }
}
