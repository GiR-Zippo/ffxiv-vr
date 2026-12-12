using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;

namespace FfxivVR;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IPluginLog EarlyLogger { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Texture { get; private set; } = null!;
    
    private IHost AppHost;
    public Plugin()
    {
        EarlyLogger.Debug("Loading VR Plugin");
        ECommonsMain.Init(PluginInterface, this, Module.DalamudReflector);
        var appFactory = PluginInterface.Create<AppFactory>() ?? throw new NullReferenceException("Failed to create AppFactory");
        AppHost = appFactory.CreateSession();

        AppHost.Services.GetRequiredService<GameHooks>().Initialize();
        AppHost.Services.GetRequiredService<CommandHander>().Initialize();
        AppHost.Services.GetRequiredService<GameEvents>().Initialize();
        AppHost.Services.GetRequiredService<TalkPositionManager>().Initialize();
        AppHost.Services.GetRequiredService<PluginUI>().Initialize();



        EarlyLogger.Debug("Loaded VR Plugin");
        ChatGui.Print("Loaded VR Plugin");
    }

    public void Dispose()
    {
        AppHost.Dispose();
        ECommonsMain.Dispose();
    }
}