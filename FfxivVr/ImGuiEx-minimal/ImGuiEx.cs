using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using ECommons.Schedulers;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ECommons.ImGuiMethods;

public static unsafe partial class ImGuiEx
{
    #region CheckBox
    /// <summary>
    /// Draws a button that acts like a checkbox.
    /// </summary>
    /// <param name="name">Button text</param>
    /// <param name="value">Value</param>
    /// <param name="smallButton">Whether button should be small</param>
    /// <returns>true when clicked, otherwise false</returns>
    public static bool ButtonCheckbox(string name, ref bool value, bool smallButton)
    {
        return ButtonCheckbox(name, ref value, EColor.Red, smallButton);
    }

    /// <summary>
    /// Draws a button that acts like a checkbox.
    /// </summary>
    /// <param name="name">Button text</param>
    /// <param name="value">Value</param>
    /// <param name="color">Active button color</param>
    /// <param name="smallButton">Whether button should be small</param>
    /// <returns>true when clicked, otherwise false</returns>
    public static bool ButtonCheckbox(string name, ref bool value, uint color, bool smallButton = false)
    {
        return ButtonCheckbox(name, ref value, color.ToVector4(), smallButton);
    }

    /// <summary>
    /// Draws a button that acts like a checkbox.
    /// </summary>
    /// <param name="name">Button text</param>
    /// <param name="value">Value</param>
    /// <param name="color">Active button color</param>
    /// <param name="smallButton">Whether button should be small</param>
    /// <returns>true when clicked, otherwise false</returns>
    public static bool ButtonCheckbox(string name, ref bool value, Vector4 color, bool smallButton = false)
    {
        var col = value;
        var ret = false;
        if (col)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color);
        }
        if (smallButton ? ImGui.SmallButton(name) : ImGui.Button(name))
        {
            value = !value;
            ret = true;
        }
        if (col) ImGui.PopStyleColor(3);
        return ret;
    }

    public static bool ButtonCheckbox(FontAwesomeIcon icon, ref bool value, Vector4? color = null, bool inverted = false, Vector2? size = null)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        var ret = ButtonCheckbox(icon.ToIconString(), ref value, color, inverted, size);
        ImGui.PopFont();
        return ret;
    }

    public static bool ButtonCheckbox(string name, ref bool value, Vector4? color = null, bool inverted = false, Vector2? size = null, bool noColor = false)
    {
        var ret = false;
        color ??= EColor.Green;
        var col = !noColor && (!inverted ? value : !value);
        if (col)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, color.Value);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, color.Value);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color.Value);
        }
        if ((size == null) ? ImGui.Button(name) : ImGui.Button(name, size.Value))
        {
            value = !value;
            ret = true;
        }
        if (col) ImGui.PopStyleColor(3);
        return ret;
    }

    /// <summary>
    /// Checkbox that adds/removes a value from the collection. Displays check mark when element is present in a collection, and doesn't displays checkmark when element is not present.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="label"></param>
    /// <param name="value">A value to add/remove</param>
    /// <param name="collection">A collection that will be modified</param>
    /// <param name="inverted">Whether to invert checkbox.</param>
    /// <param name="delayedOperation">When set to true, will schedule the change in next framework update. Useful when you want to modify a collection while iterating over it.</param>
    /// <returns></returns>
    public static bool CollectionCheckbox<T>(string label, T value, ICollection<T> collection, bool inverted = false, bool delayedOperation = false)
    {
        bool Draw(ref bool x) => ImGui.Checkbox(label, ref x);
        return CollectionCore(Draw, value, collection, inverted, delayedOperation);
    }

    public delegate bool CollectionCoreDelegate(ref bool contains);
    public static bool CollectionCore<T>(CollectionCoreDelegate draw, T value, ICollection<T> collection, bool inverted = false, bool delayedOperation = false)
    {
        var x = collection.Contains(value);
        if (inverted) x = !x;
        if (draw(ref x))
        {
            Execute(delegate
            {
                if (inverted) x = !x;
                if (x)
                {
                    collection.Add(value);
                }
                else
                {
                    while (collection.Contains(value))
                    {
                        if (!collection.Remove(value)) break;
                    }
                }
            }, delayedOperation);
            return true;
        }
        return false;
    }

    #endregion

    #region IconButton
    public static bool IconButton(FontAwesomeIcon icon, string id = "ECommonsButton", Vector2 size = default, bool enabled = true)
    {
        return IconButton(icon.ToIconString(), id, size, enabled);
    }

    public static bool IconButton(string icon, string id = "ECommonsButton", Vector2 size = default, bool enabled = true)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        if (!enabled) ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.6f);
        var result = ImGui.Button($"{icon}##{icon}-{id}", size) && enabled;
        if (!enabled) ImGui.PopStyleVar();
        ImGui.PopFont();
        return result;
    }
    #endregion

    private static Dictionary<string, float> InputWithRightButtonsAreaValues = [];
    public static void InputWithRightButtonsArea(Action inputAction, Action rightAction) => InputWithRightButtonsArea(ECommons.GenericHelpers.GetCallStackID(), inputAction, rightAction);
    /// <summary>
    /// Convenient way to display stretched input with button or other elements on it's right side.
    /// </summary>
    /// <param name="id">Unique ID</param>
    /// <param name="inputAction">A single element that accepts transformation by ImGui.SetNextItemWidth method</param>
    /// <param name="rightAction">A line of elements on the right side. Can contain multiple elements but only one line.</param>
    public static void InputWithRightButtonsArea(string id, Action inputAction, Action rightAction)
    {
        if (InputWithRightButtonsAreaValues.ContainsKey(id))
        {
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - InputWithRightButtonsAreaValues[id]);
        }
        inputAction();
        ImGui.SameLine();
        var cur1 = ImGui.GetCursorPosX();
        rightAction();
        ImGui.SameLine(0, 0);
        InputWithRightButtonsAreaValues[id] = ImGui.GetCursorPosX() - cur1 + ImGui.GetStyle().ItemSpacing.X;
        ImGui.Dummy(Vector2.Zero);
    }

    #region InfoMarker
    ///<inheritdoc cref="ImGuiEx.InfoMarker(string, Vector4?, string, bool, bool)"/>
    public static void HelpMarker(string helpText, Vector4? color = null, string symbolOverride = null, bool sameLine = true, bool preserveCursor = false) => InfoMarker(helpText, color, symbolOverride, sameLine, preserveCursor);

    /// <summary>
    /// <see cref="ImGuiComponents.HelpMarker(string)"/> but with more options
    /// </summary>
    /// <param name="helpText"></param>
    /// <param name="color"></param>
    /// <param name="symbolOverride"></param>
    /// <param name="sameLine">Whether to call SameLine before drawing marker</param>
    public static void InfoMarker(string helpText, Vector4? color = null, string symbolOverride = null, bool sameLine = true, bool preserveCursor = false)
    {
        if (preserveCursor && sameLine) ImGui.SameLine(0, 0);
        else if (sameLine) ImGui.SameLine();
        var cursor = ImGui.GetCursorPos();
        ImGui.PushFont(UiBuilder.IconFont);
        if (preserveCursor)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() - ImGui.CalcTextSize(symbolOverride ?? FontAwesomeIcon.InfoCircle.ToIconString()).X);
        }
        Text(color ?? ImGuiColors.DalamudGrey3, symbolOverride ?? FontAwesomeIcon.InfoCircle.ToIconString());
        ImGui.PopFont();
        if (preserveCursor)
        {
            ImGui.SetCursorPos(cursor);
        }
        if (helpText != null && ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
            ImGui.TextUnformatted(helpText);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }
    #endregion


    #region Keys
    public static bool Ctrl => ImGui.GetIO().KeyCtrl;
    public static bool Alt => ImGui.GetIO().KeyAlt;
    public static bool Shift => ImGui.GetIO().KeyShift;
    #endregion

    #region Misc

    /// <summary>
    /// Converts RGB color to <see cref="Vector4"/> for ImGui
    /// </summary>
    /// <param name="col">Color in format 0xRRGGBB</param>
    /// <param name="alpha">Optional transparency value between 0 and 1</param>
    /// <returns>Color in <see cref="Vector4"/> format ready to be used with <see cref="ImGui"/> functions</returns>
    public static Vector4 Vector4FromRGB(this uint col, float alpha = 1.0f)
    {
        var bytes = (byte*)&col;
        return new Vector4((float)bytes[2] / 255f, (float)bytes[1] / 255f, (float)bytes[0] / 255f, alpha);
    }

    /// <summary>
    /// Sets next item width to <see cref="ImGui.GetContentRegionAvail"/>
    /// </summary>
    /// <param name="mod">Extra pixels to add</param>
    public static void SetNextItemFullWidth(int mod = 0)
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X + mod);
    }

    public static void SetNextItemWidthScaled(float width)
    {
        ImGui.SetNextItemWidth(width.Scale());
    }

    private static void Execute(Action a, bool isDelayed)
    {
        if(isDelayed)
        {
            new TickScheduler(a);
        }
        else
        {
            a();
        }
    }
    #endregion

    #region RightFloat
    private static Dictionary<string, float> RightFloatWidthCache = [];

    /// <summary>
    /// Draws a line on the right side of the window.
    /// </summary>
    /// <param name="id">Unique ID of a line.</param>
    /// <param name="drawAction">Line draw action. You can only use one line in one action.</param>
    public static void RightFloat(string id, Action drawAction) => RightFloat(id, drawAction, out _);
    /// <summary>
    /// Draws a line on the right side of the window.
    /// </summary>
    /// <param name="id">Unique ID of a line.</param>
    /// <param name="drawAction">Line draw action. You can only use one line in one action.</param>
    /// <param name="width">Calculated width of your line.</param>
    /// <param name="contentRegionAvailX">Override content region avail if needed</param>
    public static void RightFloat(string id, Action drawAction, out float width, float? contentRegionAvailX = null)
    {
        if (RightFloatWidthCache.TryGetValue(id, out var value))
        {
            contentRegionAvailX ??= ImGui.GetContentRegionAvail().X;
            var cur = ImGui.GetCursorPos();
            ImGui.SetCursorPosX(cur.X + contentRegionAvailX.Value - value);
            DrawAndStore();
            ImGui.SetCursorPos(cur);
        }
        else
        {
            DrawAndStore();
        }
        width = RightFloatWidthCache[id];
        void DrawAndStore()
        {
            var pos1 = ImGui.GetCursorPosX();
            drawAction();
            ImGui.SameLine(0, 0);
            var pos2 = ImGui.GetCursorPosX();
            RightFloatWidthCache[id] = pos2 - pos1;
        }
    }
    #endregion

    #region ToolTips
    /// <summary>
    /// Displays tooltip if the item is hovered
    /// </summary>
    /// <param name="s"></param>
    public static void Tooltip(string s)
    {
        if (ImGui.IsItemHovered())
        {
            SetTooltip(s);
        }
    }

    /// <summary>
    /// Displays tooltip with wrapped text.
    /// </summary>
    /// <param name="text"></param>
    public static void SetTooltip(string text) => SetTooltip(null, text);

    /// <summary>
    /// Displays tooltip with wrapped text.
    /// </summary>
    /// <param name="col"></param>
    /// <param name="text"></param>
    public static void SetTooltip(Vector4? col, string text)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
        ImGuiEx.Text(col, text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }
    #endregion

    #region Spacing
    public static void Spacing() => Spacing(null);

    [Obsolete("Use ImGuiEx.Spacing(Vector2, bool) instead")]
    public static void Spacing(float pix = 10f, bool accountForScale = true)
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (accountForScale ? pix : pix.Scale()));
    }

    public static void Spacing(Vector2? size = null, bool accountForScale = true)
    {
        size ??= new Vector2(10f);

        if (accountForScale)
            size = size.Scale();

        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + size!.Value.X);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + size!.Value.Y);
    }
    #endregion

    #region TreeNode
    ///<inheritdoc cref="TreeNode(Vector4?, string, ImGuiTreeNodeFlags)"/>
    public static bool TreeNode(string name, ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.SpanFullWidth) => TreeNode(null, name, flags);

    /// <summary>
    /// Just like <see cref="ImGui.TreeNode"/> but with color option and that spans full width by default.
    /// </summary>
    /// <param name="color"></param>
    /// <param name="name"></param>
    /// <param name="flags"></param>
    /// <returns></returns>
    public static bool TreeNode(Vector4? color, string name, ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.SpanFullWidth)
    {
        flags |= ImGuiTreeNodeFlags.SpanFullWidth;
        if (color != null) ImGui.PushStyleColor(ImGuiCol.Text, color.Value);
        var ret = ImGui.TreeNodeEx(name, flags);
        if (color != null) ImGui.PopStyleColor();
        return ret;
    }
    #endregion

    #region Text
    public static void Text(string s)
    {
        ImGui.TextUnformatted(s);
    }

    public static void Text(Vector4? col, string text)
    {
        if (col == null) Text(text);
        else Text(col.Value, text);
    }

    public static void Text(Vector4 col, string s)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, col);
        ImGui.TextUnformatted(s);
        ImGui.PopStyleColor();
    }
    #endregion

}

public static unsafe partial class GenericHelpers
{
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

public static class GradientColor
{
    public static Vector4 Get(Vector4 start, Vector4 end, int Milliseconds = 1000)
    {
        var delta = (end - start) / (int)Milliseconds;
        var time = Environment.TickCount64 % (Milliseconds * 2);
        if (time < Milliseconds)
        {
            return start + delta * (float)(time % Milliseconds);
        }
        else
        {
            return end - delta * ((float)(time % Milliseconds));
        }
    }

    public static bool IsColorInRange(Vector4 testedColor, Vector4 start, Vector4 end, float tolerance = 0.1f)
    {
        return Test(testedColor.X, start.X, end.X)
            && Test(testedColor.Y, start.Y, end.Y)
            && Test(testedColor.Z, start.Z, end.Z)
            && Test(testedColor.W, start.W, end.W);
        bool Test(float tested, float a1, float a2)
        {
            var min = MathF.Min(a1, a2) - tolerance;
            var max = MathF.Max(a1, a2) + tolerance;
            return tested >= min && tested <= max;
        }
    }
}

