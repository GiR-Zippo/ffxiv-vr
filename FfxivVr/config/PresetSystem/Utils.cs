using Dalamud.Bindings.ImGui;
using ECommons;
using ECommons.ExcelServices;
using FfxivVr.config.PresetContainer;
using FfxivVR;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace FfxivVr.game.PresetSystem;

public static class Utils
{
    public static class Data
    {
        public static readonly uint[][] EmoteGroups = [
            [88, 99, 100, 89]
            ];
    }

    public static bool BannerCombo(string id, string text, Action draw, Vector4? colBg = null)
    {
        if (colBg != null)
        {
            ImGui.PushStyleColor(ImGuiCol.FrameBg, colBg.Value);
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, colBg.Value);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, colBg.Value);
        }

        var ret = ImGui.BeginCombo($"##{id}", text, ImGuiComboFlags.HeightLarge);
        if (ret)
        {
            if (colBg != null) ImGui.PopStyleColor(3);
            draw();
            ImGui.EndCombo();
        }
        else
        {
            if (colBg != null) ImGui.PopStyleColor(3);
        }
        return ret;
    }


    public static Vector2 CellPadding => ImGui.GetStyle().CellPadding + new Vector2(0, 2);

    public static unsafe uint GetAdjustedEmote()
    {
        var em = ECommons.GameHelpers.Player.Character->EmoteController.EmoteId;
        if (Data.EmoteGroups.TryGetFirst(x => x.Contains(em), out var array))
        {
            return array[0];
        }
        return em;
    }

    public static unsafe uint GetCurrentMountId()
    {
        if (!ECommons.GameHelpers.Player.Available) return 0;
        return ECommons.GameHelpers.Player.Character->Mount.MountId;
    }

    public static PresetFolder? GetFolder(this Preset preset, Profile profile)
    {
        foreach (var x in profile.PresetsFolders)
        {
            if (x.Presets.Any(z => z == preset)) return x;
        }
        return null;
    }

    public static PresetFolder? GetVMCFolder(this VMCPreset preset, Profile profile)
    {
        foreach (var x in profile.PresetsFolders)
        {
            if (x.VMCPresets.Any(z => z == preset)) return x;
        }
        return null;
    }

    public static Profile? GetProfileByCID(Configuration config, ulong CID)
    {
        if (CID == 0) return null;
        if (config.Profiles.TryGetFirst(x => x.Characters.Contains(CID), out var profile))
        {
            return profile;
        }
        return null;
    }

    public static string PrintRange(this IEnumerable<string> s, out string FullList, string noneStr = "Any")
    {
        FullList = null;
        var list = s.ToArray();
        if (list.Length == 0) return noneStr;
        if (list.Length == 1) return list[0].ToString();
        FullList = list.Select(x => x.ToString()).Join("\n");
        return $"{list.Length} selected";
    }

    public static string PrintRange<T>(this IEnumerable<T> s, IEnumerable<T> notS, out string FullList, string noneStr = "Any")
    {
        FullList = null;
        var list = s.Select(x => x.ToString().Replace("_", " ")).ToArray();
        var notList = notS.Select(x => x.ToString().Replace("_", " ")).ToArray();
        if (list.Length == 0 && notList.Length == 0) return noneStr;
        FullList = list.Select(x => x.ToString()).Join("\n");
        if (notList.Length > 0)
        {
            FullList += "\nMeeting any of these condition will make rule invalid:\n";
            FullList += notList.Select(x => x.ToString()).Join("\n");
        }
        return $"{list.Length} | {notList.Length} selected";
    }

    public static string ToTitleCase(this string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLower());
    }

    public static IEnumerable<string> ToWorldNames(this IEnumerable<uint> worldIds)
    {
        return worldIds.Select(ExcelWorldHelper.GetName);
    }
}
