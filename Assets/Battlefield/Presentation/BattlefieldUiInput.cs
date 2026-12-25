using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace AlphaStrike.Battlefield
{
    // InputSystemUIInputModule's implicit actions are shared across modules.
    // A preview and the battlefield can overlap during teardown, so own an asset per module.
    internal sealed class BattlefieldUiInput : MonoBehaviour
    {
        private DefaultInputActions actions;
        private InputSystemUIInputModule module;
        private readonly List<InputActionReference> references = new();

        internal static GameObject Create(string name, Transform parent)
        {
            var root = new GameObject(name);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.AddComponent<EventSystem>();
            var input = root.AddComponent<BattlefieldUiInput>();
            input.Configure(root.AddComponent<InputSystemUIInputModule>());
            root.SetActive(true);
            return root;
        }

        private void Configure(InputSystemUIInputModule input)
        {
            module = input;
            actions = new DefaultInputActions();
            var ui = actions.UI;
            input.actionsAsset = actions.asset;
            input.cancel = Reference(ui.Cancel);
            input.submit = Reference(ui.Submit);
            input.move = Reference(ui.Navigate);
            input.leftClick = Reference(ui.Click);
            input.rightClick = Reference(ui.RightClick);
            input.middleClick = Reference(ui.MiddleClick);
            input.point = Reference(ui.Point);
            input.scrollWheel = Reference(ui.ScrollWheel);
            input.trackedDeviceOrientation = Reference(ui.TrackedDeviceOrientation);
            input.trackedDevicePosition = Reference(ui.TrackedDevicePosition);
        }

        private InputActionReference Reference(InputAction action)
        {
            var reference = InputActionReference.Create(action);
            references.Add(reference);
            return reference;
        }

        private void OnDestroy()
        {
            if (module != null) module.enabled = false;
            // Dispose state monitors immediately, before Unity's deferred asset destruction.
            if (actions != null)
            {
                actions.UI.Get().Dispose();
                actions.Dispose();
            }
            foreach (var reference in references) Destroy(reference);
        }
    }
}
