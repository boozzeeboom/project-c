using System.Collections.Generic;
using ProjectCCloudyNavigator.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator.UI
{
    public sealed partial class CnRelGraphView
    {
        private const float NoteWidth = 188f;
        private const float NoteHeight = 164f;
        private const float FoldWidth = 44f;
        private const float FoldHeight = 42f;

        private readonly CnRelNotesStore _notes;
        private readonly VisualElement _cableLayer;
        private readonly VisualElement _noteLayer;
        private readonly List<(CnRelNote Note, VisualElement View)> _noteViews = new();
        private string _draggedNote;

        private void RebuildNotes()
        {
            _noteLayer.Clear();
            _noteViews.Clear();
            _draggedNote = null;
            foreach (var note in _notes.Notes)
            {
                if (!InScope(note)) continue;
                var view = BuildNote(note);
                _noteLayer.Add(view);
                _noteViews.Add((note, view));
            }
            _noteChoicesDirty = false;
            _toggleNotes.text = "Стикеры · " + VisibleNoteCount();
            LayoutNotes();
        }

        private void AddNote()
        {
            var size = CanvasSize();
            float step = _notes.Count % 4 * 18f;
            var at = size * 0.5f + new Vector2(-NoteWidth * 0.5f + step, -NoteHeight * 0.5f + step);
            _notes.Add(at.x, at.y, _selected);
            RebuildNotes();
            ShowNotes(true);
        }

        /// <summary>
        /// Заметка принадлежит экрану, на котором создана (фокус графа). Старые заметки без scope —
        /// общие: они созданы до привязки и их нельзя терять.
        /// </summary>
        private bool InScope(CnRelNote note) =>
            note != null && (string.IsNullOrEmpty(note.scope) || note.scope == _selected);

        private int VisibleNoteCount()
        {
            int count = 0;
            foreach (var note in _notes.Notes)
                if (InScope(note)) count++;
            return count;
        }

        private VisualElement BuildNote(CnRelNote note)
        {
            if (note.collapsed)
            {
                var fold = new Button(() => SetCollapsed(note, false));
                fold.AddToClassList("cn-relg__note");
                fold.AddToClassList("is-min");
                fold.Add(new CnNoteFold());
                var text = note.text ?? string.Empty;
                _tip?.Hover(fold, () => CnTipCard.Make("Заметка", text.Length > 90 ? text.Substring(0, 90) + "…" : text)
                    .Foot("Клик — развернуть"));
                return fold;
            }

            var view = CnStyle.Box("cn-relg__note");
            view.AddToClassList("cn-hit");
            view.Add(CnStyle.Deco("cn-relg__note-hair"));
            var handle = CnStyle.Label("ЗАМЕТКА   ·   ПЕРЕТАЩИТЬ", "cn-relg__note-k");
            handle.pickingMode = PickingMode.Position;
            view.Add(handle);

            var textField = new TextField { multiline = true, value = note.text ?? string.Empty };
            textField.AddToClassList("cn-relg__note-in");
            ApplyFieldFont(textField);
            textField.RegisterValueChangedCallback(evt => _notes.SetText(note.id, evt.newValue));
            view.Add(textField);

            var jack = CnStyle.Label("≡  СВЯЗАТЬ С УЗЛОМ", "cn-note-jack");
            jack.AddToClassList("cn-hit");
            jack.AddManipulator(new CnPortDrag(_canvas, _attachPorts, "Связать заметку", port =>
            {
                if (port.userData is not string key || !_byKey.TryGetValue(key, out var node) || node.kind >= 2) return;
                _notes.Attach(note.id, key);
                RebuildNotes();
            }));
            view.Add(jack);
            view.Add(AttachField(note));

            var actions = CnStyle.Row("cn-relg__note-acts");
            actions.Add(CnStyle.Control("Свернуть", "cn-note-action", () => SetCollapsed(note, true)));
            actions.Add(CnStyle.Control("Удалить", "cn-note-action", () =>
            {
                _notes.Delete(note.id);
                RebuildNotes();
            }));
            view.Add(actions);
            DragNote(handle, view, note);
            return view;
        }

        private void SetCollapsed(CnRelNote note, bool collapsed)
        {
            _notes.SetCollapsed(note.id, collapsed);
            RebuildNotes();
        }

        private VisualElement AttachField(CnRelNote note)
        {
            var candidates = new List<CnGraphNode>(_byKey.Values);
            candidates.Sort(CompareNodes);
            var choices = new List<string>(candidates.Count + 1) { "Без привязки" };
            var keys = new List<string>(candidates.Count + 1) { null };
            int selected = 0;
            foreach (var node in candidates)
            {
                if (node.kind == 2) continue;
                if (note.attach == node.key) selected = choices.Count;
                choices.Add(DisplayName(node) + " · " + KindNames[node.kind]);
                keys.Add(node.key);
            }

            if (!string.IsNullOrEmpty(note.attach) && selected == 0)
            {
                selected = choices.Count;
                choices.Add("Запись вне указателя");
                keys.Add(note.attach);
            }

            var field = new DropdownField(null, choices, selected);
            field.AddToClassList("cn-relg__note-sel");
            ApplyFieldFont(field);
            field.RegisterValueChangedCallback(_ =>
            {
                int index = Mathf.Clamp(field.index, 0, keys.Count - 1);
                _notes.Attach(note.id, keys[index]);
                _cableLayer.MarkDirtyRepaint();
            });
            return field;
        }

        private void DragNote(VisualElement handle, VisualElement view, CnRelNote note)
        {
            int pointer = -1;
            Vector2 start = default;
            Vector2 origin = default;
            bool moved = false;

            void Stop(int pointerId, bool commit)
            {
                if (pointer != pointerId || pointer < 0) return;
                pointer = -1;
                _draggedNote = null;
                if (moved)
                {
                    var at = NotePosition(view);
                    if (commit) _notes.SetPos(note.id, at.x, at.y);
                    else PlaceNote(view, origin, false);
                    _cableLayer.MarkDirtyRepaint();
                }
                if (handle.HasPointerCapture(pointerId)) handle.ReleasePointer(pointerId);
            }

            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || _draggedNote != null) return;
                evt.StopPropagation();
                pointer = evt.pointerId;
                moved = false;
                start = evt.position;
                origin = NotePosition(view);
                _draggedNote = note.id;
                handle.CapturePointer(pointer);
            });
            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (pointer != evt.pointerId || pointer < 0) return;
                var delta = (Vector2)evt.position - start;
                if (!moved && delta.sqrMagnitude < 9f) return;
                moved = true;
                PlaceNote(view, origin + delta, false);
                _cableLayer.MarkDirtyRepaint();
            });
            handle.RegisterCallback<PointerUpEvent>(evt => { if (evt.button == 0) Stop(evt.pointerId, true); });
            handle.RegisterCallback<PointerCancelEvent>(evt => Stop(evt.pointerId, false));
            handle.RegisterCallback<PointerCaptureOutEvent>(evt => Stop(evt.pointerId, false));
            handle.RegisterCallback<DetachFromPanelEvent>(_ => Stop(pointer, false));
        }

        private void LayoutNotes()
        {
            foreach (var (note, view) in _noteViews)
                if (note.id != _draggedNote) PlaceNote(view, new Vector2(note.x, note.y), note.collapsed);
            _cableLayer.MarkDirtyRepaint();
        }

        private void PlaceNote(VisualElement view, Vector2 at, bool folded)
        {
            var size = CanvasSize();
            view.style.left = Mathf.Clamp(at.x, 0f, Mathf.Max(0f, size.x - (folded ? FoldWidth : NoteWidth)));
            view.style.top = Mathf.Clamp(at.y, 0f, Mathf.Max(0f, size.y - (folded ? FoldHeight : NoteHeight)));
        }

        private static Vector2 NotePosition(VisualElement view) => new(view.style.left.value.value, view.style.top.value.value);

        private void OnGenerateCables(MeshGenerationContext context)
        {
            if (!_showNotes) return;
            var painter = context.painter2D;
            painter.strokeColor = new Color32(229, 186, 123, 155);
            painter.lineWidth = 1.25f;
            painter.lineCap = LineCap.Round;
            foreach (var (note, view) in _noteViews)
            {
                if (string.IsNullOrEmpty(note.attach) || !_rects.TryGetValue(note.attach, out var target)) continue;
                var center = _offset + target.center * (_fit * _zoom);
                var from = NotePosition(view) + (note.collapsed ? new Vector2(FoldWidth, FoldHeight) : new Vector2(NoteWidth, 30f)) * 0.5f;
                var delta = (from - center) / (_fit * _zoom);
                var to = delta.sqrMagnitude > 1f ? _offset + Port(target, delta) * (_fit * _zoom) : center;
                var control = (from + to) * 0.5f + Vector2.up * Mathf.Min(Vector2.Distance(from, to) * 0.12f, 28f);
                DrawCurve(painter, from, control, to);
            }
        }

        private static void ApplyFieldFont(VisualElement field)
        {
            CnStyle.ApplyFont(field);
            var input = field.Q(className: "unity-base-field__input");
            if (input != null) CnStyle.ApplyFont(input);
        }
    }
}
