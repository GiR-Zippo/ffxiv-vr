using Dalamud.Game.ClientState.Conditions;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.Logging;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FfxivVr.config.PresetContainer;
using FfxivVr.game.PresetSystem.Enums;
using System;
using System.Collections.Generic;

namespace FfxivVr.game.PresetSystem;

public readonly record struct PresetCtx(int Mode, int Pose, int Emote, bool EmoteStart, bool EmoteEnd, bool Combat);

public static class PresetResolver
{
    public static Preset CurrentPreset { get; set; } = null;
    public static VMCPreset CurrentVMCPreset { get; set; } = new();
    public static bool IsInWater => Player.Available && ECommons.GameHelpers.Player.Object.IsInWater();

    private static readonly unsafe Dictionary<CharacterState, Func<bool>> States = new()
    {
        [CharacterState.Swimming] = () => Svc.Condition[ConditionFlag.Swimming] && AgentMap.Instance()->IsPlayerMoving,
        [CharacterState.Floating] = () => Svc.Condition[ConditionFlag.Swimming] && !AgentMap.Instance()->IsPlayerMoving,
        [CharacterState.Mounted_on_the_ground] = () => Svc.Condition[ConditionFlag.Mounted] && !Svc.Condition[ConditionFlag.InFlight] && !Svc.Condition[ConditionFlag.Diving],
        [CharacterState.Flying_underwater] = () => Svc.Condition[ConditionFlag.Mounted] && Svc.Condition[ConditionFlag.Diving],
        [CharacterState.Flying_in_the_air] = () => Svc.Condition[ConditionFlag.Mounted] && Svc.Condition[ConditionFlag.InFlight],
        [CharacterState.Diving] = () => Svc.Condition[ConditionFlag.Diving] && !Svc.Condition[ConditionFlag.Mounted],
        [CharacterState.Wading_in_water] = () => !Svc.Condition[ConditionFlag.Diving] && !Svc.Condition[ConditionFlag.Swimming] && IsInWater,
        [CharacterState.Watching_cutscene] = () => Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent]
            || Svc.Condition[ConditionFlag.WatchingCutscene78],
        [CharacterState.In_combat] = () => Svc.Condition[ConditionFlag.InCombat],
        [CharacterState.Dead] = () => Player.Available && Player.Object.IsDead,
        [CharacterState.Crafting] = () => Svc.Condition[ConditionFlag.Crafting],
        [CharacterState.Weapon_drawn] = () => { unsafe { return Player.Available && Player.BattleChara->IsWeaponDrawn; } },
    };

    public static bool Check(this CharacterState state)
    {
        if (States.TryGetValue(state, out var func))
        {
            return func();
        }
        if (EzThrottler.Throttle("ErrorReport", 10000)) DuoLog.Error($"Cound not find checker for state {state}. Please report this error with logs.");
        return false;
    }
}

