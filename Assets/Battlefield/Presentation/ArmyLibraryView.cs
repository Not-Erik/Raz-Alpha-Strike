using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyLibraryView
    {
        private readonly ArmyLibrary library;
        private readonly Func<string> draftName;
        private readonly Action<string> save, create;
        private readonly Action<ArmyLibrary.Entry, ArmyFile> load;
        private readonly Action<ArmyLibrary.Entry, ArmyLibrary.Entry?> entryChanged;
        private readonly RectTransform root, panel, header, prompt;
        private readonly HudText heading, promptTitle, status;
        private readonly TMP_InputField input;
        private readonly BrowserList list;
        private readonly Button back, confirm, cancel;
        private readonly Button[] draftButtons, libraryButtons;
        private ArmyLibrary.Entry[] entries = Array.Empty<ArmyLibrary.Entry>();
        private ArmyLibrary.Entry? selected;
        private Action<string> pending;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;

        internal ArmyLibraryView(Transform parent, ArmyLibrary library, Func<string> draftName,
            Action<string> save, Action<string> create, Action<ArmyLibrary.Entry, ArmyFile> load,
            Action<ArmyLibrary.Entry, ArmyLibrary.Entry?> entryChanged)
        {
            this.library = library;
            this.draftName = draftName;
            this.save = save;
            this.create = create;
            this.load = load;
            this.entryChanged = entryChanged;
            root = HudWidgets.Rect(parent, "Army library overlay");
            HudWidgets.Fill(root);
            HudWidgets.Surface(root, new Color(0, 0, 0, .65f));
            panel = HudWidgets.Rect(root, "Army library");
            HudWidgets.Surface(panel, HudWidgets.Graphite);
            header = HudWidgets.Rect(panel, "Army library title bar");
            HudWidgets.Surface(header, HudWidgets.Title);
            heading = HudWidgets.Label(header, "Library heading", "Army library", 21);
            back = HudWidgets.Button(header, "Close army library", "Back", Back);
            list = new BrowserList(panel, "Saved armies", Describe, Select);

            draftButtons = new[]
            {
                HudWidgets.Button(panel, "New army draft", "New draft",
                    () => Ask("Replace this side’s draft with a new army?", "Army name", "New army", create)),
                HudWidgets.Button(panel, "Save army draft", "Save draft",
                    () => Ask("Save this side’s current draft", "Army name", draftName(), save), HudWidgets.Amber),
                HudWidgets.Button(panel, "Import army JSON", "Import JSON",
                    () => Ask("Import an army JSON file", "Absolute JSON path", "", Import, path: true))
            };
            libraryButtons = new[]
            {
                HudWidgets.Button(panel, "Load saved army", "Load", LoadSelected, HudWidgets.Amber),
                HudWidgets.Button(panel, "Rename saved army", "Rename", RenameSelected),
                HudWidgets.Button(panel, "Duplicate saved army", "Duplicate", DuplicateSelected),
                HudWidgets.Button(panel, "Export saved army", "Export JSON", ExportSelected),
                HudWidgets.Button(panel, "Delete saved army", "Delete", DeleteSelected, HudWidgets.Damage)
            };

            status = HudWidgets.Label(panel, "Army library status", "", 15);
            status.richText = false;
            status.overflowMode = TextOverflowModes.Ellipsis;
            prompt = HudWidgets.Rect(panel, "Army library confirmation");
            HudWidgets.Surface(prompt, HudWidgets.Background);
            promptTitle = HudWidgets.Label(prompt, "Library prompt", "", 16);
            promptTitle.richText = false;
            input = HudWidgets.Input(prompt, "Library value", "Army name");
            confirm = HudWidgets.Button(prompt, "Confirm library operation", "Confirm", Confirm, HudWidgets.Amber);
            cancel = HudWidgets.Button(prompt, "Cancel library operation", "Cancel", ClosePrompt);
            prompt.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        internal void Open(float w, float h, float t)
        {
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            status.text = "";
            Layout(w, h, t);
            Refresh();
        }

        internal void Layout(float w, float h, float t)
        {
            if (!IsOpen) return;
            (width, height, touch) = (w, h, Mathf.Max(44, t));
            float panelWidth = Mathf.Min(740, width - 22), panelHeight = Mathf.Min(580, height - 22);
            float inner = panelWidth - 20, headerHeight = touch + 10;
            HudWidgets.Place(panel, (width - panelWidth) / 2, (height - panelHeight) / 2, panelWidth, panelHeight);
            HudWidgets.Place(header, 0, 0, panelWidth, headerHeight);
            HudWidgets.Place(heading.rectTransform, 10, 0, panelWidth - 106, headerHeight);
            Put(back, panelWidth - 90, 5, 80);
            PutRow(draftButtons, headerHeight + 8, inner);
            PutRow(libraryButtons, panelHeight - touch * 2 - 18, inner);
            float listTop = headerHeight + touch + 16;
            HudWidgets.Place(list.Root, 10, listTop, inner, Mathf.Max(18, panelHeight - listTop - touch * 2 - 25));
            HudWidgets.Place(status.rectTransform, 10, panelHeight - touch - 10, inner, touch);
            float promptHeight = touch * 2 + 54;
            HudWidgets.Place(prompt, 10, panelHeight - promptHeight - touch - 12, inner, promptHeight);
            HudWidgets.Place(promptTitle.rectTransform, 8, 2, inner - 16, 41);
            HudWidgets.Place((RectTransform)input.transform, 8, 45, inner - 16, touch);
            Put(cancel, inner - 96, 49 + touch, 88);
            Put(confirm, inner - 192, 49 + touch, 88);
            list.Refresh();
        }

        internal void Back()
        {
            if (pending != null) ClosePrompt();
            else Close();
        }

        private void Close()
        {
            ClosePrompt();
            root.gameObject.SetActive(false);
        }

        private void Refresh(Guid? select = null)
        {
            Guid? prior = select ?? selected?.Id;
            try { entries = library.List(); }
            catch (Exception error) when (ArmyLibrary.FileError(error)) { entries = Array.Empty<ArmyLibrary.Entry>(); ShowError(error); }
            selected = null;
            foreach (var entry in entries)
                if (entry.Id == prior) { selected = entry; break; }
            if (entries.Length == 0 && status.text.Length == 0) status.text = "No saved armies.";
            list.SetCount(entries.Length, true);
            UpdateButtons();
        }

        private (string Text, Color Ink, bool Selected) Describe(int index)
        {
            var entry = entries[index];
            string label = entry.Error != null ? "Unavailable · " + entry.Id.ToString("N") :
                Array.Exists(entries, other => other.Id != entry.Id && string.Equals(other.Name, entry.Name, StringComparison.OrdinalIgnoreCase))
                    ? $"{entry.Name} · {entry.Id.ToString("N").Substring(0, 8)}" : entry.Name;
            return (label,
                entry.Error == null ? HudWidgets.Ink : HudWidgets.Damage, entry.Id == selected?.Id);
        }

        private void Select(int index)
        {
            if (pending != null) return;
            selected = entries[index];
            status.text = selected.Value.Error ?? selected.Value.Name;
            status.color = selected.Value.Error == null ? HudWidgets.Ink : HudWidgets.Damage;
            list.Refresh();
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            foreach (var button in draftButtons) button.interactable = pending == null;
            foreach (var button in libraryButtons)
                button.interactable = pending == null && selected is { } entry && entry.Error == null;
        }

        private void LoadSelected()
        {
            var entry = selected.Value;
            Ask("Replace this side’s draft with " + entry.Name + "?", null, null, _ =>
            {
                var loaded = library.Read(entry.Id);
                load(loaded.Entry, loaded.File);
                Close();
            });
        }

        private void RenameSelected()
        {
            var entry = selected.Value;
            Ask("Rename saved army", "Army name", entry.Name, value =>
            {
                var renamed = library.Rename(entry, value);
                entryChanged(entry, renamed);
                Success("Renamed " + renamed.Name + ".", renamed.Id);
            });
        }

        private void DuplicateSelected()
        {
            var entry = selected.Value;
            string label = entry.Name.Length <= 53 ? entry.Name : entry.Name.Substring(0, 53);
            Ask("Duplicate saved army", "New army name", label + " (copy)", value =>
            {
                var copy = library.Duplicate(entry, value);
                Success("Duplicated " + copy.Name + ".", copy.Id);
            });
        }

        private void Import(string path)
        {
            var imported = library.Import(path);
            Success("Imported " + imported.Name + ". Load it to review deployment eligibility.", imported.Id);
        }

        private void ExportSelected()
        {
            var entry = selected.Value;
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var path = string.IsNullOrEmpty(folder) ? "" : Path.Combine(folder, $"AlphaStrike-{entry.Id:N}.json");
            Ask("Export saved army to a new JSON file", "Absolute JSON path", path, value =>
            {
                library.Export(entry, value);
                Success("Exported " + entry.Name + ".", entry.Id);
            }, path: true);
        }

        private void DeleteSelected()
        {
            var entry = selected.Value;
            Ask("Move " + entry.Name + " to Trash?", null, null, _ =>
            {
                library.Delete(entry);
                entryChanged(entry, null);
                Success("Moved " + entry.Name + " to Trash.");
            });
        }

        private void Ask(string title, string hint, string value, Action<string> action, bool path = false)
        {
            pending = action;
            promptTitle.text = title;
            input.gameObject.SetActive(hint != null);
            ((TMP_Text)input.placeholder).text = hint ?? "";
            input.characterLimit = path ? 1024 : 60;
            input.SetTextWithoutNotify(value ?? "");
            prompt.gameObject.SetActive(true);
            UpdateButtons();
        }

        private void Confirm()
        {
            var action = pending;
            if (action == null) return;
            try
            {
                action(input.text);
                ClosePrompt();
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                ShowError(error);
            }
        }

        private void ClosePrompt()
        {
            pending = null;
            prompt.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            UpdateButtons();
        }

        internal void RefreshAfterSave(ArmyLibrary.Entry entry) => Success("Saved " + entry.Name + ".", entry.Id);
        internal void FinishNewDraft() => Close();

        private void Success(string message, Guid? id = null)
        {
            status.color = HudWidgets.Ink;
            status.text = message;
            Refresh(id);
        }

        private void ShowError(Exception error)
        {
            status.text = error.Message;
            status.color = HudWidgets.Damage;
        }

        private void PutRow(Button[] buttons, float y, float rowWidth)
        {
            const float gap = 4;
            float item = (rowWidth - gap * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++) Put(buttons[i], 10 + i * (item + gap), y, item);
        }

        private void Put(Button button, float x, float y, float w) =>
            HudWidgets.Place((RectTransform)button.transform, x, y, w, touch);
    }
}
