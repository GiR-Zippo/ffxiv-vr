using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using FfxivVR;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ECommons.ImGuiMethods;

public static class ImGuiDragDrop
{
    // TODO: review
    // can now pass refs with Unsafe.AsRef

    public static unsafe void SetDragDropPayload<T>(string type, T data, ImGuiCond cond = 0)
    where T : struct
    {
        var span = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref data, 1));
        ImGui.SetDragDropPayload(type, span, cond);
    }

    public static unsafe bool AcceptDragDropPayload<T>(string type, out T payload, ImGuiDragDropFlags flags = ImGuiDragDropFlags.None)
    where T : struct
    {
        ImGuiPayload* pload = ImGui.AcceptDragDropPayload(type, flags);
        payload = (pload != null) ? Unsafe.Read<T>(pload->Data) : default;
        return pload != null;
    }

    public static unsafe void SetDragDropPayload(string type, string data, ImGuiCond cond = 0)
    {
        Span<byte> utf8Bytes = stackalloc byte[Encoding.UTF8.GetByteCount(data)];
        Encoding.UTF8.GetBytes(data, utf8Bytes);
        ReadOnlySpan<byte> span = utf8Bytes;
        ImGui.SetDragDropPayload(type, span, cond);
    }

    public static unsafe bool AcceptDragDropPayload(string type, out string payload, ImGuiDragDropFlags flags = ImGuiDragDropFlags.None)
    {
        ImGuiPayload* pload = ImGui.AcceptDragDropPayload(type, flags);
        payload = (pload != null) ? Encoding.Default.GetString((byte*)pload->Data, pload->DataSize) : null;
        return pload != null;
    }
}


public static unsafe partial class ImGuiEx
{
    public class RealtimeDragDrop<T>
    {
        public RealtimeDragDrop(string dragDropId, Func<T, string> getUniqueId, bool smallButton = false)
        {
            DragDropID = dragDropId;
            GetUniqueId = getUniqueId;
            Small = smallButton;
        }

        private List<(Vector2 RowPos, Vector2 ButtonPos, Action BeginDraw, Action AcceptDraw)> MoveCommands = [];
        private Vector2 InitialDragDropCurpos;
        private Vector2 ButtonDragDropCurpos;
        private string DragDropID;
        private string? CurrentDrag = null;
        private Func<T, string> GetUniqueId;
        private bool Small = false;

        /// <summary>
        /// Step 1. Call this before table begins.
        /// </summary>
        public void Begin()
        {
            MoveCommands.Clear();
        }

        /// <summary>
        /// Step 2. Call this in the beginning of table's row (first column). This function just stores cursor.
        /// </summary>
        public void NextRow()
        {
            InitialDragDropCurpos = ImGui.GetCursorPos();
        }

        /// <summary>
        /// Step 3. Call this where you want your button be.
        /// </summary>
        /// <param name="item"></param>
        /// <param name="list"></param>
        /// <param name="targetPosition"></param>
        public void DrawButtonDummy(T item, IList<T> list, int targetPosition)
        {
            void executeMove(string x)
            {
                GenericHelpers.MoveItemToPosition<T>(list, (s) => GetUniqueId(s) == x, targetPosition);
            }
            DrawButtonDummy(GetUniqueId(item), executeMove);
        }

        /// <inheritdoc cref="DrawButtonDummy(T, IList{T}, int)"/>
        public void DrawButtonDummy(string uniqueId, IList<T> list, int targetPosition)
        {
            void executeMove(string x)
            {
                GenericHelpers.MoveItemToPosition<T>(list, (s) => GetUniqueId(s) == x, targetPosition);
            }
            DrawButtonDummy(uniqueId, executeMove);
        }

        /// <inheritdoc cref="DrawButtonDummy(T, IList{T}, int)"/>
        public void DrawButtonDummy(string uniqueId, Action<string> onAcceptDragDropPayload)
        {
            ImGui.PushFont(UiBuilder.IconFont);
            ButtonDragDropCurpos = ImGui.GetCursorPos();
            var size = ImGuiHelpers.GetButtonSize(FontAwesomeIcon.ArrowsUpDownLeftRight.ToIconString());
            if (Small) size = size with { Y = ImGui.CalcTextSize(FontAwesomeIcon.ArrowsUpDownLeftRight.ToIconString()).Y };
            ImGui.Dummy(size);
            ImGui.PopFont();
            EndRow(uniqueId, onAcceptDragDropPayload);
        }

        public uint HighlightColor => GradientColor.Get(EColor.Green, EColor.Green with { W = EColor.Green.W / 4 }, 500).ToUint();

        /// <summary>
        /// Call this after calling TableNextRow to color the row that is being moved. Not mandatory.
        /// </summary>
        /// <param name="uniqueId"></param>
        /// <param name="setColor"></param>
        /// <returns>Whether row was colored</returns>
        public bool SetRowColor(string uniqueId, bool setColor = true)
        {
            var ret = false;
            if (CurrentDrag == uniqueId)
            {
                if (setColor)
                {
                    var col = HighlightColor;
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, col);
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, col);
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, col);
                }
                ret = true;
            }
            return ret;
        }

        /// <inheritdoc cref="SetRowColor(string, bool)"/>
        public bool SetRowColor(T element, bool setColor = true)
        {
            return SetRowColor(GetUniqueId(element), setColor);
        }

        private void EndRow(string uniqueId, Action<string> onAcceptDragDropPayload)
        {
            MoveCommands.Add((InitialDragDropCurpos, ButtonDragDropCurpos, sourceAction, targetAction));

            void sourceAction()
            {
                ImGui.PushFont(UiBuilder.IconFont);
                var btxt = $"{FontAwesomeIcon.ArrowsUpDownLeftRight.ToIconString()}##{DragDropID}Move{uniqueId}";
                if (Small)
                {
                    ImGui.SmallButton(btxt);
                }
                else
                {
                    ImGui.Button(btxt);
                }
                ImGui.PopFont();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
                }
                if (ImGui.BeginDragDropSource(ImGuiDragDropFlags.SourceNoPreviewTooltip))
                {
                    ImGuiDragDrop.SetDragDropPayload(DragDropID, uniqueId);
                    CurrentDrag = uniqueId;
                    Plugin.EarlyLogger.Verbose($"DragDropSource = {uniqueId}");
                    ImGui.EndDragDropSource();
                }
                else if (CurrentDrag == uniqueId)
                {
                    Plugin.EarlyLogger.Verbose($"Current drag reset!");
                    CurrentDrag = null;
                }
            }

            void targetAction()
            {
                if (ImGui.BeginDragDropTarget())
                {
                    if (ImGuiDragDrop.AcceptDragDropPayload(DragDropID, out var payload, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect))
                    {
                        onAcceptDragDropPayload(payload);
                    }
                    ImGui.EndDragDropTarget();
                }
            }
        }

        public bool AcceptPayload([NotNullWhen(true)] out string? uniqueId, ImGuiDragDropFlags flags = ImGuiDragDropFlags.None)
        {
            uniqueId = null;
            if (ImGui.BeginDragDropTarget())
            {
                if (ImGuiDragDrop.AcceptDragDropPayload(DragDropID, out var payload, flags))
                {
                    uniqueId = payload;
                }
                ImGui.EndDragDropTarget();
            }
            return uniqueId != null;
        }

        /// <summary>
        /// Step 4. Call this outside of the table.
        /// </summary>
        /// <param name="numRows">How many lines is in your biggest row.</param>
        public void End(int numRows = 1)
        {
            var cur = ImGui.GetCursorPos();
            foreach (var x in MoveCommands)
            {
                ImGui.SetCursorPos(x.ButtonPos);
                x.BeginDraw();
                x.AcceptDraw();
                ImGui.SetCursorPos(x.RowPos);
                var height = ImGui.GetFrameHeight() * numRows + ImGui.GetStyle().ItemInnerSpacing.Y - numRows;
                ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, height));
                x.AcceptDraw();
            }
            ImGui.SetCursorPos(cur);
        }
    }
}
