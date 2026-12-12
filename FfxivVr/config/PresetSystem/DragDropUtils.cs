using ECommons;
using FfxivVr.config;
using FfxivVr.config.PresetContainer;
using FfxivVR;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FfxivVr.game.PresetSystem;

public static class DragDropUtils
{
    public static void AcceptProfileDragDrop(Profile currentProfile, string payload, List<Preset> presetList, int i)
    {
        if (!presetList.Any(x => x.GUID == payload))
        {
            var item = currentProfile.GetPresetsUnion().FirstOrDefault(x => x.GUID == payload);
            if (item == null)
            {
                Plugin.EarlyLogger.Error($"Fatal error: payload ID not found");
            }
            else
            {
                currentProfile.GetPresetsListUnion().Each(x => x.RemoveAll(z => z.GUID == payload));
                presetList.Add(item);
            }
        }
        MoveItemToPosition(presetList, (x) => x.GUID == payload, i);
    }

    public static void AcceptProfileDragDrop(Profile currentProfile, string payload, List<ApplyRule> rulesList, int i)
    {
        if (!rulesList.Any(x => x.GUID == payload))
        {
            var item = currentProfile.GetRulesUnion().FirstOrDefault(x => x.GUID == payload);
            if (item == null)
            {
                Plugin.EarlyLogger.Error($"Fatal error: payload ID not found");
            }
            else
            {
                currentProfile.GetRulesListUnion().Each(x => x.RemoveAll(z => z.GUID == payload));
                rulesList.Add(item);
            }
        }
        MoveItemToPosition(rulesList, (x) => x.GUID == payload, i);
    }

    public static void AcceptFolderDragDrop(Profile currentProfile, string payload, List<Preset> presetList)
    {
        MovePresetToList(currentProfile, payload, presetList);
    }

    public static void AcceptFolderDragDrop(Profile currentProfile, string payload, List<ApplyRule> ruleList)
    {
        MoveRuleToList(currentProfile, payload, ruleList);
    }

    public static void MovePresetToList(Profile currentProfile, string payload, List<Preset> presetList)
    {
        if (!presetList.Any(x => x.GUID == payload))
        {
            var item = currentProfile.GetPresetsUnion().FirstOrDefault(x => x.GUID == payload);
            if (item == null)
            {
                Plugin.EarlyLogger.Error($"Fatal error: payload ID not found");
            }
            else
            {
                currentProfile.GetPresetsListUnion().Each(x => x.RemoveAll(z => z.GUID == payload));
                presetList.Insert(0, item);
            }
        }
    }

    public static void MoveRuleToList(Profile currentProfile, string payload, List<ApplyRule> rulesList)
    {
        if (!rulesList.Any(x => x.GUID == payload))
        {
            var item = currentProfile.GetRulesUnion().FirstOrDefault(x => x.GUID == payload);
            if (item == null)
            {
                Plugin.EarlyLogger.Error($"Fatal error: payload ID not found");
            }
            else
            {
                currentProfile.GetRulesListUnion().Each(x => x.RemoveAll(z => z.GUID == payload));
                rulesList.Insert(0, item);
            }
        }
    }

    public static void MoveItemToPosition<T>(IList<T> list, Func<T, bool> sourceItemSelector, int targetedIndex)
    {
        var sourceIndex = -1;
        for (var i = 0; i < list.Count; i++)
        {
            if (sourceItemSelector(list[i]))
            {
                sourceIndex = i;
                break;
            }
        }
        if (sourceIndex == targetedIndex) return;
        var item = list[sourceIndex];
        list.RemoveAt(sourceIndex);
        list.Insert(targetedIndex, item);
    }
}
