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
        private readonly Func<ArmyLibrary.Entry?> attached;
        private readonly Func<string, ArmyLibrary.Entry?, ArmyLibrary.Entry> save;
        private readonly Action<string> create;
        private readonly Action<ArmyLibrary.Entry, ArmyFile> load;
        private readonly Action<ArmyLibrary.Entry, ArmyLibrary.Entry?> entryChanged;
        private readonly RectTransform root, panel, header, prompt;
        private readonly HudText heading, promptTitle, promptError, status;
        private readonly TMP_InputField input;
        private readonly BrowserList list;
        private readonly Button back, confirm, cancel;
        private readonly Button[] draftButtons, libraryButtons;
        private ArmyLibrary.Entry[] entries = Array.Empty<ArmyLibrary.Entry>();
        private ArmyLibrary.Entry? selected;
        private Action<string> pending;
        private Action returnPrompt;
        private bool saveOnly;
        private float width, height, touch;

        internal bool IsOpen => root.gameObject.activeSelf;

        internal ArmyLibraryView(Transform parent, ArmyLibrary library, Func<string> draftName,
            Func<ArmyLibrary.Entry?> attached, Func<string, ArmyLibrary.Entry?, ArmyLibrary.Entry> save,
            Action<string> create, Action<ArmyLibrary.Entry, ArmyFile> load,
            Action<ArmyLibrary.Entry, ArmyLibrary.Entry?> entryChanged)
        {
            this.library = library;
            this.draftName = draftName;
            this.attached = attached;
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
                    () => AskSaveName(draftName()), HudWidgets.Amber),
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
            input.targetGraphic.color = HudWidgets.Graphite;
            confirm = HudWidgets.Button(prompt, "Confirm library operation", "Confirm", Confirm, HudWidgets.Amber);
            cancel = HudWidgets.Button(prompt, "Cancel library operation", "Cancel", CancelPrompt);
            promptError = HudWidgets.Label(prompt, "Library prompt error", "", 14, HudWidgets.Damage);
            promptError.richText = false;
            prompt.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        internal void Open(float w, float h, float t)
        {
            OpenPanel(false, "Army library");
            Layout(w, h, t);
            Refresh();
        }

        internal void OpenSave(string side, float w, float h, float t)
        {
            OpenPanel(true, "Save " + side);
            Layout(w, h, t);
            AskSaveName(draftName());
        }

        private void OpenPanel(bool compact, string title)
        {
            saveOnly = compact;
            heading.text = title;
            back.gameObject.SetActive(!compact);
            list.Root.gameObject.SetActive(!compact);
            status.gameObject.SetActive(!compact);
            foreach (var button in draftButtons) button.gameObject.SetActive(!compact);
            foreach (var button in libraryButtons) button.gameObject.SetActive(!compact);
            status.text = "";
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
        }

        internal void Layout(float w, float h, float t)
        {
            if (!IsOpen) return;
            (width, height, touch) = (w, h, Mathf.Max(44, t));
            float promptHeight = (input.gameObject.activeSelf ? touch : 0) + touch + 92;
            float headerHeight = touch + 10;
            float panelWidth = Mathf.Min(saveOnly ? 470 : 740, width - 22);
            float panelHeight = Mathf.Min(saveOnly ? headerHeight + promptHeight + 10 : 580, height - 22);
            float inner = panelWidth - 20;
            HudWidgets.Place(panel, (width - panelWidth) / 2, (height - panelHeight) / 2, panelWidth, panelHeight);
            HudWidgets.Place(header, 0, 0, panelWidth, headerHeight);
            HudWidgets.Place(heading.rectTransform, 10, 0, panelWidth - 106, headerHeight);
            Put(back, panelWidth - 90, 5, 80);
            PutRow(draftButtons, headerHeight + 8, inner);
            PutRow(libraryButtons, panelHeight - touch * 2 - 18, inner);
            float listTop = headerHeight + touch + 16;
            HudWidgets.Place(list.Root, 10, listTop, inner, Mathf.Max(18, panelHeight - listTop - touch * 2 - 25));
            HudWidgets.Place(status.rectTransform, 10, panelHeight - touch - 10, inner, touch);
            HudWidgets.Place(prompt, 10, saveOnly ? headerHeight + 5 : panelHeight - promptHeight - touch - 12, inner, promptHeight);
            HudWidgets.Place(promptTitle.rectTransform, 8, 2, inner - 16, 41);
            HudWidgets.Place((RectTransform)input.transform, 8, 45, inner - 16, touch);
            HudWidgets.Place(promptError.rectTransform, 8, promptHeight - touch - 45, inner - 16, 40);
            Put(cancel, inner - 96, promptHeight - touch - 5, 88);
            Put(confirm, inner - 192, promptHeight - touch - 5, 88);
            if (!saveOnly) list.Refresh();
        }

        internal void Back()
        {
            if (pending != null) CancelPrompt();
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
            var folder = PlayerData.TestRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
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

        private void AskSaveName(string initial)
        {
            Ask("Save army as", "Army name", initial, value =>
            {
                string name = ArmyFile.CheckedSaveName(value);
                var match = library.FindNamedSave(name, attached()?.Id);
                if (match is { } existing)
                {
                    Ask("Overwrite “" + existing.Name + "”?", null, null, _ => CompleteSave(name, existing),
                        onCancel: () => AskSaveName(name), confirmLabel: "Overwrite");
                }
                else CompleteSave(name, null);
            }, confirmLabel: "Save");
        }

        private void CompleteSave(string name, ArmyLibrary.Entry? overwrite)
        {
            var saved = save(name, overwrite);
            if (saveOnly) Close();
            else Success("Saved " + saved.Name + ".", saved.Id);
        }

        private void Ask(string title, string hint, string value, Action<string> action, bool path = false,
            Action onCancel = null, string confirmLabel = "Confirm")
        {
            pending = action;
            returnPrompt = onCancel;
            promptError.text = "";
            confirm.GetComponentInChildren<HudText>().text = confirmLabel;
            promptTitle.text = title;
            input.gameObject.SetActive(hint != null);
            ((TMP_Text)input.placeholder).text = hint ?? "";
            input.characterLimit = path ? 1024 : 60;
            input.SetTextWithoutNotify(value ?? "");
            prompt.gameObject.SetActive(true);
            Layout(width, height, touch);
            UpdateButtons();
        }

        private void Confirm()
        {
            var action = pending;
            if (action == null) return;
            try
            {
                action(input.text);
                if (pending == action) ClosePrompt();
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                ShowError(error);
            }
        }

        private void CancelPrompt()
        {
            if (returnPrompt is { } previous) previous();
            else if (saveOnly) Close();
            else ClosePrompt();
        }

        private void ClosePrompt()
        {
            pending = null;
            returnPrompt = null;
            prompt.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
            UpdateButtons();
        }

        internal void FinishNewDraft() => Close();

        private void Success(string message, Guid? id = null)
        {
            status.color = HudWidgets.Ink;
            status.text = message;
            Refresh(id);
        }

        private void ShowError(Exception error)
        {
            if (pending != null) promptError.text = error.Message;
            else
            {
                status.text = error.Message;
                status.color = HudWidgets.Damage;
            }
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
