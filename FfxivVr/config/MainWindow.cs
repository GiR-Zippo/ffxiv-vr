using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ECommons;
using ECommons.Configuration;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.ImGuiMethods;
using ECommons.ImGuiMethods.TerritorySelection;
using ECommons.Schedulers;
using FfxivVr.config;
using FfxivVr.game.PresetSystem;
using FfxivVr.game.PresetSystem.Enums;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
#nullable disable

namespace FfxivVR;

public class MainWindow : Window
{
    private readonly Configuration _config;
    private readonly VRLifecycle vrLifecycle;
    private readonly VRStartStop vrStartStop;
    private readonly GameConfigManager gameConfigManager;

    public List<Tuple<string, System.Action>> Tabs;

    private bool visible;
    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    public const string RandomNotice = "Will be randomly selected between:\n";
    public const string AnyNotice = "Meeting any of the following conditions will result in rule being triggered:\n";
    private static Vector2 iconSize => new(24f);
    private static string[] Filters = ["", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", ""];
    private static bool[] OnlySelected = new bool[20];
    private static string CurrentDrag = "";
    private static ImGuiEx.RealtimeDragDrop<ApplyRule> DragDrop = new("MoveRuleItem", (x) => x.GUID);
    private static string Open = null;
    private static bool Focus = false;

    public unsafe MainWindow(
        Configuration configuration,
        VRLifecycle vrLifecycle,
        VRStartStop vrStartStop,
        GameConfigManager gameConfigManager
        ) : base("FFXIV VR Main")
    {
        
        Visible = false;
        this._config = configuration;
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
            _config.CalibrateNeck = true;
        }
        ImGui.SameLine();
        if (ImGui.Button("Recalibrate Neck"))
            _config.CalibrateNeck = true;



        if (_config.CurrentProfile == null)
            _config.CurrentProfile = new();

        bool enabled = _config.EnablePresets;
        if (ImGui.Checkbox($"Enable Presets##{_config.EnablePresets}", ref enabled))
            _config.EnablePresets = enabled;

        DrawRules();

        ImGui.Separator();

        if (ImGui.Button("Save"))
            _config.Save();

        ImGui.Separator();
        DrawPresets();
    }


    private void DrawRules()
    {
        if (_config.CurrentProfile != null)
        {
            var currentProfile = _config.CurrentProfile;
            currentProfile.Rules.RemoveAll(x => x == null);
            void ButtonsLeft()
            {
                if (ImGuiEx.IconButton(FontAwesomeIcon.Plus))
                {
                    if (Open != null && currentProfile.RulesFolders.TryGetFirst(x => x.GUID == Open, out var open))
                    {
                        open.Rules.Add(new());
                    }
                    else
                    {
                        currentProfile.Rules.Add(new());
                    }
                }
                ImGuiEx.Tooltip("Add new rule");
                ImGui.SameLine();
                if (ImGuiEx.IconButton(FontAwesomeIcon.Paste))
                {
                    try
                    {
                        var folder = EzConfig.DefaultSerializationFactory.Deserialize<ApplyRuleFolder>(ECommons.GenericHelpers.Paste()) ?? throw new NullReferenceException();
                        if (folder.Rules.Count == 0) throw new InvalidOperationException();
                        currentProfile.RulesFolders.Add(folder);
                    }
                    catch (Exception ex)
                    {
                        ex.LogDebug();
                        try
                        {
                            var str = (EzConfig.DefaultSerializationFactory.Deserialize<ApplyRule>(ECommons.GenericHelpers.Paste()));
                            if (str != null)
                            {
                                if (Open != null && currentProfile.RulesFolders.TryGetFirst(x => x.GUID == Open, out var open))
                                {
                                    open.Rules.Add(str);
                                }
                                else
                                {
                                    currentProfile.Rules.Add(str);
                                }
                            }
                            else
                            {
                                Notify.Error("Could not import from clipboard");
                            }
                        }
                        catch (Exception e)
                        {
                            Notify.Error(e.Message);
                        }
                    }
                }
                ImGuiEx.Tooltip($"Paste previously copied rule or folder from clipboard");
                ImGui.SameLine();

                if (ImGuiEx.IconButton(FontAwesomeIcon.FolderPlus))
                {
                    currentProfile.RulesFolders.Add(new() { Name = $"Rule folder {currentProfile.RulesFolders.Count + 1}" });
                }
                ImGuiEx.Tooltip("Add new rule folder");

                /*if (currentProfile.IsStaticExists())
                {
                    ImGuiEx.HelpMarker($"Preset {currentProfile.GetStaticPreset()?.CensoredName} is selected as static. Automation disabled.", GradientColor.Get(EColor.RedBright, EColor.YellowBright, 1000), FontAwesomeIcon.ExclamationTriangle.ToIconString());
                }*/
                ImGui.SameLine();
            }
            ButtonsLeft();
            ImGui.Separator();
            //UI.ProfileSelectorCommon(ButtonsLeft, ButtonsRight);

            string newOpen = null;

            if (!Focus || Open == "" || Open == null)
            {
                if (ImGuiEx.TreeNode($"Main rules##globalrules", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    CollapsingHeaderClicked(currentProfile, -1, null);
                    newOpen = "";
                    if (DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                    {
                        DragDropUtils.AcceptFolderDragDrop(currentProfile, result, currentProfile.Rules);
                    }
                    DrawRuleFolder(currentProfile, currentProfile.Rules, out var postAction, "");
                    ImGui.TreePop();
                    postAction?.Invoke();
                }
                else
                {
                    CollapsingHeaderClicked(currentProfile, -1, null);
                    if (DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                    {
                        DragDropUtils.AcceptFolderDragDrop(currentProfile, result, currentProfile.Rules);
                    }
                }
            }

            for (var ruleFolderIndex = 0; ruleFolderIndex < currentProfile.RulesFolders.Count; ruleFolderIndex++)
            {
                var rulesFolder = currentProfile.RulesFolders[ruleFolderIndex];
                if (Focus && Open != rulesFolder.GUID && Open != null) continue;
                if (!rulesFolder.Enabled)
                {
                    ImGuiEx.RightFloat($"Disabled{rulesFolder.GUID}", () => ImGuiEx.Text(ImGuiColors.DalamudRed, "Disabled"));
                }
                if (ImGuiEx.TreeNode($"{rulesFolder.Name}###rulefolder{rulesFolder.GUID}"))
                {
                    newOpen = rulesFolder.GUID;
                    CollapsingHeaderClicked(currentProfile, ruleFolderIndex, rulesFolder);
                    if (DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                    {
                        DragDropUtils.AcceptFolderDragDrop(currentProfile, result, rulesFolder.Rules);
                    }
                    DrawRuleFolder(currentProfile, rulesFolder.Rules, out var postAction, rulesFolder.GUID);
                    ImGui.TreePop();
                    postAction?.Invoke();
                }
                else
                {
                    CollapsingHeaderClicked(currentProfile, ruleFolderIndex, rulesFolder);
                    if (DragDrop.AcceptPayload(out var result, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                    {
                        DragDropUtils.AcceptFolderDragDrop(currentProfile, result, rulesFolder.Rules);
                    }
                }
            }
            Open = newOpen;

        }
    }


    private void DrawRuleFolder(Profile currentProfile, List<ApplyRule> rulesList,out System.Action postAction, string extra)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Utils.CellPadding);
        DragDrop.Begin();

        if (ImGui.BeginTable($"##rules", 3 + 9, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.Resizable | ImGuiTableFlags.Reorderable))
        {
            ImGui.TableSetupColumn("  ", ImGuiTableColumnFlags.NoResize | ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("State");
            ImGui.TableSetupColumn("Posemode");
            ImGui.TableSetupColumn("Biome");
            ImGui.TableSetupColumn("Zone Group");
            ImGui.TableSetupColumn("Zone");
            //ImGui.TableSetupColumn("House");
            ImGui.TableSetupColumn("Emote");
            ImGui.TableSetupColumn("Job");
            ImGui.TableSetupColumn("World");
            //ImGui.TableSetupColumn("Gearset");
            //ImGui.TableSetupColumn("Players");
            //ImGui.TableSetupColumn("Online Status");
            ImGui.TableSetupColumn("Mount");
            //ImGui.TableSetupColumn("Delays");

            ImGui.TableSetupColumn("Preset");
            ImGui.TableSetupColumn(" ", ImGuiTableColumnFlags.NoResize | ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableHeadersRow();

            for (var i = 0; i < rulesList.Count; i++)
            {
                var filterCnt = 0;
                void FiltersSelection()
                {
                    ImGui.SetWindowFontScale(0.8f);
                    ImGuiEx.SetNextItemFullWidth();
                    ImGui.InputTextWithHint($"##fltr{filterCnt}", "Filter...", ref Filters[filterCnt], 50);
                    ImGui.Checkbox($"Only selected##{filterCnt}", ref OnlySelected[filterCnt]);
                    ImGui.SetWindowFontScale(1f);
                    ImGui.Separator();
                }

                var rule = rulesList[i];
                var col = !rule.Enabled;
                var col2 = _config.LastRule.Any(x => x.GUID == rule.GUID);
                if (col2) ImGui.PushStyleColor(ImGuiCol.Text, EColor.Green);
                if (col) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudGrey3);
                ImGui.PushID(rule.GUID);
                ImGui.TableNextRow();
                DragDrop.SetRowColor(rule.GUID);
                if (CurrentDrag == rule.GUID)
                {
                    var color = GradientColor.Get(EColor.Green, EColor.Green with { W = EColor.Green.W / 4 }, 500).ToUint();
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, color);
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, color);
                }
                ImGui.TableNextColumn();
                DragDrop.NextRow();

                //Sorting
                var rowPos = ImGui.GetCursorPos();
                ImGui.Checkbox("##enable", ref rule.Enabled);
                ImGuiEx.Tooltip("Enable this rule");

                var moveIndex = i;

                ImGui.SameLine();
                DragDrop.DrawButtonDummy(rule.GUID, (payload) =>
                {
                    DragDropUtils.AcceptProfileDragDrop(currentProfile, payload, rulesList, moveIndex);
                });

                ImGui.SameLine();
                ImGui.PushFont(UiBuilder.IconFont);
                if (col2) ImGui.PushStyleColor(ImGuiCol.Text, EColor.GreenBright);
                ImGuiEx.ButtonCheckbox("\uf103", ref rule.Passthrough);
                if (col2) ImGui.PopStyleColor();
                ImGui.PopFont();
                ImGuiEx.Tooltip("Enable passthrough for this rule. DynamicBridge will continue searching after encountering this rule. All valid found rules will be applied one after another sequentially.");

                //States
                {
                    ImGui.TableNextColumn();
                    //Conditions
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##conditions", rule.States.PrintRange(rule.Not.States, out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var cond in Enum.GetValues<CharacterState>())
                        {
                            var name = cond.ToString().Replace("_", " ");
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.States.Contains(cond)) continue;
                            /*if (ThreadLoadImageHandler.TryGetTextureWrap(Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "res", "state", $"{(int)cond}.png"), out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }*/
                            DrawSelector(name, cond, rule.States, rule.Not.States);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                //Posemode
                {
                    ImGui.TableNextColumn();
                    //Conditions
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##posemode", rule.PoseMode.PrintRange(rule.Not.PoseMode, out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var cond in Enum.GetValues<PoseType>())
                        {
                            var name = cond.ToString().Replace("_", " ");
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.PoseMode.Contains(cond)) continue;
                            /*if (ThreadLoadImageHandler.TryGetTextureWrap(Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "res", "state", $"{(int)cond}.png"), out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }*/
                            DrawSelector(name, cond, rule.PoseMode, rule.Not.PoseMode);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;


                //Biome
                {
                    ImGui.TableNextColumn();
                    //Biome
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##biome", rule.Biomes.PrintRange(rule.Not.Biomes, out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var cond in Enum.GetValues<Biome>())
                        {
                            if (cond == Biome.No_biome) continue;
                            var name = cond.ToString().Replace("_", " ");
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Biomes.Contains(cond)) continue;
                            /*if (ThreadLoadImageHandler.TryGetTextureWrap(Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "res", "biome", $"{(int)cond}.png"), out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }*/
                            DrawSelector(name, cond, rule.Biomes, rule.Not.Biomes);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                // ZoneGroup
                {
                    ImGui.TableNextColumn();
                    //Zone groups
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##zgroup", rule.SpecialTerritories.Select(x => SpecialTerritoryChecker.Renames.TryGetValue(x, out var s) ? s : x.ToString().Replace("_", " ")).PrintRange(rule.Not.SpecialTerritories.Select(x => SpecialTerritoryChecker.Renames.TryGetValue(x, out var s) ? s : x.ToString().Replace("_", " ")), out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var cond in Enum.GetValues<SpecialTerritory>())
                        {
                            var name = SpecialTerritoryChecker.Renames.TryGetValue(cond, out var s) ? s : cond.ToString().Replace("_", " ");
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.SpecialTerritories.Contains(cond)) continue;
                            /*if (ThreadLoadImageHandler.TryGetTextureWrap(Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "res", "zgrp", $"{(int)cond}.png"), out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }*/
                            DrawSelector(name, cond, rule.SpecialTerritories, rule.Not.SpecialTerritories);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                //Cond_Zone
                {
                    ImGui.TableNextColumn();
                    //Zone
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##zone", rule.Territories.Select(x => ExcelTerritoryHelper.GetName(x)).PrintRange(rule.Not.Territories.Select(x => ExcelTerritoryHelper.GetName(x)), out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        if (ImGui.Selectable("Open allow list editor"))
                        {
                            new TerritorySelector(rule.Territories, (terr, s) =>
                            {
                                rule.Territories = [.. s];
                                rule.Not.Territories.RemoveAll(x => rule.Territories.Contains(x));
                            })
                            {
                                ActionDrawPlaceName = DrawPlaceName,
                                WindowName = $"Select allow list zones"
                            };
                        }
                        if (ImGui.Selectable("Open deny list editor"))
                        {
                            new TerritorySelector(rule.Territories, (terr, s) =>
                            {
                                rule.Not.Territories = [.. s];
                                rule.Territories.RemoveAll(x => rule.Not.Territories.Contains(x));
                            })
                            {
                                ActionDrawPlaceName = DrawPlaceName,
                                WindowName = $"Select deny list zones"
                            };
                        }
                        else
                        {
                            new TerritorySelector(rule.Territories, (terr, s) => rule.Territories = [.. s])
                            {
                                ActionDrawPlaceName = DrawPlaceName
                            };
                            ImGui.CloseCurrentPopup();
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }

                // C.Cond_House - TODO
                /*{
                    ImGui.TableNextColumn();
                    //House
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##house", rule.Houses.Select(x => C.Houses.FirstOrDefault(h => h.ID == x)?.Name ?? $"{x:X16}").PrintRange(rule.Not.Houses.Select(x => C.Houses.FirstOrDefault(h => h.ID == x)?.Name ?? $"{x:X16}"), out var fullList), C.ComboSize))
                    {
                        FiltersSelection();
                        foreach (var z in C.Houses)
                        {
                            var name = z.Name;
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Houses.Contains(z.ID)) continue;
                            DrawSelector(name + $"##{z.GUID}", z.ID, rule.Houses, rule.Not.Houses);
                        }
                        foreach (var z in rule.Houses)
                        {
                            if (!C.Houses.Any(h => h.ID == z))
                            {
                                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudRed);
                                ImGuiEx.CollectionCheckbox($"{z}", z, rule.Houses, delayedOperation: true);
                                ImGui.PopStyleColor();
                            }
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(UI.AnyNotice + fullList);
                }
                filterCnt++;
                */

                //Cond_Emote
                {
                    ImGui.TableNextColumn();
                    //Emote
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##emote", rule.Emotes.Select(x => Svc.Data.GetExcelSheet<Emote>().GetRow(x).Name.ExtractText()).PrintRange(rule.Not.Emotes.Select(x => Svc.Data.GetExcelSheet<Emote>().GetRow(x).Name.ExtractText()), out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();

                        if (Player.Available && Utils.GetAdjustedEmote() != 0)
                        {
                            var id = Utils.GetAdjustedEmote();
                            var cond = Svc.Data.GetExcelSheet<Emote>().GetRow(id);
                            if (ThreadLoadImageHandler.TryGetIconTextureWrap(cond.Icon, false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            ImGui.PushStyleColor(ImGuiCol.Text, EColor.CyanBright);
                            DrawSelector($"Current: {id}/{cond.Name.ExtractText()}##{cond.RowId}", cond.RowId, rule.Emotes, rule.Not.Emotes);
                            ImGui.PopStyleColor();
                            ImGui.Separator();
                        }

                        foreach (var cond in Svc.Data.GetExcelSheet<Emote>().Where(e => e.Name.ExtractText().IsNullOrEmpty() == false || e.Icon != 0 || rule.Emotes.Contains(e.RowId)))
                        {
                            var name = cond.Name.ExtractText() ?? "";
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Emotes.Contains(cond.RowId)) continue;
                            if (ThreadLoadImageHandler.TryGetIconTextureWrap(cond.Icon, false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            DrawSelector($"{name.NullWhenEmpty() ?? $"Unnamed/{cond.RowId}"}##{cond.RowId}", cond.RowId, rule.Emotes, rule.Not.Emotes);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                // Cond_Job
                {
                    ImGui.TableNextColumn();
                    //Job
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##job", rule.Jobs.PrintRange(rule.Not.Jobs, out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var cond in Enum.GetValues<Job>().OrderByDescending(x => Svc.Data.GetExcelSheet<ClassJob>().GetRow((uint)x).Role))
                        {
                            if (cond == Job.ADV) continue;
                            if (cond.IsUpgradeable()) continue;
                            var name = cond.ToString().Replace("_", " ");
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Jobs.Contains(cond)) continue;
                            if (ThreadLoadImageHandler.TryGetIconTextureWrap((uint)cond.GetIcon(), false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            if (cond.IsUpgradeable()) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudGrey3);
                            DrawSelector(name, cond, rule.Jobs, rule.Not.Jobs);
                            if (cond.IsUpgradeable()) ImGui.PopStyleColor();
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                //C.Cond_World
                {
                    ImGui.TableNextColumn();
                    //World
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##world", rule.Worlds.ToWorldNames().PrintRange(rule.Not.Worlds.ToWorldNames(), out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        foreach (var dc in ExcelWorldHelper.GetDataCenters(Enum.GetValues<ExcelWorldHelper.Region>()))
                        {
                            var worlds = ExcelWorldHelper.GetPublicWorlds().Where(x => x.DataCenter.RowId == dc.RowId);
                            ImGuiEx.Text($"{dc.Name}");
                            foreach (var cond in worlds)
                            {
                                var name = cond.Name.ToString();
                                if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                                if (OnlySelected[filterCnt] && !rule.Worlds.Contains(cond.RowId)) continue;
                                ImGuiEx.Spacing();
                                DrawSelector(name, cond.RowId, rule.Worlds, rule.Not.Worlds);
                            }
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                //C.Cond_Gearset
                /*{
                    if (EzThrottler.Throttle("UpdateGS", 5000)) Utils.UpdateGearsetCache();
                    ImGui.TableNextColumn();
                    //Gearset
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    var gch = currentProfile.Characters.FirstOrDefault();
                    if (ImGui.BeginCombo("##gs", rule.Gearsets.ToGearsetNames(gch).PrintRange(rule.Not.Gearsets.ToGearsetNames(gch), out var fullList), C.ComboSize))
                    {
                        FiltersSelection();
                        if (!C.GearsetNameCacheCID.TryGetValue(gch, out var gearsets)) gearsets = [];
                        foreach (var cond in gearsets)
                        {
                            var name = cond.ToString();
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Gearsets.Contains(cond.Id)) continue;
                            if (ThreadLoadImageHandler.TryGetIconTextureWrap((uint)((Job)cond.ClassJob).GetIcon(), false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            DrawSelector(name, cond.Id, rule.Gearsets, rule.Not.Gearsets);
                        }
                        foreach (var z in rule.Gearsets)
                        {
                            if (!gearsets.Any(h => h.Id == z))
                            {
                                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudRed);
                                ImGuiEx.CollectionCheckbox($"{z}", z, rule.Gearsets, delayedOperation: true);
                                ImGui.PopStyleColor();
                            }
                        }
                        ImGui.EndCombo();
                    }

                    if (fullList != null) ImGuiEx.Tooltip(UI.AnyNotice + fullList);
                }
                filterCnt++;

                if (C.Cond_Players)
                {
                    ImGui.TableNextColumn();

                    // Player Selection Dropdown
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##players", rule.Players.Select(x => C.selectedPlayers.FirstOrDefault(p => x == p.Name).Name ?? $"{x:X16}").PrintRange(rule.Not.Players.Select(x => C.selectedPlayers.FirstOrDefault(p => x == p.Name).Name ?? $"{x:X16}"), out var fullList), C.ComboSize))
                    {
                        FiltersSelection();

                        foreach (var player in C.selectedPlayers)
                        {
                            var name = player.Name;

                            // Apply filtering
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (OnlySelected[filterCnt] && !rule.Players.Contains(name))
                                continue;

                            DrawSelector($"{name}##{player.Name}", player.Name, rule.Players, rule.Not.Players);
                        }

                        // Handle players that no longer exist in `C.selectedPlayers` but are still in `rule.Players`
                        foreach (var z in rule.Players)
                        {
                            if (!C.selectedPlayers.Any(p => p.Name == z))
                            {
                                ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudRed);
                                ImGuiEx.CollectionCheckbox($"{z}", z, rule.Players, delayedOperation: true);
                                ImGui.PopStyleColor();
                            }
                        }

                        ImGui.EndCombo();
                    }

                    if (fullList != null)
                        ImGuiEx.Tooltip(UI.AnyNotice + fullList);
                }
                filterCnt++;

                if (C.Cond_OnlineStatus)
                {
                    ImGui.TableNextColumn();
                    //Online Status
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##onlinestatus", rule.OnlineStatuses.Select(x => P.OnlineStatusManager.OnlineStatuses.TryGetValue(x, out var n) ? n : $"{x}").ToHashSet().PrintRange(rule.Not.OnlineStatuses.Select(x => P.OnlineStatusManager.OnlineStatuses.TryGetValue(x, out var n) ? n : $"{x}").ToHashSet(), out var fullList), C.ComboSize))
                    {
                        FiltersSelection();
                        foreach (var cond in P.OnlineStatusManager.OnlineStatuses)
                        {
                            var name = cond.Value;
                            if (name.IsNullOrEmpty()) continue;
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.OnlineStatuses.Contains(cond.Key)) continue;
                            var iconSourceId = P.OnlineStatusManager.IconOverrides.TryGetValue(cond.Key, out var overrideId) ? overrideId : cond.Key;
                            var statusRow = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.OnlineStatus>().GetRowOrDefault(iconSourceId);
                            if (statusRow != null && ThreadLoadImageHandler.TryGetIconTextureWrap((uint)statusRow.Value.Icon, false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            DrawSelector($"{cond.Value}##{cond.Key}", cond.Key, rule.OnlineStatuses, rule.Not.OnlineStatuses);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(UI.AnyNotice + fullList);
                }
                filterCnt++;*/

                //C.Cond_Mount
                {
                    ImGui.TableNextColumn();
                    //Mount
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.BeginCombo("##mount", rule.Mounts.Select(x => Svc.Data.GetExcelSheet<Mount>().GetRowOrDefault(x)?.Singular.ExtractText().ToTitleCase() ?? $"{x}").PrintRange(rule.Not.Mounts.Select(x => Svc.Data.GetExcelSheet<Mount>().GetRowOrDefault(x)?.Singular.ExtractText().ToTitleCase() ?? $"{x}"), out var fullList), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();

                        if (Player.Available && Utils.GetCurrentMountId() != 0)
                        {
                            var currentMount = Utils.GetCurrentMountId();
                            var currentMountName = Svc.Data.GetExcelSheet<Mount>().GetRowOrDefault(currentMount)?.Singular.ExtractText().ToTitleCase() ?? $"{currentMount}";
                            if (ImGui.Selectable($"Current: {currentMountName}"))
                            {
                                if (!rule.Mounts.Contains(currentMount))
                                    rule.Mounts.Add(currentMount);
                            }
                            ImGui.Separator();
                        }

                        foreach (var mount in Svc.Data.GetExcelSheet<Mount>().Where(m => !m.Singular.ExtractText().IsNullOrEmpty()))
                        {
                            var name = mount.Singular.ExtractText().ToTitleCase() ?? "";
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.Mounts.Contains(mount.RowId)) continue;
                            if (ThreadLoadImageHandler.TryGetIconTextureWrap(mount.Icon, false, out var texture))
                            {
                                ImGui.Image(texture.Handle, iconSize);
                                ImGui.SameLine();
                            }
                            DrawSelector($"{name}##{mount.RowId}", mount.RowId, rule.Mounts, rule.Not.Mounts);
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(AnyNotice + fullList);
                }
                filterCnt++;

                ImGui.TableNextColumn();

               {
                    //Preset
                    ImGuiEx.SetNextItemFullWidth();
                    if (ImGui.BeginCombo("##preset", rule.SelectedPresets.PrintRange(out var fullList, "- None -"), ImGuiComboFlags.HeightLarge))
                    {
                        FiltersSelection();
                        var designs = currentProfile.GetPresetsUnion().OrderBy(x => x.Name);
                        foreach (var x in designs)
                        {
                            var name = x.Name;
                            if (Filters[filterCnt].Length > 0 && !name.Contains(Filters[filterCnt], StringComparison.OrdinalIgnoreCase)) continue;
                            if (OnlySelected[filterCnt] && !rule.SelectedPresets.Contains(name)) continue;
                            if (x.GetFolder(currentProfile)?.HiddenFromSelection == true) continue;
                            if (ImGuiEx.CollectionCheckbox($"{x.Name}##{x.GUID}", x.Name, rule.SelectedPresets))
                            {
                                rule.StickyRandom = Random.Shared.Next(0, rule.SelectedPresets.Count);
                            }
                        }
                        foreach (var x in rule.SelectedPresets)
                        {
                            if (designs.Any(d => d.Name == x && d.GetFolder(currentProfile)?.HiddenFromSelection != true)) continue;
                            ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudRed);
                            if (ImGuiEx.CollectionCheckbox($"{x}", x, rule.SelectedPresets, false, true))
                            {
                                rule.StickyRandom = Random.Shared.Next(0, rule.SelectedPresets.Count);
                            }
                            ImGui.PopStyleColor();
                        }
                        ImGui.EndCombo();
                    }
                    if (fullList != null) ImGuiEx.Tooltip(RandomNotice + fullList);
                    filterCnt++;
                }


                ImGui.TableNextColumn();
                //Delete
                if (ImGuiEx.IconButton(FontAwesomeIcon.Copy))
                {
                    ECommons.GenericHelpers.Safe(() => ECommons.GenericHelpers.Copy(JsonConvert.SerializeObject(rule)));
                }
                /*if (C.StickyPresets && C.Sticky)
                {
                    ImGui.SameLine();
                    if (ImGuiEx.IconButton(FontAwesomeIcon.Dice))
                    {
                        if (rule.SelectedPresets.Count > 1)
                        {
                            var old = rule.StickyRandom;
                            rule.StickyRandom = Random.Shared.Next(0, rule.SelectedPresets.Count);
                            P.ForceUpdate = true;
                            if (rule.StickyRandom == old)
                            {
                                rule.StickyRandom = (rule.StickyRandom + 1) % rule.SelectedPresets.Count;
                            }
                            ;
                        }
                        else { rule.StickyRandom = 0; }
                    }
                    ImGuiEx.Tooltip($"Randomize Preset Used.");
                }*/
                ImGui.SameLine();
                if (ImGuiEx.IconButton(FontAwesomeIcon.Trash) && ImGui.GetIO().KeyCtrl)
                {
                    new TickScheduler(() => rulesList.Remove(rule));
                }
                ImGuiEx.Tooltip("Hold CTRL+Click to delete");

                if (col) ImGui.PopStyleColor();
                if (col2) ImGui.PopStyleColor();
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        postAction = () => DragDrop.End();
        ImGui.PopStyleVar();
    }

    private int _selPreset = 0;
    private string _newBone = "";

    private void DrawPresets()
    {
        var ch = false;
        if (ImGui.CollapsingHeader("Presets", ImGuiTreeNodeFlags.DefaultOpen))
        {
            ImGui.Spacing();
            ImGui.Separator();

            var presets = _config.CurrentProfile.Presets;
            if (presets.Count == 0) { presets.Add(new Preset { Name = "Default" }); ch = true; }
            _selPreset = Math.Clamp(_selPreset, 0, presets.Count - 1);

            // ---- Preset-Auswahl ----
            ImGui.Text("Presets");
            ImGui.SetNextItemWidth(180f);
            if (ImGui.BeginCombo("##preset", presets[_selPreset].Name))
            {
                for (int i = 0; i < presets.Count; i++)
                    if (ImGui.Selectable(presets[i].Name, i == _selPreset)) _selPreset = i;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("+"))
            {
                presets.Add(new Preset { Name = UniqueName("Preset") });
                _selPreset = presets.Count - 1; ch = true;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy"))
            {
                var src = presets[_selPreset];
                presets.Add(new Preset { Name = UniqueName(src.Name), Bones = new(src.Bones, StringComparer.OrdinalIgnoreCase) });
                _selPreset = presets.Count - 1; ch = true;
            }
            ImGui.SameLine();
            ImGui.BeginDisabled(presets.Count <= 1);
            if (ImGui.SmallButton("-"))
            {
                var gone = presets[_selPreset].Name;
                presets.RemoveAt(_selPreset);
                foreach (var r in presets.Where(r => r.Name == gone)) r.Name = "";
                _selPreset = 0; ch = true;
            }
            ImGui.EndDisabled();

            var p = presets[_selPreset];

            // ---- Umbenennen (Regeln ziehen mit) ----
            var name = p.Name;
            ImGui.SetNextItemWidth(180f);
            if (ImGui.InputText("Name", ref name, 64) && name.Length > 0
                && !presets.Any(x => x != p && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var r in presets.Where(r => r.Name == p.Name)) r.Name = name;
                p.Name = name; ch = true;
            }

            // ---- Bones nach Gruppen ----
            if (ImGui.SmallButton("All")) { foreach (var b in HumanBones.Groups.Values.SelectMany(x => x)) p.Bones.Add(b); ch = true; }
            ImGui.SameLine();
            if (ImGui.SmallButton("None")) { p.Bones.Clear(); ch = true; }

            var grouped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (g, bones) in HumanBones.Groups)
            {
                foreach (var b in bones) grouped.Add(b);
                var n = bones.Count(p.Bones.Contains);
                ImGui.PushID(g);
                if (ImGui.CollapsingHeader($"{g} ({n}/{bones.Length})###grp"))
                {
                    if (ImGui.SmallButton("all")) { foreach (var b in bones) p.Bones.Add(b); ch = true; }
                    ImGui.SameLine();
                    if (ImGui.SmallButton("none")) { foreach (var b in bones) p.Bones.Remove(b); ch = true; }
                    foreach (var b in bones)
                    {
                        var on = p.Bones.Contains(b);
                        if (ImGui.Checkbox(b, ref on)) { if (on) p.Bones.Add(b); else p.Bones.Remove(b); ch = true; }
                    }
                }
                ImGui.PopID();
            }

            // ---- Eigene Bones ----
            ImGui.Text("Additional Bones");
            foreach (var b in p.Bones.Where(b => !grouped.Contains(b)).OrderBy(b => b).ToList())
            {
                ImGui.BulletText(b);
                ImGui.SameLine();
                if (ImGui.SmallButton($"x##o_{b}")) { p.Bones.Remove(b); ch = true; }
            }
            ImGui.SetNextItemWidth(160f);
            ImGui.InputText("##newbone", ref _newBone, 64);
            ImGui.SameLine();
            if (ImGui.SmallButton("Add") && _newBone.Trim().Length > 0)
            {
                p.Bones.Add(_newBone.Trim()); _newBone = ""; ch = true;
            }
        }
        if (ch) _config.Save();
    }

    private string UniqueName(string baseName)
    {
        var n = baseName; var i = 2;
        while (_config.CurrentProfile.Presets.Any(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) n = $"{baseName} {i++}";
        return n;
    }

    #region Elements

    private static void CollapsingHeaderClicked(Profile profile, int ruleFolderIndex, ApplyRuleFolder ruleFolder)
    {
        if (ImGui.IsItemHovered() && ImGui.IsItemClicked(ImGuiMouseButton.Right)) ImGui.OpenPopup($"Folder{ruleFolder?.GUID}");
        if (ImGui.BeginPopup($"Folder{ruleFolder?.GUID}"))
        {
            if (ruleFolder != null)
            {
                ImGuiEx.SetNextItemWidthScaled(150f);
                ImGui.InputTextWithHint("##name", "Folder name", ref ruleFolder.Name, 200);
                if (ImGui.Selectable("Export to clipboard"))
                {
                    ECommons.GenericHelpers.Copy(EzConfig.DefaultSerializationFactory.Serialize(ruleFolder, false));
                }
                if (ruleFolder.Enabled)
                {
                    if (ImGui.Selectable("Disable")) ruleFolder.Enabled = false;
                }
                else
                {
                    if (ImGui.Selectable("Enable")) ruleFolder.Enabled = true;
                }
                if (ImGui.Selectable("Move up", false, ImGuiSelectableFlags.DontClosePopups) && ruleFolderIndex > 0)
                {
                    (profile.RulesFolders[ruleFolderIndex], profile.RulesFolders[ruleFolderIndex - 1]) = (profile.RulesFolders[ruleFolderIndex - 1], profile.RulesFolders[ruleFolderIndex]);
                }
                if (ImGui.Selectable("Move down", false, ImGuiSelectableFlags.DontClosePopups) && ruleFolderIndex < profile.RulesFolders.Count - 1)
                {
                    (profile.RulesFolders[ruleFolderIndex], profile.RulesFolders[ruleFolderIndex + 1]) = (profile.RulesFolders[ruleFolderIndex + 1], profile.RulesFolders[ruleFolderIndex]);
                }
                ImGui.Separator();

                if (ImGui.BeginMenu("Delete folder..."))
                {
                    if (ImGui.Selectable("...and move rules to default folder (Hold CTRL)"))
                    {
                        if (ImGuiEx.Ctrl)
                        {
                            new TickScheduler(() =>
                            {
                                foreach (var x in ruleFolder.Rules)
                                {
                                    profile.Rules.Add(x);
                                }
                                profile.RulesFolders.Remove(ruleFolder);
                            });
                        }
                    }
                    if (ImGui.Selectable("...and delete included rules (Hold CTRL+SHIFT)"))
                    {
                        if (ImGuiEx.Ctrl && ImGuiEx.Shift)
                        {
                            new TickScheduler(() => profile.RulesFolders.Remove(ruleFolder));
                        }
                    }
                    ImGui.EndMenu();
                }
            }
            else
            {
                if (ImGui.Selectable("Export to clipboard"))
                {
                    ECommons.GenericHelpers.Copy(EzConfig.DefaultSerializationFactory.Serialize(new ApplyRuleFolder() { Name = "Exported Default Folder", Rules = profile.Rules }, false));
                }
            }

            ImGui.EndPopup();
        }
        else
        {
            if (!ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                ImGuiEx.Tooltip("Right-click to open context menu");
            }
        }
    }

    private static void DrawPlaceName(TerritoryType t, Vector4? nullable, string arg2)
    {
        var cond = t.FindBiome();
        if (cond != Biome.No_biome && ThreadLoadImageHandler.TryGetTextureWrap(Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "res", "biome", $"{(int)cond}.png"), out var texture))
        {
            ImGui.Image(texture.Handle, iconSize);
            ImGui.SameLine();
        }
        ImGuiEx.Text(nullable, arg2);
    }

    internal static void DrawSelector<T>(string name, T value, ICollection<T> values, ICollection<T> notValues) => DrawSelector(name, [value], values, notValues);

    internal static void DrawSelector<T>(string name, IEnumerable<T> value, ICollection<T> values, ICollection<T> notValues)
    {
        var buttonSize = ImGuiHelpers.GetButtonSize(" ");
        var size = new Vector2(buttonSize.Y);
        sbyte s = 0;
        if (values.ContainsAny(value)) s = 1;
        if (notValues.ContainsAny(value)) s = -1;

        var checkbox = new TristateCheckboxEx();

        if (checkbox.Draw(name, s, out s))
        {
            if (s == 1)
            {
                foreach (var v in value)
                {
                    notValues.Remove(v);
                    values.Add(v);
                }
            }
            else if (s == 0)
            {
                foreach (var v in value)
                {
                    notValues.Remove(v);
                    values.Remove(v);
                }
            }
            else
            {
                foreach (var v in value)
                {
                    notValues.Add(v);
                    values.Remove(v);
                }
            }
        }
        if (s == -1)
        {
            ImGuiEx.Tooltip($"If matching any condition with cross, rule will not be applied.");
        }
    }
    #endregion
}
