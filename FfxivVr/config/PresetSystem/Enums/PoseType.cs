using ECommons.Logging;
using ECommons.Throttlers;

namespace FfxivVr.game.PresetSystem.Enums;

public enum PoseType
{
    Idle,
    WeaponDrawn,
    Sit,
    GroundSit,
    Doze,
    Umbrella,
    Accessory,
    AvalancheGatlingGun
}

public static class PoseTypeChecker
{
    public static unsafe bool Check(this PoseType state)
    {
        var c = FFXIVClientStructs.FFXIV.Client.Game.Control.Control.GetLocalPlayer();
        if (c == null) return false;
        return (byte)state == (byte)c->EmoteController.CurrentPoseType;

        if (EzThrottler.Throttle("ErrorReport", 10000)) DuoLog.Error($"Cound not find checker for state {state}. Please report this error with logs.");
        return false;
    }
}