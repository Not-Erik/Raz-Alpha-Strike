using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlphaStrike.Battlefield
{
    internal static class EditorHistoryInput
    {
        internal static bool Typing
        {
            get
            {
                // A dismissed popup can remain selected after Unity destroys its native object.
                var events = EventSystem.current;
                if (events == null) return false;
                var selected = events.currentSelectedGameObject;
                return selected != null && selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused;
            }
        }

        internal static bool TryRead(out bool redo, bool mouseButtons = false)
        {
            redo = false;
            if (Typing) return false;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed && !keyboard.shiftKey.isPressed)
            {
                if (keyboard.zKey.wasPressedThisFrame) return true;
                if (keyboard.yKey.wasPressedThisFrame) return redo = true;
            }
            var mouse = mouseButtons ? Mouse.current : null;
            if (mouse == null || mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed) return false;
            if (mouse.backButton.wasPressedThisFrame) return true;
            return redo = mouse.forwardButton.wasPressedThisFrame;
        }
    }

    internal sealed class EditorCommands
    {
        private const int Limit = 24;
        private readonly List<(Action Undo, Action Redo)> undo = new(), redo = new();
        internal bool CanUndo => undo.Count > 0;
        internal bool CanRedo => redo.Count > 0;

        internal void Record(Action previous, Action next)
        {
            undo.Add((previous, next));
            if (undo.Count > Limit) undo.RemoveAt(0);
            redo.Clear();
        }

        internal bool Step(bool forward)
        {
            var source = forward ? redo : undo;
            if (source.Count == 0) return false;
            var edit = source[^1];
            (forward ? edit.Redo : edit.Undo)();
            source.RemoveAt(source.Count - 1);
            (forward ? undo : redo).Add(edit);
            return true;
        }

        internal void Clear() { undo.Clear(); redo.Clear(); }
    }

    internal sealed class EditorHistory<T>
    {
        private const int Limit = 24;
        private readonly List<(T Before, T After)> undo = new(), redo = new();
        private readonly Func<T, T, bool> same;
        private T current;
        private bool tracking;

        internal EditorHistory(Func<T, T, bool> equivalent = null) =>
            same = equivalent ?? EqualityComparer<T>.Default.Equals;

        internal bool CanUndo => undo.Count > 0;
        internal bool CanRedo => redo.Count > 0;

        internal void Reset(T value)
        {
            undo.Clear();
            redo.Clear();
            current = value;
            tracking = true;
        }

        internal void Sync(T value)
        {
            current = value;
            tracking = true;
        }

        internal void Record(T value)
        {
            if (!tracking) { Reset(value); return; }
            if (same(current, value)) return;
            undo.Add((current, value));
            if (undo.Count > Limit) undo.RemoveAt(0);
            redo.Clear();
            current = value;
        }

        internal bool Step(bool forward, Func<T, bool> apply)
        {
            var source = forward ? redo : undo;
            if (source.Count == 0) return false;
            var edit = source[^1];
            var destination = forward ? edit.After : edit.Before;
            if (!apply(destination)) return false;
            (forward ? undo : redo).Add(edit);
            current = destination;
            source.RemoveAt(source.Count - 1);
            return true;
        }
    }
}
