using Dalamud.Bindings.ImGui;
using OtterGuiInternal.Structs;
using OtterGuiInternal.Utility;
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

namespace OtterGuiInternal;

public enum ImGuiId : uint
{ }


public static unsafe class ImGuiInternal
{
    /// <summary> Make an area behave like a button. </summary>
    /// <param name="boundingBox"> The areas bounding box. </param>
    /// <param name="id"> The unique ID of the button. </param>
    /// <param name="hovered"> Returns whether the button is hovered. </param>
    /// <param name="held"> Returns whether the button is hovered and one of the mouse buttons denoted by the flags is held down on it. </param>
    /// <param name="flags"> Misc. flags that control the button behavior. </param>
    /// <returns> Whether the button was clicked this frame. </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ButtonBehavior(ImRect boundingBox, ImGuiId id, out bool hovered, out bool held, ImGuiButtonFlags flags = 0)
    {
        hovered = false;
        held = false;
        return ImGuiP.ButtonBehavior(boundingBox, (uint)id, ref hovered, ref held, flags);
    }

    /// <summary> Obtain a wrapped pointer to the current window. </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImGuiWindowPtr GetCurrentWindow()
    {
        return ImGuiP.GetCurrentWindow();
    }

    /// <summary> Add an item to the item stack for clipping and interaction. </summary>
    /// <param name="boundingBox"> The bounding box of the item, for things like e.g. hover. </param>
    /// <param name="id"> The unique ID of the item. </param>
    /// <param name="flags"> Additional flags. </param>
    /// <returns> Whether the item could be added successfully. </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ItemAdd(ImRect boundingBox, ImGuiId id, ImGuiItemFlags flags = 0)
    {
        return ImGuiP.ItemAdd(boundingBox, (uint)id, null, flags);
    }

    /// <summary> Specify the size of the next item to add. Advances the cursor for that size. </summary>
    /// <param name="boundingBox"> The bounding box of the item. </param>
    /// <param name="textBaseLineY"> Usually FramePadding.Y, or negative to automatically compute. </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ItemSize(ImRect boundingBox, float textBaseLineY = -1f)
    {
        ImGuiP.ItemSize(boundingBox, textBaseLineY);
    }

    /// <summary> Specify the size of the next item to add. Advances the cursor for that size. </summary>
    /// <param name="size"> The size of the item. </param>
    /// <param name="textBaseLineY"> Usually FramePadding.Y, or negative to automatically compute. </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ItemSize(Vector2 size, float textBaseLineY = -1f)
    {
        ImGuiP.ItemSize(size, textBaseLineY);
    }

    /// <summary> Render a navigation highlight for things like drag & drop I assume. </summary>
    /// <param name="boundingBox"> The bounding box of the object. </param>
    /// <param name="id"> The unique ID of the object. </param>
    /// <param name="flags"> Misc. flags. </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RenderNavHighlight(ImRect boundingBox, ImGuiId id, ImGuiNavHighlightFlags flags = 0)
    {
        ImGuiP.RenderNavHighlight(boundingBox, (uint)id, flags);
    }

    /// <summary> Render a general frame. </summary>
    /// <param name="min"> One corner of the frame.  </param>
    /// <param name="max"> The other corner of the frame.  </param>
    /// <param name="fillColor"> The color to fill the frame with. </param>
    /// <param name="border"> Whether to add borders. The border size is taken from the style. </param>
    /// <param name="rounding"> How strongly to round the frame. </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RenderFrame(Vector2 min, Vector2 max, uint fillColor, bool border = true, float rounding = 0f)
    {
        ImGuiP.RenderFrame(min, max, fillColor, border, rounding);
    }

    /// <summary> Render text while clipping parts of it. </summary>
    /// <param name="drawList"> The draw list to render in. </param>
    /// <param name="box"> The rectangle to render the text in, using <paramref name="align"/> to position it. </param>
    /// <param name="text"> The text to render. </param>
    /// <param name="align"> The alignment of the text inside the rectangle. </param>
    /// <param name="knownTextSize"> The render-size of the text if computed beforehand. </param>
    /// <param name="clipRect"> A separate rectangle to clip the text to, defaulting to <paramref name="box"/>. </param>
    /// <param name="scanText"> Whether to scan the text for 0-bytes or label-denoting ## before rendering. </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RenderTextClipped(ImDrawListPtr drawList, ImRect box, ReadOnlySpan<char> text, Vector2 align, Vector2 knownTextSize,
        ImRect clipRect, bool scanText)
    {
        RenderTextClippedExInternal(drawList, box.Min, box.Max, text, &knownTextSize, align, clipRect, scanText);
    }

    [SkipLocalsInit]
    private static void RenderTextClippedExInternal(ImDrawList* drawList, ImVec2 posMin, ImVec2 posMax, ReadOnlySpan<char> text,
        Vector2* textSizeIfKnown, ImVec2 align, ImRect clipRect, bool scanText)
    {
        var (visibleEnd, _, _) = scanText ? StringHelpers.SplitStringWithNull(text) : (text.Length, 0, 0);
        if (visibleEnd == 0)
            return;

        var bytes = visibleEnd * 2 > StringHelpers.MaxStackAlloc ? new byte[visibleEnd * 2] : stackalloc byte[visibleEnd * 2];
        var numBytes = Encoding.UTF8.GetBytes(text[..visibleEnd], bytes);
        ImGuiP.RenderTextClippedEx(drawList, posMin, posMax, bytes[..numBytes], *textSizeIfKnown, align, clipRect);
    }
}
